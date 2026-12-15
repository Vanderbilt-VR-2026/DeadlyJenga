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
            AvatarSkin.Fox => label == "Vanilla cheek",
            AvatarSkin.Gingerbread => label is "Piped smile" or "Icing eyebrow",
            AvatarSkin.Dragon => label == "Swept amber horn",
            _ => false
        };

        void BuildSkinDetails(CandyPlayerRig rig)
        {
            switch (appearance.skin)
            {
                case AvatarSkin.Fox:
                    Mold("vanilla muzzle", new Color32(255,239,208,255), FoxMuzzle);
                    break;
                case AvatarSkin.Gingerbread:
                    Mold("vanilla icing", new Color32(255,242,213,255), GingerbreadIcing);
                    break;
                case AvatarSkin.Dragon:
                    Mold("honey horns", new Color32(255,201,102,255), DragonHorns);
                    break;
            }

            void Mold(string name, Color color, Action<Builder> build)
            {
                Add(rig, name, 1, Tone.Cream, build);
                var p = pieces[pieces.Count - 1];
                p.headgear = true;
                p.finish = color;
                p.renderer.sharedMaterial = rig.DefaultSurface();
            }
        }

        static void FoxMuzzle(Builder b)
        {
            // A single curved mask with a low saddle under the nose.
            b.Surface((angle,t) =>
            {
                float u = -Mathf.Cos(t*Mathf.PI);
                float radius = Mathf.Sin(t*Mathf.PI);
                float cheek = 1f - Mathf.Exp(-10f*u*u);
                float y = -.078f + .047f*u*u;
                float z = .187f - .093f*u*u;
                return new Vector3(.210f*u, y + (.055f + .027f*cheek)*radius*Mathf.Cos(angle),
                    z + .067f*radius*Mathf.Sin(angle));
            }, 44, 28);
        }

        static void GingerbreadIcing(Builder b)
        {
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
            Pipe(t => new Vector2(.148f*(t-.5f),-.042f-.11f*t*(1-t)),.008f);
            for (int s = -1; s <= 1; s += 2)
                Pipe(t => new Vector2(s*(.063f+.046f*t),.103f+.018f*t*(1-t)-.004f*t),.0065f);
        }

        static void DragonHorns(Builder b)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 Center(float t) => new Vector3(s*(.137f+.187f*t-.088f*t*t),
                    .128f+.214f*t+.06f*t*t,-.052f-.109f*t*t);
                b.Tube(Center,t => .070f*(1f-t*t)+.004f,32,20);
                b.Sphere(Center(1),Vector3.one*.004f);
            }
        }

        void FinishDetail(Renderer renderer, string label)
        {
            if (appearance.skin != AvatarSkin.Dragon || label != "Cherry wing membrane") return;
            renderer.GetPropertyBlock(properties,0);
            properties.SetFloat("_Smoothness",.44f);
            properties.SetFloat("_ClearCoatMask",0);
            renderer.SetPropertyBlock(properties,0);
        }
    }
}
