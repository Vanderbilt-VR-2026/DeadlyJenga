using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeadlyJenga.CandyArt
{
    // The six pools follow the animal's surface contact and never create objects per burst.
    internal sealed class SeaLifeSplash
    {
        readonly ParticleSystem spray, mist, foam, sheets, rings, patches;
        readonly System.Random random = new(5);
        readonly MaterialPropertyBlock surface = new();
        static readonly int WaterlineId = Shader.PropertyToID("_Waterline");
        static readonly int ClipAtSurfaceId = Shader.PropertyToID("_ClipAtSurface");
        static Material ringPaint, patchPaint, sheetPaint, sprayPaint, mistPaint, bubblesPaint;
        float waterline = float.NaN;

        public SeaLifeSplash(Transform parent)
        {
            var shader = Resources.Load<Shader>("SeaLife/SeaLifeSplash");
            if (!ringPaint) ringPaint = Paint(shader, 0, "Sea life ripple ring");
            if (!patchPaint) patchPaint = Paint(shader, 1, "Sea life foam patch");
            if (!sheetPaint) sheetPaint = Paint(shader, 2, "Sea life water sheet");
            if (!sprayPaint) sprayPaint = Paint(shader, 3, "Sea life droplets");
            if (!mistPaint) mistPaint = Paint(shader, 4, "Sea life mist");
            spray = Make(parent, "Sea spray", sprayPaint, 640, 1.18f, ParticleSystemRenderMode.Stretch);
            var r = spray.GetComponent<ParticleSystemRenderer>();
            r.velocityScale = .035f; r.lengthScale = 1.35f;
            mist = Make(parent, "Sea mist", mistPaint, 104, .035f, ParticleSystemRenderMode.Billboard);
            foam = Make(parent, "Sea foam", patchPaint, 96, 0, ParticleSystemRenderMode.HorizontalBillboard);
            var grow = mist.sizeOverLifetime; grow.enabled = true; grow.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .55f, 1, 1.55f));
            var spread = foam.sizeOverLifetime; spread.enabled = true; spread.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .3f), new Keyframe(.3f, .85f), new Keyframe(1, 1)));
            Fade(spray, .83f, .44f); Fade(mist, .37f, .48f); Fade(foam, .67f, .46f);
            sheets = Make(parent, "Sea splash sheets", sheetPaint, 96, 1.28f, ParticleSystemRenderMode.Billboard);
            var sheetMain = sheets.main; sheetMain.startSize3D = true;
            rings = Make(parent, "Sea ripple rings", ringPaint, 32, 0, ParticleSystemRenderMode.HorizontalBillboard);
            patches = Make(parent, "Sea foam patches", patchPaint, 64, 0, ParticleSystemRenderMode.HorizontalBillboard);
            var widen = rings.sizeOverLifetime; widen.enabled = true;
            widen.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .12f, 2.4f, 2.4f), new Keyframe(1, 1, .25f, .25f)));
            var settle = patches.sizeOverLifetime; settle.enabled = true;
            settle.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .35f), new Keyframe(.2f, .9f), new Keyframe(1, 1.15f)));
            var swell = sheets.sizeOverLifetime; swell.enabled = true;
            swell.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .45f), new Keyframe(.3f, 1), new Keyframe(1, 1.1f)));
            Fade(sheets, .78f, .37f); Fade(rings, .78f, .35f); Fade(patches, .9f, .5f);
        }

        internal void SetWaterline(float value)
        {
            if (Mathf.Approximately(waterline, value)) return;
            waterline = value;
            ConfigureSurfaceClip(surface, value);
            spray.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(surface);
            mist.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(surface);
            foam.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(surface);
            sheets.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(surface);
            rings.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(surface);
            patches.GetComponent<ParticleSystemRenderer>().SetPropertyBlock(surface);
        }

        internal static void ConfigureSurfaceClip(MaterialPropertyBlock properties, float waterline)
        {
            properties.SetFloat(WaterlineId, waterline);
            properties.SetFloat(ClipAtSurfaceId, 1f);
        }

        internal static void ConfigureSailClip(Material material, float waterline)
        {
            material.SetFloat(WaterlineId, waterline);
            material.SetFloat(ClipAtSurfaceId, 1f);
        }

        internal static ParticleSystem MakeSailBubbles(Transform parent)
        {
            if (!bubblesPaint) bubblesPaint = Paint(Resources.Load<Shader>("SeaLife/SeaLifeSplash"), 5, "Sea life underwater bubbles");
            if (!bubblesPaint || !bubblesPaint.shader.isSupported) return null;
            var bubbles = Make(parent, "Spino submerged spine bubbles", bubblesPaint, 24, 0, ParticleSystemRenderMode.Billboard);
            Fade(bubbles, .73f, .36f);
            return bubbles;
        }

        internal static void ConfigureSailBubbles(Material material, float waterline)
        {
            material.SetFloat(WaterlineId, waterline);
            material.SetFloat(ClipAtSurfaceId, -1f);
        }

        internal static ParticleSystem MakeSailSpray(Transform parent)
        {
            if (!sprayPaint) sprayPaint = Paint(Resources.Load<Shader>("SeaLife/SeaLifeSplash"), 3, "Sea life droplets");
            if (!sprayPaint || !sprayPaint.shader.isSupported) return null;
            var wake = Make(parent, "Spino sail spray", sprayPaint, 16, .82f, ParticleSystemRenderMode.Stretch);
            var renderer = wake.GetComponent<ParticleSystemRenderer>();
            renderer.velocityScale = .09f;
            renderer.lengthScale = 1.25f;
            Fade(wake, .61f, .38f);
            return wake;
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

        static readonly Color White = new(.96f, .99f, 1f, 1f), Sea = new(.54f, .88f, .95f, 1f);

        // The narrow takeoff sheds in the direction of travel. A landing spreads from the impact.
        public void Breach(Vector3 at, Vector3 along, float size, float speed, bool entry, bool big, float actionWeight)
        {
            // Particles start above the visual chop rather than inside the water mesh.
            // The caller still records the physical crossing on the true waterline.
            at.y += .35f;
            along.y = 0;
            along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, along);
            float force = Mathf.Clamp(speed / (big ? 9f : 11f), .46f, 1.34f) * actionWeight;
            float profile = Mathf.Sqrt(force);
            float halfLength = size * (entry ? .25f : .13f) * profile;
            float halfWidth = size * (entry ? .12f : .075f) * profile;
            float throwSpeed = Mathf.Clamp(size * (big ? .44f : 1.18f) * profile, 4f, big ? 23f : 12f);
            float drop = Mathf.Clamp(size * .053f, .28f, 1.9f) * profile;
            int drops = Mathf.Clamp(Mathf.RoundToInt(size * (entry ? 5.0f : 4.1f) * profile), 14, big ? 185 : 54);
            Crown(at, along, halfLength, halfWidth, drops, throwSpeed, drop);

            int count = big ? 14 : 8;
            float tall = Mathf.Min(size * (entry ? .24f : .30f) * profile, big ? 12f : 3.5f);
            for (int i = 0; i < count; i++)
            {
                float angle = (i + Range(-.27f, .27f)) / count * Mathf.PI * 2;
                float forward = Mathf.Cos(angle), across = Mathf.Sin(angle);
                var outward = along * forward + side * across;
                var foot = at + along * (forward * halfLength) + side * (across * halfWidth);
                float lip = tall * Range(.36f, 1.23f) * (entry ? 1f : Mathf.Lerp(.64f, 1.08f, (forward + 1f) * .5f));
                if (!sheets.isPlaying) sheets.Play();
                sheets.Emit(new ParticleSystem.EmitParams
                {
                    position = foot + Vector3.up * (lip * .23f),
                    velocity = outward * (size * Range(.14f, .23f)) + along * (entry ? 0 : size * .09f) + Vector3.up * (lip * Range(.74f, 1.09f)),
                    rotation = Range(-32f, 32f),
                    startSize3D = new Vector3(lip * Range(.30f, .85f), lip, 1),
                    startLifetime = (big ? 1.55f : .88f) * Range(.83f, 1.16f),
                    startColor = Color.Lerp(Sea, White, Range(.35f, .94f)), randomSeed = (uint)random.Next(1, int.MaxValue)
                }, 1);
            }

            var crest = at + Vector3.up * .22f;
            float ring = size * (entry ? 1.75f : 1.25f) * profile;
            Emit(rings, crest, along * .25f, ring, big ? 2.4f : 1.52f, White);
            Emit(rings, crest, along * .45f, ring * .61f, big ? 1.72f : 1.09f, Sea);
            Emit(patches, crest + Vector3.up * .025f, along * .35f, size * (entry ? 1.02f : .65f) * profile, big ? 3.3f : 1.65f, White);

            if (big && actionWeight > .78f)
                Column(at, size * .065f, entry ? 34 : 20, throwSpeed * (entry ? 1.02f : .94f), drop * .84f);
            Mist(at, size * (entry ? .24f : .10f), big ? (entry ? 10 : 6) : (entry ? 3 : 1),
                size * (big ? .19f : .24f) * profile, big ? 1.35f : .78f);
            if (!big || !entry) return;
            for (int i = -2; i <= 2; i++)
                Emit(patches, crest + along * (i * halfLength * .66f) + side * Range(-.13f, .13f) * size, along * .23f,
                    size * Range(.34f, .58f) * profile, Range(6f, 9.5f), new Color(.85f, .96f, 1f, .76f));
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
                var v = outward * (Range(.21f, .77f) * speed) + Vector3.up * (Range(.40f, 1.02f) * speed);
                Emit(spray, at, v, dropSize * Range(.5f, 1.6f), Range(.70f, 2.05f), Color.Lerp(Sea, White, Range(.3f, 1)));
            }
        }

        // A tall column / wall of white water straight up from a point.
        public void Column(Vector3 at, float radius, int count, float speed, float dropSize)
        {
            for (int i = 0; i < count; i++)
            {
                var off = Random.insideUnitCircle * radius;
                var spread = new Vector3(off.x * .95f, 0, off.y * .95f) + new Vector3(Range(-.22f, .22f), 0, Range(-.22f, .22f)) * speed;
                Emit(spray, at + new Vector3(off.x, 0, off.y), spread + Vector3.up * (Range(.41f, 1.03f) * speed),
                    dropSize * Range(.55f, 1.5f), Range(1.02f, 2.15f), Color.Lerp(Sea, White, Range(.56f, 1f)));
            }
        }

        public void Mist(Vector3 at, float radius, int count, float size, float rise)
        {
            for (int i = 0; i < count; i++)
            {
                var off = Random.insideUnitCircle * radius;
                Emit(mist, at + new Vector3(off.x, Range(0, size * .4f), off.y), new Vector3(off.x * .15f, Range(.4f, 1f) * rise, off.y * .15f), size * Range(.7f, 1.3f), Range(1.55f, 3.4f), new Color(.92f, .97f, 1f, 1f));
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

    // One surface mesh per actor. Cross-sections put the bright line on a raised crest,
    // with transparent edges so the ocean stays visible between its bow and aft waves.
    internal sealed class SeaLifeDisplacement
    {
        static readonly int Strength = Shader.PropertyToID("_CrestStrength");
        static Material paint;
        readonly GameObject root;
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly MaterialPropertyBlock properties = new();

        internal SeaLifeDisplacement(Transform parent, string subject, float length, float beam, Color tint)
        {
            if (!paint)
            {
                var shader = Resources.Load<Shader>("SeaLife/SeaLifeSplash");
                if (!shader || !shader.isSupported) return;
                paint = new Material(shader) { name = "Marine displacement crests", hideFlags = HideFlags.DontSave };
                paint.SetFloat("_Mode", 6);
            }

            root = new GameObject(subject + " · bow, hull and Kelvin waves", typeof(MeshFilter), typeof(MeshRenderer));
            root.transform.SetParent(parent, false);
            mesh = Build(length, beam, tint);
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = paint;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            root.SetActive(false);
        }

        internal void Show(Vector3 at, Vector3 forward, float waterline, float amount)
        {
            if (!root) return;
            forward.y = 0;
            if (amount <= .015f || forward.sqrMagnitude < .0001f)
            {
                Hide();
                return;
            }
            at.y = waterline + .12f;
            root.transform.SetPositionAndRotation(at, Quaternion.LookRotation(forward));
            // The dock's walkable hull is scaled up. Mesh sizes are already measured in metres.
            Vector3 scale = root.transform.parent.lossyScale;
            root.transform.localScale = new Vector3(1 / Mathf.Max(.01f, Mathf.Abs(scale.x)),
                1 / Mathf.Max(.01f, Mathf.Abs(scale.y)), 1 / Mathf.Max(.01f, Mathf.Abs(scale.z)));
            properties.SetFloat(Strength, Mathf.Clamp01(amount));
            SeaLifeSplash.ConfigureSurfaceClip(properties, waterline);
            renderer.SetPropertyBlock(properties);
            if (!root.activeSelf) root.SetActive(true);
        }

        internal void Hide() { if (root && root.activeSelf) root.SetActive(false); }

        internal void Dispose()
        {
            if (root) Object.Destroy(root);
            if (mesh) Object.Destroy(mesh);
        }

        static Mesh Build(float length, float beam, Color tint)
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var colors = new List<Color>();
            var indices = new List<int>();
            const int segments = 10;
            float arms = .354f; // Tangent of the Kelvin envelope's roughly 19.5 degree half-angle.
            float height = Mathf.Clamp(length * .015f, .045f, .23f);

            void Ribbon(System.Func<float, Vector2> shape, float width, float lift, float opacity)
            {
                int start = vertices.Count;
                for (int row = 0; row <= segments; row++)
                {
                    float along = row / (float)segments;
                    Vector2 here = shape(along);
                    Vector2 delta = shape(Mathf.Min(1, along + .02f)) - shape(Mathf.Max(0, along - .02f));
                    Vector2 side = new Vector2(delta.y, -delta.x).normalized;
                    float halfWidth = width * Mathf.Lerp(.45f, 1, along);
                    for (int cross = -1; cross <= 1; cross++)
                    {
                        Vector2 foot = here + side * (halfWidth * cross);
                        vertices.Add(new Vector3(foot.x, cross == 0 ? lift * Mathf.Lerp(1, .28f, along) : 0, foot.y));
                        uv.Add(new Vector2(along, (cross + 1) * .5f));
                        colors.Add(new Color(tint.r, tint.g, tint.b, opacity));
                    }
                    if (row == segments) continue;
                    for (int cross = 0; cross < 2; cross++)
                    {
                        int a = start + row * 3 + cross;
                        indices.Add(a); indices.Add(a + 3); indices.Add(a + 1);
                        indices.Add(a + 1); indices.Add(a + 3); indices.Add(a + 4);
                    }
                }
            }

            for (int side = -1; side <= 1; side += 2)
            {
                // A rounded leading wave begins just past the nose and wraps back to the waterline.
                Ribbon(t => new Vector2(side * beam * (.025f + .50f * Mathf.Sin(t * 1.57f)),
                        length * (.55f - .59f * t)), beam * .11f, height, 1);
                Ribbon(t => new Vector2(side * beam * (.43f + t * .22f),
                        length * (.13f - t * .59f)), beam * .09f, height * .62f, .74f);
                // A distinct pair of divergent crests carries away from the stern outside the turbulent center.
                for (int row = 0; row < 2; row++)
                {
                    float spacing = row * length * .24f;
                    Ribbon(t => new Vector2(side * (beam * .30f + t * length * arms),
                            -length * (.47f + 1.21f * t) - spacing),
                        beam * (.13f - row * .035f), height * .64f, .72f - row * .19f);
                }
            }
            Ribbon(t => new Vector2(beam * .06f * Mathf.Sin(t * 9f), -length * (.47f + t * .69f)),
                beam * .23f, height * .41f, .79f);
            var result = new Mesh { name = "Displacement crests", hideFlags = HideFlags.DontSave };
            result.SetVertices(vertices);
            result.SetUVs(0, uv);
            result.SetColors(colors);
            result.SetTriangles(indices, 0);
            return result;
        }
    }

}
