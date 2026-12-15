#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] AccessoryStudies =
        {
            "Sundae Hat", "Racing Cap", "Candy Goggles", "Cherry Muffs", "Star Orbit",
            "Bean Sprout", "Donut Pack", "Soda Jetpack", "Gummy Wings", "Wind-Up Key"
        };

        public void PreviewAccessoryStudy(CandyPlayerRig rig, string name)
        {
            var study = new CandyStudy();
            study.Accessory(name);
            MountStudy(rig,name,study);
        }

        sealed partial class CandyStudy
        {
            static readonly Color Berry=C(0xff274c), Sky=C(0x63eaff), Navy=C(0x232b70),
                Lime=C(0x9eec31), Lemon=C(0xffde42), Grape=C(0x8a47ed);

            public void Accessory(string name)
            {
                tint=C(0x399fea);
                switch(name)
                {
                    case "Sundae Hat": Sundae(); break;
                    case "Racing Cap": Racing(); break;
                    case "Candy Goggles": Goggles(); break;
                    case "Cherry Muffs": Cherries(); break;
                    case "Star Orbit": Orbit(); break;
                    case "Bean Sprout": Sprout(); break;
                    case "Donut Pack": Donut(); break;
                    case "Soda Jetpack": Soda(); break;
                    case "Gummy Wings": Gummies(); break;
                    case "Wind-Up Key": Key(); break;
                    default: throw new ArgumentException(name);
                }
            }

            void Loop(Color c,Vector3 p,float r,float tube,int bone=1,float pitch=0)
            {
                Paint(c,b=>b.Ring(.001f*p,.001f*r,.001f*tube,Quaternion.Euler(pitch,0,0)),bone);
            }

            void Sundae()
            {
                Oval(Cocoa,V(0,155,0),195,63,195);
                Oval(Rose,V(0,227,0),161,115,161);
                for(int i=0;i<10;i++)
                {
                    float a=2*PI*i/10;
                    Dot(Rose,V(138*Sin(a),196,138*Cos(a)),49);
                }
                Vector3 Cream(float t)
                {
                    float a=PI*4*t,r=92*(1-t);
                    return V(r*Sin(a),269+132*t,r*Cos(a));
                }
                Line(Milk,Cream,56,1,24);
                Dot(Berry,V(-21,405,15),58);
                Line(Mint,t=>V(-21+74*t*t,451+85*t-22*t*t,15),8,1,5);
                Vector3 Wafer(float t)=>V(84+114*t,216+202*t,-48);
                Line(C(0xffbc66),Wafer,26);
                Line(Cocoa,t=>Wafer(t)+V(21*Cos(t*8*PI),-11*Cos(t*8*PI),24*Sin(t*8*PI)),7);
            }

            void Racing()
            {
                // An elliptical visor curled upward at both edges.
                Paint(Berry,b=>b.Surface((a,t)=>
                {
                    float x=-Cos(PI*t),r=Sin(PI*t);
                    return .001f*V(235*x,84+28*x*x-22*r*Sin(a)+13*r*Cos(a),174+185*r*Sin(a));
                },36,24),1);
                Oval(Navy,V(0,114,-7),239,168,236);
                Loop(Berry,V(0,100,-7),223,13,1,90);
                Oval(Berry,V(0,279,-7),25,15,25);
                Oval(Milk,V(0,176,212),61,58,14,0,1,-19);
                Line(Berry,t=>V(15-40*t,214-42*t,218+13*t),10);
                Line(Berry,t=>V(-25+48*t,172+6*t,231),10);
                Line(Berry,t=>V(23-42*t,178-41*t,231+10*t),10);
                foreach(int s in Sides)
                    for(int i=0;i<3;i++)
                        Dot(Sky,V(221*s,156,16-i*32),9);
            }

            void Goggles()
            {
                Loop(Navy,V(0,17,0),217,18,1,90);
                Line(Gold,t=>V(-46+92*t,5+19*Sin(t*PI),235),14);
                foreach(int s in Sides)
                {
                    var p=V(s*102,9,219);
                    Oval(Navy,p,103,102,50);
                    Loop(Gold,p+V(0,0,34),85,15);
                    Oval(s > 0 ? Grape : C(0x1460be),p+V(0,0,40),74,74,32);
                    Oval(White,p+V(-22,21,69),11,35,6,-37);
                    Dot(Sky,p+V(14,38,66),8);
                    Line(Gold,t=>V(s*(176+40*t),12,223-171*t),15);
                    Oval(Berry,V(s*221,12,44),23,42,47);
                }
            }

            void Cherries()
            {
                Line(Mint,t=>V(244*Cos(t*PI),13+252*Sin(t*PI),-14),21);
                foreach(int s in Sides)
                {
                    Oval(Milk,V(s*213,0,0),51,104,107);
                    Oval(Berry,V(s*255,1,0),69,97,99);
                    Oval(Milk,V(s*279,45,79),15,21,9,s*27);
                }
                Oval(Lime,V(71,286,-16),92,32,44,28);
                Oval(Mint,V(-54,292,-14),74,31,39,-34);
                Dot(Gold,V(0,263,4),25);
            }

            void Orbit()
            {
                Vector3 Path(float a)=>V(321*Sin(a),201+89*Sin(a)-28*Cos(a),288*Cos(a));
                Line(Gold,t=>Path(2*PI*t),8);
                Dot(Grape,Path(1.18f),63);
                Paint(Sky,b=>b.Ring(.001f*Path(1.18f),.089f,.011f,Quaternion.Euler(74,0,26)),1);
                Dot(Rose,Path(-1.48f),43);
                Dot(Sky,Path(2.95f),31);
                var p=Path(-.36f);
                Dot(Lemon,p,45);
                for(int i=0;i<5;i++)
                {
                    float a=i*2*PI/5;
                    Vector3 d=V(Sin(a),Cos(a),0);
                    Line(Lemon,t=>p+d*(23+51*t),26,1,6);
                }
            }

            void Sprout()
            {
                Line(Mint,t=>V(40*t*t,182+152*t,-12*t),19,1,12);
                foreach(int s in Sides)
                {
                    Paint(s < 0 ? Mint : Lime,b=>b.Surface((a,t)=>
                    {
                        float u=.5f-.5f*Cos(PI*t);
                        float r=Sin(t*PI);
                        return .001f*V(33+s*184*u,320+94*u+27*r*Cos(a)+32*r,-12+s*72*r*Sin(a));
                    },30,20),1);
                }
                Dot(Sky,V(-87,426,11),23);
                Dot(Sky,V(-55,418,29),13);
            }

            void Straps(Color c)
            {
                foreach(int s in Sides)
                {
                    Line(c,t=>V(s*(143+24*Sin(PI*t)),1104+189*Sin(PI*t),183*Cos(PI*t)),23,Torso);
                    Line(c,t=>V(s*(143-13*t),1104-199*t,183-89*t),23,Torso);
                    Line(c,t=>V(s*(130+54*Sin(PI*t)),905,94-268*t),21,Torso);
                    Oval(Gold,V(s*141,1067,177),31,29,21,0,Torso);
                }
            }

            void Donut()
            {
                Straps(Rose);
                var p=V(0,1085,-237);
                Loop(C(0xe58a34),p,173,87,Torso);
                Loop(Rose,p+V(0,0,-41),175,64,Torso);
                for(int i=0;i<18;i++)
                {
                    float a=i*2*PI/18;
                    var q=p+V(174*Sin(a),174*Cos(a),-103);
                    var tangent=V(Cos(7*a),Sin(7*a),0);
                    Color c=(i%4) switch {0=>Milk,1=>Lemon,2=>Sky,_=>Grape};
                    Line(c,t=>q+(t-.5f)*31*tangent,8,Torso);
                }
            }

            void Soda()
            {
                Straps(Navy);
                Oval(Navy,V(0,1091,-157),193,178,89,0,Torso);
                foreach(int s in Sides)
                {
                    var p=V(s*123,1084,-245);
                    var bottle=s < 0 ? Berry : Mint;
                    Line(bottle,t=>p+V(0,122-244*t,0),86,Torso);
                    Paint(Milk,b=>b.Tube(t=>.001f*(p+V(0,58-116*t,0)),t=>.089f,6,28),Torso);
                    Oval(bottle,p+V(0,0,-84),41,42,17,0,Torso);
                    Line(Gold,t=>p+V(0,204+16*t,0),41,Torso);
                    Loop(Navy,p+V(0,-182,0),60,22,Torso,90);
                    Oval(Sky,p+V(0,-229,0),38,58,38,0,Torso);
                }
            }

            void Gummies()
            {
                foreach(int s in Sides)
                {
                    var up=V(254*s,1288,-226);
                    var low=V(218*s,1005,-215);
                    Oval(Grape,up,147,312,58,-s*48,Torso);
                    Oval(Rose,up+V(0,0,-33),109,259,38,-s*48,Torso);
                    Oval(Grape,low,128,214,52,s*53,Torso);
                    Oval(Sky,low+V(0,0,-34),93,171,33,s*53,Torso);
                    Dot(Milk,up+V(101*s,88,-64),33,Torso);
                    Dot(Milk,low+V(79*s,-48,-61),21,Torso);
                }
                Oval(Plum,V(0,1130,-184),76,173,78,0,Torso);
                Dot(Gold,V(0,1184,-243),49,Torso);
            }

            void Key()
            {
                Oval(Navy,V(0,1117,-154),114,114,57,0,Torso);
                Loop(Gold,V(0,1117,-183),93,18,Torso);
                Line(Gold,t=>V(0,1117,-174-185*t),39,Torso);
                foreach(int s in Sides)
                    Loop(Gold,V(s*111,1117+s*47,-360),103,31,Torso);
                Dot(Cocoa,V(0,1117,-366),38,Torso);
                Dot(Lemon,V(0,1117,-385),25,Torso);
            }
        }
    }
}
#endif
