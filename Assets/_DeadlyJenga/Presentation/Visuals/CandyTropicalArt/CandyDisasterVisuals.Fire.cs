using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyArt
{
    public sealed partial class CandyDisasterVisuals
    {
        Mesh fireCube,fireTongueMesh,fireLowTongueMesh;Material fireShell,fireTongue,charredMaterial,smoulderMaterial;
        Shader wetOverlayShader;
        Light fireGlow;
        const int FlameTriangleBudget=1536,MaxFlameSubjects=192,MaxNearFireBodies=4;
        const int DetailedTongueTriangles=60,CheapTongueTriangles=4,MaxDetailedTonguesPerBody=4;
        struct FlameSubject
        {
            public Rigidbody body;public int id;public Bounds bounds;public Quaternion rotation;public float distanceSquared;public bool preferNear,highDetail;
        }
        readonly List<FlameSubject> flameSubjects=new List<FlameSubject>(MaxFlameSubjects);
        readonly List<Matrix4x4> fireLowTips=new List<Matrix4x4>(384);
        readonly HashSet<Rigidbody> nearFireBodies=new HashSet<Rigidbody>();
        readonly List<FlameSubject> nearFlameSubjects=new List<FlameSubject>(MaxNearFireBodies);
        readonly List<Rigidbody> oldNearFireBodies=new List<Rigidbody>(MaxNearFireBodies);
        readonly Dictionary<Rigidbody,int> detailedFireCounts=new Dictionary<Rigidbody,int>(MaxNearFireBodies);
        static readonly System.Comparison<FlameSubject> flameDistanceOrder=CompareFlameDistance,flameDrawOrder=CompareFlameDrawOrder;
        public int FireTongueTriangleCount {get;private set;}
        public int DetailedFireTongueCount=>fireTips.Count;
        public int CheapFireTongueCount=>fireLowTips.Count;
        public int FireShellCount=>fireShells.Count;
        public int FlameSubjectCount=>flameSubjects.Count;
        readonly List<Matrix4x4> fireShells=new List<Matrix4x4>(512),fireTips=new List<Matrix4x4>(384);
        readonly List<Matrix4x4> smoulders=new List<Matrix4x4>(192),fireSmokePuffs=new List<Matrix4x4>(MaxFireSmokePuffs);
        const int MaxFireSmokePuffs=160;
        Material fireSmoke;
        internal static event System.Action<Renderer> FireAppearanceChanged;

        sealed class BurnSurface
        {
            public Material source;
            public MaterialPropertyBlock original, coating;
        }

        sealed class CharredLook
        {
            public Renderer renderer;
            public CandyCrateVisual crate;
            public BurnSurface[] surfaces;
            public float burn, heat, appliedBurn = -1, appliedHeat = -1;
        }

        readonly Dictionary<Renderer,CharredLook> charred=new Dictionary<Renderer,CharredLook>();
        readonly Dictionary<Rigidbody,Renderer[]> burnRenderers=new();
        readonly HashSet<Renderer> seenCharred=new HashSet<Renderer>();
        readonly List<Renderer> oldCharred=new List<Renderer>();
        readonly List<Material> burnSlots=new();
        static readonly string[] BurnColorProperties = { "_BaseColor", "_Color", "_TintColor", "_Tint" };
        static readonly string[] BurnTextureProperties = { "_BaseMap", "_MainTex" };
        IWorldQuery fireWorld;
        Rigidbody fireFirst;
        void InitializeFire()
        {
            fireCube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            // Fire v2: with the Blender flipbook the sheets are wide and barely tapered; the flipbook draws the flame shape.
            var flipbook=Resources.Load<Texture2D>("CandyScenery/FireFlipbook");
            fireTongueMesh=CreateBlockFlameMesh(flipbook);
            fireLowTongueMesh=CreateCheapBlockFlameMesh(flipbook);
            wetOverlayShader=Resources.Load<Shader>("CandyScenery/CandyWetSurface");
            fireShell=ObjectMaterial("CandyBlockFire",Color.white);
            fireTongue=new Material(fireShell){name="Candy flame tongues",enableInstancing=true};fireTongue.SetFloat("_Tongue",1);fireTongue.SetFloat("_Cull",0);
            // Fire v2: the tongues play a flipbook rendered from a Blender fire simulation when it is present.
            if(flipbook){fireTongue.SetTexture("_FlameAtlas",flipbook);fireTongue.SetFloat("_UseAtlas",1);}
            charredMaterial=ObjectMaterial("CandyCharredBlock",Color.white);
            smoulderMaterial=ObjectMaterial("CandyDisasterSmoke",new Color(.12f,.11f,.10f,.34f));
            // Heavy, dark smoke that rolls off burning blocks. Only fire draws this material.
            fireSmoke=ObjectMaterial("CandyDisasterSmoke",new Color(.055f,.05f,.048f,.62f));

        }
        static Mesh CreateBlockFlameMesh(bool flipbook=false)
        {
            const int sheets=3,segments=10;
            var vertices=new List<Vector3>(sheets*(segments+1)*2);
            var uv=new List<Vector2>(vertices.Capacity);
            var triangles=new List<int>(DetailedTongueTriangles*3);
            for(int sheet=0;sheet<sheets;sheet++)
            {
                float angle=sheet*Mathf.PI/sheets;
                Vector3 right=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                Vector3 forward=Vector3.Cross(right,Vector3.up);
                int first=vertices.Count;
                for(int row=0;row<=segments;row++)
                {
                    float height=row/(float)segments;
                    float taper=Mathf.Pow(1-height,.64f);
                    float width=flipbook?.5f-height*.12f:(.29f+Mathf.Sin(height*Mathf.PI)*.19f)*taper+.008f;
                    float curl=(Mathf.Sin(height*5.3f+sheet*.5f)-Mathf.Sin(sheet*.5f))*(flipbook?.18f:.47f)*height;
                    Vector3 center=Vector3.up*(height-.5f)+right*curl+forward*(height*height*.19f);
                    vertices.Add(center-right*width);
                    vertices.Add(center+right*width);
                    uv.Add(new Vector2(0,height));
                    uv.Add(new Vector2(1,height));
                    if(row==0) continue;
                    int bottom=first+(row-1)*2,top=bottom+2;
                    triangles.AddRange(new[]{bottom,top,bottom+1,bottom+1,top,top+1});
                }
            }
            var mesh=new Mesh{name="Shared curling candy flame"};
            mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            var bounds=mesh.bounds;bounds.Expand(.7f);mesh.bounds=bounds;
            return mesh;
        }
        static Mesh CreateCheapBlockFlameMesh(bool flipbook=false)
        {
            // Two crossed ribbons (4 triangles). With the Blender flipbook they are wide quads so the flipbook draws the flame.
            float top0=flipbook?-.42f:.03f,top1=flipbook?.42f:.19f,bottom=flipbook?.5f:.33f;
            var vertices=new[]{
                new Vector3(-bottom,-.5f,0),new Vector3(bottom,-.5f,0),new Vector3(top0,.5f,0),new Vector3(top1,.5f,0),
                new Vector3(0,-.5f,-bottom),new Vector3(0,-.5f,bottom),new Vector3(0,.5f,top0),new Vector3(0,.5f,top1)
            };
            var corners=new[]{Vector2.zero,Vector2.right,Vector2.up,Vector2.one};
            var mesh=new Mesh{
                name="Shared distant candy flame ribbons",vertices=vertices,
                uv=new[]{corners[0],corners[1],corners[2],corners[3],corners[0],corners[1],corners[2],corners[3]},
                triangles=new[]{0,2,1,1,2,3,4,6,5,5,6,7}
            };
            mesh.RecalculateNormals();mesh.RecalculateBounds();var bounds=mesh.bounds;bounds.Expand(.5f);mesh.bounds=bounds;
            return mesh;
        }
        void BeginFire()
        {
            var world=Services.World;var first=world!=null&&world.Blocks.Count>0?world.Blocks[0]:null;
            if(!ReferenceEquals(fireWorld,world)||fireFirst!=first){ClearCharred();fireWorld=world;fireFirst=first;}
            fireShells.Clear();fireTips.Clear();fireLowTips.Clear();flameSubjects.Clear();smoulders.Clear();fireSmokePuffs.Clear();seenCharred.Clear();FireTongueTriangleCount=0;
        }
        void FireSurfaces(DisasterFrame frame)
        {
            var world=Services.World;if(world==null)return;
            float lag=Mathf.Clamp(Time.time-frame.sampledAt,0,.35f);
            float lifetime=frame.values!=null&&frame.values.Length>5?Mathf.Max(1,frame.values[5]):30;
            foreach(var burn in frame.burns)
            {
                if(burn.block<0||burn.block>=world.Blocks.Count)continue;
                var body=world.Blocks[burn.block];if(!body||!body.gameObject.activeInHierarchy)continue;
                float remaining=Mathf.Max(0,burn.flameRemaining-lag),smokeRemaining=Mathf.Max(0,burn.smokeRemaining-lag);
                if(remaining>0&&!frame.residualOnly)Engulf(body,burn.block);
                float amount=remaining>0?Mathf.Clamp01(.19f+(1-remaining/lifetime)*.93f):1;
                if (!burnRenderers.TryGetValue(body, out var renderers))
                {
                    var root = body.GetComponent<IClimbable>()?.Visual;
                    if (!root) root = body.transform;
                    renderers = System.Array.FindAll(root.GetComponentsInChildren<Renderer>(true),
                        renderer => (renderer is MeshRenderer || renderer is SkinnedMeshRenderer) &&
                            !renderer.GetComponent<TextMesh>());
                    burnRenderers[body] = renderers;
                }
                foreach (var renderer in renderers)
                {
                    if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    bool first = seenCharred.Add(renderer);
                    if (!charred.TryGetValue(renderer, out var look))
                    {
                        look = new CharredLook { renderer = renderer, crate = renderer.GetComponent<CandyCrateVisual>() };
                        charred[renderer] = look;
                    }
                    float heat = remaining > 0 ? 1 : .28f * Mathf.Clamp01(smokeRemaining / 10);
                    look.burn = first ? amount : Mathf.Max(look.burn, amount);
                    look.heat = first ? heat : Mathf.Max(look.heat, heat);
                }
                var view=Services.Session?.ActiveCamera;
                if(smokeRemaining>0&&smoulders.Count<192&&(!view||(view.transform.position-body.position).sqrMagnitude<3025))
                {
                    var collider=body.GetComponent<Collider>();if(!collider)continue;var bounds=collider.bounds;
                    float phase=Mathf.Repeat(Time.time*.28f+Hash(burn.block+271),1),width=Mathf.Clamp(bounds.size.magnitude*.15f,.3f,1.3f);
                    float fade=Mathf.Clamp01(smokeRemaining/3);
                    Puff(smoulders,bounds.center+Vector3.up*(bounds.extents.y+.2f+phase*2.5f),width*(.6f+phase)*fade,width*(1+phase)*fade,burn.block*31);
                }
            }
        }
        void Engulf(Rigidbody body,int id)
        {
            var collider=body.GetComponent<Collider>();if(!collider)return;
            var bounds=collider.bounds;
            var rotation=Quaternion.identity;
            if(collider is BoxCollider box)
            {
                var scale=box.transform.lossyScale;
                scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
                bounds=new Bounds(box.transform.TransformPoint(box.center),Vector3.Scale(box.size,scale));
                rotation=box.transform.rotation;
            }
            fireShells.Add(Matrix4x4.TRS(bounds.center,rotation,bounds.size+Vector3.one*.08f));
            var view=Services.Session?.ActiveCamera;
            float distanceSquared=view?(view.transform.position-bounds.center).sqrMagnitude:float.PositiveInfinity;
            if(view&&distanceSquared>3025)return;
            QueueFlameSubject(new FlameSubject{body=body,id=id,bounds=bounds,rotation=rotation,distanceSquared=distanceSquared,preferNear=nearFireBodies.Contains(body)&&distanceSquared<256});
            float width=Mathf.Clamp(Mathf.Max(bounds.size.x,bounds.size.z)*.24f,.35f,1.8f);
            if(fireSmokePuffs.Count<MaxFireSmokePuffs)
            {
                float phase=Mathf.Repeat(Time.time*.22f+Hash(id+81),1);
                Puff(fireSmokePuffs,bounds.center+Vector3.up*(bounds.extents.y+phase*4),width*(1.3f+phase),width*(1.8f+phase*1.5f),id*31);
            }
        }
        static int CompareFlameDistance(FlameSubject a,FlameSubject b)
        {int distance=a.distanceSquared.CompareTo(b.distanceSquared);return distance!=0?distance:a.id.CompareTo(b.id);}
        static int CompareFlamePriority(FlameSubject a,FlameSubject b)
        {return a.preferNear!=b.preferNear?(a.preferNear?-1:1):CompareFlameDistance(a,b);}
        static int CompareFlameDrawOrder(FlameSubject a,FlameSubject b)
        {return a.highDetail!=b.highDetail?(a.highDetail?-1:1):CompareFlameDistance(a,b);}
        // The farthest candidate stays at the heap root, so later fire frames can replace it.
        void QueueFlameSubject(FlameSubject subject)
        {
            if(flameSubjects.Count<MaxFlameSubjects)
            {
                int child=flameSubjects.Count;flameSubjects.Add(subject);
                while(child>0)
                {
                    int parent=(child-1)/2;
                    if(CompareFlamePriority(flameSubjects[parent],subject)>=0)break;
                    flameSubjects[child]=flameSubjects[parent];child=parent;
                }
                flameSubjects[child]=subject;return;
            }
            if(CompareFlamePriority(subject,flameSubjects[0])>=0)return;
            int index=0;
            while(index*2+1<flameSubjects.Count)
            {
                int child=index*2+1;
                if(child+1<flameSubjects.Count&&CompareFlamePriority(flameSubjects[child+1],flameSubjects[child])>0)child++;
                if(CompareFlamePriority(subject,flameSubjects[child])>=0)break;
                flameSubjects[index]=flameSubjects[child];index=child;
            }
            flameSubjects[index]=subject;
        }
        void BuildBudgetedFlames()
        {
            fireTips.Clear();fireLowTips.Clear();FireTongueTriangleCount=0;detailedFireCounts.Clear();oldNearFireBodies.Clear();nearFlameSubjects.Clear();
            foreach(var body in nearFireBodies)
            {
                bool present=false;FlameSubject nearest=default;
                foreach(var subject in flameSubjects)if(subject.body==body&&subject.distanceSquared<256)
                {if(!present||CompareFlameDistance(subject,nearest)<0)nearest=subject;present=true;}
                if(present)nearFlameSubjects.Add(nearest);else oldNearFireBodies.Add(body);
            }
            foreach(var body in oldNearFireBodies)nearFireBodies.Remove(body);
            flameSubjects.Sort(flameDistanceOrder);
            foreach(var subject in flameSubjects)
            {
                if(subject.distanceSquared>=144)break;
                if(nearFireBodies.Contains(subject.body))continue;
                if(nearFireBodies.Count<MaxNearFireBodies)
                {nearFireBodies.Add(subject.body);nearFlameSubjects.Add(subject);continue;}
                int farthest=0;
                for(int i=1;i<nearFlameSubjects.Count;i++)
                    if(CompareFlameDistance(nearFlameSubjects[i],nearFlameSubjects[farthest])>0)farthest=i;
                float farDistance=Mathf.Sqrt(nearFlameSubjects[farthest].distanceSquared);
                float closerLimit=farDistance-2;
                if(farDistance>=2&&subject.distanceSquared<=closerLimit*closerLimit)
                {
                    nearFireBodies.Remove(nearFlameSubjects[farthest].body);
                    nearFlameSubjects[farthest]=subject;nearFireBodies.Add(subject.body);
                }
            }
            for(int i=0;i<flameSubjects.Count;i++)
            {var subject=flameSubjects[i];subject.highDetail=nearFireBodies.Contains(subject.body);flameSubjects[i]=subject;}
            flameSubjects.Sort(flameDrawOrder);
            foreach(var subject in flameSubjects)
            {
                var bounds=subject.bounds;int id=subject.id;
                if(!subject.highDetail&&FireMassCovers(bounds.center))continue;   // the fire mass is the read here
                float width=Mathf.Clamp(Mathf.Max(bounds.size.x,bounds.size.z)*.24f,.35f,1.8f);
                float perimeter=2*(bounds.size.x+bounds.size.z);
                int tips=subject.highDetail?8:6;
                for(int j=0;j<tips&&fireTips.Count+fireLowTips.Count<512;j++)
                {
                    detailedFireCounts.TryGetValue(subject.body,out int used);
                    bool highAnchor=j%2==0;
                    bool detailed=subject.highDetail&&highAnchor&&used<MaxDetailedTonguesPerBody&&FireTongueTriangleCount+DetailedTongueTriangles<=FlameTriangleBudget;
                    int triangles=detailed?DetailedTongueTriangles:CheapTongueTriangles;
                    if(FireTongueTriangleCount+triangles>FlameTriangleBudget)break;
                    float distance=Mathf.Repeat((j+Hash(id)*.3f)/tips*perimeter,perimeter);
                    Vector3 edge;
                    if(distance<bounds.size.x)edge=new Vector3(-bounds.extents.x+distance,0,-bounds.extents.z);
                    else if((distance-=bounds.size.x)<bounds.size.z)edge=new Vector3(bounds.extents.x,0,-bounds.extents.z+distance);
                    else if((distance-=bounds.size.z)<bounds.size.x)edge=new Vector3(bounds.extents.x-distance,0,bounds.extents.z);
                    else edge=new Vector3(-bounds.extents.x,0,bounds.extents.z-(distance-bounds.size.x));
                    float phase=Mathf.Repeat(Time.time*(1.1f+Hash(j+id)*.7f)+Hash(id*13+j),1);
                    float height=Mathf.Max(.8f,bounds.size.y*1.10f+width*1.25f)*(.76f+Hash(id*31+j)*.50f);
                    var foot=subject.rotation*(edge*1.01f-Vector3.up*bounds.extents.y);
                    var position=bounds.center+foot+Vector3.up*(height*.48f+phase*.10f);
                    var matrix=Matrix4x4.TRS(position,Quaternion.Euler(0,Hash(id*53+j)*360,0),new Vector3(width*(.8f+.2f*Mathf.Sin(Time.time*7+j)),height,width));
                    if(detailed){fireTips.Add(matrix);detailedFireCounts[subject.body]=used+1;}else fireLowTips.Add(matrix);
                    FireTongueTriangleCount+=triangles;
                }
            }
        }
        void RenderFire()
        {
            BuildFireMasses();
            BuildBudgetedFlames();
            UpdateFireGlow();
            var lighting=GetComponent<CandyHazardLighting>();
            oldCharred.Clear();
            foreach(var pair in charred)
            {
                var renderer=pair.Key;var look=pair.Value;
                if(!renderer||!seenCharred.Contains(renderer)){RestoreCharred(look);oldCharred.Add(renderer);continue;}
                PaintBurn(look, lighting);
            }
            foreach(var renderer in oldCharred)charred.Remove(renderer);
            if((FireLayers&2)!=0)DrawObjects(VisibleFireShells(),fireCube,fireShell);
            if((FireLayers&4)!=0){DrawObjects(fireTips,fireTongueMesh,fireTongue);DrawObjects(fireLowTips,fireLowTongueMesh,fireTongue);}
            if((FireLayers&8)!=0){DrawObjects(smoulders,quad,smoulderMaterial);DrawObjects(fireSmokePuffs,quad,fireSmoke);}
        }
        void UpdateFireGlow()
        {
            if(nearFlameSubjects.Count==0)
            {
                if(fireGlow) fireGlow.enabled=false;
                return;
            }
            var closest=nearFlameSubjects[0];
            foreach(var subject in nearFlameSubjects)
                if(subject.distanceSquared<closest.distanceSquared) closest=subject;
            if(!fireGlow)
            {
                var source=new GameObject("Nearby fire glow");
                source.transform.SetParent(transform,false);
                fireGlow=source.AddComponent<Light>();
                fireGlow.type=LightType.Point;
                fireGlow.shadows=LightShadows.None;
                fireGlow.color=new Color(1f,.38f,.09f);
            }
            var bounds=closest.bounds;
            var camera=Services.Session?.ActiveCamera;
            var towardEye=camera?(camera.transform.position-bounds.center).normalized:Vector3.up;
            float size=Mathf.Max(bounds.size.x,bounds.size.z);
            fireGlow.transform.position=bounds.center+towardEye*(size*.26f)+Vector3.up*(bounds.extents.y*.4f);
            fireGlow.range=Mathf.Clamp(size*.80f,2.4f,6f);
            fireGlow.intensity=1.55f+.25f*Mathf.Sin(Time.time*10+closest.id);
            fireGlow.enabled=true;
        }
        void PaintBurn(CharredLook look, CandyHazardLighting lighting)
        {
            var renderer = look.renderer;
            renderer.GetSharedMaterials(burnSlots);
            if (look.surfaces == null || look.surfaces.Length != burnSlots.Count)
            {
                RestoreCharred(look);
                renderer.GetSharedMaterials(burnSlots);
                look.surfaces = new BurnSurface[burnSlots.Count];
            }

            bool changed = false;
            bool burnChanged = Mathf.Abs(look.appliedBurn - look.burn) > .004f ||
                Mathf.Abs(look.appliedHeat - look.heat) > .004f;
            for (int i = 0; i < burnSlots.Count; i++)
            {
                if (burnSlots[i] == charredMaterial && look.surfaces[i] != null) continue;
                var source = burnSlots[i];
                if (!source || source.shader == wetOverlayShader)
                {
                    if (look.surfaces[i] != null) renderer.SetPropertyBlock(look.surfaces[i].original, i);
                    look.surfaces[i] = null;
                    continue;
                }

                var authored = lighting ? lighting.ResolveSourceMaterial(source) : source;
                var original = look.surfaces[i]?.original ?? new MaterialPropertyBlock();
                if (look.surfaces[i] == null) renderer.GetPropertyBlock(original, i);
                var coating = new MaterialPropertyBlock();
                if (look.surfaces[i] != null) renderer.SetPropertyBlock(original.isEmpty ? null : original, i);
                renderer.GetPropertyBlock(coating, i);
                if (coating.isEmpty) renderer.GetPropertyBlock(coating);
                PrepareBurnMaterial(coating, authored, renderer.localBounds);
                look.surfaces[i] = new BurnSurface { source = authored, original = original, coating = coating };
                burnSlots[i] = charredMaterial;
                changed = true;
            }
            if (changed)
            {
                renderer.SetSharedMaterials(burnSlots);
                if (look.crate && look.crate.ChangeBurnPalette == null)
                    look.crate.ChangeBurnPalette = apply =>
                    {
                        if (apply) PaintBurn(look, GetComponent<CandyHazardLighting>());
                        else RestoreCharred(look);
                    };
                CandyCrateBatchRenderer.Invalidate(look.crate);
            }
            if (!changed && !burnChanged) return;
            for (int i = 0; i < look.surfaces.Length; i++)
            {
                var surface = look.surfaces[i];
                if (surface == null) continue;
                surface.coating.SetFloat("_BurnAmount", look.burn);
                surface.coating.SetFloat("_Heat", look.heat);
                renderer.SetPropertyBlock(surface.coating, i);
            }
            look.appliedBurn = look.burn;
            look.appliedHeat = look.heat;
            FireAppearanceChanged?.Invoke(renderer);
        }

        static void PrepareBurnMaterial(MaterialPropertyBlock coating, Material source, Bounds bounds)
        {
            Color tint = new Color(.36f, .30f, .25f);
            bool foundTint = false;
            foreach (string name in BurnColorProperties)
            {
                if (!coating.HasColor(name) && !source.HasProperty(name)) continue;
                tint = coating.HasColor(name) ? coating.GetColor(name) : source.GetColor(name);
                foundTint = true;
                break;
            }

            Texture texture = null;
            Vector4 uv = new Vector4(1, 1, 0, 0);
            foreach (string name in BurnTextureProperties)
            {
                if (!source.HasProperty(name)) continue;
                texture = coating.HasTexture(name) ? coating.GetTexture(name) : source.GetTexture(name);
                if (!texture) continue;
                var scale = source.GetTextureScale(name);
                var offset = source.GetTextureOffset(name);
                uv = new Vector4(scale.x, scale.y, offset.x, offset.y);
                break;
            }
            coating.SetColor("_BaseColor", !foundTint && texture ? Color.white : tint);
            if (texture) coating.SetTexture("_BurnSourceMap", texture);
            coating.SetFloat("_BurnTextured", texture ? 1 : 0);
            coating.SetVector("_BurnSourceST", uv);
            coating.SetVector("_BurnHeight", new Vector4(bounds.min.y, 1 / Mathf.Max(bounds.size.y, .001f), 0, 0));
        }

        void RestoreCharred(CharredLook look)
        {
            if (!look.renderer || look.surfaces == null) return;
            look.renderer.GetSharedMaterials(burnSlots);
            bool changed = false;
            for (int i = 0; i < Mathf.Min(burnSlots.Count, look.surfaces.Length); i++)
            {
                var surface = look.surfaces[i];
                if (surface == null) continue;
                if (burnSlots[i] == charredMaterial)
                {
                    burnSlots[i] = surface.source;
                    changed = true;
                }
                look.renderer.SetPropertyBlock(surface.original.isEmpty ? null : surface.original, i);
            }
            if (changed)
            {
                look.renderer.SetSharedMaterials(burnSlots);
                CandyCrateBatchRenderer.Invalidate(look.crate);
            }
            if (look.crate) look.crate.ChangeBurnPalette = null;
            look.surfaces = null;
            FireAppearanceChanged?.Invoke(look.renderer);
        }
        void ClearCharred(){if(fireGlow)fireGlow.enabled=false;fireShells.Clear();smoulders.Clear();fireSmokePuffs.Clear();nearFlameSubjects.Clear();nearFireBodies.Clear();detailedFireCounts.Clear();oldNearFireBodies.Clear();flameSubjects.Clear();fireTips.Clear();fireLowTips.Clear();FireTongueTriangleCount=0;foreach(var look in charred.Values)RestoreCharred(look);charred.Clear();burnRenderers.Clear();seenCharred.Clear();}
        public void ReleaseFireSurfaces()=>ClearCharred();
        void DestroyFire(){ClearCharred();DestroyFireMasses();if(fireGlow)Destroy(fireGlow.gameObject);if(fireTongueMesh)Destroy(fireTongueMesh);if(fireLowTongueMesh)Destroy(fireLowTongueMesh);foreach(var material in new[]{fireShell,fireTongue,charredMaterial,smoulderMaterial,fireSmoke})if(material)Destroy(material);}
    }
}
