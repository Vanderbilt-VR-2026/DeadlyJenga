using System;
using Fusion;
using UnityEngine;
using P = DeadlyJenga.CastlePrototype.CastleLanProtocol;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class IslandRoomConnection
    {
        [Serializable] internal sealed class CandyTakeState
        {
            public int slot, sequence;
            public string actor;
            public bool left;
        }

        [Serializable] public sealed class CandyStockState
        {
            public int version, mask, sequence;
            internal CandyTakeState[] Actions => actions;
            [SerializeField] internal CandyTakeState[] actions;
        }

        internal bool SendCandyRequest(int slot, bool leftHand)
        {
            if (!Connected || IsHost || Busy || Migrating || RoomSceneBusy || !IslandLobby.Current) return false;
            var action = new LobbyAction { verb = "eat-candy", index = slot, value = leftHand ? "L" : "R" };
            int request = CastleFusionSession.LivePoseWindow.NextSequence(ref serial);
            Send(default, LobbyCommand, P.Encode(P.Player, writer => writer.Write(JsonUtility.ToJson(action))), request);
            return true;
        }

        void ReceiveCandyRequest(PlayerRef source, Peer peer, LobbyAction action)
        {
            float now = Time.unscaledTime;
            if (!peer.ready || peer.lastPose == 0 || now - peer.lastPoseAt > .75f || now < peer.nextCandy ||
                Busy || Migrating || RoomSceneBusy || Departing || !IslandLobby.Current || action.value is not ("L" or "R"))
                return;
            peer.nextCandy = now + .25f;
            IslandLobby.Current.AcceptPeerCandy(source.ToString(), action.index, action.value == "L");
        }
    }
}
