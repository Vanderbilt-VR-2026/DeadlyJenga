#if UNITY_EDITOR
using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] MoreHairNames =
        {
            "French Crop", "Slick Back", "High Top", "Messy Fringe", "Faux Hawk",
            "Surfer Flow", "Curly Taper", "Top Knot", "Mullet", "360 Waves",
            "Ivy League", "Short Twists", "Viking Braid", "Rockabilly", "Flame Spikes",
            "Pixie Cut", "Twin Puffs", "Waterfall", "Crown Braid", "Bantu Knots",
            "Asym Bob", "Side Pony", "Hime Cut", "Low Chignon", "Victory Rolls",
            "Triple Buns", "Bubble Braids", "Sweetheart", "Crimped Waves", "Fountain Pony",
        };
    }

    internal static partial class CandyHairMeshes
    {
        // Dimensions here are millimetres. Each study is cached by the existing hair preview.
        static Vector3 Mm(float x,float y,float z) => V(x,y,z)*.001f;

        static void MoreHair(Shape h,Shape ties,string name)
        {
            switch(name)
            {
                case "French Crop": French(h); break;
                case "Slick Back": Slick(h); break;
                case "High Top": FlatTop(h); break;
                case "Messy Fringe": Fringe(h); break;
                case "Faux Hawk": Hawk(h); break;
                case "Surfer Flow": Surfer(h); break;
                case "Curly Taper": Taper(h); break;
                case "Top Knot": Knot(h,ties); break;
                case "Mullet": Mullet(h); break;
                case "360 Waves": Waves(h); break;
                case "Ivy League": Ivy(h); break;
                case "Short Twists": Twists(h); break;
                case "Viking Braid": Viking(h,ties); break;
                case "Rockabilly": Rock(h); break;
                case "Flame Spikes": Flame(h); break;
                case "Pixie Cut": Pixie(h); break;
                case "Twin Puffs": TwinPuffs(h); break;
                case "Waterfall": Waterfall(h); break;
                case "Crown Braid": Crown(h); break;
                case "Bantu Knots": Knots(h); break;
                case "Asym Bob": LongCut(h,0); break;
                case "Side Pony": SidePony(h,ties); break;
                case "Hime Cut": LongCut(h,1); break;
                case "Low Chignon": Chignon(h); break;
                case "Victory Rolls": Rolls(h); break;
                case "Triple Buns": Triple(h); break;
                case "Bubble Braids": BubbleBraids(h,ties); break;
                case "Sweetheart": Heart(h); break;
                case "Crimped Waves": LongCut(h,2); break;
                case "Fountain Pony": Fountain(h,ties); break;
                default: throw new ArgumentException(name);
            }
        }

        // Follow a curved lock with a continuous cross section, including near-vertical tips.
        static void Strand(Shape h, Func<float,Vector3> path, float width, float depth,
            float taper=.35f,int rows=28, bool lateral=false)
        {
            h.Scalp((angle,t)=>
            {
                float u=.5f-.5f*Cos(t*PI);
                var axis=(path(Min(1,u+.001f))-path(Max(0,u-.001f))).normalized;
                var normal=Vector3.ProjectOnPlane(lateral ? Vector3.forward : Vector3.right,axis).normalized;
                var cross=Vector3.Cross(normal,axis);
                float r=Sin(PI*t)*(1+taper*(1-2*u));
                return path(u)+.001f*r*(width*Cos(angle)*normal+depth*Sin(angle)*cross);
            },rows,16,false);
        }

        static void ShortBase(Shape h,float edge=1.09f)
        {
            h.Scalp((a,t)=>
            {
                float f=Cos(a);
                float hairline=Lerp(1.39f,edge,SmoothStep(0,1,Max(0,f)))+.44f*Max(0,-f);
                float radius=.231f+.009f*(1-t);
                return HeadSurface(a,t*hairline,radius,.244f);
            });
        }

        static void French(Shape h)
        {
            h.Scalp((a,t)=>
            {
                float f=Cos(a);
                float brow=SmoothStep(0,1,InverseLerp(.38f,.86f,f));
                float edge=1.45f+.31f*Max(0,-f)-brow*(.284f+.033f*Cos(14*a));
                float comb=.018f*Flow(15*a+.54f*t,t);
                var p=HeadSurface(a,edge*t,.235f+comb,.267f+comb);
                p.z+=.033f*brow*Sin(t*PI*.81f);
                return p;
            });
        }

        static void Slick(Shape h)
        {
            ShortBase(h);
            for(int i=-3;i<=3;i++)
            {
                float x=i/3f;
                Strand(h,t=>
                {
                    float arc=Lerp(1.09f,-1.88f,t);
                    float side=x*(.777f-.28f*t);
                    return Mm(245*Sin(side),10+277*Cos(arc)*Cos(side),
                        -15+225*Sin(arc)*Cos(side)-64*t);
                },48,35,.16f);
            }
        }

        static void FlatTop(Shape h)
        {
            ShortBase(h);
            h.Scalp((a,t)=>
            {
                float u=.5f-.5f*Cos(PI*t);
                float r=Pow(Max(0,Sin(PI*t)),.32f)*(1.04f-.12f*u);
                float square=Pow(Pow(Abs(Sin(a)),4)+Pow(Abs(Cos(a)),4),-.21f);
                float ripple=.004f*Sin(12*a+u)*r;
                return V((.215f+ripple)*r*Sin(a)*square,.366f-.276f*u,
                    (.209f+ripple)*r*Cos(a)*square-.022f);
            },32,72,false);
        }

        static void Fringe(Shape h)
        {
            ShortBase(h);
            for(int i=-3;i<=3;i++)
            {
                float x=i/3f;
                float reach=88+34*Cos(i*4.3f);
                Strand(h,t=>Mm(157*x+34*Sin(PI*t+2*x),205-146*t+reach*Sin(PI*t)-46*x*x,
                    -76+325*t+45*Sin(PI*t)-99*x*x),58,54,.08f);
            }
        }

        static void Hawk(Shape h)
        {
            ShortBase(h,1.18f);
            for(int i=0;i<6;i++)
            {
                float a=1.02f-i*.454f;
                Strand(h,t=>
                {
                    float radius=162+167*t+49*t*Cos(a-.38f);
                    return Mm(14*Sin(PI*t),radius*Cos(a-.35f*t*t),radius*Sin(a-.35f*t*t)-20);
                },81,82,.78f);
            }
        }

        static void Surfer(Shape h)
        {
            Gather(h,-.15f);
            for(int s=-1;s<=1;s+=2)
                for(int i=0;i<3;i++)
                {
                    float a=1.18f+i*.62f;
                    h.Sweep(Mm(s*102,161,22),Mm(s*301*Sin(a),215,208*Cos(a)),
                        Mm(s*203*Sin(a),-84,217*Cos(a)-70),Mm(s*288*Sin(a),-99,258*Cos(a)-144),
                        .043f,.088f,.006f,.056f);
                }
            h.Sweep(Mm(159,117,83),Mm(67,309,221),Mm(-195,201,246),Mm(-237,36,25),
                .044f,.092f,.005f,.072f);
            h.Sweep(Mm(149,143,72),Mm(14,278,173),Mm(-53,100,273),Mm(-197,73,153),
                .04f,.052f,.004f,.041f);
        }

        static void Taper(Shape h)
        {
            ShortBase(h,1.04f);
            for(int i=0;i<34;i++)
            {
                float y=Lerp(.99f,.46f,i/33f),a=i*2.399963f;
                float r=Sqrt(1-y*y);
                var p=Mm(223*r*Sin(a),236*y+12,220*r*Cos(a)-15);
                Coil(h,p,Mm(60,58,60)*(.94f+.11f*Sin(i*3.7f)),.055f);
            }
        }

        static void Knot(Shape h,Shape ties)
        {
            Gather(h,0,.009f,13);
            Coil(h,Mm(0,208,-142),Mm(77,62,73));
            ties.Band(Mm(0,250,-141),Vector3.up,.068f);
            Coil(h,Mm(0,301,-145),Mm(96,57,85),.07f);
            h.Sweep(Mm(0,276,-164),Mm(45,293,-235),Mm(100,279,-267),
                Mm(117,235,-273),.04f,.034f,.004f,.022f);
        }

        // Turn the hem back inside so the underside reads from every angle.
        static void Lined(Shape h,Func<float,float,Vector3> surface,int rows,int columns)
        {
            int rings=2*rows+1;
            h.Scalp((a,t)=>
            {
                float step=t*rings;
                float u=Clamp01(Min(step,rings-step)/rows);
                var p=surface(a,u);
                if(step>rows+.5f)
                {
                    p.x*=.89f;
                    p.z*=.89f;
                    p.y-=.013f*u;
                }
                return p;
            },rings,columns,false);
        }
        static void Mullet(Shape h)
        {
            Lined(h,(a,t)=>
            {
                float f=Cos(a);
                float rear=SmoothStep(0,1,InverseLerp(.05f,-.55f,f));
                float ridge=Flow(12*a+Sin(7*t)*.5f,t)*.017f;
                float edge=1.23f-.18f*f+.24f*rear;
                var p=HeadSurface(a,edge*t,.241f+ridge,.268f+ridge);
                float skirt=rear*Pow(t,3.8f);
                p.y-=skirt*(.343f+.034f*Cos(10*a));
                p.z-=skirt*.089f;
                p.x+=skirt*.07f*Sin(a);
                return p;
            },34,80);
            for(int i=-1;i<=1;i++)
            {
                float x=i*78;
                Strand(h,t=>Mm(x+27*t,198+95*Sin(PI*t)-82*t,-11+220*t),61,51);
            }
        }

        static void Waves(Shape h)
        {
            h.Scalp((a,t)=>
            {
                float f=Cos(a);
                float phi=t*(1.54f-.45f*Max(0,f)+.37f*Max(0,-f));
                float band=Pow(.5f+.5f*Cos(25*phi+Sin(a*3)*.57f),2);
                float ripple=.012f*band*Sin(PI*t);
                return HeadSurface(a,phi,.234f+ripple,.239f+ripple);
            },60,64);
        }

        static void Ivy(Shape h)
        {
            h.Scalp((a,t)=>
            {
                float f=Cos(a), side=Sin(a);
                float edge=1.37f-.31f*Max(f,0)+.56f*Max(-f,0)+.12f*side*f;
                float part=Exp(-90*Pow(side+.45f,2));
                float comb=.011f*Flow(12*a+t*1.7f,t);
                var p=HeadSurface(a,t*edge,.237f+comb,.245f+comb);
                float lift=Sin(PI*t)*Max(0,f)*(1-part);
                p.y+=.092f*lift;
                p.x+=.048f*lift;
                return p;
            });
        }

        static void Twists(Shape h)
        {
            ShortBase(h);
            for(int i=0;i<23;i++)
            {
                float a=2.399963f*i,y=Lerp(.97f,.51f,i/22f);
                float r=Sqrt(1-y*y);
                float length=113+23*Sin(i*3.7f);
                Strand(h,t=>Mm((194+length*t)*r*Sin(a+.29f*t),
                    (192+length*t)*y+43*Sin(PI*t)-62*t*t,(198+length*t)*r*Cos(a+.29f*t)-11),
                    33,32,.04f,18);
            }
        }

        static void Viking(Shape h,Shape ties)
        {
            ShortBase(h);
            for(int i=-1;i<=1;i++)
            {
                float x=i*61;
                Strand(h,t=>Mm(x,260*Cos(1.06f-2.72f*t)+16,249*Sin(1.06f-2.72f*t)-12),
                    48,43,.1f);
            }
            for(int i=0;i<3;i++)
            {
                float phase=i*2*PI/3;
                h.Lock(t=>Mm((38-21*t)*Cos(phase+26*t),23-452*t,-274-55*t+(35-18*t)*Sin(phase+26*t)),
                    t=>.045f-.025f*t,1,0,54);
            }
            ties.Band(Mm(0,-418,-329),Vector3.down,.043f);
            Strand(h,t=>Mm(0,-416-99*t,-329-43*t*t),36,31,.55f);
        }

        static void Rock(Shape h)
        {
            Gather(h,.09f);
            Coil(h,Mm(0,209,93),Mm(185,111,131),.038f);
            h.Lock(t=>
            {
                float a=5.81f*t;
                float r=86-57*t;
                return Mm(-36+r*Cos(a),149+r*Sin(a),166+64*t);
            },t=>.046f-.042f*t,1,0,40);
        }

        static void Flame(Shape h)
        {
            ShortBase(h);
            for(int i=0;i<12;i++)
            {
                float a=i*2*PI/12;
                float y=196+49*Cos(3*a);
                Strand(h,t=>Mm((123+172*t*t)*Sin(a-.27f*t),
                    111+y*t,(124+106*t)*Cos(a-.27f*t)-130*t*t),71,69,.74f);
            }
            Strand(h,t=>Mm(92*t*t,149+301*t,-163*t*t),127,118,.55f);
        }

        static void Pixie(Shape h)
        {
            Gather(h,.14f,.009f,13);
            for(int s=-1;s<=1;s+=2)
                h.Sweep(Mm(s*154,103,97),Mm(s*236,74,95),Mm(s*215,12,106),Mm(s*203,-47,93),
                    .048f,.031f,.003f,.021f);
            for(int i=0;i<4;i++)
            {
                float x=i*44;
                h.Sweep(Mm(-156+x,131,68),Mm(-127+x,202,167),Mm(-70+x,144,237),
                    Mm(-42+x,71+11*i,222-13*i),.035f,.047f,.003f,.034f);
            }
        }

        static void TwinPuffs(Shape h)
        {
            Gather(h,.08f);
            for(int s=-1;s<=1;s+=2)
                h.Scalp((a,t)=>
                {
                    var d=Polar(a,PI*t);
                    float r=1+.072f*Cos(8*d.x+3*d.z)*Sin(10*d.y+5*d.z);
                    return Mm(s*239,107,-94)+Vector3.Scale(d,Mm(143,147,147))*r;
                },30,48,false);
        }

        static void Waterfall(Shape h)
        {
            Lined(h,(a,t)=>
            {
                float curtain=SmoothStep(0,1,InverseLerp(.79f,.32f,Cos(a)));
                float phi=Lerp(1.05f,1.56f,curtain)*t;
                float groove=.018f*Flow(10*a+1.2f*Sin(t*7),t);
                var p=HeadSurface(a,phi,.25f+groove,.266f+groove);
                float drop=Pow(t,4)*curtain;
                p.y-=drop*(.491f-.10f*Cos(a)+.034f*Sin(10*a));
                p.x+=drop*(.068f*Sin(a)+.045f*Sin(3*a+7*t));
                p.z-=drop*.135f;
                return p;
            },44,96);
            for(int s=-1;s<=1;s+=2)
                h.Sweep(Mm(14*s,198,117),Mm(238*s,178,239),Mm(271*s,-45,35),Mm(285*s,-376,113),
                    .04f,.058f,.008f,.039f,.025f*s);
        }

        static void Crown(Shape h)
        {
            Gather(h);
            for(int i=0;i<3;i++)
            {
                float phase=i*2*PI/3;
                h.Lock(t=>
                {
                    float a=2*PI*t,p=phase+15*a;
                    float radius=225-45*Cos(a)+16*Cos(p);
                    return Mm(radius*Sin(a),92+67*Cos(a)+16*Sin(p),radius*Cos(a)-8);
                },t=>.028f,1,0,168);
            }
            Coil(h,Mm(0,-39,-222),Mm(132,95,91),.07f);
        }

        static void Knots(Shape h)
        {
            Gather(h,0,.006f,16);
            for(int i=0;i<8;i++)
            {
                float a=(i+.5f)*PI/4;
                var d=Polar(a,1.02f-.26f*Cos(a));
                Coil(h,d*.245f+Mm(0,11,-14),Mm(63,64,63),.076f);
                Coil(h,d*.29f+Mm(0,11,-14),Mm(44,48,44),.042f);
            }
            Coil(h,Mm(0,263,-25),Mm(74,67,68),.085f);
        }

        static void LongCut(Shape h,int cut)
        {
            Lined(h,(a,t)=>
            {
                float x=Sin(a),f=Cos(a);
                float fringe=cut==0 ? 1.13f+.16f*Sin(2*a) : 1.12f;
                float curtain=SmoothStep(0,1,InverseLerp(.82f,.57f,f));
                float phi=Lerp(fringe,1.57f,curtain)*t;
                float ridge=.009f*Flow(11*a+.51f*t,t);
                var p=HeadSurface(a,phi,.247f+ridge,.262f+ridge);
                float d=curtain*Pow(t,3.65f);
                if(cut==0)
                {
                    p.y-=d*(.197f+.133f*x);
                    p.x+=.016f*x*d;
                    p.z+=.039f*d;
                }
                else if(cut==1)
                {
                    float longBack=SmoothStep(0,1,InverseLerp(.14f,-.03f,f));
                    p.y-=d*(.16f+longBack*.30f);
                    p.z-=d*longBack*.094f;
                    p.x+=.024f*x*d;
                }
                else
                {
                    float pleat=Sin(23*d+2*a);
                    p.y-=d*(.386f+.041f*Cos(9*a));
                    p.x+=d*x*.079f+curtain*t*t*.038f*pleat;
                    p.z-=d*(.07f+.036f*pleat);
                }
                return p;
            },56,100);
        }

        static void SidePony(Shape h,Shape ties)
        {
            Gather(h,-.12f);
            var root=Mm(193,144,-97);
            Coil(h,root,Mm(88,79,78));
            ties.Band(root+Mm(44,0,0),Vector3.right,.081f);
            for(int i=-1;i<=1;i++)
            {
                float d=i*51;
                h.Sweep(root+Mm(32,0,0),Mm(442,219+d,-72+d),Mm(266,-200,-63+d),
                    Mm(412,-223+d,24+d),.043f,.075f,.005f,.054f);
            }
        }

        static void Chignon(Shape h)
        {
            Gather(h,.17f,.018f,9);
            Coil(h,Mm(0,-78,-209),Mm(163,108,106),.085f);
            for(int s=-1;s<=1;s+=2)
                h.Lock(t=>Mm(s*(177+57*Sin(t*PI)+14*Sin(t*7)),119-284*t,69+32*Cos(8*t)),
                    t=>.027f-.023f*t,1,0);
        }

        static void Rolls(Shape h)
        {
            Gather(h);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*109;
                Coil(h,Mm(x,209,54),Mm(104,98,128));
                h.Lock(t=>
                {
                    float a=8.8f*t;
                    float r=97-76*t;
                    return Mm(x+s*r*Cos(a),213+r*Sin(a),89+113*t);
                },t=>.041f-.022f*t,1,0,54);
            }
            Coil(h,Mm(0,-92,-208),Mm(157,95,97));
        }

        static void Triple(Shape h)
        {
            Gather(h,0,.014f,12);
            for(int i=0;i<3;i++)
            {
                float a=.20f+.83f*i;
                Coil(h,Mm(0,267*Cos(a),-267*Sin(a)),Mm(121,112,111),.084f);
            }
        }

        static void BubbleBraids(Shape h,Shape ties)
        {
            Gather(h);
            for(int s=-1;s<=1;s+=2)
            {
                Vector3 Path(float u)=>Mm(s*(203+108*u+42*Sin(u*PI)),63-498*u,-89+139*u);
                for(int i=0;i<4;i++)
                {
                    float t=(i+.5f)*.25f;
                    float r=76-i*7;
                    Coil(h,Path(t),Mm(r,83,r),.035f);
                    float knot=i*.25f;
                    ties.Band(Path(knot),Path(knot+.01f)-Path(knot-.01f),.00079f*r);
                }
            }
        }

        static void Heart(Shape h)
        {
            Gather(h,-.08f);
            for(int s=-1;s<=1;s+=2)
                Strand(h,t=>Mm(s*(82*Sin(PI*t)+14*t),159+215*t,-53-39*Sin(PI*t)),92,89,-.57f);
            Coil(h,Mm(0,214,-63),Mm(90,62,61));
        }

        static void Fountain(Shape h,Shape ties)
        {
            Gather(h);
            Coil(h,Mm(0,237,-54),Mm(76,80,78));
            ties.Band(Mm(0,276,-53),Vector3.up,.073f);
            for(int i=0;i<7;i++)
            {
                float a=i*PI*2/7;
                h.Sweep(Mm(17*Sin(a),253,-46+17*Cos(a)),Mm(59*Sin(a),462,-46+59*Cos(a)),
                    Mm(213*Sin(a),439,-46+213*Cos(a)),Mm(196*Sin(a),262,-46+196*Cos(a)),
                    .022f,.056f,.005f,.038f);
            }
        }
    }
}
#endif
