using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyPlayers
{
    // Cosmetic shells follow the existing bones. No physics or gameplay components are added.
    public sealed partial class CandyAvatarWardrobe : MonoBehaviour
    {
        enum Tone { Primary, Dark, White, Black, Orange, Yellow, Blue, Purple, Red, Brown, Silver, Glow, Armor, Hair, Green, Cream }
        sealed class Piece { public Renderer renderer; public Tone tone; public int bone; public bool armor, molded, headgear, eyewear, cosmeticShade; public Color finish; public int materialIndex=-1; }
        readonly List<Piece> pieces=new List<Piece>();
        static readonly Dictionary<Material,Material> emitterMaterials=new Dictionary<Material,Material>();
        static readonly Dictionary<string,Mesh> meshes=new Dictionary<string,Mesh>();
        MaterialPropertyBlock properties;
        AvatarAppearance appearance;
        bool built;
        float armorAssemblyStarted = float.NegativeInfinity;
        Mesh originalBody;
        static readonly Dictionary<Mesh,Mesh> snowBodies=new Dictionary<Mesh,Mesh>();
        internal Color Primary { get; private set; }

        bool lastTeamed;
        public Transform LeftPalmEmitter {get;private set;}
        public Transform RightPalmEmitter {get;private set;}
        public Transform LeftSoleEmitter {get;private set;}
        public Transform RightSoleEmitter {get;private set;}

        public void Apply(CandyPlayerRig rig,AvatarAppearance value)
        {
            bool equippedArmor = value.poweredArmor;
            value = CandyPlayerAvatar.SanitizeAppearance(value);
            value.poweredArmor = equippedArmor;
            value = CandyWardrobeCompatibility.Resolve(value).effective;
            if (built && appearance.accessories == value.accessories &&
                CandyPlayerAvatar.StyleBits(appearance) == CandyPlayerAvatar.StyleBits(value))
            {
                if (appearance.hairShade != value.hairShade)
                {
                    appearance = value;
                    Primary = new Color(-1f,-1f,-1f);
                    RefreshPalette(rig);
                }
                return;
            }
            bool assembling = Application.isPlaying && value.poweredArmor && !appearance.poweredArmor;
            ClearApprovedSkin(rig);
            foreach(var p in pieces)if(p.renderer){p.renderer.gameObject.SetActive(false);Destroy(p.renderer.gameObject);}
            foreach(var t in new[]{LeftPalmEmitter,RightPalmEmitter,LeftSoleEmitter,RightSoleEmitter})if(t)Destroy(t.gameObject);
            LeftPalmEmitter=RightPalmEmitter=LeftSoleEmitter=RightSoleEmitter=null;
            pieces.Clear();appearance=value;built=true;
            if(!originalBody)originalBody=rig.bodyRenderer.sharedMesh;
            if (!TryUseApprovedSkin(rig))
            {
                rig.bodyRenderer.sharedMesh=value.skin==AvatarSkin.Snowman&&!value.poweredArmor?SnowBody(originalBody):originalBody;
                if(value.poweredArmor) { if (!BuildFittedSuit(rig)) BuildArmor(rig); }
                else {BuildSkin(rig);BuildExpandedSkin(rig);}
            }
            if (approvedOriginal && !PreviewOriginalArt) BuildSkinDetails(rig);
            BuildHair(rig);
            int eyewearStart = pieces.Count;
            BuildGlasses(rig);
            for (int i = eyewearStart; i < pieces.Count; ++i)
            {
                var piece = pieces[i];
                piece.eyewear = true;
                if (!piece.headgear) piece.cosmeticShade = piece.tone == Tone.Dark;
            }
            BuildClothes(rig);
            BuildExpandedClothes(rig);
            foreach (var (accessory, design) in CandyHeadgearMeshes.Accessories)
                if ((value.accessories & accessory) != 0) AddHeadgear(rig, design);
            BuildInlays(rig);
            BatchPieces(rig);
            var fit = CandySkinFit.Face(approvedOriginal);
            foreach (var piece in pieces)
                if (piece.eyewear) fit.Apply(piece.renderer.transform);
            armorAssemblyStarted = assembling ? Time.time : float.NegativeInfinity;
            if (assembling) AnimateArmorAssembly(0);
            Primary=new Color(-1,-1,-1);RefreshPalette(rig);
        }
        void LateUpdate()
        {
            if (!float.IsFinite(armorAssemblyStarted)) return;
            float progress = Mathf.Clamp01((Time.time - armorAssemblyStarted) / .52f);
            AnimateArmorAssembly(progress);
            if (progress >= 1) armorAssemblyStarted = float.NegativeInfinity;
        }

        void AnimateArmorAssembly(float progress)
        {
            foreach (var piece in pieces)
            {
                if (!piece.armor || !piece.renderer) continue;
                float delay = piece.bone switch
                {
                    0 => 0,
                    1 => .29f,
                    4 or 7 or 10 or 13 => .43f,
                    _ => .14f
                };
                if (piece.tone == Tone.Glow) delay = Mathf.Max(delay,.58f);
                float seat = Mathf.SmoothStep(0,1,Mathf.InverseLerp(delay,delay+.39f,progress));
                var shell = piece.renderer.transform;
                float floating = 1-seat;
                shell.localPosition = new Vector3(0,.035f,.09f) * floating;
                shell.localRotation = Quaternion.Euler(10 * floating,0,0);
                shell.localScale = Vector3.one * Mathf.Lerp(.88f,1,seat);
                piece.renderer.enabled = progress > delay;
            }
        }

        static Mesh SnowBody(Mesh source)
        {
            if(snowBodies.TryGetValue(source,out var cached))return cached;
            var mesh=Instantiate(source);mesh.name=source.name+" - slender snowman arms";var vertices=mesh.vertices;var weights=mesh.boneWeights;var bindings=mesh.bindposes;
            for(int i=0;i<vertices.Length;i++)
            {
                var weight=weights[i];int bone=weight.weight0>=weight.weight1?weight.boneIndex0:weight.boneIndex1;
                if(bone!=2&&bone!=3&&bone!=5&&bone!=6)continue;
                var local=bindings[bone].MultiplyPoint3x4(vertices[i]);local.x*=.35f;local.z*=.35f;vertices[i]=bindings[bone].inverse.MultiplyPoint3x4(local);
            }
            mesh.vertices=vertices;mesh.RecalculateNormals();mesh.RecalculateBounds();snowBodies[source]=mesh;return mesh;
        }
        void Add(CandyPlayerRig rig,string id,int bone,Tone tone,System.Action<CandyAccessoryMeshes.Builder> build)
        {
            if(!meshes.TryGetValue(id,out var mesh)){var builder=new CandyAccessoryMeshes.Builder{Soft=true};build(builder);mesh=builder.Mesh(id);meshes[id]=mesh;}
            var go=new GameObject("Visual - "+id);go.transform.SetParent(rig.AppearanceBone(bone),false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=tone==Tone.Glow?EmitterMaterial(rig.bodyRenderer.sharedMaterial):rig.bodyRenderer.sharedMaterial;
            pieces.Add(new Piece{renderer=renderer,tone=tone,bone=bone});
        }
        static Material EmitterMaterial(Material source)
        {
            if(!source)return null;
            if(emitterMaterials.TryGetValue(source,out var material)&&material)return material;
            material=new Material(source){name=source.name+" - armor emitters",enableInstancing=true};
            material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",new Color(.20f,.87f,1)*2);
            emitterMaterials[source]=material;return material;
        }
        void Ball(CandyPlayerRig rig,string id,int bone,Tone tone,Vector3 p,Vector3 size)=>Add(rig,id,bone,tone,b=>b.Sphere(p,size));
        void FaceEyes(CandyPlayerRig rig,string id,Tone tone)
        {for(int s=-1;s<=1;s+=2)Ball(rig,id+s,1,tone,new Vector3(s*.085f,.045f,.205f),new Vector3(.032f,.038f,.018f));}
        void Hat(CandyPlayerRig rig,string id,Tone tone,bool pointed)
        {
            Add(rig,id,1,tone,b=>{
                b.Sphere(new Vector3(0,.19f,0),new Vector3(.33f,.03f,.33f));
                if(pointed)b.Cone(new Vector3(0,.19f,0),new Vector3(.07f,.63f,0),.17f,0,20);else b.Cone(new Vector3(0,.19f,0),new Vector3(0,.43f,0),.17f,.16f,20);
                b.Ring(new Vector3(0,.225f,0),.172f,.02f,Quaternion.Euler(90,0,0));
            });
        }
        // A cape is a puffy curved panel that wraps a little around the shoulders and flares at the hem.
        void Cape(CandyPlayerRig rig,string id,Tone tone,bool collar=false)
        {
            Add(rig,id,0,tone,b=>{
                b.Pillow(new Vector3(-.23f,1.26f,-.17f),new Vector3(.23f,1.26f,-.17f),new Vector3(-.38f,.34f,-.34f),new Vector3(.38f,.34f,-.34f),.05f,.13f,.025f);
                b.Sphere(new Vector3(0,1.28f,-.10f),new Vector3(.20f,.06f,.12f));
                if(collar)b.Ring(new Vector3(0,1.36f,-.04f),.17f,.045f,Quaternion.Euler(90,0,0),new Vector2(1,.9f));
            });
        }
        void Pants(CandyPlayerRig rig,string id,Tone tone)=>FittedGarment(rig,id,tone,true);
        void Pumpkin(CandyPlayerRig rig,string id,Tone tone)
        {
            Add(rig,id+" carved shell",1,tone,b=>b.CarvedPumpkin());
            Add(rig,id+" stem",1,Tone.Brown,b=>b.Cone(new Vector3(0,.25f,0),new Vector3(.035f,.38f,-.015f),.045f,.025f,10));
        }
        void BuildSkin(CandyPlayerRig rig)
        {
            switch(appearance.skin)
            {
                case AvatarSkin.Snowman:
                    Ball(rig,"snow belly",0,Tone.Primary,new Vector3(0,.78f,0),new Vector3(.245f,.27f,.19f));
                    Ball(rig,"snow chest",0,Tone.Primary,new Vector3(0,1.10f,0),new Vector3(.215f,.22f,.17f));FaceEyes(rig,"coal eyes",Tone.Black);Hat(rig,"snow top hat",Tone.Black,false);
                    Add(rig,"carrot",1,Tone.Orange,b=>b.Cone(new Vector3(0,-.01f,.20f),new Vector3(0,-.025f,.41f),.045f,0,12));
                    Add(rig,"coal smile",1,Tone.Black,b=>{for(int i=0;i<7;i++){float a=(i-3)*.25f;b.Sphere(new Vector3(Mathf.Sin(a)*.15f,-.085f-Mathf.Cos(a)*.045f,.20f),Vector3.one*.014f);}});
                    Add(rig,"snow buttons",0,Tone.Black,b=>{for(int i=0;i<3;i++)b.Sphere(new Vector3(0,.77f+i*.15f,.19f),Vector3.one*.025f);});
                    Add(rig,"blue scarf",0,Tone.Blue,b=>{b.Ring(new Vector3(0,1.33f,0),.16f,.045f,Quaternion.Euler(90,0,0));b.Box(new Vector3(.11f,1.12f,.16f),new Vector3(.10f,.34f,.035f));});
                    for(int s=0;s<2;s++)for(int j=0;j<2;j++){int bone=(s==0?2:5)+j;Add(rig,"snow stick "+s+j,bone,Tone.Brown,b=>{b.Beam(Vector3.zero,new Vector3(0,.28f,0),.035f);b.Beam(new Vector3(0,.12f,0),new Vector3(.08f,.20f,0),.018f);});}break;
                case AvatarSkin.Penguin:
                    Ball(rig,"penguin belly",0,Tone.Primary,new Vector3(0,.94f,.105f),new Vector3(.19f,.35f,.13f));
                    FaceEyes(rig,"penguin blue eyes",Tone.Blue);Add(rig,"penguin beak",1,Tone.Yellow,b=>b.Cone(new Vector3(0,-.06f,.19f),new Vector3(0,-.075f,.37f),.075f,0,12));
                    for(int s=0;s<2;s++)Ball(rig,"penguin orange foot"+s,s==0?10:13,Tone.Orange,new Vector3(0,0,.04f),new Vector3(.115f,.09f,.19f));break;
                case AvatarSkin.Frankenstein:
                    FaceEyes(rig,"frank eyes",Tone.Black);Add(rig,"frank bolts",1,Tone.Silver,b=>{for(int s=-1;s<=1;s+=2){b.Cone(new Vector3(s*.20f,-.06f,0),new Vector3(s*.30f,-.06f,0),.027f,.027f,8);b.Box(new Vector3(s*.30f,-.06f,0),Vector3.one*.07f);}});
                    Jacket(rig,"frank purple jacket",Tone.Purple);Pants(rig,"frank trousers",Tone.Dark);Hair(rig,AvatarHair.Spikes);break;
                case AvatarSkin.JackOLantern:Pumpkin(rig,"jack lantern",Tone.Orange);break;
                case AvatarSkin.Witch:
                    Hat(rig,"witch hat",Tone.Purple,true);Cape(rig,"witch cape",Tone.Purple);Robe(rig,"witch gown",Tone.Purple);Pants(rig,"witch boots",Tone.Dark);LongNose(rig,"witch nose");FaceEyes(rig,"witch eyes",Tone.Black);break;
                case AvatarSkin.Vampire:
                    Cape(rig,"vampire cape outer",Tone.Black,true);Add(rig,"vampire red lining",0,Tone.Red,b=>b.Wedge(new Vector3(-.21f,1.24f,-.105f),new Vector3(.21f,1.24f,-.105f),new Vector3(-.34f,.34f,-.27f),new Vector3(.34f,.34f,-.27f),.008f));
                    Jacket(rig,"vampire suit",Tone.Dark);Pants(rig,"vampire trousers",Tone.Dark);LongNose(rig,"vampire nose");FaceEyes(rig,"vampire eyes",Tone.Red);
                    Add(rig,"vampire fangs",1,Tone.White,b=>{for(int s=-1;s<=1;s+=2)b.Cone(new Vector3(s*.065f,-.09f,.204f),new Vector3(s*.065f,-.16f,.216f),.019f,0,10);});
                    Add(rig,"widows peak",1,Tone.Hair,b=>{b.Sphere(new Vector3(0,.15f,-.065f),new Vector3(.225f,.10f,.19f));b.Cone(new Vector3(0,.17f,.17f),new Vector3(0,.055f,.20f),.07f,0,12);});break;
            }
        }
        void LongNose(CandyPlayerRig rig,string id)=>Add(rig,id,1,Tone.Primary,b=>b.Cone(new Vector3(0,-.02f,.19f),new Vector3(0,-.06f,.38f),.043f,.012f,12));
        void Jacket(CandyPlayerRig rig,string id,Tone tone)=>FittedGarment(rig,id,tone,false);
        void Robe(CandyPlayerRig rig,string id,Tone tone){FittedGarment(rig,id+" tunic",tone,false);FittedSkirt(rig,id+" skirt",tone);}
        void BuildHair(CandyPlayerRig rig)
        {
            if (appearance.hair == AvatarHair.None) return;
            var fallback = rig.bodyRenderer.sharedMaterial;
            AddHairMesh(rig, "hair " + appearance.hair, CandyHairMeshes.Get(appearance.hair),
                CandyHairMeshes.Glaze(fallback), Tone.Hair);
            var ties = CandyHairMeshes.Ties(appearance.hair);
            if (ties) AddHairMesh(rig, "hair ties", ties, CandyHairMeshes.TieGlaze(fallback), Tone.Red);
        }

        void AddHairMesh(CandyPlayerRig rig, string name, Mesh mesh, Material material, Tone tone)
        {
            var go = new GameObject("Visual - " + name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(rig.HeadAnchor, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (approvedOriginal)
            {
                go.transform.localPosition = Vector3.up * .028f;
                go.transform.localScale = new Vector3(1.035f, .965f, 1.035f);
            }
            pieces.Add(new Piece { renderer = renderer, tone = tone, bone = 1 });
        }
        void Hair(CandyPlayerRig rig,AvatarHair hair)
        {
            Add(rig,"hair "+hair,1,Tone.Hair,b=>{
                // Every cut starts from a cap that hugs the scalp: a dome on top and, for longer styles, a soft wrap down the back.
                void Cap(float height,bool nape)
                {
                    b.Sphere(new Vector3(0,.12f,-.03f),new Vector3(.236f,height,.238f));
                    if(nape)b.Sphere(new Vector3(0,-.02f,-.075f),new Vector3(.228f,.19f,.205f));
                }
                if(hair==AvatarHair.Dreadlocks)
                {
                    Cap(.15f,true);
                    for(int i=0;i<14;i++){float a=i*2.399963f;float z=Mathf.Sin(a);if(z>.55f)continue;b.Cone(new Vector3(Mathf.Cos(a)*.19f,.12f,z*.17f-.02f),new Vector3(Mathf.Cos(a)*.245f,-.26f,z*.22f-.04f),.034f,.026f,10);}
                    return;
                }
                if(hair==AvatarHair.Pompadour){Cap(.15f,false);b.Sphere(new Vector3(0,.27f,.09f),new Vector3(.16f,.13f,.18f),Quaternion.Euler(-18,0,0));return;}
                if(hair==AvatarHair.LibertySpikes){Cap(.14f,false);for(int i=0;i<7;i++){float a=i*Mathf.PI/3.5f;b.Cone(new Vector3(Mathf.Cos(a)*.13f,.20f,Mathf.Sin(a)*.13f),new Vector3(Mathf.Cos(a)*.32f,.50f,Mathf.Sin(a)*.32f),.06f,0,10);}return;}
                if(hair==AvatarHair.Spikes){Cap(.14f,false);for(int i=0;i<13;i++){float a=i*2.4f;b.Cone(new Vector3(Mathf.Cos(a)*.16f,.19f,Mathf.Sin(a)*.14f),new Vector3(Mathf.Cos(a)*.21f,.30f+(i%3)*.035f,Mathf.Sin(a)*.18f),.07f,0,10);}return;}
                bool shortCut=hair==AvatarHair.Buzz||hair==AvatarHair.CrewCut;
                Cap(shortCut?.135f:.15f,!shortCut);
                if(hair==AvatarHair.Afro||hair==AvatarHair.Curls){for(int i=0;i<18;i++){float a=i*2.4f;b.Sphere(new Vector3(Mathf.Cos(a)*.21f,.13f+(i%3)*.055f,Mathf.Sin(a)*.20f),Vector3.one*(hair==AvatarHair.Afro?.115f:.065f));}}
                if(hair==AvatarHair.Bob||hair==AvatarHair.LongWaves||hair==AvatarHair.Braids){for(int s=-1;s<=1;s+=2)for(int i=0;i<(hair==AvatarHair.LongWaves?7:4);i++)b.Sphere(new Vector3(s*(.21f+(hair==AvatarHair.LongWaves?Mathf.Sin(i*1.5f)*.025f:0)),.12f-i*.075f,-.055f),new Vector3(.065f,.08f,.17f));}
                if(hair==AvatarHair.Ponytail||hair==AvatarHair.TwinTails||hair==AvatarHair.Braids){for(int s=-1;s<=1;s+=2){float x=hair==AvatarHair.Ponytail?0:s*.23f;b.Sphere(new Vector3(x,.035f,-.23f),new Vector3(.07f,.21f,.08f));b.Sphere(new Vector3(x,.20f,-.22f),Vector3.one*.04f);if(x==0)break;}}
                if(hair==AvatarHair.Bun)b.Sphere(new Vector3(0,.31f,-.07f),Vector3.one*.11f);
                if(hair==AvatarHair.SidePart)b.Sphere(new Vector3(-.08f,.23f,.07f),new Vector3(.16f,.085f,.14f));
            });
        }
        void ShadePiecesSince(int first)
        {
            for (int i = first; i < pieces.Count; i++)
                if (!pieces[i].headgear) pieces[i].cosmeticShade = true;
        }

        void AddHeadgear(CandyPlayerRig rig, CandyHeadgearMeshes.Item item, int bone = 1, float zOffset = 0f,
            bool useCosmeticShade = true)
        {
            foreach (var (mesh, finish) in CandyHeadgearMeshes.Get(item))
            {
                var part = new GameObject("Visual - " + item, typeof(MeshFilter), typeof(MeshRenderer));
                part.transform.SetParent(rig.AppearanceBone(bone), false);
                part.transform.localPosition = new Vector3(0, 0, zOffset);
                if (CandySkinFit.PetiteHat(appearance.skin) &&
                    item is CandyHeadgearMeshes.Item.Crown or CandyHeadgearMeshes.Item.TopHat or CandyHeadgearMeshes.Item.PartyHat)
                {
                    float size = item == CandyHeadgearMeshes.Item.TopHat ? .50f : .62f;
                    part.transform.localScale = Vector3.one * size;
                    part.transform.localPosition += Vector3.up * (.214f - .17f * size);
                }
                part.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = CandyHairMeshes.Glaze(rig.bodyRenderer.sharedMaterial);
                pieces.Add(new Piece
                {
                    renderer = renderer, bone = bone, headgear = true, finish = finish,
                    cosmeticShade = useCosmeticShade && CandyHeadgearMeshes.UsesCosmeticShade(item, finish)
                });
            }
        }

        void BuildGlasses(CandyPlayerRig rig)
        {
            var kind = appearance.eyewear;
            bool classic = (appearance.accessories & AvatarAccessory.Glasses) != 0;
            if (kind == 0 && !classic) return;
            if (kind is AvatarEyewear.Visor or AvatarEyewear.VRVisor or AvatarEyewear.SkiGoggles or AvatarEyewear.CyberEye)
            {
                AddHeadgear(rig, kind == AvatarEyewear.CyberEye ? CandyHeadgearMeshes.Item.CyberEye :
                    CandyHeadgearMeshes.Item.Visor);
                return;
            }
            bool mono = kind == AvatarEyewear.Monocle;
            int first = mono ? 1 : -1;
            Add(rig, "eyewear " + kind, 1, Tone.Dark, b =>
            {
                for (int side = first; side <= 1; side += 2)
                {
                    var loop = new Vector3[60];
                    for (int i = 0; i < loop.Length; ++i)
                    {
                        float a = i * 2 * Mathf.PI / loop.Length;
                        float x = Mathf.Cos(a), y = Mathf.Sin(a);
                        float u = x * .081f, v = y * .078f;
                        switch (kind)
                        {
                            case AvatarEyewear.Square:
                            case AvatarEyewear.Shutter:
                                u = .084f * Mathf.Sign(x) * Mathf.Sqrt(Mathf.Abs(x));
                                v = .060f * Mathf.Sign(y) * Mathf.Sqrt(Mathf.Abs(y));
                                break;
                            case AvatarEyewear.Star:
                                float r = .074f + .021f * Mathf.Sin(5 * a);
                                u = r * x; v = r * y;
                                break;
                            case AvatarEyewear.Heart:
                                u = .087f * x * x * x;
                                v = .005f * (13 * y + 5 * Mathf.Cos(2*a) + 2 * Mathf.Sin(3*a) - Mathf.Cos(4*a));
                                break;
                            case AvatarEyewear.Aviator:
                                u *= 1 + .12f * y; v = .070f * y - .011f * side * x - .008f;
                                break;
                            case AvatarEyewear.CatEye:
                                u *= 1 + .13f * y; v = .055f * y + .05f * Mathf.Pow(Mathf.Max(0, side*x), 3);
                                break;
                            case AvatarEyewear.HalfMoon: v *= y > 0 ? .2f : .86f; break;
                        }
                        loop[i] = new Vector3(side*.101f + u, .025f + v, .248f - side*u*.22f);
                    }
                    b.Rim(loop, classic ? .016f : kind == AvatarEyewear.Aviator ? .008f : .011f);
                    if (kind == AvatarEyewear.Shutter)
                        for (int j = -2; j <= 2; ++j)
                            b.Beam(new Vector3(side*.021f,.025f+j*.019f,.266f), new Vector3(side*.18f,.025f+j*.019f,.23f),.005f);
                    if (mono) continue;
                    var hinge = new Vector3(side*.198f,.026f,.222f);
                    b.Beam(new Vector3(side*.164f,.026f,.235f), hinge,.01f);
                    b.Beam(hinge, new Vector3(side*.229f,.026f,.053f),.009f);
                    b.Beam(new Vector3(side*.229f,.026f,.053f), new Vector3(side*.22f,-.006f,-.068f),.009f);
                }
                if (kind == AvatarEyewear.Aviator)
                    b.Beam(new Vector3(-.08f,.086f,.251f), new Vector3(.08f,.086f,.251f), .005f);
            });
            Add(rig, "eyewear trim " + kind, 1, Tone.Yellow, b =>
            {
                if (!mono)
                    b.Beam(new Vector3(-.05f,.025f,.259f), new Vector3(.05f,.025f,.259f),.008f);
                else
                    b.Beam(new Vector3(.182f,.025f,.23f), new Vector3(.193f,-.132f,.207f),.004f);
                for (int side = first; side <= 1; side += 2)
                    b.Sphere(new Vector3(side*.188f,.025f,.232f),Vector3.one*.012f);
            });
            if (kind is AvatarEyewear.RoundSunglasses or AvatarEyewear.SafetyGoggles)
                Add(rig, "eyewear lenses " + kind, 1, kind == AvatarEyewear.SafetyGoggles ? Tone.Blue : Tone.Dark,
                    b => { for (int s = -1; s <= 1; s += 2)
                        b.Sphere(new Vector3(s*.101f,.025f,.245f),new Vector3(.08f,.077f,.019f)); });
        }

        void BuildClothes(CandyPlayerRig rig)
        {
            var clothes=appearance.clothing;
            if((clothes&AvatarClothing.MonkRobe)!=0)
            {
                Robe(rig,"monk robes",Tone.Brown);
                Band(rig,"monk rope belt",Tone.Yellow,.045f,false,.80f,.865f);
                Add(rig,"monk rope knot",0,Tone.Yellow,b=>{b.Sphere(new Vector3(.10f,.80f,.17f),Vector3.one*.04f);b.Cone(new Vector3(.10f,.79f,.17f),new Vector3(.11f,.60f,.19f),.022f,.016f,8);});
                Add(rig,"monk soft cowl",0,Tone.Brown,b=>b.Ring(new Vector3(0,1.34f,0),.17f,.06f,Quaternion.Euler(90,0,0),new Vector2(1,.86f)));
            }
            if((clothes&AvatarClothing.Diaper)!=0)
            {
                FittedPatch(rig,"white diaper",Tone.White,.034f,"diaper",(p,n,bone)=>(bone==0||bone==8||bone==11)&&p.y>.54f&&p.y<.78f&&(bone==0||p.y>.58f));
                Add(rig,"diaper tabs",0,Tone.Yellow,b=>{for(int sd=-1;sd<=1;sd+=2)b.Box(new Vector3(sd*.15f,.74f,.15f),new Vector3(.07f,.04f,.025f));});
            }
            if((clothes&AvatarClothing.FootballPads)!=0)
            {
                FittedPatch(rig,"football chest pads",Tone.Silver,.045f,"pads",(p,n,bone)=>bone==0&&p.y>.96f&&p.y<1.31f);
                for(int s=0;s<2;s++)Ball(rig,"football shoulder pad "+s,s==0?2:5,Tone.White,new Vector3(0,.035f,0),new Vector3(.125f,.105f,.125f));
            }
            if ((clothes & AvatarClothing.HockeyHelmet) != 0)
                AddHeadgear(rig, CandyHeadgearMeshes.Item.HockeyHelmet);
            if ((clothes & AvatarClothing.FootballHelmet) != 0)
                AddHeadgear(rig, CandyHeadgearMeshes.Item.FootballHelmet);
            if((clothes&AvatarClothing.GrassSkirt)!=0)Add(rig,"grass skirt",0,Tone.Green,b=>{
                for(int row=0;row<2;row++)for(int i=0;i<20;i++)
                {
                    float a=(i+row*.5f)*Mathf.PI*2/20;var o=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));var t=new Vector3(-Mathf.Sin(a),0,Mathf.Cos(a));
                    var top=new Vector3(0,.78f-row*.025f,0)+new Vector3(o.x*.19f,0,o.z*.165f);var bottom=new Vector3(0,.42f-row*.05f,0)+new Vector3(o.x*.285f,0,o.z*.25f);
                    b.Pillow(top+t*.035f,top-t*.035f,bottom+t*.05f,bottom-t*.05f,.02f,.0f,.0f,2,4);
                }
                b.Ring(new Vector3(0,.78f,0),.2f,.025f,Quaternion.Euler(90,0,0),new Vector2(1,.86f));
            });
            if((clothes&AvatarClothing.Tuxedo)!=0)
            {
                Jacket(rig,"tux jacket",Tone.Dark);
                FittedPatch(rig,"tux shirt",Tone.White,.032f,"shirt",(p,n,bone)=>bone==0&&n.z>.2f&&Mathf.Abs(p.x)<.075f&&p.y>.93f&&p.y<1.30f);
                Pants(rig,"tux pants",Tone.Dark);
            }
            if ((clothes & (AvatarClothing.Tuxedo | AvatarClothing.BowTie)) != 0)
            {
                var anchor = SurfacePoint(rig, Mathf.PI * .5f, 1.25f, out _);
                float offset = anchor.z + ((clothes & AvatarClothing.Tuxedo) != 0 ? .05f : .03f) - .17f;
                AddHeadgear(rig, CandyHeadgearMeshes.Item.BowTie, 0, offset, (clothes & AvatarClothing.BowTie) != 0);
            }
            if ((clothes & AvatarClothing.Hoodie) != 0) BuildHoodie(rig);
        }

        void BuildHoodie(CandyPlayerRig rig)
        {
            FittedGarment(rig,"hoodie",Tone.Purple,false,cosmeticShade:true);
            int start = pieces.Count;
            Band(rig,"hoodie hem",Tone.Purple,.041f,false,.73f,.80f);
            Add(rig,"hoodie folded hood",0,Tone.Purple,CandyHoodieVisuals.FoldedHood);
            Add(rig,"hoodie kangaroo pocket",0,Tone.Purple,CandyHoodieVisuals.Pocket);
            ShadePiecesSince(start);
            Add(rig,"hoodie lining and pocket openings",0,Tone.Dark,CandyHoodieVisuals.Lining);
            Add(rig,"hoodie drawstrings",0,Tone.Cream,CandyHoodieVisuals.Drawstrings);
        }

        void BuildExpandedClothes(CandyPlayerRig rig)
        {
            var clothes=appearance.clothing;
            if((clothes&AvatarClothing.BomberJacket)!=0)
            {
                Jacket(rig,"bomber jacket",Tone.Brown);
                FittedPatch(rig,"bomber zip",Tone.Silver,.034f,"zip",(p,n,bone)=>bone==0&&n.z>.1f&&Mathf.Abs(p.x)<.013f&&p.y>.74f&&p.y<1.27f);
                Band(rig,"bomber knit hem",Tone.Dark,.032f,false,.73f,.79f);
            }
            if((clothes&AvatarClothing.SailorShirt)!=0)
            {
                Jacket(rig,"sailor shirt",Tone.White);
                Add(rig,"sailor collar",0,Tone.Blue,CandyAccessoryMeshes.SailorCollar);
            }
            if((clothes&AvatarClothing.Overalls)!=0)
            {
                Pants(rig,"denim overalls",Tone.Blue);
                Add(rig,"overall bib",0,Tone.Blue,CandyAccessoryMeshes.OverallBib);
                for(int sd=-1;sd<=1;sd+=2)Ball(rig,"overall button "+sd,0,Tone.Yellow,new Vector3(sd*.10f,1.05f,SurfacePoint(rig,Mathf.PI*.5f,1.05f,out _).z+.045f),Vector3.one*.022f);
            }
            if((clothes&AvatarClothing.PufferVest)!=0)
            {
                Jacket(rig,"puffer vest",Tone.Primary);
                Band(rig,"quilted vest seams",Tone.Dark,.036f,false,.80f,.825f,.88f,.905f,.96f,.985f,1.04f,1.065f,1.12f,1.145f,1.20f,1.225f);
            }
            if((clothes&AvatarClothing.RoyalMantle)!=0)
            {
                int mantleStart = pieces.Count;
                Cape(rig,"royal velvet mantle",Tone.Purple,false);
                ShadePiecesSince(mantleStart);
                Add(rig,"royal white collar",0,Tone.White,b=>{b.Ring(new Vector3(0,1.29f,0),.215f,.055f,Quaternion.Euler(90,0,0),new Vector2(1,.84f));});
            }
        }
        static readonly Dictionary<Tone,Material> armorSurfaces=new Dictionary<Tone,Material>();
                static Material ArmorSurface(Tone tone)
        {
            if(armorSurfaces.TryGetValue(tone,out var cached))return cached;
            // Candy armor: smooth glossy plastic shells. The colour comes from the palette, so it stays warm and playful.
            var material=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Candy plastic armor "+tone,enableInstancing=true};material.SetFloat("_Metallic",0);material.SetFloat("_Smoothness",tone==Tone.Dark?.62f:.93f);
            if(tone==Tone.Glow){material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",new Color(1,.78f,.30f)*1.3f);}armorSurfaces[tone]=material;return material;
        }
        // Plates are built from separate triangles; sharing normals at matching points turns them from faceted to rounded.
        static void WeldNormals(Mesh mesh)
        {
            var vertices=mesh.vertices;var normals=mesh.normals;var sums=new Dictionary<Vector3Int,Vector3>();const float grid=20000f;
            Vector3Int Key(Vector3 v)=>new Vector3Int(Mathf.RoundToInt(v.x*grid),Mathf.RoundToInt(v.y*grid),Mathf.RoundToInt(v.z*grid));
            for(int i=0;i<vertices.Length;i++){var k=Key(vertices[i]);sums[k]=sums.TryGetValue(k,out var sum)?sum+normals[i]:normals[i];}
            for(int i=0;i<vertices.Length;i++)normals[i]=sums[Key(vertices[i])].normalized;
            mesh.normals=normals;
        }
        static Color ArmorColor(Tone tone,Color primary,bool teamed)
        {
            switch(tone){case Tone.Dark:return teamed?primary*.35f:new Color(.34f,.14f,.09f);case Tone.Silver:return new Color(1,.92f,.78f);case Tone.Glow:return new Color(1,.82f,.35f);}
            return Color.clear;
        }
        void ArmorPart(CandyPlayerRig rig,string id,int bone,Tone tone,System.Func<Mesh> create)
        {
            string key="Detailed armor - "+id;if(!meshes.TryGetValue(key,out var mesh)){mesh=create();mesh.name=key;mesh.RecalculateTangents();mesh.RecalculateBounds();meshes[key]=mesh;}
            var go=new GameObject(key,typeof(MeshFilter),typeof(MeshRenderer));go.transform.SetParent(rig.AppearanceBone(bone),false);go.GetComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.GetComponent<MeshRenderer>();renderer.sharedMaterial=ArmorSurface(tone);pieces.Add(new Piece{renderer=renderer,tone=tone,bone=bone,armor=true});
        }
        void ArmorBall(CandyPlayerRig rig,string id,int bone,Tone tone,Vector3 p,Vector3 radii)
        {
            ArmorPart(rig,id,bone,tone,()=>{var mesh=Instantiate(Resources.GetBuiltinResource<Mesh>("Sphere.fbx"));var vertices=mesh.vertices;var normals=new Vector3[vertices.Length];var center=mesh.bounds.center;
                for(int i=0;i<vertices.Length;i++){var n=(vertices[i]-center).normalized;vertices[i]=p+Vector3.Scale(n,radii);normals[i]=new Vector3(n.x/radii.x,n.y/radii.y,n.z/radii.z).normalized;}mesh.vertices=vertices;mesh.normals=normals;return mesh;});
        }
        void ArmorPlate(CandyPlayerRig rig,string id,int bone,Tone tone,float z,float depth,params Vector2[] outline)
        {
            ArmorPart(rig,id,bone,tone,()=>{
                float area=0;Vector2 center=Vector2.zero;for(int i=0;i<outline.Length;i++){var a=outline[i];var b=outline[(i+1)%outline.Length];area+=a.x*b.y-b.x*a.y;center+=a;}center/=outline.Length;if(area<0)System.Array.Reverse(outline);
                var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();var rings=new Vector3[4,outline.Length];float bevel=Mathf.Min(.008f,depth*.22f);
                for(int r=0;r<4;r++)for(int i=0;i<outline.Length;i++){var p=outline[i];if(r==0||r==3)p+=(center-p).normalized*bevel;float d=r==0?-depth*.5f:r==1?-depth*.5f+bevel:r==2?depth*.5f-bevel:depth*.5f;float sculpt=0;rings[r,i]=new Vector3(p.x,p.y,z+d+sculpt);}
                void Tri(Vector3 a,Vector3 b,Vector3 c){int i=vertices.Count;vertices.AddRange(new[]{a,b,c});uv.AddRange(new[]{new Vector2(a.x*3,a.y*3),new Vector2(b.x*3,b.y*3),new Vector2(c.x*3,c.y*3)});triangles.AddRange(new[]{i,i+1,i+2});}
                for(int i=1;i<outline.Length-1;i++){Tri(rings[0,0],rings[0,i+1],rings[0,i]);Tri(rings[3,0],rings[3,i],rings[3,i+1]);}
                for(int r=0;r<3;r++)for(int i=0;i<outline.Length;i++){int j=(i+1)%outline.Length;Tri(rings[r,i],rings[r,j],rings[r+1,j]);Tri(rings[r,i],rings[r+1,j],rings[r+1,i]);}
                var mesh=new Mesh();mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();WeldNormals(mesh);return mesh;
            });
        }
        void ArmorRing(CandyPlayerRig rig,string id,int bone,Tone tone,Vector3 p,float radius,float thickness,Quaternion rotation,Vector3 scale)
        {
            ArmorPart(rig,id,bone,tone,()=>{
                const int sides=48,tube=10;var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
                for(int i=0;i<=sides;i++)for(int j=0;j<=tube;j++){float a=i*Mathf.PI*2/sides,b=j*Mathf.PI*2/tube;var n=new Vector3(Mathf.Cos(a)*Mathf.Cos(b),Mathf.Sin(a)*Mathf.Cos(b),Mathf.Sin(b));vertices.Add(p+rotation*Vector3.Scale(new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*radius+n*thickness,scale));normals.Add(rotation*new Vector3(n.x/scale.x,n.y/scale.y,n.z/scale.z).normalized);uv.Add(new Vector2(i/(float)sides,j/(float)tube));if(i<sides&&j<tube){int v=i*(tube+1)+j,w=v+tube+1;triangles.AddRange(new[]{v,w,v+1,v+1,w,w+1});}}
                return new Mesh{vertices=vertices.ToArray(),normals=normals.ToArray(),uv=uv.ToArray(),triangles=triangles.ToArray()};
            });
        }
        void BuildArmor(CandyPlayerRig rig)
        {
            ArmorBall(rig,"flexible torso undersuit",0,Tone.Dark,new Vector3(0,1.00f,0),new Vector3(.245f,.35f,.18f));
            ArmorBall(rig,"continuous chest shell",0,Tone.Armor,new Vector3(0,1.16f,0),new Vector3(.245f,.206f,.185f));
            foreach(float side in new[]{-1f,1f})
            {
                ArmorPlate(rig,"sculpted pectoral "+side,0,Tone.Armor,.180f,.055f,new Vector2(side*.020f,1.29f),new Vector2(side*.185f,1.32f),new Vector2(side*.238f,1.23f),new Vector2(side*.185f,1.10f),new Vector2(side*.035f,1.08f));
                foreach(float y in new[]{1.13f,1.27f})ArmorBall(rig,"chest recessed fastener "+side+y,0,Tone.Silver,new Vector3(side*.17f,y,.211f),new Vector3(.005f,.005f,.002f));
                ArmorPlate(rig,"collar inlay "+side,0,Tone.Silver,.166f,.018f,new Vector2(side*.055f,1.33f),new Vector2(side*.17f,1.35f),new Vector2(side*.21f,1.30f),new Vector2(side*.09f,1.29f));
            }
            for(int i=0;i<4;i++)
            {
                float y=.77f+i*.078f,w=.155f+i*.009f;
                ArmorPlate(rig,"overlapping abdominal plate "+i,0,Tone.Armor,.197f,.043f,new Vector2(-w,y+.053f),new Vector2(w,y+.053f),new Vector2(w*.83f,y-.008f),new Vector2(-w*.83f,y-.008f));
                ArmorPlate(rig,"rear spinal plate "+i,0,Tone.Silver,-.166f,.025f,new Vector2(-.075f,y+.040f),new Vector2(.075f,y+.040f),new Vector2(.060f,y-.010f),new Vector2(-.060f,y-.010f));
            }
            ArmorBall(rig,"flexible waist seal",0,Tone.Dark,new Vector3(0,.706f,0),new Vector3(.222f,.115f,.165f));
            ArmorBall(rig,"fitted hip shell",0,Tone.Armor,new Vector3(0,.65f,0),new Vector3(.205f,.115f,.15f));
            ArmorRing(rig,"collar seal",0,Tone.Silver,new Vector3(0,1.34f,0),.127f,.012f,Quaternion.Euler(90,0,0),new Vector3(1,1,1));
            ArmorRing(rig,"reactor machined housing",0,Tone.Dark,new Vector3(0,1.17f,.213f),.066f,.010f,Quaternion.identity,Vector3.one);
            ArmorRing(rig,"reactor polished retaining rim",0,Tone.Silver,new Vector3(0,1.17f,.227f),.055f,.006f,Quaternion.identity,Vector3.one);
            ArmorBall(rig,"chest reactor luminous core",0,Tone.Glow,new Vector3(0,1.17f,.229f),new Vector3(.049f,.049f,.008f));
            ArmorBall(rig,"helmet outer shell",1,Tone.Armor,new Vector3(0,.015f,-.035f),new Vector3(.280f,.275f,.280f));
            ArmorPlate(rig,"angular silver faceplate",1,Tone.Silver,.255f,.080f,new Vector2(-.169f,.11f),new Vector2(-.11f,.185f),new Vector2(.11f,.185f),new Vector2(.169f,.11f),new Vector2(.155f,-.090f),new Vector2(.065f,-.172f),new Vector2(-.065f,-.172f),new Vector2(-.155f,-.090f));
            ArmorPlate(rig,"helmet brow crown",1,Tone.Armor,.283f,.035f,new Vector2(-.055f,.20f),new Vector2(.055f,.20f),new Vector2(.038f,.105f),new Vector2(-.038f,.105f));
            foreach(float side in new[]{-1f,1f})
            {
                ArmorPlate(rig,"eye recess "+side,1,Tone.Dark,.298f,.012f,new Vector2(side*.020f,.057f),new Vector2(side*.149f,.079f),new Vector2(side*.145f,.035f),new Vector2(side*.027f,.030f));
                ArmorPlate(rig,"bright optical slit "+side,1,Tone.Glow,.307f,.006f,new Vector2(side*.032f,.052f),new Vector2(side*.137f,.068f),new Vector2(side*.133f,.043f),new Vector2(side*.037f,.037f));
                ArmorBall(rig,"helmet hinge "+side,1,Tone.Silver,new Vector3(side*.252f,-.01f,-.038f),new Vector3(.018f,.063f,.063f));
            }
            ArmorPlate(rig,"chin armor",1,Tone.Armor,.260f,.035f,new Vector2(-.092f,-.134f),new Vector2(.092f,-.134f),new Vector2(.062f,-.19f),new Vector2(-.062f,-.19f));
            for(int i=0;i<3;i++)ArmorPlate(rig,"helmet breathing slot "+i,1,Tone.Dark,.298f,.004f,new Vector2(-.045f,-.087f-i*.010f),new Vector2(.045f,-.087f-i*.010f),new Vector2(.045f,-.091f-i*.010f),new Vector2(-.045f,-.091f-i*.010f));
            for(int side=0;side<2;side++)
            {
                int upper=side==0?2:5,thigh=side==0?8:11,palm=side==0?4:7,foot=side==0?10:13;
                ArmorBall(rig,"shoulder pauldron "+side,upper,Tone.Armor,new Vector3(0,.025f,0),new Vector3(.133f,.109f,.135f));
                for(int j=0;j<2;j++)
                {
                    ArmorBall(rig,"arm joint undersleeve "+side+j,upper+j,Tone.Dark,new Vector3(0,.143f,0),new Vector3(.080f,.128f,.080f));
                    ArmorBall(rig,"articulated arm plate "+side+j,upper+j,j==0?Tone.Silver:Tone.Armor,new Vector3(0,.143f,.018f),new Vector3(.083f,.108f,.085f));
                    ArmorRing(rig,"arm cuff "+side+j,upper+j,Tone.Silver,new Vector3(0,.210f,0),.070f,.006f,Quaternion.Euler(90,0,0),Vector3.one);
                    ArmorBall(rig,"leg joint undersleeve "+side+j,thigh+j,Tone.Dark,new Vector3(0,.145f,0),new Vector3(.105f,.164f,.100f));
                    ArmorBall(rig,"articulated leg plate "+side+j,thigh+j,j==0?Tone.Silver:Tone.Armor,new Vector3(0,.150f,.015f),new Vector3(.100f,.116f,.099f));
                    ArmorPlate(rig,"shin and thigh facing "+side+j,thigh+j,Tone.Armor,.124f,.025f,new Vector2(-.065f,.246f),new Vector2(.065f,.246f),new Vector2(.076f,.091f),new Vector2(0,.035f),new Vector2(-.076f,.091f));
                    foreach(float x in new[]{-.048f,.048f})ArmorBall(rig,"leg recessed fastener "+side+j+x,thigh+j,Tone.Silver,new Vector3(x,.222f,.138f),new Vector3(.004f,.004f,.002f));
                    for(int rib=0;rib<3;rib++)ArmorRing(rig,"joint rib "+side+j+rib,upper+j,Tone.Dark,new Vector3(0,.018f+rib*.012f,0),.068f,.003f,Quaternion.Euler(90,0,0),Vector3.one);
                }
                ArmorBall(rig,"sealed knee joint "+side,thigh+1,Tone.Dark,Vector3.zero,new Vector3(.111f,.077f,.106f));
                ArmorBall(rig,"knee cup "+side,thigh+1,Tone.Armor,new Vector3(0,.012f,.061f),new Vector3(.084f,.070f,.062f));
                ArmorBall(rig,"armored boot "+side,foot,Tone.Armor,new Vector3(0,0,.050f),new Vector3(.108f,.090f,.17f));
                ArmorBall(rig,"boot grip sole "+side,foot,Tone.Dark,new Vector3(0,-.063f,.052f),new Vector3(.109f,.028f,.166f));
                ArmorBall(rig,"hand shell "+side,palm,Tone.Armor,new Vector3(0,.020f,.030f),new Vector3(.061f,.039f,.080f));
                ArmorBall(rig,"gauntlet palm seal "+side,palm,Tone.Dark,new Vector3(0,-.010f,.035f),new Vector3(.058f,.023f,.082f));
                for(int finger=0;finger<4;finger++)ArmorBall(rig,"knuckle plate "+side+finger,palm,Tone.Silver,new Vector3(-.039f+finger*.026f,.033f,.079f),new Vector3(.012f,.015f,.023f));
                Emitter(rig,"armor palm emitter "+side,palm,new Vector3(0,-.031f,.025f),side==0?0:1);
                Emitter(rig,"armor sole emitter "+side,foot,new Vector3(0,-.085f,.055f),side==0?2:3);
            }
            // Back-mounted cooling and power modules stay tight to the existing torso.
            foreach(float side in new[]{-1f,1f})
            {
                ArmorBall(rig,"back power pod "+side,0,Tone.Armor,new Vector3(side*.135f,1.16f,-.145f),new Vector3(.065f,.15f,.075f));
                for(int i=0;i<5;i++)ArmorPlate(rig,"back cooling louver "+side+i,0,Tone.Dark,-.215f,.013f,new Vector2(side*.135f-.043f,1.09f+i*.027f),new Vector2(side*.135f+.043f,1.09f+i*.027f),new Vector2(side*.135f+.043f,1.098f+i*.027f),new Vector2(side*.135f-.043f,1.098f+i*.027f));
            }
        }

        void Emitter(CandyPlayerRig rig,string id,int bone,Vector3 position,int index)
        {
            ArmorRing(rig,id+" outer machined rim",bone,Tone.Dark,position,.033f,.005f,Quaternion.Euler(90,0,0),Vector3.one);
            ArmorRing(rig,id+" bright nozzle rim",bone,Tone.Silver,position+Vector3.down*.003f,.026f,.003f,Quaternion.Euler(90,0,0),Vector3.one);
            ArmorBall(rig,id+" luminous core",bone,Tone.Glow,position+Vector3.down*.005f,new Vector3(.022f,.004f,.022f));
            MountArmorEmitter(rig,id,bone,position,index);
        }

        void MountArmorEmitter(CandyPlayerRig rig,string id,int bone,Vector3 position,int index)
        {
            var anchor=new GameObject(id+" jet origin").transform;anchor.SetParent(rig.AppearanceBone(bone),false);anchor.localPosition=position;anchor.localRotation=Quaternion.LookRotation(Vector3.down,Vector3.forward);
            if(index==0)LeftPalmEmitter=anchor;else if(index==1)RightPalmEmitter=anchor;else if(index==2)LeftSoleEmitter=anchor;else RightSoleEmitter=anchor;
        }
        static readonly Unity.Profiling.ProfilerMarker PalettePoseMarker = new("DJ.Avatar.Palette");

        public void RefreshPalette(CandyPlayerRig rig)
        {
            var actor=rig.GetComponentInParent<IModeActor>();
            RefreshPalette(rig,actor,actor!=null?ModeActorRuleView.Read(MatchRuntime.Current,actor.gameObject):null);
        }

        internal void RefreshPalette(CandyPlayerRig rig, IModeActor actor, ModeActorRuleView? rules)
        {
            using var measurement = PalettePoseMarker.Auto();
            properties??=new MaterialPropertyBlock();
            bool teamed=actor!=null&&actor.Team>=0&&rules is ModeActorRuleView view&&(view.mode==GameModeKind.Demo&&view.teamCount>=2||view.mode==GameModeKind.CaptureFlag||view.mode==GameModeKind.TeamTickets||view.mode==GameModeKind.BlockControl||view.mode==GameModeKind.Vip);
            ApplyColors(rig, teamed ? actor.Color : (Color?)null);
        }

        Color NaturalColor(Color player)
        {
            if (approvedOriginal) return skinPrimary;
            if (appearance.skin > AvatarSkin.Vampire) return ExpandedSkinColor(appearance.skin);
            return appearance.skin switch
            {
                AvatarSkin.Snowman or AvatarSkin.Vampire => Color.white,
                AvatarSkin.Frankenstein or AvatarSkin.Witch => new Color(.34f,.73f,.30f),
                AvatarSkin.Penguin or AvatarSkin.JackOLantern => new Color(.025f,.03f,.05f),
                _ => player
            };
        }

        void ApplyColors(CandyPlayerRig rig, Color? team)
        {
            bool teamed = team.HasValue;
            if (approvedOriginal) RefreshApprovedSkin(rig, team);
            Color primary = team ?? NaturalColor(rig.BaseAppearanceColor);
            Color playerColor = appearance.poweredArmor ? rig.BaseAppearanceColor : primary;
            if (primary == Primary && teamed == lastTeamed) return;
            Primary = primary;
            lastTeamed = teamed;
            bool useShade = appearance.hairShade != AvatarHairShade.Original;
            Color shade = useShade ? CandyCosmeticShade.PlayerShade(playerColor, appearance.hairShade) : default;
            bool poweredArmor = appearance.poweredArmor;
            Color armorNormal = team ?? playerColor;
            Color armorDark = poweredArmor ? CandyCosmeticShade.PlayerShade(armorNormal, AvatarHairShade.Dark) : default;
            Color armorLight = poweredArmor ? CandyCosmeticShade.PlayerShade(armorNormal, AvatarHairShade.Light) : default;
            if (!approvedOriginal) rig.ApplyBodyPalette(teamed&&appearance.skin==AvatarSkin.Penguin?primary*.10f:primary);
            if (TryGetComponent<CandyAvatarAttachments>(out var mounts))
                mounts.TintAttachments(rig, primary);
            foreach(var p in pieces)
            {
                if(!p.renderer)continue;
                var material=p.renderer.sharedMaterial;
                if (p.headgear)
                {
                    Color finish = useShade && p.cosmeticShade ? shade : p.finish == Color.clear ? primary : p.finish;
                    CandyHeadgearMeshes.ApplyFinish(p.renderer, properties, finish);
                    continue;
                }
                if (CandyHairMeshes.IsHairMaterial(material))
                {
                    // Old saves use Original. Loose hair always takes its color from the candy body.
                    CandyHairMeshes.ApplyShade(p.renderer, properties,
                        CandyCosmeticShade.PlayerShade(playerColor, appearance.hairShade));
                    continue;
                }
                if (CandyHairMeshes.IsTieMaterial(material)) continue;
                if(p.materialIndex<0)p.renderer.GetPropertyBlock(properties);
                else p.renderer.GetPropertyBlock(properties,p.materialIndex);
                Color color;
                if (p.armor && poweredArmor)
                {
                    color = p.tone switch
                    {
                        Tone.Dark => armorDark,
                        Tone.Silver or Tone.Glow => armorLight,
                        _ => armorNormal,
                    };
                }
                else
                    color = useShade&&p.cosmeticShade ? shade : p.eyewear && p.tone == Tone.Dark ?
                        new Color(.055f,.036f,.115f) : p.armor ? ArmorColor(p.tone,primary,teamed) : Color.clear;
                if(color==Color.clear)color=ColorFor(p.tone,primary,teamed);
                float smoothness=p.eyewear ? .89f : p.molded?(rig.style?rig.style.smoothness:.78f):
                    p.tone==Tone.Armor||p.tone==Tone.Silver?.88f:.52f;
                properties.SetColor("_BaseColor",color);
                properties.SetFloat("_Metallic",p.armor?material.GetFloat("_Metallic"):p.tone==Tone.Armor?.75f:p.tone==Tone.Silver?.85f:0);
                properties.SetFloat("_Smoothness",p.armor?material.GetFloat("_Smoothness"):smoothness);
                properties.SetColor("_EmissionColor",p.tone==Tone.Glow?color*2:Color.black);
                if(p.materialIndex<0)p.renderer.SetPropertyBlock(properties);
                else p.renderer.SetPropertyBlock(properties,p.materialIndex);
            }
        }
        Color ColorFor(Tone tone,Color primary,bool teamed)
        {
            bool skinTeam=teamed&&appearance.skin!=AvatarSkin.Default;
            switch(tone){case Tone.Green:return skinTeam?primary:new Color(.16f,.55f,.08f);case Tone.Primary:return appearance.skin==AvatarSkin.Penguin&&!teamed?Color.white:primary;
                case Tone.Dark:return teamed?primary*.16f:new Color(.035f,.035f,.05f);
                case Tone.White:return skinTeam?primary:Color.white;
                case Tone.Hair:return CandyCosmeticShade.PlayerShade(primary,appearance.hairShade);
                case Tone.Black:return skinTeam&&(appearance.skin==AvatarSkin.Penguin||appearance.skin==AvatarSkin.Witch||appearance.skin==AvatarSkin.Vampire)?primary*.10f:new Color(.018f,.02f,.027f);
                case Tone.Orange:return skinTeam&&(appearance.skin==AvatarSkin.JackOLantern||appearance.skin==AvatarSkin.Witch)?primary:new Color(1,.30f,.035f);
                case Tone.Cream:return new Color(1,.92f,.78f);case Tone.Yellow:return new Color(1,.77f,.07f);case Tone.Blue:return new Color(.32f,.75f,1);
                case Tone.Purple:return skinTeam&&appearance.skin==AvatarSkin.Witch?primary:new Color(.32f,.11f,.48f);
                case Tone.Red:return skinTeam?primary:new Color(.72f,.025f,.05f);case Tone.Brown:return new Color(.27f,.13f,.055f);
                case Tone.Silver:return new Color(.55f,.64f,.70f);case Tone.Glow:return new Color(.20f,.87f,1);case Tone.Armor:return teamed||appearance.skin>=AvatarSkin.Astronaut&&!appearance.poweredArmor?primary:new Color(.95f,.20f,.035f);default:return primary;}
        }
        public void FirstPerson(CandyPlayerRig rig,bool active)
        {
            SetApprovedSkinFirstPerson(active);
            foreach(var p in pieces)if(p.renderer)p.renderer.shadowCastingMode=active&&(p.bone==0||p.bone==1)?ShadowCastingMode.ShadowsOnly:ShadowCastingMode.On;
        }
    }
}
