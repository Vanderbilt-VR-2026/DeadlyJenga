using System.Collections.Generic;
using UnityEngine;
using Builder = DeadlyJenga.Wildlife.AnimalMesh;

namespace DeadlyJenga.Wildlife
{
    // Shared meshes and materials; individual animals only move their small limb pivots.
    public sealed class IslandAnimalModel : MonoBehaviour
    {
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        readonly List<Transform> limbs = new List<Transform>();
        readonly List<Vector3> limbPivots = new List<Vector3>();
        Transform tail, leftWing, rightWing;
        Transform jelly, gumdropFace;
        static Material gumdropSugar;
        Vector3 jellyRest, jellyScale, faceRest;
        Quaternion faceRotation;
        Vector3 jellyUp;
        readonly List<Quaternion> limbRotations = new();
        internal static bool IsGumdrop(string species) =>
            species == "gumdrop-cherry" || species == "gumdrop-lime" || species == "gumdrop-grape";
        public string Species { get; private set; }
        public int PartCount => GetComponentsInChildren<MeshRenderer>().Length;
        static Color Cream => new Color(.98f,.89f,.68f);
        static Color Purple => new Color(.30f,.055f,.48f);
        static Color Teal => new Color(.015f,.65f,.70f);
        static Color Orange => new Color(1,.25f,.035f);
        static Color Gold => new Color(1,.60f,.025f);
        static Color Dark => new Color(.025f,.023f,.045f);

        public void Build(string species)
        {
            Species = species;
            if (IsGumdrop(species))
            {
                Gumdrop(species);
                return;
            }
            switch(species)
            {
                case "otter": Otter(); break;
                case "fox": Fox(); break;
                case "tortoise": Tortoise(); break;
                case "jaguar": Jaguar(); break;
                case "penguin": Penguin(); break;
                case "ray": Ray(); break;
                case "crab": Crab(); break;
                case "frog": Frog(); break;
                case "boar": Boar(); break;
                case "monkey": Monkey(); break;
                case "seal": Seal(); break;
                case "beetle": Beetle(); break;
            }
        }
        static Material Material(Color color)
        {
            if(materials.TryGetValue(color,out var material)&&material)return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Wildlife glossy plastic",enableInstancing=true};
            material.SetColor("_BaseColor",color);material.SetFloat("_Smoothness",.83f);material.SetFloat("_Metallic",.06f);
            materials[color]=material;return material;
        }
        Transform Part(string name, Color color, System.Action<Builder> shape, Vector3 pivot=default, bool moving=false)
        {
            string key=Species+"/"+name;
            if(!meshes.TryGetValue(key,out var mesh)||!mesh)
            {
                var builder=new Builder();shape(builder);mesh=builder.Mesh("Wildlife "+key);meshes[key]=mesh;
            }
            var go=new GameObject(name);go.transform.SetParent(transform,false);go.transform.localPosition=pivot;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=Material(color);
            if(moving) AddLimb(go.transform);
            return go.transform;
        }
        void AddLimb(Transform part)
        {
            limbs.Add(part);
            limbPivots.Add(part.localPosition);
            limbRotations.Add(part.localRotation);
        }

