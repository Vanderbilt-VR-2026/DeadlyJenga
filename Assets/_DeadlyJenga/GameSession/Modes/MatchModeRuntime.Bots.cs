using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        readonly List<Vector3> supportGoals=new List<Vector3>();
        List<Vector3> supportCandidates=new List<Vector3>();
        List<Vector3> pendingSupportCandidates=new List<Vector3>();
        Dictionary<Vector3,ModeHazardTactics.MovingLanding> supportWaveContacts=new();
        Dictionary<Vector3,ModeHazardTactics.MovingLanding> pendingWaveContacts=new();
        readonly List<Vector3> searchStages=new List<Vector3>(8);
        readonly ModeSearchGeometry.MidfieldSupports midfieldSupports = new();
        float nextSupportGoals;
        int supportCursor=-1,supportSampleFrame=-1,supportRevision,supportBlockCount;
        IWorldQuery supportWorld;
        void RefreshSupportGoals()
        {
            var world=Services.World;
            if(!ReferenceEquals(supportWorld,world))
            {
                supportWorld=world;supportCursor=-1;nextSupportGoals=0;
                midfieldSupports.Invalidate();
                supportCandidates.Clear();supportGoals.Clear();supportWaveContacts.Clear();pendingSupportCandidates.Clear();
            }
            if(world==null || supportSampleFrame==Time.frameCount)return;
            supportSampleFrame=Time.frameCount;
            var blocks=world.Blocks;
            int revision=(world as ISyncedWorld)?.Revision??0;
            if(supportRevision!=revision||supportBlockCount!=blocks.Count)
            {
                supportRevision=revision;supportBlockCount=blocks.Count;
                nextSupportGoals=0;supportCursor=-1;
                midfieldSupports.Invalidate();
                supportCandidates.Clear();supportGoals.Clear();supportWaveContacts.Clear();
            }
            if(supportCursor<0 && Time.time<nextSupportGoals)return;
            if(supportCursor<0){pendingSupportCandidates.Clear();pendingWaveContacts.Clear();supportCursor=0;}
            double deadline=Time.realtimeSinceStartupAsDouble+.001;
            int limit=Mathf.Min(blocks.Count,supportCursor+16);
            while(supportCursor<limit)
            {
                var body=blocks[supportCursor++];
                SampleSupport(world,body);
                if(Time.realtimeSinceStartupAsDouble>=deadline)break;
            }
            if(supportCursor==blocks.Count)
            {
                (supportCandidates,pendingSupportCandidates)=(pendingSupportCandidates,supportCandidates);
                (supportWaveContacts,pendingWaveContacts)=(pendingWaveContacts,supportWaveContacts);
                supportCursor=-1;nextSupportGoals=Time.time+5;
                RankSupportGoals();
            }
            else if(supportCandidates.Count==0 && pendingSupportCandidates.Count>0)
            {
                // Supply initial destinations while the rest of a newly loaded map is sampled.
                supportCandidates.AddRange(pendingSupportCandidates);
                foreach(var contact in pendingWaveContacts)supportWaveContacts[contact.Key]=contact.Value;
                RankSupportGoals();
            }
        }
        void SampleSupport(IWorldQuery world,Rigidbody body)
        {
            if(!body||!body.gameObject.activeInHierarchy||body.linearVelocity.sqrMagnitude>9)return;
            var collider=body.GetComponent<Collider>();if(!collider)return;
            var bounds=collider.bounds;
            int samples=Mathf.Max(bounds.size.x,bounds.size.z)>5?5:1;
            for(int i=0;i<samples;i++)
            {
                var probe=bounds.center;
                probe.y=bounds.max.y+.5f;
                if(i==1||i==2)probe.x+=bounds.extents.x*(i==1?-.65f:.65f);
                if(i==3||i==4)probe.z+=bounds.extents.z*(i==3?-.65f:.65f);
                if(!collider.Raycast(new Ray(probe,Vector3.down),out var hit,bounds.size.y+1)||
                    hit.normal.y<=.65f||hit.point.y<=world.WaterHeight(hit.point)+.2f)continue;
                if(Physics.CheckCapsule(hit.point+Vector3.up*.38f,hit.point+Vector3.up*1.55f,.3f,
                    (1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))continue;
                var landing=hit.point+Vector3.up*.05f;
                pendingSupportCandidates.Add(landing);
                if(!body.isKinematic)pendingWaveContacts[landing]=new ModeHazardTactics.MovingLanding(body,landing,collider);
            }
        }
        void RankSupportGoals()
        {
            midfieldSupports.Invalidate();
            supportGoals.Clear();
            supportCandidates.Sort((a,b)=>b.y.CompareTo(a.y));
            foreach(var p in supportCandidates)
            {
                bool crowded=false;foreach(var selected in supportGoals)if((selected-p).sqrMagnitude<16){crowded=true;break;}
                if(!crowded)supportGoals.Add(p);if(supportGoals.Count>=12)break;
            }
        }
        static bool VisibleTo(Vector3 from,Vector3 target)
        {
            Vector3 delta=target+Vector3.up*.6f-(from+Vector3.up*.6f);
            return delta.sqrMagnitude<30*30&&!Physics.Raycast(from+Vector3.up*.6f,delta.normalized,delta.magnitude,1|(1<<Layers.Block)|(1<<Layers.Surface),QueryTriggerInteraction.Ignore);
        }
        static void AddGoal(List<BotObjective> goals,string id,BotObjectiveKind kind,Vector3 point,GameObject subject,float radius,float priority)
        {goals.Add(new BotObjective{id=id,kind=kind,position=point,subject=subject,radius=radius,priority=priority,expiresAt=Time.time+1});}
    }
}
