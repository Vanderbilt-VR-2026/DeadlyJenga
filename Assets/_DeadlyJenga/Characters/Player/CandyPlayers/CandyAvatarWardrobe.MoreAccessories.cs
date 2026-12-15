#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] MoreAccessoryStudies =
        {
            "Pancake Stack", "Toadstool", "Bath Duck", "Moon Mage", "Berry Beret",
            "Ramen Bowl", "Jellyfish", "Melon Slice", "Cheeseburger", "UFO",
            "Neon Visor", "Handlebar", "Ribbon Bow", "Daisy Shades", "Bubble Diver",
            "Frost Fins", "Sleep Mask", "Disco Boppers", "Bubblegum", "Shutter Shades",
            "Cookie Pack", "Rainbow Cloud", "Hatchling", "Rocket Pop", "Ladybug",
            "Bubble Tea", "Candy Pinwheel", "Sunflower", "Game Pad", "Pearl Shell",
        };

        public void PreviewMoreAccessory(CandyPlayerRig rig,string name)
        {
            var study=new CandyStudy();
            study.NewAccessory(name);
            MountStudy(rig,name,study);
        }

        sealed partial class CandyStudy
        {
            static readonly Color Toast=C(0xd8843e), Butter=C(0xffcf70), Ice=C(0xb9faff),
                Lagoon=C(0x008caa), Violet=C(0x5a33ba), Tangerine=C(0xff702c);

            public void NewAccessory(string name)
            {
                tint=C(0x399fea);
                switch(name)
                {
                    case "Pancake Stack": PancakeStackStudy(); break;
                    case "Toadstool": ToadstoolStudy(); break;
                    case "Bath Duck": BathDuckStudy(); break;
                    case "Moon Mage": MoonMageStudy(); break;
                    case "Berry Beret": BerryBeretStudy(); break;
                    case "Ramen Bowl": RamenBowlStudy(); break;
                    case "Jellyfish": JellyfishStudy(); break;
                    case "Melon Slice": MelonSliceStudy(); break;
                    case "Cheeseburger": CheeseburgerStudy(); break;
                    case "UFO": UFOStudy(); break;
                    case "Neon Visor": NeonVisorStudy(); break;
                    case "Handlebar": HandlebarStudy(); break;
                    case "Ribbon Bow": RibbonBowStudy(); break;
                    case "Daisy Shades": DaisyShadesStudy(); break;
                    case "Bubble Diver": BubbleDiverStudy(); break;
                    case "Frost Fins": FrostFinsStudy(); break;
                    case "Sleep Mask": SleepMaskStudy(); break;
                    case "Disco Boppers": DiscoBoppersStudy(); break;
                    case "Bubblegum": BubblegumStudy(); break;
                    case "Shutter Shades": ShutterShadesStudy(); break;
                    case "Cookie Pack": CookiePackStudy(); break;
                    case "Rainbow Cloud": RainbowCloudStudy(); break;
                    case "Hatchling": HatchlingStudy(); break;
                    case "Rocket Pop": RocketPopStudy(); break;
                    case "Ladybug": LadybugStudy(); break;
                    case "Bubble Tea": BubbleTeaStudy(); break;
                    case "Candy Pinwheel": CandyPinwheelStudy(); break;
                    case "Sunflower": SunflowerStudy(); break;
                    case "Game Pad": GamePadStudy(); break;
                    case "Pearl Shell": PearlShellStudy(); break;
                    default: throw new ArgumentException(name);
                }
            }

            // Rounded flat ends for stacked candy layers and stripes.
            void Disc(Color c,Vector3 p,float radius,float height,int bone=1,float slope=0)
            {
                Paint(c,b=>b.Surface((a,t)=>{
                    float k=PI*t;
                    float r=(radius+slope*(t-.5f))*Pow(Max(0,Sin(k)),.22f);
                    return .001f*(p+V(r*Sin(a),-height*Cos(k),r*Cos(a)));
                },28,48),bone);
            }

            void PancakeStackStudy()
            {
                Oval(Milk,V(0,167,0),236,47,235);
                for(int i=0;i<3;i++)
                {
                    Disc(Toast,V(i==1?14:0,208+53*i,0),177,31);
                    Loop(Butter,V(i==1?14:0,205+53*i,0),168,12,1,90);
                }
                Oval(Cocoa,V(0,347,9),161,18,163);
                foreach(int s in Sides)
                    Line(Cocoa,t=>V(s*72,350-(s<0?80:124)*t,118+52*Sin(PI*t*.6f)),23);
                Oval(Lemon,V(17,371,8),76,24,57,9);
            }

            void ToadstoolStudy()
            {
                Oval(Milk,V(0,125,0),307,100,303);
                Oval(Berry,V(0,207,0),305,177,302);
                for(int i=0;i<9;i++)
                {
                    float a=i*2*PI/9;
                    Oval(Milk,V(272*Sin(a),264,270*Cos(a)),51,46,18,0,1,-34,a*Rad2Deg);
                }
                Oval(Milk,V(0,373,0),70,13,74);
            }

            void BathDuckStudy()
            {
                Oval(Gold,V(0,244,0),157,88,148);
                Dot(Lemon,V(0,346,61),100);
                Oval(Tangerine,V(0,325,154),72,23,54);
                foreach(int s in Sides)
                {
                    Oval(Lemon,V(s*127,247,-12),53,55,105,0,1,16);
                    Dot(Ink,V(s*52,366,143),14);
                    Dot(White,V(s*52-4,371,154),5);
                }
                Oval(Lemon,V(0,284,-118),65,79,38,0,1,-38);
                foreach(int s in Sides) Dot(Ice,V(s*147,179,66),34);
                Dot(Sky,V(112,168,126),22);
            }

            void MoonMageStudy()
            {
                Oval(Violet,V(0,136,0),318,40,307);
                Paint(Violet,b=>b.Surface((a,t)=>{
                    float r=194*Pow(1-t,1.14f);
                    return .001f*V(-151*t*t+r*Sin(a),141+298*t,r*Cos(a));
                },38,48),1);
                Loop(Gold,V(0,190,0),163,18,1,90);
                Oval(Navy,V(0,192,172),52,52,19);
                Dot(Sky,V(0,192,185),35);
                Line(Lemon,t=>V(-139+55*Cos(PI*(.31f+1.38f*t)),426+48*Sin(PI*(.31f+1.38f*t)),9),15);
                foreach(int s in Sides) Dot(Lemon,V(s*49-25,269,91),17);
            }

            void BerryBeretStudy()
            {
                Disc(Plum,V(0,139,0),195,34);
                Oval(Jam,V(26,201,0),247,111,224,12);
                Line(Mint,t=>V(52+48*t,289+65*t,0),18);
                Oval(Lime,V(21,324,0),68,23,34,-17);
                foreach(int s in Sides)
                    for(int i=0;i<3;i++)
                    {
                        float x=26+s*(43+64*i);
                        float y=201+(x-26)*.21f;
                        Oval(Milk,V(x,y,222*Sqrt(1-Pow((x-26)/249,2))),10,19,8,12);
                    }
            }

            void RamenBowlStudy()
            {
                Disc(Berry,V(0,247,0),179,86,1,97);
                Loop(Milk,V(0,312,0),202,15,1,90);
                Oval(Toast,V(0,317,0),192,18,192);
                for(int i=0;i<4;i++)
                {
                    float z=i*31;
                    Line(Butter,t=>V(-110+201*t,334+13*Sin(5*PI*t+z),z),10);
                }
                Oval(Milk,V(73,346,-42),77,62,29,25,1,-21);
                Dot(Gold,V(75,354,-17),35);
                foreach(int s in Sides) Line(Cocoa,t=>V(-68-(140+s*42)*t,281+205*t,-49),10);
                Oval(Milk,V(0,244,181),46,41,13,0,1,-21);
                Dot(Berry,V(0,245,192),20);
            }

            void JellyfishStudy()
            {
                Oval(Grape,V(0,188,0),236,145,229);
                for(int i=0;i<12;i++)
                {
                    float a=2*PI*i/12;
                    Dot(Rose,V(201*Sin(a),157,198*Cos(a)),44);
                }
                foreach(int s in Sides)
                {
                    Dot(Ink,V(s*64,222,217),19);
                    Dot(White,V(s*64-4,230,230),6);
                    for(int i=0;i<3;i++)
                    {
                        float z=85-i*84;
                        Line(i==1?Rose:Grape,t=>V(s*(227+19*Sin(2*PI*t+z)),154-(254+z*.65f)*t,z),23,1,14);
                    }
                }
                Line(Ink,t=>V(-22+44*t,207-9*Sin(PI*t),227),6);
            }

            void MelonSliceStudy()
            {
                // A half round slice with concentric rind, pith and fruit.
                foreach(var layer in new[]{(Mint,238,73),(Lime,215,78),(Berry,195,84)})
                    Paint(layer.Item1,b=>b.Surface((a,t)=>{
                        float q=PI*(t-.5f),r=layer.Item2*Cos(q);
                        return .001f*V(layer.Item2*Sin(q),195+r*(.5f+.5f*Cos(a)),layer.Item3*Sin(a)*Cos(q));
                    },48,40),1);
                for(int i=-2;i<=2;i++)
                {
                    float x=56*i;
                    Oval(Ink,V(x,288-10*i*i,82*Sqrt(1-x*x/38025)),10,21,8,-i*18);
                }
            }

            void CheeseburgerStudy()
            {
                Disc(Butter,V(0,156,0),225,43);
                Disc(Cocoa,V(0,219,0),228,43);
                for(int i=0;i<14;i++)
                {
                    float a=i*PI/7;
                    Oval(Lime,V(192*Sin(a),262,192*Cos(a)),61,25,60);
                }
                Disc(Berry,V(0,286,0),217,19);
                Oval(Butter,V(0,311,0),231,108,230);
                for(int i=0;i<11;i++)
                {
                    float a=i*2*PI/11;
                    Oval(Milk,V(161*Sin(a),385,161*Cos(a)),11,7,20,0,1,23,a*Rad2Deg);
                }
                foreach(int s in Sides) Oval(Lemon,V(99*s,248,196),96,16,43,s*12);
            }

            void UFOStudy()
            {
                Oval(Navy,V(0,169,0),299,71,295);
                Loop(Lagoon,V(0,177,0),276,21,1,90);
                Oval(Sky,V(0,214,0),166,149,162);
                Oval(Ice,V(-67,298,102),22,40,10,-33,1,-33,-28);
                for(int i=0;i<14;i++)
                {
                    float a=i*PI/7;
                    Dot(i%2==0?Lemon:Rose,V(291*Sin(a),175,291*Cos(a)),19);
                }
            }

            void Temples(Color c,float y=10)
            {
                foreach(int s in Sides)
                    Line(c,t=>V(s*(187+37*Sin(PI*t*.68f)),y+12*t,198-263*t),13);
            }

            void NeonVisorStudy()
            {
                Temples(Navy);
                foreach(var layer in new[]{(Navy,232,84,0),(Sky,228,68,11),(Violet,223,54,21)})
                    Paint(layer.Item1,b=>b.Surface((a,t)=>{
                        float q=2.18f*(t-.5f);
                        return .001f*V(layer.Item2*Sin(q),22+layer.Item3*Cos(a),layer.Item4+231*Cos(q)+17*Sin(a));
                    },44,28),1);
                foreach(int x in new[]{-94,-54})
                    Line(Ice,t=>V(x+37*t,57-67*t,40+Sqrt(53361-Pow(x+37*t,2))),8);
            }

            void HandlebarStudy()
            {
                foreach(int s in Sides)
                {
                    Line(Cocoa,t=>V(s*(18+146*t),-52-38*Sin(t*PI),225-66*t*t),46,1,17);
                    Line(Cocoa,t=>V(s*(158+37*Sin(PI*t)), -59+61*t,161-24*Sin(PI*t)),18,1,8);
                }
                Oval(Toast,V(0,-29,229),44,33,29);
            }

            void RibbonBowStudy()
            {
                Line(Jam,t=>V(211*Cos(PI*t),28+204*Sin(PI*t),20),16);
                var p=V(104,212,71);
                foreach(int s in Sides)
                {
                    Oval(Berry,p+V(s*87,-s*23,0),103,81,47,-s*15-15);
                    Oval(Rose,p+V(s*53,-s*15,39),46,14,11,-15);
                }
                Dot(Jam,p+V(0,0,29),49);
                Dot(Rose,p+V(0,8,58),24);
            }

            void DaisyShadesStudy()
            {
                Temples(Gold);
                Line(Gold,t=>V(-59+118*t,14+20*Sin(PI*t),229),12);
                foreach(int s in Sides)
                {
                    var p=V(s*115,16,210);
                    for(int i=0;i<10;i++)
                    {
                        float a=i*PI/5;
                        Oval(Milk,p+V(81*Sin(a),81*Cos(a),7),26,39,18,-a*Rad2Deg);
                    }
                    Loop(Gold,p+V(0,0,16),66,12);
                    Oval(Plum,p+V(0,0,15),64,64,24);
                    Oval(Rose,p+V(-23,21,35),10,23,5,-32);
                }
            }

            void BubbleDiverStudy()
            {
                Loop(Lagoon,V(0,20,0),217,18,1,90);
                Oval(Navy,V(0,22,183),222,116,76);
                Oval(Lemon,V(0,22,204),211,106,69);
                Oval(Lagoon,V(0,22,220),197,92,65);
                Oval(Sky,V(0,31,231),175,71,61);
                Oval(Navy,V(0,-49,262),44,49,41);
                Line(Lagoon,t=>V(-242*Sin(PI*t*.5f),-115-42*Sin(PI*t),197-92*t),24);
                Line(Lemon,t=>V(-242,-115+373*t,105-46*t),24);
                Line(Tangerine,t=>V(-242,243+49*t,59),31);
                Oval(Navy,V(0,-117,195),67,31,33);
                Dot(Ice,V(-114,64,270),14);
                Dot(Ice,V(-80,75,276),8);
            }

            void FrostFinsStudy()
            {
                foreach(int s in Sides)
                {
                    Oval(Lagoon,V(s*211,5,-5),50,97,73);
                    for(int i=0;i<3;i++)
                    {
                        float j=i;
                        Line(j==1?Sky:Ice,t=>V(s*(219+(88+40*j)*t),42-47*j+(184-j*119)*t,-29*t),44,1,7);
                    }
                    Dot(Violet,V(s*229,4,55),46);
                    Dot(Sky,V(s*229,9,83),29);
                }
            }

            void SleepMaskStudy()
            {
                Loop(Plum,V(0,12,0),216,21,1,90);
                Oval(Rose,V(0,27,183),227,107,63);
                foreach(int s in Sides)
                {
                    Oval(Rose,V(94*s,4,199),105,99,48);
                    Line(Plum,t=>V(s*(43+99*t),20-23*Sin(PI*t),245-5*t),9);
                    for(int i=0;i<3;i++)
                    {
                        float j=.49f+.21f*i;
                        Line(Plum,t=>V(s*(43+99*j+13*t),20-23*Sin(PI*j)-23*t,245-5*j),6);
                    }
                }
            }

            void DiscoBoppersStudy()
            {
                Line(Navy,t=>V(214*Cos(PI*t),17+204*Sin(PI*t),0),16);
                foreach(int s in Sides)
                {
                    Line(Gold,t=>V(s*(126+98*t+18*Sin(t*PI*7)),173+163*t,20*Cos(t*PI*7)),10);
                    var p=V(224*s,337,0);
                    Dot(s<0?Grape:Rose,p,81);
                    Loop(Sky,p,78,9,1,90);
                    Loop(Gold,p,78,7);
                    Oval(White,p+V(-23,30,69),12,25,6,-30);
                }
            }

            void BubblegumStudy()
            {
                Oval(Jam,V(4,-83,197),50,24,26);
                Dot(Rose,V(-41,-77,320),119);
                Oval(Milk,V(-91,-22,413),16,35,7,-32,1,-24,-21);
                Dot(Milk,V(-45,5,405),9);
            }

            void ShutterShadesStudy()
            {
                Temples(Violet);
                Line(Rose,t=>V(-46+92*t,28,223),15);
                foreach(int s in Sides)
                {
                    var p=V(s*109,8,211);
                    Oval(Violet,p,107,89,24);
                    for(int i=-2;i<=2;i++)
                    {
                        float w=93-i*i*8,y=29*i;
                        Line(i>0?Rose:Sky,t=>p+V(w*(2*t-1),y,22),10);
                    }
                }
            }

            void CookiePackStudy()
            {
                Straps(Cocoa);
                Oval(Toast,V(0,1097,-225),238,236,103,0,Torso);
                Oval(Butter,V(0,1097,-264),221,221,76,0,Torso);
                for(int i=0;i<13;i++)
                {
                    float a=i*2.4f,r=48*Sqrt(i);
                    Oval(Cocoa,V(r*Sin(a),1097+r*Cos(a),-264-76*Sqrt(1-r*r/48841)),27,25,19,i*56,Torso);
                }
            }

            void RainbowCloudStudy()
            {
                Oval(Sky,V(0,1070,-187),139,124,69,0,Torso);
                int k=0;
                foreach(var c in new[]{Berry,Gold,Lime,Sky,Violet})
                {
                    float r=296-43*k++;
                    Line(c,t=>V(r*Cos(PI*t),1006+r*Sin(PI*t),-249),26,Torso);
                }
                foreach(int s in Sides)
                {
                    Oval(Milk,V(s*219,983,-246),167,66,69,0,Torso);
                    Dot(White,V(s*222,1041,-261),89,Torso);
                    Dot(White,V(s*138,998,-267),65,Torso);
                    Dot(White,V(s*305,1001,-266),65,Torso);
                }
            }

            void HatchlingStudy()
            {
                Straps(Mint);
                Oval(Mint,V(0,1003,-218),195,176,109,0,Torso);
                Dot(Lemon,V(0,1200,-286),127,Torso);
                Oval(Tangerine,V(0,1177,-405),49,20,32,0,Torso);
                foreach(int s in Sides)
                {
                    Dot(Ink,V(s*62,1216,-393),15,Torso);
                    Dot(White,V(s*62+4,1221,-405),5,Torso);
                    Oval(Gold,V(s*126,1106,-299),51,78,38,-s*28,Torso);
                }
                Line(Gold,t=>V(42*t,1309+55*t,-290),18,Torso,5);
                Oval(Milk,V(0,1013,-312),163,83,49,0,Torso);
                for(int i=-2;i<=2;i++) Dot(Milk,V(59*i,1076,-328+8*i*i),39,Torso);
            }

            void RocketPopStudy()
            {
                Straps(Navy);
                Oval(Navy,V(0,1080,-172),124,162,75,0,Torso);
                Disc(Sky,V(0,1017,-259),111,105,Torso);
                Disc(Milk,V(0,1155,-259),111,61,Torso);
                Line(Berry,t=>V(0,1214+161*t,-259-56*t),108,Torso,18);
                foreach(int s in Sides)
                    Oval(Berry,V(s*114,963,-263),55,123,49,s*29,Torso);
                Dot(Navy,V(0,1147,-359),63,Torso);
                Dot(Sky,V(0,1147,-395),42,Torso);
                Line(Toast,t=>V(0,948-177*t,-259),30,Torso);
            }

            void LadybugStudy()
            {
                Oval(Ink,V(0,1025,-219),219,237,112,0,Torso);
                Dot(Ink,V(0,1211,-260),94,Torso);
                foreach(int s in Sides)
                {
                    Oval(Berry,V(s*109,1012,-263),116,218,96,-s*8,Torso);
                    Line(Ink,t=>V(s*(40+117*t),1264+88*t,-290-36*t),13,Torso);
                    Dot(Gold,V(s*157,1352,-326),22,Torso);
                    foreach(int j in new[]{-1,0,1})
                        Dot(Ink,V(s*(j==0?145:86),1009+j*112,-347+9*j*j),33,Torso);
                }
            }

            void BubbleTeaStudy()
            {
                Straps(Plum);
                Disc(Butter,V(0,1048,-274),154,192,Torso,59);
                Disc(Rose,V(0,1249,-274),201,33,Torso);
                Line(Grape,t=>V(35+165*t,1255+182*t,-318-51*t),24,Torso);
                for(int i=0;i<12;i++)
                {
                    float a=i*PI/6;
                    Dot(Cocoa,V(127*Sin(a),912,-274+127*Cos(a)),26,Torso);
                    Dot(Cocoa,V(139*Sin(a+.25f),963,-274+139*Cos(a+.25f)),25,Torso);
                }
                Oval(Milk,V(0,1119,-428),82,71,19,0,Torso);
                Oval(Jam,V(0,1119,-443),47,44,11,0,Torso);
                Oval(Mint,V(21,1164,-448),27,11,9,32,Torso);
            }

            void CandyPinwheelStudy()
            {
                Oval(Plum,V(0,1094,-171),112,111,65,0,Torso);
                Line(Butter,t=>V(0,1168-437*t,-245),23,Torso);
                for(int i=0;i<6;i++)
                {
                    float a=i*PI/3;
                    Color c=new[]{Berry,Tangerine,Lemon,Mint,Sky,Grape}[i];
                    Oval(c,V(142*Sin(a),1149+142*Cos(a),-264),94,174,38,-a*Rad2Deg-24,Torso);
                }
                Dot(Milk,V(0,1149,-292),72,Torso);
                Dot(Gold,V(0,1149,-335),44,Torso);
            }

            void SunflowerStudy()
            {
                Oval(Mint,V(0,1076,-177),122,162,63,0,Torso);
                Line(Mint,t=>V(33*Sin(t*PI),1140-382*t,-219),23,Torso);
                foreach(int s in Sides) Oval(Lime,V(111*s,864,-219),125,48,26,s*29,Torso);
                for(int i=0;i<13;i++)
                {
                    float a=i*2*PI/13;
                    Oval(i%2==0?Gold:Lemon,V(184*Sin(a),1165+184*Cos(a),-234),58,112,44,-a*Rad2Deg,Torso);
                }
                Oval(Cocoa,V(0,1165,-267),147,147,74,0,Torso);
                for(int i=0;i<16;i++)
                {
                    float a=i*2.4f,r=29*Sqrt(i);
                    Dot(Toast,V(r*Sin(a),1165+r*Cos(a),-267-74*Sqrt(1-r*r/21609)),12,Torso);
                }
            }

            void GamePadStudy()
            {
                Straps(Violet);
                Oval(Navy,V(0,1125,-222),266,131,91,0,Torso);
                foreach(int s in Sides)
                    Oval(Navy,V(s*196,1050,-242),95,189,78,s*21,Torso);
                Line(Ice,t=>V(-205+122*t,1123,-316),18,Torso);
                Line(Ice,t=>V(-144,1062+122*t,-316),18,Torso);
                for(int i=0;i<4;i++)
                {
                    float a=PI*.5f*i;
                    Dot(new[]{Gold,Rose,Mint,Sky}[i],V(145+51*Sin(a),1123+51*Cos(a),-316),22,Torso);
                }
                foreach(int s in Sides) Dot(Violet,V(57*s,1053,-293),34,Torso);
                Oval(Sky,V(0,1167,-309),38,11,10,0,Torso);
            }

            void PearlShellStudy()
            {
                Straps(Lagoon);
                Oval(Grape,V(0,1092,-194),213,200,87,0,Torso);
                for(int i=-3;i<=3;i++)
                {
                    float a=i*.395f;
                    Oval(i%2==0?Rose:C(0xff97c8),V(169*Sin(a),941+169*Cos(a),-278),72,195,51,-a*Rad2Deg,Torso);
                }
                Oval(Grape,V(0,918,-258),154,68,79,0,Torso);
                Dot(Milk,V(0,984,-348),88,Torso);
                Dot(White,V(31,1021,-415),18,Torso);
            }
        }
    }
}
#endif
