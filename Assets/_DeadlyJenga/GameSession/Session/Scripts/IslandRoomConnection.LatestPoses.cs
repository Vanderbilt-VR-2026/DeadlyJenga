using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fusion;
using UnityEngine;
using DeadlyJenga.Core;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandRoomConnection
    {
        internal const string LobbyBotPrefix = "lobby-bot:";
        const double LobbyPoseInterval = 1d / 20;
        readonly Dictionary<string, CastleLatestPosePage> lobbyPages = new();
        readonly Dictionary<string, CastleLatestPosePage> receivedLobbyPages = new();
        readonly HashSet<string> liveLobbyPages = new();
        readonly List<string> expiredLobbyPages = new();
        readonly List<P.Actor> lobbyBotPoses = new();
        readonly HashSet<string> publishedLobbyBots = new();
        CastleLatestPoseInput lobbyPoseInput;
        double nextLobbyPose, nextLobbyBotPose;
        int lobbyPoseSequence;
        int? lobbyInputTick;

        // Match pages use nonnegative epochs. Both paths share the same runner and prefab.
        static int LobbyPoseEpoch(NetworkRunner runner) => ~runner.SceneInfo.Version;

        bool LobbyPoseActive(NetworkRunner source) =>
            Connected && !Busy && !Migrating && !transitioning && CurrentOperation(generation, source) &&
            IslandLobby.Current && ReferenceEquals(Services.Session, IslandLobby.Current) &&
            NetworkActors.Alive(IslandLobby.Current.Player);

        void CollectLobbyInput(NetworkRunner source, NetworkInput input)
        {
            if (LobbyPoseActive(source) && !source.IsServer && welcomed && lobbyPoseInput.Length > 0 &&
                lobbyPoseInput.SceneEpoch == LobbyPoseEpoch(source))
                input.Set(lobbyPoseInput);
        }

        internal void ReadLobbyInputs(NetworkRunner source)
        {
            if (!LobbyPoseActive(source) || !source.IsServer || lobbyInputTick == source.Tick.Raw) return;
            lobbyInputTick = source.Tick.Raw;
            int epoch = LobbyPoseEpoch(source);
            foreach (var player in source.ActivePlayers)
            {
                if (!peers.TryGetValue(player, out var peer) || !peer.ready ||
                    !source.TryGetInputForPlayer<CastleLatestPoseInput>(player, out var input) || input.SceneEpoch != epoch ||
                    input.Visitor != 0 ||
                    !CastleFusionSession.LivePoseWindow.Newer(input.Sequence, peer.lastPose, peer.lastPose != 0))
                    continue;
                var payload = CastleLatestPoseInput.Unpack(ref input);
                if (payload == null) continue;
                try
                {
                    var actor = DecodeLobbyPose(payload);
                    actor.id = player.ToString();
                    IslandLobby.Current.ReceivePeer(actor);
                    peer.actor = actor;
                    peer.lastPose = input.Sequence;
                    peer.lastPoseAt = peer.seen = Time.unscaledTime;
                }
                catch (Exception error) when (error is IOException or InvalidDataException or FormatException or ArgumentException)
                {
                    Debug.LogWarning("Rejected lobby player pose: " + error.Message, this);
                }
            }
        }

        void TickLobbyPoses()
        {
            if (!LobbyPoseActive(Runner) || Time.unscaledTimeAsDouble < nextLobbyPose) return;
            nextLobbyPose = CastleFusionSession.AdvanceNetworkDeadline(nextLobbyPose, Time.unscaledTimeAsDouble, LobbyPoseInterval);
            var lobby = IslandLobby.Current;
            if (!IsHost)
            {
                if (!welcomed) return;
                var pose = EncodeLobbyPose(lobby.Capture(Runner.LocalPlayer.ToString()), CastleLatestPoseInput.Capacity);
                if (CastleLatestPoseInput.TryPack(pose, CastleFusionSession.LivePoseWindow.NextSequence(ref lobbyPoseSequence),
                    out var nextInput))
                {
                    lobbyPoseInput = nextInput;
                    lobbyPosePublished.Record(pose.Length);
                    lobbyPoseInput.SceneEpoch = LobbyPoseEpoch(Runner);
                    if (!Runner.ProvideInput) Runner.ProvideInput = true;
                }
                return;
            }

            liveLobbyPages.Clear();
            if (peers.Values.Any(peer => peer.ready))
            {
                // The host page also drives reading Fusion inputs, so publish it before guests move.
                int sequence = CastleFusionSession.LivePoseWindow.NextSequence(ref lobbyPoseSequence);
                PublishLobbyPose(lobby.Capture(Runner.LocalPlayer.ToString()), sequence);
                foreach (var peer in peers.Values)
                    if (peer.ready && peer.actor != null) PublishLobbyPose(peer.actor, peer.lastPose);
                double now = Time.unscaledTimeAsDouble;
                if (now >= nextLobbyBotPose)
                {
                    nextLobbyBotPose = CastleFusionSession.AdvanceNetworkDeadline(nextLobbyBotPose, now, 1d / 10);
                    lobbyBotPoses.Clear();
                    publishedLobbyBots.Clear();
                    lobby.CaptureLobbyBots(lobbyBotPoses, Mathf.Max(0, 10 - HumanCount));
                    foreach (var bot in lobbyBotPoses)
                    {
                        PublishLobbyPose(bot, sequence);
                        publishedLobbyBots.Add(bot.id);
                    }
                }
                else liveLobbyPages.UnionWith(publishedLobbyBots);
            }
            expiredLobbyPages.Clear();
            foreach (string id in lobbyPages.Keys)
                if (!liveLobbyPages.Contains(id)) expiredLobbyPages.Add(id);
            foreach (string id in expiredLobbyPages)
            {
                DespawnLobbyPage(lobbyPages[id]);
                lobbyPages.Remove(id);
            }
        }

        void PublishLobbyPose(P.Actor actor, int sequence)
        {
            liveLobbyPages.Add(actor.id);
            lobbyPages.TryGetValue(actor.id, out var page);
            if (page && page.PublishedSequence == sequence) return;
            var payload = EncodeLobbyPose(actor, CastleLatestPosePage.ByteCapacity);
            if (payload == null) return;
            if (!page)
            {
                var instance = Runner.Spawn(NetworkPrefabId.FromRaw(CastleLatestPosePage.PrefabNumber));
                if (!instance) return;
                page = lobbyPages[actor.id] = instance.GetComponent<CastleLatestPosePage>();
            }
            page.Publish(LobbyPoseEpoch(Runner), sequence, 0, payload);
            lobbyPosePublished.Record(payload.Length);
        }

        internal bool AcceptLobbyPosePage(NetworkRunner source, int epoch) =>
            LobbyPoseActive(source) && !source.IsServer && welcomed && epoch == LobbyPoseEpoch(source);

        internal void ReadLobbyPosePage(CastleLatestPosePage page, byte[] payload)
        {
            try
            {
                var actor = DecodeLobbyPose(payload);
                if (actor.id == Runner.LocalPlayer.ToString()) return;
                if (!actor.id.StartsWith(LobbyBotPrefix, StringComparison.Ordinal) &&
                    !Runner.ActivePlayers.Any(player => player.ToString() == actor.id))
                    return;
                IslandLobby.Current.ReceivePeer(actor);
                receivedLobbyPages[actor.id] = page;
                page.LobbyActor = actor.id;
                lastServer = Time.unscaledTime;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or FormatException or ArgumentException)
            {
                Debug.LogWarning("Rejected lobby relay pose: " + error.Message, this);
            }
        }

        internal void ForgetLobbyPosePage(NetworkRunner source, CastleLatestPosePage page)
        {
            if (!Owns(source) || page.LobbyActor == null ||
                !receivedLobbyPages.TryGetValue(page.LobbyActor, out var current) || current != page) return;
            receivedLobbyPages.Remove(page.LobbyActor);
            if (IslandLobby.Current) IslandLobby.Current.RemovePeer(page.LobbyActor);
        }

        void DespawnLobbyPage(CastleLatestPosePage page)
        {
            if (Runner && Runner.IsRunning && Runner.IsServer && page && page.Object && page.Object.IsValid)
                Runner.Despawn(page.Object);
        }

        void ResetLobbyPoses(bool despawn)
        {
            if (despawn)
                foreach (var page in lobbyPages.Values) DespawnLobbyPage(page);
            lobbyPages.Clear();
            receivedLobbyPages.Clear();
            publishedLobbyBots.Clear();
            lobbyStateReceived = default;
            lobbyStateSent = default;
            lobbyPoseCaptured = default;
            lobbyPosePublished = default;
            if (IslandLobby.Current) IslandLobby.Current.ResetLobbyPoseCounters();
            lobbyInputTick = null;
            if (Runner && lobbyPoseInput.Length > 0) Runner.ProvideInput = false;
            lobbyPoseInput = default;
            nextLobbyPose = nextLobbyBotPose = 0;
        }

        byte[] EncodeLobbyPose(P.Actor actor, int capacity)
        {
            var raw = P.Encode(P.Player, w => P.Write(w, actor));
            lobbyPoseCaptured.Record(raw.Length);
            if (raw.Length <= capacity) return raw;
            if (raw.Length > MaxLobbyStateBytes) return null;
            var packed = CastleFusionSession.LivePoseCodec.Pack(raw, MaxLobbyStateBytes);
            return packed.Length <= capacity ? packed : null;
        }

        static P.Actor DecodeLobbyPose(byte[] payload)
        {
            var raw = payload[0] == P.Player ? payload : CastleFusionSession.LivePoseCodec.Unpack(payload, MaxLobbyStateBytes);
            using var reader = P.Reader(raw, P.Player);
            var actor = P.ReadActor(reader);
            if (actor.kind != NetworkKinds.Survivor || reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Invalid lobby avatar");
            return actor;
        }
    }
}
