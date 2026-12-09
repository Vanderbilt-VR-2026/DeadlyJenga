using Fusion;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public struct NetworkUpdateCounter
    {
        public long Count { get; private set; }
        public double LastAt { get; private set; }

        internal void Record()
        {
            Count++;
            LastAt = Time.unscaledTimeAsDouble;
        }
    }

    public sealed partial class IslandLobby
    {
        NetworkUpdateCounter humanPoseUpdates, botPoseUpdates;
        public NetworkUpdateCounter HumanPoseUpdates => humanPoseUpdates;
        public NetworkUpdateCounter BotPoseUpdates => botPoseUpdates;

        internal void ResetLobbyPoseCounters() => humanPoseUpdates = botPoseUpdates = default;

        int networkTestBotsConnection = -1;
        public bool CanToggleNetworkTestBots => Experience == DeadlyJenga.Core.GameExperience.Demo &&
            Room && Room.IsHost && Room.LocalIsLobbyHost && !Room.Departing && !Room.Busy;
        public bool NetworkTestBotsEnabled => CanToggleNetworkTestBots && networkTestBotsConnection == Room.ConnectionGeneration;

        public void ToggleNetworkTestBots()
        {
            if (!CanToggleNetworkTestBots) return;
            networkTestBotsConnection = NetworkTestBotsEnabled ? -1 : Room.ConnectionGeneration;
            nextLobbyPopulation = 0;
        }
    }

    public sealed partial class IslandRoomConnection
    {
        NetworkUpdateCounter lobbyStateReceived, lobbyStateSent;
        public NetworkUpdateCounter LobbyStateReceived => lobbyStateReceived;
        public NetworkUpdateCounter LobbyStateSent => lobbyStateSent;
        public double PeerRttSeconds => ReadPeerRtt(Runner);

        public float OldestLobbyReceiptSeconds
        {
            get
            {
                float now = Time.unscaledTime;
                if (!IsHost) return 0;
                float oldest = 0;
                foreach (var peer in peers.Values)
                    if (peer.waiting != 0) oldest = Mathf.Max(oldest, now - peer.sent);
                return oldest;
            }
        }

        internal static double ReadPeerRtt(NetworkRunner runner)
        {
            if (!runner || !runner.IsRunning) return 0;
            if (!runner.IsServer) return runner.GetPlayerRtt(runner.LocalPlayer);
            double worst = 0;
            foreach (var player in runner.ActivePlayers)
                if (player != runner.LocalPlayer) worst = System.Math.Max(worst, runner.GetPlayerRtt(player));
            return worst;
        }
    }

    public sealed partial class CastleFusionSession
    {
        NetworkUpdateCounter worldUpdatesApplied;
        public NetworkUpdateCounter WorldUpdatesApplied => worldUpdatesApplied;
        public bool DiagnosticsConnected => runner && runner.IsRunning;
        public double PeerRttSeconds => IslandRoomConnection.ReadPeerRtt(runner);
    }
}
