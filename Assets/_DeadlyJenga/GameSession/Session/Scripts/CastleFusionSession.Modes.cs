using System;
using System.Text;
using System.Buffers.Binary;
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
        const int MatchStateJsonLimit = 512_000;
        const int AutomaticDisasterScheduleVersion = 1, AutomaticDisasterScheduleLimit = 32_768;
        int soundSerial;
        MatchModeRuntime modeRuntime;
        byte[] matchPacket;
        float nextMatch;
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
        { if(!IsHost&&welcomed&&command!=null&&command.Length<=8192)Send(default,ModeCommand,Encoding.UTF8.GetBytes(command)); }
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
                Send(pair.Key,MysterySecret,Encoding.UTF8.GetBytes(modeRuntime.CaptureSecret(pair.Key.ToString())));
                var peer=pair.Value;int round=modeRuntime.TrailRound,cursor=peer.mysteryRound==round?peer.trailCount:0;
                for(int i=0;i<2&&(cursor<modeRuntime.Trails.Count||i==0&&cursor==0);i++)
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
