using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastleBots
{
    public enum CastleBotRoute { Walk, Jump, Vault, Ability, Drop, Climb, StepJump, OutwardVault }
    public struct CastleBotLanding
    {
        public Transform surface;
        public Vector3 local;
        public Rigidbody body;
        public float score;
        public CastleBotRoute route;
        public Vector3 Point=>surface?surface.TransformPoint(local):Vector3.zero;

        internal static Rigidbody SupportBody(RaycastHit hit)
            => Climbables.TryGet(hit.collider, out var owner) ? owner.Body : hit.rigidbody;

        internal bool Matches(RaycastHit hit)
            => body ? SupportBody(hit) == body : hit.transform == surface;

        internal static CastleBotLanding FromHit(RaycastHit hit, CastleBotRoute route = CastleBotRoute.Walk)
        {
            var body = SupportBody(hit);
            var anchor = body ? body.transform : hit.transform;
            return new CastleBotLanding { surface = anchor, body = body, local = anchor.InverseTransformPoint(hit.point), route = route };
        }
    }
    public static class CastleBotNavigation
    {
        static readonly Unity.Profiling.ProfilerMarker WalkQueryMarker = new("DJ.Bot.WalkQueries");
        static readonly Unity.Profiling.ProfilerMarker LinkQueryMarker = new("DJ.Bot.LinkQueries");
        static readonly Unity.Profiling.ProfilerMarker GroundRecoveryMarker = new("DJ.Bot.GroundRecovery");

        public static bool ShouldStageAscent(Vector3 feet,Vector3 destination,bool descendingTransit)
        {
            var delta=destination-feet;
            return !descendingTransit&&delta.y>3&&Vector3.ProjectOnPlane(delta,Vector3.up).magnitude<=Mathf.Max(12,delta.y*1.2f+8);
        }
        public const int Mask=~((1<<Layers.Survivor)|(1<<Layers.Block));
        public static int QueryMask=>TraversalCollision.Mask;
        public static bool Ground(Vector3 point,float distance,out RaycastHit hit)
            =>Physics.Raycast(point,Vector3.down,out hit,distance,QueryMask,QueryTriggerInteraction.Ignore)&&hit.normal.y>.4f;
        public static void SurfaceSamples(Rigidbody body,BoxCollider box,List<Vector3> points)
        {
            points.Clear();
            var anchor=box.transform;var matrix=anchor.localToWorldMatrix;var normals=anchor.worldToLocalMatrix.transpose;
            var size=box.size;var center=box.center;var scale=anchor.lossyScale;
            scale=new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
            for(int face=0;face<6;face++)
            {
                int axis=face/2;float sign=face%2==0?1:-1;
                Vector3 normal=Vector3.zero;normal[axis]=sign;
                if(normals.MultiplyVector(normal).normalized.y<.4f)continue;
                int a=(axis+1)%3,b=(axis+2)%3;
                for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                {
                    Vector3 local=center;local[axis]+=size[axis]*.5f*sign;
                    local[a]+=size[a]*x*.37f;local[b]+=size[b]*z*.37f;
                    points.Add(matrix.MultiplyPoint3x4(local));
                }
                int longAxis=size[a]*scale[a]>=size[b]*scale[b]?a:b;
                int shortAxis=longAxis==a?b:a;
                if(size[longAxis]*scale[longAxis]>size[shortAxis]*scale[shortAxis]*1.5f)
                    for(int side=-1;side<=1;side+=2)
                    {
                        var local=center;local[axis]+=size[axis]*.5f*sign;local[longAxis]+=size[longAxis]*side*.185f;
                        points.Add(matrix.MultiplyPoint3x4(local));
                    }
            }
        }
        public static bool Room(CastleSurvivor motor,Vector3 feet)
        {
            float r=motor.Capsule.radius*.95f;
            return !Physics.CheckCapsule(feet+Vector3.up*(r+.045f),feet+Vector3.up*(motor.StandingHeight-r+.025f),r,QueryMask,QueryTriggerInteraction.Ignore);
        }
        public static Vector3 TopPoint(Rigidbody rb,BoxCollider box,float fraction)
        {
            var p=box.center+Vector3.up*box.size.y*.5f;
            if(box.size.x*rb.transform.lossyScale.x>=box.size.z*rb.transform.lossyScale.z)p.x+=box.size.x*fraction;
            else p.z+=box.size.z*fraction;
            return rb.position+rb.rotation*Vector3.Scale(p,rb.transform.lossyScale);
        }
        public static bool Landing(CastleSurvivor motor,Vector3 point,out RaycastHit hit)
            =>Ground(point+Vector3.up*.18f,.38f,out hit)&&Mathf.Abs(hit.point.y-point.y)<.13f&&
              (!motor.AvoidIslandFooting || !IsIslandFooting(hit.collider)) && Room(motor,hit.point+Vector3.up*.035f);

        static bool IsIslandFooting(Collider floor)
        {
            int layer = floor.gameObject.layer;
            if (layer != 0 && layer != Layers.Surface) return false;
            return Climbables.TryGet(floor, out var owner) ? !owner.Body : !floor.attachedRigidbody;
        }

        internal enum WalkBlock { None, TooFar, NoSupport, SteepSupport, WrongFloor, Capsule, UnsafeIsland }

        public static bool Walkable(CastleSurvivor motor, Vector3 start, Vector3 end)
            => FollowWalkingGround(motor, start, end, true, out _, out _);

        internal static bool WalkingStep(CastleSurvivor motor, Vector3 start, Vector3 end)
            => FollowWalkingGround(motor, start, end, false, out _, out _);

        internal static bool WalkingStep(CastleSurvivor motor, Vector3 start, Vector3 end,
            out WalkBlock blocked, out Vector3 blockedAt)
            => FollowWalkingGround(motor, start, end, false, out blocked, out blockedAt);

        static bool FollowWalkingGround(CastleSurvivor motor, Vector3 start, Vector3 end, bool verifyHeight,
            out WalkBlock blocked, out Vector3 blockedAt)
        {
            using var measurement = WalkQueryMarker.Auto();
            blocked = WalkBlock.None;
            blockedAt = end;
            var lateral = Vector3.ProjectOnPlane(end - start, Vector3.up);
            float distance = lateral.magnitude;
            int count = Mathf.Max(1, Mathf.CeilToInt(distance / .4f));
            if (count > 64) { blocked = WalkBlock.TooFar; return false; }
            System.Span<Vector3> support = stackalloc Vector3[count + 1];
            support[0] = start;
            float maxAngle = Mathf.Min(motor.slopeGripAngle + 8, 52);
            float normalY = Mathf.Cos(maxAngle * Mathf.Deg2Rad);
            float maxRise = Mathf.Max(.18f, distance / count * Mathf.Tan(maxAngle * Mathf.Deg2Rad) + .1f);
            float floorSkin = Mathf.Max(.065f, motor.Capsule.skinWidth * 3);
            int mask = QueryMask;
            bool avoidIsland = motor.AvoidIslandFooting && !motor.Sinking;
            Collider lastFloor = null;
            for (int i = 1; i <= count; i++)
            {
                var probe = start + lateral * (i / (float)count);
                probe.y = support[i - 1].y + maxRise + .03f;
                if (!Physics.Raycast(probe, Vector3.down, out var hit, maxRise * 2 + .03f, mask, QueryTriggerInteraction.Ignore))
                { blocked = WalkBlock.NoSupport; blockedAt = probe; return false; }
                if (hit.normal.y < normalY)
                { blocked = WalkBlock.SteepSupport; blockedAt = hit.point; return false; }
                if (avoidIsland && hit.collider != lastFloor)
                {
                    lastFloor = hit.collider;
                    if (IsIslandFooting(lastFloor))
                    { blocked = WalkBlock.UnsafeIsland; blockedAt = hit.point; return false; }
                }
                support[i] = hit.point;
            }
            if (verifyHeight && Mathf.Abs(support[count].y - end.y) > .14f)
            { blocked = WalkBlock.WrongFloor; blockedAt = support[count]; return false; }

            // A single sweep covers straight flats and slopes. At a slope
            // transition, trace the support contour instead of cutting through it.
            var lift = Vector3.up * floorSkin;
            var finish = support[count];
            bool straight = true;
            for (int i = 1; i < count && straight; i++)
                straight = Mathf.Abs(support[i].y - Mathf.Lerp(start.y, finish.y, i / (float)count)) <= .035f;
            var sweep = new RouteCapsuleSweep(motor);
            if (straight)
            {
                if (sweep.Clear(start + lift, finish + lift)) return true;
                if (count == 1)
                {
                    blocked = WalkBlock.Capsule;
                    blockedAt = finish;
                    return false;
                }
            }
            for (int i = 1; i <= count; i++)
                if (!sweep.Clear(support[i - 1] + lift, support[i] + lift))
                { blocked = WalkBlock.Capsule; blockedAt = support[i]; return false; }
            return true;
        }
        internal static bool TryLowStepJump(CastleBotBrain bot, Vector3 from, Vector3 toward, float distance,
            out CastleBotLanding landing)
        {
            landing = default;
            var motor = bot.Motor;
            if (motor.jumpHeight <= .25f || ModeActorRuleView.Read(MatchRuntime.Current,motor.gameObject)?.canJump == false)
                return false;
            float stride = Mathf.Max(.42f, motor.Capsule.radius * 3);
            float range = Mathf.Min(distance, Mathf.Max(.72f, stride * 1.5f));
            for (int attempt = 0; attempt < 3; attempt++)
            {
                float forward = Mathf.Min(range, stride + attempt * .17f);
                if (forward < .15f) return false;
                var probe = from + toward * forward;
                if (!Ground(probe + Vector3.up * .48f, .62f, out var hit) || hit.normal.y < .8f)
                    continue;
                float rise = hit.point.y - from.y;
                if (rise < motor.Capsule.stepOffset + .04f || rise > Mathf.Min(.38f, motor.jumpHeight * .35f))
                    continue;
                if (!bot.RouteHazardAcceptable(from, hit.point) ||
                    !Room(motor, hit.point + Vector3.up * .035f)) continue;

                // Plan the clear lift and crossing over the riser. The ordinary
                // jump may be cut short by the motor's ceiling collision afterwards.
                var lift = from + Vector3.up * (rise + .14f);
                var across = hit.point + Vector3.up * .14f;
                if (!ClearSegment(motor, from + Vector3.up * .065f, lift) ||
                    !ClearSegment(motor, lift, across) ||
                    !ClearSegment(motor, across, hit.point + Vector3.up * .065f))
                    continue;
                landing = CastleBotLanding.FromHit(hit, CastleBotRoute.StepJump);
                return true;
            }
            return false;
        }

        readonly struct RouteCapsuleSweep
        {
            readonly float radius;
            readonly Vector3 bottomOffset, topOffset;
            readonly int mask;

            internal RouteCapsuleSweep(CastleSurvivor motor)
            {
                radius = motor.Capsule.radius * .9f;
                bottomOffset = Vector3.up * (radius + .025f);
                topOffset = Vector3.up * (motor.StandingHeight - radius);
                mask = QueryMask;
            }

            internal bool Clear(Vector3 start, Vector3 end)
            {
                var delta = end - start;
                return delta.sqrMagnitude < .00001f || !Physics.CapsuleCast(start + bottomOffset,
                    start + topOffset, radius, delta.normalized, delta.magnitude, mask, QueryTriggerInteraction.Ignore);
            }
        }

        public static bool ClearSegment(CastleSurvivor motor,Vector3 start,Vector3 end)
            => new RouteCapsuleSweep(motor).Clear(start,end);
        public static bool Route(CastleSurvivor motor,Vector3 end,ICastleBotTraversalAbility[] abilities,out CastleBotRoute route)
            => Route(motor,end,abilities,out route,out _);

        internal static bool Route(CastleSurvivor motor,Vector3 end,ICastleBotTraversalAbility[] abilities,
            out CastleBotRoute route,out float speed)
        {
            if(TryLink(motor,motor.transform.position,end,out route,out speed))return true;
            if(abilities!=null)foreach(var ability in abilities)if(ability.CanReach(motor,end)){route=CastleBotRoute.Ability;return true;}
            return false;
        }
        public static float MaximumDrop(CastleSurvivor motor,bool extended=false)
        {
            var rules=ModeActorRuleView.Read(MatchRuntime.Current,motor.gameObject);
            if(rules?.fallDamage==false)return extended?36:12;
            return rules!=null?Mathf.Max(.5f,rules.Value.fallDamageStart*.9f):motor.jumpHeight+motor.StandingHeight*2;
        }
        // Evaluates hypothetical graph edges as well as the bot's current position.
        // The speed output is useful for a controlled walk-off to a lower landing.
        public static bool TryLink(CastleSurvivor motor,Vector3 start,Vector3 end,out CastleBotRoute route,out float speed)
        {
            using var measurement = LinkQueryMarker.Auto();
            route=CastleBotRoute.Walk;speed=motor.EffectiveWalkSpeed;
            var flat=Vector3.ProjectOnPlane(end-start,Vector3.up);
            float rise=end.y-start.y,distance=flat.magnitude;
            if(distance<.05f||motor.gravity<=0||motor.EffectiveWalkSpeed<=0)return false;
            if(Mathf.Abs(rise)<Mathf.Max(.18f,distance*1.4f)&&Walkable(motor,start,end))return true;
            bool TryClimb(out CastleBotRoute climbRoute,out float climbSpeed)
            {
                climbRoute=CastleBotRoute.Climb;climbSpeed=motor.climbSpeed;
                return rise>0&&ClimbLink(motor,start,end,out _);
            }
            if(rise>motor.jumpHeight+motor.vaultMaxRise-.15f)
                return TryClimb(out route,out speed);
            if(rise< -MaximumDrop(motor,true))return false;
            var rules=ModeActorRuleView.Read(MatchRuntime.Current,motor.gameObject);
            var sweep = new RouteCapsuleSweep(motor);
            if (rise < -.3f)
            {
                var direction = flat.normalized;
                if (TryFindDropEdge(start, direction, distance, out float edge))
                {
                    float exit = edge + motor.Capsule.radius + .04f;
                    if (DropArc(motor,start,end,direction,distance,exit,in sweep,out speed) ||
                        (rules?.canVault != false) && DropCatch(motor,start,end,flat,exit,in sweep,out speed))
                    {
                        route = CastleBotRoute.Drop;
                        return true;
                    }
                }
            }
            if(rules?.canJump==false)return TryClimb(out route,out speed);
            speed=motor.EffectiveWalkSpeed;
            float v=Mathf.Sqrt(2*motor.gravity*motor.jumpHeight),disc=v*v-2*motor.gravity*rise;
            if(disc>=0)
            {
                float duration=(v+Mathf.Sqrt(disc))/motor.gravity;
                if(distance<=motor.EffectiveWalkSpeed*duration*.96f&&JumpArc(motor,start,end,duration,v,in sweep))
                {route=CastleBotRoute.Jump;speed=distance/duration;return true;}
            }
            // A real face may be out of reach at takeoff but reachable near the apex.
            // Search the actual airborne intercept instead of requiring a ground-level face.
            if((rules?.canVault!=false)&&VaultIntercept(motor,start,end,v,in sweep,out float interceptSpeed)){route=CastleBotRoute.Vault;speed=interceptSpeed;return true;}
            return TryClimb(out route,out speed);
        }
        public static bool ClimbLink(CastleSurvivor motor,Vector3 start,Vector3 end,out RaycastHit face)
        {
            face=default;
            var rules=ModeActorRuleView.Read(MatchRuntime.Current,motor.gameObject);
            if(!motor.climbingEnabled||motor.CarryingFlag||rules?.canClimb==false||rules?.canVault==false)return false;
            float rise=end.y-start.y;
            if(!Ground(end+Vector3.up*.18f,.4f,out var top)||top.normal.y<.85f)return false;
            float reach=motor.Capsule.radius+.48f*motor.playerScale;
            float budget=motor.climbSpeed*Mathf.Max(.2f,motor.climbGripSeconds)*Mathf.Max(.15f,motor.GripRemaining)*.65f;
            if(rise<.2f||rise>budget)return false;
            var flat=Vector3.ProjectOnPlane(end-start,Vector3.up);if(flat.magnitude>Mathf.Max(2,reach+1))return false;
            Vector3 direction=flat.normalized;if(direction.sqrMagnitude<.1f)return false;
            if(!Physics.Raycast(start+Vector3.up*motor.StandingHeight*.85f,direction,out face,flat.magnitude+reach,TraversalCollision.ClimbMask,QueryTriggerInteraction.Ignore))return false;
            if (!PermittedClimbFace(motor, face)) return false;
            var normal=face.normal;Vector3 basePoint=face.point+normal*(motor.Capsule.radius+.04f);
            basePoint.y=start.y;
            for(float h=motor.StandingHeight*.5f;h<rise-.15f;h+=Mathf.Max(.2f,motor.StandingHeight*.6f))
            {
                Vector3 probe=basePoint+Vector3.up*h;
                bool found=false;
                for(int offset=-1;offset<=1&&!found;offset++)
                    found=Physics.Raycast(probe+Vector3.up*(offset*motor.climbSeamReach*motor.playerScale),-normal,out var hit,reach+.2f,TraversalCollision.ClimbMask,QueryTriggerInteraction.Ignore)
                        &&PermittedClimbFace(motor, hit);
                if(!found)return false;
            }
            return true;
        }
        static readonly RaycastHit[] lateralClimbHits = new RaycastHit[8];

        internal static bool TryLateralClimbApproach(CastleBotBrain bot, Vector3 target, int firstSample,
            out CastleBotLanding approach, out CastleBotLanding climb)
        {
            approach = climb = default;
            var motor = bot.Motor;
            if (!motor.climbingEnabled || motor.CarryingFlag) return false;
            var feet = motor.FootPosition;
            var forward = Vector3.ProjectOnPlane(target - feet, Vector3.up).normalized;
            var side = Vector3.Cross(Vector3.up, forward);
            int owner = bot.PlanningOwner, population = bot.Population.Bots.Count;
            int checks = 8;
            bool Spend() => checks-- > 0 && BotPlanningBudget.TryEdge(owner, population);
            for (int sample = 0; sample < 3; sample++)
            {
                if (!Spend()) break;
                int index = (firstSample + sample) % 12;
                float lateral = (index % 2 == 0 ? -1 : 1) * (index < 6 ? 1.65f : .55f);
                float ahead = (2 - (index / 2) % 3) * .55f;
                var launch = feet + forward * ahead + side * lateral;
                if (!Ground(launch + Vector3.up * .6f, 1.1f, out var start) ||
                    !Landing(motor, start.point, out _) || !Walkable(motor, feet, start.point) ||
                    !bot.RouteHazardAcceptable(feet, start.point)) continue;

                for (int direction = 0; direction < 5; direction++)
                {
                    if (!Spend()) return false;
                    float angle = direction == 4 ? 0 : (direction % 2 == 0 ? -1 : 1) * (direction / 2 + 1) * 45;
                    var heading = Quaternion.Euler(0, angle, 0) * forward;
                    var above = start.point + heading * 1.8f + Vector3.up * 6.2f;
                    int count = Physics.RaycastNonAlloc(above, Vector3.down, lateralClimbHits, 4.1f,
                        QueryMask, QueryTriggerInteraction.Ignore);
                    for (int hitIndex = 0; hitIndex < count; hitIndex++)
                    {
                        var hit = lateralClimbHits[hitIndex];
                        if (hit.point.y > target.y + .4f) continue;
                        if (!Spend()) return false;
                        if (!Landing(motor, hit.point, out var land) ||
                            !bot.RouteHazardAcceptable(start.point, land.point) ||
                            !ClimbLink(motor, start.point, land.point, out _)) continue;
                        var ledge = CastleBotLanding.FromHit(land, CastleBotRoute.Climb);
                        if (bot.IsCoolingClimb(start.point, ledge)) continue;
                        approach = CastleBotLanding.FromHit(start);
                        climb = ledge;
                        return true;
                    }
                }
            }
            return false;
        }

        static bool PermittedClimbFace(CastleSurvivor motor, RaycastHit hit)
        {
            return Mathf.Abs(hit.normal.y) < .55f &&
                Climbables.TryGet(hit.collider, out var owner) && owner.CanClimb && owner.Grip > 0 &&
                (motor.ClimbPermission == null || motor.ClimbPermission(owner)) &&
                (MatchRuntime.Current == null || MatchRuntime.Current.CanClimb(motor.gameObject, owner));
        }
        static bool JumpArc(CastleSurvivor motor,Vector3 start,Vector3 end,float duration,float v,in RouteCapsuleSweep sweep)
        {
            var last=start+Vector3.up*.06f;
            int steps=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(start,end)/.3f),8,24);
            for(int i=1;i<=steps;i++)
            {
                float t=duration*i/steps;var p=Vector3.Lerp(start,end,(float)i/steps);p.y=start.y+v*t-.5f*motor.gravity*t*t+.06f;
                if(!sweep.Clear(last,p))return false;last=p;
            }
            return true;
        }
        internal static bool OutwardVault(CastleSurvivor motor, Vector3 start, RaycastHit top,
            out Vector3 outside, out Vector3 inward)
        {
            outside = inward = default;
            if (top.collider is not BoxCollider box || !motor.Grounded || !motor.StandingSurface ||
                !motor.climbingEnabled || motor.CarryingFlag || motor.gravity <= 0 || motor.EffectiveWalkSpeed <= 0)
                return false;

            float rise = top.point.y - start.y;
            float jump = motor.EffectiveJumpHeight;
            var separation = Vector3.ProjectOnPlane(top.point - start, Vector3.up);
            if (rise <= jump || rise > jump + motor.vaultMaxRise - .02f || separation.sqrMagnitude > 1 ||
                Mathf.Abs(Vector3.Dot(box.transform.up, Vector3.up)) < .995f)
                return false;
            var rules = ModeActorRuleView.Read(MatchRuntime.Current,motor.gameObject);
            if (rules?.canJump == false || rules?.canClimb == false || rules?.canVault == false) return false;

            float apexTime = Mathf.Sqrt(2 * jump / motor.gravity);
            var sweep = new RouteCapsuleSweep(motor);
            float nearest = float.PositiveInfinity;
            for (int side = 0; side < 4; side++)
            {
                var axis = side < 2 ? box.transform.forward : box.transform.right;
                var outward = Vector3.ProjectOnPlane((side % 2 == 0 ? 1 : -1) * axis, Vector3.up).normalized;
                var lipStart = top.point + outward * (.9f + motor.Capsule.radius) - Vector3.up * .28f;
                if (!Physics.Raycast(lipStart, -outward, out var face, 1.1f + motor.Capsule.radius,
                        TraversalCollision.ClimbMask, QueryTriggerInteraction.Ignore) || face.collider != box ||
                    Vector3.Dot(face.normal, outward) < .95f || !PermittedClimbFace(motor, face))
                    continue;

                var escape = face.point + outward * (motor.Capsule.radius + .06f);
                escape.y = start.y;
                var displacement = escape - start;
                float distance = displacement.magnitude, exitTime = distance / motor.EffectiveWalkSpeed;
                if (distance < .12f || distance >= nearest || exitTime > apexTime * .58f ||
                    Vector3.Dot(displacement.normalized, outward) < .94f) continue;
                var apex = escape + Vector3.up * jump;
                if (apex.y + motor.StandingHeight * 1.08f < face.point.y) continue;

                var previous = start;
                bool clear = true;
                for (int sample = 1; sample <= 8; sample++)
                {
                    float t = apexTime * sample / 8;
                    var feet = start + displacement * Mathf.Min(1, t / exitTime);
                    feet.y += motor.gravity * t * (apexTime - .5f * t);
                    if (!sweep.Clear(previous, feet)) { clear = false; break; }
                    previous = feet;
                }
                var lifted = escape;
                lifted.y = top.point.y + .06f;
                if (!clear || !sweep.Clear(apex, lifted) || !sweep.Clear(lifted, top.point + Vector3.up * .06f))
                    continue;

                nearest = distance;
                outside = escape;
                inward = -outward;
            }
            return float.IsFinite(nearest);
        }

        static bool VaultIntercept(CastleSurvivor motor,Vector3 start,Vector3 end,float v,in RouteCapsuleSweep sweep,out float speed)
        {
            speed=0;
            var flat=Vector3.ProjectOnPlane(end-start,Vector3.up);var direction=flat.normalized;
            if(!Ground(end+Vector3.up*.18f,.4f,out var top))return false;
            var faceStart=new Vector3(start.x,top.point.y-.1f,start.z);
            if(!Physics.Raycast(faceStart,direction,out var face,flat.magnitude+.05f,QueryMask,QueryTriggerInteraction.Ignore)||face.collider!=top.collider||Mathf.Abs(face.normal.y)>.35f)return false;
            float faceDistance=Vector3.Dot(face.point-start,direction);
            float standOff=motor.Capsule.radius+.06f;
            if(faceDistance<standOff)return false;
            float horizontal=faceDistance-standOff;
            // Several intercept times allow a catch while ascending OR descending.
            for(int sample=0;sample<7;sample++)
            {
                float t=v/motor.gravity*Mathf.Lerp(.65f,1.65f,sample/6f);
                float y=start.y+v*t-.5f*motor.gravity*t*t,rise=top.point.y-y;
                if(rise<.08f||rise>motor.vaultMaxRise-.04f||horizontal/t>motor.EffectiveWalkSpeed*.96f)continue;
                var intercept=start+direction*horizontal;intercept.y=y;
                var last=start+Vector3.up*.06f;bool clear=true;
                int steps=Mathf.Clamp(Mathf.CeilToInt(horizontal/.3f),6,20);
                for(int i=1;i<=steps;i++)
                {
                    float time=t*i/steps;var p=Vector3.Lerp(start,intercept,(float)i/steps);p.y=start.y+v*time-.5f*motor.gravity*time*time+.06f;
                    if(!sweep.Clear(last,p)){clear=false;break;}last=p;
                }
                var inside=face.point+direction*(motor.Capsule.radius+.12f);inside.y=top.point.y+.04f;
                var lifted=new Vector3(intercept.x,inside.y+.06f,intercept.z);
                if(clear&&Room(motor,inside)&&sweep.Clear(intercept+Vector3.up*.06f,lifted)&&sweep.Clear(lifted,inside+Vector3.up*.06f)){speed=horizontal/t;return true;}
            }
            return false;
        }
        static bool TryFindDropEdge(Vector3 start, Vector3 direction, float distance, out float edge)
        {
            for (float d = .1f; d < distance; d += .12f)
            {
                if (Ground(start + direction * d + Vector3.up * .2f, .42f, out var hit) &&
                    Mathf.Abs(hit.point.y - start.y) <= .2f) continue;
                edge = Mathf.Max(0, d - .12f);
                return true;
            }
            edge = 0;
            return false;
        }

        static bool DropArc(CastleSurvivor motor,Vector3 start,Vector3 end,Vector3 dir,float distance,
            float clearEdge,in RouteCapsuleSweep sweep,out float speed)
        {
            float fallTime=Mathf.Sqrt(2*(start.y-end.y)/motor.gravity);
            speed=(distance-clearEdge)/Mathf.Max(.01f,fallTime);
            if(speed<.35f||speed>motor.EffectiveWalkSpeed*.96f)return false;
            float leaveTime=clearEdge/speed,total=leaveTime+fallTime;var last=start+Vector3.up*.06f;
            int steps=Mathf.Clamp(Mathf.CeilToInt(distance/.22f),8,28);
            for(int i=1;i<=steps;i++)
            {
                float t=total*i/steps,fall=Mathf.Max(0,t-leaveTime);var p=start+dir*(speed*t);p.y=start.y-.5f*motor.gravity*fall*fall+.06f;
                if(!sweep.Clear(last,p))return false;last=p;
            }
            return true;
        }
        static bool DropCatch(CastleSurvivor motor,Vector3 start,Vector3 end,Vector3 flat,
            float exit,in RouteCapsuleSweep sweep,out float speed)
        {
            speed=0;var dir=flat.normalized;
            if(!Ground(end+Vector3.up*.18f,.4f,out var top))return false;
            var faceStart=new Vector3(start.x,top.point.y-.1f,start.z);
            if(!Physics.Raycast(faceStart,dir,out var face,flat.magnitude+.05f,QueryMask,QueryTriggerInteraction.Ignore)||face.collider!=top.collider||Mathf.Abs(face.normal.y)>.35f)return false;
            float catchDistance=Vector3.Dot(face.point-start,dir)-motor.Capsule.radius-.06f;
            if(catchDistance<=exit+.08f)return false;
            for(int sample=0;sample<3;sample++)
            {
                float rise=Mathf.Lerp(.2f,motor.vaultMaxRise*.8f,sample/2f);
                float fallTime=Mathf.Sqrt(2*(start.y-top.point.y+rise)/motor.gravity);
                float trialSpeed=(catchDistance-exit)/fallTime;
                if(trialSpeed<.35f||trialSpeed>motor.EffectiveWalkSpeed*.96f)continue;
                float leave=exit/trialSpeed,total=leave+fallTime;var last=start+Vector3.up*.06f;bool clear=true;
                int steps=Mathf.Clamp(Mathf.CeilToInt(catchDistance/.22f),8,28);
                for(int i=1;i<=steps;i++)
                {
                    float t=total*i/steps,fall=Mathf.Max(0,t-leave);var p=start+dir*(trialSpeed*t);p.y=start.y-.5f*motor.gravity*fall*fall+.06f;
                    if(!sweep.Clear(last,p)){clear=false;break;}last=p;
                }
                var intercept=start+dir*catchDistance;intercept.y=top.point.y-rise;
                var inside=face.point+dir*(motor.Capsule.radius+.12f);inside.y=top.point.y+.04f;
                var lifted=new Vector3(intercept.x,inside.y+.06f,intercept.z);
                if(clear&&Room(motor,inside)&&sweep.Clear(intercept+Vector3.up*.06f,lifted)&&sweep.Clear(lifted,inside+Vector3.up*.06f)){speed=trialSpeed;return true;}
            }
            return false;
        }
        public static bool GroundStep(CastleBotBrain bot,out CastleBotLanding landing)
        {
            using var measurement = GroundRecoveryMarker.Auto();
            landing=default;var motor=bot.Motor;
            if(!motor.Grounded||!motor.StandingSurface)return false;
            var feet=bot.transform.position;
            var delta=Vector3.ProjectOnPlane(bot.TripDestination-feet,Vector3.up);
            float distance=delta.magnitude;
            if(distance<.7f)return false;
            var direction=delta.normalized;
            float best=float.NegativeInfinity;bool found=false;
            for(int bearing=0;bearing<9;bearing++)
            {
                float angle=bearing==0?0:(bearing%2==0?1:-1)*((bearing+1)/2)*40;
                var heading=Quaternion.Euler(0,angle,0)*direction;
                float lastStep=-1;
                for(int length=0;length<3;length++)
                {
                    float step=Mathf.Min(distance-.35f,length==0?2.5f:length==1?1.2f:.6f);
                    if(step==lastStep)continue;
                    lastStep=step;
                    var probe=feet+heading*step;
                    if(!Ground(probe+Vector3.up*.5f,1,out var floor)||Mathf.Abs(floor.point.y-feet.y)>.25f)continue;
                    float score=bot.JourneyProgress(floor.point)-Mathf.Abs(angle)*.004f-bot.Population.ThreatCost(floor.point)-bot.RecentStopCost(floor.point)*2-bot.Population.Crowding(floor.point,bot);
                    if(score<=best||!bot.RouteHazardAcceptable(feet,floor.point)||
                        !Room(motor,floor.point+Vector3.up*.04f)||!Walkable(motor,feet,floor.point))continue;
                    best=score;found=true;
                    landing=CastleBotLanding.FromHit(floor);
                }
            }
            return found;
        }
        static Collider[] nearbyShapes = new Collider[256];
        static readonly Dictionary<Rigidbody, int> nearbyOrder = new();
        static IReadOnlyList<Rigidbody> orderedBlocks;
        static Rigidbody orderedFirstBlock;
        static int nearbyOrderedFrame = -1, nearbyOrderedCount;
        static readonly HashSet<Rigidbody> nearbySeen = new();
        static readonly List<Rigidbody> nearbyBodies = new();
        static readonly List<Vector3> nearbySamples = new(32);
        static readonly Unity.Profiling.ProfilerMarker NearbyMarker = new("DJ.Bot.Nearby");

        static IReadOnlyList<Rigidbody> GatherNearbyBodies(IReadOnlyList<Rigidbody> bodies, Vector3 feet, float above, float below)
        {
            int blockCount = bodies.Count;
            var first = blockCount > 0 ? bodies[0] : null;
            if (nearbyOrderedFrame != Time.frameCount || !ReferenceEquals(orderedBlocks, bodies) ||
                nearbyOrderedCount != blockCount || orderedFirstBlock != first)
            {
                nearbyOrderedFrame = Time.frameCount;
                orderedBlocks = bodies;
                nearbyOrderedCount = blockCount;
                orderedFirstBlock = first;
                nearbyOrder.Clear();
                for (int i = 0; i < blockCount; i++)
                    if (bodies[i]) nearbyOrder[bodies[i]] = i;
            }
            nearbySeen.Clear();
            nearbyBodies.Clear();
            var center = feet + Vector3.up * ((above - below) * .5f);
            var half = new Vector3(9.05f, (above + below) * .5f + .05f, 9.05f);
            int count;
            while (true)
            {
                count = Physics.OverlapBoxNonAlloc(center, half, nearbyShapes, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
                if (count < nearbyShapes.Length) break;
                // Keep every candidate if an unusually dense map fills the broad-phase buffer.
                if (nearbyShapes.Length >= 16384) return bodies;
                System.Array.Resize(ref nearbyShapes, nearbyShapes.Length * 2);
            }
            for (int i = 0; i < count; i++)
            {
                var body = nearbyShapes[i].attachedRigidbody;
                if (body && nearbyOrder.ContainsKey(body) && nearbySeen.Add(body)) nearbyBodies.Add(body);
                nearbyShapes[i] = null;
            }
            nearbyBodies.Sort((a, b) => nearbyOrder[a].CompareTo(nearbyOrder[b]));
            return nearbyBodies;
        }

        public static void Nearby(CastleBotBrain bot,List<CastleBotLanding> candidates) => CollectNearby(bot, candidates, true, false);
        internal static void EscapeLandings(CastleBotBrain bot,List<CastleBotLanding> candidates,int ring) => CollectNearby(bot, candidates, true, true, ring);
        static void CollectNearby(CastleBotBrain bot, List<CastleBotLanding> candidates, bool broadPhase, bool escaping = false, int ring = 0)
        {
            using var measurement = NearbyMarker.Auto();
            candidates.Clear();var motor=bot.Motor;var feet=motor.transform.position;
            var population = bot.Population;
            var session = population.Session;
            var personality = bot.Personality;
            var destination = bot.TripDestination;
            var wander = bot.WanderDirection;
            var travelDelta = destination-bot.transform.position;
            float horizontalRemaining = Vector3.ProjectOnPlane(travelDelta,Vector3.up).magnitude;
            float verticalRemaining = Mathf.Abs(travelDelta.y);
            float remaining = horizontalRemaining*.3f+verticalRemaining*.5f;
            bool lateralApproach = !escaping && bot.HasDirectedJourney &&
                horizontalRemaining >= Mathf.Max(12,verticalRemaining*1.5f);
            var standingBody = lateralApproach ? motor.StandingBody : null;
            float TravelPriority(Vector3 point,Rigidbody body,float weight)
            {
                float horizontal = Vector3.ProjectOnPlane(destination-point,Vector3.up).magnitude;
                float cost = horizontal*.3f+Mathf.Abs(destination.y-point.y)*.5f;
                float priority = Mathf.Clamp(remaining-cost,-4,4)*weight;
                if (!lateralApproach || !body || body == standingBody || Mathf.Abs(point.y-feet.y)>.4f) return priority;
                float advance = horizontalRemaining-horizontal;
                // Keep an exposed forward step in the existing local check budget even when steeper samples score nearer.
                return advance>.75f ? priority+2.5f+Mathf.Min(4,advance) : priority;
            }
            bool social = !escaping && session.Player.gameObject.activeInHierarchy;
            Vector3 player = social ? session.Player.transform.position : default;
            float dangerWeight = 1 + personality.survivalPriority * 3;
            float threatWeight = 1 + personality.survivalPriority * 2;
            float seed = bot.Seed, noiseTime = Time.time * .025f;
            float EscapeScore(Vector3 point,float distance,float danger,float supportRisk) =>
                -Mathf.Max(population.NearbyDisasterCost(point),supportRisk)*3-danger*4-population.NearbyCrowding(point,bot)-distance*.1f;
            population.BeginNearbyScoring(escaping);
            var samples=nearbySamples;
            float maximumDrop = MaximumDrop(motor);
            float maximumRise = Mathf.Max(motor.jumpHeight + motor.vaultMaxRise - .15f, motor.climbSpeed * motor.climbGripSeconds * .65f);
            float above = Mathf.Max(6, maximumRise), below = maximumDrop + 1;
            var toward=Vector3.ProjectOnPlane(destination-feet,Vector3.up).normalized;
            if(toward.sqrMagnitude<.1f)toward=wander;
            int bearings = escaping ? 12 : 5;
            for(int bearing=0;bearing<bearings;bearing++)
            {
                // After a failed escape scan, use half the same rays for nearby stepping stones.
                float probeDistance = escaping && ring>0 && bearing%2==0 ? .85f*ring : 2.5f+ring*2;
                float angle=escaping?bearing*30+ring*10:bearing==0?0:(bearing%2==0?1:-1)*((bearing+1)/2)*35;
                var direction=Quaternion.Euler(0,angle,0)*toward;
                var probe=feet+direction*probeDistance;
                if(!Ground(probe+Vector3.up*.8f,1.5f,out var terrain))continue;
                var landing = CastleBotLanding.FromHit(terrain);
                var body=landing.body;
                float score;
                if(escaping)
                {
                    float danger=body ? body.linearVelocity.magnitude*.8f+body.angularVelocity.magnitude*2 : 0;
                    score=EscapeScore(terrain.point,probeDistance,danger,BotHazardRisk.WaveSupportRisk(body));
                }
                else score=TravelPriority(terrain.point,body,1)-Mathf.Abs(angle)*.01f-population.NearbyThreatCost(terrain.point);
                landing.score = score;
                candidates.Add(landing);
            }
            var blocks = session.world.Blocks;
            var nearbyBlocks = broadPhase ? GatherNearbyBodies(blocks, feet, above, below) : blocks;
            for (int i = 0; i < nearbyBlocks.Count; i++)
            {
                var rb = nearbyBlocks[i];
                if(!rb||!rb.gameObject.activeInHierarchy)continue;
                if(!BotGeometrySamples.Near(rb,feet,above,below,9))continue;
                BotGeometrySamples.Fill(rb,samples);
                Transform surface = null;
                float danger = 0, revisit = 0, supportRisk = 0;
                foreach(var p in samples)
                {
                    var delta=p-feet;
                    float distance=Vector3.ProjectOnPlane(delta,Vector3.up).magnitude,rise=delta.y;
                    if(distance<.3f||distance>7||rise>maximumRise||rise< -maximumDrop)continue;
                    if (surface == null)
                    {
                        surface = rb.transform;
                        danger = rb.linearVelocity.magnitude*.8f + rb.angularVelocity.magnitude*2;
                        if (escaping) supportRisk = BotHazardRisk.WaveSupportRisk(rb);
                        else revisit = bot.RevisitCost(rb);
                    }
                    // No unconditional reward for climbing: local fallbacks should not pin every bot to the roof.
                    float score;
                    if (escaping)
                        score = EscapeScore(p,distance,danger,supportRisk);
                    else
                    {
                        score = -distance*.08f-danger*dangerWeight-population.NearbyThreatCost(p)*threatWeight-population.NearbyCrowding(p,bot);
                        score += TravelPriority(p,rb,1.1f)-bot.RecentStopCost(p)*2-revisit*.3f;
                        score+=Mathf.PerlinNoise(p.x*.25f+seed,p.z*.25f+noiseTime)*personality.exploration*1.4f;
                        score+=Vector3.Dot(delta.normalized,wander)*.4f;
                        if(social)score-=Mathf.Min(10,Vector3.Distance(p,player))*.025f*personality.sociability;
                    }
                    candidates.Add(new CastleBotLanding{surface=surface,body=rb,local=surface.InverseTransformPoint(p),score=score});
                }
            }
            candidates.Sort((a,b)=>b.score.CompareTo(a.score));
        }

    }
}
