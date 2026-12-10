using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Fusion;
using UnityEngine;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleFusionSession
    {
        internal const string LatestPoseProtocol = "/fire-input-1/latest-game-pose-4/pileup-fusion-column-1/block-motion-3/compact-avatar-1/disaster-pages-2";
        readonly Dictionary<string, CastleLatestPosePage> latestPages = new Dictionary<string, CastleLatestPosePage>();
        readonly Dictionary<string, int> latestActorSequences = new Dictionary<string, int>();
        readonly Dictionary<string, CastleLatestPosePage> receivedBotPages = new();
        readonly Dictionary<string, CastleLatestPosePage> visitorPages = new(), receivedVisitorPages = new();
        readonly Dictionary<string, P.Actor> fallbackBotPoses = new();
        readonly List<(string id, DeadlyJenga.Core.INetworkActor actor)> sampledBots = new();
        readonly HashSet<string> selectedBots = new();
        readonly List<string> endedBots = new();
        int botCursor;
        double nextBotSample;
        CastleLatestPoseProvider latestProvider;
        CastleLatestPoseInput latestInput;
        const float NativePoseRecoveryAfter = 2f, NativePoseRecoveryInterval = 1f;
        float lastNativeInputAcceptedAt, nextNativePoseRecoveryAt;
        int lastNativeInputAccepted, latestReadTick;
        bool readLatestTick, latestDownlinkSeen;

        void BindLatestPoses()
        {
            latestProvider = runner.GetComponent<CastleLatestPoseProvider>();
            if (latestProvider) latestProvider.Session = this;
        }

        void UnbindLatestPoses(bool despawn)
        {
            ClearMotionPages(despawn);
            ResetOrdnance();
            if (latestProvider && latestProvider.Session == this)
            {
                latestProvider.Session = null;
                if (runner && runner.IsRunning) runner.ProvideInput = false;
            }
            if (despawn && runner && runner.IsRunning && runner.IsServer)
            {
                foreach (var page in latestPages.Values)
                    if (page && page.Object && page.Object.IsValid) runner.Despawn(page.Object);
                ClearNativePages(visitorPages.Values);
            }
            if (LocalLobbyVisit && IslandRoomConnection.Instance?.ReturningToLobby != true)
                IslandLobby.Persistent.ClearPeers();
            visitorPages.Clear();
            receivedVisitorPages.Clear();
            latestPages.Clear();
            deprioritized.Clear();
            receivedBotPages.Clear();
            fallbackBotPoses.Clear();
            selectedBots.Clear();
            nextBotSample = 0;
            botCursor = 0;
            MatchHumanPoses.Reset();
            MatchBotPoses.Reset();
            latestActorSequences.Clear();
            latestInput = default;
            lastNativeInputAccepted = 0;
            lastNativeInputAcceptedAt = 0;
            nextNativePoseRecoveryAt = 0;
            readLatestTick = false;
            latestDownlinkSeen = false;
            latestProvider = null;
        }

        void RemoveLatestPose(string actorId)
        {
            if (latestPages.TryGetValue(actorId, out var page))
            {
                latestPages.Remove(actorId);
                if (page && page.Object && page.Object.IsValid && runner && runner.IsRunning && runner.IsServer)
                {
                    ForgetRecipientPriorities(page.Object);
                    runner.Despawn(page.Object);
                }
            }
            latestActorSequences.Remove(actorId);
        }

        void CollectLatestInput(NetworkRunner source, NetworkInput input)
        {
            if (source == runner && latestProvider && !closing && !outboundFailed && IsCurrentScene &&
                !runner.IsServer && welcomed && !castle.WaitingForWorld && latestInput.Length > 0)
                input.Set(latestInput);
        }

        bool SendLatestInput(byte[] raw, bool visitor = false)
        {
            if (!latestProvider || !latestDownlinkSeen) return false;
            var packed = raw.Length <= CastleLatestPoseInput.Capacity ? raw :
                LivePoseCodec.Pack(raw, MaxPoseSize, Array.Empty<int>(), out _);
            int serial = LivePoseWindow.NextSequence(ref poseSequence);
            poseCaptured.Record(raw.Length);
            if (!CastleLatestPoseInput.TryPack(packed, serial, out latestInput)) return false;
            latestInput.SceneEpoch = sceneTag;
            latestInput.Visitor = visitor ? 1 : 0;
            if (!runner.ProvideInput) lastNativeInputAcceptedAt = Time.unscaledTime;
            // Stay off during lobby, loading and the first world handshake.
            runner.ProvideInput = true;
            posesInFlight.Submitted(packed.Length);
            humanPosePublished.Record(packed.Length);
            posesInFlight.Traffic.RawSubmittedBytes += raw.Length;
            return true;
        }

        internal void ReadLatestInputs(NetworkRunner source)
        {
            if (!latestProvider || source != runner || closing || outboundFailed || !IsCurrentScene) return;
            int tick = runner.Tick.Raw;
            if (readLatestTick && tick == latestReadTick) return;
            readLatestTick = true;
            latestReadTick = tick;
            float now = Time.unscaledTime;
            foreach (var player in runner.ActivePlayers)
            {
                if (!peers.TryGetValue(player, out var peer) || !peer.ready || !peer.worldAcknowledged ||
                    !runner.TryGetInputForPlayer<CastleLatestPoseInput>(player, out var input) || input.SceneEpoch != sceneTag ||
                    !LivePoseWindow.Newer(input.Sequence, peer.lastPoseSequence, peer.hasPoseSequence))
                    continue;
                try
                {
                    var payload = CastleLatestPoseInput.Unpack(ref input);
                    if (payload == null) continue;
                    var raw = payload[0] == P.Player ? payload : LivePoseCodec.Unpack(payload, MaxPoseSize, out _);
                    string id = player.ToString();
                    if (input.Visitor == 1)
                    {
                        var actor = DecodePose(raw);
                        if (actor.kind != DeadlyJenga.Core.NetworkKinds.Survivor) continue;
                        actor.id = id;
                        if (LocalLobbyVisit) IslandLobby.Persistent.ReceivePeer(actor);
                        peer.visitorActor = actor;
                        peer.visitorAt = now;
                    }
                    else if (input.Visitor == 0)
                    {
                        castle.FusionReceivePlayer(id, raw);
                        if (peer.visitorActor != null)
                        {
                            peer.visitorActor = null;
                            RemoveVisitorPose(id);
                        }
                    }
                    else continue;
                    peer.lastPoseSequence = peer.lastNativePoseSequence = input.Sequence;
                    peer.lastNativePoseAt = now;
                    peer.hasPoseSequence = true;
                    peer.lastPose = now;
                    peer.posesInFlight.Traffic.RawReceivedBytes += raw.Length;
                    peer.posesInFlight.Received(payload.Length, now);
                    peer.posesInFlight.Applied(payload.Length, now);
                    if (input.Visitor == 0) RecordMatchPose(id, payload.Length, false);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or FormatException or ArgumentException)
                { Debug.LogWarning("Rejected latest player pose: " + error.Message, this); }
            }
        }

        internal bool LocalLobbyVisit => session && session.VisitingLobby && IslandLobby.Persistent &&
            IslandLobby.Persistent.VisitOwner == session && DeadlyJenga.Core.NetworkActors.Alive(IslandLobby.Persistent.Player) &&
            IslandLobby.Persistent.Player.gameObject.activeInHierarchy;

        internal int LocalVisitorSpawnSlot
        {
            get
            {
                if (!runner || !runner.IsRunning) return 3;
                int earlierPlayers = runner.ActivePlayers.Count(player => player.PlayerId < runner.LocalPlayer.PlayerId);
                return (3 + earlierPlayers) % 10;
            }
        }

        static P.Actor DecodePose(byte[] raw)
        {
            using var reader = P.Reader(raw, P.Player);
            var actor = P.ReadActor(reader);
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Trailing pose bytes");
            return actor;
        }

        byte[] CaptureVisitorPose() => P.Encode(P.Player,
            writer => P.Write(writer, IslandLobby.Persistent.Capture(runner.LocalPlayer.ToString())));

        void PumpVisitorPoses(float now)
        {
            string local = runner.LocalPlayer.ToString();
            if (LocalLobbyVisit) PublishVisitorPose(local, CaptureVisitorPose());
            else RemoveVisitorPose(local);
            foreach (var pair in peers)
            {
                var peer = pair.Value;
                if (peer.visitorActor == null) continue;
                if (now - peer.visitorAt >= 2f)
                {
                    RemoveVisitorPose(peer.visitorActor.id);
                    peer.visitorActor = null;
                    continue;
                }
                if (peer.lastVisitorPublished == peer.lastNativePoseSequence) continue;
                if (PublishVisitorPose(peer.visitorActor.id, P.Encode(P.Player, writer => P.Write(writer, peer.visitorActor))))
                    peer.lastVisitorPublished = peer.lastNativePoseSequence;
            }
        }

        bool PublishVisitorPose(string id, byte[] raw)
        {
            if (raw.Length > CastleLatestPosePage.ByteCapacity) return false;
            if (!visitorPages.TryGetValue(id, out var page) || !page)
            {
                var instance = runner.Spawn(NetworkPrefabId.FromRaw(CastleLatestPosePage.PrefabNumber));
                if (!instance) return false;
                page = visitorPages[id] = instance.GetComponent<CastleLatestPosePage>();
            }
            page.Publish(sceneTag, LivePoseWindow.NextSequence(ref poseSequence), 0, raw, visitor: true);
            return true;
        }

        void RemoveVisitorPose(string id)
        {
            if (visitorPages.Remove(id, out var page) && page && page.Object && page.Object.IsValid &&
                runner && runner.IsRunning && runner.IsServer) runner.Despawn(page.Object);
            if (LocalLobbyVisit && IslandRoomConnection.Instance?.ReturningToLobby != true)
                IslandLobby.Persistent.RemovePeer(id);
        }

        internal void ReadVisitorPage(CastleLatestPosePage page, byte[] payload)
        {
            try
            {
                var actor = DecodePose(payload);
                if (actor.kind != DeadlyJenga.Core.NetworkKinds.Survivor ||
                    !runner.ActivePlayers.Any(player => player != runner.LocalPlayer && player.ToString() == actor.id)) return;
                IslandLobby.Persistent.ReceivePeer(actor);
                page.MatchVisitor = actor.id;
                receivedVisitorPages[actor.id] = page;
            }
            catch (Exception error) when (error is IOException or InvalidDataException or FormatException or ArgumentException)
            { Debug.LogWarning("Invalid Marina visitor pose: " + error.Message, this); }
        }

        internal void ForgetVisitorPage(NetworkRunner source, CastleLatestPosePage page)
        {
            string id = page.MatchVisitor;
            if (source != runner || !receivedVisitorPages.TryGetValue(id, out var current) || current != page) return;
            receivedVisitorPages.Remove(id);
            if (LocalLobbyVisit && IslandRoomConnection.Instance?.ReturningToLobby != true)
                IslandLobby.Persistent.RemovePeer(id);
        }

        bool PublishLatestPose(P.Actor actor, bool bot = false)
        {
            if (!latestProvider) return false;
            byte[] raw = P.Encode(P.Player, w => P.Write(w, actor));
            if (!bot) poseCaptured.Record(raw.Length);
            var packed = raw.Length <= CastleLatestPosePage.ByteCapacity ? raw :
                LivePoseCodec.Pack(raw, MaxLiveBatchSize, Array.Empty<int>(), out _);
            if (packed.Length > CastleLatestPosePage.ByteCapacity) return false;
            if (!latestPages.TryGetValue(actor.id, out var page) || !page)
            {
                var instance = runner.Spawn(NetworkPrefabId.FromRaw(CastleLatestPosePage.PrefabNumber));
                if (!instance) return false;
                page = latestPages[actor.id] = instance.GetComponent<CastleLatestPosePage>();
            }
            int acceptedInput = 0;
            if (!bot)
                foreach (var pair in peers)
                {
                    if (pair.Value.posesInFlight.Traffic.PeerId == actor.id)
                        acceptedInput = pair.Value.lastNativePoseSequence;
                    if (!pair.Value.ready || !pair.Value.worldAcknowledged ||
                        pair.Value.posesInFlight.Traffic.PeerId == actor.id && actor.kind == DeadlyJenga.Core.NetworkKinds.Survivor)
                        continue;
                    pair.Value.posesInFlight.Submitted(packed.Length);
                    pair.Value.posesInFlight.Traffic.RawSubmittedBytes += raw.Length;
                }
            page.Publish(sceneTag, LivePoseWindow.NextSequence(ref poseSequence), acceptedInput, packed, bot);
            if (bot)
            {
                UpdateRecipientPriority(page.Object, actor.position, 18);
                botPosePublished.Record(packed.Length);
            }
            else humanPosePublished.Record(packed.Length);
            return true;
        }

        void PumpBotPoses()
        {
            if (!latestProvider || !HasAdmittedPeer()) return;
            double now = Time.unscaledTimeAsDouble;
            if (now < nextBotSample) return;
            nextBotSample = AdvanceNetworkDeadline(nextBotSample, now, 1d / 12);
            sampledBots.Clear();
            endedBots.Clear();
            endedBots.AddRange(selectedBots);
            selectedBots.Clear();
            foreach (var source in castle.BotSources())
                if (selectedBots.Add(source.id)) sampledBots.Add(source);
            foreach (var id in endedBots)
            {
                if (selectedBots.Contains(id)) continue;
                fallbackBotPoses.Remove(id);
                RemoveLatestPose(id);
            }
            if (sampledBots.Count == 0) return;
            int limit = Mathf.Min(12, sampledBots.Count);
            for (int i = 0; i < limit; i++)
            {
                int index = (botCursor + i) % sampledBots.Count;
                var source = sampledBots[index];
                var actor = P.Capture(source.id, source.actor);
                if (PublishLatestPose(actor, bot: true)) fallbackBotPoses.Remove(actor.id);
                else fallbackBotPoses[actor.id] = actor;
            }
            botCursor = (botCursor + limit) % sampledBots.Count;
        }

        internal bool AcceptLatestPage(NetworkRunner source, int scene) =>
            latestProvider && source == runner && !closing && !outboundFailed && !runner.IsServer &&
            scene == sceneTag && IsCurrentScene && welcomed && !castle.WaitingForWorld;

        bool AcceptLatestActor(string id, int sequence)
        {
            if (!latestProvider) return true;
            bool seen = latestActorSequences.TryGetValue(id, out int last);
            if (!LivePoseWindow.Newer(sequence, last, seen)) return false;
            latestActorSequences[id] = sequence;
            return true;
        }

        internal void ForgetMatchBotPage(NetworkRunner source, CastleLatestPosePage page)
        {
            string id = page.MatchBot;
            if (source != runner || !receivedBotPages.TryGetValue(id, out var current) || current != page) return;
            receivedBotPages.Remove(id);
            MatchBotPoses.Forget(id);
            castle.MarkBotPageRemoved(id);
        }

        internal void ReadLatestPage(CastleLatestPosePage page, byte[] payload, int sequence, int acceptedInput, bool bot)
        {
            try
            {
                var raw = payload[0] == P.Player ? payload : LivePoseCodec.Unpack(payload, MaxLiveBatchSize, out _);
                using var reader = P.Reader(raw, P.Player);
                var actor = P.ReadActor(reader);
                if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Trailing pose bytes");
                if (bot)
                {
                    if (runner.ActivePlayers.Any(player => player.ToString() == actor.id) ||
                        !AcceptLatestActor(actor.id, sequence) || !castle.FusionApplyLiveBot(actor)) return;
                    castle.MarkBotPagePresent(actor.id);
                    page.MatchBot = actor.id;
                    receivedBotPages[actor.id] = page;
                    RecordMatchPose(actor.id, payload.Length, true);
                    return;
                }
                foreach (var player in runner.ActivePlayers)
                {
                    if (player.ToString() != actor.id || !AcceptLatestActor(actor.id, sequence)) continue;
                    if (player == runner.LocalPlayer && acceptedInput != 0 &&
                        LivePoseWindow.Newer(acceptedInput, lastNativeInputAccepted, lastNativeInputAccepted != 0))
                    {
                        lastNativeInputAccepted = acceptedInput;
                        lastNativeInputAcceptedAt = Time.unscaledTime;
                        posesInFlight.RetireThrough(acceptedInput, lastNativeInputAcceptedAt);
                    }
                    if (!castle.FusionApplyLiveActor(actor)) return;
                    latestDownlinkSeen = true;
                    lastHostPose = Time.unscaledTime;
                    posesInFlight.Traffic.RawReceivedBytes += raw.Length;
                    posesInFlight.Received(payload.Length, lastHostPose);
                    posesInFlight.Applied(payload.Length, lastHostPose);
                    RecordMatchPose(actor.id, payload.Length, false);
                    return;
                }
            }
            catch (InvalidDataException error) { Debug.LogWarning("Rejected latest host pose: " + error.Message, this); }
            catch (EndOfStreamException error) { Debug.LogWarning("Rejected incomplete latest host pose: " + error.Message, this); }
        }
    }
}
