using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.Core;
using DeadlyJenga.CastlePrototype;

namespace DeadlyJenga.CastleBots
{
    public enum BotActionKind { Explore, Travel, Guard, Escort, Attack, Evade, Contest, Recover, Disabled }
    public enum BotMovementState { Moving, Traversing, Holding, Planning, Recovering, Blocked, Disabled }

    public struct BotTraversalProgress
    {
        Vector3 sampledFeet;
        float sampledAt;
        bool sampled;
        public float StalledFor { get; private set; }
        public void Reset(){sampled=false;StalledFor=0;}
        public void Observe(Vector3 feet,bool grounded,float now,float tolerance)
        {
            if(!sampled||grounded||now<sampledAt)
            {sampled=true;sampledFeet=feet;sampledAt=now;StalledFor=0;return;}
            if(now-sampledAt<.5f)return;
            StalledFor=Vector3.Distance(feet,sampledFeet)>=tolerance?0:StalledFor+now-sampledAt;
            sampledFeet=feet;sampledAt=now;
        }
    }

    public sealed partial class CastleBotBrain
    {
        struct Transit { public Vector3 destination; public float until; public bool recovering,ascending; }
        bool transitAscending;
        BotTraversalProgress traversalProgress;
        float ascentCommittedUntil;
        readonly Stack<Transit> transitReturns=new Stack<Transit>();
        void PushTransit(Vector3 destination,float seconds)
        {
            if(transitReturns.Count>=8)transitReturns.Clear();
            transitReturns.Push(new Transit{destination=tripDestination,until=Mathf.Max(10,tripUntil-Time.time),recovering=recovering,ascending=transitAscending});
            transitAscending=destination.y>transform.position.y+.5f;
            recovering=true;recoveryPoint=destination;recoveryUntil=Time.time+seconds;
            SetRouteDestination(destination,seconds);
        }
        void ResumeTransit(Vector3 objective)
        {
            if(transitAscending&&transform.position.y>=recoveryPoint.y-.4f)ascentCommittedUntil=Time.time+30;
            if(transitReturns.Count>0)
            {
                var parent=transitReturns.Pop();recovering=parent.recovering;transitAscending=parent.ascending;recoveryPoint=parent.destination;
                recoveryUntil=Time.time+parent.until;SetRouteDestination(parent.destination,parent.until);
            }
            else {recovering=false;transitAscending=false;SetRouteDestination(objective,60);}
            nextDeparture=0;progressHeight=transform.position.y;objectiveProgressAt=Time.time;
        }
        public bool AcceptsSocialMovement => !evadingDisaster && !suitAvoidingDisaster && !hasObjective && !HasRequestedTravel && (!directedJourney || Time.time >= tripUntil) && (MatchRuntime.Current==null||MatchRuntime.Current.Rules.mode==GameModeKind.Demo);
        internal bool IsLobbyBot => Population && Population.Session?.lobbyWorld != null;
        Vector3 lobbyDestination, lobbyWalkDirection;
        float lobbyWalkUntil, nextLobbyWalkProbe;

        internal void SetLobbyWalkDestination(Vector3 point, float seconds)
        {
            lobbyDestination = point;
            lobbyWalkUntil = Time.time + seconds;
            nextLobbyWalkProbe = 0;
        }

        CastleBotCommand ReadLobbyWalk(CastleSurvivor motor, float dt)
        {
            motor.ClimbLandingGoal = null;
            var feet = transform.position;
            var offset = Vector3.ProjectOnPlane(lobbyDestination - feet, Vector3.up);
            if (!motor.Grounded || Time.time >= lobbyWalkUntil || offset.sqrMagnitude < .16f)
            {
                lobbyWalkDirection = Vector3.zero;
                DesiredSpeed = 0;
                MovementState = motor.Grounded ? BotMovementState.Holding : BotMovementState.Traversing;
                Intent = motor.Grounded ? "Socializing in the lobby" : "Finding lobby footing";
                StationaryReason = Intent;
                return default;
            }
            if (Time.time >= nextLobbyWalkProbe)
            {
                nextLobbyWalkProbe = Time.time + .23f + Mathf.Repeat(Seed, .07f);
                var direct = offset.normalized;
                float reach = Mathf.Min(offset.magnitude, 1.45f);
                // A short floor and capsule check allows walks around terminals without planning a climb over them.
                if (CastleBotNavigation.WalkingStep(motor, feet, feet + direct * reach))
                    lobbyWalkDirection = direct;
                else
                {
                    var preferred = lobbyWalkDirection;
                    lobbyWalkDirection = Vector3.zero;
                    float best = float.NegativeInfinity;
                    for (int angle = 45; angle <= 135; angle += 45)
                    for (int side = -1; side <= 1; side += 2)
                    {
                        var test = Quaternion.Euler(0, angle * side, 0) * direct;
                        float score = Vector3.Dot(direct, test) + .45f * Vector3.Dot(preferred, test);
                        if (score <= best || !CastleBotNavigation.WalkingStep(motor, feet, feet + test * reach)) continue;
                        best = score;
                        lobbyWalkDirection = test;
                    }
                }
            }
            var move = Steer(lobbyWalkDirection * Mathf.Min(.7f, offset.magnitude), dt);
            DesiredSpeed = move.magnitude * motor.EffectiveWalkSpeed;
            MovementState = move.sqrMagnitude > .01f ? BotMovementState.Moving : BotMovementState.Blocked;
            Intent = move.sqrMagnitude > .01f ? "Walking to a lobby gathering" : "Waiting for a clear lobby path";
            StationaryReason = move.sqrMagnitude > .01f ? "" : Intent;
            return new CastleBotCommand { move = move, look = lobbyWalkDirection };
        }

