using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public static class IceCastleAmbience
    {
        public static readonly string[] Layers = { "FloeCoast", "BlueGrotto", "PalaceGlass" };
        static readonly CandyAudioCue[] defaults = new CandyAudioCue[3];
        static CandyAudioCue score;
        public static CandyAudioCue Score => score ??= new CandyAudioCue {
            sound = CandySignatureSounds.Id("ice-castle/FrostRace"),
            variants = new[] { Resources.Load<AudioClip>("CandyAudio/IceCastle/FrostRace") },
            bus = CandyBus.Music, loop = true, priority = 90, pitch = Vector2.one, maxVoices = 1
        };

        public enum Action { Sail, Rope, Stair, Slab }
        static readonly string[] clips = { "BrigCanvas", "BrigRope", "FrostedStep", "SlabSplash" };
        static readonly CandyAudioCue[] actions = new CandyAudioCue[clips.Length];

        public static CandyAudioCue DescribeAction(Action action)
        {
            int i = (int)action;
            if (actions[i] != null) return actions[i];
            bool ship = action == Action.Sail || action == Action.Rope;
            return actions[i] = new CandyAudioCue {
                sound = CandySignatureSounds.Id("ice-castle/" + clips[i]),
                variants = new[] { Resources.Load<AudioClip>("CandyAudio/IceCastle/" + clips[i]) },
                bus = ship ? CandyBus.Ambience : action == Action.Stair ? CandyBus.Character : CandyBus.World,
                volume = ship ? .68f : .85f, priority = ship ? 160 : 100, pitch = Vector2.one,
                minDistance = ship ? 5 : 2, maxDistance = action == Action.Slab ? 65 : ship ? 45 : 22,
                maxVoices = ship ? 1 : 4, cooldown = action == Action.Stair ? .12f : .3f
            };
        }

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
            // The two water channels run under the eastern and western approaches.
            float distance = Mathf.Min(ChannelDistance(p, 12, 8), ChannelDistance(p, -135, -14));
            float nearWater = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3, 21, distance));
            float level = sheltered ? Mathf.Lerp(.23f, .57f, nearWater) : Mathf.Lerp(.78f, .90f, nearWater);
            float muffle = sheltered ? Mathf.Lerp(.58f, .22f, nearWater) : 0;
            var fallback = Describe(0);
            var cue = engine.TryGetCue(fallback.sound, out var authored) ? authored : fallback;
            engine.LoopCue(cue, ear, level, true, muffling: muffle);
        }

        static float ChannelDistance(Vector3 point, float x, float endZ)
            => Vector3.Distance(point, new Vector3(x, .08f, Mathf.Clamp(point.z, -49, endZ)));
    }
}
