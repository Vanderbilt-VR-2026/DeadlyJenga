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
            var (hair, bands) = CandyHairMeshes.Study(name, appearance.skin == DeadlyJenga.Core.AvatarSkin.Fox);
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

        internal static (Mesh,Mesh) Study(string name, bool fox)
        {
            bool fitEars = fox && (name == "Space Buns" || name == "Ribbon Bow");
            string key = fitEars ? name+" Fox" : name;
            if (studies.TryGetValue(key, out var cached) && cached.Item1) return cached;
            var hair = new Shape();
            var bands = new Shape();
            switch (name)
            {
                case "Space Buns": SpaceBuns(hair,fitEars); break;
                case "Tidal Quiff": Quiff(hair); break;
                case "Bubble Pony": Bubbles(hair,bands); break;
                case "Curtain Cut": Curtains(hair); break;
                case "Soft Serve": Swirl(hair); break;
                case "Jelly Flip": Flipped(hair); break;
                case "Cornrows": Rows(hair); break;
                case "Ribbon Bow": Bow(hair,fitEars); break;
                case "Wolf Cut": Wolf(hair); break;
                case "High Puff": Puff(hair,bands); break;
                default: throw new ArgumentException(name);
            }
            return studies[key] = (hair.Mesh(key), bands.HasGeometry ? bands.Mesh(name+" ties") : null);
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

        static void SpaceBuns(Shape h,bool fitEars)
        {
            Gather(h,0,.015f,12);
            for(int s=-1;s<=1;s+=2)
            {
                var center = fitEars ? V(s*.108f,.286f,-.042f) : V(s*.168f,.243f,-.103f);
                Coil(h,center,V(.114f,.112f,.122f)*(fitEars ? .85f : 1),.055f);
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
                float radius=.168f*Pow(1-t,1.19f)*SmoothStep(.37f,1,Min(1,t*7));
                return V(radius*Sin(angle)-.081f*Pow(t,12),.118f+.371f*t-.041f*Pow(t,17),
                    radius*Cos(angle)-.024f);
            }
            h.Lock(Path,t=>(.004f+.107f*Pow(1-t,.61f))*SmoothStep(.43f,1,Min(1,t*9)),1,0,112);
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
                float phi=Lerp(1.13f+.032f*Cos(6*a),1.54f,skirt)*t;
                float groove=Flow(11*a+.34f*t,t)*.009f;
                var p=HeadSurface(a,phi,.254f+groove-.019f*(1-skirt)*Pow(t,5),.278f+groove);
                float hem=skirt*Pow(t,3);
                p.y+=hem*(-.297f+.079f*roll+.038f*Pow(roll,5));
                p.x+=Sin(a)*skirt*roll*.074f;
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
                h.Scalp((a,t)=>
                {
                    float u=.5f-.5f*Cos(PI*t);
                    float arc=Lerp(1.026f+.178f*Abs(lane),-2.09f,u);
                    float angle=lane*(.89f+.25f*Sin(PI*u)-.27f*u);
                    var normal=V(Sin(angle),Cos(angle)*Cos(arc),Cos(angle)*Sin(arc));
                    var across=V(Cos(angle),-Sin(angle)*Cos(arc),-Sin(angle)*Sin(arc));
                    float weave=2*a+24*PI*u;
                    float envelope=SmoothStep(0,1,Min(1,Min(u,1-u)*14));
                    float radius=envelope*(.035f-.009f*u)*(1+.115f*Cos(weave));
                    return V(0,.01f,-.014f)+normal*(.221f+.023f*envelope+radius*Cos(a))
                        -across*(radius*Sin(a)+.003f*envelope*Sin(weave));
                },80,12,false);
            }
            Coil(h,V(0,-.076f,-.253f),V(.114f,.096f,.089f),.058f);
        }

        static void Bow(Shape h,bool fitEars)
        {
            Gather(h,.13f);
            for(int s=-1;s<=1;s+=2)
            {
                h.Scalp((a,t)=>
                {
                    float u=.5f-.5f*Cos(PI*t);
                    float r=Sin(PI*t)*(.37f+1.11f*u);
                    float span = fitEars ? .158f : .237f;
                    return V(s*(.012f+span*u),.257f+(fitEars ? .113f : .066f)*u+.107f*r*Cos(a),
                        (fitEars ? -.019f : -.059f)-.038f*u+s*.073f*r*Sin(a));
                },28,28,false);
                h.Sweep(V(0,.221f,-.092f),V(s*.016f,.106f,-.301f),
                    V(s*.191f,-.127f,-.318f),V(s*.223f,-.234f,-.16f),.037f,.081f,.009f,.042f);
            }
            Coil(h,V(0,.275f,-.044f),V(.06f,.068f,.088f),.035f);
        }

        static void Wolf(Shape h)
        {
            // One layered shell keeps the hairline closed while the lengths separate into points.
            h.Scalp((a,t)=>
            {
                float x=Sin(a),z=Cos(a);
                float drape=SmoothStep(0,1,InverseLerp(.67f,.23f,z));
                float section=10*a+1.14f*t*Sin(a);
                float point=.5f+.5f*Cos(section);
                float edge=Lerp(1.06f+.08f*Sin(3*a),1.66f,drape);
                float groove=.028f*Flow(section,t);
                var p=HeadSurface(a,t*edge,.246f+groove,.274f+groove);
                float run=Pow(t,3)*drape;
                float flick=.069f*Pow(t,7)*(1-point);
                p.x+=run*x*(.014f+flick);
                p.z+=run*(-.058f+z*flick);
                p.y-=run*(.145f+.101f*Max(-z,0)-.089f*point);
                return p;
            },32,96,false);
            for(int s=-1;s<=1;s+=2)
            {
                for(int i=0;i<4;i++)
                {
                    float a=1.18f+.53f*i;
                    float x=s*Sin(a),z=Cos(a);
                    h.Sweep(V(.118f*x,.175f,.12f*z),V(.24f*x,.177f,.235f*z),
                        V(.25f*x,.021f,.254f*z),V(.322f*x,-.025f-.017f*i,.31f*z-.101f),
                        .043f,.061f,.004f,.044f);
                }
            }
            h.Sweep(V(-.125f,.155f,.086f),V(-.089f,.206f,.2f),V(.028f,.148f,.242f),
                V(.096f,.081f,.197f),.023f,.05f,.004f,.036f);
        }

        static void Puff(Shape h,Shape ties)
        {
            Gather(h,0,.009f,14);
            ties.Band(V(0,.23f,-.101f),V(0,1,-.32f),.101f);
            h.Scalp((a,t)=>
            {
                var dir=Polar(a,PI*t);
                float wave=Sin(dir.x*8+dir.y*3)*Cos(dir.z*7-dir.y*5);
                float puff=1+.069f*wave+.021f*Cos(11*dir.y+dir.x*5);
                return V(0,.339f,-.137f)+Vector3.Scale(dir,V(.212f,.159f,.189f))*puff;
            },40,72,false);
        }
    }
}
#endif
