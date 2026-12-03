using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using Unity.Profiling;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    internal static class NpcDeathFrameChecks
    {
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

        internal static IEnumerator Run(CastlePlaySession session,string report,string evidenceDirectory,bool traceAllocation=false,bool sandDeathCpu=false)
        {
            var bot=session.Bots().Bots[0];
            var actor=bot.GetComponent<IModeActor>();
            var motor=bot.Motor;
            float deadline=Time.time+20;
            while(session.Modes.Frame.phase!=RoundPhase.Playing || !motor.Grounded)
            {
                if(Time.time>=deadline)throw new InvalidOperationException("No stable starting block for the solid-floor control.");
                yield return null;
            }
            Vector3 solid=motor.StandingBody?bot.transform.position:FindSolidBlock(Services.World,bot.transform.position);
            var bodyRenderer=actor.Visual.GetComponentInChildren<SkinnedMeshRenderer>();
            float viewAboveFeet=actor.ViewPose.position.y-actor.transform.position.y;
            var island=FindIslandFloor(Services.World,viewAboveFeet);
            Vector3 sand=island.point;
            var rules=session.Modes.Rules;
            File.AppendAllText(report,
                FormattableString.Invariant($"Death frame probe: one bot, physical island floor {sand:F2} on {island.collider.name}, water={Services.World.WaterHeight(sand):F3}m, standing view above feet={viewAboveFeet:F3}m, solid {solid:F2}. Only CandyMelt creation is suppressed. Desktop editor. Wall interval ends at the sampled frame. Recorder values are completed samples available at that frame (nanoseconds, except GC bytes); -1 denotes no new sample.\n")+
                FormattableString.Invariant($"Effective rules mode={rules.mode} island={rules.island} sinkGrace={rules.sinkGraceSeconds:F3}s sinkSpeed={rules.sinkSpeed:F3} sinkMoveScale={rules.sinkMoveScale:F3} deaths={rules.deathEnabled} health={rules.healthEnabled} tickets={rules.tickets} disasters={rules.automaticDisasters} timeScale={Time.timeScale:F3} captureRate={Time.captureFramerate} targetFrameRate={Application.targetFrameRate}.\n")+
                FormattableString.Invariant($"Matched windows include only full sampled intervals: first {MatchedStartSeconds:F1} simulated seconds while alive, then a separate ±{ReferenceHalfWindowSeconds:F1}s reference window around real elimination or a pseudo-event at {ControlReferenceSeconds:F1}s in sand control. Full lifecycle rows are retained.\n"));
            bool oldSuppress=CandyMelt.SuppressForProfiling;
            bool oldInputSuspended=motor.InputSuspended;
            int meltCount=CandyMelt.ProfileSpawnCount;
            CandyMelt.SuppressForProfiling=true;
            int eventFrame=-1,events=0,failedCases=0;
            float eventAt=-1;
            NpcAllocationTrace trace=null;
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
            try
            {
                int trials=traceAllocation || sandDeathCpu ? 3 : 9;
                for(int trial=0;trial<trials;trial++)
                {
                    int repeat=trial/3;
                    // Rotate the order so each condition runs first in one repetition.
                    int condition=(trial+repeat)%3;
                    string label=condition==0?"sand-control":condition==1?"sand-death":"solid-death";
                    if(traceAllocation && condition!=0 || sandDeathCpu && condition==1)
                        trace=new NpcAllocationTrace("DJ.Death.AllocationReference."+label,label,profileCpu:sandDeathCpu || condition==2);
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
                    var solidBody=condition==2?motor.StandingBody:null;
                    Vector3 impactFeet=default;
                    var initial=FindPlayer(session,actor.ActorId);
                    int deathsBefore=initial.deaths, ticketsBefore=session.Modes.Frame.teams[initial.team].tickets;
                    int beforeEvents=events,index=0;eventFrame=-1;eventAt=-1;
                    bool delivered=false,sawDying=false,sawHidden=false,sawReturn=false;
                    float start=Time.time,returnAt=-1;
                    float previousSim=0;
                    for(int i=0;i<Counters.Length;i++)
                    {
                        var category=i==0?ProfilerCategory.Internal:i==1?ProfilerCategory.Physics:i==2?ProfilerCategory.Memory:ProfilerCategory.Scripts;
                        recorders[i]=ProfilerRecorder.StartNew(category,Counters[i],Capacity);
                        counts[i]=0;
                    }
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
                            bool approachingDeath=condition==1 ? motor.SinkProgress>=.65f : simElapsed>=SolidImpactSeconds-.5f;
                            if(eventFrame<0 && approachingDeath)trace.Start();
                            if(condition==1 && !sandDeathCpu && eventFrame>=0 && Time.frameCount>=eventFrame+6)trace.Stop();
                        }
                        bool visible=actor.Visual && actor.Visual.gameObject.activeInHierarchy &&
                            (!bodyRenderer || bodyRenderer.enabled && !bodyRenderer.forceRenderingOff && bodyRenderer.gameObject.activeInHierarchy);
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
                        string filename=sandDeathCpu?"sand-death-cpu-tree.txt":condition==1?"sand-death-allocation-tree.txt":"solid-death-cpu-tree.txt";
                        trace.Write(Path.Combine(evidenceDirectory,filename),eventFrame);
                        trace=null;
                    }
                    var captured=rows.Take(index);
                    File.AppendAllText(report,$"  first-alive-3s {Describe(captured.Where(row=>row.simElapsed<=MatchedStartSeconds && row.alive && !row.dying))}\n"+
                        $"  matched-reference kind={referenceKind} center={referenceText}s {Describe(captured.Where(row=>row.simBefore>=reference-ReferenceHalfWindowSeconds && row.simElapsed<=reference+ReferenceHalfWindowSeconds))}\n"+
                        $"  full-lifecycle {Describe(captured)}\n");
                    if(!pass)failedCases++;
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
                GameEvents.Eliminated-=OnDeath;
                CandyMelt.SuppressForProfiling=oldSuppress;
                if(motor && motor.Alive)motor.InputSuspended=oldInputSuspended;
                foreach(var rec in recorders)if(rec.Valid)rec.Dispose();
            }
        }

        internal static IEnumerator RunCombat(CastlePlaySession session,string report,string evidenceDirectory)
        {
            var bot=session.Bots().Bots[0];
            var actor=bot.GetComponent<IModeActor>();
            var avatar=bot.GetComponent<CandyPlayerAvatar>();
            var victim=bot.Motor;
            var striker=session.Survivor();
            float wait=Time.time+15;
            while(session.Modes.Frame.phase!=RoundPhase.Playing || !victim.Grounded || !avatar.Rig)
            {
                if(Time.time>=wait)throw new InvalidOperationException("Combat witness failed to start.");
                yield return null;
            }

            Vector3 feet=victim.StandingBody?victim.transform.position:FindSolidBlock(Services.World,victim.transform.position);
            var pair=FindPunchPair(feet);
            bool oldSuspended=victim.InputSuspended;
            int hits=0,eliminationFrame=-1,hiddenFrame=-1,returnFrame=-1;
            GameObject lethalSource=null;
            int hurtFrame=-1,hurtPlays=0;
            string hurtClip=null;
            var heavyHurt=CandySignatureSounds.Id("suite/body_hurt-heavy");
            var victimAudio=bot.GetComponent<CandyPlayerAudio>();
            if(!victimAudio)throw new InvalidOperationException("Victim audio emitter missing.");
            int victimSoundOwner=victimAudio.GetInstanceID();
            void OnSound(int owner,CandySound sound,AudioClip clip)
            {
                if(owner!=victimSoundOwner || sound!=heavyHurt || !clip)return;
                hurtFrame=Time.frameCount;
                hurtClip=clip.name;
                hurtPlays++;
            }
            var bursts=new List<(int frame,bool victim,bool local,string name)>();
            void OnDamage(GameObject who,float amount){if(who==bot.gameObject && amount>0)hits++;}
            void OnDeath(GameObject who,GameObject source)
            {
                if(who!=bot.gameObject)return;
                eliminationFrame=Time.frameCount;
                lethalSource=source;
            }
            void OnBurst(GameObject who,Vector3 _,Color color,string name,bool local)
                => bursts.Add((Time.frameCount,who==bot.gameObject,local,name));
            GameEvents.Damaged+=OnDamage;
            GameEvents.Eliminated+=OnDeath;
            GameEvents.BodyBurst+=OnBurst;
            try
            {
                victim.InputSuspended=true;
                victim.Place(pair.victim.point+Vector3.up*.06f,Quaternion.identity);
                Vector3 aim=Vector3.ProjectOnPlane(pair.victim.point-pair.striker.point,Vector3.up);
                striker.Place(pair.striker.point+Vector3.up*.06f,Quaternion.LookRotation(aim));
                wait=Time.time+5;
                var beforePieces=ObserveCandyPieces();
                while(!victim.Grounded || !victim.StandingBody ||
                    victim.Sinking || !striker.Grounded || !striker.StandingBody || !BodyRenderReady(avatar) ||
                    beforePieces.inactive<26 || beforePieces.live>0)
                {
                    if(Time.time>=wait)
                        throw new InvalidOperationException($"Supported punch preparation timed out; victimGrounded={victim.Grounded} strikerGrounded={striker.Grounded} renderReady={BodyRenderReady(avatar)} livePieces={beforePieces.live} inactivePieces={beforePieces.inactive}.");
                    yield return null;
                    beforePieces=ObserveCandyPieces();
                }
                var startingBody=victim.StandingBody;
                var initial=FindPlayer(session,actor.ActorId);
                int deathsBefore=initial.deaths, ticketsBefore=session.Modes.Frame.teams[initial.team].tickets;
                Vector3 origin=striker.ViewPose.position;
                Vector3 direction=(victim.transform.position+Vector3.up*.6f-origin).normalized;
                var body=avatar.Rig.bodyRenderer;
                var camera=session.ActiveCamera;
                bool canCapture=camera && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
                Vector3 impactCenter=body.bounds.center;
                Vector3 cameraOffset=Quaternion.Euler(0,90,0)*(origin-impactCenter).normalized*1.35f;
                if(canCapture)CaptureCombatBody(camera,impactCenter,cameraOffset,evidenceDirectory,"before-punch");
                using var writer=new StreamWriter(Path.Combine(evidenceDirectory,"solid-combat-lifecycle.csv")){AutoFlush=true};
                writer.WriteLine("frame,time_s,alive,dying,render_ready,renderer_is_visible,renderer_instance,deaths,tickets,victim_grounded,same_impact_body");
                void Record()
                {
                    var state=FindPlayer(session,actor.ActorId);
                    var renderer=avatar.Rig?avatar.Rig.bodyRenderer:null;
                    writer.WriteLine(FormattableString.Invariant(
                        $"{Time.frameCount},{Time.time:F4},{victim.Alive},{state.dying},{BodyRenderReady(avatar)},{(renderer&&renderer.isVisible)},{(renderer?renderer.GetInstanceID():0)},{state.deaths},{session.Modes.Frame.teams[state.team].tickets},{victim.Grounded},{victim.StandingBody==startingBody}"));
                }
                Record();
                var markerOwner=UnityEngine.Object.FindFirstObjectByType<CandyHitConfirm>();
                var markerRoot=markerOwner?markerOwner.transform.Find("Hit confirmations"):null;
                var markerCanvas=markerRoot?markerRoot.GetComponent<Canvas>():null;
                if(!markerCanvas)throw new InvalidOperationException("Hit marker canvas missing before the first punch.");
                int readyMarkers=markerRoot.childCount;
                var initialMarkers=new HashSet<int>();
                foreach(Transform marker in markerRoot)initialMarkers.Add(marker.GetInstanceID());
                int visibleMarkers=0,peakMarkers=readyMarkers;
                bool reusedHit=false;
                int impactFrame=Time.frameCount;
                CandyAudioEngine.OneShotPlayed+=OnSound;
                bool accepted=session.Modes.RequestPunch(striker.gameObject,origin,direction,4);
                File.AppendAllText(report,$"Punch accepted={accepted} damageEvents={hits} impactFrame={impactFrame} hitBody={startingBody.name} botBodyRenderer={body.name} graphicsDevice={SystemInfo.graphicsDeviceType}\n");
                if(!accepted || hits!=1)
                    throw new InvalidOperationException("The ordinary punch did not cause exactly one damage event on the supported victim.");
                wait=Time.time+10;
                float hiddenAt=-1;
                bool capturedAfterFlash=false;
                var burstPieces=beforePieces;
                while(Time.time<wait)
                {
                    var frame=FindPlayer(session,actor.ActorId);
                    peakMarkers=Math.Max(peakMarkers,markerRoot.childCount);
                    if(markerCanvas.enabled)
                        foreach(Transform marker in markerRoot)
                            if(marker.gameObject.activeInHierarchy && marker.childCount==2 &&
                                marker.GetComponent<CanvasGroup>().alpha>0)
                            {
                                visibleMarkers++;
                                reusedHit |= initialMarkers.Contains(marker.GetInstanceID());
                            }
                    if(eliminationFrame>=0 && !BodyRenderReady(avatar) && hiddenFrame<0)
                    {
                        hiddenFrame=Time.frameCount;
                        hiddenAt=Time.time;
                        if(canCapture)CaptureCombatBody(camera,impactCenter,cameraOffset,evidenceDirectory,"after-elimination");
                    }
                    if(hiddenFrame>=0 && Time.frameCount==hiddenFrame+1)burstPieces=ObserveCandyPieces();
                    if(canCapture && !capturedAfterFlash && hiddenAt>=0 && Time.time-hiddenAt>=.4f && !BodyRenderReady(avatar))
                    {
                        CaptureCombatBody(camera,impactCenter,cameraOffset,evidenceDirectory,"body-absent-after-flash");
                        capturedAfterFlash=true;
                    }
                    if(hiddenFrame>=0 && returnFrame<0 && frame.alive && victim.Alive && !frame.dying && BodyRenderReady(avatar))
                    {
                        returnFrame=Time.frameCount;
                        if(canCapture)CaptureCombatBody(camera,avatar.Rig.bodyRenderer.bounds.center,cameraOffset,evidenceDirectory,"after-respawn");
                    }
                    if(Time.frameCount!=impactFrame)Record();
                    if(returnFrame>=0 && Time.time-hiddenAt>=4.3f)break;
                    yield return null;
                }
                var end=FindPlayer(session,actor.ActorId);
                var retiredPieces=ObserveCandyPieces();
                foreach(var burst in bursts)
                    File.AppendAllText(report,$"BODY BURST frame={burst.frame} victim={burst.victim} local={burst.local} actor={burst.name}\n");
                bool reused=burstPieces.active.IsSubsetOf(beforePieces.inactiveIds);
                bool victimPiecesRetired=burstPieces.active.IsSubsetOf(retiredPieces.inactiveIds);
                bool piecesPass=beforePieces.live==0 &&
                    burstPieces.live==26 && burstPieces.renderable==26 && burstPieces.physical==26 &&
                    bursts.Count(burst=>burst.victim)==1 && reused && victimPiecesRetired;
                File.AppendAllText(report,$"{(piecesPass?"PASS":"FAIL")} candy piece lifecycle live/renderable/physical/inactive "+
                    $"before=({beforePieces.live},{beforePieces.renderable},{beforePieces.physical},{beforePieces.inactive}) "+
                    $"afterImpact=({burstPieces.live},{burstPieces.renderable},{burstPieces.physical},{burstPieces.inactive}) "+
                    $"afterRetirement=({retiredPieces.live},{retiredPieces.renderable},{retiredPieces.physical},{retiredPieces.inactive}) "+
                    $"victimReusedPrewarmedIds={reused} victimPieceIdsRetired={victimPiecesRetired}\n");
                bool pass=lethalSource==striker.gameObject && eliminationFrame>=impactFrame &&
                    hiddenFrame>=eliminationFrame && returnFrame>hiddenFrame && end.deaths==deathsBefore+1 &&
                    session.Modes.Frame.teams[end.team].tickets==ticketsBefore-1;
                File.AppendAllText(report,$"{(pass?"PASS":"FAIL")} solid combat renderer state: impact={impactFrame} elimination={eliminationFrame} hidden={hiddenFrame} visibleAgain={returnFrame} authoritativeSource={lethalSource==striker.gameObject} cameraCapture={canCapture}. Renderer state sampled each frame.\n");
                if(!pass)throw new InvalidOperationException("The accepted punch did not complete the elimination and body renderer lifecycle.");
                bool hurtPass=hurtPlays==1 && hurtFrame>=impactFrame && hurtFrame<returnFrame;
                File.AppendAllText(report,$"{(hurtPass?"PASS":"FAIL")} heavy hurt audio issued to AudioSource: plays={hurtPlays} clip={hurtClip} impact={impactFrame} played={hurtFrame} respawn={returnFrame}\n");
                if(!hurtPass)throw new InvalidOperationException("Expected one heavy hurt sound between the punch and respawn.");
                bool markerPass=readyMarkers==2 && peakMarkers==readyMarkers && reusedHit && !markerCanvas.enabled;
                File.AppendAllText(report,$"{(markerPass?"PASS":"FAIL")} ordinary punch UI prepared={readyMarkers} peak={peakMarkers} visibleObservations={visibleMarkers} prewarmedIdSeen={reusedHit} canvasAfterReturn={markerCanvas.enabled}\n");
                if(!markerPass)throw new InvalidOperationException("The ordinary punch must reuse visible hit strokes and retire them after the flash.");
                if(!piecesPass)throw new InvalidOperationException("The victim's prewarmed physical pieces did not complete their retirement.");
            }
            finally
            {
                CandyAudioEngine.OneShotPlayed-=OnSound;
                GameEvents.Damaged-=OnDamage;
                GameEvents.Eliminated-=OnDeath;
                GameEvents.BodyBurst-=OnBurst;
                if(victim && victim.Alive)victim.InputSuspended=oldSuspended;
            }
        }

        static bool BodyRenderReady(CandyPlayerAvatar avatar)
        {
            var body=avatar && avatar.Rig?avatar.Rig.bodyRenderer:null;
            return body && body.enabled && body.gameObject.activeInHierarchy && !body.forceRenderingOff &&
                body.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }

        static (int live,int renderable,int physical,int inactive,HashSet<int> active,HashSet<int> inactiveIds) ObserveCandyPieces()
        {
            var effects=UnityEngine.Object.FindFirstObjectByType<EliminationEffects>();
            int live=0,renderable=0,physical=0,inactive=0;
            var active=new HashSet<int>();
            var inactiveIds=new HashSet<int>();
            if(effects)
                foreach(Transform child in effects.transform)
                {
                    if(child.name!="Candy piece")continue;
                    int id=child.gameObject.GetInstanceID();
                    if(!child.gameObject.activeInHierarchy)
                    {
                        inactiveIds.Add(id);
                        inactive++;
                        continue;
                    }
                    active.Add(id);
                    live++;
                    if(child.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled && !renderer.forceRenderingOff &&
                        child.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh)
                        renderable++;
                    if(child.TryGetComponent<Rigidbody>(out var body) && !body.isKinematic &&
                        child.TryGetComponent<BoxCollider>(out var shape) && shape.enabled)physical++;
                }
            return (live,renderable,physical,inactive,active,inactiveIds);
        }

        static void CaptureCombatBody(Camera camera,Vector3 center,Vector3 offset,string evidenceDirectory,string label)
        {
            const int width=960,height=540;
            var target=RenderTexture.GetTemporary(width,height,24);
            var previousTarget=camera.targetTexture;
            int previousMask=camera.cullingMask;
            var previousActive=RenderTexture.active;
            var view=camera.transform;
            Vector3 previousPosition=view.position;
            Quaternion previousRotation=view.rotation;
            var image=new Texture2D(width,height,TextureFormat.RGB24,false);
            try
            {
                if(offset.sqrMagnitude<.1f)offset=new Vector3(0,.4f,-1.3f);
                view.SetPositionAndRotation(center+offset,Quaternion.LookRotation(-offset));
                camera.targetTexture=target;
                int ui=LayerMask.NameToLayer("UI");
                if(ui>=0)camera.cullingMask&=~(1<<ui);
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,width,height),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(evidenceDirectory,label+".png"),image.EncodeToPNG());
            }
            finally
            {
                view.SetPositionAndRotation(previousPosition,previousRotation);
                camera.targetTexture=previousTarget;
                camera.cullingMask=previousMask;
                RenderTexture.active=previousActive;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
            }
        }

        static (RaycastHit victim,RaycastHit striker) FindPunchPair(Vector3 origin)
        {
            int mask=(1<<Layers.Block)|(1<<Layers.Surface)|1;
            if(Physics.Raycast(origin+Vector3.up*.4f,Vector3.down,out var victim,1,mask) &&
                victim.normal.y>=.85f)
            {
                for(int direction=0;direction<8;direction++)
                {
                    float angle=direction*Mathf.PI/4;
                    Vector3 offset=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*.6f;
                    if(Physics.Raycast(victim.point+offset+Vector3.up*.35f,Vector3.down,out var striker,.7f,mask) &&
                        striker.normal.y>=.85f && Mathf.Abs(striker.point.y-victim.point.y)<.15f &&
                        !Physics.CheckCapsule(striker.point+Vector3.up*.2f,striker.point+Vector3.up*.9f,.15f,mask))
                        return (victim,striker);
                }
            }
            throw new InvalidOperationException("No clear adjacent solid stance for the ordinary punch.");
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

        static MatchPlayerFrame FindPlayer(CastlePlaySession session,string id)
        {
            foreach(var player in session.Modes.Frame.players)if(player.id==id)return player;
            throw new InvalidOperationException("Tracked bot disappeared from the score frame.");
        }

        static Vector3 FindSolidBlock(IWorldQuery world,Vector3 origin)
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
