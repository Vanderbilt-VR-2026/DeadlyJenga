using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    // Q53 boat sounds and Q54 lobby footsteps (procedural, made for Deadly Jenga; see MarinaHarborAudioSources.md).
    // Clips live in Resources/CandyAudio/MarinaHarbor. A bank cue with the same id overrides these defaults.
    public static class MarinaHarborSounds
    {
        public enum Sound { HullLap, EngineIdle, CruiseDrone, HullSlap, Splash, Creak, Rigging, SandStep, WoodStep }

        public static readonly string[] Keys =
            { "boat-hull-lap", "boat-engine-idle", "cruise-ship-drone", "boat-hull-slap", "boat-splash",
              "boat-creak", "boat-rigging", "lobby-sand-step", "lobby-wood-step" };
        public static readonly string[] Files =
            { "BoatHullLap", "BoatEngineIdle", "CruiseShipDrone", "BoatHullSlap", "BoatSplash",
              "BoatCreak", "BoatRigging", "FootstepLobbySand", "FootstepLobbyWood" };
        public static readonly int[] Counts = { 3, 3, 3, 5, 4, 4, 5, 6, 6 };
        public static readonly string[] Titles =
            { "Boat hull lapping", "Boat engine idle", "Cruise ship engine drone", "Boat hull slap", "Boat splash",
              "Boat hull creak", "Boat rope and metal clank", "Lobby sand footstep", "Lobby wood footstep" };
        public static readonly string[] Triggers =
        {
            "Loops on the nearest moored or toy boat (one at a time) while the listener is within 30 m.",
            "Quiet idle chug looped with the hull lapping on the nearest boat, within 40 m.",
            "Loops on the nearest Marina cruise ship only; heard faintly out to 450 m.",
            "Each time a boat's bob turns from sinking to rising (louder for deeper bobs); otherwise every 1.8-4.2 s. Two nearest boats.",
            "Sometimes added to a deep bob's hull slap. Two nearest boats.",
            "Random hull creak every 6-14 s on the two nearest boats.",
            "Random mooring rope thump or cleat/chain clank every 5-12 s on the two nearest boats.",
            "Grounded stride on the lobby's sand (the Marina's sand art under the player). Replaces the island sand step there.",
            "Grounded stride on the lobby's wooden dock, bridge, decks and the arrival couch circle."
        };

        static readonly CandyAudioCue[] cues = new CandyAudioCue[Keys.Length];

        public static CandySound Id(Sound sound) => CandySignatureSounds.Id("marina/" + Keys[(int)sound]);

        public static CandyAudioCue Describe(Sound sound)
        {
            int i = (int)sound;
            if (cues[i] != null) return cues[i];
            var clips = new AudioClip[Counts[i]];
            for (int k = 0; k < clips.Length; k++)
                clips[k] = Resources.Load<AudioClip>("CandyAudio/MarinaHarbor/" + Files[i] + "-" + (k + 1).ToString("00"));
            bool step = sound == Sound.SandStep || sound == Sound.WoodStep;
            bool loop = sound <= Sound.CruiseDrone;
            var cue = new CandyAudioCue
            {
                sound = Id(sound), displayName = Titles[i], triggerNotes = Triggers[i],
                category = step ? "Player / Movement" : "Map ambience / Marina",
                variants = System.Array.FindAll(clips, c => c), loop = loop,
                bus = step ? CandyBus.Character : CandyBus.Ambience,
                pitch = loop ? Vector2.one : new Vector2(.93f, 1.07f),
                cooldown = step ? .08f : .25f,
                maxVoices = step ? 5 : loop ? 1 : 2,
                priority = step ? 160 : loop ? 200 : 190,
                minDistance = step ? 2 : sound == Sound.CruiseDrone ? 60 : 3,
                maxDistance = step ? 65 : sound switch { Sound.CruiseDrone => 450, Sound.EngineIdle => 40, Sound.HullLap => 30, _ => 35 }
            };
            cue.volume = sound switch
            {
                Sound.SandStep => .42f, Sound.WoodStep => .42f,
                Sound.HullLap => .7f, Sound.EngineIdle => .35f, Sound.CruiseDrone => .5f,
                Sound.Splash => .65f, Sound.HullSlap => .6f, _ => .5f
            };
            return cues[i] = cue;
        }
    }
}
