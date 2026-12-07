#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using Unity.Profiling;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeadlyJenga.CandyAudio
{
    sealed class CandyWalledAudioBubble : IDisposable
    {
        const float AttachRadius = 35f, DetachRadius = 40f;
        const double ScanInterval = .10;
        static readonly ProfilerMarker ScanMarker = new("DJ.WalledAudio.BubbleScan");
        sealed class Entry
        {
            public Transform anchor;
            public CandyBlockAudioPose pose;
            public CandyWalledAudioRelay relay;
            public int removedFrame = -1;
        }
        readonly List<Entry> entries = new();
        readonly HashSet<CandyBlockAudioPose> registered = new();
        string context;
        bool gravityActive;
        float gravityLandingUntil;
        double lastScan, nextScan, maxGap;
        int attached, peakAttached, attaches, detaches, fallbacks, scannedBodies;
        public IWorldQuery Map { get; }
        public int Scans { get; private set; }
        public int ScannedBodies => scannedBodies;
        public int Attached => attached;
        public bool IsNear => context == "near";
        public string Report => $"radius={AttachRadius:F0}m retain={DetachRadius:F0}m nominalScan={ScanInterval*1000:F0}ms " +
            $"maxObservedScanGap={maxGap*1000:F1}ms scans={Scans} fallbackScans={fallbacks} context={context} " +
            $"scanned={scannedBodies} attached={attached} peak={peakAttached} added={attaches} removed={detaches}";

        public CandyWalledAudioBubble(IWorldQuery map)
        {
            Map = map;
            GameEvents.HazardStarted += GravityStarted;
            GameEvents.HazardEnded += GravityEnded;
        }

        public void Add(Transform anchor, CandyBlockAudioPose pose)
        {
            if (registered.Add(pose)) entries.Add(new Entry { anchor=anchor, pose=pose });
        }

        static bool IsLowGravity(HazardType type) => type && type.name == "Low Gravity";
        void GravityStarted(HazardType type, Vector3 _)
        {
            if (!IsLowGravity(type)) return;
            gravityActive = true;
            // Restore the original callback coverage immediately when the field starts.
            Update(CandyAudioEngine.Instance, Services.Session, CandyAudioWorld.NearWalledCollisionListenerForDiagnostics);
        }
        void GravityEnded(HazardType type, Vector3 _)
        {
            if (!IsLowGravity(type)) return;
            gravityActive = false;
            gravityLandingUntil = Time.time + 3f;
        }

        public void Update(CandyAudioEngine engine, ISessionInfo session, bool enabled)
        {
            var view = session?.ActiveCamera;
            string current = !enabled ? "disabled-fallback" :
                gravityActive || CandyFeedback.ActiveLowGravityCycle != 0 || Time.time < gravityLandingUntil ? "gravity-fallback" :
                !engine || !engine.bank || engine.RemoteLive || session == null || session is ILobbyControls ||
                session.IsVR || !view || !view.isActiveAndEnabled || engine.Listener != view.transform ? "listener-fallback" : "near";
            double now = Time.realtimeSinceStartupAsDouble;
            if (current == context && now < nextScan) return;
            nextScan = now + ScanInterval;
            if (Scans > 0) maxGap = Math.Max(maxGap, now - lastScan);
            lastScan = now;
            Scans++;
            context = current;
            bool useBubble = current == "near";
            if (!useBubble) fallbacks++;
            var ear = useBubble ? engine.Listener.position : default;
            using var marker = ScanMarker.Auto();
            attached = 0;
            scannedBodies = 0;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var entry = entries[i];
                if (!entry.anchor || !entry.pose)
                {
                    Detach(entry);
                    registered.Remove(entry.pose);
                    entries[i] = entries[^1];
                    entries.RemoveAt(entries.Count - 1);
                    continue;
                }
                scannedBodies++;
                float limit = entry.relay ? DetachRadius : AttachRadius;
                bool wanted = entry.anchor.gameObject.activeInHierarchy &&
                    (!useBubble || (entry.anchor.position - ear).sqrMagnitude < limit * limit);
                if (wanted && !entry.relay)
                {
                    // Destroy is deferred until frame end. Do not attach a second relay in that frame.
                    if (entry.removedFrame == Time.frameCount)
                    {
                        nextScan = now;
                        continue;
                    }
                    entry.relay = entry.anchor.gameObject.AddComponent<CandyWalledAudioRelay>();
                    entry.relay.Owner = entry.pose;
                    attaches++;
                }
                else if (!wanted) Detach(entry);
                if (entry.relay) attached++;
            }
            peakAttached = Math.Max(peakAttached, attached);
        }

        void Detach(Entry entry)
        {
            if (!entry.relay) return;
            entry.relay.Owner = null;
            Object.Destroy(entry.relay);
            entry.relay = null;
            entry.removedFrame = Time.frameCount;
            detaches++;
        }
        public void Dispose()
        {
            GameEvents.HazardStarted -= GravityStarted;
            GameEvents.HazardEnded -= GravityEnded;
            foreach (var entry in entries) Detach(entry);
            entries.Clear();
            registered.Clear();
        }
    }

    [DisallowMultipleComponent]
    sealed class CandyWalledAudioRelay : MonoBehaviour
    {
        internal CandyBlockAudioPose Owner { get; set; }
        void OnCollisionEnter(Collision collision) { if (Owner) Owner.ObserveCollisionEnter(collision); }
        void OnCollisionStay(Collision collision) { if (Owner) Owner.ObserveCollisionStay(collision); }
    }
}
#endif