        public BotActionKind CurrentAction { get; private set; }
        public BotMovementState MovementState { get; private set; }
        public string StationaryReason { get; private set; } = "Starting";
        public string LastTransition { get; private set; } = "Spawned";
        public float PlannerAge => planner == null ? 0 : planner.Age;
        public int Recoveries { get; private set; }
        public float MovingSeconds { get; private set; }
        public float UnexplainedIdleSeconds { get; private set; }
        public float LongestIdle { get; private set; }
        public float DesiredSpeed { get; private set; }
        public float ActualSpeed { get; private set; }
        public float ActionStartedAt { get; private set; }
        internal bool PlanningPending => planner!=null&&!planner.Complete&&Motor&&Motor.Grounded&&!Motor.Vaulting&&!Motor.Climbing;
        internal float PlanningPriority => Time.time-lastPlanningService+(Motor.CarryingFlag?.5f:0)+(hasGoal?0:.25f);
        string actionKey="";
        float lastPlanningService,nextDeparture;
        internal void AdvancePlanning()
        {
            if(!PlanningPending)return;
            int before=BotPlanningBudget.EdgesUsed;
            planner.Advance(12);
            if(BotPlanningBudget.EdgesUsed!=before||planner.Complete)lastPlanningService=Time.time;
        }
        float nextFallback, idleFor, nextRecoveryAttempt, progressSampleAt, progressDistance, nextRouteSmoothing;
        Vector3 lastFeet, steeringVelocity;
        bool observedFeet;

        void Transition(BotActionKind action, string reason)
        {
            if(CurrentAction==action&&actionKey==reason)return;
            actionKey=reason;
            LastTransition = CurrentAction + " -> " + action + ": " + reason;
            CurrentAction = action; ActionStartedAt = Time.time;
        }
        bool TacticalHold
        {
            get
            {
                if (!hasObjective || recovering || evadingDisaster ||
                    selectedObjective.kind is not (BotObjectiveKind.Travel or BotObjectiveKind.Guard or BotObjectiveKind.Contest or BotObjectiveKind.Escort))
                    return false;
                float radius = Mathf.Max(.35f, selectedObjective.radius * .75f);
                if (selectedObjective.kind == BotObjectiveKind.Travel && selectedObjective.radius > 0)
                    radius = Mathf.Min(radius, selectedObjective.radius);
                return (transform.position - selectedObjective.position).sqrMagnitude <= radius * radius;
            }
        }

