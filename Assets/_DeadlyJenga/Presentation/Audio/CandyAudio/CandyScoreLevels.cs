using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Q112: every map's match score now sits at the Waterpark score's loudness (Typhoon Ride),
    // which Evan confirmed is the right level. Loudness was measured offline (ffmpeg EBU R128,
    // integrated LUFS, mono downmix where the clip imports as mono). A score's level is
    // LUFS + 20*log10(bank volume * makeup), so the makeup gain lifts each quieter score to the
    // reference. The engine multiplies it in like CandySoundSuite.MixGain, before the master and
    // music sliders; the AudioSource volume is still clamped to 1, so nothing is pushed past full scale.
    public static class CandyScoreLevels
    {
        public const float ReferenceLufs = -13.7f;   // Typhoon Ride (Waterpark), bank volume 1.0

        public readonly struct Score
        {
            public readonly string map, clip;
            public readonly CandySound sound;
            public readonly float lufs, peakDb, seconds, defaultVolume;
            public Score(string map, string clip, CandySound sound, float lufs, float peakDb, float seconds, float defaultVolume)
            { this.map = map; this.clip = clip; this.sound = sound; this.lufs = lufs; this.peakDb = peakDb; this.seconds = seconds; this.defaultVolume = defaultVolume; }
            // Extra gain on top of the default bank volume that brings this score to the reference.
            public float Makeup => sound == CandySound.WaterparkMusic ? 1 : Mathf.Pow(10, (ReferenceLufs - lufs) / 20) / defaultVolume;
        }

        public static readonly Score[] Scores =
        {
            new("Waterpark", "TyphoonRide", CandySound.WaterparkMusic, -13.7f, -2.1f, 155.5f, 1f),
            new("Every map without its own score", "Music_01", CandySound.Music, -24.5f, -10.6f, 34.3f, .7f),
            new("Walled Castle", "MinstrelOnTheWall", CandySound.WalledCastleMusic, -16.1f, -4.4f, 120f, .73f),
            new("Castle (Cargo)", "DocksideMachinery", CandySound.CargoMusic, -16.1f, -4.8f, 117f, .73f),
            new("Tidal Circuit", "Breakwater", CandySound.ObstacleCircuitMusic, -16.6f, -5.4f, 118.4f, .73f),
            new("Block Spires", "PressureLock", CandySound.PileupMusic, -16.6f, -6.1f, 122f, .73f),
            new("Gingerbread Kingdom", "SnowfallOverTheGables", CandySound.GingerbreadMusic, -17.9f, -3.9f, 120f, .73f),
            new("Extinction Event", "Last Light Over the Basin", CandySound.LastLightOverTheBasin, -15.0f, -.8f, 180f, .68f),
            new("Ice Castle", "FrostRace", CandySignatureSounds.Id("ice-castle/FrostRace"), -14.0f, -1.0f, 158.9f, .6f),
            new("Egyptian Cowboy", "DuskSwagger", CandySignatureSounds.Id("egyptian-cowboy/DuskSwagger"), -15.5f, -1.6f, 153.6f, .52f),
        };

        static Dictionary<CandySound, float> makeup;

        public static float Gain(CandySound sound)
        {
            if (makeup == null)
            {
                makeup = new Dictionary<CandySound, float>();
                foreach (var score in Scores) makeup[score.sound] = score.Makeup;
            }
            return makeup.TryGetValue(sound, out float gain) ? gain : 1;
        }

        // What the engine actually multiplies a cue by (suite and score gains), for checks.
        public static float PlaybackGain(CandySound sound) => CandySoundSuite.MixGain(sound);
    }
}
