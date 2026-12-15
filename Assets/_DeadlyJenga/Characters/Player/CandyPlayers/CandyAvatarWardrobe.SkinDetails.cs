using System;
using DeadlyJenga.Core;
using UnityEngine;
using Builder = DeadlyJenga.CandyPlayers.CandyAccessoryMeshes.Builder;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
#if UNITY_EDITOR
        internal bool PreviewOriginalArt { get; set; }

        public void PreviewCandyCritter(CandyPlayerRig rig, string kind)
        {
            Color ink = new Color32(43, 21, 44, 255);
            Color cream = new Color32(255, 243, 197, 255);
            Color peach = new Color32(255, 103, 88, 255);
            Color gold = new Color32(255, 180, 25, 255);
            Color raspberry = new Color32(242, 54, 120, 255);
            Color primary = kind switch
            {
                "Lime Frog" => new Color32(106, 220, 74, 255),
                "Honeybee" => new Color32(255, 175, 16, 255),
                "Berry Bat" => new Color32(117, 65, 210, 255),
                _ => throw new ArgumentException(kind)
            };
            rig.SetTint(primary);
            void Mold(string label, Color finish, Action<Builder> shape, int bone = 1)
            {
                Add(rig, kind + " " + label, bone, Tone.Cream, shape);
                var part = pieces[pieces.Count - 1];
                part.renderer.sharedMaterial = rig.DefaultSurface();
                part.headgear = true;
                part.finish = finish;
            }
            void Pair(string label, Color finish, Action<Builder,int> shape, int bone = 1)
            {
                Mold(label, finish, b => { shape(b,-1); shape(b,1); }, bone);
            }
            Vector3 Smile(float x, float width, float y, float lift)
            {
                float h = y + lift*x*x;
                return new Vector3(width*x, h, Mathf.Sqrt(.217f*.217f - width*width*x*x - h*h));
            }
            void Grin(float width, float y, float lift)
            {
                Mold("smile", ink, b =>
                {
                    Vector3 Lip(float x) => Smile(x,width,y,lift);
                    b.Tube(t => Lip(2*t-1), t => .008f, 36, 10);
                    foreach (int side in new[] {-1,1}) b.Sphere(Lip(side),Vector3.one*.008f);
                });
            }

            if (kind == "Lime Frog")
            {
                Pair("eye domes", Color.clear, (b,s) =>
                    b.Sphere(new Vector3(s*.128f,.157f,.081f),new Vector3(.105f,.112f,.097f)));
                Pair("custard eyes", cream, (b,s) =>
                    b.Sphere(new Vector3(s*.128f,.161f,.138f),new Vector3(.079f,.083f,.064f)));
                Pair("pupils", ink, (b,s) =>
                    b.Sphere(new Vector3(s*.119f,.16f,.188f),new Vector3(.044f,.052f,.029f)));
                Pair("sparkle", Color.white, (b,s) =>
                    b.Sphere(new Vector3(s*.119f-.012f,.177f,.213f),Vector3.one*.011f));
                Pair("peach cheeks", peach, (b,s) =>
                    b.Sphere(new Vector3(s*.158f,.018f,.148f),new Vector3(.046f,.022f,.014f),Quaternion.Euler(0,s*46,0)));
                Grin(.136f,-.056f,.051f);
                Mold("lemon bib", new Color32(248,255,156,255), b =>
                    b.Sphere(new Vector3(0,1.032f,.119f),new Vector3(.157f,.239f,.085f)),0);
                Mold("lily pad", new Color32(21,151,93,255), b =>
                    b.Sphere(new Vector3(-.054f,.221f,-.022f),new Vector3(.115f,.022f,.094f),Quaternion.Euler(0,0,12)));
                Mold("blossom", new Color32(255,114,169,255), b =>
                {
                    for (int i=0;i<5;i++)
                    {
                        var rot = Quaternion.Euler(0,72*i,0);
                        b.Sphere(new Vector3(-.069f,.254f,-.022f)+rot*new Vector3(0,0,.032f),
                            new Vector3(.028f,.019f,.044f),rot*Quaternion.Euler(-26,0,0));
                    }
                });
                Mold("pollen", gold, b => b.Sphere(new Vector3(-.069f,.273f,-.022f),Vector3.one*.029f));
            }
            else
            {
                Mold("eyes", ink, b => SoftEyes(b,true,false));
                Mold("glints", Color.white, b => SoftEyes(b,true,true));
            }

            if (kind == "Honeybee")
            {
                Pair("feelers", ink, (b,s) =>
                {
                    Vector3 Stem(float t) => new Vector3(s*(.068f+.13f*t*t),.178f+.176f*t-.037f*t*t*t,.015f+.07f*t*t);
                    b.Tube(Stem,t => .018f-.006f*t);
                    b.Sphere(Stem(1),Vector3.one*.044f);
                });
                Pair("blush", peach, (b,s) =>
                    b.Sphere(new Vector3(s*.134f,-.022f,.17f),new Vector3(.038f,.021f,.015f),Quaternion.Euler(0,s*38,0)));
                Grin(.062f,-.06f,.03f);
                Mold("cocoa stripes", new Color32(73,33,28,255), b =>
                {
                    for (int i=0;i<2;i++)
                    {
                        float y = .91f+.151f*i;
                        b.Surface((a,t) =>
                        {
                            float u = 2*Mathf.PI*t;
                            float d = .035f*Mathf.Sin(a);
                            return new Vector3((.164f+i*.038f+d)*Mathf.Sin(u),
                                y+.043f*Mathf.Cos(a)-.013f*Mathf.Cos(2*u),(.144f+i*.02f+d)*Mathf.Cos(u));
                        },64,16);
                    }
                },0);
                Pair("sugar wings", new Color32(178,244,255,255), (b,s) =>
                {
                    b.Sphere(new Vector3(s*.214f,1.285f,-.208f),new Vector3(.112f,.263f,.052f),
                        Quaternion.Euler(-12,0,-s*48));
                    b.Sphere(new Vector3(s*.197f,1.061f,-.207f),new Vector3(.088f,.194f,.047f),
                        Quaternion.Euler(12,0,s*65));
                },0);
                Mold("wing knot", gold, b=>b.Sphere(new Vector3(0,1.155f,-.166f),new Vector3(.122f,.14f,.085f)),0);
            }

            if (kind == "Berry Bat")
            {
                void Ears(Builder b, int s, bool inset)
                {
                    b.Surface((a,t) =>
                    {
                        float u = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                        float r = Mathf.Sin(Mathf.PI*t)*(1.42f-1.15f*u);
                        float h = inset ? .15f+.185f*u : .075f+.299f*u;
                        return new Vector3(s*(.099f+.404f*h)+r*(inset ? .056f:.099f)*Mathf.Sin(a),h,
                            .059f-.26f*h+(inset ? .045f:0)+r*(inset ? .029f:.067f)*Mathf.Cos(a));
                    },28,24);
                }
                Pair("ears", Color.clear, (b,s)=>Ears(b,s,false));
                Pair("sorbet ear wells", raspberry, (b,s)=>Ears(b,s,true));
                Grin(.091f,-.065f,.034f);
                Pair("milk fangs", cream, (b,s) =>
                {
                    var lip = Smile(s*.64f,.091f,-.065f,.034f);
                    b.Surface((a,t) =>
                    {
                        float r = Mathf.Sin(Mathf.PI*t)*(.33f+.96f*t);
                        return lip+new Vector3(.021f*r*Mathf.Sin(a),-.059f+.063f*t,.017f*r*Mathf.Cos(a)-.004f);
                    },16,16);
                });
                Pair("heart nose", raspberry, (b,s) =>
                    b.Sphere(new Vector3(.013f*s,-.002f,.224f),new Vector3(.018f,.026f,.019f),Quaternion.Euler(0,0,-s*40)));
                Vector3 Wing(int s,float u,bool top)
                {
                    float arch = Mathf.Sin(Mathf.PI*u);
                    float scallop = Mathf.Abs(Mathf.Sin(3*Mathf.PI*u));
                    float y = top ? 1.19f+.091f*u+.20f*arch : .953f+.328f*u+.106f*scallop;
                    return new Vector3(s*(.054f+.52f*u),y,-.136f-.106f*arch-.108f*u);
                }
                Pair("berry wings",new Color32(184,61,177,255),(b,s)=>
                    b.Surface((a,t) =>
                    {
                        var v = Vector3.Lerp(Wing(s,t,false),Wing(s,t,true),.5f+.5f*Mathf.Cos(a));
                        v.z += s*.028f*Mathf.Sin(a)*(1-t*t);
                        return v;
                    },60,16),0);
                Pair("wing piping", Color.clear, (b,s)=>
                {
                    b.Tube(t=>Wing(s,t,true),t=>.046f-.037f*t,36);
                    b.Tube(t=>Wing(s,t,false),t=>.022f-.013f*t,60);
                    b.Sphere(Wing(s,1,true),Vector3.one*.01f);
                    b.Sphere(new Vector3(s*.07f,1.09f,-.132f),new Vector3(.079f,.152f,.081f));
                },0);
            }
            Primary = new Color(-1,-1,-1);
            RefreshPalette(rig);
        }

