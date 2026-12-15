#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using Builder = DeadlyJenga.CandyPlayers.CandyAccessoryMeshes.Builder;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] CandySamplerNames =
        {
            "Soda Shark", "Pearl Narwhal", "Cherry Crab", "Grape Octopus", "Snow Seal",
            "Peach Pig", "Milk Cow", "Sugar Lamb", "Lemon Duck", "Maple Goat",
            "Mochi Mouse", "Toffee Hedgehog", "Cocoa Skunk", "Mandarin Capybara", "Choco Beaver",
            "Mango Tiger", "Soda Hippo", "Honey Giraffe", "Guava Flamingo", "Mint Rhino",
        };

        public void PreviewCandySampler(CandyPlayerRig rig, string name)
        {
            var study = new CandyStudy();
            study.Sculpt(name);
            MountStudy(rig,name,study);
        }

        void MountStudy(CandyPlayerRig rig, string name, CandyStudy study)
        {
            rig.SetTint(study.tint);
            foreach (var entry in study.parts)
            {
                var (bone,color) = entry.Key;
                Add(rig, name + " " + bone + " " + ColorUtility.ToHtmlStringRGBA(color), bone, Tone.Cream, entry.Value);
                var piece = pieces[pieces.Count-1];
                piece.renderer.sharedMaterial = rig.DefaultSurface();
                piece.headgear = true;
                piece.finish = color;
            }
            Primary = new Color(-1,-1,-1);
            RefreshPalette(rig);
        }

        // Only instantiated for the explicit Lobby audition. Dimensions below are millimetres.
        sealed partial class CandyStudy
        {
            public Color tint;
            public readonly Dictionary<(int,Color),Action<Builder>> parts = new();
            static Color C(int rgb) => new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
            static Vector3 V(float x,float y,float z) => new Vector3(x,y,z);
            static readonly Color Body = Color.clear, Ink = C(0x29172e), Milk = C(0xfff3d9),
                Rose = C(0xff7083), Jam = C(0xd93259), Cocoa = C(0x68302c), Gold = C(0xffbc26),
                White = C(0xfffefe), Plum = C(0x50224a), Mint = C(0x39c59a);
            static readonly int[] Sides = { -1,1 };
            const int Torso = 0;

            void Paint(Color c, Action<Builder> draw, int bone)
            {
                parts.TryGetValue((bone,c),out var previous);
                parts[(bone,c)] = previous + draw;
            }
            void Oval(Color c, Vector3 center, float x,float y,float z,float tilt=0,int bone=1,float pitch=0,float yaw=0)
            {
                var rot = Quaternion.Euler(pitch,yaw,tilt);
                Paint(c,b => b.Surface((a,t) =>
                {
                    float r = Sin(t*PI);
                    return .001f*(center + rot*V(x*r*Sin(a),-y*Cos(t*PI),z*r*Cos(a)));
                }, x+y+z>145 ? 18 : 10, x+y+z>145 ? 28 : 16),bone);
            }
            void Dot(Color c,Vector3 p,float r,int bone=1) => Oval(c,p,r,r,r,0,bone);
            void Line(Color c, Func<float,Vector3> path,float radius,int bone=1,float end=-1)
            {
                float tip = end<0 ? radius : end;
                Paint(c,b=>b.Tube(t=>.001f*path(t),t=>.001f*Lerp(radius,tip,t),28,12),bone);
                Dot(c,path(0),radius,bone);
                Dot(c,path(1),tip,bone);
            }
            // Smooth tapered cross sections for fins, ears and horns.
            void Petal(Color c,Func<float,Vector3> axis,float width,float depth,int bone=1,float taper=.64f)
            {
                Paint(c,b=>b.Surface((a,t)=>
                {
                    float u=.5f-.5f*Cos(PI*t);
                    float r=Sin(PI*t)*(1+taper*(1-2*u));
                    return .001f*(axis(u)+V(width*r*Sin(a),0,depth*r*Cos(a)));
                },24,24),bone);
            }
            static Vector3 Face(float x,float y,float add=0) =>
                V(x,y,215*Sqrt(Max(0,1-(x*x+y*y)/48400))+add);
            void Eyes(float x=93,float y=36,float size=34,float shift=0)
            {
                foreach(int s in Sides)
                {
                    var p=Face(x*s,y,shift);
                    Oval(Ink,p,size,size*1.17f,size*.72f);
                    Dot(White,p+V(-.23f,.36f,.66f)*size,size*.24f);
                }
            }
            void Smile(float width=58,float y=-51,float lift=27)
            {
                Line(Ink,t=>Face(width*(2*t-1),y+lift*(2*t-1)*(2*t-1),2),7);
            }
            void Cheeks(Color color,float y=-20,float x=143)
            {
                foreach(int s in Sides)
                    Oval(color,Face(x*s,y),34,18,11,0,1,0,s*42);
            }
            void Bib(Color color,float width=121)
            {
                Oval(color,V(0,1047,116),width,197,76,0,Torso);
            }
            void ButtonNose(Color c,float y=-13,float z=265,float size=32)
            {
                Oval(c,V(0,y,z),size,size*.69f,size*.73f);
            }
            void Ears(float x,float y,float r,Color inner)
            {
                foreach(int s in Sides)
                {
                    Dot(Body,V(s*x,y,0),r);
                    Oval(inner,V(s*x,y,.68f*r),.73f*r,.72f*r,.36f*r);
                }
            }
            void Whiskers(Color c)
            {
                foreach(int s in Sides)
                for(int i=0;i<2;i++)
                {
                    float dy=24-i*46;
                    Line(c,t=>V(s*(73+160*t),-55+dy*(.35f+t),232-95*t*t),5,1,2);
                }
            }
            void Pads(Color c)
            {
                foreach(int s in Sides)
                    Oval(c,V(s*50,-48,201),68,55,52,-s*12);
            }
            public void Sculpt(string name)
            {
                switch(name)
                {
                    case "Soda Shark": Shark(); break;
                    case "Pearl Narwhal": Narwhal(); break;
                    case "Cherry Crab": Crab(); break;
                    case "Grape Octopus": Octopus(); break;
                    case "Snow Seal": Seal(); break;
                    case "Peach Pig": Pig(); break;
                    case "Milk Cow": Cow(); break;
                    case "Sugar Lamb": Lamb(); break;
                    case "Lemon Duck": Duck(); break;
                    case "Maple Goat": Goat(); break;
                    case "Mochi Mouse": Mouse(); break;
                    case "Toffee Hedgehog": Hedgehog(); break;
                    case "Cocoa Skunk": Skunk(); break;
                    case "Mandarin Capybara": Capybara(); break;
                    case "Choco Beaver": Beaver(); break;
                    case "Mango Tiger": Tiger(); break;
                    case "Soda Hippo": Hippo(); break;
                    case "Honey Giraffe": Giraffe(); break;
                    case "Guava Flamingo": Flamingo(); break;
                    case "Mint Rhino": Rhino(); break;
                    default: throw new ArgumentException(name);
                }
            }

            void Shark()
            {
                tint=C(0x328fea);
                Petal(Body,t=>V(0,154+222*t,22-162*t*t),36,104);
                Oval(Milk,V(0,-77,141),176,104,78);
                Eyes(136,38,27);
                // The upper gum and the tooth roots follow the same curved surface.
                Paint(Ink,b=>b.Surface((a,t)=>
                {
                    float u = -Cos(PI*t);
                    float r = Sin(PI*t);
                    return .001f*V(112*u,-66+39*u*u+42*r*Cos(a),213-24*u*u+18*r*Sin(a));
                },36,24),1);
                for(int i=-2;i<=2;i++)
                {
                    float x=34*i;
                    float u=x/112;
                    float gum=-66+39*u*u+38*Sqrt(1-u*u);
                    Petal(Milk,t=>V(x,gum-38+41*t,230-31*u*u-10*t*t),14,9,1,-.65f);
                }
                foreach(int s in Sides)
                {
                    for(int i=0;i<3;i++)
                    {
                        float z=54-30*i;
                        Line(C(0x1555a2),t=>V(s*(218- .0024f*(z*z+Pow(62*t-31,2))),-31+62*t,z+10*Sin(t*PI)),5);
                    }
                    Oval(Body,V(s*197,1100,-118),63,171,43,s*49,Torso,17);
                }
                Bib(Milk);
            }

            void Narwhal()
            {
                tint=C(0x53d4e6);
                Petal(Gold,t=>V(0,165+246*t,84+68*t),47,46);
                Vector3 Twist(float t)
                {
                    float u=.20f+.72f*t;
                    float r=46*2*Sqrt(u*(1-u))*(1+.64f*(1-2*u));
                    return V(r*Sin(PI*6*t),165+246*u,84+68*u+r*Cos(PI*6*t));
                }
                Line(Milk,Twist,8,1,4);
                Eyes(109,22,32);
                Smile(51,-48,22);
                Cheeks(Rose,-39);
                Bib(Milk);
                Line(Body,t=>V(0,806+161*t*t,-109-259*t),74,Torso,38);
                foreach(int s in Sides)
                    Oval(Body,V(s*72,1009,-369),110,48,49,s*27,Torso);
                foreach(int s in Sides)
                    for(int i=0;i<3;i++) Dot(C(0x2fb2cf),Face(s*(58+33*i),119-16*i,-7),18-i*3);
            }

            void Crab()
            {
                tint=C(0xfa4233);
                foreach(int s in Sides)
                {
                    Line(Body,t=>V(s*(89+33*t),148+89*t,44),34);
                    Dot(Body,V(s*122,236,44),72);
                    Oval(Milk,V(s*122,238,82),58,60,42);
                    Oval(Ink,V(s*115,238,117),29,36,18);
                    Dot(White,V(s*115-8,251,132),8);
                    Line(Body,t=>V(s*(148+208*t),1116+124*t+53*t*t,-125-66*t),35,Torso,29);
                    Oval(Body,V(s*359,1317,-190),101,90,72,0,Torso);
                    Petal(Body,t=>V(s*(401+43*Sin(PI*t)-20*t),1303+183*t,-188),60,61,Torso);
                    Petal(Body,t=>V(s*(322-34*Sin(PI*t)+13*t),1314+119*t,-183),46,47,Torso);
                }
                Cheeks(C(0xff9774),23);
                Smile(105,-39,48);
                Oval(C(0xb6263c),V(0,1052,-121),203,221,96,0,Torso);
                Bib(C(0xffad69));
            }

            void Octopus()
            {
                tint=C(0xb062ec);
                Eyes(106,40,31);
                Oval(Plum,V(0,-37,222),37,32,14);
                Line(Rose,t=>V(42*Sin(2*PI*t),-37+37*Cos(2*PI*t),223),14);
                for(int i=0;i<8;i++)
                {
                    float a=PI*(i+.5f)/4;
                    Vector3 Curl(float t)
                    {
                        float d=127+155*t;
                        return V(d*Sin(a+.24f*t),-100-104*Sin(t*2.18f)+76*t*t,d*Cos(a+.24f*t));
                    }
                    Line(Body,Curl,58,1,24);
                    Dot(C(0xff9ada),Curl(.89f)+V(0,-25,0),12);
                }
                foreach(int s in Sides)
                    for(int i=0;i<3;i++) Dot(C(0x8133ad),Face(s*(114-27*i),98+20*i,-4),17-3*i);
            }

            void Seal()
            {
                tint=C(0xc3e5f2);
                Eyes(96,44,35);
                Pads(White);
                Whiskers(C(0x58364b));
                ButtonNose(Ink,-15,246,39);
                foreach(int s in Sides)
                {
                    for(int i=0;i<3;i++) Dot(C(0x9489aa),V(s*(41+17*i),-44-11*(i%2),252-2*i),5);
                    Oval(Body,V(s*66,774,-212),68,138,40,-s*32,Torso,44);
                }
                Bib(White);
                Dot(C(0x48a0df),V(0,260,47),63);
                Oval(Jam,V(0,261,47),66,16,66,23);
                Dot(Milk,V(-21,299,82),13);
            }

            void Pig()
            {
                tint=C(0xff93a6);
                foreach(int s in Sides)
                {
                    Petal(Body,t=>V(s*(127+84*t),100+160*t,12+69*t*t),73,54);
                    Petal(C(0xef4c75),t=>V(s*(146+56*t),147+90*t,74+12*t),39,23);
                }
                Eyes(109,42,28);
                Oval(C(0xff587f),V(0,-22,218),98,71,54);
                foreach(int s in Sides) Oval(Plum,V(s*37,-20,265),14,23,8,s*8);
                Line(Body,t=>V(85*t+54*Sin(PI*3.5f*t),843+61*t-54*Cos(PI*3.5f*t),-110-133*t),19,Torso,12);
                Bib(C(0xffc3bd));
            }

            void Cow()
            {
                tint=C(0xfff1da);
                foreach(int s in Sides)
                {
                    Petal(Gold,t=>V(s*(98+82*t),133+135*t*t,-29),42,42);
                    Oval(s > 0 ? Ink : Body,V(s*213,94,0),101,51,55,-s*17);
                    Oval(Rose,V(s*227,91,37),67,31,21,-s*17);
                }
                Oval(Ink,V(-104,62,138),97,95,48,-24,1,0,-31);
                Oval(Milk,V(-99,41,185),47,53,24);
                Eyes(101,42,31,11);
                Oval(C(0xff9da6),V(0,-66,194),139,79,63);
                foreach(int s in Sides) Oval(Cocoa,V(49*s,-56,251),18,12,9,-s*21);
                Oval(Ink,V(112,1040,95),96,121,37,-24,Torso,0,39);
                Oval(Ink,V(-73,1140,-119),115,107,49,27,Torso);
                Oval(Ink,V(62,887,-110),83,77,43,0,Torso);
                Line(Ink,t=>V(-61*Sin(PI*t),838-298*t,-123-130*t),14,Torso);
                Oval(Ink,V(0,529,-249),41,64,35,18,Torso);
            }

            void Lamb()
            {
                tint=C(0xd78a64);
                foreach(int s in Sides)
                {
                    Oval(Body,V(s*216,59,0),113,49,57,-s*24);
                    Oval(Rose,V(s*233,52,37),66,27,21,-s*24);
                }
                for(int i=0;i<10;i++)
                {
                    float a=2*PI*i/10;
                    Dot(Milk,V(163*Sin(a),138+14*Cos(3*a),139*Cos(a)),82);
                }
                Dot(Milk,V(0,191,0),111);
                Dot(Milk,V(-28,160,142),76);
                Eyes(96,12,28);
                ButtonNose(Plum,-31,218,28);
                foreach(int s in Sides)
                    Line(Plum,t=>Face(s*50*t,-43-21*Sin(PI*t*.85f),2),6);
                for(int i=0;i<9;i++)
                {
                    float a=2*PI*i/9;
                    Dot(Milk,V(169*Sin(a),1220+20*Sin(2*a),144*Cos(a)),79,Torso);
                }
                Dot(Milk,V(0,814,-152),93,Torso);
            }

            void Duck()
            {
                tint=C(0xffdc36);
                Eyes(99,37,30);
                Oval(C(0xe5671e),V(0,-63,237),100,32,93);
                Oval(C(0xff9023),V(0,-32,238),114,33,105);
                foreach(int s in Sides)
                {
                    Oval(Cocoa,V(s*31,-5,278),9,5,13);
                    Oval(Body,V(s*118,864,-191),65,69,140,s*10,Torso,28,s*-25);
                }
                Petal(Body,t=>V(54*t*t,167+154*t,-103*t*t),56,52);
                Petal(Body,t=>V(-63*t,167+118*t,-60*t*t),40,40);
                Bib(C(0xfff6b4));
            }

            void Goat()
            {
                tint=C(0xe89249);
                foreach(int s in Sides)
                {
                    Line(Cocoa,t=>V(s*(99+92*t),151+229*t-93*t*t,-26-163*t*t),48,1,9);
                    Oval(Body,V(s*204,48,-8),114,57,47,s*24);
                    Oval(C(0xffb485),V(s*228,58,19),76,36,24,s*24);
                    Oval(Milk,V(s*95,40,190),49,42,28);
                    Oval(Ink,V(s*95,40,213),32,16,9);
                    Dot(White,V(s*95-10,48,221),6);
                }
                Petal(Milk,t=>V(0,-226+151*t,186-18*t),53,42,1,-.68f);
                Oval(Milk,V(0,-61,196),107,77,63);
                ButtonNose(Cocoa,-36,251,43);
                Line(Cocoa,t=>V(0,-52-37*t,258),5);
                Dot(Milk,V(0,845,-168),66,Torso);
            }

            void Mouse()
            {
                tint=C(0xb4a2ee);
                Ears(174,142,119,C(0xff9fb9));
                Eyes(87,42,32);
                Pads(Milk);
                Whiskers(Plum);
                ButtonNose(Rose,-18,244,39);
                Bib(Milk,110);
                Line(Rose,t=>V(335*t-110*t*t,805-148*Sin(5.1f*t),-117-160*Sin(2.24f*t)),16,Torso,9);
            }

            void Hedgehog()
            {
                tint=C(0xbb6140);
                for(int i=0;i<11;i++)
                {
                    float a=(i-5)*.41f;
                    Vector3 n=V(Sin(a),Cos(a),0);
                    Line(Body,t=>(147+146*t)*n+V(0,0,-26-92*t*t),81,1,10);
                }
                Dot(Body,V(0,5,-107),174);
                Oval(Milk,V(0,-16,92),204,187,151);
                Eyes(94,19,28,25);
                Oval(Milk,V(0,-36,207),83,69,81);
                ButtonNose(Ink,-30,282,37);
                Bib(Milk);
                for(int i=-1;i<=1;i++)
                    for(int k=0;k<3;k++)
                    {
                        var p=V(i*107,919+k*121,-107);
                        float spread = i*42;
                        Line(Body,t=>p+V(spread*t,-80*t,-136*t),78,Torso,10);
                    }
            }

            void Skunk()
            {
                tint=C(0x493756);
                Ears(148,140,71,C(0xd7799b));
                Line(Milk,t=>V(0,188*Sin(PI*t),187*Cos(PI*t)),43,1,58);
                Eyes(91,40,32);
                Pads(Milk);
                ButtonNose(Rose,-18,245,34);
                Bib(Milk,88);
                Vector3 Tail(float t) => V(345*t*t,791+523*t,-118-302*Sin(t*2.4f));
                Line(Body,Tail,78,Torso,144);
                Line(Milk,t=>Tail(t)+V(-11,14,-61-43*t),37,Torso,61);
                Dot(Milk,Tail(1)+V(11,61,-10),113,Torso);
            }

            void Capybara()
            {
                tint=C(0xc8894c);
                Ears(151,139,48,Cocoa);
                foreach(int s in Sides)
                    Line(Ink,t=>Face(s*(83+61*t),42-9*Sin(PI*t),2),9);
                Oval(C(0x98502f),V(0,-57,192),131,96,78);
                foreach(int s in Sides)
                    Oval(Ink,V(s*31,-28,262),16,10,9,-s*28);
                Line(Ink,t=>V(0,-42-46*t,270-4*t),6);
                Line(Ink,t=>V(68*(t-.5f),-88,264-16*(t-.5f)*(t-.5f)),5);
                Oval(C(0xff780d),V(-14,274,-4),91,73,87);
                Oval(Mint,V(21,350,3),53,16,28,22);
                Line(Cocoa,t=>V(-17-9*t,339+28*t,-4),7);
            }

            void Beaver()
            {
                tint=C(0x9a472b);
                Ears(158,132,61,Cocoa);
                Eyes(98,37,31);
                foreach(int s in Sides)
                    Oval(Milk,V(s*23,-108,225),22,53,18,-s*4);
                Pads(C(0xfabb76));
                ButtonNose(Ink,-12,246,45);
                Bib(C(0xfabb76));
                Oval(Cocoa,V(0,709,-273),133,254,62,0,Torso,51);
                for(int i=-1;i<=1;i++)
                    Oval(C(0x853f36),V(i*52,743,-305),12,178,21,0,Torso,51);
            }

            void Tiger()
            {
                tint=C(0xff841e);
                Ears(155,145,69,Ink);
                Eyes(96,37,30);
                Pads(Milk);
                ButtonNose(Cocoa,-11,248,39);
                foreach(int s in Sides)
                {
                    for(int i=0;i<2;i++)
                    {
                        float y=18-i*57;
                        Line(Ink,t=>Face(s*(204-64*t),y-21*t),16,1,3);
                    }
                    Line(Ink,t=>Face(s*(83-29*t),153-67*t),16,1,3);
                }
                Line(Ink,t=>Face(0,199-117*t),22,1,4);
                Bib(Milk);
                Vector3 Tail(float t) => V(345*t,820-197*Sin(4.2f*t),-105-156*Sin(2*t));
                Line(Body,Tail,36,Torso);
                for(int i=0;i<4;i++)
                {
                    float start=.22f+.23f*i;
                    Paint(Ink,b=>b.Tube(t=>.001f*Tail(start+.073f*t),t=>.038f,10,18),Torso);
                }
                Dot(Ink,Tail(1),41,Torso);
            }

            void Hippo()
            {
                tint=C(0x8983e9);
                Ears(146,150,59,Rose);
                Eyes(91,79,33);
                var velvet=C(0xbf96ee);
                foreach(int s in Sides)
                    Oval(Milk,V(s*74,-131,229),27,44,24,-s*8);
                Oval(velvet,V(0,-49,198),187,102,109);
                foreach(int s in Sides)
                {
                    Dot(velvet,V(s*101,-1,270),31);
                    Oval(Plum,V(s*101,4,295),15,12,9,s*19);
                }
                Bib(velvet,133);
                Line(Body,t=>V(43*t,850-95*t,-98-129*t),24,Torso,15);
            }

            void Giraffe()
            {
                tint=C(0xffbf33);
                foreach(int s in Sides)
                {
                    Line(Body,t=>V(s*(64+30*t),170+139*t,-21),27,1,22);
                    Dot(Cocoa,V(s*94,313,-21),45);
                    Oval(Body,V(s*207,124,-21),100,52,49,s*37);
                    Oval(C(0xff8e50),V(s*217,130,9),62,33,25,s*37);
                    Dot(Cocoa,Face(s*146,91,-12),34);
                    Dot(Cocoa,Face(s*168,-6,-11),22);
                }
                Eyes(92,47,31);
                Oval(Milk,V(0,-65,192),122,87,81);
                foreach(int s in Sides) Oval(Cocoa,V(s*42,-42,266),13,10,8,s*30);
                Line(Cocoa,t=>V(83*(t-.5f),-96+50*(t-.5f)*(t-.5f),268-25*(t-.5f)*(t-.5f)),6);
                var caramel=C(0xb85c24);
                Oval(caramel,V(64,1155,145),71,64,36,-23,Torso,0,20);
                Oval(caramel,V(-92,1050,131),59,76,36,16,Torso,0,-25);
                Oval(caramel,V(42,913,132),55,49,26,21,Torso);
                for(int i=0;i<5;i++)
                    Oval(Cocoa,V(0,890+86*i,-155),46,66,67,0,Torso);
            }

            void Flamingo()
            {
                tint=C(0xff6699);
                foreach(int s in Sides)
                    Oval(Milk,V(s*101,47,172),56,57,33);
                Eyes(101,47,26,13);
                Oval(C(0xffb598),V(0,-34,232),72,69,88);
                Line(Ink,t=>V(0,-40-111*t,287+64*t-35*t*t),52,1,10);
                Petal(Body,t=>V(96*t,161+147*t,-126*t*t),54,57);
                Petal(Body,t=>V(-46*t,171+109*t,-118*t*t),49,46);
                foreach(int s in Sides)
                {
                    Oval(Body,V(s*156,1067,-74),90,186,91,s*21,Torso,24);
                    for(int i=0;i<3;i++)
                        Oval(i == 0 ? Ink : C(0xdb296b),V(s*(98+42*i),952+44*i,-211),51,139,51,s*8,Torso,42);
                }
                Bib(C(0xffc7d9),98);
            }

            void Rhino()
            {
                tint=C(0x46bfae);
                foreach(int s in Sides)
                {
                    Oval(Body,V(s*172,153,-11),58,112,52,-s*35);
                    Oval(C(0x1e7477),V(s*178,165,19),37,69,27,-s*35);
                }
                Eyes(124,49,26);
                Oval(Body,V(0,-66,178),143,95,118);
                Petal(Milk,t=>V(0,-48+199*t,244+92*t*t),56,53);
                Petal(Milk,t=>V(0,49+98*t,183+39*t),34,34);
                foreach(int s in Sides)
                    Oval(Ink,V(s*72,-75,279),12,9,9,-s*15);
                Bib(C(0x94e8c8));
                Line(Body,t=>V(-49*t,834-134*t,-115-82*t),22,Torso,13);
                Dot(C(0x1e7477),V(-49,700,-197),31,Torso);
            }
        }
    }
}
#endif
