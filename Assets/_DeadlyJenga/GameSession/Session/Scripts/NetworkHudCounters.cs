using Fusion;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public struct NetworkUpdateCounter
    {
        public long Count { get; private set; }
        public long Bytes { get; private set; }
        public double LastAt { get; private set; }

        internal void Record(int bytes = 0, int count = 1)
        {
            Count += count;
            Bytes += bytes;
            LastAt = Time.unscaledTimeAsDouble;
        }
    }

    public sealed class NetworkActorMeter
    {
        readonly Dictionary<string, double> lastPose = new();
        NetworkUpdateCounter updates;
        double worstGap;
        public NetworkUpdateCounter Updates => updates;
        public int Actors => lastPose.Count;

        internal void Record(string id, int bytes)
        {
            double now = Time.unscaledTimeAsDouble;
            if (lastPose.TryGetValue(id, out double last)) worstGap = Math.Max(worstGap, now - last);
            lastPose[id] = now;
            updates.Record(bytes);
        }

        internal void Forget(string id) => lastPose.Remove(id);
        internal void Reset() { lastPose.Clear(); updates = default; worstGap = 0; }

        public double ReadWorstGap()
        {
            double gap = worstGap;
            worstGap = 0;
            double now = Time.unscaledTimeAsDouble;
            foreach (double at in lastPose.Values) gap = Math.Max(gap, now - at);
            return gap;
        }
    }

    public sealed partial class IslandLobby
    {
        public NetworkActorMeter LobbyHumanPoses { get; } = new();
        public NetworkActorMeter LobbyBotPoses { get; } = new();
        public NetworkUpdateCounter HumanPoseUpdates => LobbyHumanPoses.Updates;
        public NetworkUpdateCounter BotPoseUpdates => LobbyBotPoses.Updates;

        internal void ResetLobbyPoseCounters() { LobbyHumanPoses.Reset(); LobbyBotPoses.Reset(); }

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
        NetworkUpdateCounter lobbyStateReceived, lobbyStateSent, lobbyPoseCaptured, lobbyPosePublished;
        public NetworkUpdateCounter LobbyStateReceived => lobbyStateReceived;
        public NetworkUpdateCounter LobbyStateSent => lobbyStateSent;
        public NetworkUpdateCounter LobbyPoseCaptured => lobbyPoseCaptured;
        public NetworkUpdateCounter LobbyPosePublished => lobbyPosePublished;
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
        NetworkUpdateCounter worldUpdatesApplied, poseCaptured, humanPosePublished, botPosePublished;
        public NetworkUpdateCounter WorldUpdatesApplied => worldUpdatesApplied;
        public NetworkUpdateCounter HumanPoseCaptured => poseCaptured;
        public NetworkUpdateCounter HumanPosePublished => humanPosePublished;
        public NetworkUpdateCounter BotPosePublished => botPosePublished;
        public NetworkActorMeter MatchHumanPoses { get; } = new();
        public NetworkActorMeter MatchBotPoses { get; } = new();
        internal void RecordMatchPose(string id, int bytes, bool bot) =>
            (bot ? MatchBotPoses : MatchHumanPoses).Record(id, bytes);
        public bool DiagnosticsConnected => runner && runner.IsRunning;
        public double PeerRttSeconds => IslandRoomConnection.ReadPeerRtt(runner);
    }
}
