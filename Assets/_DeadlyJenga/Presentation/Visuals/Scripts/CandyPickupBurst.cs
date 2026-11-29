using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // Small helpers for the pickup particle systems (idle sparkles and collect bursts).
    static class CandyPickupParticles
    {
        // Builds a particle system on an inactive object. Call Start() when it is set up.
        public static ParticleSystem Create(Transform parent, string name, int max, Material material)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var system = go.AddComponent<ParticleSystem>();
            var main = system.main;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.useUnscaledTime = true;
            main.playOnAwake = true;
            main.startSpeed = 0;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            return system;
        }

        public static void Start(ParticleSystem system) => system.gameObject.SetActive(true);

        // A random pick between a few fixed colours.
        public static ParticleSystem.MinMaxGradient Pick(params Color[] colors)
        {
            var keys = new GradientColorKey[colors.Length];
            for (int i = 0; i < colors.Length; i++)
                keys[i] = new GradientColorKey(colors[i], (i + 1f) / colors.Length);
            var gradient = new Gradient { mode = GradientMode.Fixed };
            gradient.SetKeys(keys, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return new ParticleSystem.MinMaxGradient(gradient) { mode = ParticleSystemGradientMode.RandomColor };
        }

        // Fades particles in quickly and out at the end of their life.
        public static void FadeOut(ParticleSystem system, float fadeIn)
        {
            var color = system.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(fadeIn > 0 ? 0 : 1, 0), new GradientAlphaKey(1, Mathf.Max(.01f, fadeIn)),
                    new GradientAlphaKey(0, 1) });
            color.color = new ParticleSystem.MinMaxGradient(gradient);
        }

        public static void Velocity(ParticleSystem system, Vector2 x, Vector2 y, Vector2 z)
        {
            var velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.x = new ParticleSystem.MinMaxCurve(x.x, x.y);
            velocity.y = new ParticleSystem.MinMaxCurve(y.x, y.y);
            velocity.z = new ParticleSystem.MinMaxCurve(z.x, z.y);
        }

        public static void Stretch(ParticleSystem system, float velocityScale, float lengthScale)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = velocityScale;
            renderer.lengthScale = lengthScale;
        }

        public static void Burst(ParticleSystem system, int count)
        {
            var main = system.main;
            main.loop = false;
            main.duration = .1f;
            var emission = system.emission;
            emission.rateOverTime = 0;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0, (short)count) });
        }

        public static void Tumble(ParticleSystem system, Mesh mesh)
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = mesh;
            var main = system.main;
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
            var spin = system.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-9, 9);
            spin.y = new ParticleSystem.MinMaxCurve(-9, 9);
            spin.z = new ParticleSystem.MinMaxCurve(-9, 9);
        }
    }

    // The short pop played when a pickup is collected. It animates its rings and flashes, then destroys itself.
    sealed class CandyPickupBurst : MonoBehaviour
    {
        public enum Style { Weapon, Speed, Jump }

        const float Life = .7f;

        struct Pulse
        {
            public Renderer renderer;
            public Vector3 fromScale, toScale, fromPosition, toPosition;
            public float delay, length;
            public Color color;
        }

        static MaterialPropertyBlock block;
        Pulse[] pulses;
        int pulseCount;
        float born;

        // position = where the core floated, ground = height of the pad, radius = size of the pickup.
        public static void Spawn(Transform parent, Style style, Vector3 position, float ground, float radius)
        {
            if (!CandyPickupArt.Ready) return;
            var root = new GameObject("Pickup collect burst");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, Quaternion.identity);
            var burst = root.AddComponent<CandyPickupBurst>();
            burst.born = Time.unscaledTime;
            burst.pulses = new Pulse[4];
            float floor = ground - position.y;
            var sparkle = CandyPickupArt.Sparkle;

            if (style == Style.Weapon)
            {
                var drops = CandyPickupParticles.Create(root.transform, "Burst droplets", 26, sparkle);
                Configure(drops, 26, radius * .9f, new Vector2(1.6f, 3.2f), new Vector2(.3f, .5f),
                    new Vector2(.02f, .04f), .5f, CandyPickupArt.Cyan, CandyPickupArt.Pink, Color.white, CandyPickupArt.Sugar);
                CandyPickupParticles.Stretch(drops, .08f, 1.6f);
                CandyPickupParticles.Start(drops);

                var shards = CandyPickupParticles.Create(root.transform, "Burst shell shards", 10, sparkle);
                Configure(shards, 10, radius * .8f, new Vector2(1f, 2.2f), new Vector2(.35f, .55f),
                    new Vector2(radius * .16f, radius * .3f), .8f, CandyPickupArt.Cyan, CandyPickupArt.Pink, Color.white);
                CandyPickupParticles.Tumble(shards, CandyPickupArt.Shard);
                CandyPickupParticles.Start(shards);

                burst.AddPulse(CandyPickupArt.FlatRing, CandyPickupArt.Ribbon, Quaternion.Euler(20, 0, 12),
                    Vector3.zero, Vector3.zero, radius * .6f, radius * 2.1f, 0, .3f, CandyPickupArt.Cyan * 1.6f);
                var pad = Vector3.up * (floor + .006f);
                burst.AddPulse(CandyPickupArt.Quad, CandyPickupArt.WeaponPad, Quaternion.identity,
                    pad, pad, radius * 2.3f, radius * 3f, 0, .35f, CandyPickupArt.Cyan * 2f);
            }
            else if (style == Style.Speed)
            {
                var streaks = CandyPickupParticles.Create(root.transform, "Burst speed streaks", 24, sparkle);
                Configure(streaks, 24, .2f, new Vector2(4f, 7f), new Vector2(.25f, .4f),
                    new Vector2(.03f, .05f), 0, CandyPickupArt.Lime, CandyPickupArt.Lemon, CandyPickupArt.Ice);
                var shape = streaks.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.rotation = new Vector3(90, 0, 0);
                CandyPickupParticles.Stretch(streaks, .06f, 3f);
                CandyPickupParticles.Start(streaks);

                var shards = CandyPickupParticles.Create(root.transform, "Burst bolt shards", 12, sparkle);
                Configure(shards, 12, .3f, new Vector2(2f, 4f), new Vector2(.35f, .55f),
                    new Vector2(.05f, .09f), .6f, CandyPickupArt.Lime, CandyPickupArt.Lemon, CandyPickupArt.LimeHot);
                CandyPickupParticles.Tumble(shards, CandyPickupArt.Shard);
                CandyPickupParticles.Start(shards);

                var low = Vector3.up * (floor + .03f);
                burst.AddPulse(CandyPickupArt.FlatRing, CandyPickupArt.Ribbon, Quaternion.identity,
                    low, low, .3f, 1.2f, 0, .3f, CandyPickupArt.Lime * 1.5f);
            }
            else
            {
                var low = Vector3.up * (floor + .1f);
                for (int i = 0; i < 3; i++)
                {
                    var tone = Color.Lerp(CandyPickupArt.Violet, CandyPickupArt.Magenta, i * .3f) * 1.7f;
                    burst.AddPulse(CandyPickupArt.FlatRing, CandyPickupArt.Ribbon, Quaternion.identity,
                        low, low + Vector3.up * (1.5f + i * .4f), .38f, .28f, i * .07f, .45f, tone);
                }
                var sparks = CandyPickupParticles.Create(root.transform, "Burst rising sparkles", 30, sparkle);
                Configure(sparks, 30, .25f, new Vector2(3f, 6f), new Vector2(.35f, .6f),
                    new Vector2(.02f, .04f), .3f, CandyPickupArt.Magenta, Color.white, CandyPickupArt.Violet);
                var shape = sparks.shape;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 14;
                shape.radius = .25f;
                shape.rotation = new Vector3(-90, 0, 0);
                CandyPickupParticles.Stretch(sparks, .08f, 1.5f);
                CandyPickupParticles.Start(sparks);
            }

            burst.Update();
            Destroy(root, Life);
        }

        static void Configure(ParticleSystem system, int count, float radius, Vector2 speed, Vector2 life, Vector2 size,
            float gravity, params Color[] colors)
        {
            var main = system.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = gravity;
            main.startColor = CandyPickupParticles.Pick(colors);
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            CandyPickupParticles.Burst(system, count);
            CandyPickupParticles.FadeOut(system, 0);
        }

        void AddPulse(Mesh mesh, Material material, Quaternion rotation, Vector3 from, Vector3 to,
            float fromScale, float toScale, float delay, float length, Color color)
        {
            if (!mesh || !material || pulseCount >= pulses.Length) return;
            var go = new GameObject("Burst pulse", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.transform.localRotation = rotation;
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            pulses[pulseCount++] = new Pulse
            {
                renderer = renderer, fromPosition = from, toPosition = to,
                fromScale = Vector3.one * fromScale, toScale = Vector3.one * toScale,
                delay = delay, length = length, color = color
            };
        }

        void Update()
        {
            block ??= new MaterialPropertyBlock();
            float age = Time.unscaledTime - born;
            for (int i = 0; i < pulseCount; i++)
            {
                var pulse = pulses[i];
                if (!pulse.renderer) continue;
                float t = (age - pulse.delay) / pulse.length;
                pulse.renderer.enabled = t >= 0 && t < 1;
                if (!pulse.renderer.enabled) continue;
                float ease = 1 - (1 - t) * (1 - t);
                var target = pulse.renderer.transform;
                target.localPosition = Vector3.Lerp(pulse.fromPosition, pulse.toPosition, ease);
                target.localScale = Vector3.Lerp(pulse.fromScale, pulse.toScale, ease);
                var color = pulse.color;
                color.a = 1 - t;
                block.Clear();
                block.SetColor("_BaseColor", color);
                pulse.renderer.SetPropertyBlock(block);
            }
            if (age > Life) Destroy(gameObject);
        }
    }
}
