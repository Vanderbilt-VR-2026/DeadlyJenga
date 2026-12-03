using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.CandyAudio;
using UnityEngine.Rendering;

namespace DeadlyJenga.Presentation
{
    // Cosmetic travel follows the authoritative cast endpoints. It never applies hits.
    public sealed class CandyBulletTrails : MonoBehaviour
    {
        sealed class Bullet
        {
            public bool waterPistol, passedListener;
            public int soundOwner;
            public Transform head;public MeshRenderer headRenderer;public MeshFilter headFilter;public LineRenderer trail, needleWake;public Vector3 start,end;public float age,duration;public bool shotgun,needle,contact;public Color color;public EquipmentKind kind;public CandyWeaponImpacts.SurfaceContact surface;
        }
        const int Capacity=224;
        readonly List<Bullet> active=new List<Bullet>();
        readonly Stack<Bullet> pool=new Stack<Bullet>();
        Material material,ribbon,sparkMaterial,chipMaterial;
        Mesh mesh,chipMesh,drillBit;
        ParticleSystem sparks,chips;
        static readonly Color SheriffAmber=new Color(1,.48f,.085f);
        static readonly Color SheriffCore=new Color(1,.83f,.49f);
        MaterialPropertyBlock tint;CandyWeaponImpacts impactView;
        static readonly Color StockPistolPink=new Color(1f,.055f,.49f);
        static readonly int BaseColor=Shader.PropertyToID("_BaseColor"),ColorId=Shader.PropertyToID("_Color");
        static readonly AnimationCurve SheriffTaper=new AnimationCurve(new Keyframe(0,1),new Keyframe(.35f,.61f),new Keyframe(1,0));
        static readonly AnimationCurve DefaultTaper=new AnimationCurve(new Keyframe(0,.85f),new Keyframe(.36f,1),new Keyframe(1,.08f));
        int duplexShot;
        static readonly Color[] DuplexCandy =
        {
            new Color(1f,.16f,.37f), new Color(1f,.53f,.12f), new Color(1f,.87f,.13f),
            new Color(.40f,1f,.20f), new Color(.20f,.90f,1f), new Color(.70f,.28f,1f),
            new Color(1f,.28f,.76f), new Color(.14f,1f,.72f), new Color(.95f,.18f,.45f),
        };
        public int ActiveCount=>active.Count;
        public int AllocatedCount=>active.Count+pool.Count;
        void Awake()
        {
            tint=new MaterialPropertyBlock();
            var source=Resources.Load<Material>("CandyUtilityGlow");
            if(!source){enabled=false;return;}
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            material=lit?new Material(lit):new Material(source);material.name="White-hot ammunition core";
            material.EnableKeyword("_EMISSION");material.SetFloat("_Metallic",.35f);material.SetFloat("_Smoothness",.76f);
            var shader=Resources.Load<Shader>("CandyOrdnance");
            ribbon=shader?new Material(shader):new Material(source);ribbon.SetFloat("_Ribbon",1);
            sparkMaterial=shader?new Material(shader):new Material(source);
            var emitter=new GameObject("Pooled muzzle and impact sparks");emitter.transform.SetParent(transform,false);
            sparks=emitter.AddComponent<ParticleSystem>();sparks.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=sparks.main;main.loop=false;main.playOnAwake=false;main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=384;main.gravityModifier=.6f;
            var emission=sparks.emission;emission.enabled=false;var shape=sparks.shape;shape.enabled=false;
            var renderer=emitter.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=sparkMaterial;renderer.renderMode=ParticleSystemRenderMode.Stretch;renderer.lengthScale=1.6f;renderer.velocityScale=.08f;
            renderer.shadowCastingMode=ShadowCastingMode.Off;emitter.SetActive(false);
            mesh=BuildHead();
            var drillModel = Resources.Load<GameObject>("EjectedDrillBit");
            if (drillModel) drillBit = drillModel.GetComponentInChildren<MeshFilter>()?.sharedMesh;
            var chipShader=Shader.Find("Universal Render Pipeline/Particles/Lit");
            if(chipShader)CreateCandyChips(chipShader);
        }
        void CreateCandyChips(Shader shader)
        {
            chipMaterial=new Material(shader){name="Sheriff strawberry candy chips"};
            chipMaterial.SetColor(BaseColor,Color.white);
            chipMaterial.SetFloat("_Smoothness",.42f);

            var emitter=new GameObject("Pooled Sheriff candy chips");
            emitter.transform.SetParent(transform,false);
            chips=emitter.AddComponent<ParticleSystem>();
            chips.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=chips.main;
            main.loop=false;
            main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=96;
            main.gravityModifier=.85f;
            var emission=chips.emission;
            emission.enabled=false;
            var shape=chips.shape;
            shape.enabled=false;
            var spin=chips.rotationOverLifetime;
            spin.enabled=true;
            spin.z=new ParticleSystem.MinMaxCurve(-8,8);
            var shrink=chips.sizeOverLifetime;
            shrink.enabled=true;
            shrink.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,1,1,0));