        void Gumdrop(string species)
        {
            string flavor = species == "gumdrop-cherry" ? "Cherry" : species == "gumdrop-lime" ? "Lime" : "Grape";
            var prefab = Resources.Load<GameObject>("MarinaGumdrops/" + flavor);
            if (!prefab) return;

            var model = Instantiate(prefab, transform, false);
            var parts = model.GetComponentsInChildren<Transform>(true);
            Transform Named(string name) => System.Array.Find(parts, part => part.name == name);
            jelly = Named("Jelly");
            gumdropFace = Named("Face");
            if (!jelly || !gumdropFace) return;

            var upAxis = Named("GumdropUp");
            var forwardAxis = Named("GumdropForward");
            if (upAxis && forwardAxis)
            {
                var pivot = model.transform.position;
                var up = transform.InverseTransformDirection(upAxis.position - pivot);
                var forward = transform.InverseTransformDirection(forwardAxis.position - pivot);
                model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(forward, up)) *
                    model.transform.localRotation;
            }
            var renderers = model.GetComponentsInChildren<MeshRenderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            model.transform.localScale *= .92f / Mathf.Max(.00001f, bounds.size.y);
            float floor = float.PositiveInfinity;
            foreach (var renderer in renderers)
                floor = Mathf.Min(floor, transform.InverseTransformPoint(renderer.bounds.min).y);
            model.transform.localPosition -= Vector3.up * floor;
            jellyRest = jelly.localPosition;
            jellyScale = jelly.localScale;
            jellyUp = jelly.InverseTransformDirection(transform.up);
            faceRest = gumdropFace.localPosition;
            faceRotation = gumdropFace.localRotation;
            foreach (var name in new[] { "LegL", "LegR", "ArmL", "ArmR" })
            {
                var limb = Named(name);
                if (limb) AddLimb(limb);
            }

