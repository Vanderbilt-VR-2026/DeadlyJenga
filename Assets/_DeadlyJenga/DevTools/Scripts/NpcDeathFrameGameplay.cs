#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Profiling;

namespace DeadlyJenga.DevTools
{
    public interface IDeathFrameTrace
    {
        void Start();
        void MarkReference();
        void Stop();
        void Write(string path,int eventFrame);
    }

    public static class NpcDeathFrameGameplay
    {
        internal sealed class PlayerCpuTrace : IDeathFrameTrace
        {
            readonly string rawPath;
            readonly ProfilerMarker reference;
            bool recording, previousEnabled;
            string previousPath;
            int firstFrame, lastFrame;

            public PlayerCpuTrace(string directory,string label,string marker)
            {
                rawPath=Path.Combine(directory,label+".raw");
                reference=new ProfilerMarker(marker);
            }

            public void Start()
            {
                if(recording)return;
                if(Profiler.enableBinaryLog || File.Exists(rawPath))
                    throw new InvalidOperationException("A CPU capture is already active or exists at "+rawPath);
                previousEnabled=Profiler.enabled;
                previousPath=Profiler.logFile;
                firstFrame=Time.frameCount;
                Profiler.logFile=rawPath;
                Profiler.enableBinaryLog=true;
                Profiler.enabled=true;
                recording=true;
            }

            public void MarkReference()
            {
                if(!recording)return;
                reference.Begin();
                reference.End();
            }

            public void Stop()
            {
                if(!recording)return;
                lastFrame=Time.frameCount;
                Profiler.enabled=false;
                Profiler.enableBinaryLog=false;
                Profiler.logFile=previousPath;
                Profiler.enabled=previousEnabled;
                recording=false;
            }

            public void Write(string path,int eventFrame)
            {
                var raw=new FileInfo(rawPath);
                if(!raw.Exists || raw.Length==0)throw new IOException("Missing native CPU capture "+rawPath);
                File.WriteAllText(path,$"Native CPU capture {raw.Name}, bytes={raw.Length}, firstUnityFrame={firstFrame}, referenceUnityFrame={eventFrame}, lastUnityFrame={lastFrame}.");
            }
        }

        public static IEnumerator RunPlayerCpu(CastlePlaySession session,string report,string directory) =>
            Run(session,report,directory,sandDeathCpu:true,createTrace:(marker,label,_)=>new PlayerCpuTrace(directory,label,marker),traceAllConditions:true);

        const int Capacity=2048;
        const float MatchedStartSeconds=3;
        const float SolidImpactSeconds=4;
        const float ControlReferenceSeconds=1.5f;
        const float ReferenceHalfWindowSeconds=.5f;
        static readonly string[] Counters={"Main Thread","Physics.Simulate","GC Allocated In Frame","DJ.Bot.Command",
            "DJ.Death.IslandElimination","DJ.Death.Eliminated","DJ.Death.ApplyOutcome","DJ.Death.Respawn",
            "DJ.Match.CaptureStats","DJ.Death.Visuals","DJ.Death.MeltSpawn","DJ.Death.BodyBurst","DJ.Death.CandyPieces"};
        struct Row
        {
            public int frame,deaths,respawns,tickets,population;
            public double wall,wallElapsed;
            public float simBefore,simElapsed,sinkProgress;
            public bool alive,dying,sinking,visible;
        }

