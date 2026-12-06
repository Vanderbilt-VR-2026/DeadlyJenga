using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using SimRig = DeadlyJenga.DevTools.Editor.TrailerStudio.StudioAcceptance.XrDevices;

namespace DeadlyJenga.DevTools.Editor
{
    public static partial class MarinaBlenderArtCapture
    {
        const string Seen = "DeadlyJenga.MovementTutorialSeen.VR";
        const string Mode = "DeadlyJenga.PreferredControlMode";
        static readonly FieldInfo GripDriver = typeof(CastleSurvivor).GetField("drivingGrip", BindingFlags.Instance | BindingFlags.NonPublic);
        public static void RunXrTour() => StartCapture(false,xrTour:true);
        public static void RunXrPanel() => StartCapture(false,xrTour:true,xrPanel:true);

        static void TourPreferences(bool prepare)
        {
            foreach(var key in new[]{Seen,Mode})
            {
                if(prepare) SessionState.SetInt(Key+key,PlayerPrefs.GetInt(key,-1));
                int value=prepare ? (key==Seen ? 1 : DeadlyJenga.Presentation.XRSimulationManager.VRHeadset) : SessionState.GetInt(Key+key,-1);
                if(value<0) PlayerPrefs.DeleteKey(key); else PlayerPrefs.SetInt(key,value);
            }
            if(!prepare) PlayerPrefs.Save();
        }

        static void SetSimGrip(bool left,bool held)
        {
            if(left) SimRig.leftGrip=held;
            else SimRig.rightGrip=held;
        }

        static int ActiveGrip(CastleSurvivor motor) => (int)GripDriver.GetValue(motor);

        static bool NextGripIsLeft(CastleSurvivor motor,int stroke) => ActiveGrip(motor) switch
        {
            0 => false,
            1 => true,
            _ => stroke%2==0
        };

        static void PosePalm(CandyTrackingSource tracking,bool left,Vector3 world)
        {
            Vector3 offset=tracking.style ? tracking.style.controllerPalmOffset : Vector3.zero;
            var pose=new Pose(tracking.trackingOrigin.InverseTransformPoint(world)-offset,Quaternion.identity);
            if(left) SimRig.left=pose;
            else SimRig.right=pose;
        }

        static Vector3 CratePalm(Transform crate,Vector3 feet)
        {
            Vector3 palm=crate.InverseTransformPoint(feet+Vector3.up*.9f);
            bool faceX=Mathf.Abs(palm.x)>Mathf.Abs(palm.z);
            palm.x=faceX ? Mathf.Sign(palm.x)*.5f : Mathf.Clamp(palm.x,-.49f,.49f);
            palm.z=faceX ? Mathf.Clamp(palm.z,-.49f,.49f) : Mathf.Sign(palm.z)*.5f;
            palm.y=Mathf.Clamp(palm.y,-.49f,.49f);
            return crate.TransformPoint(palm);
        }

        static IEnumerator GripPull(CastleSurvivor motor,CandyTrackingSource tracking,bool left,Vector3 palm,Vector3 displacement)
        {
            PosePalm(tracking,left,palm);
            yield return null;
            SetSimGrip(left,true);
            int side=left ? 0 : 1;
            for(int frame=0;frame<4 && ActiveGrip(motor)!=side;frame++) yield return null;
            if(ActiveGrip(motor)!=side)
            {
                SetSimGrip(left,false);
                yield return null;
                yield break;
            }
            SetSimGrip(!left,false);
            PosePalm(tracking,left,palm-Vector3.ClampMagnitude(displacement,.38f*motor.playerScale));
            yield return null;
            yield return null;
        }

        static Vector3[] BurnoutRoute(Transform crate,Vector3 feet,float margin)
        {
            float x=crate.lossyScale.x*.5f;
            float z=crate.lossyScale.z*.5f;
            float diagonal=margin*.707107f;
            var offsets=new Vector2[] {
                new Vector2(x,-z-margin),new Vector2(x+diagonal,-z-diagonal),new Vector2(x+margin,-z),
                new Vector2(x+margin,z),new Vector2(x+diagonal,z+diagonal),new Vector2(x,z+margin),
                new Vector2(-x,z+margin),new Vector2(-x-diagonal,z+diagonal),new Vector2(-x-margin,z),
                new Vector2(-x-margin,-z),new Vector2(-x-diagonal,-z-diagonal),new Vector2(-x,-z-margin),
                new Vector2(.4f,-z-margin)
            };
            Vector3 center=new Vector3(crate.position.x,feet.y,crate.position.z);
            return offsets.Select(point=>center+crate.right*point.x+crate.forward*point.y).ToArray();
        }

