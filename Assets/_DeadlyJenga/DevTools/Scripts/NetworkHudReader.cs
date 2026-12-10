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
        NetworkUpdateCounter previousHuman, previousBot, previousCaptured, previousPublished, previousBotSent;
        NetworkUpdateCounter previousRoom, previousPages, previousBlocks, previousForecasts;
        long previousWorldCount, previousWorldBytes;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            NetworkDiagnosticsHud.CreateReader = () => new NetworkHudReader().Read;
            NetworkDiagnosticsHud.ReadConnectionNotice = () =>
            {
                var room = IslandRoomConnection.Instance;
                return room ? (room.LastNetworkIssue, room.LastNetworkDetail, room.LastNetworkIssueAt) : default;
            };
            NetworkDiagnosticsHud.LobbyBotTest = session =>
                session is IslandLobby lobby && lobby.CanToggleNetworkTestBots
                    ? (lobby.NetworkTestBotsEnabled, lobby.ToggleNetworkTestBots)
                    : null;
            NetworkDiagnosticsHud.BlockStreamTest = session =>
                session is CastlePlaySession match && match.TryGetComponent<CastleFusionSession>(out var fusion) &&
                fusion.CanToggleBlockStreaming ? (fusion.BlockStreaming, fusion.ToggleBlockStreaming) : null;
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
            double elapsed = BeginSample(lobby, room, room.ConnectionGeneration, host);
            var state = host ? room.LobbyStateSent : room.LobbyStateReceived;
            string roomRate = Sample(state, ref previousRoom, elapsed);
            string actors = ReadActors("Humans in", lobby.LobbyHumanPoses, ref previousHuman, elapsed);
            string bots = host ? $"Bots simulated here  {lobby.SurvivorBots?.Count ?? 0}" :
                ReadActors("Bots in", lobby.LobbyBotPoses, ref previousBot, elapsed);
            string receipt = host ? $"  |  Room ack  {Milliseconds(room.OldestLobbyReceiptSeconds)}" : "";
            string captured = CountRate(room.LobbyPoseCaptured, ref previousCaptured, elapsed);
            string published = Sample(room.LobbyPosePublished, ref previousPublished, elapsed);
            return $"Lobby  •  {(host ? "Host" : "Guest")}  •  {room.HumanCount} players\n" +
                $"Fusion RTT  {Milliseconds(room.PeerRttSeconds)}{receipt}\n" +
                $"Room state {(host ? "out" : "in")}  {roomRate}\n" +
                $"Poses captured  {captured}/s  |  Out  {published}\n{actors}\n{bots}";
        }

        string ReadMatch(ISessionInfo session, CastleFusionSession connection)
        {
            bool host = connection.IsHost;
            double elapsed = BeginSample(session, connection, 0, host);
            var applied = connection.WorldUpdatesApplied;
            long count = host ? connection.WorldTransfersSubmitted : applied.Count;
            long bytes = host ? connection.WorldPayloadBytesSubmitted : applied.Bytes;
            string checkpoints = Rate(count, previousWorldCount, elapsed);
            string checkpointBytes = Rate(bytes, previousWorldBytes, elapsed, 1000);
            previousWorldCount = count;
            previousWorldBytes = bytes;
            string humans = ReadActors("Humans in", connection.MatchHumanPoses, ref previousHuman, elapsed);
            string bots = host ? "Bots out  " + Sample(connection.BotPosePublished, ref previousBotSent, elapsed) :
                ReadActors("Bots in", connection.MatchBotPoses, ref previousBot, elapsed);
            string captured = CountRate(connection.HumanPoseCaptured, ref previousCaptured, elapsed);
            string published = Sample(connection.HumanPosePublished, ref previousPublished, elapsed);
            string pages = Sample(connection.MotionPages, ref previousPages, elapsed);
            string blocks = CountRate(connection.MotionBlocks, ref previousBlocks, elapsed);
            string motionHealth = host
                ? $"Deferred pages  {connection.PendingMotionPages}  |  Oldest  {Milliseconds(connection.OldestDeferredMotionPageSeconds)}"
                : $"Last checkpoint corrections to settled blocks  {connection.SettledCheckpointCorrections}";
            if (connection.BlockForecastMap)
                motionHealth += host ? $"  |  Forecasts {CountRate(connection.BlockForecastSamples, ref previousForecasts, elapsed)}/s" :
                    $"\nForecasting {connection.ForecastingBlocks} blocks  |  Oldest {Milliseconds(connection.OldestBlockForecastSeconds)}";
            if (connection.MotionMapId == "block-spires")
                motionHealth += $"  |  Fusion crates {connection.NativeForecastBlockCount}";
            var hazards = connection.DisasterUpdates;
            string disasterAge = hazards.Count == 0 ? "–" : Milliseconds(Time.unscaledTimeAsDouble - hazards.LastAt);
            return $"{connection.MotionMapId}  •  {(host ? "Host" : "Guest")}  •  {(connection.BlockStreaming ? "Live blocks" : "Legacy blocks")}\n" +
                $"Fusion RTT  {Milliseconds(connection.PeerRttSeconds)}\n{humans}\n{bots}\n" +
                $"Humans captured  {captured}/s  |  Out  {published}\n" +
                $"World snapshots {(host ? "out" : "in")}  {checkpoints}/s  {checkpointBytes} kB/s\n" +
                $"Block pages  {pages}  |  {blocks} blocks/s\n{motionHealth}\n" +
                $"Last disaster frame {(host ? "sent" : "received")}  {disasterAge}";
        }

        double BeginSample(ISessionInfo session, Component connection, int version, bool host)
        {
            double now = Time.unscaledTimeAsDouble;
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

        static string ReadActors(string label, NetworkActorMeter stream, ref NetworkUpdateCounter previous, double elapsed)
        {
            string rate = Sample(stream.Updates, ref previous, elapsed);
            return $"{label} ({stream.Actors})  {rate}  |  Worst gap  {Milliseconds(stream.ReadWorstGap())}";
        }

        static string Sample(NetworkUpdateCounter current, ref NetworkUpdateCounter previous, double elapsed)
        {
            string sample = $"{Rate(current.Count, previous.Count, elapsed)}/s  {Rate(current.Bytes, previous.Bytes, elapsed, 1000)} kB/s";
            previous = current;
            return sample;
        }

        static string CountRate(NetworkUpdateCounter current, ref NetworkUpdateCounter previous, double elapsed)
        {
            string rate = Rate(current.Count, previous.Count, elapsed);
            previous = current;
            return rate;
        }

        static string Rate(long value, long previous, double elapsed, double scale = 1) =>
            elapsed > 0 && value >= previous ? ((value - previous) / elapsed / scale).ToString("F1") : "–";
        static string Milliseconds(double seconds) => seconds > 0 ? $"{seconds * 1000:F0} ms" : "–";
    }
}