        public static IEnumerator Run(CastlePlaySession session,string report,string evidenceDirectory,bool traceAllocation=false,bool sandDeathCpu=false,Func<string,string,bool,IDeathFrameTrace> createTrace=null,bool traceAllConditions=false)
        {
            var bot=((CastleBotPopulation)session.SurvivorBots).Bots[0];
            var actor=bot.GetComponent<IModeActor>();
            var motor=bot.Motor;
            float deadline=Time.time+20;
            while(session.Modes.Frame.phase!=RoundPhase.Playing || !motor.Grounded)
            {
                if(Time.time>=deadline)throw new InvalidOperationException("No stable starting block for the solid-floor control.");
                yield return null;
            }
            Vector3 solid=motor.StandingBody?bot.transform.position:FindSolidBlock(Services.World,bot.transform.position);
            var renderers=new List<Renderer>();
            Transform sampledRoot=null;
            void RefreshRenderers()
            {
                sampledRoot=actor.Visual;
                renderers.Clear();
                if(sampledRoot)sampledRoot.GetComponentsInChildren(true,renderers);
            }
            bool AvatarDrawable()
            {
                if(actor.Visual!=sampledRoot)RefreshRenderers();
                if(!sampledRoot || !sampledRoot.gameObject.activeInHierarchy)return false;
                foreach(var part in renderers)
                    if(part && (part is MeshRenderer || part is SkinnedMeshRenderer) && part.enabled &&
                        !part.forceRenderingOff && part.gameObject.activeInHierarchy &&
                        part.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)return true;
                return false;
            }
            float viewAboveFeet=actor.ViewPose.position.y-actor.transform.position.y;
            var island=FindIslandFloor(Services.World,viewAboveFeet);
            Vector3 sand=island.point;
            var rules=session.Modes.Rules;
            File.AppendAllText(report,
                FormattableString.Invariant($"Death frame probe: one bot, physical island floor {sand:F2} on {island.collider.name}, water={Services.World.WaterHeight(sand):F3}m, standing view above feet={viewAboveFeet:F3}m, solid {solid:F2}. Only CandyMelt creation is suppressed. Runtime={Application.platform}, editor={Application.isEditor}. Wall interval ends at the sampled frame. Recorder values are completed samples available at that frame (nanoseconds, except GC bytes); -1 denotes no new sample.\n")+
                FormattableString.Invariant($"Effective rules mode={rules.mode} island={rules.island} sinkGrace={rules.sinkGraceSeconds:F3}s sinkSpeed={rules.sinkSpeed:F3} sinkMoveScale={rules.sinkMoveScale:F3} deaths={rules.deathEnabled} health={rules.healthEnabled} tickets={rules.tickets} disasters={rules.automaticDisasters} timeScale={Time.timeScale:F3} captureRate={Time.captureFramerate} targetFrameRate={Application.targetFrameRate}.\n")+
                FormattableString.Invariant($"Matched windows include only full sampled intervals: first {MatchedStartSeconds:F1} simulated seconds while alive, then a separate ±{ReferenceHalfWindowSeconds:F1}s reference window around real elimination or a pseudo-event at {ControlReferenceSeconds:F1}s in sand control. Full lifecycle rows are retained.\n"));
            bool oldSuppress=CandyMelt.SuppressForProfiling;
            bool oldInputSuspended=motor.InputSuspended;
            int meltCount=CandyMelt.ProfileSpawnCount;
            CandyMelt.SuppressForProfiling=true;
            int eventFrame=-1,events=0,failedCases=0;
            float eventAt=-1;
            IDeathFrameTrace trace=null;
            Coroutine pendingImpact=null;
            IEnumerator ImpactOnPlayerFrame()
            {
                // The Editor update can fall outside a recorded PlayerLoop frame.
                yield return null;
                ((IDamageable)motor).Damage(motor.MaxHealth+1,session.Player.gameObject);
                if(motor.Alive)motor.InputSuspended=oldInputSuspended;
                pendingImpact=null;
            }
            void OnDeath(GameObject who,GameObject source)
            {
                if(who!=bot.gameObject)return;
                eventFrame=Time.frameCount;eventAt=Time.time;events++;
                trace?.MarkReference();
            }
            GameEvents.Eliminated+=OnDeath;
            var recorders=new ProfilerRecorder[Counters.Length];
            var counts=new int[Counters.Length];
            var samples=new long[Capacity,Counters.Length];
            var rows=new Row[Capacity];
            var fontEvents = new (int frame, Font font)[Capacity];
            int fontEventCount = 0;
            bool captureFonts = false;
            void OnFontRebuilt(Font font)
            {
                if (!captureFonts) return;
                if (fontEventCount < fontEvents.Length) fontEvents[fontEventCount] = (Time.frameCount, font);
                fontEventCount++;
            }
            try
            {
                Font.textureRebuilt += OnFontRebuilt;
                int trials=traceAllocation || sandDeathCpu ? 3 : 9;
                for(int trial=0;trial<trials;trial++)
                {
                    int repeat=trial/3;
                    // Rotate the order so each condition runs first in one repetition.
                    int condition=(trial+repeat)%3;
                    string label=condition==0?"sand-control":condition==1?"sand-death":"solid-death";
                    if(traceAllConditions || traceAllocation && condition!=0 || sandDeathCpu && condition==1)
                        trace=createTrace("DJ.Death.AllocationReference."+label,label,sandDeathCpu || condition==2);
                    var anchor=condition==2?solid:sand;
                    // Hold only the solid control still while allowing its actual grounding physics.
                    if(condition==2)motor.InputSuspended=true;
                    motor.Place(anchor+Vector3.up*.06f,Quaternion.identity);
                    if(condition!=2)bot.SetJourneyDestination(anchor,12);
                    float wait=Time.time+6;
                    while(!motor.Grounded || (condition==2 ? !motor.StandingBody : !motor.Sinking))
                    {
                        if(Time.time>wait)throw new InvalidOperationException("Failed to establish "+label+" at "+motor.transform.position);
                        yield return null;
                    }
                    RefreshRenderers();
                    var solidBody=condition==2?motor.StandingBody:null;
                    Vector3 impactFeet=default;
                    var initial=FindPlayer(session,actor.ActorId);
                    int deathsBefore=initial.deaths, ticketsBefore=session.Modes.Frame.teams[initial.team].tickets;
                    int beforeEvents=events,index=0;eventFrame=-1;eventAt=-1;
                    bool delivered=false,sawDying=false,sawHidden=false,sawReturn=false;
                    int controlTraceFrame=-1;
                    float start=Time.time,returnAt=-1;
                    float previousSim=0;
                    for(int i=0;i<Counters.Length;i++)
                    {
                        var category=i==0?ProfilerCategory.Internal:i==1?ProfilerCategory.Physics:i==2?ProfilerCategory.Memory:ProfilerCategory.Scripts;
                        recorders[i]=ProfilerRecorder.StartNew(category,Counters[i],Capacity);
                        counts[i]=0;
                    }
                    fontEventCount = 0;
                    captureFonts = true;
                    double wallStart=Time.realtimeSinceStartupAsDouble,previous=wallStart;
                    while(Time.time-start<14)
                    {
                        yield return null;
                        double now=Time.realtimeSinceStartupAsDouble;
                        if(index>=Capacity)throw new InvalidOperationException("Death capture buffer exhausted.");
                        var frame=FindPlayer(session,actor.ActorId);
                        float simElapsed=Time.time-start;
                        if(trace!=null)
                        {
                            bool approachingDeath=condition==0 || (condition==1 ? motor.SinkProgress>=.65f : simElapsed>=SolidImpactSeconds-.5f);
                            if(eventFrame<0 && approachingDeath)trace.Start();
                            if(condition==0 && controlTraceFrame<0 && simElapsed>=ControlReferenceSeconds)
                            {
                                controlTraceFrame=Time.frameCount;
                                trace.MarkReference();
                            }
                            if(condition==1 && !sandDeathCpu && eventFrame>=0 && Time.frameCount>=eventFrame+6)trace.Stop();
                        }
                        bool visible=AvatarDrawable();
                        rows[index]=new Row{frame=Time.frameCount,wall=(now-previous)*1000,deaths=frame.deaths,
                            respawns=bot.Respawns,tickets=session.Modes.Frame.teams[frame.team].tickets,population=session.SurvivorBots.Count,
                            alive=motor.Alive,dying=frame.dying,sinking=motor.Sinking,visible=visible,
                            simBefore=previousSim,simElapsed=simElapsed,wallElapsed=(now-wallStart)*1000,sinkProgress=frame.sinkProgress};
                        previous=now;previousSim=simElapsed;
                        for(int i=0;i<Counters.Length;i++)
                        {
                            var rec=recorders[i];
                            int count=rec.Valid?rec.Count:0;
                            samples[index,i]=count>counts[i]?rec.LastValue:-1;
                            counts[i]=count;
                        }
                        index++;
                        if(condition==2 && !delivered &&
                            (!motor.Grounded || motor.Sinking || motor.StandingBody!=solidBody))
                            throw new InvalidOperationException($"Victim lost the original solid body before impact at {motor.transform.position:F3}.");
                        if(condition==0 && simElapsed>=MatchedStartSeconds)break;
                        if(condition==2 && !delivered && Time.time-start>=SolidImpactSeconds)
                        {
                            delivered=true;
                            impactFeet=motor.transform.position;
                            if(trace!=null) pendingImpact=motor.StartCoroutine(ImpactOnPlayerFrame());
                            else
                            {
                                ((IDamageable)motor).Damage(motor.MaxHealth+1,session.Player.gameObject);
                                if(motor.Alive)motor.InputSuspended=oldInputSuspended;
                            }
                        }
                        if(frame.dying)sawDying=true;
                        if(!visible || !motor.Alive)sawHidden=true;
                        if(events>beforeEvents && frame.deaths==deathsBefore+1 && !frame.dying && frame.alive && motor.Alive)
                        {
                            sawReturn=true;
                            if(returnAt<0)returnAt=Time.time;
                            if(Time.time-returnAt>=1.25f)break;
                        }
                    }
                    captureFonts = false;
                    trace?.Stop();
                    for(int i=0;i<recorders.Length;i++){recorders[i].Dispose();recorders[i]=default;}
                    float reference=condition==0?ControlReferenceSeconds:eventAt>=0?eventAt-start:float.NaN;
                    string referenceKind=condition==0?"pseudo-control":eventAt>=0?"elimination":"missing-elimination";
                    string referenceText=float.IsFinite(reference)?reference.ToString("F6",CultureInfo.InvariantCulture):"";
                    string file=Path.Combine(evidenceDirectory,$"death-{repeat+1}-{label}.csv");
                    using(var writer=new StreamWriter(file))
                    {
                        writer.WriteLine("frame,interval_ms,eliminated_frame,motor_alive,dying,sinking,visual_active,deaths,bot_revives,tickets,population,"+string.Join(",",Counters)+
                            ",sim_interval_start_s,sim_elapsed_s,wall_elapsed_ms,sink_progress,reference_kind,reference_sim_s");
                        for(int j=0;j<index;j++)
                        {
                            var r=rows[j];
                            writer.Write(FormattableString.Invariant($"{r.frame},{r.wall:F3},{eventFrame},{r.alive},{r.dying},{r.sinking},{r.visible},{r.deaths},{r.respawns},{r.tickets},{r.population}"));
                            for(int i=0;i<Counters.Length;i++)writer.Write(","+samples[j,i].ToString(CultureInfo.InvariantCulture));
                            writer.WriteLine(FormattableString.Invariant($",{r.simBefore:F6},{r.simElapsed:F6},{r.wallElapsed:F3},{r.sinkProgress:F6},{referenceKind},{referenceText}"));
                        }
                    }
                    using (var writer = new StreamWriter(Path.Combine(evidenceDirectory,$"font-atlas-{repeat+1}-{label}.txt")))
                    {
                        int referenceFrame = eventFrame;
                        if (condition == 0)
                            for (int i = 0; i < index; i++)
                                if (rows[i].simElapsed >= ControlReferenceSeconds) { referenceFrame = rows[i].frame; break; }
                        writer.WriteLine($"reference={referenceKind} frame={referenceFrame} events={fontEventCount} retained={Math.Min(fontEventCount,fontEvents.Length)}");
                        for (int i = 0; i < Math.Min(fontEventCount,fontEvents.Length); i++)
                        {
                            var entry = fontEvents[i];
                            writer.WriteLine($"frame={entry.frame} relative={entry.frame-referenceFrame} font={(entry.font ? entry.font.name : "(destroyed)")}");
                        }
                    }
                    var end=FindPlayer(session,actor.ActorId);
                    if(condition==2 && delivered)
                        File.AppendAllText(report,$"SOLID IMPACT body={solidBody.name} feet={impactFeet:F3} inputHeldForSetup=true\n");
                    bool pass=condition==0 ? events==beforeEvents && end.deaths==deathsBefore && motor.Sinking :
                        events==beforeEvents+1 && sawDying && sawHidden && sawReturn && end.deaths==deathsBefore+1;
                    int expectedTickets=ticketsBefore-(condition==0?0:1);
                    pass &= session.Modes.Frame.teams[end.team].tickets==expectedTickets && session.SurvivorBots.Count==1 && CandyMelt.ProfileSpawnCount==meltCount;
                    int worst=0;for(int i=1;i<index;i++)if(rows[i].wall>rows[worst].wall)worst=i;
                    File.AppendAllText(report,$"{(pass?"PASS":"FAIL")} {label} repetition={repeat+1} n={index} worst={rows[worst].wall:F3}ms frame={rows[worst].frame} eliminatedFrame={eventFrame} events={events-beforeEvents} dying={sawDying} hiddenOrDead={sawHidden} returned={sawReturn}\n");
                    if(trace!=null)
                    {
                        string filename=traceAllConditions?label+"-native-cpu.txt":sandDeathCpu?"sand-death-cpu-tree.txt":condition==1?"sand-death-allocation-tree.txt":"solid-death-cpu-tree.txt";
                        trace.Write(Path.Combine(evidenceDirectory,filename),condition==0?controlTraceFrame:eventFrame);
                        trace=null;
                    }
                    var captured=rows.Take(index);
                    File.AppendAllText(report,$"  first-alive-3s {Describe(captured.Where(row=>row.simElapsed<=MatchedStartSeconds && row.alive && !row.dying))}\n"+
                        $"  matched-reference kind={referenceKind} center={referenceText}s {Describe(captured.Where(row=>row.simBefore>=reference-ReferenceHalfWindowSeconds && row.simElapsed<=reference+ReferenceHalfWindowSeconds))}\n"+
                        $"  full-lifecycle {Describe(captured)}\n");
                    bool drawnBefore=captured.Any(row=>row.visible && (eventFrame<0 || row.frame<eventFrame));
                    bool hiddenWhileDead=captured.Any(row=>!row.visible && (row.dying || !row.alive));
                    bool drawnAfter=captured.Any(row=>row.frame>eventFrame && row.visible && row.alive && !row.dying);
                    bool visualPass=drawnBefore && (condition==0 || hiddenWhileDead && drawnAfter);
                    File.AppendAllText(report,$"{(visualPass?"PASS":"FAIL")} {label} drawable avatar before={drawnBefore} hiddenDuringDeath={hiddenWhileDead} returnedDrawable={condition!=0 && drawnAfter}\n");
                    if(!pass || !visualPass)failedCases++;
                    if(condition==2 && motor.Alive)motor.InputSuspended=oldInputSuspended;
                    motor.Place(solid+Vector3.up*.06f,Quaternion.identity);
                    yield return null;
                    float settle=Time.time+1;while(Time.time<settle)yield return null;
                }
                if(failedCases>0)throw new InvalidOperationException($"{failedCases} of {trials} death profiling cases failed. See the per-case report.");
            }
            finally
            {
                if(motor && pendingImpact!=null)motor.StopCoroutine(pendingImpact);
                trace?.Stop();
                Font.textureRebuilt -= OnFontRebuilt;
                GameEvents.Eliminated-=OnDeath;
                CandyMelt.SuppressForProfiling=oldSuppress;
                if(motor && motor.Alive)motor.InputSuspended=oldInputSuspended;
                foreach(var rec in recorders)if(rec.Valid)rec.Dispose();
            }
        }

