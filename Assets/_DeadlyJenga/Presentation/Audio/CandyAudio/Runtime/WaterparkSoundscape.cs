using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Observe the visible water attached to each movable module. Inactive sheets are silent.
    public sealed class WaterparkSoundscape : MonoBehaviour
    {
        readonly List<Transform> river = new List<Transform>();
        Transform wheelInlet, pail, bucket, riverVoice, nearest;
        readonly List<Transform> splashLandings = new List<Transform>();
        Transform bowl, generated, closestSplash;
        int scannedChildren;
        bool tipped, inletWasOn;
        int revision = -1;
        float nextRiverSearch;

        void Awake()
        {
            riverVoice = new GameObject("Lazy river audio position").transform;
            riverVoice.SetParent(transform, false);
        }

        void Bind(int currentRevision)
        {
            river.Clear();
            splashLandings.Clear();
            scannedChildren = 0;
            generated = null;
            foreach (Transform child in transform)
                if (child.name == "Generated Castle Blocks" && child.gameObject.activeSelf)
                    generated = child;
            bowl = closestSplash = null;
            nearest = wheelInlet = pail = bucket = null;
            if (!generated) return;
            foreach (var surface in generated.GetComponentsInChildren<MeshRenderer>(true))
            {
                switch (surface.name)
                {
                    case "Striped tipping bucket": bowl = surface.transform; break;
                    case "River water": river.Add(surface.transform); break;
                    case "Wheel inlet water": wheelInlet = surface.transform; break;
                    case "Water from tipping pail": pail = surface.transform; break;
                    case "Pouring water": bucket = surface.transform; break;
                }
            }
            tipped = bowl && Quaternion.Angle(bowl.localRotation, Quaternion.identity) > 6;
            inletWasOn = Visible(wheelInlet);
            revision = currentRevision;
            nextRiverSearch = 0;
        }

        static bool Visible(Transform water) => water && water.gameObject.activeInHierarchy;

        void MechanismSounds(CandyAudioEngine engine)
        {
            if (bowl)
            {
                float angle = Quaternion.Angle(bowl.localRotation, Quaternion.identity);
                if (!tipped && angle > 8)
                {
                    tipped = true;
                    engine.Play(CandySound.WaterparkTipBell, bowl.position, 1, bowl.GetInstanceID());
                }
                else if (tipped && angle < 2)
                {
                    tipped = false;
                    engine.Play(CandySound.WaterparkLatch, bowl.position, 1, bowl.GetInstanceID());
                }
            }
            bool inletOn = Visible(wheelInlet);
            if (wheelInlet && inletWasOn && !inletOn)
                engine.Play(CandySound.WaterparkWheelStop, wheelInlet.position, 1, wheelInlet.GetInstanceID());
            inletWasOn = inletOn;
        }

        void FindSpill(Vector3 listener)
        {
            // The map appends and reuses splash meshes when a new break opens.
            if (generated)
                while (scannedChildren < generated.childCount)
                {
                    var child = generated.GetChild(scannedChildren++);
                    if (child.name == "Splash") splashLandings.Add(child);
                }
            float closest = float.PositiveInfinity;
            closestSplash = null;
            foreach (var landing in splashLandings)
            {
                if (!Visible(landing)) continue;
                float distance = (listener - landing.position).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                closestSplash = landing;
            }
        }

        void Update()
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine || !engine.Listener || MatchChoices.MapId != "mode-tycoon" ||
                !(Services.World is ISyncedWorld world) || world.Root != transform) return;
            if (world.Revision != revision) Bind(world.Revision);

            MechanismSounds(engine);
            if (Time.unscaledTime >= nextRiverSearch)
            {
                FindSpill(engine.Listener.position);
                nextRiverSearch = Time.unscaledTime + .12f;
                float closest = float.PositiveInfinity;
                nearest = null;
                foreach (var panel in river)
                {
                    if (!Visible(panel)) continue;
                    float distance = (engine.Listener.position - panel.position).sqrMagnitude;
                    if (distance >= closest) continue;
                    closest = distance;
                    nearest = panel;
                }
            }
            if (Visible(closestSplash))
                engine.Loop(CandySound.WaterparkBreach, closestSplash, .8f);
            if (Visible(nearest))
            {
                riverVoice.position = nearest.position;
                engine.Loop(CandySound.WaterparkRiver, riverVoice, .8f);
            }
            if (Visible(wheelInlet))
            {
                float pour = Visible(pail) ? Mathf.Clamp01(pail.localScale.x) : 0;
                engine.Loop(CandySound.WaterparkWheel, wheelInlet, .35f + .65f * pour);
            }
            if (Visible(bucket))
                engine.Loop(CandySound.WaterparkBucket, bucket, Mathf.Clamp01(bucket.localScale.x));
        }
    }
}
