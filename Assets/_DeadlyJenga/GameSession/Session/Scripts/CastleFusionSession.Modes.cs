using System;
using System.Text;
using System.Buffers.Binary;
using System.Collections.Generic;
using DeadlyJenga.Core;
using Fusion;
using UnityEngine;
using DeadlyJenga.Modes;
namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleFusionSession
    {
        const int MatchState=12, ModeCommand=13, ModeOutcome=14, MysterySecret=15, MysteryTrails=16;
        const int ModeMatchSound=17, MatchSoundBytes=13;
        const int PowerTouch=31, PowerReceipt=32, PowerReceiptBytes=13, FireCommand=33;
        const int WeaponPickup = 35, WeaponPickupMaxBytes = 512;
        const string PowerTouchPrefix = "power-touch:";
        const int MatchStateJsonLimit = 512_000;
        const int AutomaticDisasterScheduleVersion = 1, AutomaticDisasterScheduleLimit = 32_768;
        int soundSerial;
        MatchModeRuntime modeRuntime;
        byte[] matchPacket;
        float nextMatch;
        readonly List<CastleLatestPosePage> ordnancePages = new();
        readonly LiveFramePages receivedOrdnancePages = new();
        double nextOrdnance;
        int ordnanceSequence;
        bool ordnanceWasActive;
        int lastPowerReceipt;
        [Serializable] sealed class OrdnancePacket
        {
            public int revision;
            public string epoch;
            public RoundPhase phase;
            public EquipmentProjectileFrame[] projectiles;
            public BlasterFrame blaster;
        }
        [Serializable] sealed class OutcomePacket
        { public EliminationOutcome outcome; public Vector3 position; public Quaternion rotation; public string role; }

        [Serializable]
        sealed class MatchScheduleFields
        {
            public int automaticDisasterScheduleVersion;
            public string automaticDisasterSchedule;
        }

        static string AttachAutomaticDisasterSchedule(string matchJson, string state)
        {
            if (string.IsNullOrEmpty(state) || state.Length > AutomaticDisasterScheduleLimit)
                return matchJson;

            var fields = JsonUtility.ToJson(new MatchScheduleFields
            {
                automaticDisasterScheduleVersion = AutomaticDisasterScheduleVersion,
                automaticDisasterSchedule = state
            });
            int length = matchJson.Length + fields.Length - 1;
            if (length > MatchStateJsonLimit) return matchJson;

            // Preserve the top-level MatchFrame JSON for peers that do not read scheduler state.
            return new StringBuilder(length)
                .Append(matchJson, 0, matchJson.Length - 1)
                .Append(',')
                .Append(fields, 1, fields.Length - 1)
                .ToString();
        }

        static string ReadAutomaticDisasterSchedule(string matchJson)
        {
            if (matchJson.IndexOf("\"automaticDisasterScheduleVersion\"", StringComparison.Ordinal) < 0)
                return null;

            MatchScheduleFields fields;
            try { fields = JsonUtility.FromJson<MatchScheduleFields>(matchJson); }
            catch (ArgumentException) { return null; }
            var state = fields?.automaticDisasterSchedule;
            return fields?.automaticDisasterScheduleVersion == AutomaticDisasterScheduleVersion &&
                !string.IsNullOrEmpty(state) && state.Length <= AutomaticDisasterScheduleLimit ? state : null;
        }
        void ConnectModes()
        {
            if(modeRuntime||!session||!session.Modes)return;
            modeRuntime=session.Modes;
            modeRuntime.CommandRequested+=SendModeCommand;
            modeRuntime.RemoteImpact+=QueueModeImpact;
            modeRuntime.RemoteMatchSound+=SendMatchSound;
            modeRuntime.RemoteEliminated+=SendModeOutcome;
            if(!IsHost)SendModeCommand("mystery:preference:"+DeadlyJenga.Core.MysteryChoices.RequestedRole);
        }
        void QueueModeImpact(string actorId,Vector3 push,float damage)
        { QueueDisasterImpact(actorId,push,damage,false); }
        void SendModeCommand(string command)
        {
            if (IsHost || !welcomed || command == null || command.Length > 8192) return;
            if (command.StartsWith(PowerTouchPrefix, StringComparison.Ordinal))
            {
                if (!castle.WaitingForWorld && int.TryParse(command.AsSpan(PowerTouchPrefix.Length), out int pickup) && pickup > 0)
                {
                    var bytes = new byte[sizeof(int)];
                    BinaryPrimitives.WriteInt32LittleEndian(bytes, pickup);
                    Send(default, PowerTouch, bytes, LivePoseWindow.NextSequence(ref sequence));
                }
                return;
            }
            if (command.StartsWith(MatchModeRuntime.WeaponPickupPrefix, StringComparison.Ordinal))
            {
                if (!castle.WaitingForWorld)
                    Send(default, WeaponPickup, Encoding.UTF8.GetBytes(command.Substring(MatchModeRuntime.WeaponPickupPrefix.Length)),
                        LivePoseWindow.NextSequence(ref sequence));
                return;
            }
            if (command.StartsWith(MatchModeRuntime.FireCommandPrefix, StringComparison.Ordinal))
            {
                if (!castle.WaitingForWorld)
                    Send(default, FireCommand, Encoding.UTF8.GetBytes(command.Substring(MatchModeRuntime.FireCommandPrefix.Length)),
                        LivePoseWindow.NextSequence(ref sequence));
                return;
            }
            Send(default, ModeCommand, Encoding.UTF8.GetBytes(command));
        }

        void ReceiveFire(PlayerRef player, Peer peer, int serial, ReadOnlySpan<byte> payload)
        {
            MatchModeRuntime.EquipmentCommand command;
            try { command = JsonUtility.FromJson<MatchModeRuntime.EquipmentCommand>(Encoding.UTF8.GetString(payload)); }
            catch (ArgumentException) { return; }
            if (command == null || command.trackedMelee || command.action is not ("attack" or "trigger")) return;

            // Keep held input ordered independently of single shots and of the other hand.
            int lane = command.action == "trigger" ? 0 : command.handSpecific ? (command.left ? 2 : 3) : 1;
            ref int previous = ref peer.fireSequences[lane];
            if (!LivePoseWindow.Newer(serial, previous, previous != 0)) return;
            previous = serial;
            ConnectModes();
            modeRuntime?.ReceiveFireCommand(player.ToString(), command);
        }

        void ReceiveWeaponPickup(string actorId, Peer peer, int serial, ReadOnlySpan<byte> payload)
        {
            float now = Time.unscaledTime;
            if (!LivePoseWindow.Newer(serial, peer.weaponPickupSerial, peer.weaponPickupSerial != 0) ||
                now < peer.nextWeaponPickup || !modeRuntime) return;
            MatchModeRuntime.EquipmentCommand request;
            try { request = JsonUtility.FromJson<MatchModeRuntime.EquipmentCommand>(Encoding.UTF8.GetString(payload)); }
            catch (ArgumentException) { return; }
            if (request?.action != "pickup" || request.pickup <= 0 ||
                !modeRuntime.WeaponStillAvailable(request.pickup)) return;

            peer.weaponPickupSerial = serial;
            peer.nextWeaponPickup = now + .08f;
            peer.pendingWeaponPickup = request;
            peer.weaponPickupUntil = now + .35f;
            peer.retryWeaponPickupAt = now;
            TryFinishWeaponPickup(actorId, peer, now);
        }

        void TryFinishWeaponPickup(string actorId, Peer peer, float now)
        {
            var request = peer.pendingWeaponPickup;
            if (request == null || now < peer.retryWeaponPickupAt) return;
            if (!modeRuntime || now > peer.weaponPickupUntil || !modeRuntime.WeaponStillAvailable(request.pickup))
            {
                peer.pendingWeaponPickup = null;
                return;
            }
            // A grip command can arrive before the pose that puts the guest within reach.
            peer.retryWeaponPickupAt = now + .05f;
            if (!modeRuntime.TryTakeRequestedWeapon(actorId, request)) return;
            peer.pendingWeaponPickup = null;
            nextMatch = 0;
        }

        void ReceivePowerTouch(PlayerRef player, Peer peer, int serial, ReadOnlySpan<byte> payload)
        {
            int pickup = BinaryPrimitives.ReadInt32LittleEndian(payload);
            float now = Time.unscaledTime;
            if (!LivePoseWindow.Newer(serial, peer.powerTouchSerial, peer.powerTouchSerial != 0) ||
                now < peer.nextPowerTouch || session.Modes?.PowerStillAvailable(pickup) != true) return;
            peer.nextPowerTouch = now + .08f;
            peer.powerTouchSerial = serial;
            peer.pendingPowerTouch = pickup;
            peer.powerTouchUntil = now + .35f;
            peer.retryPowerTouchAt = now;
            TryFinishPowerTouch(player, peer, now);
        }

        void TryFinishPowerTouch(PlayerRef player, Peer peer, float now)
        {
            int pickup = peer.pendingPowerTouch;
            if (pickup == 0 || now < peer.retryPowerTouchAt) return;
            if (now > peer.powerTouchUntil || !modeRuntime || !modeRuntime.PowerStillAvailable(pickup))
            {
                peer.pendingPowerTouch = 0;
                return;
            }
            // A touch can arrive one pose ahead of the guest's authoritative body.
            peer.retryPowerTouchAt = now + .05f;
            if (!modeRuntime.TryTakeTouchedPower(player.ToString(), pickup, out var power)) return;
            peer.pendingPowerTouch = 0;
            var bytes = new byte[PowerReceiptBytes];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, pickup);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), modeRuntime.Frame.revision);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), BitConverter.SingleToInt32Bits(power.remaining));
            bytes[12] = (byte)power.kind;
            Send(player, PowerReceipt, bytes, peer.powerTouchSerial);
        }

        void ReceivePowerReceipt(int serial, ReadOnlySpan<byte> payload)
        {
            if (!modeRuntime || !LivePoseWindow.Newer(serial, lastPowerReceipt, lastPowerReceipt != 0)) return;
            lastPowerReceipt = serial;
            modeRuntime.ConfirmTouchedPower(BinaryPrimitives.ReadInt32LittleEndian(payload),
                BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(4)), (EquipmentKind)payload[12],
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(payload.Slice(8))));
        }
        void SendMatchSound(string id,MatchSoundCue cue,Vector3 point)
        {
            if(!IsHost)return;
            foreach(var pair in peers)
            {
                if(!pair.Value.ready||pair.Key.ToString()!=id)continue;
                var bytes=new byte[MatchSoundBytes];
                bytes[0]=(byte)cue;
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(1,4),BitConverter.SingleToInt32Bits(point.x));
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(5,4),BitConverter.SingleToInt32Bits(point.y));
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(9,4),BitConverter.SingleToInt32Bits(point.z));
                Send(pair.Key,ModeMatchSound,bytes,unchecked(++soundSerial));
                return;
            }
        }
        static void ReceiveMatchSound(ReadOnlySpan<byte> bytes)
        {
            if(bytes[0]>(byte)MatchSoundCue.NearbyDeath)return;
            var point=new Vector3(
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(1,4))),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(5,4))),
                BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.Slice(9,4))));
            if(float.IsFinite(point.sqrMagnitude))GameEvents.RaiseMatchSound((MatchSoundCue)bytes[0],point);
        }
        void SendModeOutcome(string id,EliminationOutcome outcome)
        {
            if(!IsHost||!modeRuntime)return;
            foreach(var pair in peers)if(pair.Value.ready&&pair.Key.ToString()==id)
            {
                var spawn=modeRuntime.OutcomeSpawn(id,outcome==EliminationOutcome.Respawn);
                Send(pair.Key,ModeOutcome,Encoding.UTF8.GetBytes(JsonUtility.ToJson(new OutcomePacket{outcome=outcome,position=spawn.position,rotation=spawn.rotation})));
                break;
            }
        }
        void CaptureMatch()
        {
            ConnectModes();
            if(!IsHost||!modeRuntime||Time.unscaledTime<nextMatch)return;
            nextMatch=Time.unscaledTime+.2f;
            var matchJson = AttachAutomaticDisasterSchedule(modeRuntime.CaptureFrameJson(),
                modeRuntime.CaptureAutomaticDisasterSchedule());
            matchPacket=CastleFusionWire.Compress(Encoding.UTF8.GetBytes(matchJson));
            if(modeRuntime.Active)foreach(var pair in peers)if(pair.Value.ready)
            {
                var secret = modeRuntime.CaptureSecret(pair.Key.ToString());
                if (pair.Value.lastMysterySecret != secret || pair.Value.mysteryRound != modeRuntime.TrailRound)
                    Send(pair.Key, MysterySecret, Encoding.UTF8.GetBytes(secret), 0, () => pair.Value.lastMysterySecret = secret);
                var peer=pair.Value;int round=modeRuntime.TrailRound,cursor=peer.mysteryRound==round?peer.trailCount:0;
                for(int i=0;i<2&&(cursor<modeRuntime.Trails.Count||i==0&&peer.mysteryRound!=round);i++)
                {
                    int count=Mathf.Min(64,modeRuntime.Trails.Count-cursor),next=cursor+count;
                    var packet=Encoding.UTF8.GetBytes(modeRuntime.CaptureTrails(cursor));
                    Send(pair.Key,MysteryTrails,packet,0,()=>{peer.mysteryRound=round;peer.trailCount=next;});cursor=next;
                }
            }
        }
        void ReceiveMatch(ReadOnlySpan<byte> bytes)
        {
            ConnectModes();
            if (!modeRuntime) return;
            var matchJson = Encoding.UTF8.GetString(CastleFusionWire.Decompress(bytes.ToArray()));
            if (modeRuntime.ReceiveFrameJson(matchJson))
                modeRuntime.RetainReceivedAutomaticDisasterSchedule(ReadAutomaticDisasterSchedule(matchJson));
        }

        void PumpOrdnance()
        {
            if (!latestProvider || !modeRuntime || !HasAdmittedPeer()) return;
            double now = Time.unscaledTimeAsDouble;
            if (now < nextOrdnance) return;
            nextOrdnance = AdvanceNetworkDeadline(nextOrdnance, now, .05d);
            var frame = modeRuntime.Frame;
            var blaster = frame.blaster;
            bool active = frame.weaponProjectiles.Length != 0 ||
                blaster != null && (blaster.shots.Length != 0 || blaster.impacts.Length != 0);
            if (!active && !ordnanceWasActive) return;
            var packet = new OrdnancePacket
            {
                revision = frame.revision, epoch = frame.equipmentEpoch, phase = frame.phase,
                projectiles = frame.weaponProjectiles, blaster = blaster
            };
            var bytes = CastleFusionWire.Compress(Encoding.UTF8.GetBytes(JsonUtility.ToJson(packet)));
            if (PublishLiveFrame(ordnancePages, ref ordnanceSequence, bytes, ordnance: true))
                ordnanceWasActive = active;
        }

        internal void ReadOrdnancePage(byte[] fragment, int serial, int header)
        {
            var bytes = receivedOrdnancePages.Receive(fragment, serial, header);
            if (bytes == null) return;
            try
            {
                var packet = JsonUtility.FromJson<OrdnancePacket>(Encoding.UTF8.GetString(CastleFusionWire.Decompress(bytes)));
                ConnectModes();
                if (packet != null && modeRuntime)
                    modeRuntime.ReceiveLiveOrdnance(packet.revision, packet.epoch, packet.phase, packet.projectiles, packet.blaster);
            }
            catch (Exception error) when (error is System.IO.InvalidDataException or System.IO.IOException or ArgumentException)
            {
                Debug.LogWarning("Invalid live projectile update: " + error.Message, this);
            }
        }

        void ResetOrdnance()
        {
            ClearNativePages(ordnancePages);
            ordnancePages.Clear();
            receivedOrdnancePages.Reset();
            ordnanceSequence = 0;
            nextOrdnance = 0;
            ordnanceWasActive = false;
            if (modeRuntime) modeRuntime.ResetLiveOrdnance();
        }
        void ReceiveOutcome(ReadOnlySpan<byte> bytes)
        {
            ConnectModes();if(!modeRuntime)return;
            var p=JsonUtility.FromJson<OutcomePacket>(Encoding.UTF8.GetString(bytes.ToArray()));
            if(p==null||!Enum.IsDefined(typeof(EliminationOutcome),p.outcome)||!float.IsFinite(p.position.sqrMagnitude))return;
            modeRuntime.ApplyRemoteOutcome(p.outcome,p.position,p.rotation,p.role);
        }
        void DisconnectModes()
        {
            if(!modeRuntime)return;
            modeRuntime.CommandRequested-=SendModeCommand;
            modeRuntime.RemoteImpact-=QueueModeImpact;
            modeRuntime.RemoteMatchSound-=SendMatchSound;
            modeRuntime.RemoteEliminated-=SendModeOutcome;
            modeRuntime=null;
        }
    }
}
