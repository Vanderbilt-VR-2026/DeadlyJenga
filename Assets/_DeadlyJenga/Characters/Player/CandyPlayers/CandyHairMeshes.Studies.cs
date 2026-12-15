#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
        public static readonly string[] HairStudyNames =
        {
            "Space Buns", "Tidal Quiff", "Bubble Pony", "Curtain Cut", "Soft Serve",
            "Jelly Flip", "Cornrows", "Ribbon Bow", "Wolf Cut", "High Puff"
        };

        // Only used on a fresh review rig. No temporary style IDs enter saves or network state.
        public Renderer PreviewHairStudy(CandyPlayerRig rig, string name)
        {
            var (hair, bands) = CandyHairMeshes.Study(name);
            AddHairMesh(rig, name, hair, Tone.Hair);
            var part = pieces[pieces.Count-1].renderer;
            if (bands) AddHairMesh(rig, "hair ties", bands, Tone.Red);
            Primary = new Color(-1,-1,-1);
            RefreshPalette(rig);
            return part;
        }
    }

    internal static partial class CandyHairMeshes
    {
        static readonly Dictionary<string,(Mesh,Mesh)> studies = new();

        internal static (Mesh,Mesh) Study(string name)
        {
            if (studies.TryGetValue(name, out var cached) && cached.Item1) return cached;
            var hair = new Shape();
            var bands = new Shape();
            switch (name)
            {
                case "Space Buns": SpaceBuns(hair); break;
                case "Tidal Quiff": Quiff(hair); break;
                case "Bubble Pony": Bubbles(hair,bands); break;
                case "Curtain Cut": Curtains(hair); break;
                case "Soft Serve": Swirl(hair); break;
                case "Jelly Flip": Flipped(hair); break;
                case "Cornrows": Rows(hair); break;
                case "Ribbon Bow": Bow(hair); break;
                case "Wolf Cut": Wolf(hair); break;
                case "High Puff": Puff(hair,bands); break;
                default: throw new ArgumentException(name);
            }
            return studies[name] = (hair.Mesh(name), bands.HasGeometry ? bands.Mesh(name+" ties") : null);
        }

        // Each cap has a tucked edge and a clear central opening above the glasses.
        static void Gather(Shape h, float part=0, float depth=.012f, int sections=9)
        {
            h.Scalp((a,t) =>
            {
                float front=Cos(a);
                float edge=1.55f-.46f*Max(front,0)+.52f*Max(-front,0);
                edge+=part*Max(front,0)*Sin(2*a);
                float ridge=depth*Flow(sections*a+.7f*Sin(PI*t),t);
                return HeadSurface(a,t*edge,.241f+ridge,.249f+ridge);
            });
        }

        static void Coil(Shape h, Vector3 center, Vector3 radii, float twist=0)
        {
            h.Scalp((a,t) =>
            {
                float phi=PI*t;
                float ridge=1+twist*Sin(phi)*Cos(5*a+3*phi);
                return center+Vector3.Scale(Polar(a,phi),radii)*ridge;
            },20,36,false);
        }

        static void SpaceBuns(Shape h)
        {
            Gather(h,0,.015f,12);
            for(int s=-1;s<=1;s+=2)
            {
                Coil(h,V(s*.168f,.243f,-.103f),V(.114f,.112f,.122f),.067f);
                h.Sweep(V(s*.142f,.137f,.079f),V(s*.224f,.157f,.152f),
                    V(s*.238f,.018f,.083f),V(s*.194f,-.061f,.118f),.036f,.031f,.004f,.023f);
            }
        }

        static void Quiff(Shape h)
        {
            Gather(h,.08f,.004f);
            // Sweep the front back over itself, like a breaking wave.
            h.Sweep(V(-.171f,.112f,.062f),V(-.146f,.265f,.157f),
                V(.044f,.395f,.052f),V(.198f,.274f,-.105f),.044f,.113f,.006f,.132f);
            h.Sweep(V(-.189f,.075f,.071f),V(-.108f,.214f,.257f),
                V(.103f,.225f,.176f),V(.165f,.289f,.004f),.035f,.069f,.006f,.063f);
            h.Sweep(V(.108f,.146f,.054f),V(.159f,.212f,.129f),
                V(.235f,.181f,.046f),V(.204f,.098f,-.161f),.051f,.052f,.006f,.049f);
        }

        static void Bubbles(Shape h,Shape ties)
        {
            Gather(h,.14f);
            Vector3 Chain(float t) => V(.245f*t+.075f*Sin(PI*t),
                .244f-.596f*t,-.207f-.192f*Sin(PI*t*.83f));
            h.Sweep(V(0,.162f,-.125f),V(0,.226f,-.173f),V(0,.268f,-.216f),Chain(.12f),
                .079f,.071f,.051f,.063f);
            for(int i=0;i<4;i++)
            {
                float t=.125f+.25f*i;
                float r=.103f-.01f*i;
                var tangent=(Chain(t+.01f)-Chain(t-.01f)).normalized;
                var rotation=Quaternion.FromToRotation(Vector3.up,tangent);
                float length=Vector3.Distance(Chain(t-.125f),Chain(t+.125f))*.64f;
                h.Scalp((a,u)=>Chain(t)+rotation*Vector3.Scale(Polar(a,u*PI),V(r,length,r)),20,32,false);
                float knot=i*.25f;
                ties.Band(Chain(knot),Chain(knot+.01f)-Chain(knot-.01f),r*.78f);
            }
        }

        static void Curtains(Shape h)
        {
            h.Scalp((a,t)=>
            {
                float side=Sin(a), front=Cos(a);
                float lift=Abs(side)*Max(0,front);
                float opening=1.71f-.68f*Max(0,front)+.34f*Max(0,-front)+.38f*lift;
                float lockHeight=Flow(8*a+Sin(2*a)*t*2,t)*.017f;
                var p=HeadSurface(a,t*opening,.254f+lockHeight,.276f+lockHeight);
                p.y-=.036f*Pow(Max(0,front),22)*Sin(t*PI*.87f);
                return p;
            });
            for(int s=-1;s<=1;s+=2)
            {
                h.Sweep(V(s*.012f,.202f,.113f),V(s*.073f,.247f,.211f),
                    V(s*.183f,.162f,.215f),V(s*.216f,.033f,.086f),.034f,.059f,.006f,.044f);
                h.Sweep(V(s*.062f,.196f,.054f),V(s*.158f,.227f,.125f),
                    V(s*.251f,.133f,.166f),V(s*.234f,.018f,-.036f),.038f,.056f,.006f,.051f);
            }
        }

        static void Swirl(Shape h)
        {
            Gather(h,.14f,.006f);
            // One continuous whipped strand winds from a broad base to a folded tip.
            Vector3 Path(float t)
            {
                float angle=PI*(4.8f*t+.75f);
                float radius=.168f*Pow(1-t,1.19f);
                return V(radius*Sin(angle)-.081f*Pow(t,12),.135f+.349f*t-.041f*Pow(t,17),
                    radius*Cos(angle)-.024f);
            }
            h.Lock(Path,t=>.004f+.098f*Pow(1-t,.61f),1,0,112);
            Coil(h,V(0,.244f,-.024f),V(.124f,.131f,.12f));
        }

        static void Flipped(Shape h)
        {
            // A blunt fringe meets an outward rolled hem at the jaw.
            h.Scalp((a,t)=>
            {
                float front=Cos(a);
                float skirt=SmoothStep(0,1,InverseLerp(.84f,.53f,front));
                float roll=SmoothStep(0,1,InverseLerp(.77f,1,t));
                float phi=Lerp(1.12f+.032f*Cos(6*a),1.54f,skirt)*t;
                float groove=Flow(11*a+.34f*t,t)*.009f;
                var p=HeadSurface(a,phi,.256f+groove,.278f+groove);
                float hem=skirt*Pow(t,3);
                p.y+=hem*(-.318f+.096f*roll+.052f*Pow(roll,5));
                p.x+=Sin(a)*skirt*roll*.095f;
                p.z+=Cos(a)*skirt*roll*.077f;
                return p;
            },36,88,false);
        }

        static void Rows(Shape h)
        {
            Gather(h,0,0);
            // Braids run along the skull from the hairline to a gathered knot.
            for(int i=-3;i<=3;i++)
            {
                float lane=i/3f;
                for(int j=0;j<2;j++)
                {
                    float phase=PI*j;
                    h.Lock(t=>
                    {
                        float a=Lerp(.987f+.16f*Abs(lane),-2.03f,t);
                        float angle=lane*(.89f+.25f*Sin(PI*t)-.27f*t);
                        float ripple=phase+38*PI*t;
                        float r=.246f+.009f*Cos(ripple);
                        return V(r*Sin(angle)+.010f*Sin(ripple),.011f+r*Cos(angle)*Cos(a),
                            -.014f+r*Cos(angle)*Sin(a));
                    },t=>.024f-.007f*t,1,0,84);
                }
            }
            Coil(h,V(0,-.076f,-.253f),V(.114f,.096f,.089f),.058f);
        }

        static void Bow(Shape h)
        {
            Gather(h,.13f);
            for(int s=-1;s<=1;s+=2)
            {
                h.Scalp((a,t)=>
                {
                    float u=.5f-.5f*Cos(PI*t);
                    float r=Sin(PI*t)*(.37f+1.11f*u);
                    return V(s*(.012f+.237f*u),.257f+.066f*u+.107f*r*Cos(a),
                        -.059f-.038f*u+s*.073f*r*Sin(a));
                },28,28,false);
                h.Sweep(V(0,.221f,-.092f),V(s*.016f,.106f,-.301f),
                    V(s*.191f,-.127f,-.318f),V(s*.223f,-.234f,-.16f),.037f,.081f,.009f,.042f);
            }
            Coil(h,V(0,.275f,-.044f),V(.06f,.068f,.088f),.035f);
        }

        static void Wolf(Shape h)
        {
            Gather(h,.13f,.017f);
            for(int s=-1;s<=1;s+=2)
            {
                for(int i=0;i<4;i++)
                {
                    float a=.84f+.65f*i;
                    float x=s*Sin(a),z=Cos(a);
                    h.Sweep(V(.161f*x,.14f,.15f*z),V(.296f*x,.074f,.294f*z),
                        V(.193f*x,-.187f,.213f*z-.07f),V(.327f*x,-.147f-.044f*i,.29f*z-.128f),
                        .064f,.085f,.007f,.071f);
                    h.Sweep(V(.104f*x,.196f,.12f*z),V(.232f*x,.185f,.235f*z),
                        V(.242f*x,.034f,.238f*z),V(.316f*x,.026f-.024f*i,.31f*z-.089f),
                        .048f,.07f,.004f,.057f);
                }
            }
            h.Sweep(V(-.13f,.152f,.09f),V(-.082f,.199f,.21f),V(.054f,.185f,.229f),
                V(.127f,.083f,.181f),.026f,.062f,.004f,.044f);
        }

        static void Puff(Shape h,Shape ties)
        {
            Gather(h,0,.009f,14);
            ties.Band(V(0,.23f,-.101f),V(0,1,-.32f),.101f);
            h.Scalp((a,t)=>
            {
                var dir=Polar(a,PI*t);
                float wave=Sin(dir.x*11+dir.y*4)*Cos(dir.z*10-dir.y*7);
                float puff=1+.064f*wave+.038f*Cos(17*dir.y+dir.x*6);
                return V(0,.344f,-.151f)+Vector3.Scale(dir,V(.212f,.159f,.189f))*puff;
            },40,72,false);
        }
    }
}
#endif
