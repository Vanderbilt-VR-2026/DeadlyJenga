using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.CandyPlayers;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastleBots
{
    [DefaultExecutionOrder(150)]
    public sealed partial class CastleBotBrain : MonoBehaviour,ICastleSurvivorDriver
    {
        public CastleBotPersonality Personality;
        public CastleSurvivor Motor {get;private set;}
        public CastleBotPopulation Population {get;private set;}
        public string Intent {get;private set;}="Finding footing";
        public int Jumps {get;private set;}
        public int Respawns {get;private set;}
        public float Seed {get;private set;}
        internal int PlanningOwner { get; private set; }
        public bool Respawning {get;private set;}
        public Vector3 WanderDirection {get;private set;}
        public Vector3 Goal=>hasGoal?goal.Point:transform.position;
        public ICastleBotTraversalAbility[] Abilities {get;private set;}
        public bool diagnostics;
        public string DebugState {get;private set;}
        readonly List<CastleBotLanding> candidates=new List<CastleBotLanding>(96);
        CastleBotLanding goal;
        Collider outwardVaultCollider;
        Vector3 outwardVaultOutside, outwardVaultInward, outwardVaultTarget;
        float outwardVaultLaunchedAt;
        bool outwardVaultTapped;
        Collider sandEscapeFace;
        Vector3 sandEscapeHeading;
        CastleBotLanding sandEscapeLanding, sandRefuge;
        int sandRefugeProbe;
        float sandRefugeUntil;
        bool probeSandRefuge;
        Vector3 previousSandClimbStart;
        float sandTraverseSide;
        bool followingSandFace;
        int sandProbeDirection;
        float nextSandProbe;
        CandyPlayerAvatar avatar;
        CastleBotEmotes poseEmotes;
        bool hasGoal;
        float nextPlan,nextSense,waitUntil,nextJump,respawnAt,progressAt,goalSince;
        Vector3 progressPosition;
        bool safeAhead, usingShortWalkingPreview, stepJumpLaunched;
        CastleBotNavigation.WalkBlock walkingBlock;
        Vector3 walkingBlockedAt;
        bool playfulHop;
        float hopStarted,armPhase;
        Vector3 previousVisualFeet;
        float variation;
        CastleBotJourneyPlanner planner;
        CastleBotJourneyPlanner reusablePlanner;
        void StopJourneySearch()
        {
            if(planner==null)return;
            planner.Release();
            planner=null;
        }
        readonly Queue<CastleBotLanding> journey=new Queue<CastleBotLanding>();
        readonly Dictionary<int,float> visits=new Dictionary<int,float>();
        readonly List<Vector3> recentStops=new List<Vector3>();
        readonly List<float> stopTimes=new List<float>();
        Vector3 tripDestination;
        float tripUntil,nextVaultProbe,dropSpeed,nextLowStepJump,walkContactTime;
        int tripNumber;
        bool directedJourney, holdingDirectedDestination, resumeRequestedTravel;
        Vector3 requestedDestination;
        float requestedTravelUntil;
        bool HasRequestedTravel => Time.time < requestedTravelUntil;
        bool evadingDisaster, scanningDisasterLandings;
        int disasterLandingCursor, disasterProbeRing;
        Vector3 disasterScanOrigin;
        CastleBotLanding refuge, intermediate;
        readonly CastleBotLanding[] possibleRefuges = new CastleBotLanding[4];
        int refugeCount, nextRefuge;
        bool checkingFootholds;
        float intermediateSpeed;
        bool checkingSecondLeg, followingIntermediate, resumeRefuge;
        bool fireEscapeStep, fireRetreat;
        const int FireWalkProbeCount = 16;
        const float FireWalkSearchDelay = .65f;
        int fireWalkBearing, fireAscentCursor, fireAscentExitCursor;
        float disasterScanStarted, deferredFireDropUntil;
        CastleBotLanding deferredFireDrop;
        CastleBotLanding fireAscentFirst;
        float fireAscentSpeed;
        Vector3 rejectedFireWalk, rejectedFireDropStart, rejectedFireDropEnd;
        float retryFireDropAt;
        float fireWalkRetryAt, fireWalkRiskLimit, fireWalkScore;
        CastleBotLanding fireWalkChoice;
        List<Vector3> fireWalkTrail;
        float nextDisasterPlan, clearDisasterSince = -1;
        Vector3 climbStart, failedClimbStart, failedClimbEnd;
        float trackedClimbSince = -1, failedClimbUntil, nextClimbLandingCheck;
        Transform failedClimbSurface;
        public string Activity {get;private set;}="Exploring";
        public Vector3 TripDestination=>tripDestination;
        internal bool HasDirectedJourney => directedJourney || hasObjective;
        public bool PrecisionTraversal => hasGoal&&(goal.route!=CastleBotRoute.Walk||journey.Count>0&&journey.Peek().route!=CastleBotRoute.Walk);
        public float TravelDistance {get;private set;}
        public string LastRouteSearch {get;private set;}
        public string LastRouteChange {get;private set;}
        public string RecoveryDiagnostics {get;internal set;}
        public int RemainingWaypoints=>journey.Count+(hasGoal?1:0);
        public float RevisitCost(Rigidbody body)
        {return body&&visits.TryGetValue(body.GetInstanceID(),out float at)?Mathf.Max(0,1-(Time.time-at)/25):0;}
        public float RecentStopCost(Vector3 point)
        {
            float cost=0;
            for(int i=0;i<recentStops.Count;i++)
                cost=Mathf.Max(cost,Mathf.Clamp01(1-Vector3.Distance(point,recentStops[i])/1.1f)*Mathf.Clamp01(1-(Time.time-stopTimes[i])/18));
            return cost;
        }
        public float JourneyProgress(Vector3 point)
        {
            float Remaining(Vector3 p){var d=p-tripDestination;return Vector3.ProjectOnPlane(d,Vector3.up).magnitude*.3f+Mathf.Abs(d.y)*.5f;}
            return Mathf.Clamp(Remaining(transform.position)-Remaining(point),-4,4);
        }
        public void SetJourneyDestination(Vector3 destination, float seconds = 30)
        {
            requestedDestination = destination;
            requestedTravelUntil = Time.time + Mathf.Max(5, seconds);
            if (hasObjective)
            {
                resumeRequestedTravel = true;
                nextObjective = 0;
                return;
            }
            resumeRequestedTravel = false;
            SetDirectedRoute(destination, seconds);
        }

        internal void SetDirectedRoute(Vector3 destination, float seconds)
        {
            directedJourney = true;
            transitReturns.Clear();
            transitAscending = false;
            ascentCommittedUntil = 0;
            SetRouteDestination(destination, seconds);
        }

        void ResumeRequestedTravel(CastleSurvivor motor)
        {
            if (!resumeRequestedTravel || hasObjective || evadingDisaster || !motor.Grounded || motor.Climbing)
                return;
            resumeRequestedTravel = false;
            if (!HasRequestedTravel) return;
            SetDirectedRoute(requestedDestination, requestedTravelUntil - Time.time);
            tripUntil = requestedTravelUntil;
        }
        void SetRouteDestination(Vector3 destination,float seconds)
        {
            progressSampleAt=0;progressDistance=float.PositiveInfinity;tripDestination=destination;tripUntil=Time.time+Mathf.Max(5,seconds);StopJourneySearch();journey.Clear();hasGoal=false;waitUntil=0;nextPlan=0;Activity="Travelling to selected area";
        }
        public void Initialize(CastleBotPopulation population,CastleSurvivor motor,CastleBotPersonality personality,int number)
        {
            Population=population;Motor=motor;Personality=personality;Motor.InputDriver=this;
            PlanningOwner = GetInstanceID();
            Seed=number*7.193f;variation=Mathf.Lerp(.9f,1.1f,Mathf.PerlinNoise(Seed,0));
            WanderDirection=Quaternion.Euler(0,number*137.508f,0)*Vector3.forward;
            avatar=GetComponent<CandyPlayerAvatar>();
            Abilities=GetComponents<MonoBehaviour>().OfType<ICastleBotTraversalAbility>().ToArray();
            nextPlan=Time.time+number*.035f;progressAt=Time.time;progressPosition=transform.position;
        }
        public void Spawned(bool respawn)
        {
            ResetCombat();
            sandEscapeFace = null;
            sandEscapeLanding = default;
            sandRefuge = default;
            sandRefugeProbe = 0;
            probeSandRefuge = true;
            sandTraverseSide = 0;
            followingSandFace = false;
            nextSandProbe = 0;
            sandProbeDirection = 0;
            ReleaseExecution("Spawned");
            directedJourney = resumeRequestedTravel = false;
            requestedTravelUntil = 0;
            evadingDisaster = scanningDisasterLandings = fireRetreat = false; nextDisasterPlan = 0; clearDisasterSince = -1;
            trackedClimbSince = -1; failedClimbUntil = 0;
            Motor.Revive();traversalProgress.Reset();transitReturns.Clear();transitAscending=false;ascentCommittedUntil=0;observedFeet=false;idleFor=0;progressSampleAt=0;steeringVelocity=Vector3.zero;hasObjective=false;nextObjective=0;recovering=false;hasGoal=false;StopJourneySearch();journey.Clear();tripUntil=0;waitUntil=0;Respawning=false;Motor.InputSuspended=false;
            if(avatar&&avatar.Rig)avatar.Rig.gameObject.SetActive(true);
            if(respawn)Respawns++;nextPlan=Time.time+.2f+(Seed%1)*.2f;progressAt=Time.time;progressPosition=transform.position;Intent="Finding footing";
        }
        void Awake()
        {
            poseEmotes=CastleBotEmoteRegistry.GetOrAttach(gameObject);
        }

        void Update()
        {
            if(!Motor||!Population||Population.Session==null)return;
            bool matchOwnsLife=Population.Session.lobbyWorld==null&&MatchRuntime.Current!=null;
            if(matchOwnsLife)
            {
                if(!Motor.Alive){Respawning=true;Motor.InputSuspended=true;Intent="Eliminated â€” watching survivors";return;}
                if(Respawning){Respawning=false;Motor.InputSuspended=false;Motor.Capsule.enabled=true;}
                if(transform.position.y<Population.deathHeight){Motor.Eliminate(null);return;}
            }
            if(Respawning)
            {
                if(Time.time>=respawnAt)
                {if(Population.Place(this))Spawned(true);else respawnAt=Time.time+1;}
                return;
            }
            if(!matchOwnsLife&&(transform.position.y<Population.deathHeight||Vector3.Distance(transform.position,Population.Session.world.Center)>Mathf.Max(200,Population.Session.world.PlayableBounds.size.magnitude+30)))
            {
                Respawning=true;Intent="Knocked out â€” respawning";Motor.InputSuspended=true;Motor.Capsule.enabled=false;
                if(avatar&&avatar.Rig)avatar.Rig.gameObject.SetActive(false);
                respawnAt=Time.time+Population.respawnDelay*variation;return;
            }

        }
        void LateUpdate()
        {
            if(!avatar||!avatar.Rig||Respawning)return;
            var frame=avatar.ReadFrame();
            float travelled=Vector3.ProjectOnPlane(frame.feet-previousVisualFeet,Vector3.up).magnitude;
            if(travelled<=Mathf.Max(.15f,Motor.EffectiveWalkSpeed*Time.deltaTime*2))TravelDistance+=travelled;
            float speed=travelled/Mathf.Max(.001f,Time.deltaTime);previousVisualFeet=frame.feet;
            armPhase+=Mathf.Min(speed,6)*Time.deltaTime*5;
            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1:1;var hand=side==0?frame.left:frame.right;
                hand.position=frame.feet+transform.rotation*(new Vector3(sign*.27f,.83f,.06f+Mathf.Sin(armPhase+side*Mathf.PI)*Mathf.Clamp01(speed)*.13f)*frame.scale);
                hand.rotation=transform.rotation*Quaternion.Euler(80,0,sign*-10);
                if(side==0)frame.left=hand;else frame.right=hand;
            }
            // Cosmetic social gesture; the shared rig still drives vault contact hands.
            if(Time.time<waitUntil&&Personality.goofiness>.5f&&!Motor.Vaulting)
            {frame.left.position=frame.head+transform.right*(-.2f*frame.scale)+Vector3.up*.08f*frame.scale;frame.left.rotation=transform.rotation*Quaternion.Euler(-65,0,0);}
            if(!poseEmotes)poseEmotes=CastleBotEmoteRegistry.GetOrAttach(gameObject);
            avatar.Rig.BeginPoseComposition();
            try
            {
                avatar.OverridePose(frame);
                try{avatar.RefreshExternal(Time.deltaTime);}finally{avatar.ClearPoseOverride();}
                if(poseEmotes&&poseEmotes.isActiveAndEnabled)poseEmotes.ComposePose();
            }
            finally{avatar.Rig.EndPoseComposition();}
        }
        bool GoalSafe()
        {
            if(!hasGoal || !StableLanding(goal))return false;
            return CastleBotNavigation.Landing(Motor,goal.Point,out var hit) && goal.Matches(hit);
        }
        static bool StableLanding(CastleBotLanding landing)
        {
            return landing.surface && landing.surface.gameObject.activeInHierarchy &&
                (!landing.body || landing.body.isKinematic || landing.body.linearVelocity.sqrMagnitude<=4);
        }
        internal bool IsCoolingClimb(Vector3 from, CastleBotLanding landing)
            => Time.time < failedClimbUntil && landing.surface &&
                (landing.body && failedClimbSurface && landing.body.transform == failedClimbSurface ||
                 landing.surface == failedClimbSurface) &&
                (from - failedClimbStart).sqrMagnitude < 1 &&
                (landing.Point - failedClimbEnd).sqrMagnitude < 1;

        void RejectClimb(Vector3 end)
        {
            failedClimbStart = climbStart;
            failedClimbEnd = end;
            failedClimbSurface = goal.body ? goal.body.transform : goal.surface;
            failedClimbUntil = Time.time + 3 + Mathf.Repeat(Seed, .7f);
            Motor.ClimbLandingGoal = null;
            hasGoal = false;
            journey.Clear();
            StopJourneySearch();
            RouteFailures++;
            nextPlan = Time.time + .2f;
        }

        internal bool RouteHazardAcceptable(Vector3 from, Vector3 to)
        {
            if(evadingDisaster)return Population.EscapeCorridorSafe(from,to,Motor.StandingHeight);
            float current = Population.DisasterCost(from,Motor.StandingHeight);
            return Population.DisasterCorridorCost(from,to,Motor.StandingHeight) <= Mathf.Max(1, current + .15f);
        }

        void UpdateDisasterResponse()
        {
            if (!Motor.Grounded || Motor.Climbing || Motor.Vaulting)
            {
                if (fireRetreat) clearDisasterSince=-1;
                return;
            }
            Vector3 feet = transform.position;
            float exposure = Population.DisasterCost(feet,Motor.StandingHeight);
            bool blockFire = !BotHazardRisk.HasWaveRisk && BotHazardRisk.InBlockFire(feet,Motor.StandingHeight);
            if (BotHazardRisk.HasWaveRisk) exposure = Mathf.Max(exposure, BotHazardRisk.WaveSupportRisk(Motor.StandingBody));
            else if (blockFire) fireRetreat=true;
            else if (fireRetreat && exposure<1) exposure=NearbyFireExposure(feet);
            if (exposure < 1)
            {
                if (!evadingDisaster) return;
                bool activeFireRetreat=fireRetreat && !BotHazardRisk.HasWaveRisk && BotHazardRisk.HasBlockFire;
                if (activeFireRetreat && Motor.Health<Motor.MaxHealth*.35f)
                {
                    // Recover on verified clear footing before pursuing ordinary goals again.
                    // Any renewed exposure takes the escape branch on the next motor update.
                    hasGoal=false;
                    clearDisasterSince=-1;
                    Intent="Recovering on clear footing while the fire is active";
                    return;
                }
                if (clearDisasterSince < 0) clearDisasterSince = Time.time;
                // Give the fire time to reach newly exposed faces before retrying ordinary travel.
                // Renewed local exposure clears this timer and immediately resumes evacuation.
                float clearTime=activeFireRetreat ? 5f : .65f;
                if (Time.time-clearDisasterSince<clearTime) return;
                evadingDisaster = scanningDisasterLandings = fireEscapeStep = fireRetreat = false;
                fireWalkTrail?.Clear();
                hasGoal = false;
                nextPlan = 0;
                return;
            }

            clearDisasterSince = -1;
            if (!evadingDisaster)
            {
                // Let a checked leg toward the assigned refuge finish while it still makes safe progress.
                if (ContinueWaveRefugeLeg(feet, exposure)) return;
                evadingDisaster = true;
                refuge = default;
                checkingSecondLeg = followingIntermediate = resumeRefuge = fireEscapeStep = false;
                fireWalkRetryAt = retryFireDropAt = 0;
                fireWalkTrail?.Clear();
                disasterProbeRing = 0;
                nextDisasterPlan = 0;
                StopJourneySearch();
                journey.Clear();
                hasGoal = false;
                waitUntil = 0;
            }
            if (hasGoal && goal.route==CastleBotRoute.Drop && fireRetreat && !BotHazardRisk.HasWaveRisk)
            {
                var drop=goal.Point-feet;
                // An intermediate support can catch the body directly above the old destination.
                // There is no horizontal heading left to reach the intended drop edge.
                var support=Motor.StandingBody;
                if (drop.y<-.4f && drop.x*drop.x+drop.z*drop.z<.01f &&
                    (!support || support.GetPointVelocity(feet).sqrMagnitude<.04f) &&
                    CastleBotNavigation.Ground(feet+Vector3.up*.16f,.32f,out var floor) && floor.collider==Motor.StandingSurface)
                {
                    rejectedFireDropStart=feet;
                    rejectedFireDropEnd=goal.Point;
                    retryFireDropAt=Time.time+3;
                    hasGoal=scanningDisasterLandings=false;
                    nextDisasterPlan=0;
                }
            }
            if (Time.time < nextDisasterPlan) return;
            if (hasGoal && fireEscapeStep)
            {
                if (blockFire && Time.time-goalSince<3 && GoalSafe() &&
                    LandingExposure(goal)<=fireWalkRiskLimit && RouteHazardAcceptable(feet,goal.Point) &&
                    (!followingIntermediate || StableLanding(refuge) && RouteHazardAcceptable(goal.Point,refuge.Point)))
                {
                    nextDisasterPlan = Time.time + .25f;
                    return;
                }
                RejectFireWalkingStep();
            }
            fireEscapeStep = false;
            if (hasGoal && GoalSafe() && (LandingExposure(goal) < exposure - .15f ||
                followingIntermediate && StableLanding(refuge) && LandingExposure(refuge)<exposure-.15f &&
                LandingExposure(goal)<=exposure+.01f) &&
                RouteHazardAcceptable(feet, goal.Point))
            {
                nextDisasterPlan = Time.time + .25f;
                return;
            }
            hasGoal = false;
            followingIntermediate = false;
            int owner = PlanningOwner;
            int population = Population.Bots.Count;
            BotPlanningBudget.BeginWork();
            try
            {
                if (!scanningDisasterLandings || (feet - disasterScanOrigin).sqrMagnitude > .64f)
                {
                    if (!BotPlanningBudget.TrySense(owner, population))
                    {
                        nextDisasterPlan = Time.time + .05f + Mathf.Repeat(Seed, .07f);
                        return;
                    }
                    if ((feet - disasterScanOrigin).sqrMagnitude > .64f) disasterProbeRing = 0;
                    CastleBotNavigation.EscapeLandings(this, candidates, disasterProbeRing);
                    if(resumeRefuge && refuge.surface)candidates.Insert(0,refuge);
                    resumeRefuge=false;
                    refuge = default;
                    checkingSecondLeg = false;
                    checkingFootholds = false;
                    refugeCount = 0;
                    disasterScanOrigin = feet;
                    disasterScanStarted = Time.time;
                    deferredFireDrop = default;
                    deferredFireDropUntil = 0;
                    disasterLandingCursor = 0;
                    fireWalkBearing = fireAscentCursor = fireAscentExitCursor = 0;
                    fireAscentFirst = default;
                    fireWalkScore = float.PositiveInfinity;
                    fireWalkChoice = default;
                    scanningDisasterLandings = true;
                }
                // A broad scan can keep a stationary bot in the fire for several seconds.
                if (blockFire && !checkingSecondLeg && fireWalkBearing<FireWalkProbeCount &&
                    disasterLandingCursor<candidates.Count && Time.time-disasterScanStarted>=FireWalkSearchDelay)
                {
                    if (!TryFireWalkingStep(feet,exposure,owner,population)) return;
                    if (hasGoal && diagnostics) LastRouteChange=$"Early fire walk from {feet:F2} to {goal.Point:F2}";
                }
                if (!hasGoal) FindDisasterLanding(feet, exposure, owner, population);
                if (deferredFireDrop.surface)
                {
                    if (!hasGoal && (Time.time<deferredFireDropUntil || !BotPlanningBudget.TryEdge(owner,population))) return;
                    ResolveDeferredFireDrop(feet,exposure);
                }
                if (!hasGoal && !checkingFootholds && disasterLandingCursor >= candidates.Count && refugeCount>0)
                {
                    checkingFootholds = true;
                    disasterLandingCursor = 0;
                }
                if (!hasGoal && blockFire && !checkingSecondLeg && disasterLandingCursor>=candidates.Count)
                {
                    if (!TryFireWalkingStep(feet,exposure,owner,population)) return;
                    if (!hasGoal && fireWalkTrail is { Count: >=2 } && !TryFireAscent(feet,exposure,owner,population))
                        return;
                }
                if (hasGoal || !checkingSecondLeg && disasterLandingCursor >= candidates.Count)
                {
                    // A broad flat support may have no safe sample on the first ring.
                    disasterProbeRing = hasGoal ? 0 : (disasterProbeRing + 1) % 3;
                    scanningDisasterLandings = false;
                    nextDisasterPlan = Time.time + .45f + Mathf.Repeat(Seed, .2f);
                }
            }
            finally { BotPlanningBudget.EndWork(); }
        }

        bool TryFireWalkingStep(Vector3 feet,float exposure,int owner,int population)
        {
            // A burning floor can have flat or deeper footing on the way out. Only walk it if the
            // physical corridor is sound and the same fire contact severity remains acceptable.
            const float overDepth = .4f;
            for (int work=0;work<4 && fireWalkBearing<FireWalkProbeCount;work++)
            {
                if (!BotPlanningBudget.TryEdge(owner,population)) return false;
                int probe=fireWalkBearing++;
                float distance=probe<8?1.7f:.85f;
                var direction=Quaternion.Euler(0,(probe%8)*45,0)*Vector3.forward;
                if (!CastleBotNavigation.Ground(feet+direction*distance+Vector3.up*.35f,.8f,out var hit) ||
                    Time.time<fireWalkRetryAt && (hit.point-rejectedFireWalk).sqrMagnitude<.36f) continue;
                float risk=Population.DisasterCost(hit.point,Motor.StandingHeight);
                if (risk>exposure+overDepth || WasRecentFireStep(hit.point)) continue;
                float score=risk+RecentStopCost(hit.point)*.4f-distance*.1f;
                if (score>=fireWalkScore || !CastleBotNavigation.Landing(Motor,hit.point,out var top) ||
                    !RouteHazardAcceptable(feet,top.point) ||
                    !CastleBotNavigation.Walkable(Motor,feet,top.point)) continue;
                var landing=CastleBotLanding.FromHit(top);
                if (!StableLanding(landing)) continue;
                fireWalkChoice=landing;
                fireWalkScore=score;
            }
            if (fireWalkBearing<FireWalkProbeCount) return false;
            if (!StableLanding(fireWalkChoice)) return true;
            Vector3 destination=fireWalkChoice.Point;
            if (Population.DisasterCost(destination,Motor.StandingHeight)>exposure+overDepth ||
                !RouteHazardAcceptable(feet,destination) || !CastleBotNavigation.Landing(Motor,destination,out var currentTop) ||
                !fireWalkChoice.Matches(currentTop) || !CastleBotNavigation.Walkable(Motor,feet,currentTop.point)) return true;
            TakeFireEscapeStep(feet,fireWalkChoice,exposure+overDepth,Motor.EffectiveWalkSpeed);
            Intent="Exploring a checked walking route out of the fire";
            return true;
        }

        bool TryFireAscent(Vector3 feet,float exposure,int owner,int population)
        {
            const float sameContactDepth=.4f;
            float ceiling=exposure+sameContactDepth;
            int exitCount=refugeCount+Mathf.Min(12,candidates.Count);
            for (int work=0;work<4;work++)
            {
                if (!BotPlanningBudget.TryEdge(owner,population)) return false;
                if (fireAscentFirst.surface)
                {
                    var exit=fireAscentExitCursor<refugeCount
                        ? possibleRefuges[fireAscentExitCursor] : candidates[fireAscentExitCursor-refugeCount];
                    bool final=++fireAscentExitCursor>=exitCount;
                    if (FireAscentConnects(feet,exposure,fireAscentFirst,exit,fireAscentSpeed))
                    {
                        TakeFireEscapeStep(feet,fireAscentFirst,ceiling,fireAscentSpeed);
                        refuge=exit;
                        followingIntermediate=true;
                        Intent="Taking a checked raised route away from the fire";
                        return true;
                    }
                    if (final) fireAscentFirst=default;
                    continue;
                }

                if (fireAscentCursor>=candidates.Count || exitCount==0) return true;
                var candidate=candidates[fireAscentCursor++];
                if (!StableLanding(candidate) || candidate.body==Motor.StandingBody) continue;
                Vector3 point=candidate.Point;
                Vector3 offset=point-feet;
                if (offset.y<.85f || offset.y>3 || offset.x*offset.x+offset.z*offset.z>16 ||
                    LandingExposure(candidate)>ceiling || WasRecentFireStep(point) ||
                    !CastleBotNavigation.Landing(Motor,point,out var top) || !candidate.Matches(top) ||
                    !RouteHazardAcceptable(feet,top.point) ||
                    !CastleBotNavigation.TryLink(Motor,feet,top.point,out var route,out float speed) ||
                    route is not (CastleBotRoute.Vault or CastleBotRoute.Climb or CastleBotRoute.Jump) ||
                    route==CastleBotRoute.Climb && IsCoolingClimb(feet,candidate)) continue;
                fireAscentFirst=CastleBotLanding.FromHit(top,route);
                fireAscentSpeed=speed;
                fireAscentExitCursor=0;
            }
            return false;
        }

        bool FireAscentConnects(Vector3 feet,float exposure,CastleBotLanding first,CastleBotLanding exit,float firstSpeed)
        {
            if (!StableLanding(first) || !StableLanding(exit) || LandingExposure(exit)>=exposure-.15f) return false;
            Vector3 middle=first.Point, end=exit.Point;
            if ((middle-end).sqrMagnitude<.64f || !RouteHazardAcceptable(feet,middle) || !RouteHazardAcceptable(middle,end) ||
                !CastleBotNavigation.Landing(Motor,end,out var top) || !exit.Matches(top) ||
                !CastleBotNavigation.TryLink(Motor,middle,end,out _,out float nextSpeed)) return false;

            float firstTime=Vector3.Distance(feet,middle)/Mathf.Max(.2f,firstSpeed);
            float secondTime=Vector3.Distance(middle,end)/Mathf.Max(.2f,nextSpeed);
            float midRisk=Population.DisasterCost(middle,Motor.StandingHeight);
            float endRisk=Population.DisasterCost(end,Motor.StandingHeight);
            float one=Population.DisasterCost(Vector3.Lerp(feet,middle,.5f),Motor.StandingHeight);
            float two=Population.DisasterCost(Vector3.Lerp(middle,end,.5f),Motor.StandingHeight);
            float travelExposure=(exposure+2*one+midRisk)*.25f*firstTime+(midRisk+2*two+endRisk)*.25f*secondTime;
            return travelExposure<exposure*(firstTime+secondTime);
        }

        void TakeFireEscapeStep(Vector3 feet,CastleBotLanding landing,float riskLimit,float speed)
        {
            fireWalkTrail??=new List<Vector3>(12);
            if (fireWalkTrail.Count==12) fireWalkTrail.RemoveAt(0);
            fireWalkTrail.Add(feet);
            goal=landing;
            fireWalkRiskLimit=riskLimit;
            dropSpeed=speed;
            goalSince=Time.time;
            nextSense=0;
            hasGoal=fireEscapeStep=true;
        }

        bool WasRecentFireStep(Vector3 point)
        {
            if (fireWalkTrail==null) return false;
            foreach (var earlier in fireWalkTrail)
                if ((point-earlier).sqrMagnitude<.49f) return true;
            return false;
        }

        void RejectFireWalkingStep()
        {
            rejectedFireWalk=goal.Point;
            fireWalkRetryAt=Time.time+2;
            fireEscapeStep=hasGoal=false;
            nextDisasterPlan=0;
        }

        bool ContinueWaveRefugeLeg(Vector3 feet, float exposure)
        {
            if (!hasObjective || !executionPolicy.hazardRefuge || !BotHazardRisk.HasWaveRisk || !hasGoal ||
                traversalProgress.StalledFor >= 1.5f || !StableLanding(goal)) return false;
            var landing = goal.Point;
            var destination = selectedObjective.position;
            if ((destination - landing).sqrMagnitude >= (destination - feet).sqrMagnitude - .25f ||
                LandingExposure(goal) > exposure + .01f) return false;
            if (Time.time < nextDisasterPlan) return true;
            if (!Population.EscapeCorridorSafe(feet, landing) || !GoalSafe()) return false;
            nextDisasterPlan = Time.time + .25f;
            return true;
        }

        void FindDisasterLanding(Vector3 feet, float exposure, int owner, int population)
        {
            float best = float.PositiveInfinity;
            if(checkingSecondLeg)
            {
                if(!BotPlanningBudget.TryEdge(owner,population))return;
                refuge=possibleRefuges[nextRefuge++];
                checkingSecondLeg=nextRefuge<refugeCount;
                if(StableLanding(intermediate) && StableLanding(refuge) && LandingExposure(refuge)<exposure-.15f &&
                    LandingExposure(intermediate)<=exposure+.01f &&
                    RouteHazardAcceptable(intermediate.Point,refuge.Point) &&
                    CastleBotNavigation.TryLink(Motor,intermediate.Point,refuge.Point,out _,out _))
                {
                    goal=intermediate;dropSpeed=intermediateSpeed;goalSince=Time.time;nextSense=0;
                    hasGoal=followingIntermediate=true;
                    checkingSecondLeg=false;
                    Intent="Crossing exposed footing toward reachable shelter";
                    return;
                }
                if(checkingSecondLeg)return;
            }
            // Resume past rejected high-ranked landings on subsequent ticks; all checks share the frame budget.
            for (int work = 0; work < 4 && disasterLandingCursor < candidates.Count; work++)
            {
                if (!BotPlanningBudget.TryEdge(owner, population)) break;
                var candidate = candidates[disasterLandingCursor++];
                if (!candidate.surface) continue;
                Vector3 point = candidate.Point;
                float risk = LandingExposure(candidate);
                bool lower=risk<exposure-.15f;
                if (!lower && (!checkingFootholds || hasGoal || risk>exposure+.01f || (point-feet).sqrMagnitude<.64f)) continue;
                if (!StableLanding(candidate) || !CastleBotNavigation.Landing(Motor, point, out var top) || !candidate.Matches(top)) continue;
                if (!RouteHazardAcceptable(feet,top.point) ||
                    !CastleBotNavigation.TryLink(Motor, feet, top.point, out var route, out float speed))
                {
                    if (!checkingFootholds && lower) RememberRefuge(candidate,feet);
                    continue;
                }
                if (route == CastleBotRoute.Climb && IsCoolingClimb(feet, candidate)) continue;
                if (route==CastleBotRoute.Drop && Time.time<retryFireDropAt &&
                    (rejectedFireDropStart-feet).sqrMagnitude<.64f && (rejectedFireDropEnd-top.point).sqrMagnitude<.49f) continue;
                if(!lower)
                {
                    intermediate=candidate;intermediate.local=intermediate.surface.InverseTransformPoint(top.point);
                    intermediate.route=route;intermediateSpeed=speed;
                    nextRefuge=0;
                    checkingSecondLeg=true;
                    return;
                }
                candidate.local = candidate.surface.InverseTransformPoint(top.point);
                candidate.route = route;
                if (DeferFireDrop(feet,candidate)) continue;

                float score = risk * 4 + Vector3.Distance(feet, point) * .12f +
                    Population.Crowding(point, this) + (route == CastleBotRoute.Walk ? 0 : .35f);
                if (score >= best) continue;
                best = score;
                AdoptDisasterLanding(candidate,speed);
            }
            Intent = hasGoal ? "Taking a lower-exposure route" : "Looking for reachable shelter";
            if(diagnostics)DebugState += " escape candidates="+disasterLandingCursor+"/"+candidates.Count+" exposure="+exposure+
                " shelters="+refugeCount+" footholds="+checkingFootholds;

        }

        void RememberRefuge(CastleBotLanding candidate, Vector3 feet)
        {
            // Keep the first three distinct high-ranked refuges and the nearest remaining one.
            // A short first leg may only connect to a nearby ledge.
            Vector3 point=candidate.Point;
            int nearestSlot=possibleRefuges.Length-1;
            for(int i=0;i<Mathf.Min(refugeCount,nearestSlot);i++)
                if((possibleRefuges[i].Point-point).sqrMagnitude<2.25f)return;
            if(refugeCount<possibleRefuges.Length)
                possibleRefuges[refugeCount++]=candidate;
            else if((point-feet).sqrMagnitude<(possibleRefuges[nearestSlot].Point-feet).sqrMagnitude)
                possibleRefuges[nearestSlot]=candidate;
        }

        bool DeferFireDrop(Vector3 feet,CastleBotLanding landing)
        {
            if (!fireRetreat || BotHazardRisk.HasWaveRisk || landing.route!=CastleBotRoute.Drop) return false;
            var point=landing.Point;
            if (feet.y-point.y<3) return false;

            // Another deep drop cannot replace the pending fallback as a closer-height escape.
            if (deferredFireDrop.surface) return true;
            if (deferredFireDropUntil!=0 || !(BotHazardRisk.InBlockFire(point+Vector3.up*2.25f,Motor.StandingHeight) ||
                BotHazardRisk.InBlockFire(point+Vector3.up*4.5f,Motor.StandingHeight))) return false;
            deferredFireDrop=landing;
            deferredFireDropUntil=Time.time+.35f;
            if (diagnostics) LastRouteChange=$"Fire refuge deferred {landing.surface.name} at {point:F2} below active fire";
            return true;
        }

        void ResolveDeferredFireDrop(Vector3 feet,float exposure)
        {
            var drop=deferredFireDrop;
            deferredFireDrop=default;
            if (hasGoal)
            {
                if (diagnostics)
                    LastRouteChange=$"Fire refuge chose {goal.route} on {goal.surface.name} at {goal.Point:F2} risk {LandingExposure(goal):F2}; deferred {drop.surface.name} at {drop.Point:F2}";
                return;
            }

            if (!StableLanding(drop) || LandingExposure(drop)>=exposure-.15f ||
                !CastleBotNavigation.Landing(Motor,drop.Point,out var top) || !drop.Matches(top) ||
                !RouteHazardAcceptable(feet,top.point) ||
                !CastleBotNavigation.TryLink(Motor,feet,top.point,out var route,out float speed) ||
                route!=CastleBotRoute.Drop)
            {
                if (diagnostics) LastRouteChange=$"Fire refuge rejected stale drop on {drop.surface.name} at {drop.Point:F2}";
                return;
            }
            drop.local=drop.surface.InverseTransformPoint(top.point);
            AdoptDisasterLanding(drop,speed);
            if (diagnostics) LastRouteChange=$"Fire refuge used fallback drop on {drop.surface.name} at {drop.Point:F2} risk {LandingExposure(drop):F2}";
        }

        void AdoptDisasterLanding(CastleBotLanding landing,float speed)
        {
            goal=landing;
            dropSpeed=speed;
            goalSince=Time.time;
            nextSense=0;
            hasGoal=true;
        }

        float LandingExposure(CastleBotLanding landing)
        {
            Vector3 point=landing.Point;
            float exposure=Mathf.Max(Population.DisasterCost(point,Motor.StandingHeight),BotHazardRisk.WaveSupportRisk(landing.body));
            return fireRetreat && !BotHazardRisk.HasWaveRisk && exposure<1 ? NearbyFireExposure(point) : exposure;
        }

        float NearbyFireExposure(Vector3 point)
        {
            // A clear tread beside the fire is an intermediate refuge while heat is still spreading.
            int hot=0;
            const float margin=1.8f;
            if (BotHazardRisk.InBlockFire(point+Vector3.right*margin,Motor.StandingHeight)) hot++;
            if (BotHazardRisk.InBlockFire(point-Vector3.right*margin,Motor.StandingHeight)) hot++;
            if (BotHazardRisk.InBlockFire(point+Vector3.forward*margin,Motor.StandingHeight)) hot++;
            if (BotHazardRisk.InBlockFire(point-Vector3.forward*margin,Motor.StandingHeight)) hot++;
            return hot>0 ? 1+hot*.25f : 0;
        }
#if UNITY_EDITOR
        public bool TryGetDiagnosticRefuge(int index,out CastleBotLanding landing)
        {
            if(index>=0 && index<refugeCount){landing=possibleRefuges[index];return true;}
            landing=default;return false;
        }
        public float LastPlanSenseDenied { get; private set; } = -1;
        public float LastFallbackSenseDenied { get; private set; } = -1;
        public float LastPlanSenseGranted { get; private set; } = -1;
#endif
        void Plan()
        {
            if(!BotPlanningBudget.TrySense(PlanningOwner,Population.Bots.Count))
            {
#if UNITY_EDITOR
                LastPlanSenseDenied=Time.time;
#endif
                nextPlan=Time.time+.12f;
                return;
            }
#if UNITY_EDITOR
            LastPlanSenseGranted=Time.time;
#endif
            BotPlanningBudget.BeginWork();
            try { PlanWork(); }
            finally { BotPlanningBudget.EndWork(); }
        }
        void PlanWork()
        {
            hasGoal=false;
            if(journey.Count>0&&TakeWaypoint())return;
            if(planner!=null)return;
            if (Time.time >= tripUntil || (!directedJourney && Vector3.Distance(transform.position, tripDestination) < 2))
            {
                if(!ObjectiveDestination(out tripDestination))
                {
                    directedJourney = false;
                    tripDestination=CastleBotJourneyPlanner.ChooseDestination(this,++tripNumber);
                }
                tripUntil=Time.time+Mathf.Max(5,Personality.travelSeconds)*variation;
                Activity="Exploring another part of the castle";
            }
            if (TryDirectDestination()) return;
            var walkingRoutes = Population.WalkingRoutes;
            var corridorOrigin = transform.position;
            var corridorDestination = tripDestination;
            var corridorWorld = Population.Session.world;
            int corridorRevision = walkingRoutes.Revision;
            int worldRevision = (corridorWorld as ISyncedWorld)?.Revision ?? 0;
            bool stableCorridor = walkingRoutes.CanReuseQueryMiss;
            if(walkingRoutes.TryWaypoint(this,tripDestination,out goal))
            {hasGoal=true;goalSince=Time.time;Intent="Following a walking corridor";return;}
            var remaining=tripDestination-transform.position;
            bool needsDeparture=remaining.y< -3||
                Motor.HasWalkableIsland&&Vector3.ProjectOnPlane(remaining,Vector3.up).sqrMagnitude>400;
            if(needsDeparture&&!CastleBotNavigation.ShouldStageAscent(transform.position,tripDestination,false)&&
                Time.time>=ascentCommittedUntil&&Time.time>=nextDeparture)
            {
                nextDeparture=Time.time+3;
                if(CastleBotJourneyPlanner.DepartureStage(this,tripDestination,out var departure,out var approach,out _))
                {
                    if(hasObjective)PushTransit(departure,25);
                    Activity="Taking a descending exit route";
                    if(RouteHazardAcceptable(transform.position, approach)&&RouteHazardAcceptable(approach, departure)&&CastleBotNavigation.Landing(Motor,departure,out var exitTop)&&CastleBotNavigation.Landing(Motor,approach,out var launchTop)&&CastleBotNavigation.Walkable(Motor,transform.position,launchTop.point)&&CastleBotNavigation.TryLink(Motor,launchTop.point,exitTop.point,out var exitRoute,out dropSpeed))
                    {
                        var exit=CastleBotLanding.FromHit(exitTop,exitRoute);
                        journey.Clear();
                        if(Vector3.Distance(transform.position,launchTop.point)<.08f)goal=exit;
                        else {goal=CastleBotLanding.FromHit(launchTop);journey.Enqueue(exit);}
                        hasGoal=true;goalSince=Time.time;return;
                    }
                }
            }
            reusablePlanner??=new CastleBotJourneyPlanner(this);
            reusablePlanner.Begin(tripDestination, HasDirectedJourney && !evadingDisaster);
            planner=reusablePlanner;Intent="Planning stepping stones";
            // Get moving on a safe local step while the longer search is spread over frames.
            if (!planner.PreserveSearchStart)
            {
                // A departure can redirect the route. An in-flight bake can change the query.
                bool retryCorridor = !stableCorridor || !walkingRoutes.CanReuseQueryMiss ||
                    corridorRevision != walkingRoutes.Revision ||
                    !ReferenceEquals(corridorWorld, Population.Session.world) ||
                    worldRevision != ((corridorWorld as ISyncedWorld)?.Revision ?? 0) ||
                    !corridorOrigin.Equals(transform.position) || !corridorDestination.Equals(tripDestination);
                LocalFallbackWork(retryCorridor);
            }
        }
        bool TryDirectDestination()
        {
            var feet = transform.position;
            float distance = Vector3.Distance(feet, tripDestination);
            var destination = tripDestination;
            bool partialWalk = distance > 20;
            if (partialWalk)
            {
                // Advance along a long deck using only one short, checked corridor per plan.
                if (!HasDirectedJourney || !Motor.Grounded || Motor.StandingSurface is not BoxCollider deck ||
                    deck.bounds.SqrDistance(destination) > .04f ||
                    !CastleBotNavigation.Landing(Motor, destination, out var far) || far.collider != deck)
                    return false;
                destination = Vector3.MoveTowards(feet, far.point, 6);
            }
            else if (!HasDirectedJourney && distance > 7) return false;
            if (!RouteHazardAcceptable(feet, destination) ||
                !CastleBotNavigation.Landing(Motor, destination, out var top) ||
                partialWalk && top.collider != Motor.StandingSurface) return false;

            CastleBotRoute route = CastleBotRoute.Walk;
            if (distance < 7)
            {
                if (!CastleBotNavigation.TryLink(Motor, feet, top.point, out route, out dropSpeed))
                    return TryDirectOutwardVault(feet, top);
            }
            else if (!CastleBotNavigation.Walkable(Motor, feet, top.point))
            {
                if (partialWalk) return false;
                var delta = top.point - feet;
                float drop = -delta.y;
                // A legal walk-off can be short across the gap even when the landing is far below.
                if (drop <= 0 || drop > CastleBotNavigation.MaximumDrop(Motor) || delta.x * delta.x + delta.z * delta.z > 49 ||
                    !CastleBotNavigation.TryLink(Motor, feet, top.point, out route, out dropSpeed) || route != CastleBotRoute.Drop)
                    return false;
            }

            var landing = CastleBotLanding.FromHit(top, route);
            if (route == CastleBotRoute.Climb && IsCoolingClimb(feet, landing)) return false;
            goal = landing;
            hasGoal = true;
            goalSince = Time.time;
            nextSense = 0;
            Intent = "Taking a direct " + route + " route";
            return true;
        }
        bool TryDirectOutwardVault(Vector3 feet, RaycastHit top)
        {
            float rise = top.point.y - feet.y;
            float jump = Motor.EffectiveJumpHeight;
            if (!HasDirectedJourney || evadingDisaster || rise <= jump || rise > jump + Motor.vaultMaxRise ||
                !BotPlanningBudget.TryEdge(PlanningOwner, Population.Bots.Count))
                return false;

            var landing = CastleBotLanding.FromHit(top, CastleBotRoute.OutwardVault);
            if (IsCoolingClimb(feet, landing) ||
                !CastleBotNavigation.OutwardVault(Motor, feet, top, out var outside, out var inward) ||
                !RouteHazardAcceptable(feet, outside) || !RouteHazardAcceptable(outside, top.point))
                return false;

            goal = landing;
            hasGoal = true;
            goalSince = Time.time;
            nextSense = 0;
            outwardVaultCollider = top.collider;
            outwardVaultOutside = outside;
            outwardVaultInward = inward;
            outwardVaultTarget = top.point;
            outwardVaultLaunchedAt = -1;
            outwardVaultTapped = false;
            climbStart = feet;
            if (diagnostics) LastRouteChange = $"Adopted an outward vault to {top.point:F3}";
            return true;
        }

        CastleBotCommand ReadOutwardVault(CastleSurvivor motor, float dt)
        {
            Vector3 target = goal.Point;
            var rules = ModeActorRuleView.Read(MatchRuntime.Current,gameObject);
            if (!outwardVaultCollider || !outwardVaultCollider.enabled ||
                (target - outwardVaultTarget).sqrMagnitude > .08f * .08f ||
                rules?.canJump == false || rules?.canClimb == false || rules?.canVault == false ||
                outwardVaultLaunchedAt >= 0 && Time.time - outwardVaultLaunchedAt > 2 ||
                motor.Grounded && outwardVaultLaunchedAt >= 0 && motor.StandingSurface != outwardVaultCollider)
            {
                RejectClimb(target);
                return default;
            }

            if (motor.Grounded && motor.StandingSurface == outwardVaultCollider)
            {
                Arrived();
                return default;
            }

            var command = new CastleBotCommand { look = outwardVaultInward };
            var outward = Vector3.ProjectOnPlane(outwardVaultOutside - transform.position, Vector3.up);
            if (outwardVaultLaunchedAt < 0)
            {
                if (!motor.Grounded || !GoalSafe()) { RejectClimb(target); return default; }
                outwardVaultLaunchedAt = Time.time;
                ++Jumps;
                command.jump = true;
                Intent = "Jumping outside an overhanging lip";
            }
            if (motor.Climbing)
            {
                command.look = -motor.ClimbNormal;
                command.move = command.look;
                command.climbHeld = true;
                Intent = "Climbing the upper lip";
            }
            else if (Vector3.Dot(outward, -outwardVaultInward) > .012f)
                command.move = Vector3.ClampMagnitude(outward / Mathf.Max(.005f, dt * motor.EffectiveWalkSpeed), 1);
            else
            {
                command.climbHeld = true;
                if (!outwardVaultTapped && target.y - transform.position.y <= motor.vaultMaxRise)
                {
                    outwardVaultTapped = true;
                    command.jump = true;
                }
                Intent = "Catching the upper lip";
            }
            return command;
        }

        bool TakeWaypoint()
        {
            while(journey.Count>0)
            {
                var candidate=journey.Dequeue();
                if(!candidate.surface||!CastleBotNavigation.Landing(Motor,candidate.Point,out var top)||!candidate.Matches(top)){if(diagnostics)LastRouteChange="discard missing/covered waypoint "+candidate.Point;continue;}
                float stagingTolerance=candidate.route==CastleBotRoute.Walk&&journey.Count>0&&journey.Peek().route!=CastleBotRoute.Walk?.025f:.3f;
                if(Vector3.Distance(candidate.Point,transform.position)<stagingTolerance)continue;
                if(!CastleBotNavigation.TryLink(Motor,transform.position,top.point,out var route,out dropSpeed))
                {
                    if(!CastleBotNavigation.Route(Motor,top.point,Abilities,out route)){if(diagnostics)LastRouteChange="cannot adopt "+candidate.route+" from "+transform.position+" to "+top.point;journey.Clear();return false;}
                }
                if (!RouteHazardAcceptable(transform.position, top.point) ||
                    route == CastleBotRoute.Climb && IsCoolingClimb(transform.position, candidate))
                { journey.Clear(); return false; }
                nextSense = 0;
                if(diagnostics)LastRouteChange="adopt "+route+" from "+transform.position+" to "+top.point;
                goal=candidate;goal.local=goal.surface.InverseTransformPoint(top.point);goal.route=route;hasGoal=true;goalSince=Time.time;
                Intent=route==CastleBotRoute.Walk?"Following a route":route==CastleBotRoute.Drop?"Dropping to a lower ledge":route==CastleBotRoute.Vault?"Jumping for an edge":"Crossing a gap";return true;
            }
            return false;
        }
        void LocalFallback()
        {
            if(!BotPlanningBudget.TrySense(PlanningOwner,Population.Bots.Count))
            {
#if UNITY_EDITOR
                LastFallbackSenseDenied=Time.time;
#endif
                nextPlan=Time.time+.12f;
                return;
            }
            BotPlanningBudget.BeginWork();
            try { LocalFallbackWork(); }
            finally { BotPlanningBudget.EndWork(); }
        }
        void LocalFallbackWork(bool tryWalkingCorridor = true)
        {
            if(tryWalkingCorridor && Population.WalkingRoutes.TryWaypoint(this,tripDestination,out goal))
            {hasGoal=true;goalSince=Time.time;Intent="Following a walking corridor";return;}
            // Local routes are consumed in this call. Disaster scans retain their own cursor across frames.
            using var lease = UnityEngine.Pool.ListPool<CastleBotLanding>.Get(out var nearby);
            CastleBotNavigation.Nearby(this, nearby);
            int checkedRoutes=0;
            foreach(var candidate in nearby)
            {
                if(checkedRoutes++>=32)break;
                if (!CastleBotNavigation.Landing(Motor, candidate.Point, out var top) || !candidate.Matches(top)) continue;
                if (!RouteHazardAcceptable(transform.position, top.point)) continue;
                if (!CastleBotNavigation.Route(Motor, top.point, Abilities, out var route, out float speed)) continue;
                if (route == CastleBotRoute.Climb && IsCoolingClimb(transform.position, candidate)) continue;
                nextSense = 0;
                if(diagnostics)LastRouteChange="adopt "+route+" from "+transform.position+" to "+top.point;
                goal=candidate;goal.local=goal.surface.InverseTransformPoint(top.point);goal.route=route;hasGoal=true;goalSince=Time.time;
                dropSpeed = speed;
                if (route == CastleBotRoute.Ability || Motor.transform != transform)
                    CastleBotNavigation.TryLink(Motor,transform.position,top.point,out _,out dropSpeed);
                Intent=route==CastleBotRoute.Walk?"Finding safer footing":route==CastleBotRoute.Vault?"Climbing a crate":"Crossing a gap";return;
            }
            Intent="Holding safe ground";nextPlan=Time.time+.25f*variation;
        }
        void Arrived()
        {
            if(goal.body){if(visits.Count>64)visits.Clear();visits[goal.body.GetInstanceID()]=Time.time;}
            if(recentStops.Count>=16){recentStops.RemoveAt(0);stopTimes.RemoveAt(0);}
            recentStops.Add(transform.position);stopTimes.Add(Time.time);
            hasGoal=false;
            if (evadingDisaster)
            {
                resumeRefuge=followingIntermediate;
                fireEscapeStep=false;
                nextDisasterPlan = 0;
                return;
            }
            if(journey.Count>0&&TakeWaypoint())return;
            bool completed=Time.time>=tripUntil||Vector3.Distance(transform.position,tripDestination)<(directedJourney?.35f:2);
            if(completed&&!directedJourney&&!hasObjective&&Population.ThreatCost(transform.position)<.3f)
            {
                float choose=Mathf.PerlinNoise(Seed+tripNumber,tripNumber*.731f);
                float restChance=Mathf.Lerp(.7f,.15f,Personality.journeyDrive);
                if(choose<restChance+Personality.hidePreference*.2f)
                {
                    Activity=choose<Personality.hidePreference?"Laying low for a while":"Chilling between trips";
                    waitUntil=Time.time+Personality.restSeconds*variation*(.6f+choose);Intent=Activity;nextPlan=waitUntil;
                }
                tripUntil=0;
            }
            WanderDirection=Quaternion.Euler(0,47+Seed%90,0)*WanderDirection;
        }
        bool AtDirectedDestination(CastleSurvivor motor)
        {
            if (!directedJourney || hasObjective || evadingDisaster || Time.time >= tripUntil ||
                !motor.Grounded || motor.Climbing || !motor.StandingSurface) return false;
            var offset = transform.position - tripDestination;
            if (Mathf.Abs(offset.y) > .12f || offset.x * offset.x + offset.z * offset.z > .14f * .14f) return false;
            return CastleBotNavigation.Ground(tripDestination + Vector3.up * .18f, .38f, out var support) &&
                support.collider == motor.StandingSurface && Mathf.Abs(support.point.y - tripDestination.y) <= .13f;
        }

        static readonly Unity.Profiling.ProfilerMarker MovementCommandMarker = new("DJ.Bot.MovementCommand");
        bool TryEscapeSinkingGround(CastleSurvivor motor, out CastleBotCommand command)
        {
            command = default;
            if (Time.time >= sandRefugeUntil || !StableLanding(sandRefuge))
                sandRefuge = default;
            if (sandEscapeFace && motor.Climbing)
            {
                command.look = command.move = -motor.ClimbNormal;
                if (!followingSandFace)
                {
                    var right = Vector3.Cross(Vector3.up, command.look).normalized;
                    bool sameStart = (transform.position - previousSandClimbStart).sqrMagnitude < 2.25f;
                    if (sandTraverseSide == 0)
                        sandTraverseSide = Vector3.Dot(tripDestination - transform.position, right) >= 0 ? 1 : -1;
                    else if (sameStart)
                        sandTraverseSide = -sandTraverseSide;
                    if (sandRefuge.surface)
                    {
                        float alongWall = Vector3.Dot(sandRefuge.Point - transform.position, right);
                        if (Mathf.Abs(alongWall) > .5f) sandTraverseSide = Mathf.Sign(alongWall);
                    }
                    previousSandClimbStart = transform.position;
                    followingSandFace = true;
                }
                LookForSandLanding(motor, ref command);
                command.climbHeld = true;
                Intent = "Climbing out of the sand";
                return true;
            }
            followingSandFace = false;
            if (!motor.Sinking || motor.CarryingFlag || !motor.climbingEnabled ||
                ModeActorRuleView.Read(MatchRuntime.Current, gameObject)?.canClimb == false)
            {
                sandEscapeFace = null;
                sandEscapeLanding = default;
                return false;
            }
            if (!sandEscapeFace && hasGoal && goal.route == CastleBotRoute.Climb && StableLanding(goal))
                return false;
            var chest = transform.position + Vector3.up * (motor.StandingHeight * .8f);
            const float searchDistance = 2.5f;
            if (Time.time >= nextSandProbe && BotPlanningBudget.TryEdge(PlanningOwner, Population.Bots.Count))
            {
                BotPlanningBudget.BeginWork();
                try
                {
                    // Share the existing probe budget between finding a grip and looking for its exit.
                    if (!sandRefuge.surface && probeSandRefuge)
                    {
                        probeSandRefuge = false;
                        ProbeSandRefuge(motor);
                        nextSandProbe = Time.time + .07f;
                    }
                    else
                    {
                        probeSandRefuge = true;
                        Vector3 direction = sandEscapeFace ? sandEscapeHeading :
                            Quaternion.Euler(0, 45 * (sandRefuge.surface ? sandProbeDirection / 2 : sandProbeDirection), 0) * Vector3.forward;
                        if (!sandEscapeFace && sandRefuge.surface && (sandProbeDirection & 1) == 0)
                            direction = Vector3.ProjectOnPlane(sandRefuge.Point - transform.position, Vector3.up).normalized;
                        sandEscapeFace = null;
                        if (Physics.Raycast(chest, direction, out var hit, searchDistance, CastleBotNavigation.QueryMask,
                                QueryTriggerInteraction.Ignore) && Mathf.Abs(hit.normal.y) < .35f &&
                            (TraversalCollision.ClimbMask & (1 << hit.collider.gameObject.layer)) != 0 &&
                            Climbables.TryGet(hit.collider, out var grip) && grip.CanClimb && grip.Grip > 0 &&
                            (motor.ClimbPermission == null || motor.ClimbPermission(grip)) &&
                            (MatchRuntime.Current == null || MatchRuntime.Current.CanClimb(gameObject, grip)))
                        {
                            sandEscapeFace = hit.collider;
                            sandEscapeHeading = direction;
                        }
                        sandProbeDirection = (sandProbeDirection + 1) % (sandRefuge.surface ? 16 : 8);
                        nextSandProbe = Time.time + (sandEscapeFace ? .20f : .07f);
                    }
                }
                finally { BotPlanningBudget.EndWork(); }
            }
            if (!sandEscapeFace || !sandEscapeFace.enabled || !sandEscapeFace.gameObject.activeInHierarchy)
                return false;
            motor.ClimbLandingGoal = null;
            command.look = command.move = sandEscapeHeading;
            command.climbHeld = true;
            Intent = "Reaching for a grip above the sand";
            return true;
        }
        void ProbeSandRefuge(CastleSurvivor motor)
        {
            Vector3 feet = transform.position;
            int sample = sandRefugeProbe;
            sandRefugeProbe = (sample + 1) % 16;
            float distance = sample < 8 ? 6 : 3;
            float height = Mathf.Clamp(motor.climbSpeed * motor.climbGripSeconds, 2, 10);
            Vector3 heading = Quaternion.Euler(0, 45 * (sample % 8), 0) * Vector3.forward;
            Vector3 origin = feet + heading * distance + Vector3.up * height;
            if (!CastleBotNavigation.Ground(origin, height - .15f, out var hit) ||
                hit.normal.y < .85f || !CastleBotLanding.SupportBody(hit) ||
                !CastleBotNavigation.Room(motor, hit.point + Vector3.up * .04f) ||
                !RouteHazardAcceptable(feet, hit.point)) return;
            sandRefuge = CastleBotLanding.FromHit(hit);
            sandRefugeUntil = Time.time + motor.climbGripSeconds + 2;
        }

        void LookForSandLanding(CastleSurvivor motor, ref CastleBotCommand command)
        {
            Vector3 feet = transform.position;
            float rise = motor.vaultMaxRise + .10f;
            if (sandEscapeLanding.surface)
            {
                var offset = sandEscapeLanding.Point - feet;
                if (!StableLanding(sandEscapeLanding) || offset.y < -.10f || offset.y > rise ||
                    Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude > 2.4f)
                    sandEscapeLanding = default;
            }
            if (!sandEscapeLanding.surface && Time.time >= nextSandProbe &&
                BotPlanningBudget.TryEdge(PlanningOwner, Population.Bots.Count))
            {
                BotPlanningBudget.BeginWork();
                try
                {
                    // Try the lip under the climber, then its two shoulders and the top beyond the face.
                    var right = Vector3.Cross(Vector3.up, command.look).normalized;
                    int index = sandProbeDirection++ % 4;
                    float side = index == 1 ? -.65f : index == 2 ? .65f : 0;
                    float forward = index == 3 ? .45f : -.18f;
                    Vector3 origin = feet + Vector3.up * rise + command.look * forward + right * side;
                    if (CastleBotNavigation.Ground(origin, rise + .08f, out var top) &&
                        top.normal.y >= .85f && CastleBotLanding.SupportBody(top) &&
                        CastleBotNavigation.Room(motor, top.point + Vector3.up * .04f) &&
                        RouteHazardAcceptable(feet, top.point))
                        sandEscapeLanding = CastleBotLanding.FromHit(top);
                    nextSandProbe = Time.time + .10f;
                }
                finally { BotPlanningBudget.EndWork(); }
            }
            motor.ClimbLandingGoal = sandEscapeLanding.surface ? sandEscapeLanding.Point : null;
            var tangent = Vector3.Cross(Vector3.up, command.look).normalized;
            if (sandEscapeLanding.surface)
            {
                command.move += tangent * Mathf.Clamp(Vector3.Dot(sandEscapeLanding.Point - feet, tangent) * 2, -.7f, .7f);
            }
            else if (sandRefuge.surface)
            {
                Vector3 offset = sandRefuge.Point - feet;
                Vector3 horizontal = Vector3.ProjectOnPlane(offset, Vector3.up);
                bool withinMantle = offset.y >= -.1f && offset.y <= rise && horizontal.sqrMagnitude <= 1.6f * 1.6f;
                if (withinMantle) motor.ClimbLandingGoal = sandRefuge.Point;
                else
                {
                    // A shelf behind a deep wall needs a corner approach. Holding forward only climbs past it.
                    bool behindWall = Mathf.Abs(Vector3.Dot(horizontal, command.look)) > 1.6f;
                    float side = behindWall ? sandTraverseSide : Mathf.Clamp(Vector3.Dot(horizontal, tangent), -1, 1);
                    command.move = command.look * Mathf.Clamp(offset.y - rise * .5f, -1, 1) + tangent * (.85f * side);
                }
            }
            else command.move += tangent * (.85f * sandTraverseSide);
        }
        CastleBotCommand ReadMovementCommand(CastleSurvivor motor,float dt)
        {
            using var measurement = MovementCommandMarker.Auto();
            walkContactTime = motor.WalkingBlockedByContact && hasGoal && goal.route == CastleBotRoute.Walk
                ? walkContactTime + dt : 0;
            bool walkingStalledAgainstEdge = walkContactTime >= .12f && Time.time - goalSince >= .12f;
            holdingDirectedDestination = false;
            if(!isActiveAndEnabled||Respawning||!Population)return default;
            UpdateObjectives();
            if(motor.Climbing&&!wasObjectiveClimbing)Climbs++;
            wasObjectiveClimbing=motor.Climbing;
            if(diagnostics)DebugState="grounded="+motor.Grounded+" goal="+hasGoal+" planner="+(planner!=null)+" planIn="+(nextPlan-Time.time)+" budget="+BotPlanningBudget.EdgesUsed+" vault="+motor.Vaulting+" wait="+(waitUntil-Time.time);
            var command=new CastleBotCommand();
            if(motor.Vaulting){Intent="Vaulting";return command;}
            if ((motor.Sinking || sandEscapeFace) && TryEscapeSinkingGround(motor, out command)) return command;
            UpdateDisasterResponse();
            ResumeRequestedTravel(motor);
            if (AtDirectedDestination(motor))
            {
                holdingDirectedDestination = true;
                hasGoal = false;
                StopJourneySearch();
                journey.Clear();
                Intent = "Holding on the requested support";
                return command;
            }
            if (evadingDisaster && !hasGoal) return command;
            if (hasGoal && motor.Grounded && !motor.Climbing && Time.time >= nextSense &&
                !RouteHazardAcceptable(transform.position, goal.Point))
            {
                hasGoal = false;
                journey.Clear();
                StopJourneySearch();
                nextPlan = Time.time + .2f + Mathf.Repeat(Seed, .15f);
            }
            if(TacticalHold&&motor.Grounded&&Population.ThreatCost(transform.position)<1)
            {
                StopJourneySearch();journey.Clear();hasGoal=false;
                if(!objectiveReached){ObjectivesReached++;objectiveReached=true;}
                command.look=Population.Session.world.Center-transform.position;return command;
            }
            motor.ClimbLandingGoal=hasGoal&&goal.route==CastleBotRoute.Climb?goal.Point:null;
            if(hasGoal&&goal.route==CastleBotRoute.Climb)
            {
                if (trackedClimbSince != goalSince)
                {
                    trackedClimbSince = goalSince;
                    climbStart = transform.position;
                    nextClimbLandingCheck = 0;
                }
                var end=goal.Point;
                if (!goal.surface || !goal.surface.gameObject.activeInHierarchy ||
                    Time.time - goalSince > Mathf.Max(4, motor.climbGripSeconds + 2) ||
                    traversalProgress.StalledFor >= 2.5f)
                {
                    RejectClimb(end);
                    return command;
                }
                if (Time.time >= nextClimbLandingCheck)
                {
                    nextClimbLandingCheck = Time.time + .2f;
                    if (!GoalSafe())
                    {
                        RejectClimb(end);
                        return command;
                    }
                }
                if(motor.Grounded&&Mathf.Abs(end.y-transform.position.y)<.3f&&Vector3.Distance(end,transform.position)<.5f){Arrived();return command;}
                var flat=Vector3.ProjectOnPlane(end-transform.position,Vector3.up);
                if(motor.Climbing)
                {
                    var normal=motor.ClimbNormal;
                    var right=Vector3.Cross(Vector3.up,-normal).normalized;
                    command.look=-normal;command.climbHeld=true;
                    command.move=-normal+right*Mathf.Clamp(Vector3.Dot(flat,right)*2,-.75f,.75f);
                    Intent="Climbing toward a landing";
                }
                else if(CastleBotNavigation.ClimbLink(motor,transform.position,end,out var face))
                {
                    var normal=face.normal;command.look=-normal;command.climbHeld=true;
                    var stage=face.point+normal*(motor.Capsule.radius+.025f);stage.y=transform.position.y;
                    if(!motor.Climbing&&motor.Grounded&&Vector3.Distance(stage,transform.position)>.12f)
                        command.move=Vector3.ClampMagnitude(stage-transform.position,1)*.5f;
                    else
                    {
                        command.climbHeld=true;
                        var right=Vector3.Cross(Vector3.up,-normal).normalized;
                        command.move=-normal+right*Mathf.Clamp(Vector3.Dot(flat,right)*2,-.7f,.7f);
                        Intent="Climbing a real surface";
                    }
                }
                else RejectClimb(end);
                return command;
            }
            if(playfulHop)
            {if(!motor.Grounded||Time.time-hopStarted<.2f)return command;playfulHop=false;}
            bool danger=Population.ThreatCost(transform.position)>1;
            if(danger){if(Time.time<waitUntil)nextPlan=0;waitUntil=0;Activity="Escaping mayhem";}
            if(Time.time<waitUntil&&motor.Grounded&&!danger){command.look=Population.Session.Player.transform.position-transform.position;return command;}
            if(planner!=null&&motor.Grounded)
            {
                if(planner.Complete)
                {
                    if(diagnostics){LastRouteSearch=planner.Diagnostics;for(int i=0;i<Mathf.Min(4,planner.Result.Count);i++)LastRouteSearch+=" ["+planner.Result[i].route+" "+planner.Result[i].Point+"]";}
                    foreach(var waypoint in planner.Result)journey.Enqueue(waypoint);StopJourneySearch();
                    if (!TakeWaypoint())
                    {
                        LocalFallback();
                        if (!hasGoal)
                        {
                            if (!directedJourney && !hasObjective) tripUntil = 0;
                            nextPlan = Time.time + .35f + Mathf.Repeat(Seed, .25f);
                        }
                    }
                }
            }
            if(planner!=null&&!planner.PreserveSearchStart&&!hasGoal&&motor.Grounded&&Time.time>=nextFallback)
            {nextFallback=Time.time+.25f;LocalFallback();}
            if(!evadingDisaster&&Time.time>=nextPlan&&motor.Grounded)
            {
                nextPlan=Time.time+Personality.decisionInterval*variation;
                if (hasGoal && (!GoalSafe() || planner == null && Time.time - goalSince > 7))
                {
                    if (diagnostics) LastRouteChange = "Landing invalid or waypoint timed out at " + goal.Point;
                    hasGoal=false;journey.Clear();StopJourneySearch();
                }
                if(danger&&hasGoal&&Population.ThreatCost(goal.Point)>Population.ThreatCost(transform.position)){hasGoal=false;journey.Clear();StopJourneySearch();if(!directedJourney&&!hasObjective)tripUntil=0;}
                if(!hasGoal&&planner==null)Plan();
            }
            if(hasGoal&&(!goal.surface||!goal.surface.gameObject.activeInHierarchy))
            {
                // A removed landing must not resolve to world origin mid-flight.
                hasGoal=false;journey.Clear();StopJourneySearch();nextPlan=0;
            }
            if(!hasGoal)
            {
                command.look=Population.Session.Player.transform.position-transform.position;
                return command;
            }
            if (goal.route == CastleBotRoute.OutwardVault) return ReadOutwardVault(motor, dt);
            if(goal.route==CastleBotRoute.Climb)
            {
                command.look=Vector3.ProjectOnPlane(goal.Point-transform.position,Vector3.up).normalized;
                return command;
            }
            if(goal.route==CastleBotRoute.Walk&&journey.Count>0&&!PrecisionTraversal)SmoothWalkingRoute();
            var destination=goal.Point;var delta=Vector3.ProjectOnPlane(destination-transform.position,Vector3.up);float distance=delta.magnitude;
            // AtDirectedDestination already holds the bot when its feet have the requested support.
            // Until then a final walk may need to cross a seam within the ordinary waypoint radius.
            bool finalDirectedWalk = directedJourney && !hasObjective && !evadingDisaster && journey.Count == 0 &&
                (destination - tripDestination).sqrMagnitude <= .025f * .025f;
            bool preciseWalk = goal.route == CastleBotRoute.Walk &&
                (finalDirectedWalk || journey.Count > 0 && journey.Peek().route != CastleBotRoute.Walk);
            float arrival = preciseWalk ? .025f : .12f;
            bool groundedAtWaypoint = motor.Grounded && (goal.route != CastleBotRoute.StepJump ||
                motor.StandingSurface && (goal.body ? motor.StandingBody == goal.body :
                    motor.StandingSurface.transform == goal.surface));
            if(distance<arrival&&Mathf.Abs(destination.y-transform.position.y)<.3f&&groundedAtWaypoint)
            {
                Arrived();return command;
            }
            if(goal.route==CastleBotRoute.Ability)
                foreach(var ability in Abilities)if(ability.TryTraverse(motor,destination,out command))return command;
            Vector3 direction=delta.normalized;command.look=direction;
            if(Time.time>=nextSense)
            {
                nextSense=Time.time+.09f;
                // A safe staging point can be close to a lip. Never probe beyond
                // that point and mistake the intended gap for an unsafe approach.
                float lookAhead=Mathf.Min(distance,Mathf.Max(.15f,motor.EffectiveWalkSpeed*.15f));
                var feet = transform.position;
                usingShortWalkingPreview = false;
                safeAhead = !motor.Grounded || goal.route != CastleBotRoute.Walk ||
                    CastleBotNavigation.WalkingStep(motor, feet, feet + direction * lookAhead, out walkingBlock, out walkingBlockedAt);
                if (!safeAhead && lookAhead > .22f)
                {
                    // At a crest or lip, a distant probe can see a different floor.
                    // Advance only across the locally confirmed segment and recheck.
                    safeAhead = CastleBotNavigation.WalkingStep(motor, feet, feet + direction * .22f,
                        out walkingBlock, out walkingBlockedAt);
                    usingShortWalkingPreview = safeAhead;
                    nextSense = Time.time + .025f;
                }
            }
            float pace=Mathf.Min(1,Personality.pace*variation);
            if(diagnostics)DebugState+=" route="+goal.route+" distance="+distance+" rise="+(destination.y-transform.position.y)+" ahead="+safeAhead+" angle="+Vector3.Angle(transform.forward,direction);
            if(motor.Grounded)
            {
                if(Time.time<waitUntil)return command;
                // A finished vault may leave us a short walk from the sampled top point.
                if (goal.route != CastleBotRoute.Walk && goal.route != CastleBotRoute.StepJump && Mathf.Abs(destination.y-transform.position.y)<.18f &&
                    CastleBotNavigation.Walkable(motor, transform.position, destination))
                {
                    goal.route = CastleBotRoute.Walk;
                    nextSense = 0;
                }
                bool needsJump=goal.route is CastleBotRoute.Jump or CastleBotRoute.Vault or CastleBotRoute.StepJump;
                if(needsJump)
                {
                    if (goal.route == CastleBotRoute.StepJump && stepJumpLaunched)
                    {
                        if (diagnostics) LastRouteChange = "Step jump landed short of its waypoint";
                        hasGoal = false;
                        journey.Clear();
                        nextPlan = Time.time + .2f;
                        return command;
                    }
                    // Keep the climb goal while turning. Discarding it here makes the
                    // idle/social gaze turn back toward the human before alignment finishes.
                    if(Time.time<nextJump||Vector3.Angle(transform.forward,direction)>=25){Intent="Lining up jump";return command;}
                    command.jump=true;stepJumpLaunched = goal.route == CastleBotRoute.StepJump;pace=Mathf.Clamp(dropSpeed/Mathf.Max(.1f,motor.EffectiveWalkSpeed),.08f,1);nextJump=Time.time+.1f;Jumps++;Intent="Jumping";
                }
                else if(goal.route==CastleBotRoute.Drop)
                {
                    if(Vector3.Angle(transform.forward,direction)>20)return command;
                    pace=Mathf.Clamp(dropSpeed/Mathf.Max(.1f,motor.EffectiveWalkSpeed),.08f,1);
                }
                else if (!safeAhead || walkingStalledAgainstEdge)
                {
                    if (fireEscapeStep) { RejectFireWalkingStep(); return command; }
                    if ((walkingStalledAgainstEdge || walkingBlock == CastleBotNavigation.WalkBlock.Capsule) &&
                        Time.time >= nextLowStepJump &&
                        CastleBotNavigation.TryLowStepJump(this, transform.position, direction, distance, out var step))
                    {
                        goal = step;
                        stepJumpLaunched = false;
                        dropSpeed = motor.EffectiveWalkSpeed;
                        goalSince = Time.time;
                        walkContactTime = 0;
                        nextLowStepJump = Time.time + 1.25f;
                        nextSense = 0;
                        if (diagnostics) LastRouteChange = $"Broke walking corridor with a supported step jump to {step.Point:F3}";
                        return command;
                    }
                    if (diagnostics) LastRouteChange = walkingStalledAgainstEdge
                        ? $"Motor walk stalled at {transform.position:F3} toward {goal.Point:F3}"
                        : $"Walking preview {walkingBlock} at {walkingBlockedAt:F3} toward {goal.Point:F3}";
                    hasGoal=false;journey.Clear();nextPlan=Time.time+.1f;return command;
                }
                else
                {
                    float maxStep = usingShortWalkingPreview ? Mathf.Min(distance, .11f) : distance;
                    pace = Mathf.Min(pace, maxStep / Mathf.Max(.001f, motor.EffectiveWalkSpeed * dt));
                }
            }
            else
            {
                pace=1;
                // Use the ordinary second jump press only when its real ledge query succeeds.
                if (goal.route == CastleBotRoute.StepJump)
                    pace = Mathf.Clamp01(distance / Mathf.Max(.001f, motor.EffectiveWalkSpeed * dt));
                else if(Time.time>=nextJump&&Time.time>=nextVaultProbe)
                {
                    nextVaultProbe=Time.time+.06f;
                    if(motor.TryFindLedge(out _,out var ledge)&&Mathf.Abs(ledge.y-destination.y)<.4f){command.jump=true;nextJump=Time.time+.12f;Intent="Catching a ledge";}
                }
                if(goal.route==CastleBotRoute.Drop)pace=Mathf.Clamp(dropSpeed/Mathf.Max(.1f,motor.EffectiveWalkSpeed),.08f,1);
                if(goal.route==CastleBotRoute.Vault)pace=Mathf.Clamp(dropSpeed/Mathf.Max(.1f,motor.EffectiveWalkSpeed),.08f,1);
                if(goal.route is CastleBotRoute.Jump or CastleBotRoute.Drop)
                {
                    float remaining=(motor.VerticalSpeed+Mathf.Sqrt(Mathf.Max(0,motor.VerticalSpeed*motor.VerticalSpeed+
                        2*motor.gravity*(transform.position.y-destination.y))))/motor.gravity;
                    if(remaining>.03f)
                    {
                        float time=destination.y<transform.position.y-1?Mathf.Max(.05f,remaining-.07f):remaining;
                        pace=Mathf.Clamp01(distance/(motor.EffectiveWalkSpeed*time));
                    }
                }
            }
            command.move=direction*pace;
            // Never shuffle off a safe ledge to make a purely cosmetic joke.
            if(motor.Grounded&&goal.route==CastleBotRoute.Walk&&!command.jump&&safeAhead&&Time.time>=nextJump&&!hasObjective&&Personality.goofiness>.5f&&Population.ThreatCost(transform.position)<.1f&&Mathf.PerlinNoise(Seed,Time.time*.1f)>.86f)
            {command.jump=true;command.move=Vector3.zero;playfulHop=true;hopStarted=Time.time;nextJump=Time.time+3;Jumps++;Intent="Playful hop";}
            return command;
        }
        void OnDestroy(){if (PlanningOwner != 0) BotPlanningBudget.RemoveOwner(PlanningOwner);ReleaseExecution("Actor destroyed");if(Motor&&ReferenceEquals(Motor.InputDriver,this))Motor.InputDriver=null;}
    }
}
