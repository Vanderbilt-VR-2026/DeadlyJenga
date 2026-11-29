using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    // Sets each Shrine City joint's break limits from the load it really carries.
    // For the first seconds after a build every joint is unbreakable while the town settles; the peak force and torque
    // each joint feels are recorded. Then each joint breaks at Multiplier x its own peak (at least the floor), so joints
    // that hold the town up stay strong and lightly loaded ones give way to disasters.
    public sealed class ShrineCityJoints : MonoBehaviour
    {
        struct Entry { public FixedJoint joint; public float peakForce, peakTorque, floorForce, floorTorque, limitForce; public string name; public bool logged; }
        readonly List<Entry> entries = new List<Entry>();
        float settleUntil;
        public float SettleSeconds = 4;
        public float Multiplier = 3;
        public bool Calibrated { get; private set; }
        public int Count => entries.Count;
        // One line per joint that broke after calibration: time, the two bodies, and its break force.
        public readonly List<string> BreakLog = new List<string>();

        public void Track(FixedJoint joint, float floorForce, float floorTorque, string name = "")
        {
            joint.breakForce = Mathf.Infinity;
            joint.breakTorque = Mathf.Infinity;
            entries.Add(new Entry { joint = joint, floorForce = floorForce, floorTorque = floorTorque, name = name });
        }

        // Rest checks once a second after calibration, for up to RestChecks seconds.
        const int RestChecks = 12;
        const float RestDistance = .005f;
        readonly Dictionary<Rigidbody, Vector3> lastRest = new Dictionary<Rigidbody, Vector3>();
        int restChecks; float nextRestCheck;
        // When the whole town was put to sleep (seconds since the build, as in the break log); -1 if it never was.
        public float SleptAt { get; private set; } = -1;
        // Bodies that still moved 5 mm or more at the last rest check (why the town has not slept yet).
        public int StillMoving { get; private set; }
        void OnEnable() { settleUntil = Time.time + SettleSeconds; Calibrated = false; restChecks = 0; lastRest.Clear(); SleptAt = -1; }

        void FixedUpdate()
        {
            if (Calibrated)
            {
                LogBreaks();
                if (SleptAt < 0 && restChecks < RestChecks && Time.time >= nextRestCheck) { restChecks++; nextRestCheck = Time.time + 1; SettleToSleep(); }
                return;
            }
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (!e.joint) continue;
                e.peakForce = Mathf.Max(e.peakForce, e.joint.currentForce.magnitude);
                e.peakTorque = Mathf.Max(e.peakTorque, e.joint.currentTorque.magnitude);
                entries[i] = e;
            }
            if (Time.time < settleUntil) return;
            float scale = ShrineCityLayout.JointScale;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (!e.joint) continue;
                e.joint.breakForce = e.limitForce = Mathf.Max(Multiplier * e.peakForce, e.floorForce) * scale;
                e.joint.breakTorque = Mathf.Max(Multiplier * e.peakTorque, e.floorTorque) * scale;
                entries[i] = e;
            }
            Calibrated = true;
            nextRestCheck = Time.time + 1;
            SettleToSleep();   // first pass only records where each body is
        }

        // Jointed timber keeps micro-moving and never reaches the sleep threshold on its own, and the joints make the town
        // one solver island, so a few restless bodies keep all of it awake (about 24 ms per physics step instead of 1.1).
        // Jitter in place moves well under a millimetre net while settling moves more, so net movement tells them apart.
        // The town sleeps all at once, only when every dynamic body moved less than RestDistance since the previous check:
        // putting part of a jointed group to sleep while its neighbours still move gives the joints between them a sudden
        // velocity jump and breaks them. Pushes, hazards, impacts and broken joints wake bodies again.
        void SettleToSleep()
        {
            var bodies = GetComponentsInChildren<Rigidbody>();
            bool first = lastRest.Count == 0; int moving = 0;
            foreach (var body in bodies)
            {
                if (body.isKinematic) continue;
                var at = body.position;
                if (!lastRest.TryGetValue(body, out var before) || (at - before).sqrMagnitude >= RestDistance * RestDistance) moving++;
                lastRest[body] = at;
            }
            StillMoving = moving;
            if (first || moving > 0) return;
            foreach (var body in bodies) if (!body.isKinematic) body.Sleep();
            SleptAt = Time.time - settleUntil + SettleSeconds;
        }

        void LogBreaks()
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.joint || e.logged) continue;
                e.logged = true; entries[i] = e;
                BreakLog.Add($"t={Time.time - settleUntil + SettleSeconds:F1}s {e.name} limit={e.limitForce:F0}N peak={e.peakForce:F0}N");
            }
        }
    }
}
