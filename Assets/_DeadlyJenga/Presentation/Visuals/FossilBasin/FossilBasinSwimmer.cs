using DeadlyJenga.CandyArt;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class FossilBasinSwimmer : MonoBehaviour
    {
        const float Cycle = 32f, SailPatrolEnd = 6.4f, WakeInterval = .12f, WakeLifetime = .96f;
        Transform map;
        Matrix4x4 mapMatrix;
        Bounds bounds;
        IWorldQuery world;
        Animation animationPlayer;
        AnimationState patrol;
        readonly Transform[] contacts = new Transform[5];
        readonly Vector3[] previous = new Vector3[5];
        readonly float[] gaps = new float[5];
        readonly float[] lastBurst = new float[5];
        CandyWaterSandEffects effects;
        AudioSource voice;
        ExtinctionSoundscape soundscape;
        ExtinctionSoundscape.PatrolAudio patrolAudio;
        SeaLifeDisplacement displacement;
        int route;
        float elapsed, sampledAt = float.NaN;
        public int WaterImpacts { get; private set; }
        public float PatrolSeconds => elapsed;
        public Vector3 PelvisPosition => pelvis.position;
        Transform pelvis, thorax;
        ParticleSystem sailWake, sailSpray, sailBubbles;
        Material sailFoamPaint, sailSprayPaint, sailBubblesPaint;
        Vector3 sailTipLocal;
        float nextWake, lastWakeWater = float.NaN;

        internal void Initialize(GameObject model, Material material, AudioClip call, int route)
        {
            this.route = route;
            map = transform.parent;
            soundscape = map.GetComponent<ExtinctionSoundscape>();
            if (soundscape) patrolAudio = soundscape.RegisterPatrol();
            float wakeScale = Mathf.Clamp(map.lossyScale.x, .35f, 2);
            displacement = new SeaLifeDisplacement(map, gameObject.name, 7.3f * wakeScale, 2.05f * wakeScale,
                new Color(.88f, .87f, .99f));
            world = map.GetComponent<IWorldQuery>();
            var body = Instantiate(model, transform, false);
            var nodes = body.GetComponentsInChildren<Transform>(true);
            Transform Node(string label) => System.Array.Find(nodes, item => item.name == label);
            var muzzle = Node("AxisMuzzle").position - Node("AxisOrigin").position;
            var up = Node("AxisDorsal").position - Node("AxisOrigin").position;
            var basis = Quaternion.LookRotation(Vector3.Cross(muzzle, up), up);
            body.transform.rotation = transform.rotation * Quaternion.Inverse(basis) * body.transform.rotation;
            body.transform.localScale /= muzzle.magnitude / transform.lossyScale.x;
            body.transform.position += transform.position - Node("AxisOrigin").position;
            transform.localScale = Vector3.one * (route == 0 ? 1.65f : 1.48f);
            var skin = body.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.sharedMaterial = material;
            skin.updateWhenOffscreen = true;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            animationPlayer = body.GetComponentInChildren<Animation>();
            if (!animationPlayer || animationPlayer.GetClipCount() == 0)
                throw new System.InvalidOperationException("Blackwater patrol FBX requires its baked legacy animation.");
            animationPlayer.playAutomatically = false;
            animationPlayer.cullingType = AnimationCullingType.AlwaysAnimate;
            animationPlayer.Stop();
            foreach (AnimationState state in animationPlayer) { patrol = state; break; }
            pelvis = Node("Pelvis");
            thorax = Node("Thorax");
            // Rest-space crest vertex (-.88, 2.953) from the authored sail, weighted to the pelvis.
            var axisOrigin = Node("AxisOrigin").position;
            var tip = axisOrigin - (Node("AxisMuzzle").position - axisOrigin) * .88f + (Node("AxisDorsal").position - axisOrigin) * 2.953f;
            sailTipLocal = pelvis.InverseTransformPoint(tip);
            string[] names = { "SnoutContact", "ChestContact", "RightRake", "LeftRake", "TailContact" };
            for (int i = 0; i < names.Length; ++i) contacts[i] = Node(names[i]);
            voice = contacts[0].gameObject.AddComponent<AudioSource>();
            voice.clip = CandyDirectAudio.Clip(CandyDirectAudio.BlackwaterCall, call);
            voice.playOnAwake = false;
            voice.spatialBlend = 1;
            voice.dopplerLevel = 0;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 21;
            voice.maxDistance = 162;
            voice.priority = 95;
            SamplePose(0);
        }

        void LateUpdate() => SamplePose(elapsed + Time.deltaTime);
        void OnDisable()
        {
            sampledAt = float.NaN;
            if (voice) voice.Stop();
            patrolAudio?.Stop();
            displacement?.Hide();
            ClearSailWake();
        }

        void OnDestroy()
        {
            displacement?.Dispose();
            if (soundscape) patrolAudio?.Release();
            if (sailFoamPaint) Destroy(sailFoamPaint);
            if (sailSprayPaint) Destroy(sailSprayPaint);
            if (sailBubblesPaint) Destroy(sailBubblesPaint);
        }

        static Material OwnWakeMaterial(ParticleSystem pool)
        {
            var renderer = pool.GetComponent<ParticleSystemRenderer>();
            var paint = new Material(renderer.sharedMaterial) { hideFlags = HideFlags.DontSave };
            renderer.sharedMaterial = paint;
            return paint;
        }

        void ClearSailWake()
        {
            if (sailWake) sailWake.Clear();
            if (sailSpray) sailSpray.Clear();
            if (sailBubbles) sailBubbles.Clear();
        }

        void SampleSailWake(float seconds, float phase, bool continuous, Vector3 tangent)
        {
            if (!continuous)
            {
                nextWake = seconds;
                ClearSailWake();
                return;
            }
            if (!thorax || phase >= SailPatrolEnd || seconds < nextWake) return;
            nextWake = seconds + WakeInterval;

            var torso = (pelvis.position + thorax.position) * .5f;
            var tip = pelvis.TransformPoint(sailTipLocal);
            float depth = world.WaterHeight(torso) - torso.y;
            float exposed = tip.y - world.WaterHeight(tip);
            if (depth <= .08f) return;
            var heading = tangent.normalized;
            var lateral = Vector3.Cross(Vector3.up, heading);
            float size = Mathf.Clamp(map.lossyScale.x, .35f, 2f);
            EmitSailBubbles(torso, tip, heading, lateral, size);
            if (exposed <= .12f) return;

            // The wake starts where the moving sail intersects the surface and opens aft.
            var cut = Vector3.Lerp(torso, tip, depth / (depth + exposed));
            float waterline = world.WaterHeight(cut);
            if (!CandyWaterSandEffects.OpenWater(new Vector3(cut.x, waterline, cut.z), waterline)) return;
            if (!sailWake)
            {
                sailWake = SeaLifeSplash.MakeSailWake(transform);
                if (!sailWake) return;
                sailFoamPaint = OwnWakeMaterial(sailWake);
                sailSpray = SeaLifeSplash.MakeSailSpray(transform);
                if (sailSpray) sailSprayPaint = OwnWakeMaterial(sailSpray);
            }
            if (!Mathf.Approximately(lastWakeWater, waterline))
            {
                lastWakeWater = waterline;
                SeaLifeSplash.ConfigureSailClip(sailFoamPaint, waterline);
                if (sailSprayPaint) SeaLifeSplash.ConfigureSailClip(sailSprayPaint, waterline);
            }

            for (int strand = -1; strand <= 1; strand += 2)
            {
                var side = lateral * strand;
                var mark = cut - heading * (.30f * size) + side * (.47f * size);
                mark.y = world.WaterHeight(mark);
                if (!CandyWaterSandEffects.OpenWater(mark, mark.y)) continue;
                if (!sailWake.isPlaying) sailWake.Play();
                sailWake.Emit(new ParticleSystem.EmitParams
                {
                    position = mark + Vector3.up * .09f,
                    velocity = side * (.44f * size) - heading * (.24f * size),
                    startSize = 2.18f * size,
                    startLifetime = WakeLifetime,
                    startColor = new Color(.88f, .87f, .94f, .83f)
                }, 1);
                var shoulder = mark + heading * (.83f * size) - side * (.10f * size);
                shoulder.y = world.WaterHeight(shoulder);
                if (CandyWaterSandEffects.OpenWater(shoulder, shoulder.y))
                    sailWake.Emit(new ParticleSystem.EmitParams
                    {
                        position = shoulder + Vector3.up * .12f,
                        velocity = side * (.52f * size) - heading * (.36f * size),
                        startSize = 1.54f * size,
                        startLifetime = WakeLifetime * .6f,
                        startColor = new Color(.95f, .94f, 1f, .94f)
                    }, 1);
                if (!sailSpray) continue;
                if (!sailSpray.isPlaying) sailSpray.Play();
                sailSpray.Emit(new ParticleSystem.EmitParams
                {
                    position = mark + Vector3.up * .17f,
                    velocity = side * (.85f * size) - heading * (.68f * size) + Vector3.up * (1.19f * size),
                    startSize = .27f * size,
                    startLifetime = .30f,
                    startColor = new Color(.95f, .91f, .97f, .75f)
                }, 1);
            }
        }

        void EmitSailBubbles(Vector3 torso, Vector3 crest, Vector3 heading, Vector3 lateral, float size)
        {
            var spine = Vector3.Lerp(torso, crest, .54f);
            float waterline = world.WaterHeight(spine);
            var surface = new Vector3(spine.x, waterline, spine.z);
            if (waterline - spine.y < .22f || !CandyWaterSandEffects.OpenWater(surface, waterline)) return;
            if (!sailBubbles)
            {
                sailBubbles = SeaLifeSplash.MakeSailBubbles(transform);
                if (!sailBubbles) return;
                sailBubblesPaint = OwnWakeMaterial(sailBubbles);
            }
            SeaLifeSplash.ConfigureSailBubbles(sailBubblesPaint, waterline);
            if (!sailBubbles.isPlaying) sailBubbles.Play();
            for (int side = -1; side <= 1; side += 2)
            {
                var outward = lateral * side;
                sailBubbles.Emit(new ParticleSystem.EmitParams
                {
                    position = spine + (outward * .34f - heading * .25f) * size,
                    velocity = (outward * .44f - heading * 1.25f + Vector3.up * .64f) * size,
                    startSize = .37f * size,
                    startLifetime = .68f,
                    startColor = new Color(.59f, .88f, 1f, .81f)
                }, 1);
            }
        }

        void SampleDisplacement(float phase, bool continuous, Vector3 tangent)
        {
            if (!continuous || !thorax || !pelvis)
            {
                displacement.Hide();
                return;
            }
            var torso = (pelvis.position + thorax.position) * .5f;
            var crest = pelvis.TransformPoint(sailTipLocal);
            float waterline = world.WaterHeight(torso);
            float exposure = Mathf.InverseLerp(-.12f, .56f, crest.y - waterline);
            float wet = Mathf.InverseLerp(.42f, -.35f, torso.y - waterline);
            // Fade in on submerged approach and recovery. The established breach splash takes over in air.
            float swim = phase < 6.4f ? 1f : Mathf.InverseLerp(19.5f, 21f, phase) *
                (1 - Mathf.InverseLerp(25.8f, 26.8f, phase));
            swim = Mathf.Max(swim, Mathf.InverseLerp(30.5f, 31.3f, phase));
            displacement.Show(torso, tangent, waterline, swim * wet * exposure);
        }

        public void SamplePose(float seconds)
        {
            if (world == null || patrol == null) return;
            float dt = seconds - sampledAt;
            float phase = Mathf.Repeat(seconds + route * 9.4f, Cycle);
            // Lose forward speed for the rear, regain it during the approach to the breach.
            float orbitTime = seconds - 2.7f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(15, 20, phase))
                + 2.7f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(24, 28, phase));
            float angle = orbitTime * (2f * Mathf.PI / 53f) - 1.1f + route * Mathf.PI;
            if (mapMatrix != map.localToWorldMatrix)
            {
                mapMatrix = map.localToWorldMatrix;
                bounds = world.PlayableBounds;
            }
            float rx = bounds.extents.x + (13 + route * 8) * map.lossyScale.x;
            float rz = bounds.extents.z + (14 + route * 8) * map.lossyScale.x;
            var at = bounds.center + new Vector3(rx * Mathf.Cos(angle), 0, rz * Mathf.Sin(angle));
            at.y = world.WaterHeight(at);
            var tangent = new Vector3(-rx * Mathf.Sin(angle), 0, rz * Mathf.Cos(angle));
            transform.SetPositionAndRotation(at, Quaternion.LookRotation(Vector3.Cross(tangent, Vector3.up)));
            patrol.enabled = true;
            patrol.weight = 1;
            patrol.time = phase / Cycle * patrol.length;
            animationPlayer.Sample();
            patrol.enabled = false;
            bool continuous = dt > 0 && dt <= .5f;
            SampleSailWake(seconds, phase, continuous, tangent);
            SampleDisplacement(phase, continuous, tangent);
            if (!continuous) patrolAudio?.Stop();
            patrolAudio?.Patrol(phase, dt, contacts[0].position, at);
            if (continuous && phase >= 17.06f && phase - dt < 17.06f && voice.clip)
            {
                voice.volume = Mathf.Clamp01(3.15f * CandyDirectAudio.Gain(CandyDirectAudio.BlackwaterCall) *
                    (soundscape ? soundscape.Mix : .24f));
                voice.pitch = route == 0 ? 1 : .88f;
                if (voice.volume > 0) voice.Play();
            }
            for (int i = 0; i < contacts.Length; ++i)
            {
                var p = contacts[i].position;
                float gap = p.y - world.WaterHeight(p);
                if (!continuous) lastBurst[i] = seconds - 1;
                if (continuous && (gap >= 0) != (gaps[i] >= 0) && seconds - lastBurst[i] > .4f)
                {
                    var velocity = (p - previous[i]) / dt;
                    if (Mathf.Abs(velocity.y) > 1.2f)
                    {
                        if (!effects && Services.Session is Component session) effects = session.GetComponent<CandyWaterSandEffects>();
                        var point = Vector3.Lerp(previous[i], p, gaps[i] / (gaps[i] - gap));
                        point.y = world.WaterHeight(point);
                        if ((i == 2 || i == 3) && phase >= 9 && phase <= 14 && velocity.y < 0)
                            patrolAudio?.ClawStroke(point, i == 2);
                        if (i < 2 && phase >= 28 && phase <= 30 && velocity.y < -2)
                            patrolAudio?.WaterEntry(point, -velocity.y);
                        lastBurst[i] = seconds;
                        if (effects)
                        {
                            float width = i == 1 ? 3.4f : i < 2 || i == 4 ? 1.4f : .65f;
                            effects.EmitAnimalSplash(point, width * map.lossyScale.x, velocity);
                            WaterImpacts++;
                        }
                    }
                }
                previous[i] = p;
                gaps[i] = gap;
            }
            sampledAt = elapsed = seconds;
        }
    }
}
