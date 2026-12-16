using System;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.CandyAudio
{
    public sealed partial class CandyFeedback
    {
        IWorldQuery outageAudioWorld;
        bool outageAudible,nearOutageNeon;
        float nextFailedRestart,nextNeonScan;

        void UpdatePowerOutageAudio(CandyAudioEngine engine,DisasterFrame frame,Transform anchor,
            bool announced,bool sameSession)
        {
            var world=Services.World;
            bool visitingLobby = Services.Session is ILobbyMatchVisitControls { VisitingLobby: true };
            bool sameContext=sameSession&&ReferenceEquals(outageAudioWorld,world);
            outageAudioWorld=world;
            if(!sameContext)
            {
                outageAudible=false;
                nearOutageNeon=false;
            }

            var phase=MatchRuntime.Current?.Frame?.phase;
            bool active=frame!=null&&anchor&&world!=null&&!(Services.Session is ILobbyControls)&&
                phase!=RoundPhase.Victory&&phase!=RoundPhase.Results;
            var pos=engine.Listener.position;
            if(!active)
            {
                if(outageAudible && !visitingLobby)
                    engine.Play(CandySound.PowerUp,pos,.9f,GetInstanceID(),local:true);
                outageAudible=false;
                nearOutageNeon=false;
                return;
            }

            float now=Time.unscaledTime;
            if(!outageAudible)
            {
                outageAudible=true;
                nextFailedRestart=now+4f;
                nextNeonScan=now+1.8f;
                if(!visitingLobby && (sameContext||announced))
                    engine.Play(CandySound.PowerDown,pos,1f,GetInstanceID(),local:true);
            }

            engine.Loop(CandySound.OutageHum,anchor,.48f);
            if(now>=nextFailedRestart&&frame.remaining>3f)
            {
                bool played=engine.Play(CandySound.OutageFailedRestart,anchor.position,.85f,GetInstanceID());
                nextFailedRestart=now+(played?10f:1f);
            }

            if(now<nextNeonScan)return;
            nextNeonScan=now+.25f;
            Rigidbody nearest=null;
            float distanceSquared=nearOutageNeon?36f:16f;
            if(frame.blocks!=null)
            {
                var blocks=world.Blocks;
                foreach(int index in frame.blocks)
                {
                    if(index<0||index>=blocks.Count)continue;
                    var block=blocks[index];
                    if(!block||!block.gameObject.activeInHierarchy)continue;
                    float distance=(block.worldCenterOfMass-pos).sqrMagnitude;
                    if(distance>distanceSquared)continue;
                    distanceSquared=distance;
                    nearest=block;
                }
            }
            if(!nearest)nearOutageNeon=false;
            else if(!nearOutageNeon&&engine.Play(CandySound.OutageNeon,nearest.worldCenterOfMass,.85f,GetInstanceID()))
                nearOutageNeon=true;
        }
    }
}
