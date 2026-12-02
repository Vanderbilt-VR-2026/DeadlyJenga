using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public static class IceCastleAmbience
    {
        public static readonly string[] Layers = { "FloeCoast", "BlueGrotto", "PalaceGlass" };
        static readonly CandyAudioCue[] defaults = new CandyAudioCue[3];

        public static CandyAudioCue Describe(int index)
        {
            if (defaults[index] != null) return defaults[index];
            var name = Layers[index];
            return defaults[index] = new CandyAudioCue {
                sound = CandySignatureSounds.Id("ice-castle/" + name),
                variants = new[] { Resources.Load<AudioClip>("CandyAudio/IceCastle/" + name) },
                bus = CandyBus.Ambience, loop = true, volume = .68f, priority = 168,
                pitch = Vector2.one, maxVoices = 1
            };
        }

        public static void Mix(CandyAudioEngine engine, Transform map, bool sheltered)
        {
            var ear = engine.Listener;
            var p = map.InverseTransformPoint(ear.position);
            float enclosed = sheltered ? 1 : 0;
            float low = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(5, 12, p.y));
            float coast = Mathf.Lerp(.90f, .31f, enclosed);
            Layer(0, coast, enclosed * .48f);
            Layer(1, enclosed * low * .76f, 0);
            Layer(2, enclosed * (1-low) * .66f, 0);

            void Layer(int index, float level, float muffle)
            {
                if (level < .005f) return;
                var fallback = Describe(index);
                var cue = engine.TryGetCue(fallback.sound, out var authored) ? authored : fallback;
                engine.LoopCue(cue, ear, level, true, muffling: muffle);
            }
        }
    }
}
