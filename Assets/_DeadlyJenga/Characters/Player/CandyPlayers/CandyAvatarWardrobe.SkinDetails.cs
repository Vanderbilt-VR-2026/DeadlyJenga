using System;
using DeadlyJenga.Core;
using UnityEngine;
using Builder = DeadlyJenga.CandyPlayers.CandyAccessoryMeshes.Builder;

namespace DeadlyJenga.CandyPlayers
{
    public sealed partial class CandyAvatarWardrobe
    {
#if UNITY_EDITOR
        internal bool PreviewOriginalArt { get; set; }
#else
        const bool PreviewOriginalArt = false;
#endif

        bool ReplacedPart(string label) => appearance.skin switch
        {
            AvatarSkin.Fox => label is "Vanilla cheek" or "Fox ear" or "Toast ear insert" or "Fox nose" or "Caramel brush tail" or "Dipped tail tip",
            AvatarSkin.Gingerbread => label is "Piped smile" or "Icing eyebrow" or "Gumdrop button",
            AvatarSkin.Dragon => label is "Swept amber horn" or "Cherry wing membrane" or "Jade wing edge" or "Tapered jade wing rib"
                or "Back-swept crown spike" or "Secondary cheek horn",
            _ => false
        };

        void BuildSkinDetails(CandyPlayerRig rig)
        {
            switch (appearance.skin)
            {
                case AvatarSkin.Fox:
                    Mold("fox plume", Color.clear, b => Plume(b,false), 0);
                    Mold("cream plume", new Color32(255,239,208,255), b => Plume(b,true), 0);
                    Mold("vanilla muzzle", new Color32(255,239,208,255), FoxMuzzle);
                    Mold("fox ear shell", Color.clear, b => FoxEars(b,false));
                    Mold("toffee ear well", new Color32(147,68,44,255), b => FoxEars(b,true));
                    Mold("licorice nose", new Color32(51,24,31,255), FoxNose);
                    break;
                case AvatarSkin.Gingerbread:
                    Mold("cherry crown", new Color32(243,23,55,255),
                        b => b.Sphere(new Vector3(-.062f,.275f,.014f),new Vector3(.077f,.071f,.077f)));
                    Mold("chocolate stem", new Color32(84,36,19,255), CherryStem);
                    Mold("vanilla icing", new Color32(255,242,213,255), GingerbreadIcing);
                    Mold("cherry heart", new Color32(244,41,64,255), CandyHeart, 0);
                    Mold("lemon drop", new Color32(255,197,55,255), b => Button(b,.997f), 0);
                    Mold("mint drop", new Color32(43,217,166,255), b => Button(b,.869f), 0);
                    break;
                case AvatarSkin.Dragon:
                    Mold("fire crest", new Color32(255,73,26,255), FireCrest);
                    Mold("honey horns", new Color32(255,201,102,255), DragonHorns);
                    Mold("dragon sail", new Color32(176,52,70,255), b => DragonWings(b,false), 0);
                    Mold("dragon spar", Color.clear, b => DragonWings(b,true), 0);
                    break;
            }

            void Mold(string name, Color color, Action<Builder> build, int bone = 1)
            {
                Add(rig, name, bone, Tone.Cream, build);
                var p = pieces[pieces.Count - 1];
                p.headgear = true;
                p.finish = color;
                p.renderer.sharedMaterial = rig.DefaultSurface();
            }
        }

        static void Plume(Builder b, bool cream)
        {
            // A single sweeping curve, split across two finishes at the dip line.
            float U(float t) => cream ? .63f+.37f*t : .63f*t;
            Vector3 Center(float t)
            {
                float u = U(t);
                return new Vector3(.045f+.94f*u-.31f*u*u-.32f*u*u*u,
                    .715f-.23f*u+1.34f*u*u-.47f*u*u*u,-.087f-.40f*u-.04f*Mathf.Sin(u*Mathf.PI));
            }
            float Width(float t)
            {
                float u = U(t);
                return .068f*(1-u)+.143f*Mathf.Pow(Mathf.Sin(u*Mathf.PI),2)*(.55f+u)+.005f;
            }
            b.Tube(Center,Width,32,24);
            if (cream) b.Sphere(Center(1),Vector3.one*.005f);
        }