        // How many times MovementTutorial asked for each CandyTutorialSounds cue (Start, StepComplete, SkipHold, Complete).
        static int TutorialSounds(int cue)=>((int[])typeof(MovementTutorial).GetField("TutorialSoundCalls",
            System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).GetValue(null))[cue];
        static void CaptureEye(Camera view, Canvas card, string name, bool extra = false)
        {
            Canvas.ForceUpdateCanvases();
            if(card)
            {
                var panel=(RectTransform)card.transform.GetChild(0);
                Log($"Panel {name} viewport {view.WorldToViewportPoint(panel.position):F4} local {panel.localPosition:F3} scale {panel.lossyScale:F6} alpha {card.GetComponent<CanvasGroup>().alpha} active {card.gameObject.activeInHierarchy} mask {view.cullingMask}");
            }
            if(card)
            {
                // A second view magnifies the actual live widgets for reading in the review clip.
                // The player camera capture below retains the original XR size and transform.
                var go=new GameObject("Tour detail copy",typeof(RectTransform),typeof(Canvas));
                var detail=go.GetComponent<Canvas>();
                detail.overrideSorting=true;
                detail.sortingOrder=card.sortingOrder;
                var rect=(RectTransform)UnityEngine.Object.Instantiate(card.transform.GetChild(0),go.transform,false);
                rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
                rect.anchoredPosition=Vector2.zero;
                rect.localScale=Vector3.one*1.75f;
                card.enabled=false;
                try { Capture(view.transform.position,view.transform.position+view.transform.forward,view.fieldOfView,
                    "xr-detail-"+name+".png",1920,1080,detail); }
                finally { card.enabled=true; }
                go.SetActive(false);
                UnityEngine.Object.Destroy(go);
            }
            var rt=RenderTexture.GetTemporary(1920,1080,24);
            var oldTarget=view.targetTexture;
            var oldActive=RenderTexture.active;
            var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            try
            {
                view.targetTexture=rt;
                Canvas.ForceUpdateCanvases();
                view.Render();
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                tex.Apply();
                string file="xr-tour-"+name+".png";
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(Output,file),tex.EncodeToPNG());
                if (extra) Log("CAPTURE FILE "+System.IO.Path.GetFullPath(System.IO.Path.Combine(Output,file)));
                else
                {
                    SessionState.SetInt(Key+"Shots",SessionState.GetInt(Key+"Shots",0)+1);
                    Log("CAPTURE "+file);
                }
            }
            finally
            {
                view.targetTexture=oldTarget;
                RenderTexture.active=oldActive;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        // Q91: checks the prompt as the headset would draw it, after every LateUpdate has run
        // (coroutines run before LateUpdate, which is how the old tour missed the panel being moved away).
        static IEnumerator LiveCard(XrTourLateProbe probe, Camera view, Func<Canvas> card, string name)
        {
            bool done=false;
            probe.Pending=()=>
            {
                done=true;
                var c=card();
                Check(c && c.enabled && c.gameObject.activeInHierarchy && c.renderMode==RenderMode.WorldSpace,$"Live {name}: prompt canvas is on and floats in the world");
                if(!c) return;
                var panel=(RectTransform)c.transform.GetChild(0);
                var corners=new Vector3[4];
                panel.GetWorldCorners(corners);
                var center=(corners[0]+corners[2])*.5f;
                var vp=view.WorldToViewportPoint(center);
                float distance=Vector3.Distance(view.transform.position,center);
                float above=center.y-view.transform.position.y;
                var corner=corners.Select(view.WorldToViewportPoint).ToArray();
                var texts=c.GetComponentsInChildren<Text>().Where(t=>t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text)).ToArray();
                var group=c.GetComponent<CanvasGroup>();
                var graphics=c.GetComponentsInChildren<Graphic>();
                bool onTop=graphics.Length>0 && graphics.All(g=>g.material && g.material!=g.defaultMaterial && g.material.shader.name=="UI/Default" &&
                    g.material.GetInt("unity_GUIZTestMode")==(int)UnityEngine.Rendering.CompareFunction.Always);
                Log($"Live {name}: viewport {vp:F3} distance {distance:F2} m, {above:F2} m above the eyes, corners x {corner.Min(p=>p.x):F2}-{corner.Max(p=>p.x):F2} y {corner.Min(p=>p.y):F2}-{corner.Max(p=>p.y):F2}, alpha {(group?group.alpha:1):F2}, {texts.Length} texts, first '{texts.FirstOrDefault()?.text}'");
                Check(vp.z>0 && distance<=3 && vp.x is > .05f and < .95f && vp.y is > .05f and < .95f,
                    $"Live {name}: prompt is in front of the XR camera ({distance:F2} m, viewport {vp.x:F2},{vp.y:F2})");
                Check(above is > .04f and < .34f && corner.All(point =>
                        point.z > 0 && point.x is > 0 and < 1 && point.y is > 0 and < 1),
                    $"Live {name}: the complete prompt fits above eye level (center {above:F2} m)");
                Check((!group || group.alpha>.5f) && texts.Length>0 && (view.cullingMask & (1<<c.gameObject.layer))!=0,$"Live {name}: prompt is visible with text ({texts.Length} lines)");
                Check(onTop,$"Live {name}: prompt draws on top with the Android-safe UI/Default shader");
                var rt=RenderTexture.GetTemporary(1920,1080,24);
                var oldTarget=view.targetTexture;
                var oldActive=RenderTexture.active;
                var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
                try
                {
                    view.targetTexture=rt;
                    view.Render();
                    RenderTexture.active=rt;
                    tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
                    tex.Apply();
                    string file="xr-live-"+name+".png";
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(Output,file),tex.EncodeToPNG());
                    // Not a tour "CAPTURE" line: these extra views do not count toward the expected shots.
                    Log("LIVE VIEW "+file);
                }
                finally
                {
                    view.targetTexture=oldTarget;
                    RenderTexture.active=oldActive;
                    RenderTexture.ReleaseTemporary(rt);
                    UnityEngine.Object.Destroy(tex);
                }
            };
            for(int frame=0;frame<10 && !done;frame++) yield return null;
            probe.Pending=null;
            Check(done,$"Live {name}: late probe ran");
        }

