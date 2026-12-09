using System;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using UnityEngine;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace DeadlyJenga.CastlePrototype
{
    sealed class NetworkHudReader
    {
        ISessionInfo previousSession;
        Component previousConnection;
        int previousVersion;
        bool previousHost;
        double previousTime;
        long previousState, previousHuman, previousBot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            NetworkDiagnosticsHud.CreateReader = () => new NetworkHudReader().Read;
            NetworkDiagnosticsHud.LobbyBotTest = session =>
                session is IslandLobby lobby && lobby.CanToggleNetworkTestBots
                    ? (lobby.NetworkTestBotsEnabled, lobby.ToggleNetworkTestBots)
                    : null;
        }

        string Read(ISessionInfo session)
        {
            if (session is IslandLobby lobby && lobby.Room && lobby.Room.Connected)
                return ReadLobby(lobby);
            if (session is CastlePlaySession match &&
                match.TryGetComponent<CastleFusionSession>(out var connection) && connection.DiagnosticsConnected)
                return ReadMatch(session, connection);

            previousConnection = null;
            return "Network HUD\nNo multiplayer connection";
        }

        string ReadLobby(IslandLobby lobby)
        {
            var room = lobby.Room;
            bool host = room.IsHost;
            var state = host ? room.LobbyStateSent : room.LobbyStateReceived;
            var human = lobby.HumanPoseUpdates;
            var bot = lobby.BotPoseUpdates;
            double now = Time.unscaledTimeAsDouble;
            double elapsed = BeginSample(lobby, room, room.ConnectionGeneration, host, now);

            string stateRate = Rate(state.Count, previousState, elapsed);
            string humanRate = Rate(human.Count, previousHuman, elapsed);
            string botRate = Rate(bot.Count, previousBot, elapsed);
            previousState = state.Count;
            previousHuman = human.Count;
            previousBot = bot.Count;

            string path = host ? "Lobby state sent" : "Lobby state received";
            string bots = host ? $"Bots simulated here  {lobby.SurvivorBots?.Count ?? 0}" : $"Bot poses received  {botRate}/s";
            string receipt = host ? $"  |  Room ack age  {Milliseconds(room.OldestLobbyReceiptSeconds)}" : "";
            return $"Lobby  •  {(host ? "Host" : "Guest")}  •  {room.HumanCount} players\n" +
                $"Fusion RTT  {Milliseconds(room.PeerRttSeconds)}{receipt}\n" +
                $"{path}  {stateRate}/s  |  Last  {Age(state, now)}\n" +
                $"Human poses received  {humanRate}/s  |  Last  {Age(human, now)}\n{bots}";
        }

        string ReadMatch(ISessionInfo session, CastleFusionSession connection)
        {
            bool host = connection.IsHost;
            var applied = connection.WorldUpdatesApplied;
            long count = host ? connection.WorldTransfersSubmitted : applied.Count;
            double now = Time.unscaledTimeAsDouble;
            double elapsed = BeginSample(session, connection, 0, host, now);
            string rate = Rate(count, previousState, elapsed);
            previousState = count;
            string label = host ? "World transfers sent" : "World snapshots applied";
            string age = host ? "" : $"  |  Last  {Age(applied, now)}";
            return $"Match  •  {(host ? "Host" : "Guest")}\n" +
                $"Fusion RTT  {Milliseconds(connection.PeerRttSeconds)}\n{label}  {rate}/s{age}";
        }

        double BeginSample(ISessionInfo session, Component connection, int version, bool host, double now)
        {
            bool same = ReferenceEquals(session, previousSession) && connection == previousConnection &&
                version == previousVersion && host == previousHost;
            double elapsed = same ? now - previousTime : 0;
            previousSession = session;
            previousConnection = connection;
            previousVersion = version;
            previousHost = host;
            previousTime = now;
            return elapsed;
        }

        static string Rate(long count, long previous, double elapsed) =>
            elapsed > 0 && count >= previous ? ((count - previous) / elapsed).ToString("F1") : "–";
        static string Milliseconds(double seconds) => seconds > 0 ? $"{seconds * 1000:F0} ms" : "–";
        static string Age(NetworkUpdateCounter counter, double now) =>
            counter.Count > 0 ? $"{Math.Max(0, now - counter.LastAt):F2}s" : "–";
    }
}