            var flavorColor = flavor == "Cherry" ? new Color(.78f,.024f,.072f) :
                flavor == "Lime" ? new Color(.23f,.72f,.04f) : new Color(.39f,.07f,.75f);
            foreach (var renderer in renderers)
            {
                var slots = renderer.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var source = slots[i];
                    string label = source ? source.name.ToLowerInvariant() : "";
                    Color color = Dark;
                    if (renderer.transform == jelly)
                    {
                        if (label.Contains("sugar") || i > 0)
                        {
                            if (!gumdropSugar)
                            {
                                gumdropSugar = new Material(Material(Cream)) { name = "Gumdrop crystal sugar" };
                                gumdropSugar.SetFloat("_Smoothness", .29f);
                            }
                            slots[i] = gumdropSugar;
                            continue;
                        }
                        color = flavorColor;
                    }
                    else if (renderer.transform == gumdropFace)
                    {
                        if (label.Contains("iris") || label.Contains("molten") || i == 1) color = Gold;
                        else if (label.Contains("orange") || label.Contains("fang")) color = Orange;
                        else if (label.Contains("icing") || label.Contains("white") || i == 0) color = Cream;
                    }
                    slots[i] = Material(color);
                }
                renderer.sharedMaterials = slots;
            }
        }

        static void Ball(Builder b,float x,float y,float z,float rx,float ry,float rz)=>b.Sphere(new Vector3(x,y,z),new Vector3(rx,ry,rz));
        static void Stroke(Builder b, Vector3[] points, float radius)
        {
            foreach(var p in points)b.Sphere(p,Vector3.one*radius);
            for(int i=1;i<points.Length;i++)b.Beam(points[i-1],points[i],radius);
        }
        void Eyes(float x,float y,float z,float radius=.018f)
        {
            Part("Tiny inset dot eyes",Dark,b=>{Ball(b,-x,y,z,radius,radius,radius*.55f);Ball(b,x,y,z,radius,radius,radius*.55f);});
        }
        void Legs(Color color,float x,float front,float rear,float hip,float length,float width=.09f)
        {
            for(int i=0;i<4;i++)
            {
                float side=i%2==0?-1:1;float z=i<2?front:rear;
                Part("Leg "+i,color,b=>{Ball(b,0,-length*.46f,0,width,length*.55f,width);Ball(b,0,-length+.035f,.035f,width*1.15f,.065f,width*1.4f);},new Vector3(side*x,hip,z),true);
            }
        }
        void Otter()
        {
            Part("Body",Teal,b=>{Ball(b,0,.40f,-.04f,.23f,.36f,.23f);Ball(b,0,.80f,.06f,.235f,.22f,.22f);Ball(b,-.20f,.91f,.025f,.065f,.065f,.055f);Ball(b,.20f,.91f,.025f,.065f,.065f,.055f);});
            Part("Cream belly and muzzle",Cream,b=>{Ball(b,0,.42f,.163f,.155f,.255f,.07f);Ball(b,0,.73f,.245f,.17f,.115f,.07f);});
            Eyes(.105f,.83f,.255f);
            Legs(Teal,.16f,.13f,-.13f,.23f,.16f);
            tail=Part("Paddle tail",Teal,b=>Ball(b,0,0,-.24f,.12f,.08f,.31f),new Vector3(0,.17f,-.19f));
        }
        void Fox()
        {
            Part("Body",Orange,b=>{Ball(b,0,.40f,-.03f,.19f,.23f,.38f);Ball(b,0,.70f,.31f,.225f,.22f,.215f);Ball(b,-.15f,.92f,.29f,.085f,.22f,.065f);Ball(b,.15f,.92f,.29f,.085f,.22f,.065f);});
            Part("Cream muzzle and bib",Cream,b=>{Ball(b,0,.62f,.47f,.14f,.10f,.115f);Ball(b,0,.39f,.34f,.13f,.19f,.10f);});
            Eyes(.105f,.74f,.499f,.016f);Legs(Orange,.13f,.22f,-.27f,.33f,.27f,.065f);
            tail=Part("Big curved tail",Orange,b=>{Ball(b,0,.06f,-.18f,.16f,.17f,.23f);Ball(b,0,.20f,-.37f,.19f,.23f,.20f);},new Vector3(0,.40f,-.32f));
            Part("Cream tail tip",Cream,b=>Ball(b,0,.71f,-.76f,.16f,.17f,.15f)).SetParent(tail,true);
        }
        void Tortoise()
        {
            Part("Smooth shell",Gold,b=>Ball(b,0,.36f,-.04f,.39f,.29f,.43f));
            Part("Shell rim",Gold,b=>Ball(b,0,.18f,-.04f,.405f,.075f,.445f));
            Part("Head",Cream,b=>Ball(b,0,.25f,.44f,.17f,.15f,.20f));
            Eyes(.10f,.29f,.604f,.014f);Legs(Cream,.27f,.22f,-.29f,.20f,.14f,.10f);
        }
        void Jaguar()
        {
            Part("Body",Purple,b=>{Ball(b,0,.46f,-.07f,.23f,.25f,.43f);Ball(b,0,.52f,.25f,.25f,.25f,.22f);Ball(b,0,.65f,.44f,.235f,.205f,.23f);Ball(b,-.16f,.80f,.41f,.075f,.09f,.05f);Ball(b,.16f,.80f,.41f,.075f,.09f,.05f);Ball(b,0,.58f,.62f,.16f,.09f,.085f);});
            Eyes(.115f,.69f,.637f);Legs(Purple,.17f,.28f,-.35f,.40f,.34f,.085f);
            Part("Five bold spots",new Color(.67f,.30f,.85f),b=>{for(int i=0;i<4;i++)Ball(b,(i%2==0?-1:1)*.219f,.51f,-.25f+(i/2)*.28f,.018f,.075f,.08f);Ball(b,0,.701f,-.16f,.08f,.018f,.08f);});
            tail=Part("Curled tail",Purple,b=>Stroke(b,new[]{Vector3.zero,new Vector3(0,.10f,-.24f),new Vector3(0,.35f,-.40f),new Vector3(.04f,.50f,-.32f)},.052f),new Vector3(0,.50f,-.45f));
        }
        void Penguin()
        {
            var blue=new Color(.055f,.075f,.27f);
            Part("Egg body",blue,b=>Ball(b,0,.45f,0,.28f,.43f,.25f));
            Part("White belly",Cream,b=>Ball(b,0,.34f,.205f,.20f,.27f,.065f));
            Part("Beak",Orange,b=>Ball(b,0,.64f,.265f,.10f,.05f,.10f));Eyes(.10f,.70f,.19f,.015f);
            for(int i=0;i<2;i++)
            {
                int side=i==0?-1:1;
                Part("Flipper "+i,blue,b=>Ball(b,side*.035f,-.15f,0,.065f,.20f,.08f),new Vector3(side*.25f,.52f,0),true);
                Part("Foot "+i,Orange,b=>Ball(b,0,0,.04f,.11f,.055f,.15f),new Vector3(side*.14f,.055f,.06f),true);
            }
        }
        void Ray()
        {
            var violet=new Color(.46f,.16f,.84f);
            Part("Body",violet,b=>{Ball(b,0,.34f,0,.24f,.105f,.40f);Ball(b,0,.36f,.30f,.24f,.11f,.18f);});
            leftWing=Part("Left wing",violet,b=>Ball(b,-.32f,0,-.03f,.45f,.043f,.33f),new Vector3(-.12f,.35f,0));
            rightWing=Part("Right wing",violet,b=>Ball(b,.32f,0,-.03f,.45f,.043f,.33f),new Vector3(.12f,.35f,0));
            Part("Soft belly",new Color(.75f,.65f,1),b=>Ball(b,0,.263f,.10f,.20f,.025f,.32f));
            Eyes(.13f,.40f,.440f,.014f);
            tail=Part("Ribbon tail",violet,b=>Stroke(b,new[]{Vector3.zero,new Vector3(0,.02f,-.25f),new Vector3(.13f,.05f,-.47f),new Vector3(.24f,.08f,-.46f)},.028f),new Vector3(0,.33f,-.33f));
        }
        void Crab()
        {
            var red=new Color(.95f,.055f,.055f);
            Part("Shell",red,b=>Ball(b,0,.27f,0,.32f,.19f,.245f));
            Part("Eye stalks",red,b=>{Ball(b,-.12f,.46f,.12f,.043f,.085f,.045f);Ball(b,.12f,.46f,.12f,.043f,.085f,.045f);});Eyes(.12f,.49f,.162f,.018f);
            for(int i=0;i<6;i++)
            {
                int side=i%2==0?-1:1;float z=-.16f+(i/2)*.16f;
                Part("Crab leg "+i,red,b=>Stroke(b,new[]{Vector3.zero,new Vector3(side*.16f,-.02f,0),new Vector3(side*.22f,-.15f,.03f)},.035f),new Vector3(side*.25f,.19f,z),true);
            }
            for(int i=0;i<2;i++)
            {
                int side=i==0?-1:1;
                Part("Pincer "+i,red,b=>{Ball(b,side*.07f,0,.13f,.11f,.095f,.14f);Ball(b,side*.12f,.015f,.28f,.075f,.07f,.11f);Ball(b,side*-.015f,.015f,.27f,.055f,.06f,.085f);},new Vector3(side*.34f,.23f,.20f),true);
            }
        }
        void Frog()
        {
            var green=new Color(.03f,.65f,.10f);
            Part("Body",green,b=>{Ball(b,0,.28f,-.08f,.28f,.22f,.28f);Ball(b,0,.40f,.16f,.29f,.18f,.24f);Ball(b,-.17f,.53f,.16f,.09f,.08f,.09f);Ball(b,.17f,.53f,.16f,.09f,.08f,.09f);});
            Part("Belly",new Color(.53f,.82f,.16f),b=>Ball(b,0,.25f,.17f,.20f,.14f,.12f));Eyes(.17f,.55f,.237f,.025f);
            Legs(green,.23f,.21f,-.19f,.18f,.12f,.065f);
            Part("Folded spring thighs",green,b=>{Ball(b,-.28f,.21f,-.17f,.15f,.16f,.20f);Ball(b,.28f,.21f,-.17f,.15f,.16f,.20f);});
        }
        void Boar()
        {
            var plum=new Color(.38f,.08f,.26f);
            Part("Body",plum,b=>{Ball(b,0,.37f,-.08f,.31f,.31f,.39f);Ball(b,0,.40f,.29f,.25f,.23f,.23f);Ball(b,-.17f,.62f,.28f,.07f,.10f,.045f);Ball(b,.17f,.62f,.28f,.07f,.10f,.045f);});
            Part("Snout",new Color(.64f,.25f,.45f),b=>Ball(b,0,.35f,.52f,.17f,.11f,.09f));
            Part("Tusks",Cream,b=>{for(int s=-1;s<=1;s+=2)b.Cone(new Vector3(s*.17f,.30f,.44f),new Vector3(s*.22f,.44f,.54f),.04f,.008f,12);});
            Eyes(.13f,.48f,.472f,.018f);Legs(plum,.21f,.20f,-.32f,.24f,.18f,.08f);
        }
        void Monkey()
        {
            Part("Body and round head",Orange,b=>{Ball(b,0,.40f,-.05f,.19f,.24f,.28f);Ball(b,0,.70f,.26f,.23f,.22f,.20f);Ball(b,-.23f,.70f,.25f,.09f,.10f,.055f);Ball(b,.23f,.70f,.25f,.09f,.10f,.055f);});
            Part("Simple face",Cream,b=>Ball(b,0,.69f,.429f,.17f,.17f,.055f));Eyes(.075f,.73f,.48f,.014f);
            Legs(Orange,.15f,.22f,-.26f,.35f,.29f,.065f);
            tail=Part("Loop tail",Orange,b=>Stroke(b,new[]{Vector3.zero,new Vector3(0,.15f,-.20f),new Vector3(0,.42f,-.24f),new Vector3(0,.62f,-.14f),new Vector3(0,.61f,.01f),new Vector3(0,.49f,.02f)},.043f),new Vector3(0,.47f,-.30f));
        }
        void Seal()
        {
            Part("Smooth body",Teal,b=>{Ball(b,0,.22f,-.08f,.25f,.20f,.48f);Ball(b,0,.40f,.24f,.22f,.31f,.22f);Ball(b,0,.65f,.30f,.20f,.18f,.20f);});
            Eyes(.10f,.69f,.464f,.015f);
            for(int i=0;i<2;i++){int side=i==0?-1:1;Part("Flipper "+i,Teal,b=>Ball(b,side*.09f,0,0,.19f,.04f,.12f),new Vector3(side*.20f,.09f,.15f),true);}
            tail=Part("Tail flukes",Teal,b=>{Ball(b,-.10f,0,-.10f,.12f,.045f,.17f);Ball(b,.10f,0,-.10f,.12f,.045f,.17f);},new Vector3(0,.11f,-.45f));
        }
        void Beetle()
        {
            Part("Shell",Gold,b=>{Ball(b,-.115f,.29f,-.09f,.19f,.22f,.31f);Ball(b,.115f,.29f,-.09f,.19f,.22f,.31f);});
            Part("Head",Dark,b=>Ball(b,0,.21f,.25f,.18f,.14f,.18f));Eyes(.08f,.24f,.415f,.016f);
            for(int i=0;i<6;i++){int side=i%2==0?-1:1;float z=-.24f+i/2*.21f;Part("Leg "+i,Dark,b=>Stroke(b,new[]{Vector3.zero,new Vector3(side*.12f,0,.015f),new Vector3(side*.19f,-.12f,.03f)},.035f),new Vector3(side*.23f,.15f,z),true);}
            Part("Antennae",Dark,b=>{for(int s=-1;s<=1;s+=2){b.Beam(new Vector3(s*.08f,.29f,.30f),new Vector3(s*.15f,.45f,.39f),.019f);Ball(b,s*.15f,.45f,.39f,.035f,.035f,.035f);}});
        }
        internal float StrideRate => Species switch
        {
            "tortoise"=>3.5f,"seal"=>6,"penguin"=>8,"crab"=>14,"beetle"=>16,
            "fox"=>10,"jaguar"=>8,"frog"=>8,"otter"=>9,"monkey"=>9,"boar"=>8,_=>9
        };

        internal void Animate(float time, float stride, float motion, float lift, float turn,
            out float bob, out Vector3 tilt)
        {
            float step = Mathf.Sin(stride);
            float weightShift = Mathf.Cos(stride * 2);
            float breath = Mathf.Sin(time * 1.8f);
            float look = Mathf.Sin(time * .83f + Mathf.Sin(time * .38f) * .72f) * (1 - motion);
            bob = .006f * breath;
            tilt = new Vector3(breath * 1.2f, look * 3, -turn * motion * 6);

            if (IsGumdrop(Species))
            {
                float stomp = Mathf.Abs(step);
                float squash = 1 + (.06f * weightShift * motion + .025f * breath);
                if (jelly)
                {
                    float sideways = 1 / Mathf.Sqrt(squash);
                    var axes = new Vector3(Mathf.Abs(jellyUp.x), Mathf.Abs(jellyUp.y), Mathf.Abs(jellyUp.z));
                    jelly.localScale = Vector3.Scale(jellyScale, Vector3.one * sideways + axes * (squash - sideways));
                    jelly.localPosition = jellyRest;
                }
                if (gumdropFace)
                {
                    gumdropFace.localPosition = faceRest +
                        gumdropFace.parent.InverseTransformVector(transform.up * (.42f * (squash - 1)));
                    var basis = Quaternion.Inverse(gumdropFace.parent.rotation) * transform.rotation;
                    gumdropFace.localRotation = basis * Quaternion.Euler(5 * step * motion, 11 * look, -5 * breath) *
                        Quaternion.Inverse(basis) * faceRotation;
                }
                Foot(0, stride, motion, .020f, .028f, 34);
                Foot(1, stride + Mathf.PI, motion, .020f, .028f, 34);
                Pose(2, -18 + step * 29 * motion + look * 14, -9, -15);
                Pose(3, -18 - step * 29 * motion - look * 14, 9, 15);
                bob += stomp * .021f * motion;
                tilt.z += step * 7 * motion;
                return;
            }

            switch (Species)
            {
                case "ray":
                    float fin = Mathf.Sin(time * 2.7f);
                    bob = .5f + .1f * fin;
                    tilt = new Vector3(-5 * fin, 0, Mathf.Sin(time * .9f) * 6);
                    leftWing.localRotation = Quaternion.Euler(fin * 5, 0, fin * 28);
                    rightWing.localRotation = Quaternion.Euler(fin * 5, 0, -fin * 28);
                    break;
                case "penguin":
                    tilt.z += step * 11 * motion;
                    tilt.x += motion * (3 + 2 * weightShift);
                    for (int i = 0; i < limbs.Count; i++)
                    {
                        float side = i < 2 ? -1 : 1;
                        if (i % 2 == 0) Pose(i, -step * side * 16 * motion, look * 5, side * (9 + (1 - weightShift) * 9 * motion));
                        else Foot(i, stride + (i < 2 ? 0 : Mathf.PI), motion, .06f, .063f, 19);
                    }
                    break;
                case "frog":
                    bob -= lift == 0 ? Mathf.Max(0, step) * .022f * motion : 0;
                    tilt.x -= lift * 19;
                    for (int i = 0; i < limbs.Count; i++)
                    {
                        float side = i % 2 == 0 ? -1 : 1;
                        Pose(i, lift * (i < 2 ? -33 : 54) + step * (i < 2 ? 12 : -15) * motion,
                            side * (3 + Mathf.Abs(lift) * 11), side * Mathf.Abs(lift) * 13);
                    }
                    break;
                case "seal":
                    bob += .026f * (1 - weightShift) * motion;
                    tilt.x += step * 13 * motion;
                    for (int i = 0; i < limbs.Count; i++)
                    {
                        float side = i == 0 ? -1 : 1;
                        Pose(i, step * 12 * motion, side * (7 + step * 27 * motion),
                            side * (4 + weightShift * 16 * motion), Mathf.Max(0, step) * .022f * motion);
                    }
                    break;
                case "crab":
                case "beetle":
                    bool sideways = Species == "crab";
                    if (sideways) tilt.y += 90;
                    tilt.z += step * 3 * motion;
                    for (int i = 0; i < 6; i++)
                    {
                        float side = i % 2 == 0 ? -1 : 1;
                        float phase = stride + (i % 2 + i / 2) * Mathf.PI;
                        if (!sideways) Foot(i, phase, motion, .046f, .031f, 11, side * 10);
                        else
                        {
                            float swing = Mathf.Sin(phase);
                            Pose(i, 0, swing * side * 25 * motion, Mathf.Max(0, swing) * side * 23 * motion,
                                .036f * Mathf.Max(0, swing) * motion, side * Mathf.Cos(phase) * .035f * motion);
                        }
                    }
                    for (int i = 6; i < limbs.Count; i++)
                    {
                        float side = i == 6 ? -1 : 1;
                        Pose(i, -10 + look * side * 13 + step * side * 12 * motion, side * look * 17, -side * 5);
                    }
                    break;
                default:
                    var (reach, clearance, pitch, cadence) = Species switch
                    {
                        "tortoise" => (.039f, .027f, 14f, 1f),
                        "otter" => (.11f, .055f, 27f, .54f),
                        "fox" => (.14f, .095f, 31f, 1f),
                        "jaguar" => (.17f, .12f, 41f, .37f),
                        "monkey" => (.12f, .082f, 35f, .63f),
                        "boar" => (.086f, .063f, 25f, .74f),
                        _ => (.08f, .045f, 21f, 1f)
                    };
                    bob += .014f * (1 - weightShift) * motion;
                    tilt.x += weightShift * (Species == "otter" ? 6 : 3.7f) * motion;
                    tilt.z += step * (Species == "tortoise" ? 2 : 4) * motion;
                    for (int i = 0; i < limbs.Count; i++)
                    {
                        float side = i % 2 == 0 ? -1 : 1;
                        float offset = (i % 2 + i / 2 * cadence) * Mathf.PI;
                        Foot(i, stride + offset, motion, reach, clearance, pitch, side * turn * 12);
                    }
                    break;
            }
            if (tail)
            {
                float sweep = Species == "fox" || Species == "monkey" ? 25 : 15;
                tail.localRotation = Quaternion.Euler(breath * 6 + step * motion * 5,
                    Mathf.Sin(time * 2.4f - stride * .22f) * sweep - turn * 15, step * motion * 9);
            }
        }

        void Foot(int limb, float stride, float motion, float reach, float clearance, float pitch, float yaw = 0)
        {
            float cycle = Mathf.Repeat(stride / (Mathf.PI * 2), 1);
            const float stance = .62f;
            float swing = Mathf.InverseLerp(stance, 1, cycle);
            float travel = cycle < stance ? Mathf.Lerp(1, -1, cycle / stance) :
                Mathf.Lerp(-1, 1, Mathf.SmoothStep(0, 1, swing));
            float lift = Mathf.Sin(swing * Mathf.PI);
            Pose(limb, motion * pitch * Mathf.Lerp(-travel * .22f, .76f, lift), yaw * motion, 0,
                clearance * lift * motion, 0, reach * travel * motion);
        }

        void Pose(int limb, float pitch, float yaw, float roll, float lift = 0, float side = 0, float forward = 0)
        {
            if (limb < 0 || limb >= limbs.Count) return;
            var part = limbs[limb];
            var offset = new Vector3(side, lift, forward);
            var turn = Quaternion.Euler(pitch, yaw, roll);
            if (IsGumdrop(Species))
            {
                offset = part.parent.InverseTransformVector(transform.TransformVector(offset));
                var basis = Quaternion.Inverse(part.parent.rotation) * transform.rotation;
                turn = basis * turn * Quaternion.Inverse(basis);
            }
            part.localPosition = limbPivots[limb] + offset;
            part.localRotation = turn * limbRotations[limb];
        }
    }
}
