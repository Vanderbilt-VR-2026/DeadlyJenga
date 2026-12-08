using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using Fusion;
using UnityEngine;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandLobby : ILobbyCandyRuntime
    {
        static readonly Vector3[] candyPositions =
        {
            new(11.92f, 2.97f, 4.06f), new(12.20f, 2.99f, 3.85f), new(12.38f, 2.95f, 4.18f),
            new(12.05f, 2.96f, 4.36f), new(13.10f, 2.79f, 1.10f), new(13.13f, 2.79f, 1.64f),
            new(10.441f, 2.69f, 3.919f), new(10.120f, 2.70f, 4.316f), new(10.003f, 2.67f, 4.077f),
            new(14.48f, 2.68f, 5.99f), new(14.51f, 2.69f, 6.34f), new(14.42f, 2.70f, 6.69f)
        };
        const float CandyRange = 2.15f;
        static readonly int FullCandyStock = (1 << candyPositions.Length) - 1;
        readonly LobbyCandySlot[] candyStock = new LobbyCandySlot[candyPositions.Length];
        readonly Dictionary<int, IslandRoomConnection.CandyTakeState> candyHistory = new();
        NetworkRunner receivedCandyRunner;
        bool observedCandy, initializedCandyLayout;
        CastlePlaySession candyMatch;
        bool candyMatchPlaying;
        int candyMask = FullCandyStock, candySequence;
        float nextCandyCommand;
        Vector3 candyLayoutPosition;
        Quaternion candyLayoutRotation;

        public event Action<LobbyCandyTake> CandyTaken;

        public bool CanTakeCandy => UsesMarinaSpawns && ReferenceEquals(Services.Session, this) &&
            NetworkActors.Alive(Player) && Player.ViewCamera && Player.InputSuspended == false && !MenuOpen &&
            !departing && !marinaDrowning && !(MatchResident && Room && Room.Connected) &&
            (!Room || !Room.Connected || !Room.Busy && !Room.Migrating && !Room.RoomSceneBusy &&
                (Room.IsHost || observedCandy && receivedCandyRunner == Room.Runner));

        public IReadOnlyList<LobbyCandySlot> CandySlots
        {
            get
            {
                if (!UsesMarinaSpawns) return Array.Empty<LobbyCandySlot>();
                var point = transform.position;
                var turn = transform.rotation;
                if (!initializedCandyLayout || !candyLayoutPosition.Equals(point) || !candyLayoutRotation.Equals(turn))
                {
                    for (int i = 0; i < candyPositions.Length; i++)
                        candyStock[i] = new LobbyCandySlot(i, (LobbyCandyKind)(i % 6), transform.TransformPoint(candyPositions[i]));
                    candyLayoutPosition = point;
                    candyLayoutRotation = turn;
                    initializedCandyLayout = true;
                }
                return candyStock;
            }
        }

        public bool CandyAvailable(int slot) => slot >= 0 && slot < candyPositions.Length &&
            (candyMask & (1 << slot)) != 0;

        public bool RequestTakeCandy(int slot, bool leftHand)
        {
            if (!CanTakeCandy || !CandyAvailable(slot) || Time.unscaledTime < nextCandyCommand ||
                !CanReachCandy(Player.transform.position, Player.ViewCamera.transform.position, CandySlots[slot].WorldPosition))
                return false;
            nextCandyCommand = Time.unscaledTime + .25f;
            if (Room && Room.Connected && !Room.IsHost)
                return Room.SendCandyRequest(slot, leftHand);
            return AcceptCandy(Room ? Room.LocalLobbyId : "local", slot, leftHand, Player.gameObject, Player.ViewCamera.transform.position);
        }

        internal void AcceptPeerCandy(string source, int slot, bool leftHand)
        {
            if (!peers.TryGetValue(source, out var view) || view is not Component actor || !actor || !view.NetworkActive ||
                actor.GetComponent<IModeActor>() is not { Alive: true } modeActor)
                return;
            AcceptCandy(source, slot, leftHand, actor.gameObject, modeActor.ViewPose.position);
        }

        bool AcceptCandy(string source, int slot, bool leftHand, GameObject actor, Vector3 eye)
        {
            if (!UsesMarinaSpawns || !actor || !CandyAvailable(slot) || departing || MatchResident && !VisitOwner ||
                Room && Room.Connected && (!Room.IsHost || MatchResident || Room.Busy || Room.Migrating || Room.RoomSceneBusy) ||
                !CanReachCandy(actor.transform.position, eye, CandySlots[slot].WorldPosition))
                return false;
            candyMask &= ~(1 << slot);
            int sequence = CastleFusionSession.LivePoseWindow.NextSequence(ref candySequence);
            candyHistory[slot] = new IslandRoomConnection.CandyTakeState { slot = slot, sequence = sequence, actor = source, left = leftHand };
            CandyTaken?.Invoke(new LobbyCandyTake(CandySlots[slot], actor, leftHand));
            return true;
        }

        static bool CanReachCandy(Vector3 feet, Vector3 eye, Vector3 item)
        {
            var delta = item - eye;
            return (feet - item).sqrMagnitude <= CandyRange * CandyRange && delta.sqrMagnitude <= CandyRange * CandyRange &&
                !Physics.Raycast(eye, delta.normalized, delta.magnitude * .95f,
                    (1 << Layers.Surface) | (1 << Layers.Block) | 1, QueryTriggerInteraction.Ignore);
        }

        internal IslandRoomConnection.CandyStockState CaptureCandyStock()
        {
            if (!UsesMarinaSpawns) return null;
            var actions = new IslandRoomConnection.CandyTakeState[candyHistory.Count];
            candyHistory.Values.CopyTo(actions, 0);
            return new IslandRoomConnection.CandyStockState { version = 1, mask = candyMask, sequence = candySequence, actions = actions };
        }

        internal void ReadCandyStock(IslandRoomConnection.CandyStockState stock)
        {
            if (stock == null || stock.version != 1 || (stock.mask & ~FullCandyStock) != 0 ||
                stock.actions == null || stock.actions.Length > candyPositions.Length)
            {
                observedCandy = false;
                return;
            }
            var received = 0;
            foreach (var action in stock.actions)
            {
                if (action == null || action.slot < 0 || action.slot >= candyPositions.Length ||
                    (stock.mask & (1 << action.slot)) != 0 || (received & (1 << action.slot)) != 0 ||
                    string.IsNullOrEmpty(action.actor) || action.actor.Length > 32 || action.sequence == 0 ||
                    CastleFusionSession.LivePoseWindow.Newer(action.sequence, stock.sequence, true))
                    return;
                received |= 1 << action.slot;
            }
            if (received != (FullCandyStock & ~stock.mask)) return;
            bool replayNew = observedCandy && receivedCandyRunner == Room.Runner;
            int last = candySequence;
            candyMask = stock.mask;
            candySequence = stock.sequence;
            observedCandy = true;
            receivedCandyRunner = Room.Runner;
            candyHistory.Clear();
            foreach (var action in stock.actions)
            {
                candyHistory.Add(action.slot, action);
                if (!replayNew || !CastleFusionSession.LivePoseWindow.Newer(action.sequence, last, last != 0)) continue;
                var actor = action.actor == Room.LocalLobbyId ? Player?.gameObject :
                    peers.TryGetValue(action.actor, out var guest) && guest is Component component ? component.gameObject : null;
                if (actor) CandyTaken?.Invoke(new LobbyCandyTake(CandySlots[action.slot], actor, action.left));
            }
        }

        void ReadResidentCandyPhase(CastlePlaySession owner)
        {
            bool playing = owner.Modes.Frame.phase == RoundPhase.Playing;
            if (playing && (!candyMatchPlaying || candyMatch != owner))
            {
                // Demo starts in Playing before the simulation subscribes its PhaseChanged callback.
                // Use the accepted resident match phase as the same one-shot refill witness.
                RefillCandyStock();
                if (Room && Room.Connected && !Room.IsHost) observedCandy = false;
            }
            candyMatch = owner;
            candyMatchPlaying = playing;
        }

        void RestockCandy()
        {
            // Connected guests take the authoritative refill as soon as the lobby room resumes.
            if (Room && Room.Connected && !Room.IsHost) return;
            RefillCandyStock();
        }

        void RefillCandyStock()
        {
            candyMask = FullCandyStock;
            candyHistory.Clear();
        }
    }
}
