using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeadlyJenga.CandyAudio;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastleBots;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using DeadlyJenga.Presentation;
using static DeadlyJenga.DevTools.NpcDeathFrameGameplay;
using UnityEngine;

namespace DeadlyJenga.DevTools.Editor
{
    internal static class NpcDeathFrameChecks
    {
        internal static IEnumerator Run(CastlePlaySession session,string report,string evidenceDirectory,bool traceAllocation=false,bool sandDeathCpu=false) =>
            NpcDeathFrameGameplay.Run(session,report,evidenceDirectory,traceAllocation,sandDeathCpu,
                (name,label,cpu)=>new NpcAllocationTrace(name,label,cpu));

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
            bool menuBeforePunch=false;
            bool sampledMenu=false;
            int hits=0,eliminationFrame=-1,hiddenFrame=-1,returnFrame=-1;
            GameObject lethalSource=null;
            int hurtFrame=-1,hurtPlays=0;
            string hurtClip=null;
            var heavyHurt=CandySignatureSounds.Id("suite/body_hurt-heavy");
            int victimSoundOwner=0;
            void OnSound(int owner,CandySound sound,AudioClip clip)
            {
                if(owner!=victimSoundOwner || sound!=heavyHurt || !clip)return;
                hurtFrame=Time.frameCount;
                hurtClip=clip.name;
                hurtPlays++;
            }
            Coroutine pendingPunch=null;
            Canvas.WillRenderCanvases observeMarkers=null;
            var confirmations=new List<(MatchSoundCue cue,Vector3 viewport,int frame)>();
            void OnConfirm(MatchSoundCue cue,Vector3 point)
            {
                if(cue is MatchSoundCue.HitConfirm or MatchSoundCue.KillConfirm)
                    confirmations.Add((cue,session.ActiveCamera.WorldToViewportPoint(point),Time.frameCount));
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
                    beforePieces.inactive<26 || beforePieces.live>0 || !bot.TryGetComponent<CandyPlayerAudio>(out _))
                {
                    if(Time.time>=wait)
                        throw new InvalidOperationException($"Supported punch preparation timed out; victimGrounded={victim.Grounded} strikerGrounded={striker.Grounded} renderReady={BodyRenderReady(avatar)} victimAudio={bot.TryGetComponent<CandyPlayerAudio>(out _)} livePieces={beforePieces.live} inactivePieces={beforePieces.inactive}.");
                    yield return null;
                    beforePieces=ObserveCandyPieces();
                }
                victimSoundOwner=bot.GetComponent<CandyPlayerAudio>().GetInstanceID();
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
                var markerOwner=session.GetComponent<CandyHitConfirm>();
                var markerRoot=markerOwner?markerOwner.transform.Find("Hit confirmations"):null;
                var markerCanvas=markerRoot?markerRoot.GetComponent<Canvas>():null;
                if(!markerCanvas)throw new InvalidOperationException("Hit marker canvas missing before the first punch.");
                int readyMarkers=markerRoot.childCount;
                var initialMarkers=new HashSet<int>();
                foreach(Transform marker in markerRoot)initialMarkers.Add(marker.GetInstanceID());
                int visibleMarkers=0,peakMarkers=readyMarkers;
                bool reusedHit=false;
                int impactFrame=-1;
                bool accepted=false;
                Exception punchError=null;
                var markerFrames=new List<string>(8);
                int lastMarkerFrame=-1;
                IEnumerator PunchOnPlayerFrame()
                {
                    yield return null;
                    menuBeforePunch=session.MenuOpen;
                    sampledMenu=true;
                    session.SetMenu(false);
                    impactFrame=Time.frameCount;
                    try {accepted=session.Modes.RequestPunch(striker.gameObject,origin,direction,4);}
                    catch(Exception error){punchError=error;}
                }
                void ObserveMarkers()
                {
                    peakMarkers=Math.Max(peakMarkers,markerRoot.childCount);
                    if(confirmations.Count>0 && lastMarkerFrame!=Time.frameCount && markerFrames.Count<8)
                    {
                        lastMarkerFrame=Time.frameCount;
                        var eye=session.ActiveCamera;
                        var first=markerRoot.GetChild(0);
                        markerFrames.Add($"frame={Time.frameCount} unscaled={Time.unscaledTime:F3} menu={session.MenuOpen} cameraEnabled={eye&&eye.isActiveAndEnabled} ownerEnabled={markerOwner.isActiveAndEnabled} canvasEnabled={markerCanvas.enabled} firstActive={first.gameObject.activeInHierarchy} firstAlpha={first.GetComponent<CanvasGroup>().alpha:F3}");
                    }
                    if(!markerCanvas.enabled)return;
                    foreach(Transform marker in markerRoot)
                        if(marker.gameObject.activeInHierarchy && marker.childCount==2 &&
                            marker.GetComponent<CanvasGroup>().alpha>0)
                        {
                            visibleMarkers++;
                            reusedHit |= initialMarkers.Contains(marker.GetInstanceID());
                        }
                }
                observeMarkers=ObserveMarkers;
                Canvas.willRenderCanvases+=observeMarkers;
                CandyAudioEngine.OneShotPlayed+=OnSound;
                GameEvents.MatchSound+=OnConfirm;
                pendingPunch=striker.StartCoroutine(PunchOnPlayerFrame());
                while(impactFrame<0)yield return null;
                pendingPunch=null;
                if(punchError!=null)throw new InvalidOperationException("Player-frame punch failed.",punchError);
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
                    ObserveMarkers();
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
                foreach(var cue in confirmations)
                    File.AppendAllText(report,$"Confirmation {cue.cue} frame={cue.frame} screenViewport={cue.viewport:F3}\n");
                foreach(var sample in markerFrames)File.AppendAllText(report,"Marker "+sample+"\n");
                bool markerPass=readyMarkers==2 && peakMarkers==readyMarkers && reusedHit && !markerCanvas.enabled;
                File.AppendAllText(report,$"{(markerPass?"PASS":"FAIL")} ordinary punch UI prepared={readyMarkers} peak={peakMarkers} visibleObservations={visibleMarkers} prewarmedIdSeen={reusedHit} canvasAfterReturn={markerCanvas.enabled}\n");
                if(!markerPass)throw new InvalidOperationException("The ordinary punch must reuse visible hit strokes and retire them after the flash.");
                if(!piecesPass)throw new InvalidOperationException("The victim's prewarmed physical pieces did not complete their retirement.");
            }
            finally
            {
                if(pendingPunch!=null && striker)striker.StopCoroutine(pendingPunch);
                if(observeMarkers!=null)Canvas.willRenderCanvases-=observeMarkers;
                GameEvents.MatchSound-=OnConfirm;
                CandyAudioEngine.OneShotPlayed-=OnSound;
                GameEvents.Damaged-=OnDamage;
                GameEvents.Eliminated-=OnDeath;
                GameEvents.BodyBurst-=OnBurst;
                if(victim && victim.Alive)victim.InputSuspended=oldSuspended;
                if(sampledMenu && session)session.SetMenu(menuBeforePunch);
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

    }
}
