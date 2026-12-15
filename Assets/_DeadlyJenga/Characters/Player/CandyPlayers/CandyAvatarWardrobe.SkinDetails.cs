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
            AvatarSkin.Cat => label is "Cat ear" or "Berry cream ear inset" or "Vanilla cat cheek"
                or "Short molded whisker" or "Berry candy nose" or "Piped smile",
            AvatarSkin.Koala => label is "Broad koala ear" or "Rose ear cup" or "Rounded ear fringe"
                or "Soft cheek" or "Tall gumdrop nose",
            AvatarSkin.Snowman => label is "Piped smile" or "Rounded carrot nose",
            AvatarSkin.Pineapple => label is "Swept glazed crown leaf" or "Rounded crown base" or "Curved center leaf",
            AvatarSkin.GoldenRetriever => label is "Hanging puppy ear" or "Rounded candy muzzle" or "Licorice nose"
                or "Piped smile" or "Swept retriever cheek fur",
            AvatarSkin.Elephant => label is "Elephant fan ear" or "Pink ear lining" or "Tiny vanilla tusk"
                or "Swept candy detail" or "Rounded trunk tip",
            AvatarSkin.HoneyBear => label is "Rounded bear ear" or "Golden ear center" or "Rounded candy muzzle"
                or "Licorice nose" or "Piped smile",
            AvatarSkin.Reindeer => label is "Reindeer antler beam" or "Antler front branch" or "Antler outside branch"
                or "Vanilla reindeer muzzle" or "Candied cherry nose" or "Piped smile",
            AvatarSkin.Squirrel => label is "Squirrel ear" or "Molded squirrel cheek" or "Caramel nose" or "Vanilla front teeth",
            AvatarSkin.Otter => label is "Small otter ear" or "Latte cheek" or "Rounded candy muzzle"
                or "Licorice nose" or "Piped smile",
            AvatarSkin.Lion => label is "Sculpted candied mane" or "Swept side mane curl" or "Rounded candy muzzle"
                or "Licorice nose" or "Piped smile",
            AvatarSkin.Walrus => label is "Broad whiskered walrus cheek" or "Downturned vanilla walrus tusk"
                or "Walrus whisker dot" or "Small glossy walrus nose",
            _ => false
        };

        void BuildSkinDetails(CandyPlayerRig rig)
        {
            var vanilla = new Color32(255,241,214,255);
            var berry = new Color32(255,107,139,255);
            var cocoa = new Color32(52,29,44,255);
            switch (appearance.skin)
            {
                case AvatarSkin.HoneyBear:
                    Mold("honey bear rounds", Color.clear, b => RoundEars(b,false,false));
                    Mold("honey bear centers", new Color32(255,187,61,255), b => RoundEars(b,true,false));
                    Mold("honey spill", new Color32(255,145,10,255), HoneySpill);
                    Mold("honey bear biscuit", new Color32(255,212,127,255), b => Biscuit(b,.133f,.081f,false));
                    Mold("honey bear grin", cocoa, b => Biscuit(b,.133f,.081f,true));
                    break;
                case AvatarSkin.Reindeer:
                    Mold("caramel antlers", new Color32(189,113,52,255), CaramelAntlers);
                    Mold("deer cream", vanilla, b => Biscuit(b,.125f,.074f,false));
                    Mold("deer grin", cocoa, b => Biscuit(b,.125f,.074f,true,true));
                    Mold("deer cherry", new Color32(244,32,56,255), b => Drop(b,0,-.015f,.252f,.070f,.059f,.062f));
                    break;
                case AvatarSkin.Squirrel:
                    Mold("maple ears", Color.clear, b => MapleEars(b,false));
                    Mold("maple insets", new Color32(255,183,114,255), b => MapleEars(b,true));
                    Mold("maple cheeks", new Color32(255,222,166,255), b => Cheeks(b,.080f,-.064f,.167f,.088f,.071f));
                    Mold("maple grin", cocoa, MapleGrin);
                    Mold("maple teeth", vanilla, MapleTeeth);
                    break;
                case AvatarSkin.Otter:
                    Mold("otter buttons", Color.clear, b => RoundEars(b,false,true));
                    Mold("otter cups", new Color32(210,133,106,255), b => RoundEars(b,true,true));
                    Mold("otter bib", vanilla, b => Biscuit(b,.172f,.083f,false));
                    Mold("otter dimples", cocoa, b => Biscuit(b,.172f,.083f,true));
                    break;
                case AvatarSkin.Lion:
                    Mold("lion sunburst", new Color32(184,75,23,255), SunMane);
                    Mold("lion rounds", Color.clear, LionRounds);
                    Mold("lion cream", vanilla, b => Cheeks(b,.048f,-.066f,.181f,.077f,.061f));
                    Mold("lion nose", cocoa, b => Drop(b,0,-.035f,.232f,.050f,.038f,.024f,0,.43f));
                    break;
                case AvatarSkin.Walrus:
                    Mold("walrus sweep", new Color32(255,220,164,255), WalrusSweep);
                    Mold("walrus ivory", vanilla, WalrusIvory);
                    Mold("walrus button", new Color32(54,45,65,255), b => Drop(b,0,-.032f,.248f,.058f,.036f,.028f,0,.20f));
                    break;
                case AvatarSkin.Cat:
                    Mold("kitten peaks", Color.clear, b => KittenEars(b,false));
                    Mold("kitten velvet", berry, b => KittenEars(b,true));
                    Mold("kitten cream", vanilla, b => Cheeks(b,.049f,-.066f,.187f,.067f,.050f));
                    Mold("kitten heart", berry, b => {
                        for (int s=-1;s<=1;s+=2)
                            Drop(b,.012f*s,-.046f,.239f,.020f,.019f,.015f,.009f*s);
                    });
                    Mold("kitten smile", cocoa, KittenSmile);
                    break;
                case AvatarSkin.Koala:
                    Mold("koala cloud", Color.clear, b => KoalaFans(b,false));
                    Mold("koala cup", new Color32(255,175,183,255), b => KoalaFans(b,true));
                    Mold("koala cheeks", vanilla, b => Cheeks(b,.061f,-.074f,.165f,.080f,.060f));
                    Mold("koala drop", cocoa, b => Drop(b,0,-.025f,.213f,.061f,.080f,.047f,0,-.20f));
                    break;
                case AvatarSkin.Snowman:
                    Mold("snow carrot", new Color32(255,120,26,255), Carrot);
                    Mold("snow grin", cocoa, CoalSmile);
                    if (appearance.hair == AvatarHair.None && appearance.accessories == 0)
                    {
                        Mold("snow cap", new Color32(204,35,65,255), SnowCap);
                        Mold("snow trim", vanilla, SnowTrim);
                    }
                    break;
                case AvatarSkin.Pineapple:
                    Mold("lime quiff", new Color32(134,211,49,255), b => FruitLeaves(b,true));
                    Mold("mint quiff", new Color32(32,163,98,255), b => FruitLeaves(b,false));
                    break;
                case AvatarSkin.GoldenRetriever:
                    Mold("puppy flops", new Color32(185,89,29,255), PuppyEars);
                    Mold("puppy muzzle", vanilla, b => Cheeks(b,.047f,-.060f,.196f,.087f,.059f));
                    Mold("puppy nose", cocoa, b => Drop(b,0,-.036f,.248f,.054f,.034f,.026f,0,.32f));
                    Mold("puppy pant", cocoa, b => Drop(b,0,-.096f,.190f,.077f,.054f,.038f));
                    Mold("puppy tongue", berry, PuppyTongue);
                    break;
                case AvatarSkin.Elephant:
                    Mold("elephant fan", Color.clear, b => ElephantFans(b,false));
                    Mold("elephant blush", new Color32(252,155,178,255), b => ElephantFans(b,true));
                    Mold("elephant curl", Color.clear, Trunk);
                    Mold("elephant ivory", vanilla, Tusks);
                    break;
                case AvatarSkin.Penguin:
                    Mold("penguin chest tufts", Color.clear, b => PenguinDown(b,false), 0);
                    if (rig.ChestBone)
                        pieces[pieces.Count - 1].renderer.transform.SetParent(rig.ChestBone,false);
                    Mold("penguin flank tufts", Color.clear, b => PenguinDown(b,true), 0);
                    if (rig.SpineBone)
                        pieces[pieces.Count - 1].renderer.transform.SetParent(rig.SpineBone,false);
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

        static void RoundEars(Builder b,bool inset,bool otter)
        {
            for (int s=-1;s<=1;s+=2)
            {
                float x = s*(otter ? .192f : .166f);
                float y = otter ? .089f : .157f;
                float r = otter ? .066f : .101f;
                if (inset) Drop(b,x,y,r*.44f,r*.64f,r*.64f,r*.22f);
                else Drop(b,x,y,-.013f,r,r,r*.69f);
            }
        }

        static void HoneySpill(Builder b)
        {
            Drop(b,.155f,.219f,.016f,.081f,.047f,.064f,-.014f);
            Drip(.121f,.102f,.024f);
            Drip(.186f,.145f,.017f);

            void Drip(float x,float end,float radius)
            {
                b.Surface((a,t) => {
                    float h = .5f-.5f*Mathf.Cos(t*Mathf.PI);
                    float r = radius*Mathf.Sin(t*Mathf.PI)*(1.58f+.74f*Mathf.Cos(2*t*Mathf.PI));
                    return new Vector3(x+r*Mathf.Sin(a),Mathf.Lerp(end-radius,.239f,h),
                        .077f-.023f*h+r*Mathf.Cos(a));
                },24,16);
            }
        }

        static void Biscuit(Builder b,float width,float height,bool details,bool cherry=false)
        {
            if (!details)
            {
                Drop(b,0,-.064f,.178f,width,height,.080f);
                return;
            }

            // Place the smile and dimples on the same ellipsoid as the muzzle.
            Vector3 Face(float u,float v) => new Vector3(width*u,-.064f+height*v,
                .178f+.080f*Mathf.Sqrt(1-u*u-v*v));
            if (!cherry) Drop(b,0,-.034f,.249f,.048f,.031f,.023f,0,.28f);
            Vector3 Smile(float t)
            {
                float x = 2*t-1;
                return Face(.49f*x,(cherry ? -.52f : -.42f)+.29f*x*x);
            }
            b.Tube(Smile,t => .006f,24);
            for (int s=-1;s<=1;s+=2)
            {
                b.Sphere(Smile(s<0 ? 0 : 1),Vector3.one*.006f);
                if (width < .16f) continue;
                b.Sphere(Face(.56f*s,.18f),Vector3.one*.008f);
                b.Sphere(Face(.72f*s,.09f),Vector3.one*.007f);
                b.Sphere(Face(.64f*s,-.064f),Vector3.one*.007f);
            }
        }

        static float RoundTip(float t,float start)
        {
            float u = Mathf.InverseLerp(start,1,t);
            return Mathf.Sqrt(1-u*u);
        }

        static void CaramelAntlers(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
            {
                Vector3 Beam(float t) => new Vector3(s*(.107f+.145f*t+.024f*Mathf.Sin(Mathf.PI*t)),
                    .151f+.304f*t,-.040f-.054f*t);
                b.Tube(Beam,t => (.038f-.018f*t)*RoundTip(t,.94f),36,14);
                Branch(Beam(.42f),-.048f,.123f);
                Branch(Beam(.61f),.110f,.087f);
                void Branch(Vector3 start,float dx,float dy)
                {
                    Vector3 Tip(float t) => start+new Vector3(s*dx*Mathf.Sin(t*1.45f),dy*t,.019f*t);
                    b.Tube(Tip,t => (.027f-.009f*t)*RoundTip(t,.84f),22,12);
                }
            }
        }

        static void MapleEars(Builder b,bool inset)
        {
            for (int s=-1;s<=1;s+=2)
            {
                if (inset) Drop(b,s*.142f,.198f,.036f,.035f,.065f,.020f,s*.012f,-.25f);
                else Drop(b,s*.137f,.195f,-.011f,.067f,.118f,.063f,s*.023f,-.35f);
            }
        }

        static void MapleGrin(Builder b)
        {
            Drop(b,0,-.046f,.216f,.038f,.025f,.024f,0,.32f);
            Drop(b,0,-.085f,.204f,.065f,.032f,.020f);
            b.Tube(t => new Vector3(0,-.046f-.035f*t,.221f),t => .006f,8);
        }

        static void MapleTeeth(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
                b.Surface((a,t) => {
                    float h = -Mathf.Cos(t*Mathf.PI);
                    float r = Mathf.Sqrt(Mathf.Max(0,Mathf.Sin(t*Mathf.PI)));
                    return new Vector3(s*.023f+.021f*r*Mathf.Sin(a),-.108f+.029f*h,
                        .212f+.016f*r*Mathf.Cos(a)+.005f*h);
                },14,16);
        }

        static void SunMane(Builder b)
        {
            // One scalloped ring keeps the curls joined behind the head.
            b.Surface((a,t) => {
                float u = t*2*Mathf.PI;
                float wave = .022f*Mathf.Cos(10*u+.47f*Mathf.Sin(a));
                float r = .216f+(.105f+wave)*Mathf.Cos(a);
                return new Vector3(r*Mathf.Cos(u),.032f+.90f*r*Mathf.Sin(u),-.047f-.124f*Mathf.Sin(a));
            },100,20);
        }

        static void LionRounds(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
                Drop(b,.163f*s,.154f,.055f,.066f,.065f,.056f);
        }

        static void WalrusSweep(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
                b.Surface((a,t) => {
                    float h = -Mathf.Cos(Mathf.PI*t);
                    float u = .5f+.5f*s*h;
                    float r = Mathf.Sin(Mathf.PI*t)*(1.41f-.91f*u);
                    return new Vector3(.091f*h+s*.081f,-.059f-.088f*u*u+.059f*r*Mathf.Cos(a),
                        .199f-.051f*u*u+.055f*r*Mathf.Sin(a));
                },24,20);
        }

        static void WalrusIvory(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
                b.Tube(t => new Vector3(s*(.082f+.040f*t-.046f*t*t),-.094f-.175f*t,
                    .178f+.079f*t-.015f*Mathf.Sin(t*Mathf.PI)),t => .031f*Mathf.Pow(1-t,.61f),22,16);
        }

        static void Drop(Builder b, float x, float y, float z, float width, float height,
            float depth, float lean = 0, float taper = 0)
        {
            b.Surface((a,t) => {
                float h = -Mathf.Cos(Mathf.PI*t);
                float r = Mathf.Sin(Mathf.PI*t)*(1+taper*h);
                return new Vector3(x+lean*h+width*r*Mathf.Sin(a),y+height*h,z+depth*r*Mathf.Cos(a));
            },16,22);
        }

        static void Cheeks(Builder b,float x,float y,float z,float width,float height)
        {
            for (int s=-1;s<=1;s+=2)
                Drop(b,s*x,y,z,width,height,.054f);
        }

        static void KittenEars(Builder b,bool pink)
        {
            for (int s=-1;s<=1;s+=2)
            {
                if (pink) Drop(b,s*.161f,.214f,.061f,.046f,.071f,.019f,.024f*s,-.47f);
                else Drop(b,s*.154f,.216f,.000f,.083f,.127f,.075f,.043f*s,-.53f);
            }
        }

        static void KittenSmile(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
            {
                b.Tube(t => new Vector3(s*.083f*t,-.055f-.027f*Mathf.Sin(Mathf.PI*t*.84f),
                    .230f+.005f*Mathf.Sin(Mathf.PI*t)-.012f*t*t*t),t => .006f,16);
                for (int j=0;j<2;j++)
                    b.Tube(t => new Vector3(s*(.080f+.103f*t),-.063f-.019f*j+(.031f-.052f*j)*t,
                        .216f-.056f*t),t => .007f*(1-.88f*t),8);
            }
        }

        static void KoalaFans(Builder b,bool pink)
        {
            for (int s=-1;s<=1;s+=2)
            {
                if (pink) Drop(b,s*.233f,.098f,.039f,.096f,.098f,.041f,.016f*s);
                else Drop(b,s*.223f,.105f,-.032f,.142f,.145f,.092f,.019f*s);
            }
        }

        static void SnowCap(Builder b)
        {
            Drop(b,-.020f,.186f,-.009f,.195f,.134f,.191f,-.036f);
            Drop(b,-.090f,.253f,-.013f,.118f,.088f,.120f,-.064f);
        }

        static void SnowTrim(Builder b)
        {
            b.Surface((a,t) => {
                float f = t*2*Mathf.PI;
                float r = .195f+.031f*Mathf.Cos(f);
                return new Vector3(r*Mathf.Sin(a),.135f+.042f*Mathf.Sin(f)+.024f*Mathf.Sin(a),r*Mathf.Cos(a));
            },14,40);
            Drop(b,-.194f,.296f,-.019f,.072f,.075f,.072f);
        }

        static void Carrot(Builder b)
        {
            b.Tube(t => new Vector3(.066f*t*t,-.013f+.025f*t*t,.172f+.199f*t),
                t => .057f*Mathf.Pow(1-t,.73f),24,20);
        }

        static void CoalSmile(Builder b)
        {
            for (int j=-3;j<=3;j++)
            {
                float x = j*.036f;
                float y = -.093f+.0049f*j*j;
                float z = .217f*Mathf.Sqrt(1-(x*x+y*y)/.049f);
                Drop(b,x,y,z,.014f,.015f,.014f);
            }
        }

        static void FruitLeaves(Builder b,bool lime)
        {
            if (lime)
            {
                Leaf(-.133f,.344f,-.085f,.073f);
                Leaf(.202f,.260f,.083f,.071f);
                Leaf(-.086f,.202f,.166f,.059f);
            }
            else
            {
                Leaf(.096f,.406f,-.115f,.105f);
                Leaf(-.228f,.233f,.035f,.083f);
                Leaf(.012f,.286f,.120f,.079f);
                Leaf(.156f,.236f,-.178f,.087f);
            }

            void Leaf(float x,float height,float z,float width)
            {
                b.Surface((a,t) => {
                    float h = .5f-.5f*Mathf.Cos(t*Mathf.PI);
                    float r = width*Mathf.Sin(t*Mathf.PI)*(1.37f-.95f*h);
                    return new Vector3(x*(.22f+.78f*h*h)+r*Mathf.Sin(a),
                        .149f+height*h,z*(.36f+.64f*h*h)+r*.77f*Mathf.Cos(a));
                },18,16);
            }
        }

        static void PuppyEars(Builder b)
        {
            Drop(b,-.230f,.003f,-.002f,.081f,.172f,.091f,.037f,-.28f);
            Drop(b,.243f,.069f,.000f,.101f,.125f,.089f,-.084f,-.05f);
        }

        static void PuppyTongue(Builder b)
        {
            b.Surface((a,t) => {
                float h = -Mathf.Cos(Mathf.PI*t);
                float r = Mathf.Sin(Mathf.PI*t);
                return new Vector3(.020f-.018f*h+.041f*r*Mathf.Sin(a),
                    -.116f+.047f*h,.240f-.026f*h-.026f*h*h+.020f*r*Mathf.Cos(a));
            },20,20);
        }

        static void ElephantFans(Builder b,bool pink)
        {
            for (int s=-1;s<=1;s+=2)
            {
                if (pink) Drop(b,.250f*s,.019f,.012f,.114f,.147f,.049f,.024f*s,.22f);
                else Drop(b,.237f*s,.021f,-.051f,.159f,.193f,.089f,.037f*s,.22f);
            }
        }

        static void Trunk(Builder b)
        {
            b.Tube(t => new Vector3(.114f*t*t,-.031f-.181f*Mathf.Sin(t*2.66f),
                .147f+.237f*(1-Mathf.Pow(1-t,1.45f))),t => {
                float tip = Mathf.InverseLerp(.89f,1,t);
                return (.079f-.040f*t+.009f*Mathf.Pow(t,8))*Mathf.Sqrt(1-tip*tip);
            },48,20);
        }

        static void Tusks(Builder b)
        {
            for (int s=-1;s<=1;s+=2)
                b.Tube(t => new Vector3(s*(.078f+.038f*t),-.083f-.038f*Mathf.Sin(t*3.6f),
                    .127f+.148f*t),t => .032f*Mathf.Sqrt(1-t),16,14);
        }

        static void PenguinDown(Builder b, bool lower)
        {
            // Stagger the tufts in height and sweep so the neck stays clear.
            if (lower)
            {
                Feather(1.08f,1.30f,1.038f,.928f,.040f,.030f);
                Feather(-1.34f,-1.52f,.967f,.872f,.038f,.025f);
                Feather(2.89f,3.04f,1.045f,.928f,.043f,.024f);
            }
            else
            {
                Feather(-.24f,-.41f,1.296f,1.19f,.046f,.025f);
                Feather(1.03f,1.42f,1.305f,1.202f,.047f,.045f);
                Feather(-.82f,-1.12f,1.206f,1.085f,.048f,.034f);
                Feather(-2.16f,-2.48f,1.293f,1.167f,.051f,.031f);
                Feather(2.02f,2.31f,1.217f,1.10f,.042f,.030f);
            }

            void Feather(float root, float tip, float top, float bottom, float width, float lift)
            {
                b.Surface((a,t) =>
                {
                    float h = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                    float angle = Mathf.Lerp(tip,root,h);
                    float height = Mathf.Lerp(bottom,top,h);
                    float plume = Mathf.Sin(Mathf.PI*t)*(.57f+.77f*h);
                    float along = width*plume*Mathf.Sin(a);
                    float radius = .156f+.055f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.93f,1.14f,height))
                        -.059f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(1.20f,1.31f,height));
                    radius += lift*(1-h)*(1-h)-.025f*h+.022f*plume*Mathf.Cos(a);
                    float x = Mathf.Sin(angle);
                    float z = Mathf.Cos(angle);
                    return new Vector3(x*radius+z*along,height,.72f*(z*radius-x*along));
                },16,16);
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