        static readonly Unity.Profiling.ProfilerMarker CommandMarker = new("DJ.Bot.Command");
        static readonly Unity.Profiling.ProfilerMarker SteeringMarker = new("DJ.Bot.Steering");
        public CastleBotCommand ReadCommand(CastleSurvivor motor, float dt)
        {
            using var measure = CommandMarker.Auto();
            ValidateExecutionLease();
            if(observedFeet)ActualSpeed=Vector3.Distance(transform.position,lastFeet)/Mathf.Max(.001f,dt);
            if(observedFeet&&Vector3.Distance(transform.position,lastFeet)>Mathf.Max(3,motor.EffectiveWalkSpeed*dt*4))
            {StopJourneySearch();journey.Clear();hasGoal=false;waitUntil=0;nextPlan=0;steeringVelocity=Vector3.zero;idleFor=0;}
            lastFeet=transform.position;observedFeet=true;
            var rules=ModeActorRuleView.Read(MatchRuntime.Current,gameObject);
            if(!motor.Alive || rules?.moveScale<=0 || !isActiveAndEnabled || Respawning)
            {
                ResetCombat();
                ReleaseExecution("Round or life state prevents execution");
                Transition(BotActionKind.Disabled,"Round or life state prevents movement");
                MovementState=BotMovementState.Disabled;StationaryReason="Round or life state";idleFor=0;DesiredSpeed=0;return default;
            }
            if (IsLobbyBot) return ReadLobbyWalk(motor, dt);
            traversalProgress.Observe(transform.position,motor.Grounded,Time.time,Mathf.Clamp(motor.EffectiveWalkSpeed*.04f,.03f,.12f));
            PrepareBotWeapon();
            var command=ReadMovementCommand(motor,dt);
            if (holdingDirectedDestination)
            {
                Transition(BotActionKind.Travel, "Directed arrival");
                MovementState = BotMovementState.Holding;
                StationaryReason = Intent;
                idleFor = DesiredSpeed = 0;
                return command;
            }
            bool flying = (!evadingDisaster || suitFlying) && TryBotSuitFlight(ref command);
            bool avoidingDisaster = evadingDisaster || suitAvoidingDisaster;
            bool fighting = !avoidingDisaster && ReadCombatCommand(ref command);
            if (avoidingDisaster) ResetCombat();
            if(flying)
            {
                MovementState=BotMovementState.Traversing;StationaryReason="Powered flight";
                idleFor=0;DesiredSpeed=command.suitVelocity.magnitude;
                if (suitAvoidingDisaster) Transition(BotActionKind.Evade, "Powered flight away from disaster exposure");
                else Transition(BotActionKind.Travel, "Powered flight");
                PublishExecution();return command;
            }
            var action=directedJourney && Time.time < tripUntil ? BotActionKind.Travel : BotActionKind.Explore;
            // The Core enum order is not a behavior contract.
            if(hasObjective)action=selectedObjective.kind switch
            { BotObjectiveKind.Guard=>BotActionKind.Guard, BotObjectiveKind.Escort=>BotActionKind.Escort,
              BotObjectiveKind.Attack=>BotActionKind.Attack, BotObjectiveKind.Evade=>BotActionKind.Evade,
              BotObjectiveKind.Contest=>BotActionKind.Contest, _=>BotActionKind.Travel };
            if(recovering)action=BotActionKind.Recover;
            if (evadingDisaster) action = BotActionKind.Evade;
            Transition(action, evadingDisaster ? "Local disaster exposure" : ObjectiveId);
            if(TacticalHold && motor.Grounded && Population.ThreatCost(transform.position)<1)
            {command.move=Vector3.zero;command.jump=false;command.look=(Services.World?.Center??selectedObjective.position)-transform.position;StationaryReason="Holding assigned objective area";MovementState=BotMovementState.Holding;idleFor=0;DesiredSpeed=0;PublishExecution();return command;}
            if(motor.Grounded&&!motor.Vaulting&&!motor.Climbing&&!command.jump&&(!PrecisionTraversal||fighting))
                command.move=Steer(command.move,dt);
            DesiredSpeed=command.move.magnitude*motor.EffectiveWalkSpeed;
            if(fighting&&command.move.sqrMagnitude<.001f)
            {MovementState=BotMovementState.Holding;StationaryReason=CombatReason;idleFor=0;}
            else if(motor.Vaulting||motor.Climbing||!motor.Grounded)
            {
                if(traversalProgress.StalledFor>=2.5f)
                {
                    idleFor+=dt;LongestIdle=Mathf.Max(LongestIdle,idleFor);
                    MovementState=BotMovementState.Blocked;StationaryReason="Traversal has no physical progress";
                    if(idleFor>2)UnexplainedIdleSeconds+=dt;
                    if(Time.time>=nextRecoveryAttempt)RecoverMovement();
                }
                else {MovementState=BotMovementState.Traversing;StationaryReason="Traversal in progress";idleFor=0;}
            }
            else if (evadingDisaster && !hasGoal)
            {
                MovementState = BotMovementState.Planning;
                StationaryReason = "Searching for reachable ground with lower exposure";
                idleFor = 0;
            }
            else if(ActualSpeed>.15f)
            {MovementState=BotMovementState.Moving;StationaryReason="";MovingSeconds+=dt;idleFor=0;}
            else if(Time.time<waitUntil&&!hasObjective)
            {MovementState=BotMovementState.Holding;StationaryReason="Exploration rest";idleFor=0;}
            else
            {
                idleFor+=dt;LongestIdle=Mathf.Max(LongestIdle,idleFor);
                MovementState=planner!=null?BotMovementState.Planning:BotMovementState.Blocked;
                StationaryReason=planner!=null?"Route request pending":"No usable local route";
                if(idleFor>2)UnexplainedIdleSeconds+=dt;
                // A new waypoint needs time to turn and begin before the blocked watchdog runs.
                if(idleFor>1.5f&&(!hasGoal||Time.time-goalSince>1.5f)&&
                    (planner==null||planner.Age>2.2f)&&Time.time>=nextRecoveryAttempt)RecoverMovement();
            }
            // Detect pacing as well as immobility. Traversals get their own completion deadline.
            if(Time.time>=progressSampleAt && motor.Grounded && !TacticalHold)
            {
                float distance=Vector3.Distance(transform.position,tripDestination);
                if(progressSampleAt>0&&hasObjective&&!evadingDisaster&&distance>3&&distance>=progressDistance-.25f&&
                    (!hasGoal||Time.time-goalSince>1.5f)&&Time.time>=nextRecoveryAttempt)RecoverMovement();
                progressDistance=distance;progressSampleAt=Time.time+8;
            }
            PublishExecution();
            return command;
        }

