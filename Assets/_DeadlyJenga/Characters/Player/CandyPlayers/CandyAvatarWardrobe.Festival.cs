#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] FestivalNames =
        {
            "Gumball Jack", "Toast Ghost", "Mint Chip", "Boba Buddy", "Sugar Twist",
            "Flan Royale", "Cherry Fizz", "Mallow Melt", "Lemon Drop", "Cake Day",
            "Solar Flare", "Night Light", "Rain Check", "Prism Punk", "Pocket Arcade",
            "Vinyl Vibe", "Lucky Roll", "Bloom Bandit", "Wisp", "Black Hole",
        };

        public void PreviewFestival(CandyPlayerRig rig,string name)
        {
            var study=new CandyStudy();
            study.Festival(name);
            MountStudy(rig,name,study);
        }

        sealed partial class CandyStudy
        {
            public void Festival(string name)
            {
                switch(name)
                {
                    case "Gumball Jack": GumballJackLook(); break;
                    case "Toast Ghost": ToastGhostLook(); break;
                    case "Mint Chip": MintChipLook(); break;
                    case "Boba Buddy": BobaBuddyLook(); break;
                    case "Sugar Twist": SugarTwistLook(); break;
                    case "Flan Royale": FlanRoyaleLook(); break;
                    case "Cherry Fizz": CherryFizzLook(); break;
                    case "Mallow Melt": MallowMeltLook(); break;
                    case "Lemon Drop": LemonDropLook(); break;
                    case "Cake Day": CakeDayLook(); break;
                    case "Solar Flare": SolarFlareLook(); break;
                    case "Night Light": NightLightLook(); break;
                    case "Rain Check": RainCheckLook(); break;
                    case "Prism Punk": PrismPunkLook(); break;
                    case "Pocket Arcade": PocketArcadeLook(); break;
                    case "Vinyl Vibe": VinylVibeLook(); break;
                    case "Lucky Roll": LuckyRollLook(); break;
                    case "Bloom Bandit": BloomBanditLook(); break;
                    case "Wisp": WispLook(); break;
                    case "Black Hole": BlackHoleLook(); break;
                    default: throw new ArgumentException(name);
                }
            }

            // Superellipsoids keep the toy corners rounded from every viewing angle.
            void SoftBlock(Color c,Vector3 p,float x,float y,float z,int bone=1,float power=.42f)
            {
                float RoundEdge(float u)=>Sign(u)*Pow(Abs(u),power);
                Paint(c,b=>b.Surface((a,t)=>{
                    float r=RoundEdge(Sin(PI*t));
                    return .001f*(p+V(x*r*RoundEdge(Sin(a)),-y*RoundEdge(Cos(PI*t)),z*r*RoundEdge(Cos(a))));
                },32,48),bone);
            }

            void Collar(Color c,float width=26)
                => Loop(c,V(0,1260,0),183,width,Torso,90);

            void Badge(Color c,float r=72,float y=1100)
                => Oval(c,V(0,y,166),r,r,29,0,Torso);

            void ButtonEyes(float depth,float x=89,float y=20)
            {
                foreach(int s in Sides)
                {
                    Oval(Ink,V(x*s,y,depth),24,33,17);
                    Dot(White,V(x*s-6,y+10,depth+14),7);
                }
            }

            void SprinkleRing(float radius,float height)
            {
                for(int i=0;i<18;i++)
                {
                    float a=i*2*PI/18;
                    var p=V(radius*Sin(a),height+10*Sin(4*a),radius*Cos(a));
                    var axis=V(Cos(a),i%2==0?.83f:-.83f,-Sin(a));
                    Color c=(i%4) switch{0=>Berry,1=>Gold,2=>Sky,_=>Grape};
                    Line(c,t=>p+(t-.5f)*26*axis,7);
                }
            }

            void GumballJackLook()
            {
                tint=Berry;
                Oval(Ice,V(0,0,0),232,231,232);
                for(int j=0;j<3;j++)
                for(int i=0;i<10;i++)
                {
                    float a=(i+j*.5f)*PI/5,r=j==1?196:165;
                    Color c=((i+3*j)%5) switch{0=>Rose,1=>Gold,2=>Mint,3=>Grape,_=>Sky};
                    Dot(c,V(r*Sin(a),96*(j-1),r*Cos(a)),64);
                }
                Disc(Body,V(0,173,0),196,47);
                Dot(Gold,V(0,234,0),39);
                Collar(Gold,32);
                SoftBlock(Navy,V(0,1069,155),100,101,35,Torso);
                Loop(Gold,V(0,1100,192),43,11,Torso);
                Line(Milk,t=>V(-46+92*t,1100,208),12,Torso);
                Oval(Ink,V(0,1012,190),58,21,9,0,Torso);
            }

            void ToastGhostLook()
            {
                tint=Butter;
                SoftBlock(Toast,V(0,0,-19),240,228,218);
                Oval(Toast,V(0,155,0),277,122,171);
                SoftBlock(Milk,V(0,0,121),209,201,109);
                Oval(Milk,V(0,151,141),244,96,84);
                ButtonEyes(228);
                Oval(Ink,V(0,-48,228),30,43,11);
                foreach(int s in Sides) Oval(Rose,V(141*s,-20,220),29,14,12);
                SoftBlock(Lemon,V(-93,161,222),56,44,18);
                Collar(Toast);
                Oval(Jam,V(0,1050,144),95,128,40,0,Torso);
                Oval(Milk,V(-21,1104,179),35,13,8,27,Torso);
            }

            void MintChipLook()
            {
                tint=C(0x49e4ae);
                Oval(Body,V(0,94,0),244,186,245);
                for(int i=0;i<12;i++)
                {
                    float a=i*PI/6;
                    Dot(Body,V(207*Sin(a),89,207*Cos(a)),48);
                    Oval(Cocoa,V(211*Sin(a),172+13*Sin(3*a),211*Cos(a)),21,26,21,i*31);
                }
                Eyes(83,4,25,12);
                Smile(42,-55,20);
                Cheeks(Rose,-34,128);
                Disc(Toast,V(0,1052,0),212,223,Torso,106);
                for(int i=0;i<10;i++)
                {
                    float a=i*PI/5;
                    foreach(int s in Sides)
                        Line(Butter,t=>{
                            float h=894+315*t;
                            float u=Acos((1052-h)/223)/PI;
                            float r=(212+106*(u-.5f))*Pow(Sin(PI*u),.22f);
                            return V(r*Sin(a+s*t),h,r*Cos(a+s*t));
                        },8,Torso);
                }
                Collar(Body,49);
            }

            void BobaBuddyLook()
            {
                tint=C(0xeda66a);
                Disc(Body,V(0,0,0),236,227,1,33);
                Disc(Plum,V(0,200,0),266,35);
                Line(Rose,t=>V(-55-87*t,217+178*t,0),29);
                ButtonEyes(222);
                Line(Ink,t=>V(-35+70*t,-27-23*Sin(PI*t),235),7);
                for(int i=0;i<15;i++)
                {
                    float a=i*2*PI/15;
                    Dot(Plum,V(199*Sin(a),-139,199*Cos(a)),41);
                    Dot(Plum,V(155*Sin(a),852+42*Sin(4*a),155*Cos(a)),36,Torso);
                }
                Collar(Rose);
                Badge(Milk,86);
                Oval(Jam,V(0,1092,188),42,47,19,0,Torso);
                Oval(Mint,V(24,1137,197),26,13,11,31,Torso);
            }

            void SugarTwistLook()
            {
                tint=C(0xff5392);
                foreach(int s in Sides)
                {
                    Line(Sky,t=>V(s*(191+158*t),0,0),39,1,91);
                    for(int i=-1;i<=1;i++) Oval(Sky,V(s*360,75*i,0),74,55,69,-s*i*31);
                    Paint(Gold,b=>b.Ring(V(s*.24f,0,0),.052f,.014f,Quaternion.Euler(0,90,0)),1);
                }
                for(int i=0;i<6;i++)
                {
                    float a=i*PI/3;
                    Line(Milk,t=>V(213*Sin(a+1.85f*t)*Sin(t*PI),-215*Cos(t*PI),216*Cos(a+1.85f*t)*Sin(t*PI)),17);
                }
                Collar(Sky);
                Loop(Milk,V(0,1090,166),82,19,Torso);
                Dot(Body,V(0,1090,167),74,Torso);
                Line(Milk,t=>V(59*t*Sin(9*t),1090+59*t*Cos(9*t),242-27*t*t),10,Torso);
            }

            void FlanRoyaleLook()
            {
                tint=Butter;
                Disc(Body,V(0,-4,0),241,226,1,-85);
                Disc(C(0x99441c),V(0,177,0),210,55);
                foreach(int s in Sides)
                    Line(C(0x99441c),t=>V(s*119,166-(s>0?92:55)*t,154+41*t),26);
                ButtonEyes(221);
                Oval(Cocoa,V(0,-42,243),34,16,10);
                for(int i=0;i<5;i++)
                {
                    float a=i*2*PI/5;
                    Line(Gold,t=>V((62+27*t)*Sin(a),242+87*t,(62+27*t)*Cos(a)),42,1,13);
                    Dot(Lemon,V(89*Sin(a),334,89*Cos(a)),22);
                }
                Disc(Gold,V(0,241,0),108,25);
                Collar(Cocoa);
                foreach(int s in Sides) Oval(Jam,V(s*59,1173,181),64,44,25,14*s,Torso);
                Dot(Gold,V(0,1173,208),28,Torso);
            }

            void CherryFizzLook()
            {
                tint=C(0xe32251);
                Disc(Body,V(0,0,0),226,246);
                foreach(int s in Sides) Disc(Ice,V(0,s*224,0),238,22);
                Loop(Navy,V(0,246,4),62,16,1,90);
                Line(Milk,t=>V(119+116*t,235+153*t,37),21);
                Line(Rose,t=>V(119+116*t+17*Cos(8*PI*t),235+153*t-12*Cos(8*PI*t),37+20*Sin(8*PI*t)),7);
                Oval(Milk,V(0,9,218),142,143,28);
                foreach(int s in Sides)
                {
                    Line(Mint,t=>V(s*52*(1-t),-22+102*t,246),9);
                    Dot(Jam,V(s*50,-34,245),51);
                }
                Oval(Lime,V(30,78,244),48,17,12,17);
                Collar(Ice);
                foreach(int s in Sides)
                {
                    SeamFizz(s);
                    Dot(Ice,V(81*s,1094,146),20,Torso);
                }
            }

            void SeamFizz(int s)
            {
                Line(Milk,t=>V(129*Sin(PI*(t-.5f)),925+239*t+30*s,172-63*Pow(2*t-1,2)),12,Torso);
            }

            void MallowMeltLook()
            {
                tint=Milk;
                SoftBlock(Body,V(0,0,0),228,223,227,1,.55f);
                SoftBlock(Cocoa,V(0,170,0),238,88,237);
                for(int i=0;i<9;i++)
                {
                    float x=(i-4)*48;
                    float length=49+27*Sin(i*4);
                    Oval(Cocoa,V(x,121-length*.31f,220-35*Pow(x/208,4)),27,length*.69f,21);
                }
                ButtonEyes(226);
                Oval(Rose,V(0,-48,228),49,31,9);
                foreach(int s in Sides) Oval(Rose,V(146*s,-24,212),28,13,14);
                Collar(Toast);
                SoftBlock(Cocoa,V(0,1080,156),97,89,23,Torso);
                foreach(int s in Sides)
                foreach(int j in Sides) SoftBlock(C(0x904833),V(s*43,1080+40*j,179),38,35,13,Torso);
            }

            void LemonDropLook()
            {
                tint=Lemon;
                Line(Body,t=>V(77*t*t,100+232*t,0),150,1,9);
                Oval(Mint,V(-49,272,0),112,40,47,-27);
                foreach(int s in Sides)
                    Line(Ink,t=>Face(s*(51+82*t),8+49*Sin(PI*t),8),12);
                Oval(Ink,V(0,-48,211),59,45,17);
                Oval(Rose,V(0,-66,225),34,19,8);
                Cheeks(Tangerine,-28);
                Collar(Mint);
                Badge(Milk,95);
                Dot(Gold,V(0,1100,182),70,Torso);
                for(int i=0;i<6;i++)
                {
                    float a=i*PI/3;
                    Line(Milk,t=>V(69*t*Sin(a),1100+69*t*Cos(a),252-38*t*t),6,Torso);
                }
            }

            void CakeDayLook()
            {
                tint=Rose;
                Disc(Butter,V(0,0,0),229,221);
                foreach(int s in Sides) Disc(Jam,V(0,111*s,0),229,21);
                Disc(Milk,V(0,186,0),243,55);
                for(int i=0;i<15;i++)
                {
                    float a=i*2*PI/15;
                    Dot(Milk,V(208*Sin(a),155,208*Cos(a)),39);
                }
                SprinkleRing(241,207);
                Line(Sky,t=>V(0,232+105*t,0),24);
                Line(Gold,t=>V(21*t*t,367+67*t,0),33,1,4);
                ButtonEyes(212);
                Line(Ink,t=>V(-40+80*t,-26-22*Sin(t*PI),228),7);
                Collar(Milk);
                foreach(int y in new[]{935,1040,1145}) Dot(Milk,V(0,y,165),31,Torso);
            }

            void SolarFlareLook()
            {
                tint=Gold;
                for(int i=0;i<12;i++)
                {
                    float a=i*PI/6;
                    Line(i%2==0?Tangerine:Lemon,t=>V((201+135*t)*Sin(a+.21f*t*t),(201+135*t)*Cos(a+.21f*t*t),-18),53,1,5);
                }
                foreach(int s in Sides)
                {
                    Oval(Ink,V(s*92,17,201),94,68,24);
                    Oval(Ice,V(s*92-23,33,223),10,32,6,-38);
                }
                Line(Ink,t=>V(-25+50*t,26,219),11);
                Smile(65,-84,26);
                Collar(Tangerine);
                Badge(Tangerine);
                Dot(Lemon,V(0,1100,181),51,Torso);
            }

            void NightLightLook()
            {
                tint=Violet;
                Oval(Navy,V(0,0,94),205,206,137);
                Line(Butter,t=>{
                    float q=(t-.5f)*PI*1.09f;
                    return V(-9-124*Cos(q),151*Sin(q),203-34*Sin(q)*Sin(q));
                },23);
                Oval(Butter,V(-107,0,195),65,133,51);
                foreach(int s in Sides)
                    Line(Milk,t=>V(66+50*s+26*(2*t-1),1-18*Sin(t*PI),234-17*(s+1)),8);
                TinyStar(V(91,88,192),57,Gold,1);
                Collar(Butter);
                TinyStar(V(0,1099,178),91,Butter,Torso);
            }

            void TinyStar(Vector3 p,float size,Color c,int bone)
            {
                Dot(c,p,size*.56f,bone);
                for(int i=0;i<5;i++)
                {
                    float a=i*PI*.4f;
                    Line(c,t=>p+size*(.37f+.63f*t)*V(Sin(a),Cos(a),0),size*.33f,bone,size*.057f);
                }
            }

            void RainCheckLook()
            {
                tint=C(0x5588ef);
                Oval(Milk,V(0,74,0),292,157,220);
                Dot(Milk,V(-69,150,-12),149);
                Dot(Milk,V(102,122,4),129);
                foreach(int s in Sides)
                {
                    Dot(Milk,V(s*209,58,30),110);
                    Oval(Navy,V(89*s,51,216),19,28,13);
                    Line(Sky,t=>V(89*s,32-118*t,208-23*t*t),9);
                    Dot(Sky,V(89*s,-86,185),19);
                }
                Line(Navy,t=>V(-35+70*t,-11+14*Sin(PI*t),215+4*Sin(PI*t)),7);
                Collar(Lemon);
                foreach(int s in Sides) Line(Ice,t=>V(79*s+26*t,1175-155*t,151),9,Torso);
                TinyStar(V(0,1008,170),63,Lemon,Torso);
            }

            void PrismPunkLook()
            {
                tint=C(0x30215c);
                for(int i=-2;i<=2;i++)
                {
                    float a=i*.47f;
                    float rise=185-23*Abs(i);
                    Line(i%2==0?Sky:Rose,t=>V((163+153*t)*Sin(a),(181+rise*t)*Cos(a),-67*t),67,1,9);
                }
                SoftBlock(Grape,V(0,7,167),209,85,71);
                SoftBlock(Ink,V(0,7,190),195,70,58);
                for(int i=-3;i<=3;i++)
                {
                    float x=44*i,h=14+26*Abs(Sin(i*2+.3f));
                    Line(i<0?Sky:Rose,t=>V(x,7+h*(2*t-1),248),10);
                }
                Collar(Grape);
                foreach(int s in Sides) Line(s<0?Sky:Rose,t=>V(s*132*t,1004+140*t,177-52*t*t),19,Torso);
            }

            void PocketArcadeLook()
            {
                tint=Mint;
                SoftBlock(Body,V(0,0,0),235,232,226);
                SoftBlock(Navy,V(0,47,187),205,143,61);
                SoftBlock(C(0x16444c),V(0,47,217),176,117,40);
                foreach(int s in Sides) SoftBlock(Lime,V(s*78,68,258),15,38,9);
                SoftBlock(Lime,V(0,9,257),37,9,9);
                foreach(int s in Sides) Dot(s>0?Rose:Gold,V(-121+s*38,-136,217),24);
                foreach(int i in new[]{0,1}) SoftBlock(Navy,V(111,-136,225),i==0?53:16,i==0?16:53,16);
                Collar(Navy);
                SoftBlock(Navy,V(0,1080,151),110,74,39,Torso);
                for(int i=-2;i<=2;i++) SoftBlock(Mint,V(31*i,1080,189),7,37,6,Torso);
            }

            void VinylVibeLook()
            {
                tint=C(0x362449);
                Oval(Body,V(0,0,0),267,268,219);
                for(int i=0;i<4;i++)
                {
                    float r=129+29*i;
                    Loop(Plum,V(0,0,219*Sqrt(1-r*r/71289)),r,7);
                }
                Oval(Rose,V(0,0,213),117,117,24);
                Dot(Milk,V(0,0,228),24);
                Line(Gold,t=>V(282*Cos(PI*t),279*Sin(PI*t),0),23);
                foreach(int s in Sides)
                {
                    Oval(Gold,V(277*s,0,0),59,112,119);
                    Oval(Rose,V(319*s,0,0),41,82,89);
                }
                Collar(Rose);
                foreach(int s in Sides)
                {
                    Line(Gold,t=>V(63*s,1024+142*t+20*s,164),12,Torso);
                    Oval(Gold,V(63*s-25,1015+20*s,165),42,32,17,20,Torso);
                }
                Line(Gold,t=>V(63*(2*t-1),1146+40*t,164),16,Torso);
            }

            void LuckyRollLook()
            {
                tint=C(0xd71948);
                SoftBlock(Body,V(0,0,0),223,223,223,1,.31f);
                Dot(Milk,V(0,0,215),47);
                foreach(int s in Sides)
                foreach(int j in Sides)
                {
                    Dot(Milk,V(113*s,113*j,209),41);
                    Dot(Milk,V(209,113*s,113*j),41);
                    Dot(Milk,V(113*s,113*j,-209),41);
                    Dot(Milk,V(113*s,0,-218),41);
                }
                foreach(int s in Sides)
                {
                    Dot(Milk,V(-209,111*s,111*s),41);
                    Dot(Milk,V(112*s,209,112*s),41);
                }
                Dot(Milk,V(0,216,0),41);
                Collar(Ink);
                foreach(int s in Sides) Oval(Ink,V(62*s,1171,168),65,49,32,16*s,Torso);
                Dot(Gold,V(0,1171,191),31,Torso);
                foreach(int y in new[]{944,1040}) Dot(Milk,V(0,y,162),22,Torso);
            }

            void BloomBanditLook()
            {
                tint=C(0x09694c);
                for(int i=0;i<10;i++)
                {
                    float a=i*PI/5;
                    Oval(i%2==0?Rose:Berry,V(215*Sin(a),215*Cos(a),-21),79,122,57,-a*Rad2Deg);
                }
                Oval(Gold,V(0,0,117),188,188,109);
                Oval(Ink,V(0,23,207),186,69,44);
                foreach(int s in Sides) Oval(Milk,V(76*s,21,243),38,15,10,s*21);
                Line(Ink,t=>V(6+72*t,-59+20*t*t,222-17*t),7);
                Collar(Rose);
                foreach(int s in Sides) Oval(Lime,V(s*71,1098,156),93,38,32,s*37,Torso);
            }

            void WispLook()
            {
                tint=C(0x1fd4df);
                Line(Body,t=>V(92*Sin(PI*t)-83*t,95+310*t,0),154,1,6);
                foreach(int s in Sides)
                    Line(Body,t=>V(s*(150+104*t),39+178*t,0),86,1,5);
                Oval(Navy,V(0,-12,126),184,165,117);
                foreach(int s in Sides) Oval(Ice,V(s*65,-7,234),21,58,13);
                Collar(Navy);
                Dot(Ice,V(0,1090,159),63,Torso);
                Line(Ice,t=>V(37*Sin(t*PI),1090+106*t,162),39,Torso,3);
            }

            void BlackHoleLook()
            {
                tint=C(0x21133c);
                Oval(Body,V(0,0,0),231,231,231);
                Loop(Violet,V(0,0,0),230,16);
                foreach(int j in new[]{0,1,2})
                {
                    float r=278+37*j;
                    Paint(j==0?Lemon:j==1?Tangerine:Berry,
                        b=>b.Ring(Vector3.zero,.001f*r,.019f,Quaternion.AngleAxis(-26,Vector3.forward)*Quaternion.Euler(88,0,0)),1);
                }
                TinyStar(V(68,99,200),44,Lemon,1);
                Collar(Tangerine);
                Loop(Berry,V(0,1090,166),81,21,Torso);
                Loop(Gold,V(0,1090,183),59,10,Torso);
                Dot(Body,V(0,1090,160),55,Torso);
            }
        }
    }
}
#endif
