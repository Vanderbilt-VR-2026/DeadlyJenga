using System.Collections.Generic;
using FlyingHand;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using DeadlyJenga.Core;
using DeadlyJenga.CandyPlayers;

namespace DeadlyJenga.CastlePrototype
{
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class CastleSurvivor : MonoBehaviour, IVaultTargetProvider, ILocalEmoteView, ISocialOrbit
    {
        public bool Orbiting { get; private set; }
        public Vector2 LookDelta { get; private set; }
        public Camera viewCamera;
        public Transform cameraOffset;
        public ControlMode controlMode = ControlMode.Auto;
        public float walkSpeed = 4.6f, gravity = 18, jumpHeight = 1.82f;
        [Header("Slope traversal")]
        [Tooltip("Full traction below this angle; steeper surfaces progressively slide.")]
        [Range(10,55)] public float slopeGripAngle = 38;
        [Tooltip("Maximum foot-support angle. Near-vertical faces never grant a jump.")]
        [Range(55,80)] public float slopeSupportAngle = 75;
        public float slopeSlideSpeed = 7, slopeSlideAcceleration = 14;
        public Vector3 GroundNormal { get; private set; } = Vector3.up;
        public float GroundAngle => Vector3.Angle(GroundNormal,Vector3.up);
        public bool Sliding => Grounded && slopeVelocity.sqrMagnitude > .04f;
        public float eyeHeight = 1.6f, mouseSensitivity = .12f;
        [Tooltip("Body and tracked-head size relative to a 1.7 metre survivor. Does not scale jump height or movement speed.")]
        [Range(.1f,2f)] public float playerScale = .5f;
        public float StandingHeight => 1.7f * playerScale;
        public float vaultReach = .65f, vaultMaxRise = 1.25f, vaultDuration = .65f;
        [Tooltip("Full sideways span of the ledge search in metres. Zero uses the original centre ray.")]
        [Range(0, 1.5f)] public float vaultDetectionWidth = .4f;
        [Tooltip("Landing inset beyond the capsule radius, in metres.")]
        [Range(.04f, .6f)] public float vaultLandingDepth = .12f;
        public float VaultProgress=>Vaulting?Mathf.Clamp01(vaultTime/ActiveVaultDuration):0;
        bool inputSuspended;
        public bool InputSuspended
        {
            get=>inputSuspended;
            set{inputSuspended=value;if(value)ClearSprint();}
        }
        const float SprintMultiplier=2.1f;
        XRController sprintController;
        float sprintStuckTimer;
        public bool Sprinting {get;private set;}
        void ClearSprint(){SprintRequested=false;Sprinting=false;sprintToggleArmed=false;sprintFeedbackUntil=0;sprintStuckTimer=0;}
        [HideInInspector] public bool externallyDriven;
        public DeadlyJenga.CastleBots.ICastleSurvivorDriver InputDriver { get; set; }
        public bool IsVR { get; private set; }
        public bool Grounded { get; private set; }
        public bool Vaulting { get; private set; }
        public float VerticalSpeed => verticalSpeed;
        public Collider StandingSurface { get; private set; }
        public Vector3 FootPosition => Feet;
        public int VaultCount { get; private set; }
        public string ActionStatus { get; private set; } = "Ready";
        public CharacterController Capsule { get; private set; }
        readonly List<UnityEngine.XR.XRDisplaySubsystem> displays = new List<UnityEngine.XR.XRDisplaySubsystem>();
        static readonly List<MeshFilter> vaultMeshes = new List<MeshFilter>();
        InputAction move, turn, jump;
        TrackedPoseDriver tracker;
        float verticalSpeed, pitch, lastGrounded = -100, airborneSince;
        float authoredJumpHeight;
        bool jumped, modeReady, turnReady = true;
        float appliedScale;
        Transform support, vaultSurface;
        Vector3 supportLocal, supportWorld, vaultLocal, vaultStart;
        Vector3 slopeVelocity, iceVelocity;
        Vector3 candidateGrip,candidateNormal,candidateForward,vaultGripLocal,vaultNormalLocal,vaultForwardLocal;
        DeadlyJenga.CandyPlayers.CandyTrackingSource candyTracking;
        float vaultTime;
        DeadlyJenga.CandyPlayers.SurvivorMoments moments;
        bool releaseEmoteStick;
        public bool EmoteActive
        {
            get
            {
                if (!moments) moments = GetComponent<DeadlyJenga.CandyPlayers.SurvivorMoments>();
                return moments && moments.Posing;
            }
        }
        public Vector2 EmoteLook { get; private set; }

        bool RouteEmoteLook(Vector2 look, bool moveOrJump)
        {
            if (EmoteActive)
            {
                if (moveOrJump) moments.Cancel();
                EmoteLook = moveOrJump ? Vector2.zero : look;
                releaseEmoteStick = look.sqrMagnitude > .04f;
                return true;
            }
            if (look.sqrMagnitude <= .04f) releaseEmoteStick = false;
            return releaseEmoteStick;
        }

        void Awake()
        {
            Capsule = GetComponent<CharacterController>();
            authoredJumpHeight = jumpHeight;
            gameObject.layer = Layers.Survivor;
            Capsule.excludeLayers = TraversalCollision.CapsuleExclusions;
            tracker = viewCamera.GetComponent<TrackedPoseDriver>();
            headActions=ConfigureHeadTracking(tracker);
            move = new InputAction("Walk", InputActionType.Value, "<XRController>{LeftHand}/primary2DAxis");
            turn = new InputAction("Snap turn", InputActionType.Value, "<XRController>{RightHand}/primary2DAxis");
            jump = seatedJump;
            SetVRPlayStyle((SurvivorVRPlayStyle)Mathf.Clamp(PlayerPrefs.GetInt("SurvivorVRPlayStyle",(int)vrPlayStyle),0,1),false);
            RestoreRememberedComfort();
            RestoreClimbTuning();
        }
        void OnEnable() { if(!externallyDriven){move.Enable(); turn.Enable(); jump.Enable();} modeReady = false; Tracked.Movers.Add(this);UpdateSpectatorParticipation(); }
        void OnDisable() { lesson?.Dispose(); developerGodMode=false;ReleaseTrackingSystems();RestoreSpectatorParticipation();ClearSprint();ClearMovementPowerups(); move.Disable(); turn.Disable(); jump.Disable(); support = null; Vaulting = false; ResetClimb(false);ResetVRJump(); Tracked.Movers.Remove(this); }
        void OnDestroy() { if(tracker)tracker.enabled=false;foreach(var action in headActions)action.Dispose();move.Dispose(); turn.Dispose(); jump.Dispose(); }

        public void RefreshMode()
        {
            int pref = externallyDriven ? 0 : PlayerPrefs.GetInt("DeadlyJenga.PreferredControlMode", 0);
            var effectiveMode = (pref == 1 || pref == 4) ? ControlMode.Desktop : (pref == 2 || pref == 3) ? ControlMode.VR : controlMode;
            bool running = false;
            if(!externallyDriven&&effectiveMode==ControlMode.Auto)
            {
                UnityEngine.SubsystemManager.GetSubsystems(displays);
                running=displays.Exists(d=>d.running);
            }
            bool vr = !externallyDriven && (effectiveMode == ControlMode.VR || (effectiveMode == ControlMode.Auto && running));
            playerScale = Mathf.Clamp(playerScale,.1f,2f);
            if (modeReady && vr == IsVR && Mathf.Approximately(appliedScale,playerScale)) return;
            bool wasVR=IsVR;modeReady = true; IsVR = vr;
            if(vr!=wasVR){ResetClimb(false);ClearSprint();sprintController=null;if(vr)EnsureHeadPitchPivot();else{ResetVRLook();ReleaseTrackingSystems();}}
            appliedScale = playerScale;
            Capsule.radius = .24f * playerScale;
            Capsule.height = StandingHeight; Capsule.center = Vector3.up * StandingHeight * .5f;
            Capsule.stepOffset = .05f * playerScale; Capsule.skinWidth = .015f * playerScale;
            Capsule.slopeLimit = slopeSupportAngle;
            tracker.enabled = vr;
            float scaledEye = eyeHeight * playerScale;
            cameraOffset.localScale = Vector3.one * (vr ? playerScale : 1f);
            Vector3 oldCameraOffset=cameraOffset.localPosition;
            cameraOffset.localPosition = vr ? new Vector3(0, scaledEye, 0) : Vector3.zero;
            // XROrigin handles floor/device origin offsets in VR. Desktop owns its eye pose.
            var origin = GetComponent<Unity.XR.CoreUtils.XROrigin>();
            if (origin) { origin.enabled = vr; origin.CameraYOffset = scaledEye; }
            if(vr)
            {
                bool floor=origin&&origin.CurrentTrackingOriginMode==UnityEngine.XR.TrackingOriginModeFlags.Floor;
                cameraOffset.localPosition=wasVR?oldCameraOffset:Vector3.up*(floor?0:scaledEye);
                RequestTrackingRebase();
            }
            if(!vr){viewCamera.transform.localPosition=Vector3.up*scaledEye;viewCamera.transform.localRotation=Quaternion.identity;pitch=0;}
            else if(!wasVR)
            {
                viewCamera.transform.localPosition=Vector3.zero;
                viewCamera.transform.localRotation=Quaternion.identity;
            }
        }
        static readonly Unity.Profiling.ProfilerMarker MotorUpdateMarker = new("DJ.Survivor.Update");
        static readonly Unity.Profiling.ProfilerMarker MotorSyncMarker = new("DJ.SurvivorMotorSync");
        static readonly Unity.Profiling.ProfilerMarker ProbeGroundMarker = new("DJ.Survivor.ProbeGround");
        static readonly Unity.Profiling.ProfilerMarker MoveCapsuleMarker = new("DJ.Survivor.MoveCapsule");
        CollisionFlags MoveCapsule(Vector3 motion)
        {
            using var measure = MoveCapsuleMarker.Auto();
            return Capsule.Move(motion);
        }
        void RefreshCapsuleLayers()
        {
            int required = TraversalCollision.CapsuleExclusions;
            if (Capsule.excludeLayers.value != required) Capsule.excludeLayers = required;
        }
        void ReadVRSprint(bool dominantLeft, XRController movementController, out bool available, out bool pressed, out bool held)
        {
            var owner = HybridXRInput.ControllerOwner(!dominantLeft) ?? HybridXRInput.ControllerOwner(dominantLeft);
            if (sprintController != owner)
            {
                ClearSprint();
                sprintController = owner;
            }
            available = owner != null;
            pressed = HybridXRInput.MoveClickPressed(movementController);
            held = movementController == null ? available : HybridXRInput.MoveClickHeld(movementController);
        }

        float desktopFov, queuedJumpUntil;

        void Update()
        {
            Orbiting = false;
            LookDelta = Vector2.zero;
            using var measure = MotorUpdateMarker.Auto();
            RefreshCapsuleLayers();
            RefreshMode();
            if(developerGodMode&&!CanSetGodMode)SetGodMode(false);
            if(UpdateSpectatorParticipation())return;
            if (IsVR)
            {
                UpdateSeatedHeight();
                Vector3 head = transform.InverseTransformPoint(SafeAvatarHead(viewCamera.transform.position));
                Capsule.height = Mathf.Clamp(head.y + .1f * playerScale, .7f * playerScale, 2.4f * playerScale);
                Capsule.center = new Vector3(head.x, Capsule.height / 2, head.z);
            }
            else
            {
                if (Mathf.Abs(Capsule.height - StandingHeight) > .001f) Capsule.height = StandingHeight;
                if ((Capsule.center - Vector3.up * StandingHeight * .5f).sqrMagnitude > .000001f) Capsule.center = Vector3.up * StandingHeight * .5f;
            }
            bool desktopInput = false;
            EmoteLook = Vector2.zero;
            Vector2 walking = Vector2.zero;
            bool pressed = false,held=false,sprintClick=false,sprintHeld=false,sprintInput=false;
            var equipmentControls=externallyDriven ? null : GetComponent<CandyEquipment>();
            if(externallyDriven)
            {
                var command=!InputSuspended&&InputDriver!=null?InputDriver.ReadCommand(this,Time.deltaTime):default;
                Vector3 facing=Vector3.ProjectOnPlane(command.look.sqrMagnitude>.001f?command.look:command.move,Vector3.up);
                if(facing.sqrMagnitude>.001f)
                {
                    var current=transform.rotation;
                    var next=Quaternion.RotateTowards(current,Quaternion.LookRotation(facing),360*Time.deltaTime);
                    if(!next.Equals(current))transform.rotation=next;
                }
                Vector3 f=Vector3.ProjectOnPlane(viewCamera.transform.forward,Vector3.up).normalized;
                walking=new Vector2(Vector3.Dot(command.move,Vector3.Cross(Vector3.up,f)),Vector3.Dot(command.move,f));pressed=command.jump;held=command.climbHeld;
                if(command.suitFlight){ApplyBotHoverFlight(command.suitVelocity,Time.deltaTime);walking=Vector2.zero;pressed=held=false;}
                else if(hoverEngaged)ClearHoverFlight();
            }
            else if (!InputSuspended&&vrInputFocused&&(!IsVR||!trackingRebase))
            {
                if (IsVR)
                {
                    if(!candyTracking)candyTracking=GetComponent<DeadlyJenga.CandyPlayers.CandyTrackingSource>();
                    DetectHybridControls();
                    bool dominantLeft=PlayerPrefs.GetInt("CandyBlaster.LeftHanded",0)!=0;
                    bool bothControllers=HybridXRInput.DualControllers;
                    var moveController=HybridXRInput.MovementController(dominantLeft);
                    ReadVRSprint(dominantLeft,moveController,out sprintInput,out sprintClick,out sprintHeld);
                    walking=FilterVRMove(HybridXRInput.Stick(moveController));
                    var looking=bothControllers?DeadlyJenga.CandyPlayers.HybridXRInput.Stick(dominantLeft):Vector2.zero;
                    if(DeadlyJenga.CandyPlayers.HybridXRInput.SingleController)
                    {
                        bool look=(EmoteActive || vrTurn!=SurvivorVRTurn.PhysicalOnly)&&DeadlyJenga.CandyPlayers.HybridXRInput.SingleLookHeld;
                        looking=look?DeadlyJenga.CandyPlayers.HybridXRInput.MoveStick():Vector2.zero;
                        if(look){walking=Vector2.zero;sprintClick=false;}
                    }
                    if(!candyTracking)candyTracking=GetComponent<DeadlyJenga.CandyPlayers.CandyTrackingSource>();
                    var gestureHand=candyTracking?candyTracking.GestureHand:default;
                    if (jumpGesture == SurvivorJumpGesture.IndexPinch && equipmentControls?.ReservesJumpPinch() == true)
                        gestureHand = default;
                    bool jumpButton=bothControllers?DeadlyJenga.CandyPlayers.HybridXRInput.PrimaryHeld(dominantLeft):HybridXRInput.SinglePrimaryHeld;
                    bool jumpLeft=bothControllers?dominantLeft:HybridXRInput.SingleControllerLeft;
                    if(equipmentControls?.ReservesPrimaryJump(jumpLeft)==true)jumpButton=false;
                    if(bothControllers&&!HybridXRInput.ControllerTracked(dominantLeft))ResetVRJump();
                    else ReadVRJump(gestureHand,jumpButton,out pressed,out held);
                    if (!RouteEmoteLook(looking, walking.sqrMagnitude > .001f || pressed))
                        ApplyVRLook(looking,Time.deltaTime,bothControllers);
                }
                else if (Cursor.lockState == CursorLockMode.Locked || DesktopGamepad.Current!=null)
                {
                    var k = Keyboard.current; var m = Mouse.current;
                    if (k != null && Cursor.lockState == CursorLockMode.Locked)
                    {
                        walking = new Vector2((k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0),
                            (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0));
                        pressed = k.spaceKey.wasPressedThisFrame;
                        held=k.spaceKey.isPressed;
                        sprintInput=true;sprintClick=k.leftShiftKey.wasPressedThisFrame;sprintHeld=k.leftShiftKey.isPressed;
                    }
                    var pad = DesktopGamepad.Current;
                    Vector2 move = pad == null ? Vector2.zero :
                        DesktopGamepad.ShapeStick(pad.leftStick.ReadUnprocessedValue(), PlayerPrefs.GetFloat("CandyLook.MoveZone", .14f), 0);
                    walking = Vector2.ClampMagnitude(walking + move, 1);
                    pressed|=DesktopGamepad.JumpPressed;held|=DesktopGamepad.JumpHeld;
                    sprintInput|=DesktopGamepad.Current!=null;sprintClick|=DesktopGamepad.SprintPressed;sprintHeld|=DesktopGamepad.SprintHeld;
                    if (!RouteEmoteLook(DesktopGamepad.Look, walking.sqrMagnitude > .001f || pressed))
                    {
                        desktopInput = true;
                        Vector2 mouse = m != null && Cursor.lockState == CursorLockMode.Locked ? m.delta.ReadValue() : Vector2.zero;
                        Vector2 stick = pad == null ? Vector2.zero : DesktopGamepad.ShapeStick(
                            pad.rightStick.ReadUnprocessedValue(), PlayerPrefs.GetFloat("CandyLook.Deadzone", .11f),
                            PlayerPrefs.GetFloat("CandyLook.Curve", .62f));
                        if (PlayerPrefs.GetInt("SurvivorVR.InvertLookX", 0) != 0) stick.x = -stick.x;
                        float fov = viewCamera.fieldOfView;
                        if (desktopFov <= 0 || fov >= desktopFov || equipmentControls?.Equipment?.drawn != true)
                            desktopFov = fov;
                        float zoom = DesktopGamepad.ZoomScale(desktopFov, fov, PlayerPrefs.GetFloat("CandyLook.Aim", 1f));
                        var delta = DesktopGamepad.DesktopLookDelta(mouse, stick,
                            mouseSensitivity * PlayerPrefs.GetFloat("CandyLook.Mouse", 1f),
                            PlayerPrefs.GetFloat("DeadlyJenga.GamepadLookSpeed", 225f), Time.unscaledDeltaTime,
                            zoom, PlayerPrefs.GetFloat("CandyLook.Vertical", .82f));
                        if (SocialLook(walking, equipmentControls, pressed || held))
                        {
                            Orbiting = true;
                            LookDelta = delta;
                        }
                        else
                        {
                            transform.Rotate(0, delta.x, 0);
                            float invertLook = PlayerPrefs.GetInt("SurvivorVR.InvertLookY", 0) != 0 ? -1f : 1f;
                            pitch = Mathf.Clamp(pitch - delta.y * invertLook, -85, 85);
                            viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
                        }
                    }
                }
            }
            else ResetVRJump();
            if (!desktopInput || GodModeEnabled || !Alive || Sinking || Vaulting || Climbing)
            {
                queuedJumpUntil = 0;
                if (!desktopInput) desktopFov = 0;
            }
            if(GodModeEnabled)
            {
                MoveDeveloperFlight(walking,held,sprintHeld,Time.deltaTime);
                return;
            }
            var equipped=equipmentControls?.Equipment;
            bool flyingSuit=!externallyDriven&&equipped?.kind==EquipmentKind.PoweredArmor&&equipped.drawn;
            if(flyingSuit){ResetVRJump();pressed=held=false;walking=Vector2.zero;}
            UpdateSprintToggle(sprintInput&&Alive&&!Vaulting&&!Sinking&&modeRules?.downed!=true,
                sprintClick,sprintHeld);
            UpdatePunch();
            bool canQueue = desktopInput && !flyingSuit && Alive && !Sinking && !Climbing && !Vaulting &&
                modeRules?.canJump != false && Time.deltaTime > 0;
            if (!canQueue) queuedJumpUntil = 0;
            else if (pressed && !Grounded && verticalSpeed < 0) queuedJumpUntil = Time.time + .1f;
            Simulate(walking, pressed, Time.deltaTime,held);
            if (Climbing || Vaulting || verticalSpeed > 0 || Sinking) queuedJumpUntil = 0;
        }

        bool SocialLook(Vector2 move, CandyEquipment gear, bool jumping)
        {
            var session = Services.Session;
            if (!viewCamera || viewCamera.enabled || session?.ActiveCamera != viewCamera ||
                session.MenuOpen || session.PlayingHand || InputSuspended || gear?.Practicing == true ||
                gear?.Equipment?.drawn == true || GodModeEnabled || EmoteActive) return false;

            // The two city visits own their world query. A live match owns a separate map.
            bool visit = session is ILobbyMatchVisitControls { VisitingLobby: true };
            if (!(session is ILobbyControls) && !visit &&
                (!(session is IWorldQuery) || session.Demo != null || MatchRuntime.Current != null)) return false;
            if (Mouse.current?.middleButton.isPressed == true || DesktopGamepad.Current?.dpad.left.isPressed == true)
                return true;
            return !visit && Grounded && !jumping && !Climbing && !Vaulting && !Sliding &&
                !Sprinting && move.sqrMagnitude <= .16f && Capsule.velocity.sqrMagnitude < 4.41f;
        }

        public void Teleport(Vector3 feet, Quaternion rotation)
        {
            UpdateSpectatorParticipation();
            Capsule.enabled = false; transform.SetPositionAndRotation(feet, rotation);
            Physics.SyncTransforms(); Capsule.enabled = !spectatorPhysicsSuspended; Physics.SyncTransforms();
            iceVelocity = Vector3.zero; verticalSpeed = 0; Grounded = false; Vaulting = false; jumped = false; support = null; slopeVelocity = Vector3.zero; GroundNormal = Vector3.up;
            waveCarryUntil = 0;
            queuedJumpUntil = desktopFov = 0;
            ClearSprint();lastGrounded = -100; ActionStatus = "Spawned on top";
            ResetClimb(true);
            ResetVRJump();
            SetSinking(false); punchHandReady = false;peakFallSpeed=0;
            LandedAt = float.NegativeInfinity;
        }
        internal bool WalkingBlockedByContact { get; private set; }

        public void Simulate(Vector2 input, bool jumpPressed, float dt,bool climbHeld=false)
        {
            WalkingBlockedByContact = false;
            if (UpdateSpectatorParticipation() || dt <= 0 || !Capsule.enabled) return;
            RefreshCapsuleLayers();
            RecoverUnifiedOverlap();
            peakFallSpeed=Mathf.Max(peakFallSpeed,-verticalSpeed);
            using (MotorSyncMarker.Auto()) Physics.SyncTransforms();
            if(Vaulting&&(InputSuspended||!externallyDriven&&!vrInputFocused))
            {
                Vaulting=false;vaultSurface=null;vaultTime=0;ClearSprint();ActionStatus="Vault cancelled";
            }
            bool climbToggle = !externallyDriven && PlayerPrefs.GetInt("SurvivorVR.ClimbToggle", 0) != 0;
            bool canClimbNow = (climbHeld || (climbToggle && (jumpPressed || toggleClimbActive))) && !InputSuspended && !CarryingFlag && (modeRules?.canClimb ?? true);
            if (ManualVRClimb || !Sinking || Vaulting || InputSuspended || !Alive || !externallyDriven && !vrInputFocused)
                sinkVaultPending = false;
            else if (jumpPressed && canClimbNow && climbingEnabled)
            {
                // A held press gets a chance to latch. A tap uses the standing escape vault on release.
                sinkVaultPending = true;
                jumpPressed = false;
            }
            else if (sinkVaultPending && !climbHeld)
            {
                sinkVaultPending = false;
                jumpPressed = true;
            }
            if (!LessonClimb && LessonVault && ManualVRClimb && !Vaulting && Alive && !InputSuspended && vrInputFocused &&
                modeRules?.canVault!=false && (HybridXRInput.GripPressed(true) || HybridXRInput.GripPressed(false)) && TryGripVaultAssist()) return;
            if (LessonClimb && (ManualVRClimb ? UpdateGripClimb(dt) : UpdateClimb(Vector2.ClampMagnitude(input,1),canClimbNow,dt,jumpPressed,climbToggle)))
            {
                sinkVaultPending = false;
                return;
            }
            if (Vaulting) { ClearSprint();AdvanceVault(dt); return; }
            if (support && Grounded)
            {
                Vector3 next = support.TransformPoint(supportLocal);
                Vector3 carry = next - supportWorld;
                if (carry.magnitude < 2) MoveCapsule(carry);
            }
            ProbeGround();
            ApplyFallImpact();
            if (Grounded)
            {
                // Consume a tap only on actual ground, after the normal climb and vault checks.
                if (!externallyDriven && !IsVR && !InputSuspended && queuedJumpUntil > Time.time)
                    jumpPressed = true;
                queuedJumpUntil = 0;
                lastGrounded = Time.time; jumped = false;
                if (verticalSpeed < 0) verticalSpeed = -1;
            }
            if(Sinking||InputSuspended||externallyDriven||!vrInputFocused||!Alive)ClearSprint();
            if (jumpPressed)
            {
                if (!Sinking && (modeRules==null||modeRules.canJump) && !jumped && (Grounded || Time.time - lastGrounded < .07f))
                {
                    verticalSpeed = Mathf.Sqrt(2 * gravity * EffectiveJumpHeight); Grounded = false;
                    jumped = true; support = null; airborneSince = Time.time; ActionStatus = "Jump";
                }
                else if ((!ManualVRClimb || !LessonClimb) && (Sinking || !Grounded && Time.time - airborneSince > .06f) && TryStartVault()) return;
                else ActionStatus = "No reachable ledge â€” no double jump";
            }
            if (SprintRequested && !SprintHold && Time.time >= hoverUntil && Grounded)
            {
                if (input.sqrMagnitude < .04f || input.y < .08f)
                    ClearSprint();
            }
            Sprinting=CanSprint(input);
            Vector3 forward = MovementForward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            input = Vector2.ClampMagnitude(input, 1);
            Vector3 movement=(forward*input.y+right*input.x)*(IsVR&&!externallyDriven?vrWalkSpeed:walkSpeed);
            if(Sprinting)movement*=SprintMultiplier;
            movement *= PowerupSpeedMultiplier * movementMultiplier * (Sinking&&(modeRules==null||!modeRules.sinking) ? .16f : 1);
            float slip=DisasterStates.Slipperiness;
            if(slip>0)
            {
                iceVelocity=Vector3.MoveTowards(iceVelocity,movement,Mathf.Lerp(6,1.6f,slip)*dt);
                if(Grounded)iceVelocity+=Vector3.ProjectOnPlane(Vector3.down,GroundNormal)*gravity*slip*dt;
                iceVelocity=Vector3.ClampMagnitude(iceVelocity,12);movement=iceVelocity;
            }
            else iceVelocity=movement;
            if(Grounded)
            {
                float steepness=Mathf.SmoothStep(0,1,Mathf.InverseLerp(slopeGripAngle,slopeSupportAngle,GroundAngle));
                Vector3 downhill=Vector3.ProjectOnPlane(Vector3.down,GroundNormal).normalized;
                movement=Vector3.ProjectOnPlane(movement,GroundNormal);
                // Preserve control across the slope, gradually reduce uphill traction.
                float uphill=Vector3.Dot(movement,-downhill);
                if(uphill>0)movement+=downhill*(uphill*steepness*.85f);
                float traction = steepness > .001f ? slopeSlideAcceleration : 24;
                // Repeated wave pushes need to survive ground traction between physics ticks.
                if (Time.time < waveCarryUntil) traction = Mathf.Min(traction, 1.5f);
                slopeVelocity=Vector3.MoveTowards(Vector3.ProjectOnPlane(slopeVelocity,GroundNormal),downhill*(slopeSlideSpeed*steepness),traction*dt);
                if(steepness>.05f)ActionStatus="Sliding â€” jump to escape";
            }
            else
            {
                slopeVelocity=Vector3.MoveTowards(Vector3.ProjectOnPlane(slopeVelocity,Vector3.up),Vector3.zero,1.5f*dt);
            }
            float effectiveGravity=gravity*DisasterGravity(out float fallLimit);
            if(Time.time<hoverUntil){effectiveGravity=0;slopeVelocity=hoverVelocity;verticalSpeed=hoverVertical;}
            if(verticalSpeed < -fallLimit)verticalSpeed=-fallLimit;
            if(!float.IsPositiveInfinity(fallLimit))peakFallSpeed=Mathf.Min(peakFallSpeed,fallLimit);
            float fall = verticalSpeed * dt - .5f * effectiveGravity * dt * dt;
            Vector3 preMovePos = transform.position;
            var flags = MoveCapsule((movement+slopeVelocity)*dt + Vector3.up * fall);
            Vector3 actualMoved = transform.position - preMovePos; actualMoved.y = 0;
            if (Grounded && (flags & CollisionFlags.Sides) != 0)
            {
                var intended = Vector3.ProjectOnPlane(movement + slopeVelocity, Vector3.up) * dt;
                if (intended.sqrMagnitude > .000001f)
                    WalkingBlockedByContact = Vector3.Dot(actualMoved, intended) < intended.sqrMagnitude * .2f;
            }
            float actualSpeed = actualMoved.magnitude / Mathf.Max(dt, .0001f);
            if (Grounded && Sprinting && input.y > .3f && actualSpeed < .4f && movement.sqrMagnitude > 1f && Time.time >= hoverUntil)
            {
                sprintStuckTimer += dt;
                if (sprintStuckTimer > .35f) { ClearSprint(); sprintStuckTimer = 0; }
            }
            else sprintStuckTimer = 0;
            verticalSpeed = Mathf.Max(-fallLimit,verticalSpeed-effectiveGravity*dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
            if ((flags & CollisionFlags.Below) != 0 && verticalSpeed < 0) verticalSpeed = -1;
            ProbeGround();
            ApplyFallImpact();
        }
        readonly RaycastHit[] groundContacts=new RaycastHit[24];
        static readonly Vector3[] supportProbes={Vector3.zero,Vector3.right,Vector3.left,Vector3.forward,Vector3.back,
            new Vector3(1,0,1).normalized,new Vector3(-1,0,1).normalized,new Vector3(1,0,-1).normalized,new Vector3(-1,0,-1).normalized};
        bool SupportFace(ref RaycastHit hit,Vector3 feet,int mask,float minGap,float maxGap,float minimumNormalY)
        {
            if(Physics.Raycast(hit.point+Vector3.up*(.06f*playerScale),Vector3.down,out var face,.12f*playerScale,mask,QueryTriggerInteraction.Ignore)&&face.collider==hit.collider)hit=face;
            float gap=feet.y-hit.point.y;
            return gap>=minGap && gap<=maxGap && hit.normal.y>=minimumNormalY;
        }
        void ProbeGround()
        {
            using var measure = ProbeGroundMarker.Auto();
            bool wasGrounded=Grounded;
            if(verticalSpeed>0)
            {
                // An ascending motor cannot claim support, including while directly above a ledge.
                Grounded=false;support=null;StandingSurface=null;
                if(wasGrounded)airborneSince=Time.time;
                return;
            }
            Vector3 feet=Feet;
            float radius=Capsule.radius,skin=Capsule.skinWidth;
            float minGap=-(radius+skin*2),gapLimit=.12f*playerScale+skin*2;
            float minimumNormalY=Mathf.Cos(slopeSupportAngle*Mathf.Deg2Rad);
            int mask=TraversalCollision.Mask;
            int count=Physics.SphereCastNonAlloc(feet+Vector3.up*(radius+.14f*playerScale),radius*.9f,Vector3.down,groundContacts,.24f*playerScale,mask,QueryTriggerInteraction.Ignore);
            bool contact=false;RaycastHit hit=default;float best=float.NegativeInfinity;
            for(int i=0;i<count;i++)
            {
                var candidate=groundContacts[i];if(!SupportFace(ref candidate,feet,mask,minGap,gapLimit,minimumNormalY))continue;
                float score=candidate.normal.y-Mathf.Abs(feet.y-candidate.point.y);
                if(score>best){best=score;hit=candidate;contact=true;}
            }
            // The rounded base can touch a lip outside the smaller sphere probe.
            if(!contact&&verticalSpeed<=0&&(count>0||Capsule.isGrounded||Physics.CheckSphere(feet+Vector3.up*radius,radius+gapLimit,mask,QueryTriggerInteraction.Ignore)))
            {
                float lift=radius+skin*2+.05f*playerScale;
                for(int i=0;i<supportProbes.Length;i++)
                {
                    Vector3 offset=supportProbes[i]*(radius*.95f+skin);
                    if(!Physics.Raycast(feet+offset+Vector3.up*lift,Vector3.down,out var candidate,lift+gapLimit,mask,QueryTriggerInteraction.Ignore)||!SupportFace(ref candidate,feet,mask,minGap,gapLimit,minimumNormalY))continue;
                    if(!contact||candidate.normal.y>hit.normal.y){hit=candidate;contact=true;}
                    if(hit.normal.y>.999f)break;
                }
            }
            Grounded=verticalSpeed<=0&&contact;
            if(Grounded)
            {
                // The collider's own transform: block surface copies share one body that never moves.
                GroundNormal=hit.normal;support=hit.collider.transform;supportLocal=support.InverseTransformPoint(feet);supportWorld=support.TransformPoint(supportLocal);
            }
            else{support=null;if(wasGrounded)airborneSince=Time.time;}
            StandingSurface=Grounded?hit.collider:null;
        }
        Vector3 Feet => transform.TransformPoint(Capsule.center) - Vector3.up * Capsule.height / 2;

        public bool TryFindLedge(out RaycastHit top, out Vector3 target,Vector3? facingOverride=null)
            => TryFindLedge(out top, out target, facingOverride ?? viewCamera.transform.forward, null, .08f, ReachableVaultRise);

        bool TryFindLedge(out RaycastHit top, out Vector3 target, Vector3 heading, Collider requiredFace, float minRise, float maxRise)
        {
            Vector3 forward = Vector3.ProjectOnPlane(heading, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            int samples = vaultDetectionWidth > .001f ? 5 : 1;
            for (int i = 0; i < samples; i++)
            {
                float offset = i == 0 ? 0 : ((i + 1) / 2) * (i % 2 == 1 ? -1 : 1) * Mathf.Clamp(vaultDetectionWidth, 0, 1.5f) * .25f;
                if (FindLedgeFrom(Feet, forward, right * offset, out top, out target, requiredFace, minRise, maxRise)) return true;
            }
            top = default; target = default; return false;
        }

        float ReachableVaultRise => Sinking
            ? Mathf.Max(vaultMaxRise, Mathf.Min(Services.World?.StepHeight ?? vaultMaxRise, StandingHeight + vaultMaxRise))
            : vaultMaxRise;

        bool FindLedgeFrom(Vector3 feet, Vector3 forward, Vector3 offset, out RaycastHit top, out Vector3 target)
            => FindLedgeFrom(feet, forward, offset, out top, out target, null, .08f, ReachableVaultRise);

        bool FindLedgeFrom(Vector3 feet, Vector3 forward, Vector3 offset, out RaycastHit top, out Vector3 target,
            Collider requiredFace, float minRise, float maxRise)
        {
            top = default; target = default;
            if (forward.sqrMagnitude < .1f || maxRise < minRise) return false;
            // Sinking removes the jump that normally lifts us into reach of the first course.
            // Look for a solid vertical face first: empty air is never a vault target.
            for (float probeHeight = .12f; probeHeight <= 1.15f; probeHeight += .25f)
            {
                if (!Physics.Raycast(feet + offset + Vector3.up * probeHeight, forward, out var face,
                    vaultReach, TraversalCollision.Mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(face.normal.y) > .35f) continue;
                if (requiredFace && face.collider != requiredFace) continue;
                Vector3 inside = face.point + forward * (Capsule.radius + Mathf.Clamp(vaultLandingDepth, .04f, .6f));
                Vector3 above = new Vector3(inside.x, feet.y + maxRise + .15f, inside.z);
                if (!Physics.Raycast(above, Vector3.down, out top, maxRise + .3f, TraversalCollision.Mask, QueryTriggerInteraction.Ignore)
                    || top.collider != face.collider || top.normal.y < .85f) continue;
                float rise = top.point.y - feet.y;
                if (rise < minRise || rise > maxRise) continue;
                float clearance=.04f+Mathf.Clamp01(1-top.normal.y)*Capsule.radius;
                Vector3 destinationFeet = top.point + Vector3.up * clearance;
                if (!ClearCapsule(destinationFeet)) continue;
                // Check both lift and traverse segments, including low ceilings.
                Vector3 lifted = new Vector3(feet.x, destinationFeet.y, feet.z);
                if (!ClearPath(feet + Vector3.up * .04f, lifted) || !ClearPath(lifted, destinationFeet)) continue;
                target = destinationFeet - (Feet - transform.position);
                candidateGrip=new Vector3(face.point.x,top.point.y,face.point.z);candidateNormal=top.normal;candidateForward=forward;
                if(!TraversalCollision.Unified&&Climbables.TryGet(top.collider,out var owner)&&owner.Visual)
                {
                    float maxY=float.NegativeInfinity;
                    owner.Visual.GetComponentsInChildren(vaultMeshes);
                    foreach(var mesh in vaultMeshes)
                    {
                        if(!mesh.sharedMesh)continue;
                        var bounds=mesh.sharedMesh.bounds;var matrix=owner.Anchor.worldToLocalMatrix*mesh.transform.localToWorldMatrix;
                        for(int i=0;i<8;i++)maxY=Mathf.Max(maxY,matrix.MultiplyPoint3x4(bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))).y);
                    }
                    if(!float.IsNegativeInfinity(maxY))
                    {var box=owner.Anchor.GetComponent<BoxCollider>();if(box)candidateGrip+=top.normal*((maxY-box.center.y-box.size.y*.5f)*owner.Anchor.lossyScale.y);}
                }
                return true;
            }
            return false;
        }
        bool ClearCapsule(Vector3 feet)
        {
            float r = Capsule.radius * .95f;
            return !Physics.CheckCapsule(feet + Vector3.up * (r + .03f), feet + Vector3.up * (Capsule.height - r),
                r, TraversalCollision.Mask, QueryTriggerInteraction.Ignore);
        }
        bool ClearPath(Vector3 start, Vector3 end)
        {
            Vector3 delta = end - start; float r = Capsule.radius * .95f;
            return delta.magnitude < .001f || !Physics.CapsuleCast(start + Vector3.up * (r + .03f),
                start + Vector3.up * (Capsule.height - r), r, delta.normalized, delta.magnitude,
                TraversalCollision.Mask, QueryTriggerInteraction.Ignore);
        }
        public bool TryStartVault()
        {
            if (!LessonVault || !isActiveAndEnabled || !Capsule || !Capsule.enabled || InputSuspended || (modeRules!=null&&!modeRules.canVault) || (Grounded && !Sinking) || Vaulting || !TryFindLedge(out var hit, out var destination)) return false;
            BeginVault(hit,destination);return true;
        }
        public bool TryGetVaultTarget(out Collider surface, out Vector3 edgePoint, out Vector3 landingPoint)
        {
            surface = null; edgePoint = landingPoint = default;
            if (!LessonVault || (modeRules!=null&&!modeRules.canVault) || !isActiveAndEnabled || !Capsule || !Capsule.enabled || InputSuspended || (Grounded && !Sinking) || Vaulting || Climbing
                || (!Sinking && (Time.time - airborneSince <= .06f || (!jumped && Time.time - lastGrounded < .07f)))) return false;
            if (!TryFindLedge(out var hit, out var destination)) return false;
            surface = hit.collider; edgePoint = candidateGrip; landingPoint = destination + (Feet - transform.position);
            return true;
        }
        void BeginVault(RaycastHit hit,Vector3 destination)
        {
            vaultSurface = hit.transform; vaultLocal = vaultSurface.InverseTransformPoint(destination);
            vaultGripLocal=vaultSurface.InverseTransformPoint(candidateGrip);
            vaultNormalLocal=vaultSurface.InverseTransformDirection(candidateNormal);vaultForwardLocal=vaultSurface.InverseTransformDirection(candidateForward);
            vaultStart = transform.position; vaultLastDestination=destination; vaultObstructed=0; vaultTime = 0; Vaulting = true; verticalSpeed = 0;
            peakFallSpeed=0;
            support = null; ActionStatus = "Vault"; VaultCount++;
        }
        public bool TryGetVaultGrip(bool left,out Pose grip)
        {
            grip=default;if(!Vaulting||!vaultSurface)return false;
            Vector3 normal=vaultSurface.TransformDirection(vaultNormalLocal).normalized,forward=vaultSurface.TransformDirection(vaultForwardLocal).normalized;
            Vector3 right=Vector3.Cross(normal,forward).normalized;
            Vector3 point=vaultSurface.TransformPoint(vaultGripLocal)+right*(left?-.14f:.14f)*playerScale+forward*Mathf.Max(.14f,Capsule.radius+.04f)+normal*(.025f*playerScale);
            grip=new Pose(point,Quaternion.LookRotation(forward,normal));return true;
        }
        Vector3 vaultLastDestination;
        float vaultObstructed;
        void AdvanceVault(float dt)
        {
            if(UpdateSpectatorParticipation()||!Capsule.enabled)return;
            if (!vaultSurface || Vector3.Angle(vaultSurface.TransformDirection(vaultNormalLocal), Vector3.up) > 32)
            { Vaulting = false; ActionStatus = "Ledge moved â€” vault cancelled"; return; }
            Vector3 end = vaultSurface.TransformPoint(vaultLocal);
            Vector3 surfaceMotion=end-vaultLastDestination;
            vaultLastDestination=end;
            if(surfaceMotion.sqrMagnitude>.45f*.45f){Vaulting=false;return;}
            vaultStart+=surfaceMotion;
            if(Vector3.Distance(end,vaultStart)>3){Vaulting=false;return;}
            if(!ClearCapsule(end+(Feet-transform.position)))
            {
                vaultObstructed+=dt;
                if(vaultObstructed>.10f){Vaulting=false;ActionStatus="Landing blocked";}
                return;
            }
            vaultObstructed=0;
            vaultTime += dt;
            float t = Mathf.Clamp01(vaultTime / ActiveVaultDuration);
            // Lift above the lip first, then move across it. CharacterController sweeps every step.
            Vector3 lifted = new Vector3(vaultStart.x, Mathf.Max(vaultStart.y, end.y) + .1f, vaultStart.z);
            bool localVR=IsVR&&!externallyDriven;
            float preparation=localVR?.06f:.18f,liftEnd=localVR?.62f:.65f;
            Vector3 desired=t<preparation?vaultStart:t<liftEnd?Vector3.Lerp(vaultStart,lifted,Mathf.SmoothStep(0,1,(t-preparation)/(liftEnd-preparation))):
                Vector3.Lerp(lifted,end,Mathf.SmoothStep(0,1,(t-liftEnd)/(1-liftEnd)));
            MoveCapsule(desired - transform.position);
            if (t >= 1) { Vaulting = false; verticalSpeed = -1; ActionStatus = Vector3.Distance(transform.position,end)<.12f?"Vault complete":"Vault blocked â€” movement stopped";ProbeGround(); }
        }
    }
}