        void RecoverMovement()
        {
            Recoveries++;RouteFailures++;nextRecoveryAttempt=Time.time+2.5f;
            LastTransition="Movement recovery: "+StationaryReason;
            MovementState=BotMovementState.Recovering;
            StopJourneySearch();journey.Clear();hasGoal=false;waitUntil=0;nextPlan=0;nextFallback=0;
            WanderDirection=Quaternion.Euler(0,73+Recoveries*17%90,0)*WanderDirection;
            if(recentStops.Count>=16){recentStops.RemoveAt(0);stopTimes.RemoveAt(0);}
            recentStops.Add(transform.position);stopTimes.Add(Time.time);
            if (evadingDisaster) return;
            if(CastleBotNavigation.GroundStep(this,out goal))
            {hasGoal=true;goalSince=Time.time;Intent="Recovering a safe approach";}
            else LocalFallback();
        }

        static readonly List<CastleBotBrain> nearbyBots=new List<CastleBotBrain>(16);
        Vector3 Steer(Vector3 desired,float dt)
        {
            using var measurement = SteeringMarker.Auto();
            if(desired.sqrMagnitude<.001f){steeringVelocity=Vector3.zero;return desired;}
            Vector3 separation=Vector3.zero;int considered=0;
            var origin=transform.position;var direction=desired.normalized;
            Population.Neighbours(origin,nearbyBots);
            foreach(var other in nearbyBots)
            {
                if(!other||other==this||other.Respawning||Mathf.Abs(other.transform.position.y-origin.y)>.45f)continue;
                var delta=Vector3.ProjectOnPlane(origin-other.transform.position,Vector3.up);
                float squared=delta.sqrMagnitude;if(squared>.81f)continue;
                float distance=Mathf.Sqrt(squared);
                if(++considered>12)break;
                if(distance>.02f)
                {
                    separation+=delta/distance*(.9f-distance);
                    if(Vector3.Dot(other.transform.forward,direction)<-.5f&&Mathf.Abs(Vector3.Dot(delta/distance,direction))>.7f)
                        separation+=Vector3.Cross(Vector3.up,direction)*.4f;
                }
            }
            if (separation.sqrMagnitude < .0001f)
            {
                steeringVelocity = desired;
                return desired;
            }
            var candidate=Vector3.ClampMagnitude(desired+Vector3.ClampMagnitude(separation,.5f),desired.magnitude);
            float step=Mathf.Max(.2f,Motor.EffectiveWalkSpeed*dt*1.5f);
            var end=transform.position+candidate.normalized*step;
            var testedEnd=end;bool walkable=CastleBotNavigation.WalkingStep(Motor,transform.position,end);
            if(walkable)desired=candidate;
            steeringVelocity=Vector3.MoveTowards(steeringVelocity,desired,dt*8);
            end=transform.position+steeringVelocity.normalized*step;
            if(!(end.Equals(testedEnd)?walkable:CastleBotNavigation.WalkingStep(Motor,transform.position,end)))steeringVelocity=desired;
            return steeringVelocity;
        }
        void SmoothWalkingRoute()
        {
            if (journey.Count == 0 || Time.time < nextRouteSmoothing) return;
            nextRouteSmoothing = Time.time + .15f;
            var next = journey.Peek();
            if(next.route!=CastleBotRoute.Walk||!next.surface||Vector3.Distance(transform.position,next.Point)>4)return;
            if(RouteHazardAcceptable(transform.position, next.Point) && CastleBotNavigation.Landing(Motor,next.Point,out _) && CastleBotNavigation.Walkable(Motor,transform.position,next.Point))
            {goal=journey.Dequeue();goalSince=Time.time;}
        }
    }
}
