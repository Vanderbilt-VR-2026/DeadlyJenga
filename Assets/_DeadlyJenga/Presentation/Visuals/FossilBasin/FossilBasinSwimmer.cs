using DeadlyJenga.CandyAudio;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Presentation
{
    public sealed class FossilBasinSwimmer : MonoBehaviour
    {
        const float Cycle = 32f;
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
        float elapsed, sampledAt = float.NaN;
        public int WaterImpacts { get; private set; }
        public float PatrolSeconds => elapsed;
        public Vector3 PelvisPosition => pelvis.position;
        Transform pelvis;

        internal void Initialize(GameObject model, Material material, AudioClip call)
        {
            map = transform.parent;
            soundscape = map.GetComponent<ExtinctionSoundscape>();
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
            transform.localScale = Vector3.one * 1.65f;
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
            string[] names = { "SnoutContact", "ChestContact", "RightRake", "LeftRake", "TailContact" };
            for (int i = 0; i < names.Length; ++i) contacts[i] = Node(names[i]);
            voice = contacts[0].gameObject.AddComponent<AudioSource>();
            voice.clip = CandyDirectAudio.Clip(CandyDirectAudio.BlackwaterCall, call);
            voice.playOnAwake = false;
            voice.spatialBlend = 1;
            voice.dopplerLevel = 0;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 10;
            voice.maxDistance = 100;
            voice.priority = 145;
            SamplePose(0);
        }

        void LateUpdate() => SamplePose(elapsed + Time.deltaTime);
        void OnDisable() { sampledAt = float.NaN; if (voice) voice.Stop(); if (soundscape) soundscape.StopPatrol(); }

        public void SamplePose(float seconds)
        {
            if (world == null || patrol == null) return;
            float dt = seconds - sampledAt;
            float phase = Mathf.Repeat(seconds, Cycle);
            // Lose forward speed for the rear, regain it during the approach to the breach.
            float orbitTime = seconds - 2.7f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(15, 20, phase))
                + 2.7f * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(24, 28, phase));
            float angle = orbitTime * (2f * Mathf.PI / 53f) - 1.1f;
            if (mapMatrix != map.localToWorldMatrix)
            {
                mapMatrix = map.localToWorldMatrix;
                bounds = world.PlayableBounds;
            }
            float rx = bounds.extents.x + 13 * map.lossyScale.x;
            float rz = bounds.extents.z + 14 * map.lossyScale.x;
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
            if (!continuous && soundscape) soundscape.StopPatrol();
            soundscape?.Patrol(phase, dt, contacts[0].position, at);
            if (continuous && phase >= 17.06f && phase - dt < 17.06f && voice.clip)
            {
                voice.volume = CandyDirectAudio.Gain(CandyDirectAudio.BlackwaterCall) *
                    (soundscape ? soundscape.Mix : .24f);
                voice.Play();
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
                            soundscape?.ClawStroke(point, i == 2);
                        if (i < 2 && phase >= 28 && phase <= 30 && velocity.y < -2)
                            soundscape?.WaterEntry(point, -velocity.y);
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
