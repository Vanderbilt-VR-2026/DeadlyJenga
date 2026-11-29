using System.Collections.Generic;
using DeadlyJenga.Core;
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
        const int RestChecks = 30;
        const float RestDistance = .005f;
        readonly Dictionary<Rigidbody, Vector3> lastRest = new Dictionary<Rigidbody, Vector3>();
        int restChecks; float nextRestCheck;
        // When the whole town was put to sleep (seconds since the build, as in the break log); -1 if it never was.
        public float SleptAt { get; private set; } = -1;
        // Bodies that still moved 5 mm or more at the last rest check (why the town has not slept yet).
        public int StillMoving { get; private set; }
        void OnEnable()
        {
            settleUntil = Time.time + SettleSeconds; Calibrated = false; restChecks = 0; lastRest.Clear(); SleptAt = -1;
            GameEvents.HazardStarted += OnHazard; GameEvents.Pushed += OnPushed;
        }
        void OnDisable() { GameEvents.HazardStarted -= OnHazard; GameEvents.Pushed -= OnPushed; }

        // ---- Freezing the huge compound bodies once the town sleeps ----
        // A frozen body is kinematic: it cannot jitter, and it splits the town into smaller solver islands, so a player on one
        // building no longer keeps the whole town awake. It turns dynamic again the moment anything could move it.
        sealed class Frozen
        {
            public Rigidbody body; public string name; public bool frozen;
            public Vector3 at; public Quaternion turn;
            public readonly List<FixedJoint> joints = new List<FixedJoint>();
            public readonly List<Rigidbody> neighbours = new List<Rigidbody>();
            public readonly List<Vector3> neighbourAt = new List<Vector3>();
            public float releasedAt = -1; public Vector3 releasePose;
        }
        // Real break limits of joints held unbreakable while a body they touch is frozen: a frozen body is infinite mass, so a
        // still-settling neighbour would load the joint far beyond anything the timber carries when both move.
        readonly Dictionary<FixedJoint, (float force, float torque)> heldLimits = new Dictionary<FixedJoint, (float, float)>();
        readonly List<Frozen> freezable = new List<Frozen>();
        readonly Dictionary<Rigidbody, Frozen> byBody = new Dictionary<Rigidbody, Frozen>();
        const float NeighbourMove = .02f, HitSpeed = 1;
        public int FrozenCount { get; private set; }
        public int ReleasedCount { get; private set; }
        public float MaxReleaseJump { get; private set; }
        // One line per release: time, body, reason.
        public readonly List<string> ReleaseLog = new List<string>();

        public void AddFreezable(Rigidbody body, string name)
        {
            if (!body || byBody.ContainsKey(body)) return;
            var f = new Frozen { body = body, name = name };
            freezable.Add(f); byBody.Add(body, f);
        }

        void Freeze() { foreach (var f in freezable) FreezeOne(f); }

        void FreezeOne(Frozen f)
        {
            {
                if (!f.body || f.body.isKinematic || f.releasedAt >= 0) return;
                f.joints.Clear(); f.neighbours.Clear(); f.neighbourAt.Clear();
                foreach (var e in entries)
                {
                    if (!e.joint) continue;
                    var owner = e.joint.GetComponent<Rigidbody>(); var other = e.joint.connectedBody;
                    if (owner != f.body && other != f.body) continue;
                    f.joints.Add(e.joint);
                    var n = owner == f.body ? other : owner;
                    if (n && !f.neighbours.Contains(n)) { f.neighbours.Add(n); f.neighbourAt.Add(n.position); }
                }
                foreach (var j in f.joints)
                {
                    if (!heldLimits.ContainsKey(j)) heldLimits.Add(j, (j.breakForce, j.breakTorque));
                    j.breakForce = Mathf.Infinity; j.breakTorque = Mathf.Infinity;
                }
                f.at = f.body.position; f.turn = f.body.rotation;
                f.body.isKinematic = true; f.frozen = true; FrozenCount++;
                var contact = f.body.GetComponent<ShrineCityFrozenContact>();
                if (!contact) contact = f.body.gameObject.AddComponent<ShrineCityFrozenContact>();
                contact.tracker = this;
            }
        }

        public bool IsFrozen(Rigidbody body) => body && byBody.TryGetValue(body, out var f) && f.frozen;

        public void Release(Rigidbody body, string reason)
        {
            if (!body || !byBody.TryGetValue(body, out var f) || !f.frozen) return;
            f.frozen = false; FrozenCount--; ReleasedCount++;
            // Its joints get their real limits back (a joint shared with another still-frozen body stays held until that one goes).
            foreach (var joint in f.joints)
            {
                if (!joint || !heldLimits.TryGetValue(joint, out var limit)) continue;
                var owner = joint.GetComponent<Rigidbody>(); var other = joint.connectedBody;
                var partner = owner == f.body ? other : owner;
                if (IsFrozen(partner)) continue;
                joint.breakForce = limit.force; joint.breakTorque = limit.torque; heldLimits.Remove(joint);
            }
            f.body.isKinematic = false; f.body.WakeUp();
            f.releasedAt = Time.time; f.releasePose = f.body.position;
            ReleaseLog.Add($"t={Time.time - settleUntil + SettleSeconds:F1}s {f.name}: {reason}");
            // Anything resting on or jointed to it must notice: wake its neighbours, and release frozen ones, or they would pin it.
            foreach (var n in f.neighbours)
            {
                if (!n) continue;
                if (IsFrozen(n)) Release(n, "jointed to released " + f.name);
                else if (!n.isKinematic) n.WakeUp();
            }
        }

        public void ReleaseAll(string reason) { foreach (var f in freezable) if (f.frozen) Release(f.body, reason); }

        void OnHazard(HazardType type, Vector3 at) => ReleaseAll("hazard " + (type ? type.name : "started"));

        void OnPushed(GameObject who, Vector3 force)
        {
            var body = who ? who.GetComponentInParent<Rigidbody>() : null;
            if (!IsFrozen(body)) return;
            Release(body, "pushed");
            // The push met a kinematic body and did nothing. Apply it as the velocity change it is, directly on the now-dynamic body,
            // so it is not lost on the step the body stops being kinematic.
            body.linearVelocity += force;
        }

        // Called by ShrineCityFrozenContact when something hits a frozen body.
        internal void Hit(Rigidbody body, float speed) { if (speed > HitSpeed) Release(body, $"hit at {speed:F1} m/s"); }

        void CheckFrozen()
        {
            foreach (var f in freezable)
            {
                if (!f.frozen) { TrackJump(f); continue; }
                if (!f.body) continue;
                string why = null;
                foreach (var j in f.joints) if (!j) { why = "joint broke"; break; }
                if (why == null)
                    for (int i = 0; i < f.neighbours.Count; i++)
                    {
                        var n = f.neighbours[i];
                        if (!n || !n.gameObject.activeInHierarchy) { why = "neighbour removed"; break; }
                        if ((n.position - f.neighbourAt[i]).sqrMagnitude > NeighbourMove * NeighbourMove) { why = "neighbour moved"; break; }
                    }
                if (why != null) Release(f.body, why);
            }
        }

        // How far a released body moves in its first 0.1 s: a free fall covers about 5 cm, so more is a pop from joint error.
        void TrackJump(Frozen f)
        {
            if (f.releasedAt < 0 || !f.body || Time.time - f.releasedAt > .1f) return;
            MaxReleaseJump = Mathf.Max(MaxReleaseJump, Vector3.Distance(f.body.position, f.releasePose));
        }

        void FixedUpdate()
        {
            if (Calibrated)
            {
                LogBreaks();
                if ((SleptAt < 0 || FrozenCount + ReleasedCount < freezable.Count) && restChecks < RestChecks && Time.time >= nextRestCheck)
                { restChecks++; nextRestCheck = Time.time + 1; SettleToSleep(); }
                CheckFrozen();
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
            var moved = new HashSet<Rigidbody>();
            foreach (var body in bodies)
            {
                if (body.isKinematic) continue;
                var at = body.position;
                if (!lastRest.TryGetValue(body, out var before) || (at - before).sqrMagnitude >= RestDistance * RestDistance) { moving++; moved.Add(body); }
                lastRest[body] = at;
            }
            StillMoving = moving;
            if (first) return;
            if (moving > 0)
            {
                // Part of the town keeps moving (a survivor standing on it, say): still freeze each huge body that, with all its
                // jointed neighbours, has stopped. Bodies near the movement stay dynamic.
                foreach (var f in freezable)
                {
                    if (f.frozen || f.releasedAt >= 0 || !f.body || moved.Contains(f.body)) continue;
                    bool still = true;
                    foreach (var e in entries)
                    {
                        if (!e.joint) continue;
                        var owner = e.joint.GetComponent<Rigidbody>(); var other = e.joint.connectedBody;
                        if ((owner == f.body && moved.Contains(other)) || (other == f.body && moved.Contains(owner))) { still = false; break; }
                    }
                    if (still) FreezeOne(f);
                }
                return;
            }
            Freeze();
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