#else
        const bool PreviewOriginalArt = false;
#endif

        bool Ember => appearance.skin == AvatarSkin.EmberDragon;

        bool ReplacedPart(string label) => appearance.skin switch
        {
            AvatarSkin.Fox => label is "Vanilla cheek" or "Fox ear" or "Toast ear insert" or "Fox nose" or "Caramel brush tail" or "Dipped tail tip",
            AvatarSkin.Gingerbread => label is "Piped smile" or "Icing eyebrow" or "Gumdrop button",
            AvatarSkin.Dragon or AvatarSkin.EmberDragon => label is "Swept amber horn" or "Cherry wing membrane" or "Jade wing edge" or "Tapered jade wing rib"
                || Ember && (label is "Back-swept crown spike" or "Secondary cheek horn"
                    or "Jade snout" or "Dragon lower jaw" or "Dragon nostril" or "Vanilla fang"),
            AvatarSkin.Penguin => label == "Rounded tangerine beak",
            AvatarSkin.Axolotl => label is "Raspberry gill" or "Pale gill tip" or "Piped smile" or "Candy eye" or "Eye catchlight",
            AvatarSkin.Rabbit => label is "Caramel ear" or "Honey ear inset" or "Vanilla muzzle" or "Burnt sugar nose"
                or "Toffee smile" or "Burnt sugar eye" or "Eye catchlight",
            _ => false
        };

        void BuildSkinDetails(CandyPlayerRig rig)
        {
            switch (appearance.skin)
            {
                case AvatarSkin.Penguin:
                    Mold("tangerine bill", new Color32(255,144,19,255), PenguinBeak);
                    if (appearance.hair == AvatarHair.None && appearance.accessories == 0)
                        Mold("penguin curl", Color.clear, PenguinCurl);
                    break;
                case AvatarSkin.Axolotl:
                    Mold("berry petals", new Color32(240,50,112,255), b => PetalGills(b,false));
                    Mold("sugar petal tips", new Color32(255,169,184,255), b => PetalGills(b,true));
                    Mold("berry eyes", new Color32(48,23,48,255), b => SoftEyes(b,false,false));
                    Mold("berry glints", Color.white, b => SoftEyes(b,false,true));
                    break;
                case AvatarSkin.Rabbit:
                    Mold("lop ears", Color.clear, b => RabbitEars(b,false));
                    Mold("peach ear inset", new Color32(255,151,117,255), b => RabbitEars(b,true));
                    Mold("rabbit cheeks", new Color32(255,235,201,255), RabbitCheeks);
                    Mold("rabbit nose", new Color32(198,77,83,255), RabbitNose);
                    Mold("cocoa eyes and smile", new Color32(61,27,25,255), RabbitExpression);
                    Mold("rabbit glints", Color.white, b => SoftEyes(b,true,true));
                    Mold("bunny teeth", Color.white, RabbitTeeth);
                    break;
                case AvatarSkin.Fox:
                    Mold("fox plume", Color.clear, b => Plume(b,false), 0);
                    Mold("cream plume", new Color32(255,239,208,255), b => Plume(b,true), 0);
                    Mold("vanilla muzzle", new Color32(255,239,208,255), FoxMuzzle);
                    Mold("fox ear shell", Color.clear, b => FoxEars(b,false));
                    Mold("toffee ear well", new Color32(147,68,44,255), b => FoxEars(b,true));
                    Mold("licorice nose", new Color32(51,24,31,255), FoxNose);
                    break;
                case AvatarSkin.Gingerbread:
                    Mold("vanilla icing", new Color32(255,242,213,255), GingerbreadIcing);
                    Mold("cherry bow", new Color32(244,29,52,255), CherryBow, 0);
                    Mold("waist icing", new Color32(255,242,213,255), WaistIcing, 0);
                    Mold("lemon drop", new Color32(255,197,55,255), b => Button(b,.997f), 0);
                    Mold("mint drop", new Color32(43,217,166,255), b => Button(b,.869f), 0);
                    break;
                case AvatarSkin.Dragon:
                case AvatarSkin.EmberDragon:
                    if (Ember)
                    {
                        Mold("fire crest", new Color32(255,73,26,255), FireCrest);
                        Mold("ember horns", new Color32(255,226,138,255), DragonHorns);
                        Mold("ember muzzle", Color.clear, EmberMuzzle);
                        Mold("ember teeth", new Color32(255,242,213,255), Fangs);
                        Mold("ember mouth", new Color32(66,20,23,255), EmberMouth);
                    }
                    else Mold("honey horns", new Color32(255,201,102,255), JadeHorns);
                    Mold("dragon sail", new Color32(176,52,70,255), b => DragonWings(b,false), 0);
                    Mold("dragon spar", Color.clear, b => DragonWings(b,true), 0);
                    break;
            }

            void Mold(string name, Color color, Action<Builder> build, int bone = 1)
            {
                Add(rig, name, bone, Tone.Cream, build);
                var p = pieces[pieces.Count - 1];
                p.headgear = true;
                p.finish = color;
                p.renderer.sharedMaterial = rig.DefaultSurface();
            }
        }

        static void PenguinBeak(Builder b)
        {
            // A short smiling bill with a raised corner on either side.
            b.Surface((a,t) =>
            {
                float x = -Mathf.Cos(t*Mathf.PI);
                float r = Mathf.Sin(t*Mathf.PI);
                return new Vector3(.077f*x,-.054f+.019f*x*x+.036f*r*Mathf.Cos(a),
                    .224f-.031f*x*x+.084f*r*Mathf.Sin(a));
            },28,24);
        }

        static void PenguinCurl(Builder b)
        {
            for (int i = 0; i < 2; ++i)
            {
                float size = i == 0 ? 1 : .67f;
                b.Surface((a,t) =>
                {
                    float u = .5f-.5f*Mathf.Cos(t*Mathf.PI);
                    float r = Mathf.Sin(t*Mathf.PI)*(1.25f-.86f*u)*size;
                    return new Vector3(.042f-.082f*i+.057f*r*Mathf.Sin(a)-size*.095f*u*u,
                        .17f+size*(.178f*u+.044f*Mathf.Sin(Mathf.PI*u)),
                        -.14f*u*u+.066f*r*Mathf.Cos(a));
                },24,18);
            }
        }

        static void PetalGills(Builder b, bool tip)
        {
            for (int s = -1; s <= 1; s += 2)
            for (int i = -1; i <= 1; i++)
            {
                float tilt = .19f+.69f*i;
                float length = i == 0 ? .302f : .255f;
                b.Surface((a,t) =>
                {
                    float u = (tip ? .73f : 0)+(tip ? .27f : .73f)*t;
                    float r = Mathf.Sqrt(Mathf.Max(0,4*u*(1-u)))*(.54f+.75f*u);
                    float across = r*.076f*Mathf.Cos(a)+.055f*u*u;
                    float along = length*u;
                    return new Vector3(s*(.157f+along*Mathf.Cos(tilt)-across*Mathf.Sin(tilt)),
                        .024f+.034f*i+along*Mathf.Sin(tilt)+across*Mathf.Cos(tilt),
                        -.018f-.099f*u*u+s*.044f*r*Mathf.Sin(a));
                },18,18);
            }
        }

        static Mesh DimpledHead(Mesh source)
        {
            if (!source || !source.isReadable) return source;
            string key = "Axolotl smile " + source.GetInstanceID();
            if (meshes.TryGetValue(key,out var result) && result) return result;

            // Bring the stock head's latitude rings together around a curved groove.
            var local = source.bindposes[1];
            var bind = local.inverse;
            var points = source.vertices;
            var uv = source.uv;
            var normals = source.normals;
            for (int i = 0; i < points.Length; i++)
            {
                uv[i].y = 1;
                var p = local.MultiplyPoint3x4(points[i]);
                if (p.z < .08f || Mathf.Abs(p.x) > .18f) continue;
                float latitude = Mathf.Asin(Mathf.Clamp(p.y/.22f,-1,1));
                float row = 2+latitude*24/Mathf.PI;
                float distance = Mathf.Abs(row);
                if (distance >= 5) continue;
                float longitude = Mathf.Atan2(p.x/.22f,p.z/.215f);
                float u = longitude/.40f;
                float falloff = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.75f,1.7f,Mathf.Abs(u)));
                float depth = 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.60f,1.10f,Mathf.Abs(u)));
                float smile = -.062f+.032f*Mathf.Min(1,u*u);
                float offset = row*(.0048f+.00085f*distance*distance);
                float weight = falloff*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(2,5,distance)));
                float y = Mathf.Lerp(p.y,smile+offset,weight);
                float radius = Mathf.Sqrt(1-y*y/(.22f*.22f));
                float cavity = depth*Mathf.Exp(-.76f*row*row);
                var face = new Vector3(.22f*radius*Mathf.Sin(longitude),y,
                    .215f*radius*Mathf.Cos(longitude)-.016f*cavity);
                points[i] = bind.MultiplyPoint3x4(face);
                // Store ambient visibility on the untextured head for the glaze pass.
                uv[i].y = 1-.80f*cavity;
            }
            result = Instantiate(source);
            result.name = key;
            result.vertices = points;
            result.uv = uv;
            result.RecalculateNormals();
            var shaped = result.normals;
            for (int i = 0; i < points.Length; i++)
            {
                var p = local.MultiplyPoint3x4(points[i]);
                if (p.z > .10f && Mathf.Abs(p.x) < .14f && Mathf.Abs(p.y+.05f) < .075f)
                    normals[i] = shaped[i];
            }
            result.normals = normals;
            meshes[key] = result;
            return result;
        }

        static void SoftEyes(Builder b, bool rabbit, bool shine)
        {
            for (int s = -1; s <= 1; s+=2)
            {
                var eye = rabbit ? new Vector3(s*.093f,.038f,.194f) : new Vector3(s*.104f,.022f,.190f);
                if (!shine)
                    b.Surface((a,t) =>
                    {
                        float r = Mathf.Sin(Mathf.PI*t);
                        return eye + new Vector3(.036f*r*Mathf.Sin(a),
                            -.042f*Mathf.Cos(Mathf.PI*t),.026f*r*Mathf.Cos(a));
                    },16,24);
                else
                {
                    b.Sphere(eye+new Vector3(-.010f,.014f,.023f),Vector3.one*.009f);
                    b.Sphere(eye+new Vector3(.010f,-.009f,.024f),Vector3.one*.004f);
                }
            }
        }

        static void RabbitExpression(Builder b)
        {
            SoftEyes(b,true,false);
            // Trace both arcs along the cream surface so the mouth meets the teeth.
            for (int s = -1; s <= 1; s+=2)
            {
                Vector3 Arc(float t)
                {
                    return RabbitLip(s*.155f*.54f*t);
                }
                b.Tube(Arc,t => .006f,20);
                b.Sphere(Arc(1),Vector3.one*.006f);
            }
        }

        static Vector3 RabbitLip(float x)
        {
            float u = x/.155f;
            float t = Mathf.Abs(u)/.54f;
            float y = -.079f-.022f*Mathf.Sin(Mathf.PI*t)+.010f*t;
            float v = (y-CheekHeight(u))/.066f;
            return new Vector3(x,y,.199f-.063f*u*u+.078f*Mathf.Sqrt(1-u*u-v*v));
        }

        static float CheekHeight(float u) => -.077f+.017f*Mathf.Exp(-25*u*u)+.017f*u*u;

        static void RabbitCheeks(Builder b)
        {
            b.Surface((a,t) =>
            {
                float u = -Mathf.Cos(Mathf.PI*t);
                float r = Mathf.Sin(Mathf.PI*t);
                float y = CheekHeight(u);
                return new Vector3(.155f*u,y+.066f*r*Mathf.Cos(a),
                    .199f-.063f*u*u+.078f*r*Mathf.Sin(a));
            },36,24);
        }

        static void RabbitNose(Builder b)
        {
            b.Surface((a,t) =>
            {
                float y = -Mathf.Cos(t*Mathf.PI);
                float r = Mathf.Sin(t*Mathf.PI);
                return new Vector3(.047f*(1+.42f*y)*r*Mathf.Sin(a),
                    -.036f+.035f*y,.269f+.027f*r*Mathf.Cos(a));
            },20,20);
        }

        static void RabbitEars(Builder b, bool inner)
        {
            for (int s = -1; s <= 1; s+=2)
            {
                b.Surface((a,t) =>
                {
                    float h = .5f-.5f*Mathf.Cos(t*Mathf.PI);
                    float u = inner ? .19f+.68f*h : h;
                    float r = Mathf.Sin(Mathf.PI*t);
                    float w = (inner ? .057f : .095f)*r*Mathf.Sin(a);
                    float bend = s < 0 ? u*2.38f : .32f;
                    float x = s < 0 ? .104f+.239f*(1-Mathf.Cos(bend)) : .105f+.162f*u;
                    float y = s < 0 ? .126f+.281f*Mathf.Sin(bend) : .128f+.490f*u;
                    float z = -.040f+(s<0 ? .092f : -.048f)*u*u;
                    if (inner) z += .063f*Mathf.Sqrt(4*u*(1-u));
                    return new Vector3(s*x+w*Mathf.Cos(bend),y-s*w*Mathf.Sin(bend),
                        z+(inner ? .017f : .068f)*r*Mathf.Cos(a));
                },36,24);
            }
        }

        static void RabbitTeeth(Builder b)
        {
            for (int s = -1; s <= 1; s+=2)
            {
                b.Surface((a,t) =>
                {
                    // Mirror only the centre. Mirroring the ring turns one tooth inside out.
                    float h = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                    float r = Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*t)),.30f);
                    float x = s*.0245f+.023f*r*Mathf.Sin(a);
                    Vector3 lip = RabbitLip(x);
                    // Keep the enamel against the lip until the root turns into the cheek.
                    float rise = Mathf.Min(h/.75f,1);
                    float root = Mathf.InverseLerp(.75f,1,h);
                    float y = Mathf.Lerp(-.167f,lip.y,rise)+.025f*root;
                    float z = Mathf.Lerp(.245f,lip.z-.010f,rise)-.034f*root;
                    return new Vector3(x,y,z+.014f*r*Mathf.Cos(a));
                },32,24);
            }
        }

        static void Plume(Builder b, bool cream)
        {
            // A single sweeping curve, split across two finishes at the dip line.
            float U(float t) => cream ? .63f+.37f*t : .63f*t;
            Vector3 Center(float t)
            {
                float u = U(t);
                return new Vector3(.045f+.94f*u-.31f*u*u-.32f*u*u*u,
                    .715f-.23f*u+1.34f*u*u-.47f*u*u*u,-.087f-.40f*u-.04f*Mathf.Sin(u*Mathf.PI));
            }
            float Width(float t)
            {
                float u = U(t);
                return .068f*(1-u)+.143f*Mathf.Pow(Mathf.Sin(u*Mathf.PI),2)*(.55f+u)+.005f;
            }
            b.Tube(Center,Width,32,24);
            if (cream) b.Sphere(Center(1),Vector3.one*.005f);
        }

        static void FoxMuzzle(Builder b)
        {
            // Paired cream cheeks with a centre part and lifted tips.
            for (int s = -1; s <= 1; s += 2)
            {
                b.Surface((a,t) =>
                {
                    float u = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                    float r = Mathf.Sin(Mathf.PI*t)*(1.42f-1.12f*u);
                    float y = -.064f-.038f*Mathf.Sin(u*Mathf.PI)+.102f*u*u*u;
                    // Compress each cross-section towards its own upper contour.
                    float top = y + .078f*r;
                    float height = .078f*r*(1f-Mathf.Cos(a));
                    return new Vector3(s*(-.017f+.266f*u),
                        top-.80f*height,.200f-.117f*u*u+s*.069f*r*Mathf.Sin(a));
                },36,24);
            }
        }

        static void FoxEars(Builder b, bool inset)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                b.Surface((angle,t) =>
                {
                    // A rounded triangular ear with a recessed center following the same sweep.
                    float h = .5f - .5f*Mathf.Cos(t*Mathf.PI);
                    float u = inset ? .21f + .62f*h : h;
                    float spread = Mathf.Sin(t*Mathf.PI)*(1.28f-.95f*h);
                    float x = s*(.122f+.121f*u+.014f*Mathf.Sin(u*Mathf.PI));
                    float y = .124f+.301f*u;
                    float z = -.018f-.054f*u*u;
                    if (inset) z += .056f*Mathf.Sqrt(4*u*(1-u))*(1.28f-.95f*u);
                    return new Vector3(x+(inset ? .062f:.114f)*spread*Mathf.Sin(angle), y,
                        z+(inset ? .016f : .057f)*spread*Mathf.Cos(angle));
                },26,24);
            }
        }

        static void FoxNose(Builder b)
        {
            b.Surface((angle,t) =>
            {
                float y = -Mathf.Cos(t*Mathf.PI);
                float radius = Mathf.Sin(t*Mathf.PI);
                return new Vector3(.045f*(1+.36f*y)*radius*Mathf.Sin(angle),
                    -.053f+.034f*y,.252f+.032f*radius*Mathf.Cos(angle));
            },18,24);
        }

        static void Button(Builder b, float y)
        {
            b.Sphere(new Vector3(0,y,.174f),new Vector3(.038f,.038f,.034f));
        }

        static void CherryBow(Builder b)
        {
            for (int s = -1; s <= 1; s += 2)
                b.Surface((a,t) =>
                {
                    float u = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                    float r = Mathf.Sin(t*Mathf.PI)*(.31f+1.26f*u);
                    return new Vector3(s*(.006f+.123f*u),1.135f+.012f*u+.062f*r*Mathf.Cos(a),
                        .182f-.029f*u*u+s*.033f*r*Mathf.Sin(a));
                },22,18);
            b.Sphere(new Vector3(0,1.135f,.196f),new Vector3(.037f,.038f,.033f));
        }

        static void WaistIcing(Builder b)
        {
            // A deeper oval cross-section seats the bead inside the tapered waist.
            b.Surface((a,t) =>
            {
                float u = 2*Mathf.PI*t;
                float depth = .028f*Mathf.Sin(a);
                float wave = .020f*Mathf.Cos(8*u);
                return new Vector3((.166f+depth+.27f*wave)*Mathf.Sin(u),
                    .931f+wave+.011f*Mathf.Cos(a),(.148f+depth)*Mathf.Cos(u));
            },128,12);
        }

        static void GingerbreadIcing(Builder b)
        {
            // Keep the entire line at the surface of the head, including the ends.
            void Pipe(Func<float,Vector2> path, float width)
            {
                Vector3 Point(float t)
                {
                    Vector2 p = path(t);
                    return new Vector3(p.x,p.y,.215f*Mathf.Sqrt(1f - p.sqrMagnitude/(.22f*.22f)));
                }
                b.Tube(Point, _ => width, 24);
                b.Sphere(Point(0),Vector3.one*width);
                b.Sphere(Point(1),Vector3.one*width);
            }
            Pipe(t => new Vector2(.216f*(t-.5f),-.022f-.276f*t*(1-t)+.011f*t),.015f);
            for (int s = -1; s <= 1; s += 2)
            {
                Pipe(t => new Vector2(s*(.044f+.088f*t),.096f+.069f*t*(1-t)-.017f*t+.007f*s),.015f);
                Pipe(t => new Vector2(s*(.094f+.028f*t),-.015f-.016f*t+.005f*s),.012f);
            }
        }

        static void JadeHorns(Builder b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 Center(float t) => new Vector3(s*(.133f+.239f*t-.135f*t*t),
                    .127f+.195f*t+.079f*t*t,-.047f-.148f*t*t);
                b.Tube(Center,t => .070f*(1f-t*t)+.004f,32,20);
                b.Sphere(Center(1),Vector3.one*.004f);
            }
        }

        // All three layers share the same swept smile line around the cheeks.
        static float EmberLip(float x) => -.102f+.047f*x*x;

        static void EmberMuzzle(Builder b)
        {
            Jaw(false);
            Jaw(true);

            void Jaw(bool lower)
            {
                b.Surface((a,t) =>
                {
                    float x = -Mathf.Cos(t*Mathf.PI);
                    float r = Mathf.Pow(Mathf.Abs(Mathf.Sin(t*Mathf.PI)),.80f);
                    float v = Mathf.Cos(a);
                    float front = Mathf.Sin(a);
                    float y = EmberLip(x);
                    if (lower)
                        y += -.036f + (v > 0 ? .028f : .049f)*v*r;
                    else
                    {
                        float ridge = Mathf.Exp(-20f*(Mathf.Abs(x)-.46f)*(Mathf.Abs(x)-.46f));
                        y += .032f + (v > 0 ? .081f+.024f*ridge : .034f)*v*r;
                    }
                    float depth = Mathf.Sign(front)*Mathf.Pow(Mathf.Abs(front),.72f);
                    return new Vector3((lower ? .149f : .173f)*x,y,
                        .192f-.040f*x*x+(lower ? .114f : .139f)*r*depth);
                },40,32);
            }
        }

        static void Fangs(Builder b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                // Bury the root in the cheek and emerge through the lower lip edge.
                Vector3 Center(float t) => new Vector3(s*(.096f+.025f*t-.042f*t*t),
                    -.034f-.134f*t,.211f+.207f*t-.128f*t*t);
                b.Tube(Center,t => .024f*(1-t*t)+.002f,24,18);
                b.Sphere(Center(1),Vector3.one*.002f);
            }
        }

        static void EmberMouth(Builder b)
        {
            b.Surface((a,t) =>
            {
                float x = -Mathf.Cos(t*Mathf.PI);
                float r = Mathf.Sin(t*Mathf.PI);
                return new Vector3(.155f*x, EmberLip(x)-.006f+.026f*r*Mathf.Cos(a),
                    .192f-.040f*x*x+.118f*r*Mathf.Sin(a));
            },32,24);
            for (int s = -1; s <= 1; s += 2)
                b.Surface((a,t) =>
                {
                    float x = -Mathf.Cos(t*Mathf.PI);
                    float r = Mathf.Sin(t*Mathf.PI);
                    return new Vector3(s*(.072f+.024f*x),-.032f+.012f*x+.013f*r*Mathf.Cos(a),
                        .303f-.016f*x+s*.012f*r*Mathf.Sin(a));
                },18,16);
        }

        static void FireCrest(Builder b)
        {
            // Swept flame rising out of the brow and curling down the nape.
            for (int i = 0; i < 3; i++)
            {
                float k = i;
                b.Surface((a,t) =>
                {
                    float u = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                    float w = Mathf.Sin(Mathf.PI*t)*(1.26f-u)*(1-.16f*k);
                    return new Vector3(.079f*w*Mathf.Sin(a)+.037f*Mathf.Sin(6*u)*u,
                        .135f-.061f*k+(.297f-.038f*k)*u,
                        .071f-.116f*k-.245f*u*u+.099f*w*Mathf.Cos(a));
                },26,20);
            }
        }

        static void DragonHorns(Builder b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 Center(float t)
                {
                    float a = 4.35f*t;
                    return new Vector3(s*(.136f+.159f*Mathf.Sin(a)+.097f*t),
                        .108f+.119f*(1-Mathf.Cos(a))+.021f*t,-.064f-.105f*t);
                }
                b.Tube(Center,t => .077f*(1-t)+.006f,42,20);
                b.Sphere(Center(1),Vector3.one*.006f);
            }
        }

        static void DragonWings(Builder b, bool rim)
        {
            for (int s = -1; s <= 1; s+=2)
            {
                Vector3 Edge(float t, bool upper)
                {
                    float arc = Mathf.Sin(Mathf.PI*t);
                    float scallop = Mathf.Abs(Mathf.Sin(3*Mathf.PI*t));
                    float y = upper ? 1.13f+.33f*t+.208f*arc :
                        .93f+.53f*t*t+.078f*scallop;
                    return new Vector3(s*(.115f+.573f*t),y,-.13f-.228f*t-.074f*arc);
                }
                if (rim)
                {
                    b.Tube(t => Vector3.Lerp(Edge(0,false),Edge(0,true),t), t => .02f, 8);
                    b.Tube(t => Edge(t,true), t => .037f-.018f*t, 36);
                    b.Tube(t => Edge(t,false), t => .016f, 60);
                    b.Sphere(Edge(1,true),Vector3.one*.019f);
                    for (int i = 1; i <= 2; ++i)
                    {
                        float end = i/3f;
                        b.Tube(t => Vector3.Lerp(Edge(end*.64f,true),Edge(end,false),t)
                            + new Vector3(s*.019f,0,-.014f)*Mathf.Sin(t*Mathf.PI),
                            t => .019f-.007f*t,18);
                    }
                }
                else
                {
                    // Closed cross-sections keep both faces visible as the dragon turns.
                    b.Surface((angle,t) =>
                    {
                        var point = Vector3.Lerp(Edge(t,false),Edge(t,true),.5f+.5f*Mathf.Cos(angle));
                        point.z += s*.012f*Mathf.Sin(angle)*Mathf.Min(1,(1-t)*12);
                        return point;
                    },60,16);
                }
            }
        }
    }
}
