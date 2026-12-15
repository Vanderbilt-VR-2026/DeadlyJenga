#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] TacticalNames =
        {
            "Cherry Bandolier", "Ammo Belt", "Double Trouble", "Midnight Rig", "Trail Harness",
            "Signal Radio", "Rescue Sling", "Carbon Gorget", "Dog Tags", "Utility Sash",
            "Night Watch", "Ghost Mask", "Strike Helmet", "Recon Wrap", "Comms Set",
            "Hazard Hood", "Riot Visor", "Field Pack", "Thruster Pack", "Rescue Tank",
        };

        public void PreviewTactical(CandyPlayerRig rig,string name)
        {
            var study=new CandyStudy();
            study.Tactical(name,rig);
            int index=Array.IndexOf(TacticalNames,name);
            if(index>=10 && index<17) MountStudy(rig,name,study);
            else
            {
                rig.SetTint(study.tint);
                MountTrim(rig,name,study);
            }
        }

        sealed partial class CandyStudy
        {
            public void Tactical(string name,CandyPlayerRig rig)
            {
                tint=C(0x399fea);
                Measure(rig.bodyRenderer.sharedMesh);
                switch(name)
                {
                    case "Cherry Bandolier": Kit1(); break;
                    case "Ammo Belt": Kit2(); break;
                    case "Double Trouble": Kit3(); break;
                    case "Midnight Rig": Kit4(); break;
                    case "Trail Harness": Kit5(); break;
                    case "Signal Radio": Kit6(); break;
                    case "Rescue Sling": Kit7(); break;
                    case "Carbon Gorget": Kit8(); break;
                    case "Dog Tags": Kit9(); break;
                    case "Utility Sash": Kit10(); break;
                    case "Night Watch": Kit11(); break;
                    case "Ghost Mask": Kit12(); break;
                    case "Strike Helmet": Kit13(); break;
                    case "Recon Wrap": Kit14(); break;
                    case "Comms Set": Kit15(); break;
                    case "Hazard Hood": Kit16(); break;
                    case "Riot Visor": Kit17(); break;
                    case "Field Pack": Kit18(); break;
                    case "Thruster Pack": Kit19(); break;
                    case "Rescue Tank": Kit20(); break;
                    default: throw new ArgumentException(name);
                }
            }

            static readonly Color Strap=C(0x202036), Edge=C(0x484866), CherryRed=C(0xe72049),
                Hardware=C(0xffb733), Glow=C(0x24ffdf), OliveWeb=C(0x54603c);

            Vector3 WebPoint(float t,float width,int s,float lift)
            {
                // Trace one continuous loop over the shoulder and around the opposite hip.
                float u=Clamp01(t<.5f ? t*3 : (5f/6-t)*3);
                float y=Lerp(870,1230,u);
                var p=Chest(s*Lerp(-105,105,u)+width,y,lift);
                if(t<1f/3) return p;
                if(t<.5f)
                {
                    float a=(t-1f/3)*6*PI;
                    return V(p.x+s*25*Sin(a),y+(62+lift*.55f)*Sin(a),p.z*Cos(a)*(1-.19f*Sin(a)));
                }
                if(t<5f/6) return V(p.x,y,-p.z);
                float b=(t-5f/6)*6*PI;
                float level=y-width*s*Sin(b);
                float hip=-s*(SizeAt(level).x-11+lift);
                return V(Lerp(p.x,hip,Sin(b)),level,-Lerp(p.z,182+lift,Sin(b))*Cos(b));
            }
            void Band(Color c,int s,float lift)
            {
                Paint(c,b=>b.Surface((a,t)=>.001f*WebPoint(t,56*Sin(a),s,lift+12*Cos(a)),96,24),Torso);
                foreach(int side in Sides)
                for(int j=0;j<6;j++)
                {
                    int segment=j;
                    Line(Edge,t=>WebPoint((segment+t)/6,49*side,s,lift+6),6,Torso);
                }
            }
            void CandyRow(int s,float lift,Color shell)
            {
                Band(Strap,s,lift);
                for(int i=-3;i<=3;i++)
                {
                    float x=i*29*s,y=1048+i*50;
                    Vector3 P(float u)=>Chest(x+u*s,y-u*.58f,lift+25);
                    Line(shell,t=>P(-32+57*t),21,Torso);
                    Line(Hardware,t=>P(26+10*t),23,Torso);
                    Line(Edge,t=>P(-12+11*t)+V(0,0,5),22,Torso);
                }
            }
            void Kit1()=>CandyRow(1,6,CherryRed);
            void Kit2()
            {
                Ribbon(Strap,875,65);
                Ribbon(Edge,925,7,14);
                Ribbon(Edge,825,7,14);
                foreach(int s in Sides)
                for(int i=0;i<6;i++)
                {
                    float a=s*(.41f+i*.232f);
                    Vector3 P(float y)
                    {
                        var r=SizeAt(y);
                        return V((r.x+24)*Sin(a),y,(r.y+24)*Cos(a));
                    }
                    Line(CherryRed,t=>P(840+65*t),21,Torso);
                    Line(Hardware,t=>P(908+10*t),23,Torso);
                }
                SoftBlock(Hardware,Chest(0,875,25),58,49,18,Torso);
                SoftBlock(Strap,Chest(0,875,41),40,32,9,Torso);
                TinyStar(Chest(0,875,52),25,Hardware,Torso);
            }
            void Kit3()
            {
                Band(Strap,-1,5);
                foreach(int i in new[]{-3,-2,2,3})
                {
                    Vector3 P(float u)=>Chest(-29*i-u,1048+i*50-u*.58f,30);
                    Line(Glow,t=>P(-32+57*t),21,Torso);
                    Line(Hardware,t=>P(26+10*t),23,Torso);
                    Line(Edge,t=>P(-12+11*t)+V(0,0,5),22,Torso);
                }
                CandyRow(1,22,CherryRed);
            }
            void Pocket(float x,float y,Color c,Color latch)
            {
                SoftBlock(c,Chest(x,y,36),51,74,39,Torso);
                SoftBlock(Strap,Chest(x,y+34,66),52,29,16,Torso);
                SoftBlock(latch,Chest(x,y+13,84),13,20,8,Torso);
            }
            void Kit4()
            {
                Panel(Strap,875,1170,-183,183,-152,152,8);
                Straps(Strap);
                Ribbon(Strap,910,49);
                for(int i=-1;i<=1;i++) Pocket(i*110,984,Edge,Glow);
                Seam(Glow,-68,1120,68,1120,10,18);
            }
            void Kit5()
            {
                Ribbon(OliveWeb,864,43);
                foreach(int s in Sides)
                {
                    Panel(OliveWeb,860,1270,s*97-34,s*97+34,s*138-34,s*138+34,6);
                    SoftBlock(Hardware,Chest(s*126,1154,25),41,30,16,Torso);
                    Pocket(114*s,916,OliveWeb,Hardware);
                }
                Seam(Strap,-120,1084,120,1084,22,12);
                SoftBlock(Edge,Chest(0,1084,36),42,32,17,Torso);
            }
            void Kit6()
            {
                Band(Edge,-1,6);
                SoftBlock(Strap,Chest(-43,1090,35),75,112,46,Torso);
                SoftBlock(Glow,Chest(-43,1136,82),51,23,11,Torso);
                Line(Strap,t=>V(-90,1180+155*t,196),13,Torso);
                Dot(CherryRed,V(-90,1335,196),15,Torso);
                foreach(int i in new[]{0,1,2})
                    Seam(Edge,-86,1030+i*23,0,1030+i*23,7,86);
            }
            void Kit7()
            {
                Band(CherryRed,1,7);
                SoftBlock(Milk,Chest(-42,997,47),122,95,52,Torso);
                SoftBlock(CherryRed,Chest(-42,997,99),56,18,7,Torso);
                SoftBlock(CherryRed,Chest(-42,997,99),18,56,7,Torso);
            }
            void Kit8()
            {
                Collar(Strap,51);
                for(int i=0;i<3;i++)
                {
                    float w=73+41*i;
                    Panel(i==1?Strap:Edge,1000+i*76,1083+i*76,-w,w,-w-35,w+35,14+i*6);
                }
                foreach(int s in Sides) Seam(Glow,0,1103,94*s,1137,10,34);
            }
            void Kit9()
            {
                foreach(int s in Sides)
                {
                    for(int i=0;i<=14;i++)
                        Dot(Edge,Chest(s*(156-10*i),1270-i*16),12,Torso);
                    float y=959+s*27;
                    SoftBlock(Ice,Chest(33*s,y,22),38,62,14,Torso);
                    Dot(Strap,Chest(33*s,y+37,36),10,Torso);
                    TinyStar(Chest(33*s,y-12,38),23,Strap,Torso);
                }
            }
            void Kit10()
            {
                Band(OliveWeb,1,7);
                for(int i=-1;i<=1;i++) Pocket(94*i,1047+i*134,OliveWeb,Hardware);
            }

            void Kit11()
            {
                Temples(Strap,36);
                SoftBlock(Strap,V(0,41,196),180,64,43);
                for(int i=-1;i<=1;i++)
                {
                    var p=V(i*112,41,254);
                    Oval(Edge,p,54,54,43);
                    Oval(Glow,p+V(0,0,32),42,42,20);
                    Dot(Milk,p+V(11,11,50),10);
                }
            }
            void Kit12()
            {
                foreach(int s in Sides)
                    Line(Strap,t=>V(s*(140+78*Sin(t*PI*.54f)),-65+29*t,166-215*t),17);
                Oval(Strap,V(0,-83,154),173,107,83);
                Oval(Milk,V(0,-69,199),118,69,46);
                foreach(int s in Sides)
                {
                    Oval(Strap,V(s*55,-55,237),37,18,17,17*s);
                    for(int i=0;i<2;i++)
                        Oval(Milk,V(s*(16+i*33),-132,212-i*5),14,28-i*5,17);
                }
            }
            void Kit13()
            {
                Oval(OliveWeb,V(0,121,-9),245,157,249);
                Oval(Strap,V(0,69,132),237,38,157);
                SoftBlock(Edge,V(0,142,222),54,46,20);
                TinyStar(V(0,142,247),30,Hardware,1);
                foreach(int s in Sides) Oval(OliveWeb,V(216*s,20,-22),37,102,99);
            }
            void Kit14()
            {
                Disc(CherryRed,V(0,36,0),237,41);
                foreach(int s in Sides)
                    Line(Strap,t=>V(230+100*t,45+s*100*t,-54-184*t),32,1,20);
                Dot(CherryRed,V(222,41,-51),52);
                foreach(int s in Sides) SeamHead(s);
            }
            void SeamHead(int s)=>Line(Milk,t=>V(75*s+42*t,11+50*t,228-18*s*t),10);
            void Kit15()
            {
                Line(Strap,t=>V(237*Cos(PI*t),235*Sin(PI*t),0),21);
                foreach(int s in Sides)
                {
                    Oval(Strap,V(s*221,-12,0),49,98,92);
                    Oval(Edge,V(s*256,-12,0),27,80,74);
                    Oval(Glow,V(s*278,-12,0),9,42,38);
                }
                Line(Strap,t=>V(240*Cos(t*1.25f),-51-56*t,256*Sin(t*1.25f)),13);
                SoftBlock(Edge,V(74,-107,240),47,28,24);
                Dot(Glow,V(33,-107,252),12);
            }
            void Kit16()
            {
                Oval(Hardware,V(0,13,-23),251,262,241);
                MaskSlits(Strap,Glow,13);
                foreach(int s in Sides)
                {
                    Oval(Edge,V(118*s,-96,194),54,54,48);
                    Oval(Hardware,V(118*s,-96,230),41,41,21);
                    Dot(Strap,V(118*s,-96,245),25);
                }
            }
            void Kit17()
            {
                Oval(Strap,V(0,105,0),251,162,244);
                SoftBlock(Edge,V(0,-3,181),223,124,74);
                SoftBlock(C(0x37499b),V(0,-3,206),212,113,62);
                foreach(int s in Sides) Dot(Hardware,V(212*s,49,117),36);
                Line(Ice,t=>V(-127+89*t,6+75*t,264),10);
                Line(Glow,t=>V(-83+56*t,11+46*t,268),5);
            }
            void Kit18()
            {
                Straps(OliveWeb);
                SoftBlock(OliveWeb,V(0,1090,-204),171,191,91,Torso);
                SoftBlock(Strap,V(0,1016,-292),130,85,42,Torso);
                SoftBlock(OliveWeb,V(0,1056,-325),129,38,22,Torso);
                foreach(int s in Sides) SoftBlock(Hardware,V(s*76,1029,-347),15,26,9,Torso);
                SoftBlock(Edge,V(0,1233,-266),187,58,64,Torso);
            }
            void Kit19()
            {
                Straps(Edge);
                SoftBlock(Strap,V(0,1085,-212),156,155,54,Torso);
                foreach(int s in Sides)
                {
                    var p=V(s*114,1080,-270);
                    Oval(Milk,p,83,178,82,0,Torso);
                    Disc(CherryRed,p,87,53,Torso);
                    Disc(Edge,p-V(0,145,0),68,35,Torso);
                    Oval(Glow,p-V(0,189,0),50,43,50,0,Torso);
                }
            }
            void Kit20()
            {
                Straps(Strap);
                SoftBlock(Edge,V(0,1080,-182),150,145,47,Torso);
                Oval(Hardware,V(0,1067,-268),117,223,111,0,Torso);
                Disc(Strap,V(0,1284,-268),49,30,Torso);
                foreach(int s in Sides) Disc(Strap,V(0,1067+s*88,-268),112,22,Torso);
                Line(CherryRed,t=>V(197*Sin(PI*t),1309+40*Sin(PI*t)-206*t*t,-268+477*t),16,Torso);
            }
        }
    }
}
#endif
