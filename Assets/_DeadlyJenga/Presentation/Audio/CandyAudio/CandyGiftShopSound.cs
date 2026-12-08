using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    internal static class CandyGiftShopSound
    {
        internal static readonly CandySound[] Sounds = { CandySound.MarinaCandyLift, CandySound.MarinaCandySnap, CandySound.MarinaCandyChew };

        internal static void Lift(LobbyCandyTake take) => Play(CandySound.MarinaCandyLift, take.Slot.WorldPosition, take.Actor);

        internal static void Bite(LobbyCandyTake take, Vector3 at) =>
            Play(take.Slot.Kind is LobbyCandyKind.GummyBear or LobbyCandyKind.SourWorm or LobbyCandyKind.SugarCherry
                ? CandySound.MarinaCandyChew : CandySound.MarinaCandySnap, at, take.Actor);

        static void Play(CandySound sound, Vector3 point, GameObject actor)
        {
            if (!actor || !CandyAudioEngine.Instance) return;
            CandyAudioEngine.Instance.Play(sound, point, 1, actor.GetInstanceID(), local: false);
        }

        internal static CandyAudioCue DefaultCue(CandySound sound)
        {
            var first = Resources.Load<AudioClip>("CandyAudio/SoundSuite/" + sound + "-1");
            var second = Resources.Load<AudioClip>("CandyAudio/SoundSuite/" + sound + "-2");
            if (!first || !second) return null;
            return new CandyAudioCue
            {
                sound = sound, variants = new[] { first, second }, bus = CandyBus.Character,
                displayName = sound switch
                {
                    CandySound.MarinaCandyLift => "Gift shop candy lift",
                    CandySound.MarinaCandySnap => "Gift shop hard candy bite",
                    _ => "Gift shop soft candy chew"
                },
                category = "Marina",
                triggerNotes = sound == CandySound.MarinaCandyLift
                    ? "Plays when the lobby accepts a candy pickup and the piece leaves its display."
                    : "Plays at first bite on an accepted candy pickup, based on that candy's texture.",
                volume = sound == CandySound.MarinaCandyLift ? .54f : .64f,
                pitch = new Vector2(.96f, 1.04f),
                cooldown = .14f, maxVoices = 3, priority = 72, minDistance = 1.1f, maxDistance = 12f
            };
        }
    }
}
