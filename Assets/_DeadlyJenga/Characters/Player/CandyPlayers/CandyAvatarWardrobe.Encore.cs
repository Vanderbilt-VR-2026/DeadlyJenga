#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] EncoreNames =
        {
            "Jelly Donut", "Macaron Muse", "Choco Block", "Sugar Cloud", "Frost Pop",
            "Sour Apple", "Churro Champ", "Fortune Fold", "Honeycomb", "Velvet Roll",
            "Dumpling", "Sunny Side", "Popcorn Kid", "Wasabi Roll", "Juice Box",
            "Pizza Puff", "Matcha Mug", "Avocado", "Hot Pretzel", "Coco Chill",
            "Lava Lord", "Snow Drift", "Rose Quartz", "Forest Rune", "Tempest",
            "Sand King", "Wish Keeper", "Tide Spirit", "Eclipse", "Wild Rose",
            "Cassette", "Glitch", "Eight Ball", "Red Alert", "Polaroid Pop",
            "Speed Demon", "Pixel Heart", "Time Out", "Disco Ball", "Star Pilot",
        };

        public void PreviewEncore(CandyPlayerRig rig,string name)
        {
            var study=new CandyStudy();
            study.Encore(name,rig);
            MountStudy(rig,name,study);
        }

        sealed partial class CandyStudy
        {
            public void Encore(string name,CandyPlayerRig rig)
            {
                Measure(rig.bodyRenderer.sharedMesh);
                switch(name)
                {
                    case "Jelly Donut": Encore1(); break;
                    case "Macaron Muse": Encore2(); break;
                    case "Choco Block": Encore3(); break;
                    case "Sugar Cloud": Encore4(); break;
                    case "Frost Pop": Encore5(); break;
                    case "Sour Apple": Encore6(); break;
                    case "Churro Champ": Encore7(); break;
                    case "Fortune Fold": Encore8(); break;
                    case "Honeycomb": Encore9(); break;
                    case "Velvet Roll": Encore10(); break;
                    case "Dumpling": Encore11(); break;
                    case "Sunny Side": Encore12(); break;
                    case "Popcorn Kid": Encore13(); break;
                    case "Wasabi Roll": Encore14(); break;
                    case "Juice Box": Encore15(); break;
                    case "Pizza Puff": Encore16(); break;
                    case "Matcha Mug": Encore17(); break;
                    case "Avocado": Encore18(); break;
                    case "Hot Pretzel": Encore19(); break;
                    case "Coco Chill": Encore20(); break;
                    case "Lava Lord": Encore21(); break;
                    case "Snow Drift": Encore22(); break;
                    case "Rose Quartz": Encore23(); break;
                    case "Forest Rune": Encore24(); break;
                    case "Tempest": Encore25(); break;
                    case "Sand King": Encore26(); break;
                    case "Wish Keeper": Encore27(); break;
                    case "Tide Spirit": Encore28(); break;
                    case "Eclipse": Encore29(); break;
                    case "Wild Rose": Encore30(); break;
                    case "Cassette": Encore31(); break;
                    case "Glitch": Encore32(); break;
                    case "Eight Ball": Encore33(); break;
                    case "Red Alert": Encore34(); break;
                    case "Polaroid Pop": Encore35(); break;
                    case "Speed Demon": Encore36(); break;
                    case "Pixel Heart": Encore37(); break;
                    case "Time Out": Encore38(); break;
                    case "Disco Ball": Encore39(); break;
                    case "Star Pilot": Encore40(); break;
                    default: throw new ArgumentException(name);
                }
            }

            static readonly Color Jade=C(0x077364), Peach=C(0xffad87), Coal=C(0x201e32),
                Denim=C(0x323982), Brass=C(0xf7ae43), Frost=C(0xc8f8ff), Orchid=C(0xbd6aff);

            void Grin(float z,float y=-48,float w=42)
                => Line(Ink,t=>V(w*(2*t-1),y+21*Pow(2*t-1,2),z-4*Pow(2*t-1,2)),7);

            void Buttons(Color c)
            {
                foreach(int y in new[]{940,1050,1160}) Dot(c,V(0,y,164),22,Torso);
            }

            void ChestHeart(Color c,float y=1090)
            {
                foreach(int s in Sides) Oval(c,V(s*32,y,166),47,79,31,-s*36,Torso);
            }

            void Swirl(Color c,float size,float z,float turns=1.6f)
                => Line(c,t=>V(size*t*Sin(2*PI*t*turns),size*t*Cos(2*PI*t*turns),z),15);

            void Crest(Color c,float y=146,float radius=204)
            {
                for(int i=0;i<12;i++)
                {
                    float a=PI*i/6;
                    Dot(c,V(radius*Sin(a),y,radius*Cos(a)),48);
                }
            }

            void Encore1()
            {
                tint=C(0xf99643);
                Loop(Body,V(0,0,61),174,102);
                Loop(Rose,V(0,0,118),176,78);
                for(int i=0;i<20;i++)
                {
                    float a=i*PI/10;
                    var p=V(176*Sin(a),176*Cos(a),193);
                    Line(new[]{Milk,Sky,Gold,Grape}[i%4],t=>p+32*(t-.5f)*V(Sin(7*a),Cos(7*a),0),8);
                }
                Dot(Jam,V(0,0,178),67);
                Collar(Rose); ChestHeart(Jam);
            }

            void Encore2()
            {
                tint=C(0xfba4d0);
                Disc(Body,V(0,99,0),248,118);
                Disc(Body,V(0,-99,0),248,118);
                Disc(Milk,V(0,0,0),242,35);
                foreach(int s in Sides) Loop(Jam,V(0,s*47,0),227,19,1,90);
                ButtonEyes(227,81,80);
                Oval(Rose,V(0,1,244),28,14,9);
                Oval(Mint,V(45,234,0),90,25,45,18);
                Dot(Jam,V(-32,241,0),52);
                Collar(Milk);BowAt(1165,Jam,Milk);
            }

            void Encore3()
            {
                tint=Cocoa;
                SoftBlock(Body,V(0,0,0),231,230,222);
                for(int i=-1;i<=1;i++) for(int j=0;j<=1;j++)
                    SoftBlock(C(0x934c35),V(142*i,56+j*120,213),66,55,27);
                SoftBlock(Violet,V(0,-122,0),235,114,232);
                SoftBlock(Gold,V(0,-14,0),241,21,235);
                TinyStar(V(0,-126,229),72,Lemon,1);
                Collar(Violet);Badge(Gold);TinyStar(V(0,1100,189),55,Violet,Torso);
            }

            void Encore4()
            {
                tint=C(0x96dbff);
                for(int i=0;i<9;i++)
                {
                    float a=i*PI*2/9;
                    Dot(i%3==0?Rose:Orchid,V(161*Sin(a),59+171*Cos(a),-4),123);
                }
                Oval(Body,V(0,-2,112),190,176,118);
                ButtonEyes(216,73,13);Grin(231);
                foreach(int s in Sides) Oval(Rose,V(116*s,-21,205),30,15,11);
                Collar(Orchid);TinyStar(V(0,1080,175),88,Milk,Torso);
            }

            void Encore5()
            {
                tint=Sky;
                SoftBlock(Body,V(0,28,0),225,261,220);
                SoftBlock(Milk,V(0,69,0),229,108,223);
                SoftBlock(Berry,V(0,201,0),233,107,225);
                foreach(int s in Sides) Oval(Ice,V(s*104,189,220),16,76,9);
                ButtonEyes(224,79,47);Grin(223,-10);
                Collar(Berry);Line(Butter,t=>V(0,1197-232*t,156),38,Torso);
            }

            void Encore6()
            {
                tint=C(0x97db24);
                foreach(int s in Sides) Oval(Body,V(s*84,20,0),170,223,203,-s*19);
                Line(Cocoa,t=>V(-56*t*t,182+155*t,0),23);
                Oval(Jade,V(65,295,0),106,40,46,24);
                Eyes(87,12,26,15);
                Line(Ink,t=>Face(58*(2*t-1),-51+12*Sin(3*PI*t),5),8);
                Cheeks(Rose,-26);
                Collar(Jade);Oval(Milk,V(0,1080,151),101,94,37,0,Torso);
                foreach(int s in Sides) Oval(Cocoa,V(25*s,1080,186),12,24,7,-s*19,Torso);
            }

            void Encore7()
            {
                tint=Toast;
                for(int i=0;i<14;i++)
                {
                    float a=i*PI/7;
                    Line(Butter,t=>V(192*Sin(a),-146+311*t,192*Cos(a)),57);
                }
                Disc(Cocoa,V(0,180,0),244,71);
                SprinkleRing(241,182);
                Oval(Cocoa,V(0,-16,204),186,102,56);
                foreach(int s in Sides) Oval(Milk,V(77*s,-14,254),20,42,12);
                Collar(Gold);Loop(Brass,V(0,1082,165),76,23,Torso);Dot(Berry,V(0,1082,163),57,Torso);
            }

            void Encore8()
            {
                tint=Butter;
                foreach(int s in Sides)
                    Oval(Body,V(s*116,50,0),139,243,191,s*44);
                Line(Toast,t=>Face(138*(2*t-1),96-65*Sin(PI*t),4),10);
                Eyes(77,-9,22);Smile(37,-69,15);
                SoftBlock(Milk,V(-172,-97,125),132,37,18);
                TinyStar(V(-236,-96,146),29,Berry,1);
                Collar(Jam);SoftBlock(Jam,V(0,1097,159),67,93,25,Torso);
                TinyStar(V(0,1097,183),50,Gold,Torso);
            }

            void Encore9()
            {
                tint=Gold;
                for(int i=0;i<6;i++)
                {
                    float a=i*PI/3;
                    Dot(Body,V(176*Sin(a),176*Cos(a),0),99);
                }
                Paint(Toast,b=>b.Tube(t=>.001f*V(173*Sin(PI*2*t),173*Cos(PI*2*t),157),t=>.032f,6,16),1);
                Eyes(65,20,23);Smile(44,-47,19);
                Line(Butter,t=>V(0,227+91*t,0),23);
                foreach(int y in new[]{300,337,374}) Disc(Toast,V(0,y,0),74,17);
                Collar(Toast);Badge(Butter);
                Dot(Gold,V(0,1101,189),44,Torso);
            }

            void Encore10()
            {
                tint=C(0xba254d);
                SoftBlock(Body,V(0,0,0),228,224,225,1,.71f);
                Oval(Milk,V(0,0,192),205,203,52);
                Line(Jam,t=>V(158*t*Sin(11*t),158*t*Cos(11*t),246-20*t*t),19);
                Dot(Berry,V(0,234,21),53);
                Oval(Mint,V(63,249,22),65,21,29,18);
                Collar(Milk);Buttons(Milk);
            }

            void Encore11()
            {
                tint=Milk;
                Oval(Body,V(0,-27,0),264,204,228);
                for(int i=-3;i<=3;i++)
                    Oval(Body,V(47*i,159-7*i*i,0),49,97,97,-i*17);
                ButtonEyes(217,84,-12);Grin(226,-76,36);
                foreach(int s in Sides) Oval(Peach,V(s*133,-53,194),34,13,11);
                Collar(Jam);BowAt(1160,Berry,Gold);
            }

            void Encore12()
            {
                tint=Milk;
                for(int i=0;i<10;i++)
                {
                    float a=i*PI/5;
                    Oval(Body,V(192*Sin(a),192*Cos(a),0),110,97+16*Sin(3*a),78);
                }
                Oval(Gold,V(0,0,116),166,161,132);
                ButtonEyes(235,65,22);Grin(245,-39,37);
                Collar(Gold);Badge(Gold,92);Dot(Butter,V(28,1128,183),20,Torso);
            }

            void Encore13()
            {
                tint=Berry;
                Disc(Body,V(0,-31,0),232,195,1,55);
                for(int i=0;i<14;i++)
                {
                    float a=i*PI/7;
                    Line(Milk,t=>V((197+53*t)*Sin(a),-182+299*t,(197+53*t)*Cos(a)),21);
                }
                for(int i=0;i<17;i++)
                {
                    float a=i*2.4f,r=51*Sqrt(i);
                    Dot(i%4==0?Butter:Milk,V(r*Sin(a),175+88*(1-r/222),r*Cos(a)),72);
                }
                Oval(Gold,V(0,-25,247),134,93,27);
                TinyStar(V(0,-25,276),76,Berry,1);
                Collar(Milk);Buttons(Butter);
            }

            void Encore14()
            {
                tint=Jade;
                Disc(Body,V(0,0,0),228,218);
                Disc(Milk,V(0,187,0),235,46);
                SoftBlock(Tangerine,V(0,249,0),218,55,139);
                foreach(int i in new[]{-2,-1,0,1,2})
                    Line(Peach,t=>V(i*77+41*t,222+62*t,137),9);
                Dot(Lime,V(97,312,-5),51);
                ButtonEyes(214,78,9);
                Oval(Rose,V(0,-53,227),25,15,10);
                Collar(Tangerine);Badge(Milk,80);SoftBlock(Tangerine,V(0,1100,193),39,39,14,Torso);
            }

            void Encore15()
            {
                tint=C(0xff812b);
                SoftBlock(Body,V(0,0,0),224,238,223);
                SoftBlock(Mint,V(0,195,0),227,56,226);
                SoftBlock(Milk,V(0,-184,0),226,57,226);
                Line(Milk,t=>V(100,221+121*t,6),19);
                Line(Milk,t=>V(100+107*t,342+49*t,6),19);
                foreach(int y in new[]{256,293,330}) Disc(Rose,V(100,y,6),21,7);
                Oval(Milk,V(0,4,215),144,138,31);
                Dot(Tangerine,V(0,0,233),82);
                Oval(Jade,V(38,84,248),53,21,15,27);
                Collar(Mint);Buttons(Milk);
            }

            void Encore16()
            {
                tint=Butter;
                SoftBlock(Body,V(0,0,0),226,224,220,1,.69f);
                Line(Toast,t=>V(233*(2*t-1),148+44*Sin(PI*t),71),73);
                foreach(var p in new[]{V(-144,76,196),V(51,111,213),V(113,-82,206),V(-124,-111,191)})
                    Oval(Berry,p,43,42,19);
                ButtonEyes(219,66,18);Grin(221,-39,35);
                Collar(Toast);
                foreach(int s in Sides) Oval(Berry,V(73*s,1115,151),46,45,28,0,Torso);
                Dot(Jade,V(0,1002,157),28,Torso);
            }

            void Encore17()
            {
                tint=C(0x89cc75);
                Loop(Milk,V(-215,0,0),119,34);
                Disc(Milk,V(0,0,0),230,213);
                Disc(Body,V(0,196,0),215,22);
                Loop(Milk,V(0,197,0),224,16,1,90);
                foreach(int s in Sides)
                {
                    Line(Ice,t=>V(62*s+19*Sin(2*PI*t),240+125*t,0),13,1,4);
                    Line(Jade,t=>V(s*(50+67*t),17-18*Sin(PI*t),225-25*t),9);
                }
                Oval(Rose,V(0,-42,229),22,14,8);
                Collar(Milk);ChestHeart(Milk);
            }

            void Encore18()
            {
                tint=C(0x297c3e);
                Oval(Body,V(0,-38,0),238,222,222);
                Oval(Body,V(0,103,0),164,174,166);
                Oval(Lime,V(0,-30,115),207,201,120);
                Oval(Lime,V(0,90,99),145,155,99);
                Dot(Cocoa,V(0,-98,207),91);
                ButtonEyes(199,79,52);
                Grin(235,9,28);
                Line(Toast,t=>V(27*t,246+65*t,0),19);
                Oval(Mint,V(-50,279,0),79,23,36,-25);
                Collar(Lime);Badge(Lime,85);Dot(Cocoa,V(0,1100,186),50,Torso);
            }

            void Encore19()
            {
                tint=C(0xb46522);
                foreach(int s in Sides)
                {
                    Loop(Toast,V(s*113,59,120),135,56);
                    Line(Butter,t=>V(s*(194-257*t),-117+165*t,192),42);
                    foreach(int j in new[]{-1,0,1}) Dot(Milk,V(s*(121+98*j),184-42*j*j,164),13);
                }
                Oval(Cocoa,V(0,-103,174),138,82,48);
                ButtonEyes(211,61,-89);
                Grin(220,-138,28);
                Collar(Butter);BowAt(1156,Toast,Milk);
            }

            void Encore20()
            {
                tint=C(0x954422);
                Oval(Body,V(0,-25,0),243,222,238);
                Disc(Milk,V(0,157,0),198,53);
                Disc(Ice,V(0,199,0),164,16);
                Line(Rose,t=>V(56+94*t,196+160*t,0),16);
                Line(Butter,t=>V(-106,207+112*t,0),8);
                Oval(Mint,V(-106,321,0),122,45,119);
                Dot(Jam,V(-105,367,0),16);
                foreach(int s in Sides)
                {
                    Oval(Ink,V(99*s,10,214),96,68,27);
                    Oval(Ice,V(99*s-22,23,237),9,29,6,-33);
                }
                Line(Ink,t=>V(48*t-24,22,234),11);
                Grin(229,-87,53);
                Collar(Mint);Flower(0,1102,Milk);
            }

            void MaskSlits(Color baseColor,Color light,float tilt)
            {
                Oval(baseColor,V(0,0,144),191,137,104);
                foreach(int s in Sides) Oval(light,V(s*81,7,236),49,16,14,s*tilt);
            }

            void DiamondGem(Color c,Vector3 p,float r,int bone)
            {
                Oval(c,p,r*.77f,r,r*.57f,0,bone);
                foreach(int s in Sides)
                    Line(c,t=>p+V(0,s*t*1.46f*r,0),r*.76f,bone,r*.07f);
            }

            void Encore21()
            {
                tint=C(0x332635);
                for(int i=-2;i<=2;i++)
                {
                    float a=i*.47f;
                    float rise=193-41*Abs(i);
                    Line(i%2==0?Tangerine:Berry,t=>V(153*Sin(a)+64*t,148*Cos(a)+rise*t,0),78,1,7);
                }
                MaskSlits(Ink,Gold,24);
                foreach(int s in Sides)
                {
                    Line(Tangerine,t=>V(s*(13+153*t),913+254*t,161-64*t*t),16,Torso);
                    Line(Berry,t=>Face(s*(106+45*t),-85-42*t,12),10);
                }
                DiamondGem(Gold,V(0,1011,175),49,Torso);
            }

            void Encore22()
            {
                tint=Ice;
                Crest(Milk,108,192);
                Oval(Milk,V(0,148,0),238,134,231);
                Loop(Sky,V(0,107,0),236,17,1,90);
                Dot(Sky,V(0,294,0),60);
                Eyes(76,2,21);Smile(41,-57,15);
                Collar(Lagoon,44);
                Line(Lagoon,t=>V(-85-45*t,1244-310*t,154-20*t),44,Torso);
                foreach(int x in new[]{-84,-106,-128}) Line(White,t=>V(x-29*t,942-78*t,148),10,Torso);
            }

            void Encore23()
            {
                tint=C(0xc04ee4);
                for(int i=-2;i<=2;i++)
                {
                    float a=i*.49f;
                    DiamondGem(i%2==0?Rose:Orchid,V(179*Sin(a),205*Cos(a),7),107-13*Abs(i),1);
                }
                MaskSlits(Plum,Milk,9);
                DiamondGem(Rose,V(0,105,213),42,1);
                Collar(Plum);DiamondGem(Rose,V(0,1080,168),77,Torso);
            }

            void Encore24()
            {
                tint=C(0x286153);
                for(int i=-2;i<=2;i++)
                    Oval(i%2==0?Mint:Lime,V(i*78,171-i*i*19,0),81,144,89,-i*29);
                SoftBlock(Cocoa,V(0,-12,140),168,175,103,1,.65f);
                foreach(int s in Sides) Oval(Lime,V(s*69,4,238),20,53,12);
                Line(Mint,t=>V(0,76+78*t,239-26*t),10);
                Collar(Toast);
                foreach(int s in Sides) Oval(Lime,V(s*55,1085,171),41,99,19,-s*41,Torso);
            }

            void Encore25()
            {
                tint=C(0x45537d);
                Oval(Denim,V(0,140,0),260,116,227);
                Dot(Denim,V(12,187,0),137);
                foreach(int s in Sides)
                {
                    Dot(Denim,V(s*172,134,0),106);
                    Line(Lemon,t=>V(s*(214+58*t),81-105*t,53),19);
                    Line(Lemon,t=>V(s*(272-58*t),-24+9*t,53),18);
                    Line(Lemon,t=>V(s*(214+27*t),-15-101*t,53),17,1,3);
                }
                MaskSlits(Navy,Lemon,17);
                Collar(Gold);
                Line(Lemon,t=>V(20-76*t,1188-113*t,170),22,Torso);
                Line(Lemon,t=>V(-56+109*t,1075+17*t,170),22,Torso);
                Line(Lemon,t=>V(53-69*t,1092-145*t,170),20,Torso,4);
            }

            void Encore26()
            {
                tint=Lagoon;
                SoftBlock(Gold,V(0,63,0),232,196,229,1,.66f);
                MaskSlits(Ink,Gold,0);
                foreach(int s in Sides)
                {
                    Line(Navy,t=>V(s*(172+37*t),164-353*t,115),55);
                    for(int j=0;j<4;j++) Oval(Gold,V(s*(178+10*j),112-85*j,115),59,22,59);
                }
                DiamondGem(Sky,V(0,166,214),48,1);
                foreach(int i in new[]{0,1,2}) Loop(i==1?Sky:Gold,V(0,1255-50*i,0),201,26,Torso,90);
                DiamondGem(Gold,V(0,1073,170),54,Torso);
            }

            void Encore27()
            {
                tint=Violet;
                Oval(Body,V(0,0,0),242,236,242);
                foreach(int i in new[]{-1,1}) Disc(Brass,V(0,179*i,0),186,44);
                Loop(Gold,V(0,248,0),77,18);
                TinyStar(V(0,0,239),113,Lemon,1);
                foreach(int s in Sides) TinyStar(V(142*s,66*s,176),37,Milk,1);
                Collar(Gold);Badge(Brass);TinyStar(V(0,1100,194),45,Violet,Torso);
            }

            void Encore28()
            {
                tint=Lagoon;
                for(int i=0;i<5;i++)
                {
                    float a=i*.37f-.74f;
                    Line(i%2==0?Sky:Body,t=>V(168*Sin(a)+138*t*t,132*Cos(a)+166*Sin(t*2),-44*t),88,1,21);
                }
                Crest(Milk,94,196);
                Eyes(86,4,24);Smile(49,-58,19);
                Collar(Ice);
                for(int j=0;j<3;j++)
                {
                    float y=940+73*j;
                    Line(j==1?Milk:Sky,t=>V(284*t-142,y+31*Sin(2*PI*t),172-49*Pow(2*t-1,2)),14,Torso);
                }
            }

            void Encore29()
            {
                tint=Coal;
                Loop(Gold,V(0,0,-30),248,43);
                for(int i=0;i<16;i++)
                {
                    float a=i*PI/8;
                    Line(i%2==0?Gold:Butter,t=>V((261+70*t)*Sin(a),(261+70*t)*Cos(a),-30),26,1,4);
                }
                Oval(Body,V(0,0,0),241,241,227);
                Loop(Butter,V(0,0,220),81,12);
                Dot(Gold,V(0,0,221),33);
                Collar(Gold);Loop(Butter,V(0,1080,177),81,16,Torso);
            }

            void Encore30()
            {
                tint=C(0x14795e);
                for(int i=0;i<10;i++)
                {
                    float a=i*PI/5;
                    Oval(Jam,V(146*Sin(a),146*Cos(a),49),125,162,111,-a*Rad2Deg+29);
                    Oval(Berry,V(95*Sin(a),95*Cos(a),159),84,131,64,-a*Rad2Deg+36);
                }
                Oval(Rose,V(0,0,210),143,142,46);
                Swirl(Jam,119,255,1.42f);
                foreach(int s in Sides) Oval(Lime,V(s*133,1242,89),125,49,58,s*26,Torso);
                ChestHeart(Berry);
            }

            void Encore31()
            {
                tint=Denim;
                SoftBlock(Body,V(0,0,0),283,221,222);
                SoftBlock(Peach,V(0,16,201),246,140,33);
                SoftBlock(Ink,V(0,0,225),203,79,20);
                foreach(int s in Sides)
                {
                    Loop(Milk,V(s*124,0,249),43,12);
                    Dot(Ink,V(s*124,0,244),24);
                }
                SoftBlock(Berry,V(0,106,233),132,12,7);
                Collar(Peach);Buttons(Sky);
            }

            void Encore32()
            {
                tint=Coal;
                SoftBlock(Body,V(0,0,0),225,224,224);
                for(int i=-2;i<=2;i++)
                    SoftBlock(i%2==0?Sky:Rose,V(i%2==0?34:-34,i*83,-7),224,27,219);
                foreach(int s in Sides)
                {
                    Color c=s<0?Rose:Sky;
                    foreach(int j in Sides) Line(c,t=>V(92*s+78*t-39,j*(78*t-39),230),15);
                    SoftBlock(c,V(34*s,1055+s*34,156),94,29,32,Torso);
                }
                SoftBlock(Milk,V(0,-89,221),54,11,10);
            }

            void Encore33()
            {
                tint=C(0x19182a);
                Oval(Milk,V(0,12,186),139,134,51);
                foreach(int s in Sides) Loop(Ink,V(0,9+s*42,237),41,16);
                Dot(Ice,Face(121,116,3),23);
                Collar(Milk);BowAt(1163,Berry,Jam);
                Badge(Milk,55,993);
            }

            void Encore34()
            {
                tint=Berry;
                Disc(Coal,V(0,91,0),234,42);
                Oval(Body,V(0,138,0),205,205,204);
                Oval(Rose,V(-71,241,145),22,59,12,-19,1,-29,-21);
                MaskSlits(Coal,Lemon,14);
                Collar(Coal);SoftBlock(Coal,V(0,1084,151),81,100,33,Torso);
                Line(Lemon,t=>V(0,1148-81*t,190),17,Torso);
                Dot(Lemon,V(0,1026,190),16,Torso);
            }

            void Encore35()
            {
                tint=Milk;
                SoftBlock(Body,V(0,0,0),268,224,224);
                SoftBlock(Navy,V(0,-87,0),273,96,228);
                SoftBlock(Coal,V(-38,31,229),146,139,38);
                Loop(Ice,V(-38,31,268),108,15);
                Dot(Lagoon,V(-38,31,265),98);
                Dot(Navy,V(-38,31,312),63);
                Dot(Ice,V(-67,59,361),16);
                SoftBlock(Peach,V(171,112,218),49,27,18);
                Disc(Berry,V(151,214,0),51,29);
                Collar(Navy);SoftBlock(Milk,V(0,1090,156),94,107,31,Torso);
                SoftBlock(Sky,V(0,1107,182),77,71,18,Torso);
                Dot(Lemon,V(23,1129,198),29,Torso);
            }

            void Encore36()
            {
                tint=C(0xff392f);
                Oval(Body,V(0,0,0),242,246,245);
                Line(Milk,t=>V(0,247*Sin(t*PI),247*Cos(t*PI)),24);
                SoftBlock(Ink,V(0,0,175),228,109,94,1,.76f);
                SoftBlock(Navy,V(0,0,206),212,88,76,1,.76f);
                foreach(int s in Sides)
                {
                    Oval(Gold,V(221*s,0,0),36,80,81);
                    Line(Butter,t=>V(225*s,12+124*t,-188*t),46,1,5);
                }
                foreach(int x in new[]{-90,-49}) Line(Ice,t=>V(x+62*t,47-97*t,277),9);
                Collar(Ink);
                foreach(int s in Sides) Line(Milk,t=>V(144*s*t,1029+113*t,174-50*t*t),19,Torso);
            }

            void Encore37()
            {
                tint=C(0x4a246c);
                SoftBlock(Body,V(0,0,0),235,224,224);
                string[] pixels={"0110110","1111111","1111111","0111110","0011100","0001000"};
                for(int y=0;y<6;y++) for(int x=0;x<7;x++)
                    if(pixels[y][x]=='1') SoftBlock(y==1&&x==1?Milk:y<3?Rose:Berry,V((x-3)*48,123-48*y,225),25,25,16);
                Collar(Rose);ChestHeart(Rose);
            }

            void Encore38()
            {
                tint=C(0x159d9c);
                Oval(Milk,V(0,0,111),209,209,125);
                Loop(Brass,V(0,0,139),207,26);
                for(int i=0;i<12;i++)
                {
                    float a=i*PI/6;
                    Dot(Navy,V(167*Sin(a),167*Cos(a),185),11);
                }
                Line(Ink,t=>V(-83*t,62*t,235-16*t*t),13);
                Line(Berry,t=>V(108*t,97*t,239-32*t*t),10);
                Dot(Brass,V(0,0,241),22);
                foreach(int s in Sides)
                {
                    Line(Navy,t=>V(s*(114+61*t),149+78*t,0),16);
                    Oval(Brass,V(s*165,217,0),99,61,82,-s*32);
                }
                Collar(Brass);Buttons(Milk);
            }

            void Encore39()
            {
                tint=C(0xa790ff);
                for(int j=-3;j<=3;j++)
                {
                    float angle=j*.38f,r=222*Cos(angle);
                    for(int i=0;i<16;i++)
                    {
                        float a=i*PI/8;
                        Oval((i+j)%2==0?Ice:Orchid,V(r*Sin(a),222*Sin(angle),r*Cos(a)),r*.208f,44,16,0,1,-angle*Rad2Deg,a*Rad2Deg);
                    }
                }
                foreach(int s in Sides)
                    Oval(Ink,V(s*102,8,214),108,72,46,-s*9);
                Line(Ink,t=>V(-37+74*t,22,237),12);
                Collar(Plum);BowAt(1158,Plum,Ice);
            }

            void Encore40()
            {
                tint=Denim;
                SoftBlock(Body,V(0,0,0),236,233,225,1,.82f);
                Oval(Brass,V(0,17,143),216,190,124);
                Oval(Ink,V(0,17,169),202,170,119);
                TinyStar(V(-80,61,273),57,Milk,1);
                TinyStar(V(41,7,286),29,Sky,1);
                foreach(int s in Sides) Oval(Brass,V(s*235,4,0),37,77,71);
                Collar(Brass);TinyStar(V(0,1096,174),78,Gold,Torso);
            }
        }
    }
}
#endif
