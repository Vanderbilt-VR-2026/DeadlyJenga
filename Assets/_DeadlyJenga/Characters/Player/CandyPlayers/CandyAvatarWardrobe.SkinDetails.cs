using System;
using DeadlyJenga.Core;
using UnityEngine;
using Builder = DeadlyJenga.CandyPlayers.CandyAccessoryMeshes.Builder;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
#if UNITY_EDITOR
        // WardrobeFitChecks can put the original and revised art through exactly the same poses.
        internal bool PreviewOriginalArt { get; set; }
#else
        const bool PreviewOriginalArt = false;
#endif

        // Head-local inlays share one cached mesh per finish and follow the existing head scale.
        void BuildSkinDetails(CandyPlayerRig rig)
        {
            var cream = new Color32(255,239,201,255);
            var berry = new Color32(245,77,99,255);
            var gold = new Color32(255,174,45,255);
            var cocoa = new Color32(59,26,33,255);
            void Layer(string name, Color finish, Action<Builder> build)
            {
                Add(rig, "skin detail " + appearance.skin + " " + name, 1, Tone.Cream, build);
                var p = pieces[pieces.Count - 1];
                p.headgear = true;
                p.finish = finish;
                p.renderer.sharedMaterial = rig.DefaultSurface();
            }

            bool BareCrown() => appearance.hair == AvatarHair.None &&
                (appearance.accessories & ~(AvatarAccessory.Glasses | AvatarAccessory.Cape | AvatarAccessory.AngelWings |
                    AvatarAccessory.ButterflyWings | AvatarAccessory.DragonWings)) == 0;

            switch (appearance.skin)
            {
                case AvatarSkin.Gingerbread:
                    Layer("sugar piping", cream, b =>
                    {
                        b.Tube(u =>
                        {
                            float t = u*2-1;
                            return FacePoint(.105f*t,-.072f+.041f*t*t);
                        }, _ => .011f, 28);
                        b.Tube(u =>
                        {
                            float a = (u-.5f)*2.32f;
                            float r = .174f + .009f * Mathf.Cos(10*a);
                            return FacePoint(r*Mathf.Sin(a),r*Mathf.Cos(a));
                        }, _ => .010f, 64);
                        for (int s = -1; s <= 1; s += 2)
                            Drop(b,s*.089f,.107f,.032f,.012f,-s*14);
                    });
                    Layer("cherry buttons",berry,b =>
                    {
                        for (int s = -1; s <= 1; s += 2)
                            Drop(b,s*.116f,-.028f,.028f,.026f);
                    });
                    break;
                case AvatarSkin.Fox:
                    Layer("whipped cheek tips",cream,b =>
                    {
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.Cone(new Vector3(s*.141f,-.063f,.149f),new Vector3(s*.253f,-.005f,.083f),.055f,.003f,16);
                            b.Cone(new Vector3(s*.137f,-.085f,.139f),new Vector3(s*.236f,-.086f,.089f),.045f,.003f,16);
                            Drop(b,s*.092f,.105f,.030f,.013f,s*18);
                        }
                    });
                    Layer("cocoa freckles",cocoa,b =>
                    {
                        for (int s = -1; s <= 1; s += 2)
                        {
                            b.Sphere(new Vector3(s*.066f,-.061f,.226f),Vector3.one*.007f);
                            b.Sphere(new Vector3(s*.098f,-.073f,.229f),Vector3.one*.0075f);
                            b.Sphere(new Vector3(s*.123f,-.054f,.225f),Vector3.one*.006f);
                        }
                    });
                    break;
                case AvatarSkin.Penguin:
                    Layer("tangerine bill",gold,b =>
                    {
                        b.Sphere(new Vector3(0,-.084f,.265f),new Vector3(.060f,.033f,.066f));
                        for (int s = -1; s <= 1; s += 2)
                            b.Sphere(new Vector3(.091f*s,-.004f,.219f),new Vector3(.033f,.013f,.008f));
                    });
                    Layer("bill seam",cocoa,b =>
                        b.Sphere(new Vector3(0,-.068f,.297f),new Vector3(.064f,.007f,.064f)));
                    if (BareCrown())
                        Layer("blueberry crest",Color.clear,b =>
                        {
                            for (int s = -1; s <= 1; ++s)
                                b.Sphere(new Vector3(s*.044f,.231f,-.021f),new Vector3(.033f,.074f,.049f),
                                    Quaternion.Euler(-26,0,-21-s*26));
                        });
                    break;
                case AvatarSkin.Axolotl:
                    Layer("coral frills",new Color32(255,101,153,255),b =>
                    {
                        for (int s = -1; s <= 1; s += 2)
                        for (int g = 0; g < 3; ++g)
                        {
                            float angle = .51f - .27f*g;
                            var root = new Vector3(s*(.266f+.009f*g),.156f-.099f*g,-.028f-.017f*g);
                            for (int j = 0; j < 4; j++)
                            {
                                float x = .008f + .027f*j;
                                var center = root + new Vector3(s*x, x*Mathf.Sin(angle),.025f);
                                b.Sphere(center,new Vector3(.016f,.073f-j*.005f,.017f),Quaternion.Euler(0,0,-s*(42+angle*45)));
                            }
                        }
                    });
                    Layer("pearl speckles",new Color32(255,197,207,255),b =>
                    {
                        for (int s = -1; s <= 1; s += 2)
                        {
                            Drop(b,s*.127f,-.034f,.018f,.011f);
                            Drop(b,s*.16f,-.008f,.011f,.01f);
                            Drop(b,s*.166f,-.055f,.008f,.008f);
                            Drop(b,s*.064f,.117f,.012f,.016f);
                        }
                        Drop(b,0,.139f,.020f,.026f);
                    });
                    break;
                case AvatarSkin.Rabbit:
                    Layer("sugar teeth",cream,b =>
                    {
                        for (int s=-1; s<=1; s+=2)
                        {
                            b.Box(new Vector3(s*.016f,-.143f,.241f),new Vector3(.030f,.048f,.026f));
                            b.Beam(new Vector3(s*.094f,-.074f,.237f),new Vector3(s*.216f,-.047f,.205f),.005f);
                            b.Beam(new Vector3(s*.093f,-.091f,.238f),new Vector3(s*.205f,-.110f,.201f),.005f);
                        }
                    });
                    Layer("sorbet cheeks",new Color32(255,146,138,255),b =>
                    {
                        for (int s=-1; s<=1; s+=2)
                        {
                            Drop(b,s*.154f,-.032f,.035f,.018f);
                        }
                    });
                    break;
                case AvatarSkin.Cat:
                    Layer("blackberry tabby",new Color32(103,68,156,255),b =>
                    {
                        Drop(b,0,.154f,.024f,.074f);
                        for (int s=-1; s<=1; s+=2)
                        {
                            Drop(b,s*.065f,.15f,.017f,.051f,-s*25);
                            Drop(b,s*.177f,.035f,.046f,.014f,s*21);
                            Drop(b,s*.174f,-.008f,.037f,.012f,s*8);
                        }
                    });
                    break;
                case AvatarSkin.Koala:
                    Layer("vanilla ear ruff",cream,b =>
                    {
                        for (int s=-1; s<=1; s+=2)
                        {
                            for (int i=0; i<9; ++i)
                            {
                                float a = (i-4)*.41f;
                                b.Sphere(new Vector3(s*(.196f+.086f*Mathf.Cos(a)),.104f+.089f*Mathf.Sin(a),.006f),
                                    new Vector3(.032f,.029f,.036f));
                            }
                            Drop(b,s*.086f,.106f,.024f,.012f,s*20);
                        }
                    });
                    if (BareCrown())
                        Layer("blueberry curl",Color.clear,b =>
                        {
                            b.Sphere(new Vector3(-.023f,.204f,.01f),new Vector3(.085f,.049f,.074f),Quaternion.Euler(0,0,14));
                            b.Cone(new Vector3(.015f,.213f,0),new Vector3(.112f,.274f,-.02f),.046f,.003f,16);
                        });
                    break;
                case AvatarSkin.Snowman:
                    Layer("licorice smile",cocoa,b =>
                    {
                        for (int i=-3; i<=3; ++i)
                        {
                            float x = i*.030f;
                            Drop(b,x,-.107f+4.8f*x*x,.013f,.013f);
                        }
                    });
                    Layer("frosted berry cheeks",new Color32(255,127,119,255),b =>
                    {
                        for (int s=-1;s<=1;s+=2)
                            Drop(b,s*.132f,-.036f,.035f,.021f);
                    });
                    if (BareCrown())
                        Layer("holly leaves",new Color32(38,172,113,255),b =>
                        {
                            b.Sphere(new Vector3(.165f,.16f,.075f),new Vector3(.093f,.031f,.026f),Quaternion.Euler(0,-10,22));
                            b.Sphere(new Vector3(.107f,.204f,.081f),new Vector3(.035f,.091f,.026f),Quaternion.Euler(0,0,11));
                        });
                    if (BareCrown())
                        Layer("holly berries",berry,b =>
                        {
                            b.Sphere(new Vector3(.107f,.166f,.121f),Vector3.one*.034f);
                            b.Sphere(new Vector3(.157f,.132f,.111f),Vector3.one*.031f);
                            b.Sphere(new Vector3(.101f,.128f,.144f),Vector3.one*.029f);
                        });
                    break;
                case AvatarSkin.Pineapple:
                    Layer("citrus crown",new Color32(156,214,49,255),b =>
                    {
                        for (int s=-1;s<=1;s+=2)
                        {
                            b.Sphere(new Vector3(s*.104f,.248f,.121f),new Vector3(.040f,.105f,.024f),
                                Quaternion.Euler(15,0,-s*51));
                            b.Cone(new Vector3(s*.087f,.255f,.095f),new Vector3(s*.136f,.404f,.061f),.039f,.002f,12);
                        }
                        b.Sphere(new Vector3(0,.272f,.15f),new Vector3(.036f,.105f,.023f),Quaternion.Euler(15,0,16));
                    });
                    Layer("toasted dimples",new Color32(194,75,17,255),b =>
                    {
                        for (int s=-1;s<=1;s+=2)
                        {
                            Drop(b,s*.105f,-.039f,.011f,.015f);
                            Drop(b,s*.136f,-.027f,.009f,.013f);
                            Drop(b,s*.127f,-.068f,.007f,.010f);
                        }
                    });
                    break;
                case AvatarSkin.Dragon:
                    Layer("amber scales",gold,b =>
                    {
                        Drop(b,0,.118f,.029f,.046f);
                        for (int s=-1;s<=1;s+=2)
                        {
                            Drop(b,s*.053f,.144f,.016f,.026f,-s*26);
                            Drop(b,s*.172f,-.018f,.023f,.015f,s*31);
                            Drop(b,s*.184f,.018f,.018f,.012f,s*31);
                            b.Sphere(new Vector3(s*.103f,.076f,.215f),Vector3.one*.007f);
                            b.Cone(new Vector3(s*.198f,-.035f,-.056f),new Vector3(s*.313f,.006f,-.145f),.043f,.002f,12);
                        }
                    });
                    Layer("dark jade snout",new Color32(11,82,69,255),b =>
                    {
                        for (int s=-1;s<=1;s+=2)
                            b.Ring(new Vector3(s*.063f,-.039f,.304f),.021f,.006f,Quaternion.Euler(-14,s*15,0),new Vector2(1,.74f));
                    });
                    break;
            }
        }

        // Reuse the sculpt's own asymmetric insets instead of laying a second shape on top.
        void FinishDetail(Renderer renderer, string label)
        {
            Color? pigment = (appearance.skin, label) switch
            {
                (AvatarSkin.Rabbit, "Honey ear inset") => new Color32(255,146,138,255),
                (AvatarSkin.Cat, "Berry cream ear inset") => new Color32(255,137,173,255),
                (AvatarSkin.Fox, "Toast ear insert") => new Color32(255,211,153,255),
                (AvatarSkin.Axolotl, "Pale gill tip") => new Color32(255,174,196,255),
                _ => null
            };
            bool wing = appearance.skin == AvatarSkin.Dragon && label == "Cherry wing membrane";
            if (!pigment.HasValue && !wing) return;
            renderer.GetPropertyBlock(properties,0);
            if (pigment.HasValue) properties.SetColor("_BaseColor",pigment.Value);
            if (wing)
            {
                properties.SetFloat("_Smoothness",.44f);
                properties.SetFloat("_ClearCoatMask",0);
            }
            renderer.SetPropertyBlock(properties,0);
        }

        // Follow the curved surface instead of laying the pattern on a flat plane.
        static Vector3 FacePoint(float x, float y) =>
            new Vector3(x,y,.215f * Mathf.Sqrt(Mathf.Max(.001f, 1 - (x*x+y*y)/(.22f*.22f))));

        static void Drop(Builder b, float x, float y, float width, float height, float tilt = 0)
        {
            var normal = FacePoint(x,y);
            var rotation = Quaternion.FromToRotation(Vector3.forward,normal.normalized) * Quaternion.Euler(0,0,tilt);
            b.Sphere(normal, new Vector3(width,height,.009f),rotation);
        }
    }
}