        static void FoxMuzzle(Builder b)
        {
            // A single curved mask with a low saddle under the nose.
            b.Surface((angle,t) =>
            {
                float u = -Mathf.Cos(t*Mathf.PI);
                float radius = Mathf.Sin(t*Mathf.PI);
                float cheek = 1f - Mathf.Exp(-10f*u*u);
                float y = -.081f + .054f*u*u;
                float z = .187f - .093f*u*u;
                return new Vector3(.245f*u, y + .056f*Mathf.Pow(u,6) + (.061f + .023f*cheek)*radius*Mathf.Cos(angle),
                    z + .067f*radius*Mathf.Sin(angle));
            }, 44, 28);
        }

        static void FoxEars(Builder b, bool inset)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                b.Surface((angle,t) =>
                {
                    // A rounded triangular ear with a recessed center following the same sweep.
                    float h = .5f - .5f*Mathf.Cos(t*Mathf.PI);
                    float u = inset ? .21f + .62f*h : h;
                    float spread = Mathf.Sin(t*Mathf.PI)*(1.28f-.95f*h);
                    float x = s*(.122f+.121f*u+.014f*Mathf.Sin(u*Mathf.PI));
                    float y = .124f+.301f*u;
                    float z = -.018f-.054f*u*u;
                    if (inset) z += .056f*Mathf.Sqrt(4*u*(1-u))*(1.28f-.95f*u);
                    return new Vector3(x+(inset ? .062f:.114f)*spread*Mathf.Sin(angle), y,
                        z+(inset ? .016f : .057f)*spread*Mathf.Cos(angle));
                },26,24);
            }
        }

        static void FoxNose(Builder b)
        {
            b.Surface((angle,t) =>
            {
                float y = -Mathf.Cos(t*Mathf.PI);
                float radius = Mathf.Sin(t*Mathf.PI);
                return new Vector3(.045f*(1+.36f*y)*radius*Mathf.Sin(angle),
                    -.053f+.034f*y,.252f+.032f*radius*Mathf.Cos(angle));
            },18,24);
        }

        static void Button(Builder b, float y)
        {
            b.Sphere(new Vector3(0,y,.174f),new Vector3(.038f,.038f,.034f));
        }

        static void CandyHeart(Builder b)
        {
            // A single domed gumdrop, with a shallow cleft and a softly tapered base.
            b.Surface((a,t) =>
            {
                float x = -Mathf.Cos(t*Mathf.PI);
                float radius = Mathf.Sin(t*Mathf.PI);
                float cleft = Mathf.Exp(-16*x*x);
                float top = Mathf.Max(0,Mathf.Cos(a));
                float y = .024f*x*x + .049f*radius*Mathf.Cos(a) - .021f*cleft*top*top;
                return new Vector3(.061f*x,1.114f+y,.175f+.037f*radius*Mathf.Sin(a));
            },32,24);
        }

        static void CherryStem(Builder b)
        {
            Vector3 Stem(float t) => new Vector3(-.062f+.092f*t*t,.324f+.136f*t-.046f*t*t,.014f-.033f*t);
            b.Tube(Stem,t => .009f+.003f*t,16);
            b.Sphere(Stem(1),Vector3.one*.012f);
        }

        static void GingerbreadIcing(Builder b)
        {
            // The lower lip rolls into the cookie, with a long drip at one temple.
            b.Surface((a,t) =>
            {
                float x = Mathf.Sin(a);
                float edge = .88f+.12f*Mathf.Cos(5*a)+.12f*x
                    +.47f*Mathf.Exp(-14*(1-Mathf.Cos(a-1.12f)));
                float angle = edge*(1-t);
                float r = .239f-.035f*Mathf.Exp(-42*t);
                return new Vector3(x*r*Mathf.Sin(angle),r*Mathf.Cos(angle),
                    Mathf.Cos(a)*r*Mathf.Sin(angle));
            },24,80);
            // Keep the entire line at the surface of the head, including the ends.
            void Pipe(Func<float,Vector2> path, float width)
            {
                Vector3 Point(float t)
                {
                    Vector2 p = path(t);
                    return new Vector3(p.x,p.y,.215f*Mathf.Sqrt(1f - p.sqrMagnitude/(.22f*.22f)));
                }
                b.Tube(Point, _ => width, 24);
                b.Sphere(Point(0),Vector3.one*width);
                b.Sphere(Point(1),Vector3.one*width);
            }
            Pipe(t => new Vector2(.148f*(t-.5f),-.039f-.133f*t*(1-t)),.0095f);
            for (int s = -1; s <= 1; s += 2)
                Pipe(t => new Vector2(s*(.063f+.046f*t),.108f+.022f*t*(1-t)-.008f*t),.0065f);
        }

        static void FireCrest(Builder b)
        {
            // Swept flame rising out of the brow and curling down the nape.
            for (int i = 0; i < 3; i++)
            {
                float k = i;
                b.Surface((a,t) =>
                {
                    float u = .5f-.5f*Mathf.Cos(Mathf.PI*t);
                    float w = Mathf.Sin(Mathf.PI*t)*(1.26f-u)*(1-.16f*k);
                    return new Vector3(.079f*w*Mathf.Sin(a)+.037f*Mathf.Sin(6*u)*u,
                        .135f-.061f*k+(.297f-.038f*k)*u,
                        .071f-.116f*k-.245f*u*u+.099f*w*Mathf.Cos(a));
                },26,20);
            }
        }

        static void DragonHorns(Builder b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 Center(float t)
                {
                    float a = 4.35f*t;
                    return new Vector3(s*(.136f+.159f*Mathf.Sin(a)+.097f*t),
                        .108f+.119f*(1-Mathf.Cos(a))+.021f*t,-.064f-.105f*t);
                }
                b.Tube(Center,t => .077f*(1-t)+.006f,42,20);
                b.Sphere(Center(1),Vector3.one*.006f);
            }
        }

        static void DragonWings(Builder b, bool rim)
        {
            for (int s = -1; s <= 1; s+=2)
            {
                Vector3 Edge(float t, bool upper)
                {
                    float arc = Mathf.Sin(Mathf.PI*t);
                    float scallop = Mathf.Abs(Mathf.Sin(3*Mathf.PI*t));
                    float y = upper ? 1.13f+.33f*t+.208f*arc :
                        .93f+.53f*t*t+.078f*scallop;
                    return new Vector3(s*(.115f+.573f*t),y,-.13f-.228f*t-.074f*arc);
                }
                if (rim)
                {
                    b.Tube(t => Vector3.Lerp(Edge(0,false),Edge(0,true),t), t => .02f, 8);
                    b.Tube(t => Edge(t,true), t => .037f-.018f*t, 36);
                    b.Tube(t => Edge(t,false), t => .016f, 60);
                    b.Sphere(Edge(1,true),Vector3.one*.019f);
                    for (int i = 1; i <= 2; ++i)
                    {
                        float end = i/3f;
                        b.Tube(t => Vector3.Lerp(Edge(end*.64f,true),Edge(end,false),t)
                            + new Vector3(s*.019f,0,-.014f)*Mathf.Sin(t*Mathf.PI),
                            t => .019f-.007f*t,18);
                    }
                }
                else
                {
                    // Closed cross-sections keep both faces visible as the dragon turns.
                    b.Surface((angle,t) =>
                    {
                        var point = Vector3.Lerp(Edge(t,false),Edge(t,true),.5f+.5f*Mathf.Cos(angle));
                        point.z += s*.012f*Mathf.Sin(angle)*Mathf.Min(1,(1-t)*12);
                        return point;
                    },60,16);
                }
            }
        }
    }
}
