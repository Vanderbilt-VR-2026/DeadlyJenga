using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    // Third-person speed and jump powerup auras (approved Blender study, 28 Nov).
    // Speed: lime wind streams wrapping the body and trailing back, with foot sparks.
    // Jump: violet spiral ribbons, a glow ring under the feet with an outgoing pulse, and a burst on each powered jump.
    // The local first-person player only gets the floor ring; the on-screen powerup tint is left exactly as it was.
    [DisallowMultipleComponent]
    public sealed class CandyPowerupAuras : MonoBehaviour
    {
        static readonly Color Lime = new Color(.66f, 1, .12f), Lemon = new Color(.95f, 1, .55f);
        static readonly Color Violet = new Color(.61f, .27f, 1), Magenta = new Color(1, .35f, .92f);
        const int Streams = 4, Spirals = 3, SpiralPoints = 28, RingPoints = 48;
        const float FadeIn = .25f, FadeOut = .4f, BlinkSeconds = 3, PulseSeconds = .8f, BurstSeconds = .35f;
        // Q93: the first widths (4.5%, 3% of body height, 2.5 cm rings) with a thin soft core all but vanished on
        // Quest: no bloom, lower resolution and foveation. Wider ribbons with a solid core read at match distances.
        public const float StreamWidth = .07f, SpiralWidth = .05f, RingWidth = .045f;
        // How much the glow also covers what is behind it (0 = additive only, which washes out on bright sand).
        public const float GlowBody = .6f;

        sealed class Aura
        {
            public Transform root, owner;
            public ITimedEffects timed;
            public Vector2 strength;       // speed, jump (0..1 after fades)
            public Vector2 lastRemaining;
            public float retrigger, burst, footOffset, verticalSpeed, groundSpeed, height = 1.1f, nextMeasure;
            public Vector3 lastPosition;
            public bool local, seen;
            public TrailRenderer[] streams;
            public Transform[] streamPoints;
            public LineRenderer[] spirals;
            public LineRenderer ring, innerRing, pulse, burstRing;
            public ParticleSystem sparks;
        }

        static CandyPowerupAuras instance;
        readonly Dictionary<string, Aura> auras = new Dictionary<string, Aura>();
        readonly List<string> stale = new List<string>();
        Material glow;
        EffectType speedType, jumpType;
        // Characters' own effect timers, looked up again every two seconds.
        readonly Dictionary<string, ITimedEffects> timers = new Dictionary<string, ITimedEffects>();
        float refreshTimers;

        ITimedEffects TimedFor(IMatchRuntime match, string actor)
        {
            if (!timers.TryGetValue(actor, out var timed) || timed is Object gone && !gone)
            {
                var root = match.FindParticipantRoot(actor);
                timers[actor] = timed = root ? root.GetComponent<ITimedEffects>() : null;
            }
            return timed;
        }
        Texture2D soft;

        public static int ActiveCount => instance ? instance.auras.Count : 0;
        public static bool TryGetStrength(string actor, out Vector2 strength)
        {
            strength = Vector2.zero;
            if (!instance || actor == null || !instance.auras.TryGetValue(actor, out var aura)) return false;
            strength = aura.strength;
            return true;
        }

        void OnEnable() => instance = this;
        void OnDisable() { if (instance == this) instance = null; Clear(); }
        void OnDestroy() { Clear(); if (glow) Destroy(glow); if (soft) Destroy(soft); }

        void LateUpdate()
        {
            var match = MatchRuntime.Current;
            float dt = Time.deltaTime;
            if (!speedType) speedType = Resources.Load<EffectType>("Powerups/Speed2x");
            if (!jumpType) jumpType = Resources.Load<EffectType>("Powerups/Jump3x");
            if (Time.time >= refreshTimers) { refreshTimers = Time.time + 2; timers.Clear(); }
            foreach (var aura in auras.Values) aura.seen = false;
            // Without a match equipment list (lobby, or a mode without one) characters still carry their own timers.
            var equipment = match?.Frame?.equipment ?? System.Array.Empty<EquipmentState>();
            foreach (var item in equipment)
            {
                if (item == null || string.IsNullOrEmpty(item.actor)) continue;
                // A power can run beside a held weapon (Q94), with its own timer.
                var power = item.Power;
                float speed = power == EquipmentKind.Speed ? item.PowerSecondsLeft : 0;
                float jump = power == EquipmentKind.Jump ? item.PowerSecondsLeft : 0;
                // Map pickups apply the effect straight to the character, so read its own timers too.
                if (auras.TryGetValue(item.actor, out var known) && known.timed != null)
                {
                    speed = Mathf.Max(speed, known.timed.SecondsRemaining(speedType));
                    jump = Mathf.Max(jump, known.timed.SecondsRemaining(jumpType));
                }
                else if (known == null)
                {
                    var timed = TimedFor(match, item.actor);
                    if (timed != null)
                    {
                        speed = Mathf.Max(speed, timed.SecondsRemaining(speedType));
                        jump = Mathf.Max(jump, timed.SecondsRemaining(jumpType));
                    }
                }
                if (!auras.TryGetValue(item.actor, out var aura))
                {
                    if (speed <= 0 && jump <= 0) continue;
                    var owner = match.FindParticipantRoot(item.actor);
                    if (!owner) continue;
                    aura = Build(owner, item.actor == match.LocalActorId);
                    auras[item.actor] = aura;
                }
                aura.seen = true;
                Present(aura, new Vector2(speed, jump), dt);
            }
            // Characters outside the equipment list (for example survivor bots) still carry their own timers.
            foreach (var mover in Tracked.Movers)
            {
                if (!(mover is Component body) || !body || !(mover is ITimedEffects timed)) continue;
                string key = body.GetComponent<IModeActor>()?.ActorId;
                if (string.IsNullOrEmpty(key)) key = "mover:" + body.GetInstanceID();
                if (auras.TryGetValue(key, out var aura) && aura.seen) continue;
                var remaining = new Vector2(timed.SecondsRemaining(speedType), timed.SecondsRemaining(jumpType));
                if (aura == null)
                {
                    if (remaining == Vector2.zero) continue;
                    bool covered = false;
                    foreach (var other in auras.Values) covered |= other.owner == body.transform;
                    if (covered) continue;
                    aura = Build(body.transform, body.gameObject == Services.Session?.Player?.gameObject);
                    auras[key] = aura;
                }
                aura.seen = true;
                Present(aura, remaining, dt);
            }
            stale.Clear();
            foreach (var pair in auras)
            {
                var aura = pair.Value;
                if (!aura.seen) Present(aura, Vector2.zero, dt);
                if (!aura.owner || aura.strength == Vector2.zero && aura.burst <= 0) stale.Add(pair.Key);
            }
            foreach (var key in stale) { Release(auras[key]); auras.Remove(key); }
        }

        void Present(Aura aura, Vector2 remaining, float dt)
        {
            if (!aura.owner) return;
            // A fresh pickup while active pushes the timer back up: flash once and stop the end blink.
            if (remaining.x > aura.lastRemaining.x + 1 && aura.lastRemaining.x > 0 ||
                remaining.y > aura.lastRemaining.y + 1 && aura.lastRemaining.y > 0) aura.retrigger = 1;
            aura.lastRemaining = remaining;
            aura.strength.x = Mathf.MoveTowards(aura.strength.x, remaining.x > 0 ? 1 : 0, dt / (remaining.x > 0 ? FadeIn : FadeOut));
            aura.strength.y = Mathf.MoveTowards(aura.strength.y, remaining.y > 0 ? 1 : 0, dt / (remaining.y > 0 ? FadeIn : FadeOut));
            aura.retrigger = Mathf.MoveTowards(aura.retrigger, 0, dt * 2.5f);

            // Body measurements: feet, height, ground and vertical speed.
            if (Time.time >= aura.nextMeasure)
            {
                aura.nextMeasure = Time.time + 1;
                var bounds = BodyBounds(aura.owner);
                aura.height = Mathf.Clamp(bounds.size.y, .5f, 2.6f);
                aura.footOffset = bounds.min.y - aura.owner.position.y;
            }
            var feet = aura.owner.position + Vector3.up * aura.footOffset;
            // A teleport or respawn would otherwise draw the streams as long straight lines.
            bool jumped = (feet - aura.lastPosition).sqrMagnitude > 1;
            if (jumped) foreach (var trail in aura.streams) trail.Clear();
            if (dt > 0 && !jumped)
            {
                var move = (feet - aura.lastPosition) / dt;
                aura.groundSpeed = Mathf.Lerp(aura.groundSpeed, new Vector2(move.x, move.z).magnitude, dt * 8);
                float vertical = move.y;
                if (aura.strength.y > .5f && vertical > 4 && aura.verticalSpeed < 1.5f) aura.burst = 1;
                aura.verticalSpeed = vertical;
            }
            aura.lastPosition = feet;
            aura.burst = Mathf.MoveTowards(aura.burst, 0, dt / BurstSeconds);

            float t = Time.time, h = aura.height;
            float speedShown = aura.strength.x * Blink(remaining.x) * (1 + aura.retrigger * .6f);
            float jumpShown = aura.strength.y * Blink(remaining.y) * (1 + aura.retrigger * .6f);
            aura.root.position = feet;
            aura.root.rotation = Quaternion.Euler(0, aura.owner.eulerAngles.y, 0);

            // Speed streams orbit the torso below the face and trail behind as the player moves.
            bool showBody = !aura.local;
            for (int i = 0; i < Streams; i++)
            {
                var point = aura.streamPoints[i];
                float angle = t * 2.4f + i * Mathf.PI * 2 / Streams;
                float y = h * (.38f + .16f * Mathf.Sin(t * 1.7f + i * 1.9f));
                point.localPosition = new Vector3(Mathf.Cos(angle) * h * .3f, y, Mathf.Sin(angle) * h * .26f);
                var trail = aura.streams[i];
                trail.enabled = showBody && speedShown > .01f;
                trail.time = Mathf.Lerp(.16f, .42f, Mathf.InverseLerp(1, 9, aura.groundSpeed));
                trail.widthMultiplier = StreamWidth * h;
                var color = Color.Lerp(Lime, Lemon, i * .3f);
                trail.startColor = new Color(color.r, color.g, color.b, .85f * speedShown);
                trail.endColor = new Color(Lime.r, Lime.g, Lime.b, 0);
                if (!trail.enabled) trail.Clear();
            }
            var emission = aura.sparks.emission;
            emission.rateOverTime = showBody && speedShown > .01f ? Mathf.Clamp(aura.groundSpeed * 3, 0, 30) * speedShown : 0;

            // Jump: three spiral ribbons rise from the feet to the shoulders and turn slowly.
            for (int s = 0; s < Spirals; s++)
            {
                var line = aura.spirals[s];
                line.enabled = showBody && jumpShown > .01f;
                if (!line.enabled) continue;
                float lift = 1 + aura.burst * .25f, tight = 1 - aura.burst * .35f;
                for (int p = 0; p < SpiralPoints; p++)
                {
                    float u = p / (SpiralPoints - 1f);
                    float a = u * Mathf.PI * 2 * 1.1f + t * 2.2f + s * Mathf.PI * 2 / Spirals;
                    float r = h * (.34f - .1f * u) * tight;
                    line.SetPosition(p, new Vector3(Mathf.Cos(a) * r, u * h * .8f * lift, Mathf.Sin(a) * r));
                }
                line.widthMultiplier = SpiralWidth * h;
                line.startColor = new Color(Violet.r, Violet.g, Violet.b, .1f * jumpShown);
                line.endColor = new Color(Magenta.r, Magenta.g, Magenta.b, .85f * jumpShown);
            }

            // The floor ring (also shown to the local player, under their own feet) with an outgoing pulse.
            float pulse = (t % PulseSeconds) / PulseSeconds;
            SetRing(aura.ring, h * .48f, Violet, .7f * jumpShown);
            SetRing(aura.innerRing, h * .3f, Magenta, .5f * jumpShown);
            SetRing(aura.pulse, h * Mathf.Lerp(.3f, .9f, pulse), Magenta, (1 - pulse) * .6f * jumpShown);
            float burstScale = Mathf.Lerp(.6f, 1.15f, 1 - aura.burst);
            SetRing(aura.burstRing, h * burstScale, Color.Lerp(Magenta, Color.white, .45f), aura.burst * aura.strength.y);
        }

        // Last three seconds blink at 4 Hz so the end is readable.
        static float Blink(float remaining) =>
            remaining > 0 && remaining < BlinkSeconds ? (Mathf.Repeat(Time.time * 4, 1) < .5f ? 1 : .35f) : 1;

        static void SetRing(LineRenderer ring, float radius, Color color, float alpha)
        {
            ring.enabled = alpha > .01f;
            if (!ring.enabled) return;
            for (int i = 0; i < RingPoints; i++)
            {
                float a = i * Mathf.PI * 2 / RingPoints;
                // The ring object is turned to lie flat, so its circle is drawn in its own X/Y plane, 3 cm above the feet.
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, -.03f));
            }
            ring.startColor = ring.endColor = new Color(color.r, color.g, color.b, alpha);
        }

        static Bounds BodyBounds(Transform owner)
        {
            Bounds bounds = new Bounds(owner.position + Vector3.up * .55f, new Vector3(.4f, 1.1f, .4f));
            bool first = true;
            // Every visible body part (skinned or not); weapon effects and trails are left out.
            foreach (var renderer in owner.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is ParticleSystemRenderer ||
                    renderer is TrailRenderer || renderer is LineRenderer) continue;
                if (renderer.bounds.size.y > 4) continue;
                if (first) { bounds = renderer.bounds; first = false; }
                else bounds.Encapsulate(renderer.bounds);
            }
            return bounds;
        }

        Aura Build(Transform owner, bool local)
        {
            EnsureMaterial();
            var aura = new Aura { owner = owner, local = local, timed = owner.GetComponent<ITimedEffects>() };
            aura.root = new GameObject("Powerup aura").transform;
            aura.root.SetParent(transform, false);
            var start = BodyBounds(owner);
            aura.footOffset = start.min.y - owner.position.y;
            aura.height = Mathf.Clamp(start.size.y, .5f, 2.6f);
            aura.nextMeasure = Time.time + 1;
            aura.lastPosition = owner.position + Vector3.up * aura.footOffset;
            aura.root.position = aura.lastPosition;
            aura.streams = new TrailRenderer[Streams];
            aura.streamPoints = new Transform[Streams];
            for (int i = 0; i < Streams; i++)
            {
                var point = new GameObject("Speed stream " + i).transform;
                point.SetParent(aura.root, false);
                var trail = point.gameObject.AddComponent<TrailRenderer>();
                trail.sharedMaterial = glow;
                trail.minVertexDistance = .03f;
                trail.textureMode = LineTextureMode.Stretch;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;
                trail.widthCurve = new AnimationCurve(new Keyframe(0, 1), new Keyframe(1, .15f));
                trail.emitting = true;
                trail.enabled = false;
                aura.streams[i] = trail;
                aura.streamPoints[i] = point;
            }
            aura.spirals = new LineRenderer[Spirals];
            for (int s = 0; s < Spirals; s++)
            {
                aura.spirals[s] = Line(aura.root, "Jump spiral " + s, SpiralPoints, false);
                aura.spirals[s].widthCurve = new AnimationCurve(new Keyframe(0, .4f), new Keyframe(.5f, 1), new Keyframe(1, .3f));
            }
            aura.ring = Line(aura.root, "Jump floor ring", RingPoints, true);
            aura.innerRing = Line(aura.root, "Jump inner ring", RingPoints, true);
            aura.pulse = Line(aura.root, "Jump ring pulse", RingPoints, true);
            aura.burstRing = Line(aura.root, "Jump take-off ring", RingPoints, true);
            foreach (var ring in new[] { aura.ring, aura.innerRing, aura.pulse, aura.burstRing }) ring.widthMultiplier = RingWidth;

            // Small lemon sparks kicked back off the feet while running.
            var sparks = new GameObject("Speed foot sparks").AddComponent<ParticleSystem>();
            sparks.transform.SetParent(aura.root, false);
            sparks.transform.localPosition = Vector3.up * .05f;
            var main = sparks.main;
            main.startLifetime = .35f; main.startSpeed = 1.6f; main.startSize = .04f;
            main.gravityModifier = .5f; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(Lemon, Color.white);
            main.maxParticles = 40;
            var shape = sparks.shape; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 35; shape.radius = .12f;
            shape.rotation = new Vector3(-150, 0, 0);
            var emission = sparks.emission; emission.rateOverTime = 0;
            var render = sparks.GetComponent<ParticleSystemRenderer>();
            render.sharedMaterial = glow; render.renderMode = ParticleSystemRenderMode.Stretch; render.velocityScale = .08f;
            render.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            aura.sparks = sparks;
            return aura;
        }

        LineRenderer Line(Transform parent, string name, int points, bool loop)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.useWorldSpace = false;
            line.loop = loop;
            line.positionCount = points;
            line.sharedMaterial = glow;
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = loop ? LineAlignment.TransformZ : LineAlignment.View;
            if (loop) line.transform.localRotation = Quaternion.Euler(90, 0, 0);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        void EnsureMaterial()
        {
            if (glow) return;
            // Soft across the ribbon width so streams read as glowing light, not flat strips.
            soft = new Texture2D(4, 32, TextureFormat.RGBA32, false) { name = "Aura soft ribbon", wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 32; y++)
            {
                float across = 1 - Mathf.Abs(y / 31f * 2 - 1);
                float value = Mathf.SmoothStep(0, 1, Mathf.Clamp01(across * 1.8f));
                for (int x = 0; x < 4; x++) soft.SetPixel(x, y, new Color(1, 1, 1, value));
            }
            soft.Apply();
            // Our own additive shader from Resources: URP's Particles/Unlit, found by name, is not in Quest builds,
            // so the auras never appeared on device.
            glow = new Material(GlowShader) { name = "Powerup aura glow", enableInstancing = true };
            glow.SetTexture("_BaseMap", soft);
            glow.SetFloat("_Body", GlowBody);
        }

        internal static Shader GlowShader
        {
            get
            {
                var shader = Resources.Load<Shader>("CandyScenery/CandyFxGlow");
                if (shader && shader.isSupported) return shader;
                return Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Universal Render Pipeline/Unlit");
            }
        }

        void Release(Aura aura) { if (aura.root) Destroy(aura.root.gameObject); }

        void Clear()
        {
            foreach (var aura in auras.Values) Release(aura);
            auras.Clear();
        }
    }
}