        static string Describe(IEnumerable<Row> frames)
        {
            var sequence=frames.ToArray();
            if(sequence.Length==0)return "samples=0";
            var intervals=sequence.Select(row=>row.wall).OrderBy(value=>value).ToArray();
            int n=intervals.Length,p95=Mathf.Clamp(Mathf.CeilToInt(n*.95f)-1,0,n-1);
            double median=(intervals[(n-1)/2]+intervals[n/2])*.5;
            int skipped=sequence[sequence.Length-1].frame-sequence[0].frame+1-n;
            return FormattableString.Invariant($"samples={n} omittedFrames={skipped} sim={sequence[0].simBefore:F3}..{sequence[n-1].simElapsed:F3}s wall={intervals.Sum():F3}ms p50={median:F3}ms p95={intervals[p95]:F3}ms max={intervals[n-1]:F3}ms");
        }

        public static MatchPlayerFrame FindPlayer(CastlePlaySession session,string id)
        {
            foreach(var player in session.Modes.Frame.players)if(player.id==id)return player;
            throw new InvalidOperationException("Tracked bot disappeared from the score frame.");
        }

        public static Vector3 FindSolidBlock(IWorldQuery world,Vector3 origin)
        {
            float best=float.PositiveInfinity;
            Vector3 landing=default;
            foreach(var body in world.Blocks)
            {
                if(!body || !body.TryGetComponent<Collider>(out var shape) || !shape.enabled)continue;
                var bounds=shape.bounds;
                var point=new Vector3(bounds.center.x,bounds.max.y+.25f,bounds.center.z);
                if(!shape.Raycast(new Ray(point,Vector3.down),out var hit,1) || hit.normal.y<.85f ||
                    hit.point.y<=world.WaterHeight(hit.point)+.35f ||
                    Physics.CheckCapsule(hit.point+Vector3.up*.38f,hit.point+Vector3.up*1.55f,.3f,
                        (1<<Layers.Block)|(1<<Layers.Surface)|1,QueryTriggerInteraction.Ignore))continue;
                float distance=(origin-hit.point).sqrMagnitude;
                if(distance<best){best=distance;landing=hit.point;}
            }
            if(float.IsPositiveInfinity(best))throw new InvalidOperationException("No clear solid-block control surface.");
            return landing;
        }

        static RaycastHit FindIslandFloor(IWorldQuery world,float viewAboveFeet)
        {
            var bounds=world.PlayableBounds;
            int islandMask=(1<<Layers.Surface)|1;
            int mask=islandMask|(1<<Layers.Block);
            for(int ring=1;ring<=12;ring++)
                for(int k=0;k<12;k++)
                {
                    float angle=k*Mathf.PI/6;
                    var start=world.Center+ring*3*new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    start.y=bounds.max.y+2;
                    if(!Physics.Raycast(start,Vector3.down,out var hit,bounds.size.y+80,mask,QueryTriggerInteraction.Ignore) ||
                        ((1<<hit.collider.gameObject.layer)&islandMask)==0 || hit.normal.y<.85f ||
                        hit.collider.TryGetComponent<ILethalGround>(out _))continue;
                    var body=Climbables.TryGet(hit.collider,out var owner)?owner.Body:hit.rigidbody;
                    // Tickets can sink feet on the ordinary foundation while the standing view remains above water.
                    if(body||hit.point.y+viewAboveFeet<=world.WaterHeight(hit.point)+.25f)continue;
                    return hit;
                }
            throw new InvalidOperationException("No ordinary sinking island surface found.");
        }
    }
}
#endif
