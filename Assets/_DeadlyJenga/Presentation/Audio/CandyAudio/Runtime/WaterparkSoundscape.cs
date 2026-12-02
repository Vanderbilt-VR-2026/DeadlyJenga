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
            nearest = wheelInlet = pail = bucket = null;
            foreach (var surface in GetComponentsInChildren<MeshRenderer>(true))
            {
                switch (surface.name)
                {
                    case "River water": river.Add(surface.transform); break;
                    case "Wheel inlet water": wheelInlet = surface.transform; break;
                    case "Water from tipping pail": pail = surface.transform; break;
                    case "Pouring water": bucket = surface.transform; break;
                }
            }
            revision = currentRevision;
            nextRiverSearch = 0;
        }

        static bool Visible(Transform water) => water && water.gameObject.activeInHierarchy;

        void Update()
        {
            var engine = CandyAudioEngine.Instance;
            if (!engine || !engine.Listener || MatchChoices.MapId != "mode-tycoon" ||
                !(Services.World is ISyncedWorld world) || world.Root != transform) return;
            if (world.Revision != revision) Bind(world.Revision);

            if (Time.unscaledTime >= nextRiverSearch)
            {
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