            var points=new[]{new Vector3(-.48f,-.25f,-.30f),new Vector3(.52f,-.20f,-.22f),
                new Vector3(.13f,-.17f,.43f),new Vector3(-.10f,.62f,.04f)};
            var corners=new[]{0,1,2,0,3,1,1,3,2,2,3,0};
            var vertices=new Vector3[corners.Length];
            for(int i=0;i<corners.Length;i++)vertices[i]=points[corners[i]];
            chipMesh=new Mesh{name="Faceted candy shard",vertices=vertices,
                triangles=new[]{0,1,2,3,4,5,6,7,8,9,10,11}};
            chipMesh.RecalculateNormals();
            chipMesh.RecalculateBounds();
            var renderer=emitter.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode=ParticleSystemRenderMode.Mesh;
            renderer.mesh=chipMesh;
            renderer.sharedMaterial=chipMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            emitter.SetActive(false);
        }
        static Mesh BuildHead()
        {
            const int sides=10;
            var profile=new[]{new Vector2(-.74f,0),new Vector2(-.74f,.32f),new Vector2(-.55f,.41f),new Vector2(.23f,.38f),new Vector2(.64f,.22f),new Vector2(.86f,0)};
            var vertices=new List<Vector3>();var triangles=new List<int>();
            for(int j=0;j<profile.Length;j++)for(int i=0;i<sides;i++)
            {
                float a=i*Mathf.PI*2/sides;vertices.Add(new Vector3(Mathf.Cos(a)*profile[j].y,Mathf.Sin(a)*profile[j].y,profile[j].x));
                if(j==profile.Length-1)continue;
                int k=j*sides+i,l=j*sides+(i+1)%sides;triangles.AddRange(new[]{k,l,k+sides,l,l+sides,k+sides});
            }
            var mesh=new Mesh{name="Shared beveled ammunition jacket"};mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();return mesh;
        }
        public void Fire(Vector3 start,Vector3[] endpoints,bool shotgun)
            => Fire(start,endpoints,shotgun,EquipmentKind.None);
        public void Fire(Vector3 start,Vector3[] endpoints,bool shotgun,EquipmentKind kind)
            => Fire(start,endpoints,shotgun,kind,null);
        internal void FireWaterPistol(Vector3 start, Vector3[] endpoints, int owner)
            => Fire(start, endpoints, false, EquipmentKind.CompactSidearm, new Color(1f,.76f,.41f), true, owner);

        internal void Fire(Vector3 start,Vector3[] endpoints,bool shotgun,EquipmentKind kind,Color? ownerColor,
            bool waterPistol=false, int owner=0)
        {
            if(!enabled||!material||endpoints==null)return;
            bool needle=kind==EquipmentKind.NeedleDrill;
            bool sheriff=kind==EquipmentKind.SheriffHammer;
            bool duplex=kind==EquipmentKind.DualRifle;
            int candy=duplexShot;
            if(duplex)duplexShot=(duplexShot+1)%DuplexCandy.Length;
            float range=kind==EquipmentKind.None?0:shotgun&&kind==EquipmentKind.DualRifle?14:shotgun&&kind==EquipmentKind.SheriffHammer?18:EquipmentSpecifications.Get(kind).range;
            int count=Mathf.Min(7,endpoints.Length);
            for(int i=0;i<count;i++)
            {
                if(active.Count>=Capacity)ReleaseAt(0);
                var delta=endpoints[i]-start;if(!Finite(start)||!Finite(endpoints[i])||delta.sqrMagnitude<.0001f)continue;
                var bullet=pool.Count>0?pool.Pop():Create();
                bullet.start=start;bullet.end=endpoints[i];bullet.age=0;bullet.shotgun=shotgun;
                bullet.duration=Mathf.Clamp(delta.magnitude/(shotgun?95:190),.065f,.29f);
                bullet.needle=needle;
                bullet.waterPistol=waterPistol;
                bullet.soundOwner=owner;
                bullet.passedListener=false;
                if (waterPistol) bullet.duration=Mathf.Clamp(delta.magnitude/280f,.026f,.16f);
                // A full-range endpoint is a miss. No second raycast or gameplay prediction.
                bullet.contact=range>0&&delta.magnitude<range-.12f;
                bullet.kind=kind;bullet.surface=default;
                if(bullet.contact)CandyWeaponImpacts.TryContact(bullet.end,delta,out bullet.surface);
                bullet.head.gameObject.SetActive(true);bullet.trail.gameObject.SetActive(true);
                bullet.head.name = needle ? "Ejected helical drill bit" : "Visual bullet head";
                bullet.headFilter.sharedMesh = needle && drillBit ? drillBit : mesh;
                bullet.head.position=start;bullet.head.rotation=Quaternion.LookRotation(delta);
                bullet.head.localScale = needle && drillBit ? Vector3.one * .66f :
                    needle ? new Vector3(.023f,.023f,.24f) :
                    new Vector3(shotgun?.075f:.09f,shotgun?.075f:.09f,shotgun?.17f:.27f);
                if (waterPistol) bullet.head.localScale=new Vector3(.015f,.015f,.055f);
                if (needle)
                {
                    bullet.needleWake ??= CreateTrail("Fine needle wake");
                    bullet.needleWake.gameObject.SetActive(true);
                    bullet.needleWake.widthMultiplier = .009f;
                    bullet.needleWake.SetPosition(0, start);
                    bullet.needleWake.SetPosition(1, start);
                }
                Color color=(ownerColor??(duplex?DuplexCandy[(candy+i)%DuplexCandy.Length]:sheriff?SheriffAmber:kind==EquipmentKind.StockPistol?StockPistolPink:needle?new Color(.72f,.80f,.87f):kind==EquipmentKind.ChainGun?new Color(1,.68f,.18f):shotgun?new Color(1,.43f,.09f,1):new Color(.24f,.88f,1,1)));
                tint.Clear();tint.SetColor(BaseColor,color);tint.SetColor(ColorId,color);tint.SetColor("_EmissionColor",duplex?color*.44f:Color.Lerp(color,Color.white,.67f)*(needle?.24f:1.5f));
                bullet.headRenderer.SetPropertyBlock(tint);if(duplex)tint.SetColor(BaseColor,Color.white);
                bullet.trail.SetPropertyBlock(tint);
                bullet.color=color;
                bullet.trail.startColor=duplex?color:Color.white;
                var tail=duplex?DuplexCandy[(candy+i+3)%DuplexCandy.Length]:Color.white;
                tail.a=.04f;
                bullet.trail.endColor=tail;
                if(i==0&&range>0)
                {
                    if(waterPistol) SheriffFlash(start,delta.normalized,false);
                    else if(sheriff)SheriffFlash(start,delta.normalized,shotgun);
                    else Burst(start,delta.normalized,color,shotgun?12:7,false,duplex,needle);
                    if (!waterPistol && kind==EquipmentKind.StockPistol) PinkMuzzle(start,delta.normalized);
                }
                bullet.trail.widthCurve=sheriff?SheriffTaper:DefaultTaper;
                bullet.trail.widthMultiplier=waterPistol?.014f:sheriff?(shotgun?.083f:.115f):needle?.022f:shotgun?.12f:.17f;
                bullet.trail.SetPosition(0,start);bullet.trail.SetPosition(1,start);active.Add(bullet);
            }
        }
        public void FireNeedles(Vector3 start,Vector3[] endpoints)=>Fire(start,endpoints,false,EquipmentKind.NeedleDrill);
        void Burst(Vector3 point,Vector3 direction,Color color,int count,bool impact,bool duplex, bool needle=false)
        {
            if(!sparks)return;
            if(!sparks.gameObject.activeSelf)sparks.gameObject.SetActive(true);
            if(sparks.isStopped)sparks.Play();
            for(int i=0;i<count;i++)
            {
                var scatter=Quaternion.Euler(i*73+count*9,i*137.5f,i*41)*Vector3.forward;
                var velocity=(scatter*(impact?.95f:.3f)+direction*(impact?-.5f:1.2f)).normalized;
                sparks.Emit(new ParticleSystem.EmitParams{position=point,velocity=velocity*(impact?2+i*.47f:1+i*.35f),
                    startSize=(needle ? (impact ? .047f : .033f) : (impact ? .12f : .085f)) * (i==0?2:1),
                    startLifetime=needle ? (impact?.16f:.065f)+i*.007f : (impact?.21f:.10f)+i*.011f,
                    startColor=needle&&!impact&&i%3!=0 ? new Color(1,.58f,.26f) : duplex && i%3==1 ? DuplexCandy[(i+3)%DuplexCandy.Length] : color},1);
            }
        }
        void SheriffFlash(Vector3 point,Vector3 forward,bool shotgun)
        {
            Burst(point,forward,SheriffAmber,shotgun?12:9,false,false);
            if(!sparks)return;
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position=point+forward*.04f,velocity=forward*4.3f,startColor=SheriffCore,
                startSize=shotgun?.19f:.145f,startLifetime=.055f
            },1);
        }
        void CandyChipBurst(CandyWeaponImpacts.SurfaceContact contact,Vector3 point)
        {
            if(!chips||!contact.anchor||contact.layer!=Layers.Block)return;
            if(!chips.gameObject.activeSelf)chips.gameObject.SetActive(true);
            if(chips.isStopped)chips.Play();
            var pose=contact.anchor.localToWorldMatrix*contact.localFrame;
            var rotation=Quaternion.LookRotation((Vector3)pose.GetColumn(2));
            for(int i=0;i<7;i++)
            {
                float angle=i*2.39996f;
                var scatter=rotation*new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),.73f);
                chips.Emit(new ParticleSystem.EmitParams
                {
                    position=point,velocity=scatter*(1.35f+i*.33f),
                    startSize=.041f+i%3*.014f,startLifetime=.20f+i*.026f,
                    startColor=i%3==0?new Color(.99f,.57f,.66f):new Color(.79f,.24f,.39f),
                    rotation=i*63
                },1);
            }
        }
        void PinkMuzzle(Vector3 origin, Vector3 direction)
        {
            if (!sparks) return;
            for (int i=0; i<4; i++)
            {
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position=origin+direction*(.018f*i),
                    velocity=direction*(1.3f+i*.28f),
                    startColor=Color.Lerp(StockPistolPink,Color.white,.18f),
                    startSize=.12f-i*.019f,
                    startLifetime=.046f+i*.005f
                },1);
            }
        }

        void PinkCandyChips(CandyWeaponImpacts.SurfaceContact surface, Vector3 incoming)
        {
            if (!sparks || !surface.anchor) return;
            if (surface.layer!=Layers.Block)
            {
                var block=surface.anchor.GetComponentInParent<IClimbable>()?.Body;
                if (!block || block.gameObject.layer!=Layers.Block) return;
            }
            for (int i=0; i<5; i++)
            {
                var scatter=Quaternion.Euler(i*63+18,i*139,i*59)*Vector3.right;
                sparks.Emit(new ParticleSystem.EmitParams
                {
                    position=surface.Position,
                    velocity=(scatter-incoming*.65f+Vector3.up*.32f).normalized*(.85f+i*.21f),
                    startColor=Color.Lerp(StockPistolPink,Color.white,.22f),
                    startSize=.017f+i*.003f,
                    startLifetime=.21f+i*.015f
                },1);
            }
        }

        static bool Finite(Vector3 p)=>!float.IsNaN(p.sqrMagnitude)&&!float.IsInfinity(p.sqrMagnitude);
        Bullet Create()
        {
            var root=new GameObject("Visual bullet head");root.transform.SetParent(transform,false);
            var filter = root.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            return new Bullet{head=root.transform,headRenderer=renderer,headFilter=filter,trail=CreateTrail("Visual bullet trail")};
        }
        LineRenderer CreateTrail(string name)
        {
            var line=new GameObject(name);
            line.transform.SetParent(transform,false);
            var trail=line.AddComponent<LineRenderer>();
            trail.sharedMaterial=ribbon;
            trail.positionCount=2;
            trail.useWorldSpace=true;
            trail.shadowCastingMode=ShadowCastingMode.Off;
            trail.receiveShadows=false;
            trail.widthCurve=new AnimationCurve(new Keyframe(0,.85f),new Keyframe(.36f,1),new Keyframe(1,.08f));
            return trail;
        }
        void Update()
        {
            if(sparks&&sparks.gameObject.activeSelf&&sparks.particleCount==0)sparks.gameObject.SetActive(false);
            if(chips&&chips.gameObject.activeSelf&&chips.particleCount==0)chips.gameObject.SetActive(false);
            for(int i=active.Count-1;i>=0;i--)
            {
                var bullet=active[i];bullet.age+=Time.deltaTime;
                Vector3 end=bullet.surface.anchor?bullet.surface.Position:bullet.end;
                if (bullet.waterPistol && !bullet.passedListener)
                    TryPassSound(bullet,end);
                if(bullet.age>=bullet.duration)
                {
                    if(bullet.contact)
                    {
                        bool duplex=bullet.kind==EquipmentKind.DualRifle;
                        Burst(end,(end-bullet.start).normalized,bullet.color,bullet.needle?13:bullet.shotgun?4:10,true,duplex,bullet.needle);
                        if(bullet.kind==EquipmentKind.SheriffHammer)CandyChipBurst(bullet.surface,end);
                        if(!impactView)impactView=GetComponent<CandyWeaponImpacts>();
                        if (bullet.waterPistol)
                            CandyWeaponSuite.PlayExtra("sheriff","impact",end,bullet.soundOwner);
                        else if (bullet.kind==EquipmentKind.StockPistol)
                            PinkCandyChips(bullet.surface,(end-bullet.start).normalized);
                        if(impactView && bullet.needle) impactView.NeedleChips(bullet.surface,(end-bullet.start).normalized);
                        if(impactView)impactView.Surface(bullet.surface,bullet.kind,bullet.waterPistol?new Color(.24f,.20f,.17f):(duplex||bullet.kind==EquipmentKind.CompactSidearm)?bullet.color:(Color?)null);
                    }
                    ReleaseAt(i);continue;
                }
                float t=bullet.age/bullet.duration;
                bullet.head.position=Vector3.Lerp(bullet.start,end,t);
                if (bullet.needle) bullet.head.Rotate(0, 0, Time.deltaTime * 3900, Space.Self);
                bullet.trail.SetPosition(0,bullet.head.position);
                bullet.trail.SetPosition(1,Vector3.Lerp(bullet.start,end,Mathf.Max(0,t-(bullet.waterPistol?.09f:bullet.needle?.23f:bullet.shotgun?.43f:.55f))));
                if (bullet.needle && bullet.needleWake)
                {
                    var side = bullet.head.right * .027f;
                    bullet.needleWake.SetPosition(0, bullet.head.position + side*.15f);
                    bullet.needleWake.SetPosition(1, Vector3.Lerp(bullet.start,end,Mathf.Max(0,t-.30f))+side);
                }
            }
        }
        static void TryPassSound(Bullet bullet, Vector3 end)
        {
            var engine=CandyAudioEngine.Instance;
            var listener=engine ? engine.Listener : null;
            if (!listener) return;
            Vector3 path=end-bullet.start;
            float length=path.magnitude;
            if (length<3) return;
            Vector3 direction=path/length;
            float along=Vector3.Dot(listener.position-bullet.start,direction);
            if (along<2 || along>length-.5f || along>length*bullet.age/bullet.duration) return;
            var closest=bullet.start+direction*along;
            if ((closest-listener.position).sqrMagnitude>1.5f*1.5f) return;
            bullet.passedListener=true;
            CandyWeaponSuite.PlayExtra("water-pistol","pass",closest,bullet.soundOwner);
        }

        void ReleaseAt(int i)
        {
            var bullet=active[i];bullet.head.gameObject.SetActive(false);bullet.trail.gameObject.SetActive(false);if(bullet.needleWake)bullet.needleWake.gameObject.SetActive(false);pool.Push(bullet);active.RemoveAt(i);
        }
        void OnDisable()
        {
            while(active.Count>0)ReleaseAt(active.Count-1);
            ClearEmitter(sparks);
            ClearEmitter(chips);
        }
        static void ClearEmitter(ParticleSystem emitter)
        {
            if(!emitter)return;
            emitter.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            emitter.gameObject.SetActive(false);
        }
        void OnDestroy()
        {
            if(material)Destroy(material);
            if(mesh)Destroy(mesh);
            if(ribbon)Destroy(ribbon);
            if(sparkMaterial)Destroy(sparkMaterial);
            if(chipMaterial)Destroy(chipMaterial);
            if(chipMesh)Destroy(chipMesh);
        }
    }
}
