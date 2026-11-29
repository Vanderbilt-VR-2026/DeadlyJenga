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

        static readonly float[] RestCheckTimes = { 1, 3 };
        const float RestDistance = .005f;
        readonly Dictionary<Rigidbody, Vector3> lastRest = new Dictionary<Rigidbody, Vector3>();
        int restChecks;
        void OnEnable() { settleUntil = Time.time + SettleSeconds; Calibrated = false; restChecks = 0; lastRest.Clear(); }

        void FixedUpdate()
        {
            if (Calibrated)
            {
                LogBreaks();
                // Rest checks one and three seconds after calibration: a body that has not really moved since the last check
                // goes to sleep (a marginal joint has had time to let go by the second one).
                if (restChecks < RestCheckTimes.Length && Time.time >= settleUntil + RestCheckTimes[restChecks]) { restChecks++; SettleToSleep(); }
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
            SettleToSleep();   // first pass only records where each body is
        }

        // Jointed timber keeps micro-moving and never reaches the sleep threshold on its own, and the joints make the town
        // one solver island, so a few restless bodies keep all of it awake (about 24 ms per physics step instead of 1.6).
        // Once the town has settled, put it to sleep once; pushes, hazards, impacts and broken joints wake bodies again.
        // Put to sleep every body that has not moved more than RestDistance since the previous check. Jointed timber jitters
        // in place (0.1-0.2 m/s but well under a millimetre of net movement), so speed alone cannot tell rest from settling;
        // net movement can. A body still settling or falling keeps going and is checked again later.
        void SettleToSleep()
        {
            foreach (var body in GetComponentsInChildren<Rigidbody>())
            {
                if (body.isKinematic) continue;
                var at = body.position;
                if (lastRest.TryGetValue(body, out var before) && (at - before).sqrMagnitude < RestDistance * RestDistance)
                    body.Sleep();
                lastRest[body] = at;
            }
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
