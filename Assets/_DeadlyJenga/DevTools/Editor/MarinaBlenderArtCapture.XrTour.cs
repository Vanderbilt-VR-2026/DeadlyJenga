using System;
using System.Collections;
using System.Collections.Generic;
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
        public static void RunXrVaultClimb() => StartCapture(false,xrTour:true,xrVaultClimb:true);

        static void TourPreferences(bool prepare)
        {
            foreach(var key in new[]{Seen,Mode})
            {
                if(prepare) SessionState.SetInt(Key+key,PlayerPrefs.GetInt(key,-1));
                int value=prepare ? (key==Seen ? -1 : 2) : SessionState.GetInt(Key+key,-1);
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

        static IEnumerator GripPull(CastleSurvivor motor,CandyTrackingSource tracking,bool left,Vector3 palm,Vector3 displacement,bool inspectContact=false)
        {
            PosePalm(tracking,left,palm);
            yield return null;
            SetSimGrip(left,true);
            int side=left ? 0 : 1;
            for(int frame=0;frame<4 && ActiveGrip(motor)!=side;frame++) yield return null;
            if (inspectContact)
            {
                var observed=tracking.WorldHand(left);
                Log($"First purple hand {side}: input={HybridXRInput.GripHeld(left)}, controller={HybridXRInput.ControllerTracked(left)}, " +
                    $"tracked={observed.tracked}, palm={observed.position:F3}, target={palm:F3}, error={Vector3.Distance(observed.position,palm):F3}, " +
                    $"motor driver={ActiveGrip(motor)}, grounded={motor.Grounded}, status={motor.ActionStatus}");
            }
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
        static void CaptureEye(Camera view, Canvas card, string name)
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
                SessionState.SetInt(Key+"Shots",SessionState.GetInt(Key+"Shots",0)+1);
                Log("CAPTURE "+file);
            }
            finally
            {
                view.targetTexture=oldTarget;
                RenderTexture.active=oldActive;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.Destroy(tex);
            }
        }

        static IEnumerator XrTour()
        {
            bool focused=SessionState.GetBool(Key+"XrVaultClimb",false);
            var savedHead=SimRig.head;
            var savedLeft=SimRig.left;
            var savedRight=SimRig.right;
            SimRig.head=new Pose(new Vector3(0,1.45f,0),Quaternion.identity);
            SimRig.Start();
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
                var view=lobby.ActiveCamera;
                void Frame(string name) => CaptureEye(view, Card(), name);
                // Q12: the tutorial panel floats in the world (child of the lobby), not on the camera.
                Canvas Card() => lobby.GetComponentsInChildren<Canvas>(true).FirstOrDefault(c=>c.name=="Movement tutorial" && c.enabled);
                if(!focused) Frame("00-arrival");
                bool Showing(string title) => Card() && Card().GetComponentsInChildren<Text>().Any(t=>t.text==title);
                while(!Showing("Try the crate course?") && Time.realtimeSinceStartup<deadline) yield return null;
                if(!Showing("Try the crate course?")) throw new InvalidOperationException("Missing opt-in");
                if (!focused)
                {
                    Frame("00-invitation");
                    yield return null;
                    SimRig.rightTrigger=true; yield return Wait(1); SimRig.rightTrigger=false; yield return Wait(.12f);
                    Check(PlayerPrefs.GetInt(Seen)==1,"Holding skip declines before any course step");
                    Check(TutorialSounds(2)>=1,"Holding skip plays the tutorial skip-hold sweep");
                    PlayerPrefs.DeleteKey(Seen);
                    deadline=Time.realtimeSinceStartup+8;
                    while(!Showing("Try the crate course?") && Time.realtimeSinceStartup<deadline) yield return null;
                }
                yield return null;
                SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                Check(Showing("Begin Tutorial?") && !Showing("Move"),"First trigger requests start confirmation");
                SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                Check(Showing("Move"),"Second trigger accepts optional course");
                Check(TutorialSounds(0)>=1,"Accepting the course plays the tutorial start cue");
                var handed=Services.Session.Player.gameObject.GetComponent<IBlasterControls>();
                var originalLeft=handed.LeftHanded;
                var motor=(CastleSurvivor)Services.Session.Player;
                var layout=(IXrControllerLayout)motor;
                if (!focused)
                {
                    try
                    {
                        handed.SetLeftHanded(!originalLeft); yield return null; yield return null;
                        var device=Card().GetComponentsInChildren<RawImage>().Single(r=>r.name=="Input device");
                        Check(device.texture.name==(originalLeft?"Quest-left":"Quest-right") && Showing("Move"),"Movement controller flips live with handedness");
                    }
                    finally { handed.SetLeftHanded(originalLeft); }
                    yield return null;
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
                    double waypointCaptureStarted = Time.realtimeSinceStartupAsDouble;
                    Frame("01-waypoint");
                    double waypointCaptureSeconds = Time.realtimeSinceStartupAsDouble - waypointCaptureStarted;
                    // The PNG captures are synchronous. Let their long frame finish before commanding the turn.
                    {
                        const float frameBudget = .05f;
                        const int stableFramesNeeded = 3;
                        const float turnBudget = .15f;
                        var card = Card().transform;
                        Vector3 Heading(Transform target) => Vector3.ProjectOnPlane(target.forward,Vector3.up);
                        float Lag() => Vector3.Angle(Heading(view.transform),Heading(card));
                        Check(!card.IsChildOf(view.transform),"Tutorial panel floats in the world instead of being bolted to the head");
                        Check(Lag()<15,"Tutorial panel starts in front of the player");

                        int stableFrames = 0;
                        float cadenceDeadline = Time.realtimeSinceStartup + 3;
                        float maxRecoveryDelta = 0;
                        while (stableFrames < stableFramesNeeded && Time.realtimeSinceStartup < cadenceDeadline)
                        {
                            yield return null;
                            float delta = Time.unscaledDeltaTime;
                            maxRecoveryDelta = Mathf.Max(delta,maxRecoveryDelta);
                            stableFrames = delta > 0 && delta <= frameBudget ? stableFrames + 1 : 0;
                        }

                        var initialHeading = Heading(view.transform);
                        float turnStart = Time.unscaledTime;
                        float observeDeadline = Time.realtimeSinceStartup + 1;
                        float observedTurn = 0;
                        var samples = new List<(int frame,float elapsed,float delta,float heading,float lag)>();
                        SimRig.head.rotation = Quaternion.Euler(0,150,0);
                        while (observedTurn < 100 && Time.realtimeSinceStartup < observeDeadline)
                        {
                            yield return null;
                            observedTurn = Vector3.Angle(initialHeading,Heading(view.transform));
                            samples.Add((Time.frameCount,Time.unscaledTime-turnStart,Time.unscaledDeltaTime,observedTurn,Lag()));
                        }
                        float lagAfterTurn = Lag();
                        bool validCadence = stableFrames == stableFramesNeeded && samples.Count > 0 &&
                            samples.All(sample => sample.delta > 0 && sample.delta <= frameBudget) &&
                            samples[samples.Count-1].elapsed <= turnBudget;
                        float heldUntil = Time.unscaledTime + 1.6f;
                        while (Time.unscaledTime < heldUntil) yield return null;
                        float settledLag = Lag();

                        Log($"Head turn fixture: waypoint renders/PNG {waypointCaptureSeconds:F3} s, longest recovery frame {maxRecoveryDelta:F3} s, consecutive qualifying frames {stableFrames}");
                        foreach (var sample in samples)
                            Log($"Head turn frame {sample.frame}: elapsed {sample.elapsed:F3} s, unscaled dt {sample.delta:F3} s, applied turn {sample.heading:F1} deg, panel lag {sample.lag:F1} deg");
                        Check(validCadence,"Head-turn sample has three preceding frames and each sampled frame within 50 ms, with at most 150 ms until pose delivery");
                        Check(observedTurn>=100,$"Tracked camera receives head turn ({observedTurn:F1} degrees)");
                        if (validCadence && observedTurn>=100)
                            Check(lagAfterTurn>15,$"Panel trails the observed sudden head turn by {lagAfterTurn:F1} degrees");
                        else Log("UNOBSERVED panel turn comfort: head pose or frame cadence did not qualify");
                        Check(settledLag<25,$"Panel catches up to {settledLag:F1} degrees after 1.6 s without capture");

                        var pinMarker=GameObject.Find("Course waypoint");
                        var pinView=view.WorldToViewportPoint(pinMarker.transform.position);
                        var arrow=card.Find("Pin direction arrow");
                        bool offscreen=pinView.z<0 || pinView.x<.08f || pinView.x>.92f || pinView.y<.08f || pinView.y>.92f;
                        Check(offscreen && arrow && arrow.gameObject.activeSelf,"Edge arrow appears when the course pin is out of view");
                        Frame("01b-edge-arrow");
                        stableFrames=0;
                        cadenceDeadline=Time.realtimeSinceStartup+3;
                        while (stableFrames<stableFramesNeeded && Time.realtimeSinceStartup<cadenceDeadline)
                        {
                            yield return null;
                            float delta=Time.unscaledDeltaTime;
                            stableFrames=delta>0 && delta<=frameBudget ? stableFrames+1 : 0;
                        }
                        SimRig.head.rotation=Quaternion.identity;
                        yield return Wait(1.6f);
                        Check(Vector3.Angle(initialHeading,Heading(view.transform))<10 && Lag()<25,
                            "Tracked view and floating panel return to the front after turning back");
                    }
                    SimRig.rightTrigger=true; yield return null; SimRig.rightTrigger=false; yield return null;
                    Check(Showing("Move"),"Trigger taps cannot advance the course");
                }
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
                    if (!focused)
                    {
                        float started=Time.realtimeSinceStartup;
                        bool clicked=false;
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
                            yield return null;
                        }
                        if(!Showing("Jump")) throw new InvalidOperationException($"Course entrance incomplete. Feet {motor.FootPosition}, pin {entrance.position}, focused {motor.HasInputFocus}, suspended {motor.InputSuspended}, panel {string.Join(" / ",Card().GetComponentsInChildren<Text>().Select(t=>t.text))}");
                    }
                    if (focused)
                    {
                        Check(layout.UsesController(originalLeft) && layout.UsesController(!originalLeft),
                            "Focused stage uses the two actual tracked-controller owners");
                        var from=targets[0].TransformPoint(new Vector3(-.45f,.5f,-.26f));
                        var heading=Vector3.ProjectOnPlane(targets[1].position-from,Vector3.up);
                        motor.Teleport(from+Vector3.up*.04f,Quaternion.LookRotation(heading));
                        Drive(Vector2.zero,false);
                        float setupUntil=Time.realtimeSinceStartup+3;
                        while (!motor.Grounded && Time.realtimeSinceStartup<setupUntil) yield return null;
                        if (!motor.Grounded || Mathf.Abs(motor.FootPosition.y-from.y)>.2f)
                            throw new InvalidOperationException($"Focused stage could not settle on the real red crate. Feet {motor.FootPosition:F3}, start {from:F3}");
                        var focusedLesson=lobby.GetComponentInChildren<MovementTutorial>();
                        var startVault=typeof(MovementTutorial).GetMethod("Show",BindingFlags.Instance|BindingFlags.NonPublic);
                        startVault.Invoke(focusedLesson,new object[]{2});
                        Log($"Focused stage staged only the red starting footing and Vault prompt at {motor.FootPosition:F3}. All following action is live motor input and tutorial state.");
                        yield return null;
                    }
                    for(int step=focused?1:0;step<3;step++)
                    {
                        if(step==0)
                        {
                            SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                            Check(Showing("Go Back?") && Showing("Jump"),"First back tap preserves the current step");
                            SimRig.rightTrigger=true; yield return Wait(.12f); SimRig.rightTrigger=false; yield return Wait(.12f);
                            Check(!Showing("Jump"),"Second back tap returns to the course entrance step");
                            yield return Wait(.85f);
                        }
                        if(!Showing(titles[step])) throw new InvalidOperationException("Did not reach "+titles[step]+" prompt. Feet "+motor.FootPosition);
                        if(step==2) Check(Showing("Grip + pull"),"Climb shows the live XR grip instruction");
                        var clip=Card().GetComponentsInChildren<RawImage>().Single(r=>r.name=="Player and training crate");
                        Check(clip.uvRect.width==.125f && clip.uvRect.height==.125f,titles[step]+" first visible frame uses one atlas cell");
                        var goal=targets[step];
                        var top=goal.TransformPoint(Vector3.up*.5f);
                        var pin=lobby.GetComponentInChildren<MovementTutorial>().transform.Find("Course waypoint");
                        bool PinReady() => pin && pin.gameObject.activeInHierarchy && pin.GetComponent<MeshFilter>() &&
                            pin.GetComponent<MeshRenderer>() is MeshRenderer renderer && renderer.enabled &&
                            Mathf.Abs(pin.position.y-top.y)<.25f &&
                            Vector3.ProjectOnPlane(pin.position-top,Vector3.up).sqrMagnitude<.001f;
                        // Show updates the title at the end of Update. The pin is published on the next Update.
                        int pinWaitFrames=0;
                        float pinDeadline=Time.realtimeSinceStartup+.5f;
                        while(!PinReady() && pinWaitFrames<4 && Time.realtimeSinceStartup<pinDeadline)
                        {
                            pinWaitFrames++;
                            yield return null;
                        }
                        Log($"Course pin {titles[step]} after {pinWaitFrames} updates: active={pin && pin.gameObject.activeInHierarchy}, " +
                            $"position={(pin ? pin.position : Vector3.zero):F3}, target top={top:F3}");
                        Check(PinReady(),"Local 3D pin marks the "+titles[step]+" crate");
                        Frame("0"+(step+2)+"-"+titles[step]);
                        Vector3 toward=Vector3.ProjectOnPlane(goal.position-motor.FootPosition,Vector3.up).normalized;
                        motor.transform.rotation=Quaternion.LookRotation(toward);
                        if(step==2)
                        {
                            var tracker=motor.GetComponent<CandyTrackingSource>();
                            Check(tracker&&tracker.trackingOrigin,"Tracked-grip lesson has a live tracking origin");
                            var green=targets[1];
                            float greenTop=green.TransformPoint(Vector3.up*.5f).y;
                            bool OnGreen()
                            {
                                var feet=green.InverseTransformPoint(motor.FootPosition);
                                return motor.Grounded && !motor.Vaulting && Mathf.Abs(feet.x)<=.55f &&
                                    Mathf.Abs(feet.z)<=.55f && Mathf.Abs(motor.FootPosition.y-greenTop)<.2f;
                            }
                            Drive(Vector2.zero,false);
                            float settleDeadline=Time.realtimeSinceStartup+1;
                            while(!OnGreen() && Time.realtimeSinceStartup<settleDeadline) yield return null;
                            Check(OnGreen(),$"Purple climb starts on the completed green vault (feet {motor.FootPosition}, top {greenTop:F2})");

                            Vector3 firstPalm=CratePalm(goal,motor.FootPosition);
                            Vector3 face=goal.InverseTransformPoint(firstPalm);
                            bool faceX=Mathf.Abs(face.x)>.495f;
                            Vector3 outward=faceX ? goal.right*Mathf.Sign(face.x) : goal.forward*Mathf.Sign(face.z);
                            Vector3 shoulder=firstPalm+outward*(motor.Capsule.radius+.085f);
                            // The shoulder target is outside the green footprint. Reach and grip
                            // before walking off the vault, then pull toward the wall with the hand.
                            float handLead=.50f*motor.playerScale;
                            // The previous fixture's .18 minimum equals the retained avatar's move deadzone.
                            // Keep a small effective stick movement rather than asymptotically stopping on green.
                            float minStick=motor.vrMoveDeadzone+.14f;
                            bool anchored=false;
                            float nextApproachReport=0;
                            int initialTries=0, pulls=0;
                            float climbDeadline=Time.realtimeSinceStartup+28;
                            while(Time.realtimeSinceStartup<climbDeadline && Showing(titles[step]))
                            {
                                Vector3 feet=motor.FootPosition;
                                Vector3 approach=Vector3.ProjectOnPlane(shoulder-feet,Vector3.up);
                                if(!anchored)
                                {
                                    if(!OnGreen())
                                    {
                                        Log($"Tracked climb lost green footing before first grip; feet {feet}, remaining approach {approach.magnitude:F3}m.");
                                        break;
                                    }
                                    if(approach.magnitude>handLead)
                                    {
                                        Vector3 forward=motor.MovementForward;
                                        Vector3 right=Vector3.Cross(Vector3.up,forward);
                                        float input=Mathf.Clamp((approach.magnitude-handLead)*2f,minStick,.75f);
                                        Vector3 approachDirection=approach.normalized;
                                        if (Time.realtimeSinceStartup>=nextApproachReport)
                                        {
                                            Log($"Green approach feet={feet:F3}, remaining={approach.magnitude:F3}, grip start radius={handLead:F3}, " +
                                                $"stick={input:F3}, deadzone={motor.vrMoveDeadzone:F3}, effective={motor.FilterVRMove(new Vector2(0,input)).magnitude:F3}");
                                            nextApproachReport=Time.realtimeSinceStartup+.5f;
                                        }
                                        Drive(new Vector2(Vector3.Dot(approachDirection,right),Vector3.Dot(approachDirection,forward))*input,false);
                                        yield return null;
                                        continue;
                                    }
                                }
                                Drive(Vector2.zero,false);
                                float y=Mathf.Clamp(goal.InverseTransformPoint(feet+Vector3.up*.9f).y,-.49f,.49f);
                                Vector3 palm=goal.TransformPoint(new Vector3(face.x,y,face.z))+outward*.015f;
                                if(!anchored)
                                {
                                    bool left=NextGripIsLeft(motor,initialTries);
                                    yield return GripPull(motor,tracker,left,palm,Vector3.zero,inspectContact:true);
                                    anchored=motor.Climbing && ActiveGrip(motor)>=0;
                                    Log($"Tracked climb initial grip {++initialTries}: start feet {feet}, palm {palm}, driver {ActiveGrip(motor)}, feet {motor.FootPosition}, status {motor.ActionStatus}.");
                                    if(!anchored && initialTries>=3) break;
                                    continue;
                                }
                                float inward=Mathf.Clamp(Vector3.Dot(approach,-outward),0,.18f);
                                bool pullLeft=NextGripIsLeft(motor,pulls);
                                yield return GripPull(motor,tracker,pullLeft,palm,Vector3.up*.32f-outward*inward);
                                if(pulls++<3)
                                {
                                    var observed=tracker.WorldHand(pullLeft);
                                    Log($"Tracked climb stroke {pulls}: scale {motor.playerScale:F3} driver {ActiveGrip(motor)} input {HybridXRInput.GripHeld(pullLeft)} tracked {observed.tracked} palm {observed.position} target {palm} feet {motor.FootPosition} motor {motor.ActionStatus}.");
                                }
                            }
                            SetSimGrip(true,false);
                            SetSimGrip(false,false);
                            Log($"Tracked climb first supported grip {anchored}; handoffs {pulls}.");
                            Check(anchored && pulls>0,"The live motor acquired purple from the supported transition and received tracked pulls");
                            Check(!Showing(titles[step]),"Climb completed through tracked grips at "+motor.FootPosition);
                            yield return Wait(.82f);
                            continue;
                        }
                        bool vaultStep=step==1;
                        var vaultLesson=vaultStep ? lobby.GetComponentInChildren<MovementTutorial>() : null;
                        const BindingFlags lessonFields=BindingFlags.Instance|BindingFlags.NonPublic;
                        var lessonIndex=typeof(MovementTutorial).GetField("index",lessonFields);
                        var confirmedAt=typeof(MovementTutorial).GetField("confirmed",lessonFields);
                        var completionMark=typeof(MovementTutorial).GetField("check",lessonFields);
                        const int vaultLessonIndex=2;
                        bool VaultConfirmed() =>
                            Card() && (int)lessonIndex.GetValue(vaultLesson)==vaultLessonIndex &&
                            (float)confirmedAt.GetValue(vaultLesson)>0 &&
                            completionMark.GetValue(vaultLesson) is RectTransform mark &&
                            mark.gameObject.activeInHierarchy;
                        string VaultState()
                        {
                            var capsule=motor.Capsule.bounds;
                            var localFeet=goal.InverseTransformPoint(capsule.center-Vector3.up*capsule.extents.y);
                            return $"stage={lessonIndex.GetValue(vaultLesson)}, confirmedAt={confirmedAt.GetValue(vaultLesson)}, " +
                                $"unscaled={Time.unscaledTime:F3}, card={Card()!=null}, menu={Services.Session.MenuOpen}, paused={motor.InputPaused}, " +
                                $"grounded={motor.Grounded}, capsule feet in green crate={localFeet}, motor feet={motor.FootPosition}";
                        }
                        float airborne=0;
                        bool jumped=false, secondPress=false;
                        for(int i=0;i<550 && (vaultStep ? !VaultConfirmed() : Showing(titles[step]));i++)
                        {
                            if(vaultStep && !Showing(titles[step]))
                            {
                                Drive(Vector2.zero,false);
                                yield return null;
                                continue;
                            }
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
                        if(vaultStep)
                        {
                            if(!VaultConfirmed())
                                throw new InvalidOperationException("Green vault completion check was never visible. "+VaultState());
                            Check(true,"Vault completed through the production motor and displayed the green check at "+motor.FootPosition);
                            Log("Vault confirmation: "+VaultState());
                            float nextPromptDeadline=Time.realtimeSinceStartup+5f;
                            while(!Showing("Climb") && Time.realtimeSinceStartup<nextPromptDeadline) yield return null;
                            if(!Showing("Climb"))
                                throw new InvalidOperationException("Green vault confirmed but the Climb prompt did not appear. "+VaultState());
                            Log("Vault to Climb handoff: "+VaultState());
                            continue;
                        }
                        Check(!Showing(titles[step]),titles[step]+" completed through the production motor at "+motor.FootPosition);
                        yield return Wait(.82f);
                    }
                    Check(Showing("Grip burnout") && PlayerPrefs.GetInt(Seen)!=1,"Climb leads to grip burnout");
                    if (focused) yield break;
                    Check(TutorialSounds(1)>=4,$"Each finished step plays the step-complete cue ({TutorialSounds(1)} so far)");
                    Frame("05-burnout");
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
                    // Let the lesson register the initial grip before moving along the first edge.
                    yield return GripPull(motor,tracking,NextGripIsLeft(motor,0),CratePalm(purple,motor.FootPosition),Vector3.zero);
                    bool caught=motor.Climbing,completedLap=false;
                    Check(caught,$"Burnout registers the initial grip on purple at {motor.FootPosition}");
                    var route=BurnoutRoute(purple,motor.FootPosition,motor.Capsule.radius+.09f);
                    var lesson=lobby.GetComponentInChildren<MovementTutorial>();
                    var arcField=typeof(MovementTutorial).GetField("arc",BindingFlags.Instance|BindingFlags.NonPublic);
                    var edgesField=typeof(MovementTutorial).GetField("edges",BindingFlags.Instance|BindingFlags.NonPublic);
                    int lastRecordedWaypoint=-1;
                    float largestArc=0;
                    int visitedSides=0;
                    float lowestGrip=1,until=Time.realtimeSinceStartup+35;
                    int grip=0,waypoint=0;
                    while(Showing("Grip burnout") && Time.realtimeSinceStartup<until)
                    {
                        if(motor.Climbing)
                        {
                            if(!caught) Log($"XR caught purple at {motor.FootPosition}, grip {motor.Stamina:F3}");
                            caught=true;
                            completedLap|=Showing("Hold until grip runs out");
                            lowestGrip=Mathf.Min(lowestGrip,motor.Stamina);
                            if(lesson)
                            {
                                largestArc=Mathf.Max(largestArc,Mathf.Abs((float)arcField.GetValue(lesson)));
                                visitedSides|=(int)edgesField.GetValue(lesson);
                            }
                        }
                        else if(caught) break;
                        if(completedLap) { yield return null; continue; }
                        var feet=motor.FootPosition;
                        while(waypoint<route.Length-1 && Vector3.Distance(feet,route[waypoint])<.12f) waypoint++;
                        if(waypoint!=lastRecordedWaypoint)
                        {
                            Log($"XR burnout waypoint {waypoint}: feet {purple.InverseTransformPoint(feet)}, target {route[waypoint]}, grip {motor.Stamina:F3}, arc {largestArc:F1}, sides {visitedSides}");
                            lastRecordedWaypoint=waypoint;
                        }
                        Vector3 pull=Vector3.ClampMagnitude(route[waypoint]-feet,.34f);
                        yield return GripPull(motor,tracking,NextGripIsLeft(motor,grip++),CratePalm(purple,feet),pull);
                    }
                    Log($"XR burnout caught={caught} lap={completedLap} handoffs={grip} waypoint={waypoint} max measured arc={largestArc:F1} visited side mask={visitedSides} minimum grip={lowestGrip:F3} final grip={motor.Stamina:F3} feet={motor.FootPosition} status={motor.ActionStatus}");
                    SetSimGrip(true,false);
                    SetSimGrip(false,false);
                    Drive(Vector2.zero,false); yield return Wait(.85f);
                    Check(Showing("Open your tablet") && PlayerPrefs.GetInt(Seen)!=1,"Continuous lap and exhaustion lead to tablet lesson");
                    lobby.SetMenu(true);
                    deadline=Time.realtimeSinceStartup+5;
                    while(PlayerPrefs.GetInt(Seen)!=1 && Time.realtimeSinceStartup<deadline) yield return null;
                    Check(PlayerPrefs.GetInt(Seen)==1,"Visiting Movement Settings finishes the tour and records completion");
                    Check(TutorialSounds(3)>=1,"Finishing the tour plays the tutorial complete cue");
                    Frame("05-finished");
                }
                finally { Drive(Vector2.zero,false); }
            }
            finally { SimRig.Stop(); SimRig.head=savedHead; SimRig.left=savedLeft; SimRig.right=savedRight; }
        }
    }
}
