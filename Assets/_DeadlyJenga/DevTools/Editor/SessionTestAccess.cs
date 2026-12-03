using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Modes;
using System.Reflection;

namespace DeadlyJenga.DevTools.Editor
{
    // Validators look inside the real survivor and hand. DevTools may name any box's classes;
    // gameplay code goes through Core instead.
    public static class SessionTestAccess
    {
        static readonly FieldInfo Sightings = typeof(MatchModeRuntime).GetField("botSightings", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly System.Type SightingType = Sightings.FieldType.GetGenericArguments()[1];
        static readonly FieldInfo RecognizedAt = SightingType.GetField("recognizedAt");
        static readonly FieldInfo Seen = SightingType.GetField("seen");

        internal static bool RecentlyRecognized(this MatchModeRuntime runtime, string observer, string target)
        {
            var history = (System.Collections.IDictionary)Sightings.GetValue(runtime);
            var entry = history[(observer, target)];
            if (entry == null) return false;
            float now = UnityEngine.Time.time;
            return now >= (float)RecognizedAt.GetValue(entry) && now - (float)Seen.GetValue(entry) < .55f;
        }

        public static CastleSurvivor Survivor(this CastlePlaySession session) => session.Player as CastleSurvivor;
        public static CastleHandActor HandActor(this CastlePlaySession session) => session.Hand as CastleHandActor;
        public static CastleBotPopulation Bots(this CastlePlaySession session) => session.SurvivorBots as CastleBotPopulation;
        public static CastleHandBotPopulation Hands(this CastlePlaySession session) => session.HandBots as CastleHandBotPopulation;
        public static IslandLobbyView View(this IslandLobby lobby) => lobby.GetComponent<IslandLobbyView>();
        public static CastleSurvivor Survivor(this IslandLobby lobby) => lobby.Player as CastleSurvivor;
        public static CastleGenerator Generator(this CastlePlaySession session) => Services.World as CastleGenerator;
    }
}