        static IEnumerator XrTour()
        {
            string climbKey = CastleSurvivor.ArClimbPreference;
            bool hadClimbPreference = PlayerPrefs.HasKey(climbKey);
            int savedClimbMode = PlayerPrefs.GetInt(climbKey);
            var savedHead=SimRig.head;
            var savedLeft=SimRig.left;
            var savedRight=SimRig.right;
            SimRig.head=new Pose(new Vector3(0,1.45f,0),Quaternion.identity);
            SimRig.Start();
            var probe=new GameObject("XR tour late probe").AddComponent<XrTourLateProbe>();
            try
            {
                float deadline=Time.realtimeSinceStartup+90;
                while(Services.Session?.ActiveCamera==null && Time.realtimeSinceStartup<deadline) yield return null;
                var lobby=UnityEngine.Object.FindFirstObjectByType<IslandLobby>();
                if(!lobby || !lobby.IsVR) throw new InvalidOperationException("XR lobby unavailable");
                // The desktop simulator would otherwise contribute a second, stationary controller per hand.
                var keyboardRig=DeadlyJenga.Presentation.PcSimulatedVR.Instance;
                if(keyboardRig) keyboardRig.enabled=false;
                lobby.SetMenu(false);
                lobby.SetExperience(GameExperience.Game);
                ((CastleSurvivor)lobby.Player).SetUseArClimb(true);
                var view=lobby.ActiveCamera;
                void Frame(string name) => CaptureEye(view, Card(), name);
                IEnumerator Live(string name) => LiveCard(probe, view, Card, name);
                // Q12: the tutorial panel floats in the world (child of the lobby), not on the camera.
                Canvas Card() => lobby.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="Movement tutorial" && c.enabled);
                Frame("00-arrival");
                bool Showing(string title) => Card() && Card().GetComponentsInChildren<Text>().Any(t=>t.text==title);
                while(!Showing("Try the crate course?") && Time.realtimeSinceStartup<deadline) yield return null;
                if(!Showing("Try the crate course?")) throw new InvalidOperationException("Missing Play opt-in for a returning player");
                Check(lobby.Experience == GameExperience.Game && PlayerPrefs.GetInt(Seen) == 1,
                    "Play offers the tutorial even after a previous completion");
                yield return Wait(.26f);
                Log($"Invitation mode: lobby XR {lobby.IsVR}, session XR {Services.Session.IsVR}, control preference {PlayerPrefs.GetInt(Mode)}; canvas {Card()?.renderMode}.");
                if(!lobby.IsVR || !Services.Session.IsVR || !Card() || Card().renderMode != RenderMode.WorldSpace)
                    throw new InvalidOperationException("The invitation did not settle in the expected XR player and render mode");
                Frame("00-invitation");
                yield return Live("00-invitation");
                yield return null;
                SimRig.rightTrigger=true; yield return Wait(1); SimRig.rightTrigger=false; yield return Wait(.12f);
                Check(PlayerPrefs.GetInt(Seen)==1,"Holding skip declines before any course step");
                Check(TutorialSounds(2)>=1,"Holding skip plays the tutorial skip-hold sweep");
                Check(!Showing("Try the crate course?"), "Declining does not immediately prompt again");
                MovementTutorial.Replay();
                deadline=Time.realtimeSinceStartup+1;
                while(!Showing("Try the crate course?") && Time.realtimeSinceStartup<deadline) yield return null;
                Check(Showing("Try the crate course?"), "Explicit replay opens the invitation within one second");
                yield return null;
                SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                Check(Showing("Begin Tutorial?") && !Showing("Move"),"First trigger requests start confirmation");
                SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                Check(Showing("Move"),"Second trigger accepts optional course");
                Check(TutorialSounds(0)>=1,"Accepting the course plays the tutorial start cue");
                var handed=Services.Session.Player.gameObject.GetComponent<IBlasterControls>();
                var originalLeft=handed.LeftHanded;
                try
                {
                    handed.SetLeftHanded(!originalLeft); yield return null; yield return null;
                    var device=Card().GetComponentsInChildren<RawImage>().Single(r=>r.name=="Input device");
                    Check(device.texture.name==(originalLeft?"Quest-left":"Quest-right") && Showing("Move"),"Movement controller flips live with handedness");
                }
                finally { handed.SetLeftHanded(originalLeft); }
                yield return null;
                var motor=(CastleSurvivor)Services.Session.Player;
                var layout=(IXrControllerLayout)motor;
                var dominant=SimRig.ControllerDevice(originalLeft);
                UnityEngine.InputSystem.InputSystem.DisableDevice(dominant);
                try
                {
                    yield return Wait(.2f);
                    Check(!layout.UsesController(originalLeft) && layout.UsesController(!originalLeft) &&
                        Showing("Move") && !Showing("Look"),"Single-controller swap retains step and hides Look");
                }
                finally { UnityEngine.InputSystem.InputSystem.EnableDevice(dominant); }
                yield return Wait(.2f);
                Check(layout.UsesController(originalLeft) && layout.UsesController(!originalLeft),"Both controller owners reacquired");
                Frame("01-waypoint");
                yield return Live("01-waypoint");
                var firstTrail = GameObject.Find("Local course ribbons")?.GetComponent<MeshFilter>();
                Check(firstTrail && firstTrail.sharedMesh && firstTrail.sharedMesh.vertexCount > 0,
                    "Authored Marina arrival shows grounded first-gem breadcrumbs");
                // Q12: a lazily head-following hologram, and an edge arrow when the pin is out of view.
                {
                    var card=Card().transform;
                    Check(!card.IsChildOf(view.transform),"Tutorial panel floats in the world instead of being bolted to the head");
                    float Lag()=>Vector3.Angle(Vector3.ProjectOnPlane(view.transform.forward,Vector3.up),Vector3.ProjectOnPlane(card.forward,Vector3.up));
                    Check(Lag()<15,"Tutorial panel starts in front of the player");
                    float aboveEye = card.position.y - view.transform.position.y;
                    Check(aboveEye >= .16f && aboveEye <= .30f,
                        $"VR tutorial follows above eye level at {aboveEye:F2} m");
                    var arrow=card.Find("Pin direction arrow");
                    // A small glance stays inside the follow dead zone, so the panel drifts only slowly.
                    SimRig.head.rotation=Quaternion.Euler(0,14,0); yield return Wait(.3f);
                    float turnStep=Time.unscaledDeltaTime;
                    float lagAfterTurn=Lag();
                    SimRig.head.rotation=Quaternion.Euler(0,150,0); yield return null; yield return null;
                    var pinMarker=GameObject.Find("Course waypoint");
                    var pinView=view.WorldToViewportPoint(pinMarker.transform.position);
                    arrow=card.Find("Pin direction arrow");
                    bool offscreen=pinView.z<0 || pinView.x<.08f || pinView.x>.92f || pinView.y<.08f || pinView.y>.92f;
                    Check(offscreen && arrow && arrow.gameObject.activeSelf,"Edge arrow appears when the course pin is out of view");
                    Log($"Panel lag {lagAfterTurn:0} degrees 0.3 s after a 14 degree glance (frame {turnStep:0.000} s)");
                    Check(lagAfterTurn>4,"Panel drifts lazily after a small glance instead of staying rigidly on the view");
                    Frame("01b-edge-arrow");
                    yield return Wait(1.6f);
                    Check(Lag()<25,"Panel catches up and floats back in front after the turn");
                    // Checked once the panel has caught up: the edge arrow is still showing the way.
                    yield return Live("01b-edge-arrow");
                    SimRig.head.rotation=Quaternion.identity; yield return Wait(1.6f);
                    Check(Lag()<25,"Panel returns in front after turning back");
                }
                if (SessionState.GetBool(Key+"XrPanel",false)) yield break;
                SimRig.rightTrigger=true; yield return null; SimRig.rightTrigger=false; yield return null;
                Check(Showing("Move"),"Trigger taps cannot advance the course");
                var entrance=GameObject.Find("Marina course entrance").transform;
                string[] titles={"Jump","Vault","Climb"};
                var targets=new[]{"Tutorial Red - Jump","Tutorial Green - Vault","Tutorial Purple - Climb"}
                    .Select(n=>entrance.parent.Find(n)).ToArray();
                var direction=Vector3.ProjectOnPlane(entrance.position-motor.FootPosition,Vector3.up);
                motor.transform.rotation=Quaternion.LookRotation(direction);
                // Supply deterministic movement to the local motor between actual tutorial Update frames.
                void Drive(Vector2 move,bool primary)
                {
                    SimRig.leftStick=originalLeft?Vector2.zero:move; SimRig.rightStick=originalLeft?move:Vector2.zero;
                    SimRig.leftPrimary=originalLeft && primary; SimRig.rightPrimary=!originalLeft && primary;
                }
                try
                {
                    // A pooled editor has no foreground window. Model the same focus gain as a headset resuming.
                    if(!motor.HasInputFocus) motor.SendMessage("OnApplicationFocus",true,SendMessageOptions.RequireReceiver);
                    yield return Wait(.25f);
                    Check(motor.HasInputFocus,"Local XR player has input focus before traversal");
                    motor.InputSuspended=false;
                    float started=Time.realtimeSinceStartup;
                    bool clicked=false;
                    bool sawGemReward=false;
                    int beforeFirstGem = TutorialSounds(1);
                    for(int i=0;Time.realtimeSinceStartup-started<25 && !Showing("Jump");i++)
                    {
                        bool near=Vector3.ProjectOnPlane(motor.FootPosition-entrance.position,Vector3.up).magnitude<.65f;
                        if(i==8) SimRig.head.rotation=Quaternion.Euler(0,19,0);
                        if(i==14) SimRig.head.rotation=Quaternion.identity;
                        bool click=!clicked && motor.Grounded && Time.realtimeSinceStartup-started>2.5f;
                        SimRig.leftStickClick=!originalLeft && click; SimRig.rightStickClick=originalLeft && click;
                        clicked|=click;
                        var heading=Vector3.ProjectOnPlane(entrance.position-motor.FootPosition,Vector3.up).normalized;
                        var forward=motor.MovementForward;
                        if(i==6 || i==25 || i==80)
                        {
                            var controller=DeadlyJenga.CandyPlayers.HybridXRInput.MovementController(originalLeft);
                            var axis=DeadlyJenga.CandyPlayers.HybridXRInput.Stick(controller);
                            bool blocked=Physics.SphereCast(motor.FootPosition+Vector3.up*.5f,.18f,heading,out var hit,2,~(1<<motor.gameObject.layer),QueryTriggerInteraction.Ignore);
                            object State(string n)=>typeof(CastleSurvivor).GetField(n,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)?.GetValue(motor);
                            var volume=motor.Capsule.bounds;
                            var solid=Physics.OverlapCapsule(volume.center-Vector3.up*(volume.extents.y-.25f),volume.center+Vector3.up*(volume.extents.y-.25f),.24f,~(1<<motor.gameObject.layer),QueryTriggerInteraction.Ignore);
                            Log($"Motor calibration {State("trackingRebase")}, mode {motor.IsVR}, speed {motor.vrWalkSpeed}, multiplier {motor.EffectiveWalkSpeed}, left handed {motor.GetComponent<IBlasterControls>()?.LeftHanded}, velocity {motor.Capsule.velocity}, flags {motor.Capsule.collisionFlags}, blockers {string.Join(", ",solid.Select(c=>c.name))}");
                            Log($"Approach frame {i}: stick {axis}, owner {controller}, feet {motor.FootPosition}, head {view.transform.localPosition}, forward {forward}, grounded {motor.Grounded}, active {motor.isActiveAndEnabled}, driven {motor.externallyDriven}, contact {(blocked?hit.collider.name:"clear")}, status {motor.ActionStatus}, dt {Time.deltaTime}");
                        }
                        var right=Vector3.Cross(Vector3.up,forward);
                        Drive(near?Vector2.zero:new Vector2(Vector3.Dot(heading,right),Vector3.Dot(heading,forward))*(clicked?1f:.5f),false);
                        var burst = GameObject.Find("Local gem collection")?.GetComponent<MeshFilter>();
                        if (!sawGemReward && burst && burst.sharedMesh && burst.sharedMesh.vertexCount > 0
                            && Showing("GEM 1 COLLECTED"))
                        {
                            sawGemReward = true;
                            yield return Live("01b-gem-collected");
                        }
                        yield return null;
                    }
                    if(!Showing("Jump")) throw new InvalidOperationException($"Course entrance incomplete. Feet {motor.FootPosition}, pin {entrance.position}, focused {motor.HasInputFocus}, suspended {motor.InputSuspended}, panel {string.Join(" / ",Card().GetComponentsInChildren<Text>().Select(t=>t.text))}");
                    Check(sawGemReward && TutorialSounds(1) == beforeFirstGem + 1,
                        "Motor reached first gem with a rendered reward and one completion cue");
                    for(int step=0;step<3;step++)
                    {
                        if(step==0)
                        {
                            SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                            Check(Showing("Go Back?") && Showing("Jump"),"First back tap preserves the current step");
                            SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                            Check(!Showing("Jump"),"Second back tap returns to the course entrance step");
                            float rejoinDeadline = Time.realtimeSinceStartup + 8;
                            while (!Showing("Jump") && Time.realtimeSinceStartup < rejoinDeadline)
                            {
                                var offset = Vector3.ProjectOnPlane(entrance.position - motor.FootPosition, Vector3.up);
                                var heading = offset.normalized;
                                var forward = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up).normalized;
                                var right = Vector3.Cross(Vector3.up, forward);
                                Drive(offset.magnitude <= .8f ? Vector2.zero :
                                    new Vector2(Vector3.Dot(heading, right), Vector3.Dot(heading, forward)) * .45f, false);
                                yield return null;
                            }
                            Drive(Vector2.zero, false);
                        }
                        if(!Showing(titles[step])) throw new InvalidOperationException("Did not reach "+titles[step]+" prompt. Feet "+motor.FootPosition);
                        if (step == 2)
                        {
                            motor.SetUseArClimb(false);
                            yield return null;
                            yield return null;
                            Check((Showing("Hold A") || Showing("Hold X") || Showing("A") || Showing("X")) && !Showing("Grip + pull"), "Climb switches live to Simple Jump");
                            motor.SetUseArClimb(true);
                            yield return null;
                            yield return null;
                            Check(Showing("Grip + pull"), "Climb switches live back to the tracked grip instruction");
                        }
                        var clip=Card().GetComponentsInChildren<RawImage>().Single(r=>r.name=="Player and training crate");
                        Check(clip.uvRect.width==.125f && clip.uvRect.height==.125f,titles[step]+" first visible frame uses one atlas cell");
                        Frame("0"+(step+2)+"-"+titles[step]);
                        yield return Live("0"+(step+2)+"-"+titles[step]);
                        var goal=targets[step];
                        var pin=GameObject.Find("Course waypoint");
                        var top=goal.TransformPoint(Vector3.up*.5f);
                        Check(pin && pin.GetComponent<MeshFilter>() && Mathf.Abs(pin.transform.position.y-top.y)<.25f &&
                            Vector3.ProjectOnPlane(pin.transform.position-top,Vector3.up).sqrMagnitude<.001f,
                            "Local 3D pin marks the "+titles[step]+" crate");
                        Vector3 toward=Vector3.ProjectOnPlane(goal.position-motor.FootPosition,Vector3.up).normalized;
                        motor.transform.rotation=Quaternion.LookRotation(toward);
                        if(step==2)
                        {
                            var tracker=motor.GetComponent<CandyTrackingSource>();
                            Check(tracker&&tracker.trackingOrigin,"Tracked-grip lesson has a live tracking origin");
                            Vector3 firstPalm=CratePalm(goal,motor.FootPosition);
                            Vector3 face=goal.InverseTransformPoint(firstPalm);
                            bool faceX=Mathf.Abs(face.x)>.495f;
                            Vector3 outward=faceX ? goal.right*Mathf.Sign(face.x) : goal.forward*Mathf.Sign(face.z);
                            Vector3 shoulder=firstPalm+outward*(motor.Capsule.radius+.085f);
                            bool reachedFace=false;
                            int pulls=0;
                            float approachUntil=Time.realtimeSinceStartup+12;
                            float climbUntil=0;
                            while(Showing(titles[step])&&(reachedFace
                                ? pulls<90&&Time.realtimeSinceStartup<climbUntil
                                : Time.realtimeSinceStartup<approachUntil))
                            {
                                Vector3 feet=motor.FootPosition;
                                Vector3 approach=Vector3.ProjectOnPlane(shoulder-feet,Vector3.up);
                                if(!reachedFace && approach.magnitude>.11f)
                                {
                                    Vector3 forward=Vector3.ProjectOnPlane(motor.ViewCamera.transform.forward,Vector3.up).normalized;
                                    Vector3 right=Vector3.Cross(Vector3.up,forward);
                                    Drive(Vector2.ClampMagnitude(new Vector2(Vector3.Dot(approach,right),Vector3.Dot(approach,forward))*3f,1),false);
                                    yield return null;
                                    continue;
                                }
                                if(!reachedFace)
                                {
                                    reachedFace=true;
                                    climbUntil=Time.realtimeSinceStartup+24;
                                }
                                Drive(Vector2.zero,false);
                                float y=Mathf.Clamp(goal.InverseTransformPoint(feet+Vector3.up*.9f).y,-.49f,.49f);
                                Vector3 palm=goal.TransformPoint(new Vector3(face.x,y,face.z))+outward*.015f;
                                bool left=NextGripIsLeft(motor,pulls);
                                yield return GripPull(motor,tracker,left,palm,Vector3.up*.32f);
                                if(pulls++<3)
                                {
                                    var observed=tracker.WorldHand(left);
                                    Log($"Tracked climb stroke {pulls}: scale {motor.playerScale:F3} driver {ActiveGrip(motor)} input {HybridXRInput.GripHeld(left)} tracked {observed.tracked} palm {observed.position} target {palm} feet {motor.FootPosition} motor {motor.ActionStatus}.");
                                }
                            }
                            SetSimGrip(true,false);
                            SetSimGrip(false,false);
                            Log($"Tracked climb reached face {reachedFace}; handoffs {pulls}.");
                            Check(!Showing(titles[step]),"Climb completed through tracked grips at "+motor.FootPosition);
                            yield return Wait(.82f);
                            continue;
                        }
                        float airborne=0;
                        bool jumped=false, secondPress=false;
                        for(int i=0;i<550 && Showing(titles[step]);i++)
                        {
                            var local=goal.InverseTransformPoint(motor.FootPosition);
                            float distance=Vector3.ProjectOnPlane(goal.position-motor.FootPosition,Vector3.up).magnitude;
                            bool launch=step<2 && !jumped && motor.Grounded && distance<2.1f;
                            if(launch) jumped=true;
                            if(jumped && !motor.Grounded) airborne+=.02f;
                            bool vault=step==1 && !secondPress && airborne>.06f && motor.TryFindLedge(out _,out _);
                            if(vault) secondPress=true;
                            bool atTop=local.y>=.48f && Mathf.Abs(local.x)<.46f && Mathf.Abs(local.z)<.46f;
                            Drive(atTop?Vector2.zero:Vector2.up,launch || vault);
                            yield return null;
                        }
                        Drive(Vector2.zero,false);
                        Check(!Showing(titles[step]),titles[step]+" completed through the production motor at "+motor.FootPosition);
                        yield return Wait(.82f);
                    }
                    bool OrbitShown() => Showing("1 / Circle the crate 360°");
                    bool HoldShown() => Showing("2 / Hold until grip runs out");
                    if(!OrbitShown() || PlayerPrefs.GetInt(Seen)==1)
                        throw new InvalidOperationException($"The real climb did not unlock Grip burnout. Feet {motor.FootPosition}, grip {motor.Stamina:F3}, motor {motor.ActionStatus}.");
                    Check(!HoldShown(),"Climb leads to the full 360° lap instruction before the burnout instruction");
                    Check(TutorialSounds(1)>=4,$"Each finished step plays the step-complete cue ({TutorialSounds(1)} so far)");
                    var orbitPreview = Card().GetComponentsInChildren<RawImage>().Single(image => image.name == "Player and training crate");
                    var orbitFrame = orbitPreview.uvRect;
                    yield return Wait(.2f);
                    Check(orbitPreview.uvRect != orbitFrame, "The first phase plays the corner or dismount demonstration");
                    Frame("05-burnout");
                    yield return Live("05-burnout");
                    var purple=targets[2];
                    // Stage the optional dismount. The lap itself uses alternating tracked grip input.
                    deadline=Time.realtimeSinceStartup+20;
                    while(motor.Stamina<.99f && Time.realtimeSinceStartup<deadline) yield return null;
                    Vector3 entry=purple.TransformPoint(new Vector3(0,.16f,-.5f))
                        -purple.forward*(motor.Capsule.radius+.055f);
                    motor.Teleport(entry,Quaternion.LookRotation(purple.forward));
                    Drive(Vector2.zero,false);
                    yield return null;
                    var tracking=motor.GetComponent<CandyTrackingSource>();
                    Check(tracking&&tracking.trackingOrigin,"Burnout uses the active tracked hands");
                    var stamina=motor.GetComponent<CandyStaminaHud>();
                    Check(stamina && !lobby.MenuOpen && view==lobby.ActiveCamera,
                        "Live Marina survivor has the stamina HUD on its own active view before the grip");
                    // Let the lesson register the initial grip before moving along the first edge.
                    yield return GripPull(motor,tracking,NextGripIsLeft(motor,0),CratePalm(purple,motor.FootPosition),Vector3.zero);
                    bool caught=motor.Climbing,completedLap=false;
                    Check(caught,$"Burnout registers the initial grip on purple at {motor.FootPosition}");
                    var route=BurnoutRoute(purple,motor.FootPosition,motor.Capsule.radius+.09f);
                    float lowestGrip=1,until=Time.realtimeSinceStartup+35;
                    bool sawFatigue=false;
                    Rect heldFrame = default;
                    bool heldFrameStayedStill = true;
                    int grip=0,waypoint=0;
                    while((OrbitShown() || HoldShown()) && Time.realtimeSinceStartup<until)
                    {
                        if(motor.Climbing)
                        {
                            if(!caught) Log($"XR caught purple at {motor.FootPosition}, grip {motor.Stamina:F3}");
                            caught=true;
                            if (!completedLap && HoldShown())
                            {
                                completedLap=true;
                                Check(!OrbitShown() &&
                                    Showing("Stop moving. Hold until you drop."),
                                    "After the real 360°, a distinct stationary grip lesson replaces the orbit");
                                heldFrame = orbitPreview.uvRect;
                                Frame("05b-hold-to-burnout");
                            }
                            lowestGrip=Mathf.Min(lowestGrip,motor.Stamina);
                            if (!sawFatigue && motor.Stamina <= .25f && stamina && stamina.Opacity >= .5f &&
                                stamina.VrRenderer && stamina.VrRenderer.transform.parent == view.transform)
                            {
                                sawFatigue=true;
                                var alpha=VrScreenEffectChecks.AlphaMap(view,stamina.VrRenderer);
                                Check(alpha.Average()>.004f && alpha.Max()>.15f,
                                    $"Natural VR climb draws fatigue in the live eye image (grip {motor.Stamina:F3}, HUD opacity {stamina.Opacity:F2}, peak pixel alpha {alpha.Max():F2})");
                                CaptureEye(view,null,"05-stamina-fatigue",extra:true);
                                var shell=stamina.VrRenderer;
                                shell.enabled=false;
                                try { CaptureEye(view,null,"05-stamina-matched-clear",extra:true); }
                                finally { shell.enabled=true; }
                            }
                        }
                        else if(caught) break;
                        if(completedLap)
                        {
                            heldFrameStayedStill &= orbitPreview.uvRect == heldFrame;
                            yield return null;
                            continue;
                        }
                        var feet=motor.FootPosition;
                        while(waypoint<route.Length-1 && Vector3.Distance(feet,route[waypoint])<.12f) waypoint++;
                        Vector3 pull=Vector3.ClampMagnitude(route[waypoint]-feet,.34f);
                        yield return GripPull(motor,tracking,NextGripIsLeft(motor,grip++),CratePalm(purple,feet),pull);
                    }
                    Log($"XR burnout caught={caught} lap={completedLap} handoffs={grip} waypoint={waypoint} minimum grip={lowestGrip:F3} final grip={motor.Stamina:F3} feet={motor.FootPosition} status={motor.ActionStatus}");
                    Check(completedLap && heldFrameStayedStill,"The stationary burnout demonstration followed the real four-sided lap");
                    Check(sawFatigue,$"Real grip consumption reaches visible fatigue before release (lowest grip {lowestGrip:F3}, HUD opacity {(stamina?stamina.Opacity:0):F2})");
                    SetSimGrip(true,false);
                    SetSimGrip(false,false);
                    Drive(Vector2.zero,false); yield return Wait(.85f);
                    Check(Showing("Open your tablet") && PlayerPrefs.GetInt(Seen)!=1,"Continuous lap and exhaustion lead to tablet lesson");
                    lobby.SetMenu(true);
                    yield return null;
                    yield return null;
                    var tablet = UnityEngine.Object.FindObjectsByType<CastleWorldMenu>(FindObjectsSortMode.None).Single();
                    var guidance = tablet.GetComponentsInChildren<Text>().Single(t=>t.name=="Tutorial tablet guidance");
                    Check(guidance.isActiveAndEnabled && !guidance.raycastTarget &&
                        guidance.text.StartsWith("TUTORIAL",StringComparison.Ordinal),
                        "The actual open tablet shows noninteractive tutorial guidance above its controls");
                    var hintPoint = view.WorldToViewportPoint(guidance.rectTransform.position);
                    Check(hintPoint.z > 0 && hintPoint.x is > 0 and < 1 && hintPoint.y is > 0 and < 1,
                        "Tablet tutorial guidance is inside the XR view");
                    Frame("06-tablet-guidance");
                    deadline=Time.realtimeSinceStartup+5;
                    while(PlayerPrefs.GetInt(Seen)!=1 && Time.realtimeSinceStartup<deadline) yield return null;
                    Check(PlayerPrefs.GetInt(Seen)==1,"Visiting Movement Settings finishes the tour and records completion");
                    Check(TutorialSounds(3)>=1,"Finishing the tour plays the tutorial complete cue");
                    Frame("05-finished");
                }
                finally { Drive(Vector2.zero,false); }
            }
            finally
            {
                if (hadClimbPreference) PlayerPrefs.SetInt(climbKey, savedClimbMode);
                else PlayerPrefs.DeleteKey(climbKey);
                PlayerPrefs.Save();
                UnityEngine.Object.Destroy(probe.gameObject);
                SimRig.Stop(); SimRig.head=savedHead; SimRig.left=savedLeft; SimRig.right=savedRight;
            }
        }
    }

    // Runs one queued check after every other LateUpdate this frame (just before the cameras render).
    [DefaultExecutionOrder(32000)]
    public sealed class XrTourLateProbe : MonoBehaviour
    {
        public Action Pending;
        void LateUpdate()
        {
            var action=Pending;
            Pending=null;
            action?.Invoke();
        }
    }
}
