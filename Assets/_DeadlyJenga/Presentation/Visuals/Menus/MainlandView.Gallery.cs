using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed partial class MainlandView
    {
        sealed class Gallery
        {
            readonly List<Vector3> points;
            readonly List<int> faces;
            readonly List<Color32> colors;
            readonly Color32 brass=new Color32(249,181,64,255), cream=new Color32(255,222,158,255);
            readonly Color32 ink=new Color32(22,43,64,255), green=new Color32(20,127,109,255);
            readonly Color32 pink=new Color32(211,43,85,255), coral=new Color32(255,128,137,255);
            readonly Color32 blue=new Color32(51,105,173,255), mint=new Color32(78,218,193,255);
            readonly Color32 dark=new Color32(78,38,49,255), glow=new Color32(255,246,175,255);

            public Gallery(List<Vector3> v,List<int> f,List<Color32> c)
            {
                points=v;
                faces=f;
                colors=c;
            }

            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color32 color)
            {
                int i=points.Count;
                points.Add(a);points.Add(b);points.Add(c);points.Add(d);
                for(int k=0;k<4;k++)colors.Add(color);
                faces.Add(i);faces.Add(i+1);faces.Add(i+2);
                faces.Add(i);faces.Add(i+2);faces.Add(i+3);
            }

            static Vector3 Ray(float a)=>new Vector3(Mathf.Sin(a),Mathf.Cos(a),0);

            void Beam(Vector3 a,Vector3 b,float width,float depth,Color32 color)
            {
                var n=Vector3.Cross(b-a,Vector3.forward).normalized*(width*.5f);
                var z=Vector3.forward*depth;
                Quad(a-n,a+n,b+n,b-n,color);
                Quad(a+n,a+n+z,b+n+z,b+n,color);
                Quad(a-n,b-n,b-n+z,a-n+z,color);
                Quad(a-n,a-n+z,a+n+z,a+n,color);
                Quad(b+n,b+n+z,b-n+z,b-n,color);
            }

            void Plaque(Vector3 center,float w,float h,float depth,Color32 color)
            {
                var x=Vector3.right*(w*.5f);
                Beam(center-x,center+x,h,depth,color);
            }

            void Disc(Vector3 center,float radius,Color32 color,int sides=36)
            {
                int j=points.Count;
                for(int i=0;i<sides;i++)
                {
                    points.Add(center+Ray(2*Mathf.PI*i/sides)*radius);
                    colors.Add(color);
                    if(i>1){faces.Add(j);faces.Add(j+i-1);faces.Add(j+i);}
                }
            }

            void Clock(Vector3 center,float radius)
            {
                var front=Vector3.back*.009f;
                Disc(center,radius,brass);
                Disc(center+front,radius*.94f,ink);
                Disc(center+2*front,radius*.83f,cream);
                for(int i=0;i<12;i++)
                {
                    var r=Ray(i*Mathf.PI/6)*radius;
                    Beam(center+3*front+r*.64f,center+3*front+r*.79f,radius*.057f,.008f,dark);
                }
                Beam(center+4*front,center+4*front+Ray(-1.07f)*radius*.49f,radius*.074f,.012f,ink);
                Beam(center+5*front,center+5*front+Ray(.94f)*radius*.68f,radius*.052f,.012f,ink);
                Disc(center+6*front,.09f*radius,pink,12);
            }

            void Seal(Vector3 center,Pendant kind,int number)
            {
                var front=Vector3.back*.012f;
                Color32 body=kind switch {
                    Pendant.Petals=>green,Pendant.Lantern=>pink,Pendant.Prism=>dark,
                    Pendant.Wings=>blue,Pendant.Drops=>blue,_=>ink};
                Plaque(center,2.86f,2.52f,.16f,brass);
                Plaque(center+front,2.76f,2.42f,.018f,body);
                for(int i=0;i<2;i++)
                {
                    float side=i==0?1:-1;
                    for(int j=0;j<8;j++)
                    {
                        float y=(j-3.5f)*.272f;
                        Beam(center+2*front+new Vector3(side*.58f,y*.52f,0),
                            center+2*front+new Vector3(side*1.3f,y,0),.032f,.014f,brass);
                    }
                }
                center+=front*3;
                Disc(center,1.1f,brass);
                center+=front;
                Disc(center,1.04f,ink);
                center+=front;
                switch(kind)
                {
                    case Pendant.Globe:
                        Clock(center,.99f);
                        break;
                    case Pendant.Petals:
                        for(int i=-3;i<=3;i++)
                        {
                            var axis=Ray(i*.43f);
                            var across=new Vector3(axis.y,-axis.x)*.23f;
                            var root=center+Vector3.down*.34f+front*(4-Mathf.Abs(i));
                            float r=1.04f-.095f*Mathf.Abs(i);
                            Quad(root,root+axis*r*.48f-across,root+axis*r,root+axis*r*.48f+across,
                                i%2==0?coral:pink);
                        }
                        Disc(center+Vector3.down*.31f+front*6,.19f,brass);
                        break;
                    case Pendant.Wings when number==126:
                        Disc(center+Vector3.up*.22f,.59f,coral);
                        Disc(center+front+Vector3.up*.22f,.46f,cream);
                        Disc(center+2*front+Vector3.up*.22f,.32f,pink);
                        for(int i=-1;i<=1;i+=2)
                            Beam(center+new Vector3(i*.32f,-.22f,0),center+new Vector3(i*.14f,-.61f,0),.052f,.027f,brass);
                        Plaque(center+new Vector3(0,-.68f,-.03f),.39f,.23f,.045f,brass);
                        break;
                    case Pendant.Wings:
                        for(int i=-1;i<=1;i+=2)
                        {
                            for(int j=0;j<4;j++)
                            {
                                var root=center+new Vector3(i*.14f,-.25f+j*.127f,0);
                                Beam(root,root+new Vector3(i*(.39f+j*.105f),.22f,0),.105f,.017f,j==3?brass:cream);
                            }
                        }
                        Disc(center+front,.32f,pink);
                        Disc(center+2*front,.24f,brass);
                        for(int j=0;j<3;j++)
                            Beam(center+front*3,center+front*3+Ray(j*2.0944f)*.56f,.096f,.03f,cream);
                        Disc(center+4*front,.11f,ink);
                        break;
                    case Pendant.Prism:
                        for(int i=-2;i<=2;i++)
                        {
                            var root=center+Vector3.down*.55f+Vector3.right*(i*.16f);
                            var axis=Ray(i*.31f)*(1.34f-.23f*Mathf.Abs(i));
                            var side=Vector3.right*.18f;
                            Quad(root,root+axis*.72f-side,root+axis,root+axis*.72f+side,i%2==0?blue:green);
                            Quad(root+front,root+axis*.72f-side+front,root+axis+front,root+axis*.7f+front,mint);
                        }
                        break;
                    case Pendant.Lantern:
                        Disc(center+Vector3.left*.21f,.49f,pink);
                        Disc(center+front+Vector3.right*.21f,.49f,pink);
                        Beam(center+2*front+Vector3.up*.32f,center+2*front+new Vector3(.08f,.72f),.075f,.014f,brass);
                        Quad(center+3*front+new Vector3(.05f,.55f),center+3*front+new Vector3(.24f,.8f),
                            center+3*front+new Vector3(.56f,.77f),center+3*front+new Vector3(.33f,.56f),mint);
                        Disc(center+3*front+new Vector3(-.36f,.21f),.095f,cream);
                        break;
                    case Pendant.Drops:
                        for(int i=0;i<3;i++)
                        {
                            var p=center+front*i+Vector3.down*(i*.22f);
                            for(int j=-8;j<8;j++)
                            {
                                Vector3 Wave(float x)=>p+new Vector3(x*.093f,.12f*Mathf.Sin(x*.68f),0);
                                Beam(Wave(j),Wave(j+1),.085f,.01f,i==1?blue:mint);
                            }
                        }
                        Disc(center+Vector3.up*.47f,.245f,brass);
                        break;
                    default:
                        for(int i=0;i<8;i++)
                        {
                            var ray=Ray(i*.785398f);
                            var edge=new Vector3(ray.y,-ray.x)*.16f;
                            Quad(center,center+ray*.29f-edge,center+ray*(i%2==0?.89f:.59f),center+ray*.29f+edge,
                                i%2==0?brass:cream);
                        }
                        Disc(center+front,.21f,pink);
                        break;
                }
            }

            void Arcade(float floor,float z,Pendant kind)
            {
                bool stepped=kind==Pendant.Flutes || kind==Pendant.Prism;
                Color32 rail=kind switch {Pendant.Petals=>green,Pendant.Wings=>blue,
                    Pendant.Drops=>green,Pendant.Lantern=>pink,Pendant.Flutes=>dark,_=>ink};
                int count=stepped?8:24;
                Vector3 Arch(int i)
                {
                    float u=(float)i/count;
                    float x=-2.3f*Mathf.Cos(Mathf.PI*u);
                    float y=3.04f+1.24f*Mathf.Sin(Mathf.PI*u);
                    if(stepped)y=4.27f-.29f*Mathf.Abs(i-count/2);
                    if(kind==Pendant.Wings)y=4.24f-.32f*Mathf.Abs(x);
                    return new Vector3(x,floor+y,z);
                }
                for(int i=0;i<count;i++)
                {
                    var a=Arch(i);var b=Arch(i+1);
                    var top=new Vector3(0,floor+4.585f,z+.02f);
                    Quad(a+Vector3.forward*.02f,b+Vector3.forward*.02f,
                         top+Vector3.right*b.x,top+Vector3.right*a.x,rail);
                    Beam(a,b,.134f,.23f,brass);
                    Beam(a+Vector3.up*.119f+Vector3.back*.01f,b+Vector3.up*.119f+Vector3.back*.01f,.07f,.18f,cream);
                    if(i%2==1 && kind==Pendant.Lantern)
                        Disc(a+Vector3.back*.02f,.05f,glow,10);
                }
                for(int i=-1;i<=1;i+=2)
                {
                    var end=new Vector3(2.3f*i,floor+3.06f,z-.015f);
                    Plaque(end+Vector3.up*.76f,.23f,1.54f,.29f,rail);
                    Plaque(end+Vector3.back*.022f,.37f,.115f,.33f,brass);
                    Plaque(end+Vector3.up*.17f+Vector3.back*.023f,.29f,.064f,.32f,cream);
                    Disc(end+Vector3.up*.37f+Vector3.back*.024f,.085f,brass,12);
                    Plaque(end+new Vector3(0,1.34f,-.06f),.54f,.29f,.49f,brass);
                    Plaque(end+new Vector3(0,1.45f,-.11f),.71f,.195f,.62f,rail);
                }
            }

            public void Build(int number,int level,bool stairs)
            {
                var kind=Fixture(number);
                float floor=4.8f*level;
                if(stairs)
                {
                    // The stair rises left to right. Keep the ornament in the wall recess.
                    var center=new Vector3(-2.38f,floor+3.12f,9.445f);
                    if(kind==Pendant.Globe)
                    {
                        center+=new Vector3(-1.38f,.25f,0);
                        for(int i=-4;i<=4;i++)
                        {
                            float w=1.47f-.095f*Mathf.Abs(i);
                            Plaque(center+new Vector3(0,i*.185f,0),2*w,.068f,.03f,i%2==0?brass:green);
                        }
                        Clock(center+Vector3.back*.018f,.91f);
                    }
                    else
                    {
                        center+=new Vector3(-1.17f,.2f,0);
                        for(int j=0;j<19;j++)
                        {
                            float x=(j-9)*.18f;
                            float h=2.36f-.15f*Mathf.Abs(j-9);
                            var p=center+new Vector3(x,0,0);
                            Plaque(p,.165f,h,.032f,j%2==0?dark:ink);
                            Plaque(p+Vector3.back*.012f,.045f,h-.06f,.012f,brass);
                        }
                        Disc(center+Vector3.back*.035f,.87f,brass);
                        Disc(center+Vector3.back*.041f,.79f,dark);
                        for(int j=0;j<12;j++)
                            Beam(center+Vector3.back*.055f,center+Vector3.back*.055f+Ray(j*Mathf.PI/6)*.68f,.053f,.014f,cream);
                        Disc(center+Vector3.back*.073f,.31f,brass);
                    }
                }
                else Seal(new Vector3(0,floor+2.83f,7.11f),kind,number);
                if(kind==Pendant.Petals)
                {
                    // Botanical lattice on two brass ceiling rails.
                    for(int j=-8;j<=8;j++)
                    {
                        float x=j*.31f;
                        float drop=.34f+.62f*Mathf.Pow(x/2.48f,2);
                        var p=new Vector3(x,floor+4.51f,4.28f);
                        Beam(p,p-Vector3.up*drop,.035f,.055f,brass);
                        p-=Vector3.up*drop;
                        for(int k=-1;k<=1;k+=2)
                        {
                            var tip=p+new Vector3(k*.153f,.176f,.01f);
                            Quad(p,tip-Vector3.right*.11f,tip+Vector3.up*.075f,tip+Vector3.right*.07f,k<0?green:mint);
                        }
                        Disc(p+Vector3.back*.021f,.098f,j%2==0?pink:coral);
                        Disc(p+Vector3.back*.033f,.038f,cream,10);
                    }
                    Plaque(new Vector3(0,floor+4.46f,4.22f),5.56f,.2f,.38f,green);
                    Plaque(new Vector3(0,floor+4.32f,4.19f),5.61f,.08f,.43f,brass);
                }
                else if(kind==Pendant.Lantern)
                {
                    for(int j=-7;j<=7;j++)
                    {
                        var p=new Vector3(j*.358f,floor+3.83f,4.49f);
                        var cloth=j%2==0?cream:pink;
                        Plaque(p,.357f,.59f,.52f,cloth);
                        Disc(p+Vector3.down*.292f+Vector3.back*.009f,.178f,cloth,22);
                    }
                    Plaque(new Vector3(0,floor+4.16f,4.445f),5.46f,.13f,.63f,brass);
                    Plaque(new Vector3(0,floor+4.39f,4.53f),5.26f,.38f,.49f,dark);
                }
                else
                {
                    Arcade(floor,stairs?4.95f:4.33f,kind);
                    if(kind==Pendant.Globe || kind==Pendant.Wings)
                    {
                        float end=stairs?4.95f:4.33f;
                        for(int side=-1;side<=1;side+=2)
                        {
                            float x=2.3f*side;
                            Plaque(new Vector3(x,floor+4.36f,-2.69f),.29f,.4f,end+2.9f,ink);
                            Plaque(new Vector3(x,floor+4.13f,-2.7f),.33f,.065f,end+2.91f,brass);
                            for(int k=0;k<9;k++)
                                Plaque(new Vector3(x,floor+4.08f,-2.56f+.74f*k),.115f,.041f,.46f,glow);
                        }
                    }
                }
            }
        }
    }
}
