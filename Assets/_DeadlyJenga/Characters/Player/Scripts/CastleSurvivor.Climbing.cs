using UnityEngine;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastlePrototype
{
    public sealed partial class CastleSurvivor
    {
        [Header("Short scramble / cling")]
        public bool climbingEnabled=true;
        public float climbSpeed=1.8f;
        [Tooltip("Stamina capacity in effort units. At default drain, one unit is one second of moving climb.")]
        [Min(.2f)] public float climbGripSeconds=12;
        [Tooltip("Normalized recovery speed: .65 restores 65% per second with the linear curve. Zero disables recovery.")]
        [Min(0)] public float climbRecoveryPerSecond=.65f;
        [Tooltip("Maximum nearby seam search in human-scale metres; scaled with the player. Never bridges empty space without finding a real face.")]
        public float climbSeamReach=.35f;
        [Tooltip("Fast falling, spinning and violently accelerated blocks break grip.")]
        public float climbBreakSpeed=5.5f,climbBreakFallSpeed=2.5f,climbBreakSpin=1.8f,climbBreakAcceleration=22;
        public bool Climbing { get; private set; }
        // Leave off for normal play. Stamina validation can enable it on its test survivor.
        public bool ClimbStaminaEnabled { get; set; }
        float EffectiveClimbDrain => ClimbStaminaEnabled ? Mathf.Max(0, climbDrainPerSecond) : 0f;
        bool UnlimitedClimbStamina => !ClimbStaminaEnabled || PowerupUnlimitedStamina;
        public float GripRemaining { get; private set; }=1;
        public float ClimbProgress=>Mathf.Clamp01(climbElapsed/.14f);
        public Vector3 ClimbNormal=>climbNormal;
        IClimbable climbBlock;
        Rigidbody climbBody;
        Collider climbCollider;
        Vector3 climbNormal,climbLocalFeet,climbWorldFeet,climbPointVelocity,climbLastVelocity;
        Quaternion climbLastRotation;
        float climbHold,climbCooldown,climbElapsed,climbGroundRest,climbGait,climbStun,climbFaceMissing;
        bool climbMustRelease,toggleClimbActive;
        readonly Vector3[] climbHandLocal=new Vector3[2];
        readonly Vector3[] climbHandFrom=new Vector3[2];
        readonly float[] climbHandReach=new float[2];
        int climbMovingHand=-1;
        Vector3 vrClimbVelocity;
        [Min(.1f)] public float vrClimbAcceleration=10f;
        Vector3 gripMoveVelocity;
        [Header("VR climb tuning")]
        [Min(.01f)] public float vrGripReach = .12f;
        [Min(0f)] public float vrGripBuffer = .18f;
        [Range(0f, .15f)] public float vrReleaseSmoothing = .04f;
        [Min(0f)] public float vrReleaseScale = 2.5f;
        public bool vrGripVaultAssist = true;

        const string ClimbPreferencePrefix = "SurvivorVR.Climb.";
        void RestoreClimbTuning()
        {
            vrGripReach = PlayerPrefs.GetFloat(ClimbPreferencePrefix + "Reach", vrGripReach);
            vrGripBuffer = PlayerPrefs.GetFloat(ClimbPreferencePrefix + "Buffer", vrGripBuffer);
            vrReleaseSmoothing = PlayerPrefs.GetFloat(ClimbPreferencePrefix + "Smoothing", vrReleaseSmoothing);
            vrGripVaultAssist = PlayerPrefs.GetInt(ClimbPreferencePrefix + "VaultAssist", vrGripVaultAssist ? 1 : 0) != 0;
            useArClimb = ArClimbSaved;
        }

        // Keep the preference key so existing Simple Jump choices survive the menu rename.
        public const string ArClimbPreference = ClimbPreferencePrefix + "UseArClimb";
        public static bool ArClimbSaved => PlayerPrefs.GetInt(ArClimbPreference, 1) != 0;
        public static bool UsesGripClimb(bool arClimb, bool vr, bool externallyDriven) => arClimb && vr && !externallyDriven;
        bool useArClimb;
        public bool UseArClimb => useArClimb;
        public void SetUseArClimb(bool value)
        {
            PlayerPrefs.SetInt(ArClimbPreference, value ? 1 : 0);
            PlayerPrefs.Save();
            if (useArClimb == value) return;
            if (Climbing) ReleaseClimb("Climb mode changed", false);
            sinkVaultPending = toggleClimbActive = false;
            climbHold = 0;
            ResetVRJump();
            for (int side = 0; side < 2; side++)
            {
                gripPressUntil[side] = float.NegativeInfinity;
                gripWasHeld[side] = VrClimbGripHeld(side == 0);
            }
            useArClimb = value;
        }

        internal bool WeaponAvailableDuringTraversal(EquipmentState state, bool handLeft) =>
            !Vaulting && (!Climbing || ManualVRClimb && !heldFaces[handLeft ? 0 : 1] &&
                CanUseClimbHand(state, !handLeft, checkHolstered: true));

        int drivingGrip = -1;
        readonly float[] gripPressUntil = new float[2];
        bool ManualVRClimb => UsesGripClimb(useArClimb || InLesson, IsVR, externallyDriven);
        readonly Collider[] gripContacts = new Collider[32];
        readonly Collider[] heldFaces = new Collider[2];
        readonly Vector3[] localGrip = new Vector3[2];
        readonly bool[] gripWasHeld = new bool[2];

        static bool CanUseClimbHand(EquipmentState state, bool left, bool checkHolstered = false)
        {
            if (state == null || (!state.drawn && !checkHolstered) || state.kind < EquipmentKind.Blaster) return true;
            if (state.kind is EquipmentKind.PoweredArmor or EquipmentKind.DualUzi or EquipmentKind.Chainsaw or EquipmentKind.LaserClaws ||
                EquipmentSpecifications.Get(state.kind).twoHanded) return false;
            return state.leftHanded != left;
        }

        bool AllowsGrip(IClimbable block)
        {
            return block.CanClimb && block.Grip > 0 && (ClimbPermission == null || ClimbPermission(block)) &&
                (MatchRuntime.Current == null || MatchRuntime.Current.CanClimb(gameObject, block));
        }

        Collider FindGrip(Vector3 palm)
        {
            float radius = vrGripReach * playerScale;
            int count = Physics.OverlapSphereNonAlloc(palm, radius, gripContacts, ClimbMask, QueryTriggerInteraction.Ignore);
            Collider nearest = null;
            Collider meshContact = null;
            float best = radius * radius;
            for (int i = 0; i < count; i++)
            {
                var face = gripContacts[i];
                if (!Climbables.TryGet(face, out var block) || !AllowsGrip(block)) continue;
                if (face is MeshCollider { convex: false })
                {
                    // The overlap already confirmed reach. ClosestPoint rejects concave meshes.
                    if (!meshContact) meshContact = face;
                    continue;
                }
                float distance = (face.ClosestPoint(palm) - palm).sqrMagnitude;
                if (distance > best) continue;
                nearest = face;
                best = distance;
            }
            return nearest ? nearest : meshContact;
        }

        bool GripWithinReach(Collider face, Vector3 palm, float radius)
        {
            if (face is not MeshCollider { convex: false })
                return (face.ClosestPoint(palm) - palm).sqrMagnitude <= radius * radius;

            int count = Physics.OverlapSphereNonAlloc(palm, radius, gripContacts, ClimbMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (gripContacts[i] == face) return true;
            return false;
        }

        bool VrClimbGripHeld(bool left)
        {
            if (HybridXRInput.ControllerTracked(left)) return HybridXRInput.GripHeld(left);
            return candyTracking && (left ? candyTracking.LeftPinching : candyTracking.RightPinching);
        }

        bool UpdateGripClimb(float dt)
        {
            bool unlimitedStamina = UnlimitedClimbStamina;
            if (unlimitedStamina) GripRemaining = 1;
            climbCooldown = Mathf.Max(0, climbCooldown - dt);
            climbStun = Mathf.Max(0, climbStun - dt);
            bool allowed = Alive && climbingEnabled && !CarryingFlag && modeRules?.canClimb != false &&
                !Vaulting && !InputSuspended && vrInputFocused && !trackingRebase && candyTracking;
            var equipment = GetComponent<CandyEquipment>()?.Equipment;
            int previousDriver = drivingGrip;
            bool releasedDrivingGrip = false;
            Vector3 correction = Vector3.zero;
            bool tryAssist = false;
            for (int side = 0; side < 2; side++)
            {
                bool left = side == 0;
                bool held = VrClimbGripHeld(left);
                bool pressed = held && !gripWasHeld[side];
                gripWasHeld[side] = held;
                var hand = candyTracking ? candyTracking.WorldHand(left) : default;
                if (!held && side == previousDriver && allowed && hand.tracked &&
                    CanUseClimbHand(equipment, left) && HybridXRInput.ControllerTracked(left))
                {
                    var releasedFace = heldFaces[side];
                    releasedDrivingGrip = releasedFace && releasedFace.enabled && releasedFace.gameObject.activeInHierarchy &&
                        Climbables.TryGet(releasedFace, out var releasedBlock) && AllowsGrip(releasedBlock);
                }
                if (!held || !allowed || !hand.tracked || !CanUseClimbHand(equipment, left))
                {
                    gripPressUntil[side] = float.NegativeInfinity;
                    heldFaces[side] = null;
                    continue;
                }
                if (pressed) gripPressUntil[side] = Time.time + vrGripBuffer;
                if (!heldFaces[side] && (pressed || Time.time < gripPressUntil[side]) && climbCooldown <= 0 && climbStun <= 0 && (Climbing || GripRemaining >= .12f))
                {
                    heldFaces[side] = FindGrip(hand.position);
                    if (heldFaces[side])
                    {
                        drivingGrip = side;
                        gripMoveVelocity = Vector3.zero;
                        gripPressUntil[side] = float.NegativeInfinity;
                        localGrip[side] = heldFaces[side].transform.InverseTransformPoint(hand.position);
                    }
                    else if (pressed) tryAssist = true;
                }
            }
            // The newest grip drives the body. Rebase the other hand when it takes over.
            for (int attempt = 0; drivingGrip >= 0 && attempt < 2; attempt++)
            {
                int side = drivingGrip;
                var face = heldFaces[side];
                if (face && face.enabled && face.gameObject.activeInHierarchy &&
                    Climbables.TryGet(face, out var block) && AllowsGrip(block))
                {
                    var hand = candyTracking.WorldHand(side == 0);
                    if (attempt > 0)
                    {
                        localGrip[side] = face.transform.InverseTransformPoint(hand.position);
                        gripMoveVelocity = Vector3.zero;
                    }
                    Vector3 anchor = face.transform.TransformPoint(localGrip[side]);
                    bool newSupport = climbCollider != face;
                    climbCollider = face;
                    climbBlock = block;
                    climbBody = block.Body;
                    climbPointVelocity = climbBody ? climbBody.GetPointVelocity(anchor) : Vector3.zero;
                    correction = anchor - hand.position;
                    if (!UnsafeClimb(climbPointVelocity, dt, newSupport) && correction.magnitude <= .55f * playerScale &&
                        (attempt == 0 || GripWithinReach(face, hand.position, .20f * playerScale)))
                    {
                        climbLastVelocity = climbPointVelocity;
                        climbLastRotation = block.Anchor.rotation;
                        break;
                    }
                }
                heldFaces[side] = null;
                drivingGrip = heldFaces[1-side] ? 1-side : -1;
            }
            if (drivingGrip < 0)
            {
                if (Climbing)
                {
                    Vector3 lastMoveVelocity = gripMoveVelocity * vrReleaseScale;
                    ReleaseClimb("Released grip", false);
                    if (releasedDrivingGrip)
                    {
                        // Capsule displacement already includes the wall's motion and collision response.
                        verticalSpeed = lastMoveVelocity.y;
                        slopeVelocity = Vector3.ProjectOnPlane(lastMoveVelocity, Vector3.up);
                        climbCooldown = 0f;
                    }
                }
                if (tryAssist && LessonVault && vrGripVaultAssist && modeRules?.canVault != false && TryGripVaultAssist())
                    return true;
                RecoverGrip(dt);
                return false;
            }
            Climbing = true;
            climbNormal = Vector3.zero;
            support = null;
            Grounded = false;
            verticalSpeed = 0;
            slopeVelocity = Vector3.zero;
            climbGroundRest = 0;
            climbElapsed += dt;
            ClearSprint();
            Vector3 beforeMove = transform.position;
            MoveCapsule(correction);
            if (!Climbing) return false;
            Vector3 stepVelocity = (transform.position - beforeMove) / dt;
            float sampleWeight = vrReleaseSmoothing > 0f ? 1f - Mathf.Exp(-dt / vrReleaseSmoothing) : 1f;
            gripMoveVelocity = Vector3.Lerp(gripMoveVelocity, stepVelocity, sampleWeight);
            if (!unlimitedStamina)
                GripRemaining = 1 - CastleStaminaCurve.Advance(1 - GripRemaining,
                    dt * EffectiveClimbDrain / Mathf.Max(.2f, climbGripSeconds), climbDrainCurve, climbDrainDegree);
            ActionStatus = "Climbing";
            if (GripRemaining > 0)
            {
                if (LessonVault && stepVelocity.y > .03f * playerScale && modeRules?.canVault != false)
                {
                    Vector3 anchor = climbCollider.transform.TransformPoint(localGrip[drivingGrip]);
                    Vector3 intoWall = anchor - Feet;
                    float waist = StandingHeight * .45f;
                    float chest = Mathf.Min(StandingHeight * .72f, ReachableVaultRise);
                    if (TryFindLedge(out var top, out var destination, intoWall, climbCollider, waist, chest))
                        return FinishClimbMantle(top, destination);
                }
                return true;
            }
            ReleaseClimb("Grip exhausted", true);
            return false;
        }

        bool TryGripVaultAssist()
        {
            if (!viewCamera) return false;
            Vector3 forward = Vector3.ProjectOnPlane(viewCamera.transform.forward, Vector3.up).normalized;
            float reach = Capsule.radius + Capsule.skinWidth + .10f * playerScale;
            Vector3 shins = Feet + Vector3.up * (.24f * playerScale);
            if (!Physics.Raycast(shins, forward, out var wall, reach, ClimbMask, QueryTriggerInteraction.Ignore) ||
                Mathf.Abs(wall.normal.y) > .35f || !Climbables.TryGet(wall.collider, out var block) || !AllowsGrip(block))
                return false;

            return TryFindLedge(out var top, out var destination, -wall.normal, wall.collider, .08f,
                Mathf.Min(StandingHeight * .72f, ReachableVaultRise)) && FinishClimbMantle(top, destination);
        }

        void RecoverGrip(float dt)
        {
            if (Grounded && GroundAngle <= slopeGripAngle && SupportAtRest()) climbGroundRest += dt;
            else climbGroundRest = 0;
            if (climbGroundRest > Mathf.Max(0, climbRecoveryDelay))
                GripRemaining = CastleStaminaCurve.Advance(GripRemaining, Mathf.Max(0, climbRecoveryPerSecond) * dt, climbRecoveryCurve, climbRecoveryDegree);
        }
        void ResetClimb(bool refill)
        {
            drivingGrip = -1;
            gripMoveVelocity = Vector3.zero;
            heldFaces[0] = heldFaces[1] = null;
            Climbing=false;climbBlock=null;climbBody=null;climbCollider=null;toggleClimbActive=false;
            vrClimbVelocity=Vector3.zero;
            climbHold=climbCooldown=climbElapsed=climbGroundRest=climbStun=0;climbMustRelease=false;
            if(refill)GripRemaining=1;
        }
        int ClimbMask=>TraversalCollision.ClimbMask;
        bool ClimbFace(Vector3 origin,Vector3 direction,float distance,out RaycastHit hit)
        {
            if(!Physics.Raycast(origin,direction,out hit,distance,ClimbMask,QueryTriggerInteraction.Ignore))return false;
            float angle=Vector3.Angle(hit.normal,Vector3.up);
            return angle>=55&&angle<=100&&Climbables.TryGet(hit.collider,out var block)&&block.CanClimb&&block.Grip>0&&(ClimbPermission==null||ClimbPermission(block))&&(MatchRuntime.Current==null||MatchRuntime.Current.CanClimb(gameObject,block));
        }
        bool FindClimbFace(Vector3 feet,Vector3 direction,out RaycastHit hit)
        {
            float reach=Capsule.radius+.48f*playerScale;
            bool WithinSeam(RaycastHit candidate)
            {
                if(!Climbing)return true;
                Vector3 lateral=Vector3.Cross(Vector3.up,climbNormal).normalized;
                return Mathf.Abs(Vector3.Dot(candidate.point-Feet,lateral))<=Mathf.Clamp(climbSeamReach,0,.45f)*playerScale+.01f;
            }
            // Probe above the head first so an overhanging next course is found before
            // the capsule hits its underside. Retreat the ray outside a small outset;
            // raycasts beginning inside that next crate otherwise miss its near face.
            for(int i=0;i<3;i++)
            {
                Vector3 origin=feet+Vector3.up*(StandingHeight*(1.08f-i*.23f));
                if(ClimbFace(origin,direction,reach,out hit)&&WithinSeam(hit))return true;
                float retreat=Mathf.Clamp(climbSeamReach,0,.45f)*playerScale;
                if(ClimbFace(origin-direction*retreat,direction,reach+retreat,out hit)&&Vector3.Distance(origin,hit.point)<=reach&&WithinSeam(hit))return true;
            }
            hit=default;return false;
        }
        Vector3 PointVelocity()=>climbBody&&Climbables.Alive(climbBlock)?climbBody.GetPointVelocity(climbBlock.Anchor.TransformPoint(climbLocalFeet)):Vector3.zero;
        bool UnsafeClimb(Vector3 velocity,float dt,bool initial)
        {
            if(!Climbables.Alive(climbBlock)||!climbCollider||!climbCollider.enabled||!climbBlock.CanClimb)return true;
            dt=Mathf.Max(dt,Time.fixedDeltaTime); // Rigidbody samples advance at the physics rate.
            float spin=climbBody?climbBody.angularVelocity.magnitude:0;
            if(!initial)spin=Mathf.Max(spin,Quaternion.Angle(climbLastRotation,climbBlock.Anchor.rotation)*Mathf.Deg2Rad/Mathf.Max(.001f,dt));
            float fallSpeed=climbBreakFallSpeed;
            if(velocity.y < -fallSpeed && DisasterGravity(out float limit)<1)
                fallSpeed=Mathf.Min(climbBreakSpeed,Mathf.Max(fallSpeed,limit+.35f));
            bool violentAcceleration=!initial&&velocity.magnitude>climbBreakSpeed*.55f&&
                (velocity-climbLastVelocity).magnitude/dt>climbBreakAcceleration;
            return velocity.magnitude>climbBreakSpeed||velocity.y < -fallSpeed||spin>climbBreakSpin||violentAcceleration;
        }
        void BindClimb(RaycastHit hit)
        {
            Climbables.TryGet(hit.collider,out climbBlock);climbBody=climbBlock.Body;climbCollider=hit.collider;
            climbNormal=hit.normal;climbLocalFeet=climbBlock.Anchor.InverseTransformPoint(Feet);climbWorldFeet=Feet;
            climbLastVelocity=PointVelocity();climbLastRotation=climbBlock.Anchor.rotation;
        }
        void ReleaseClimb(string reason,bool forced)
        {
            Vector3 inherited=Vector3.ClampMagnitude(climbPointVelocity,12);
            drivingGrip = -1;
            gripMoveVelocity = Vector3.zero;
            heldFaces[0] = heldFaces[1] = null;
            Climbing=false;climbBlock=null;climbBody=null;climbCollider=null;Grounded=false;support=null;toggleClimbActive=false;
            verticalSpeed=Mathf.Clamp(inherited.y,-10,8);slopeVelocity=Vector3.ProjectOnPlane(inherited,Vector3.up)+climbNormal*(forced?1.8f:.65f);
            jumped=true;lastGrounded=-100;airborneSince=Time.time;climbCooldown=forced?.85f:.3f;climbMustRelease=forced;
            climbHold=0;ActionStatus=reason;
            vrClimbVelocity=Vector3.zero;
        }
        // Future hit/ragdoll systems call this before taking over. Climbing cannot mask knockback.
        public void ApplyTraversalImpulse(Vector3 velocityChange)
        {
            if(Climbing)ReleaseClimb("Grip broken by impact",true);
            slopeVelocity+=Vector3.ProjectOnPlane(velocityChange,Vector3.up);verticalSpeed+=velocityChange.y;
            climbStun=.4f;climbCooldown=Mathf.Max(climbCooldown,.85f);climbMustRelease=true;Grounded=false;support=null;jumped=true;lastGrounded=-100;
        }
        bool UpdateClimb(Vector2 input,bool held,float dt,bool jumpPressed,bool climbToggle)
        {
            bool unlimitedStamina = UnlimitedClimbStamina;
            if (unlimitedStamina) GripRemaining = 1;
            climbCooldown=Mathf.Max(0,climbCooldown-dt);climbStun=Mathf.Max(0,climbStun-dt);
            if(!held){climbMustRelease=false;climbHold=0;}else climbHold+=dt;
            if(!Climbing)
            {
                // Rest on secure ground only. Dropping/regrabbing or changing blocks never refills grip.
                RecoverGrip(dt);
                bool climbIntent=climbToggle?(jumpPressed||held||climbHold>=.15f):(held&&climbHold>=.18f);
                if(!climbingEnabled||(modeRules!=null&&!modeRules.canClimb)||!climbIntent||climbMustRelease||climbCooldown>0||climbStun>0||Vaulting||GripRemaining<.12f)return false;
                var facing=Vector3.ProjectOnPlane(viewCamera.transform.forward,Vector3.up).normalized;
                if(!FindClimbFace(Feet,facing,out var initial))return false;
                BindClimb(initial);climbPointVelocity=PointVelocity();
                if(UnsafeClimb(climbPointVelocity,dt,true)){climbBlock=null;climbBody=null;climbCollider=null;return false;}
                Climbing=true;if(climbToggle)toggleClimbActive=true;Grounded=false;support=null;verticalSpeed=0;slopeVelocity=Vector3.zero;vrClimbVelocity=Vector3.zero;climbElapsed=climbGait=climbFaceMissing=0;climbMovingHand=-1;
                PlantClimbHand(0);PlantClimbHand(1);climbHandFrom[0]=climbHandLocal[0];climbHandFrom[1]=climbHandLocal[1];climbHandReach[0]=climbHandReach[1]=1;ActionStatus="Scramble";
            }
            bool isToggle=climbToggle&&toggleClimbActive;
            if(isToggle)
            {
                if(jumpPressed&&climbElapsed>.15f){ReleaseClimb("Jumped to drop",false);return false;}
                if(InputSuspended){ReleaseClimb("Input suspended",false);return false;}
            }
            else if(!held||InputSuspended){ReleaseClimb("Released grip",false);return false;}
            climbPointVelocity=PointVelocity();
            if(UnsafeClimb(climbPointVelocity,dt,false)){ReleaseClimb("Block thrown / falling — grip broken",true);return false;}
            Vector3 carried=climbBlock.Anchor.TransformPoint(climbLocalFeet);
            Vector3 carry=carried-climbWorldFeet;
            if(carry.magnitude>climbBreakSpeed*dt+.06f){ReleaseClimb("Block moved abruptly — grip broken",true);return false;}
            MoveCapsule(carry);
            if(!Climbing)return false;
            var up=Vector3.ProjectOnPlane(Vector3.up,climbNormal).normalized;
            var right=Vector3.Cross(climbNormal,up).normalized;
            Sprinting = SprintRequested && input.y > .05f;
            float upwardSpeed = climbSpeed * (Sprinting ? SprintMultiplier : 1);
            Vector3 along = up * (input.y * upwardSpeed) + right * (input.x * climbSpeed);
            if(IsVR&&!externallyDriven)
            {vrClimbVelocity=Vector3.MoveTowards(vrClimbVelocity,along,vrClimbAcceleration*dt);along=vrClimbVelocity;}
            // Try the prospective position first, then the existing patch and nearby face angles.
            Vector3 prospective=Feet+along*dt;
            bool found=FindClimbFace(prospective,-climbNormal,out var face);
            if(!found)found=FindClimbFace(Feet,-climbNormal,out face);
            // Search a bounded hand-span ahead/behind through small course gaps.
            // Every continuation still needs a real, safely moving crate face.
            float seam=Mathf.Clamp(climbSeamReach,0,.45f)*playerScale;
            Vector3 search=along.sqrMagnitude>.001f?along.normalized*seam:up*seam;
            for(int i=0;!found&&i<6;i++)
            {
                float angle=(i%2==0?-1:1)*(i/2+1)*22.5f;
                found=FindClimbFace(prospective,Quaternion.AngleAxis(angle,Vector3.up)*-climbNormal,out face);
            }
            for(int i=0;!found&&i<2;i++)
            {
                Vector3 origin=prospective+search*(i==0?1:-1);
                found=FindClimbFace(origin,-climbNormal,out face);
                for(int j=0;!found&&j<2;j++)found=FindClimbFace(origin,Quaternion.AngleAxis(j==0?-45:45,Vector3.up)*-climbNormal,out face);
            }
            if(!found)
            {
                if(input.y>.1f&&ClimbMantle())return true;
                climbFaceMissing+=dt;
                if(climbFaceMissing<=.10f)return true;
                ReleaseClimb("No grip — falling",false);return false;
            }
            climbFaceMissing=0;
            // Carry smoothed lateral velocity around the edge instead of sending the player
            // straight out from the new wall while the old world-space velocity decelerates.
            if(IsVR && !externallyDriven && Vector3.Dot(climbNormal,face.normal)<.9999f)
            {
                vrClimbVelocity=Quaternion.FromToRotation(climbNormal,face.normal)*vrClimbVelocity;
                along=vrClimbVelocity;
            }
            if(face.collider!=climbCollider)
            {
                BindClimb(face);climbPointVelocity=PointVelocity();
                if(UnsafeClimb(climbPointVelocity,dt,true)){ReleaseClimb("Unstable block — grip broken",true);return false;}
                PlantClimbHand(0);PlantClimbHand(1);
                climbHandFrom[0]=climbHandLocal[0];climbHandFrom[1]=climbHandLocal[1];climbHandReach[0]=climbHandReach[1]=1;
            }
            climbNormal=face.normal;
            float gap=Vector3.Dot(Feet+Vector3.up*(StandingHeight*.65f)-face.point,climbNormal);
            Vector3 adhesion=-climbNormal*Mathf.Clamp((gap-(Capsule.radius+.035f*playerScale))*12,-.6f,1.2f);
            var before=Feet;MoveCapsule((along+adhesion)*dt);
            if(!Climbing)return false; // Another moving block can break grip during the sweep.
            climbGait+=(Feet-before).magnitude/Mathf.Max(.1f,StandingHeight*.45f);
            int moving=(Mathf.FloorToInt(climbGait)%2);
            if(moving!=climbMovingHand){climbMovingHand=moving;PlantClimbHand(moving);}
            for(int i=0;i<2;i++)
            {
                Vector3 shoulder=Feet+Vector3.up*(1.255f*playerScale)+right*((i==0?-.21f:.21f)*playerScale)+climbNormal*(.05f*playerScale);
                Vector3 planted=climbBlock.Anchor.TransformPoint(climbHandLocal[i]);
                if(Vector3.Distance(shoulder,planted)>.48f*playerScale)PlantClimbHand(i);
                climbHandReach[i]=Mathf.Min(1,climbHandReach[i]+dt/.1f);
            }
            if (!unlimitedStamina)
                GripRemaining = 1 - CastleStaminaCurve.Advance(1 - GripRemaining,
                    dt * EffectiveClimbDrain / Mathf.Max(.2f, climbGripSeconds) * (input.sqrMagnitude > .01f ? 1f : .85f),
                    climbDrainCurve, climbDrainDegree);
            climbElapsed += dt;
            climbLocalFeet=climbBlock.Anchor.InverseTransformPoint(Feet);climbWorldFeet=climbBlock.Anchor.TransformPoint(climbLocalFeet);
            climbLastVelocity=climbPointVelocity;climbLastRotation=climbBlock.Anchor.rotation;
            verticalSpeed=0;Grounded=false;ActionStatus = (unlimitedStamina ? "Scramble" : "Scramble · grip " + Mathf.CeilToInt(GripRemaining * 100) + "%") +
                " · " + (isToggle ? "jump to drop" : "release to drop");
            if(GripRemaining<=0){ReleaseClimb("Grip exhausted — find secure footing",true);return false;}
            if(input.y>.1f&&ClimbMantle())return true;
            return true;
        }
        bool SupportAtRest()
        {
            if(!support)return true;
            var collider=support.GetComponent<Collider>();
            return !collider||!Climbables.TryGet(collider,out var block)||!block.Body||
                (block.Body.linearVelocity.magnitude<.7f&&block.Body.angularVelocity.magnitude<.4f);
        }
        internal Vector3? ClimbLandingGoal {get;set;}
        bool ClimbMantle()
        {
            if(modeRules?.canVault==false)return false;
            if(ClimbLandingGoal is Vector3 goal)
            {
                var offset=goal-Feet;
                if(offset.y<-.1f||offset.y>vaultMaxRise+.15f)return false;
                var heading=Vector3.ProjectOnPlane(offset,Vector3.up);
                if(TryFindLedge(out var targetTop,out var targetLanding,heading)&&
                    Mathf.Abs(targetTop.point.y-goal.y)<.45f)
                    return FinishClimbMantle(targetTop,targetLanding);
                if(TryFindLedge(out targetTop,out targetLanding,-climbNormal)&&
                    Mathf.Abs(targetTop.point.y-goal.y)<.45f)
                    return FinishClimbMantle(targetTop,targetLanding);
                if(heading.sqrMagnitude>1.6f*1.6f||!Physics.Raycast(goal+Vector3.up*.3f,Vector3.down,
                    out targetTop,.7f,TraversalCollision.Mask,QueryTriggerInteraction.Ignore)||
                    targetTop.normal.y<.85f||Mathf.Abs(targetTop.point.y-goal.y)>.2f)return false;
                var feet=Feet;
                var landing=targetTop.point+Vector3.up*.06f;
                var raised=new Vector3(feet.x,landing.y+.1f,feet.z);
                if(!ClearCapsule(landing)||!ClearPath(feet+Vector3.up*.04f,raised)||!ClearPath(raised,landing))return false;
                candidateGrip=climbCollider.ClosestPoint(new Vector3(feet.x,targetTop.point.y,feet.z));
                candidateNormal=targetTop.normal;candidateForward=heading.normalized;
                return FinishClimbMantle(targetTop,landing-(feet-transform.position));
            }
            return TryFindLedge(out var top,out var destination,-climbNormal)&&FinishClimbMantle(top,destination);
        }
        bool FinishClimbMantle(RaycastHit top,Vector3 destination)
        {
            drivingGrip = -1;
            gripMoveVelocity = Vector3.zero;
            heldFaces[0] = heldFaces[1] = null;
            Climbing=false;toggleClimbActive=false;climbBlock=null;climbBody=null;climbCollider=null;climbCooldown=.3f;vrClimbVelocity=Vector3.zero;
            BeginVault(top,destination);return true;
        }
        void PlantClimbHand(int side)
        {
            if(!Climbables.Alive(climbBlock))return;
            Vector3 up=Vector3.ProjectOnPlane(Vector3.up,climbNormal).normalized,right=Vector3.Cross(climbNormal,up).normalized;
            climbHandFrom[side]=Vector3.Lerp(climbHandFrom[side],climbHandLocal[side],Mathf.SmoothStep(0,1,climbHandReach[side]));climbHandReach[side]=0;
            Vector3 origin=Feet+Vector3.up*(StandingHeight*.83f)+right*((side==0?-.18f:.18f)*playerScale)+up*(.06f*playerScale);
            if(ClimbFace(origin,-climbNormal,Capsule.radius+.6f*playerScale,out var hit)&&hit.collider==climbCollider)
                climbHandLocal[side]=climbBlock.Anchor.InverseTransformPoint(hit.point+hit.normal*(.024f*playerScale));
            else climbHandLocal[side]=climbBlock.Anchor.InverseTransformPoint(origin-climbNormal*(Capsule.radius+.02f));
        }
        public bool TryGetClimbGrip(bool left,out Pose grip)
        {
            grip=default;if(ManualVRClimb||!Climbing||!Climbables.Alive(climbBlock))return false;
            Vector3 up=Vector3.ProjectOnPlane(Vector3.up,climbNormal).normalized;
            // Skeleton local +Z runs along fingers, local -Y is the palm side.
            int side=left?0:1;float t=climbHandReach[side];
            Vector3 point=Vector3.Lerp(climbHandFrom[side],climbHandLocal[side],Mathf.SmoothStep(0,1,t));
            grip=new Pose(climbBlock.Anchor.TransformPoint(point)+climbNormal*(Mathf.Sin(t*Mathf.PI)*.035f*playerScale),Quaternion.LookRotation(up,climbNormal));return true;
        }
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if(!Climbing||!Climbables.TryGet(hit.collider,out var block)||block==climbBlock||!block.Body)return;
            var body=block.Body;var velocity=body.GetPointVelocity(hit.point);
            if(velocity.magnitude>3&&Vector3.Dot(velocity,hit.normal)>2)ApplyTraversalImpulse(Vector3.ClampMagnitude(velocity,10));
        }
    }
}
