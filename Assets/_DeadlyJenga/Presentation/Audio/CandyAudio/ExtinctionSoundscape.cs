using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed class ExtinctionSoundscape : MonoBehaviour
    {
        // Bearings and distances match the three offshore Jurassic profiles.
        static readonly Vector2[] Islands = { new(-32, 157), new(38, 186), new(-148, 138) };
        static readonly Vector3[] Banks = { new(-10, .12f, -23), new(40, .12f, 0), new(-44, .12f, 6) };
        readonly AudioSource[] shores = new AudioSource[Banks.Length];
        AudioSource air, birds;
        readonly List<PatrolAudio> swimmers = new();
        int island;
        float nextCall;
        bool focused = true;
        internal static ExtinctionSoundscape Active { get; private set; }

        AudioSource Source(string label, string file, CandySound cue, bool loop, float near, float far)
        {
            var child = new GameObject(label);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = CandyDirectAudio.Clip(cue, Resources.Load<AudioClip>("CandyAudio/Extinction/" + file));
            source.loop = loop;
            source.spatialBlend = near > 0 ? 1 : 0;
            source.dopplerLevel = 0;
            source.minDistance = Mathf.Max(1, near);
            source.maxDistance = far;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.priority = loop ? 160 : 140;
            return source;
        }

        void Awake()
        {
            air = Source("Estuary air", "Dusk air", CandyDirectAudio.EstuarineAir, true, 0, 1);
            for (int i = 0; i < shores.Length; i++)
            {
                var source = Source("Tar at footing " + i, "Tar shore", CandyDirectAudio.TarShore, true, 3, 32);
                source.transform.localPosition = Banks[i];
                source.spread = 70;
                shores[i] = source;
            }
            birds = Source("Offshore calls", "Island antiphony", CandyDirectAudio.IslandCalls, false, 20, 290);
        }

        void OnEnable() { Active = this; nextCall = Time.time + 4.2f; }
        void OnDisable()
        {
            if (Active == this) Active = null;
            air.Stop(); birds.Stop();
            foreach (var swimmer in swimmers) swimmer.Stop();
            foreach (var shore in shores) shore.Stop();
        }
        void OnApplicationFocus(bool value) => focused = value;
        internal float Mix
        {
            get
            {
                var engine = CandyAudioEngine.Instance;
                return focused ? (engine && engine.bank ? engine.bank.master * engine.bank.ambience : .24f) : 0;
            }
        }
        static void Loop(AudioSource source, float volume, float offset)
        {
            source.volume = volume;
            if (!source.clip || source.isPlaying || volume <= 0) return;
            source.time = offset * source.clip.length;
            source.Play();
        }

        void Update()
        {
            float mix = Mix;
            Loop(air, mix * .55f * CandyDirectAudio.Gain(CandyDirectAudio.EstuarineAir), 0);
            float shoreGain = mix * .82f * CandyDirectAudio.Gain(CandyDirectAudio.TarShore);
            for (int i = 0; i < shores.Length; i++) Loop(shores[i], shoreGain, .13f + .31f * i);
            birds.volume = mix * .76f * CandyDirectAudio.Gain(CandyDirectAudio.IslandCalls);
            if (Time.time < nextCall || !birds.clip || birds.volume <= 0) return;
            var location = Islands[island];
            birds.transform.localPosition = Quaternion.Euler(0, location.x, 0) * Vector3.forward * location.y + Vector3.up * 8;
            birds.pitch = .92f + island * .075f;
            birds.Play();
            nextCall = Time.time + 21 + island * 4;
            island = (island + 1) % Islands.Length;
        }

        internal PatrolAudio RegisterPatrol()
        {
            var patrol = new PatrolAudio(this);
            swimmers.Add(patrol);
            return patrol;
        }

        // Each Spinosaurus owns its moving sources so one animal cannot relocate or stop another's cues.
        internal sealed class PatrolAudio
        {
            readonly ExtinctionSoundscape owner;
            readonly AudioSource entry, snort, rake, wake, launch;
            float nextImpact;
            internal PatrolAudio(ExtinctionSoundscape owner)
            {
                this.owner = owner;
                snort = owner.Source("Spino surfacing snort", "Spino surfacing snort", CandyDirectAudio.SpinoSnort, false, 7, 85);
                rake = owner.Source("Spino claw rake", "Spino claw rake", CandyDirectAudio.SpinoRake, false, 6, 65);
                wake = owner.Source("Spino sail wake", "Spino sail wake", CandyDirectAudio.SpinoWake, true, 5, 58);
                launch = owner.Source("Spino breach launch", "Spino breach launch", CandyDirectAudio.SpinoLaunch, false, 10, 115);
                entry = owner.Source("Swimmer water impact", "Blackwater entry", CandyDirectAudio.BlackwaterEntry, false, 9, 115);
            }

            internal void Stop()
            {
                if (snort) snort.Stop();
                if (rake) rake.Stop();
                if (wake) wake.Stop();
                if (launch) launch.Stop();
                if (entry) entry.Stop();
            }

            internal void Release()
            {
                Stop();
                owner.swimmers.Remove(this);
                foreach (var source in new[] { snort, rake, wake, launch, entry })
                    if (source) Object.Destroy(source.gameObject);
            }

            internal void Patrol(float phase, float dt, Vector3 muzzle, Vector3 surface)
            {
                snort.transform.position = muzzle;
                wake.transform.position = surface;
                float swim = phase < 6.4f ? Mathf.Clamp01((6.4f - phase) * 2)
                    : Mathf.Min(Mathf.Clamp01((phase - 20) * 2), Mathf.Clamp01((26.15f - phase) * 2))
                    + Mathf.Clamp01(phase - 30.8f);
                float level = swim * owner.Mix * CandyDirectAudio.Gain(CandyDirectAudio.SpinoWake);
                if (level > 0) Loop(wake, level, 0);
                else if (wake.isPlaying) wake.Stop();
                if (dt <= 0 || dt > .5f || float.IsNaN(dt)) return;
                if (phase >= 6.4f && phase - dt < 6.4f) Play(snort, CandyDirectAudio.SpinoSnort);
                if (phase >= 26.15f && phase - dt < 26.15f)
                {
                    launch.transform.position = surface;
                    Play(launch, CandyDirectAudio.SpinoLaunch);
                }
            }

            void Play(AudioSource source, CandySound cue)
            {
                source.volume = owner.Mix * CandyDirectAudio.Gain(cue);
                if (source.clip && source.volume > 0) source.Play();
            }

            internal void ClawStroke(Vector3 point, bool right)
            {
                rake.transform.position = point;
                rake.pitch = right ? .94f : 1.06f;
                Play(rake, CandyDirectAudio.SpinoRake);
            }

            internal void WaterEntry(Vector3 point, float speed)
            {
                if (Time.time < nextImpact || !entry.clip || owner.Mix <= 0) return;
                float gain = owner.Mix * CandyDirectAudio.Gain(CandyDirectAudio.BlackwaterEntry);
                if (gain <= 0) return;
                entry.transform.position = point;
                entry.volume = gain;
                entry.pitch = Mathf.Lerp(1.08f, .88f, Mathf.InverseLerp(2, 14, speed));
                entry.PlayOneShot(entry.clip, Mathf.Lerp(.3f, 1, Mathf.InverseLerp(2, 14, speed)));
                nextImpact = Time.time + 1.4f;
            }
        }
    }
}
