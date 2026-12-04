using System.Collections.Generic;
using UnityEngine;
using S = DeadlyJenga.CandyAudio.MarinaHarborSounds.Sound;

namespace DeadlyJenga.CandyAudio
{
    // Hull and engine sounds that ride on a boat (Q53). Visual boats call Attach once.
    // Cheap on Quest: only the nearest boat loops, only the two nearest play one-shots,
    // and all boats share the same pooled voices and clips.
    [DisallowMultipleComponent]
    public sealed class CandyBoatAudio : MonoBehaviour
    {
        public enum Kind { Boat, Moored, CruiseShip }
        public const int LoopingBoats = 1, EventBoats = 2, LoopingShips = 1;

        public Kind kind;
        static readonly List<CandyBoatAudio> all = new();
        static float nextRank;
        int rank = int.MaxValue;
        float lastY, sink, deepest, nextSlap, nextCreak, nextRigging, voicePitch = 1;
        bool sinking;

        public static IReadOnlyList<CandyBoatAudio> All => all;
        public int Rank => rank;

        public static CandyBoatAudio Attach(Transform boat, Kind kind)
        {
            if (!boat) return null;
            var audio = boat.GetComponent<CandyBoatAudio>();
            if (!audio) audio = boat.gameObject.AddComponent<CandyBoatAudio>();
            audio.kind = kind;
            return audio;
        }

        void OnEnable()
        {
            all.Add(this);
            lastY = transform.position.y;
            voicePitch = 1 + Mathf.Sin(GetInstanceID() * 1.618f) * .04f;
            nextSlap = Time.time + Random.Range(.5f, 2.5f);
            nextCreak = Time.time + Random.Range(3f, 9f);
            nextRigging = Time.time + Random.Range(2f, 8f);
        }

        void OnDisable() { all.Remove(this); rank = int.MaxValue; }

        // Closest boats of the same group get the lowest rank. Runs twice a second for all boats.
        static void RankAll(Vector3 ear)
        {
            foreach (var boat in all)
            {
                bool ship = boat.kind == Kind.CruiseShip;
                float d = (boat.transform.position - ear).sqrMagnitude;
                int closer = 0;
                foreach (var other in all)
                    if (other != boat && (other.kind == Kind.CruiseShip) == ship &&
                        (other.transform.position - ear).sqrMagnitude < d) closer++;
                boat.rank = closer;
            }
        }

        void Update()
        {
            var engine = CandyAudioEngine.Instance;
            float dt = Time.deltaTime;
            var p = transform.position;
            float speed = dt > 0 ? (p.y - lastY) / dt : 0;
            lastY = p.y;
            if (!engine || !engine.bank || !engine.Listener || dt <= 0) return;
            if (Time.unscaledTime >= nextRank) { nextRank = Time.unscaledTime + .5f; RankAll(engine.Listener.position); }

            if (kind == Kind.CruiseShip)
            {
                if (rank < LoopingShips) engine.LoopCue(MarinaHarborSounds.Describe(S.CruiseDrone), transform, 1, false, voicePitch);
                return;
            }
            if (rank >= EventBoats) return;
            if (rank < LoopingBoats)
            {
                engine.LoopCue(MarinaHarborSounds.Describe(S.HullLap), transform, 1);
                engine.LoopCue(MarinaHarborSounds.Describe(S.EngineIdle), transform, kind == Kind.Moored ? .8f : 1, false, voicePitch);
            }

            // Hull slap when the bob turns from sinking to rising; deeper bobs slap harder.
            sink = Mathf.Lerp(sink, speed, .35f);
            if (sink < -.02f) { sinking = true; deepest = Mathf.Min(deepest, sink); }
            else if (sinking && sink >= 0)
            {
                sinking = false;
                float depth = Mathf.Clamp01(-deepest / .45f);
                deepest = 0;
                if (Time.time >= nextSlap - 1.2f) Slap(engine, p, .45f + .55f * depth, depth > .55f && Random.value < .45f);
            }
            if (Time.time >= nextSlap) Slap(engine, p, Random.Range(.35f, .6f), Random.value < .12f);   // calm water still laps
            if (Time.time >= nextCreak)
            {
                nextCreak = Time.time + Random.Range(6f, 14f);
                engine.PlayCue(MarinaHarborSounds.Describe(S.Creak), p + Vector3.up * .4f, Random.Range(.5f, .9f), GetInstanceID());
            }
            if (Time.time >= nextRigging)
            {
                nextRigging = Time.time + Random.Range(5f, 12f);
                engine.PlayCue(MarinaHarborSounds.Describe(S.Rigging), p + transform.forward * .8f + Vector3.up * .6f, Random.Range(.45f, .85f), GetInstanceID());
            }
        }

        void Slap(CandyAudioEngine engine, Vector3 at, float gain, bool splash)
        {
            nextSlap = Time.time + Random.Range(1.8f, 4.2f);
            engine.PlayCue(MarinaHarborSounds.Describe(S.HullSlap), at, gain, GetInstanceID());
            if (splash) engine.PlayCue(MarinaHarborSounds.Describe(S.Splash), at, gain * .8f, GetInstanceID());
        }
    }
}
