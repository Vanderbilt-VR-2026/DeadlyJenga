using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // Ocean splashes for the sea life. Everything is a pooled particle system made once per flock,
    // so a splash only emits into existing pools (no new objects, no allocation, no lights):
    //  - spray: fast droplets streaked along their flight (tsunami spray material),
    //  - mist: big soft clouds that hang and drift,
    //  - foam: flat white patches that spread on the water and fade,
    //  - sheets: tall sheets of white water that rise around the body and fall back (the crown),
    //  - rings: an expanding ripple ring on the surface,
    //  - patches: a lacy foam patch where the body broke the surface (and the whale's lingering slick).
    // Sheets, rings and patches use the small unlit "DeadlyJenga/Sea Life Splash" shader.
    internal sealed class SeaLifeSplash
    {
        readonly ParticleSystem spray, mist, foam, sheets, rings, patches;
        readonly System.Random random = new(5);
        static Material ringPaint, patchPaint, sheetPaint;

        public SeaLifeSplash(Transform parent)
        {
            var material = Resources.Load<Material>("Tsunami/Spray");
            spray = Make(parent, "Sea spray", material, 900, 1f, ParticleSystemRenderMode.Stretch);
            var r = spray.GetComponent<ParticleSystemRenderer>();
            r.velocityScale = .045f; r.lengthScale = 1.2f;
            mist = Make(parent, "Sea mist", material, 160, .05f, ParticleSystemRenderMode.Billboard);
            foam = Make(parent, "Sea foam", material, 120, 0, ParticleSystemRenderMode.HorizontalBillboard);
            var grow = mist.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .55f, 1, 1.5f));
            var spread = foam.sizeOverLifetime; spread.enabled = true; spread.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .3f), new Keyframe(.3f, .85f), new Keyframe(1, 1)));
            Fade(spray, .9f, .55f); Fade(mist, .55f, .4f); Fade(foam, .85f, .5f);

            var shader = Resources.Load<Shader>("SeaLife/SeaLifeSplash");
            if (!ringPaint) ringPaint = Paint(shader, 0, "Sea life ripple ring");
            if (!patchPaint) patchPaint = Paint(shader, 1, "Sea life foam patch");
            if (!sheetPaint) sheetPaint = Paint(shader, 2, "Sea life water sheet");
            sheets = Make(parent, "Sea splash sheets", sheetPaint, 96, .9f, ParticleSystemRenderMode.Billboard);
            var sheetMain = sheets.main; sheetMain.startSize3D = true;
            rings = Make(parent, "Sea ripple rings", ringPaint, 32, 0, ParticleSystemRenderMode.HorizontalBillboard);
            patches = Make(parent, "Sea foam patches", patchPaint, 64, 0, ParticleSystemRenderMode.HorizontalBillboard);
            var widen = rings.sizeOverLifetime; widen.enabled = true;
            widen.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .12f, 2.4f, 2.4f), new Keyframe(1, 1, .25f, .25f)));
            var settle = patches.sizeOverLifetime; settle.enabled = true;
            settle.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .35f), new Keyframe(.2f, .9f), new Keyframe(1, 1.15f)));
            var swell = sheets.sizeOverLifetime; swell.enabled = true;
            swell.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .45f), new Keyframe(.3f, 1), new Keyframe(1, 1.1f)));
            Fade(sheets, .95f, .45f); Fade(rings, .9f, .35f); Fade(patches, .9f, .5f);
        }

        // One cheap foam pool for the persistent Spinosaurus trail. Breach pools stay independent.
        internal static ParticleSystem MakeSailWake(Transform parent)
        {
            if (!patchPaint) patchPaint = Paint(Resources.Load<Shader>("SeaLife/SeaLifeSplash"), 1, "Sea life foam patch");
            if (!patchPaint || !patchPaint.shader.isSupported) return null;
            var wake = Make(parent, "Spino sail wake foam", patchPaint, 24, 0, ParticleSystemRenderMode.HorizontalBillboard);
            var main = wake.main;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            var growth = wake.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .65f, 1, 1.25f));
            Fade(wake, .8f, .5f);
            return wake;
        }

        static Material Paint(Shader shader, int mode, string name)
        {
            if (!shader) return null;
            var m = new Material(shader) { name = name, enableInstancing = true, hideFlags = HideFlags.DontSave };
            m.SetFloat("_Mode", mode);
            return m;
        }

        static ParticleSystem Make(Transform parent, string name, Material material, int max, float gravity, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World; main.gravityModifier = gravity;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material; r.renderMode = mode; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.maxParticleSize = 50;
            return ps;
        }

        static void Fade(ParticleSystem ps, float peak, float holdUntil)
        {
            var c = ps.colorOverLifetime; c.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(peak, .06f), new GradientAlphaKey(peak * .8f, holdUntil), new GradientAlphaKey(0, 1) });
            c.color = g;
        }

        float Range(float a, float b) => a + (float)random.NextDouble() * (b - a);

        void Emit(ParticleSystem ps, Vector3 at, Vector3 velocity, float size, float life, Color color)
        {
            if (!ps.isPlaying) ps.Play();
            ps.Emit(new ParticleSystem.EmitParams
            {
                position = at, velocity = velocity, startSize = size, startLifetime = life, startColor = color,
                rotation = Range(0, 360), randomSeed = (uint)random.Next(1, int.MaxValue)
            }, 1);
        }

        static readonly Color White = new(.97f, .99f, 1f, 1f), Sea = new(.78f, .92f, .96f, 1f);

        // The full surface break for an animal crossing the waterline (Q99). size = body length in metres,
        // speed = how fast it crossed (m/s). entry = falling back in; big = a whale-sized body.
        // Exit: a crown of droplets and water sheets, a ripple ring and a foam patch.
        // Entry: the same, wider along the body, plus (big) a whitewater column, mist and a lingering foam slick.
        public void Breach(Vector3 at, Vector3 along, float size, float speed, bool entry, bool big)
        {
            along.y = 0; along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, along);
            float k = Mathf.Clamp(speed / 12f, .5f, 1.6f);
            float halfLength = size * (entry ? .2f : .1f), halfWidth = size * (big ? .09f : .07f);
            float throwSpeed = Mathf.Clamp(3f + speed * .4f, 4f, 9f) * (big ? (entry ? 2.4f : 2f) : 1f);
            float drop = Mathf.Clamp(size * .1f, .7f, 2.6f);
            int drops = Mathf.Clamp(Mathf.RoundToInt(size * 5 * k), 16, big ? 240 : 60);
            Crown(at, along, halfLength, halfWidth, drops, throwSpeed, drop);

            // The crown's sheets: tall, soft walls of white water around the break that rise and fall.
            int count = big ? 18 : 10;
            float tall = Mathf.Min(size * (big ? .3f : .34f) * k, big ? 14f : 4.5f), wide = size * (big ? .14f : .2f);
            for (int i = 0; i < count; i++)
            {
                float a = (i + Range(-.3f, .3f)) / count * Mathf.PI * 2;
                var outward = along * Mathf.Cos(a) + side * Mathf.Sin(a);
                var foot = at + along * (Mathf.Cos(a) * halfLength) + side * (Mathf.Sin(a) * halfWidth);
                if (!sheets.isPlaying) sheets.Play();
                sheets.Emit(new ParticleSystem.EmitParams
                {
                    position = foot + Vector3.up * (tall * .35f), velocity = outward * (size * Range(.08f, .16f)) + Vector3.up * (tall * Range(.7f, 1.1f)),
                    startSize3D = new Vector3(wide * Range(.8f, 1.2f), tall * Range(.8f, 1.15f), 1), startLifetime = (big ? 1.9f : 1.1f) * Range(.85f, 1.15f),
                    startColor = Color.Lerp(Sea, White, Range(.5f, 1)), randomSeed = (uint)random.Next(1, int.MaxValue)
                }, 1);
            }

            // Ripple rings (about 1.5-1.8 s) and the foam patch where the body broke through (about 2 s).
            var surface = at + Vector3.up * .18f;
            float ring = size * (entry ? 1.7f : 1.4f);
            Emit(rings, surface, Vector3.zero, ring, 1.8f, White);
            Emit(rings, surface, Vector3.zero, ring * .62f, 1.3f, White);
            Emit(patches, surface + Vector3.up * .02f, Vector3.zero, size * (entry ? 1.1f : .8f), big ? 2.2f : 1.7f, White);

            if (!big) return;
            Column(at, size * .05f, entry ? 80 : 50, entry ? 21f : 17f, drop);
            Mist(at, size * (entry ? .3f : .15f), entry ? 20 : 8, size * .35f, 2.2f);
            if (!entry) return;
            // The belly-flop's slick: wide foam along the body that lingers on the water after the splash.
            for (int i = -2; i <= 2; i++)
                Emit(patches, surface + along * (i * size * .16f) + side * Range(-.08f, .08f) * size, Vector3.zero,
                    size * Range(.45f, .6f), Range(9f, 12f), new Color(.95f, .98f, 1f, .8f));
        }

        // A splash crown: droplets thrown up and out around an ellipse (halfLength along `along`, halfWidth across).
        public void Crown(Vector3 centre, Vector3 along, float halfLength, float halfWidth, int count, float speed, float dropSize)
        {
            along.y = 0; along = along.sqrMagnitude > 0 ? along.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, along);
            for (int i = 0; i < count; i++)
            {
                float a = Range(0, Mathf.PI * 2), rim = Mathf.Sqrt(Range(.2f, 1));
                var outward = (along * Mathf.Cos(a) + side * Mathf.Sin(a)).normalized;
                var at = centre + (along * (Mathf.Cos(a) * halfLength) + side * (Mathf.Sin(a) * halfWidth)) * rim;
                var v = outward * (Range(.1f, .5f) * speed) + Vector3.up * (Range(.55f, 1.05f) * speed);
                Emit(spray, at, v, dropSize * Range(.5f, 1.6f), Range(1.4f, 2.8f), Color.Lerp(Sea, White, Range(.3f, 1)));
            }
        }

        // A tall column / wall of white water straight up from a point.
        public void Column(Vector3 at, float radius, int count, float speed, float dropSize)
        {
            for (int i = 0; i < count; i++)
            {
                var off = Random.insideUnitCircle * radius;
                Emit(spray, at + new Vector3(off.x, 0, off.y), new Vector3(off.x * .6f, Range(.6f, 1.1f) * speed, off.y * .6f), dropSize * Range(.8f, 2f), Range(1.6f, 3f), White);
            }
        }

        public void Mist(Vector3 at, float radius, int count, float size, float rise)
        {
            for (int i = 0; i < count; i++)
            {
                var off = Random.insideUnitCircle * radius;
                Emit(mist, at + new Vector3(off.x, Range(0, size * .4f), off.y), new Vector3(off.x * .15f, Range(.4f, 1f) * rise, off.y * .15f), size * Range(.7f, 1.3f), Range(4f, 7f), new Color(.92f, .97f, 1f, 1f));
            }
        }

        public void Foam(Vector3 at, float radius, int count, float size, float life)
        {
            for (int i = 0; i < count; i++)
            {
                var off = Random.insideUnitCircle * radius;
                Emit(foam, at + new Vector3(off.x, .15f, off.y), Vector3.zero, size * Range(.7f, 1.3f), life * Range(.8f, 1.2f), new Color(.95f, .98f, 1f, 1f));
            }
        }

        // Water running off a body as it rises: droplets falling from points along it.
        public void Drip(Vector3 at, float spread, int count)
        {
            for (int i = 0; i < count; i++)
                Emit(spray, at + Random.insideUnitSphere * spread, new Vector3(Range(-1, 1), Range(-2, 1), Range(-1, 1)), Range(.4f, 1.1f), Range(1f, 2f), White);
        }

        public void Clear()
        {
            spray.Clear(); mist.Clear(); foam.Clear(); sheets.Clear(); rings.Clear(); patches.Clear();
        }

        // Live particle counts, for the DevTools checks.
        public int Sheets => sheets.particleCount;
        public int Rings => rings.particleCount;
        public int Patches => patches.particleCount;
        public int Spray => spray.particleCount;

        public void Renderers(List<ParticleSystemRenderer> into)
        {
            foreach (var ps in new[] { spray, mist, foam, sheets, rings, patches }) into.Add(ps.GetComponent<ParticleSystemRenderer>());
        }
    }
}
