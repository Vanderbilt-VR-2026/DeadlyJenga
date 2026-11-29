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

        public float SecondSleepDelay = 3;
        bool secondSleep;
        void OnEnable() { settleUntil = Time.time + SettleSeconds; Calibrated = false; secondSleep = false; }

        void FixedUpdate()
        {
            if (Calibrated)
            {
                LogBreaks();
                // A second rest, after any marginal joint has had time to let go.
                if (!secondSleep && Time.time >= settleUntil + SecondSleepDelay) { secondSleep = true; SettleToSleep(); }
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
            SettleToSleep();
        }

        // Jointed timber keeps micro-moving and never reaches the sleep threshold on its own, and the joints make the town
        // one solver island, so a few restless bodies keep all of it awake (about 24 ms per physics step instead of 1.6).
        // Once the town has settled, put it to sleep once; pushes, hazards, impacts and broken joints wake bodies again.
        void SettleToSleep()
        {
            foreach (var body in GetComponentsInChildren<Rigidbody>())
                // Only resting bodies: a piece that is really falling (a joint let go) keeps falling. Settling jitter in the
                // jointed hall runs at 0.1-0.2 m/s, so the cut-off sits well above it (0.5 m/s, 0.5 rad/s).
                if (!body.isKinematic && body.linearVelocity.sqrMagnitude < .25f && body.angularVelocity.sqrMagnitude < .25f)
                { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; body.Sleep(); }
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
