using System.Collections.Generic;
using UnityEngine;
using DeadlyJenga.CastlePrototype;
using DeadlyJenga.Core;

namespace DeadlyJenga.CastleBots
{
    public enum CastleBotRoute { Walk, Jump, Vault, Ability, Drop }
    public struct CastleBotLanding
    {
        public Transform surface;
        public Vector3 local;
        public Rigidbody body;
        public float score;
        public CastleBotRoute route;
        public Vector3 Point=>surface?surface.TransformPoint(local):Vector3.zero;
    }
    public static class CastleBotNavigation
    {
        public const int Mask=~((1<<Layers.Survivor)|(1<<Layers.Block));
        public static int QueryMask=>TraversalCollision.Mask;
        public static bool Ground(Vector3 point,float distance,out RaycastHit hit)
            =>Physics.Raycast(point,Vector3.down,out hit,distance,QueryMask,QueryTriggerInteraction.Ignore)&&hit.normal.y>.85f;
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
            =>Ground(point+Vector3.up*.18f,.38f,out hit)&&Mathf.Abs(hit.point.y-point.y)<.13f&&Room(motor,hit.point+Vector3.up*.035f);
        public static bool Walkable(CastleSurvivor motor,Vector3 start,Vector3 end)
        {
            float distance=Vector3.ProjectOnPlane(end-start,Vector3.up).magnitude;
            int count=Mathf.Max(1,Mathf.CeilToInt(distance/.4f));float previous=start.y;
            for(int i=1;i<=count;i++)
            {
                var p=Vector3.Lerp(start,end,(float)i/count);
                if(!Ground(p+Vector3.up*.25f,.55f,out var hit)||Mathf.Abs(hit.point.y-previous)>.18f)return false;
                previous=hit.point.y;
            }
            return ClearSegment(motor,start+Vector3.up*.06f,end+Vector3.up*.06f);
        }
        public static bool ClearSegment(CastleSurvivor motor,Vector3 start,Vector3 end)
        {
            var d=end-start;float r=motor.Capsule.radius*.9f;
            return d.sqrMagnitude<.00001f||!Physics.CapsuleCast(start+Vector3.up*(r+.025f),start+Vector3.up*(motor.StandingHeight-r),r,d.normalized,d.magnitude,QueryMask,QueryTriggerInteraction.Ignore);
        }
        public static bool Route(CastleSurvivor motor,Vector3 end,ICastleBotTraversalAbility[] abilities,out CastleBotRoute route)
        {
            if(TryLink(motor,motor.transform.position,end,out route,out _))return true;
            if(abilities!=null)foreach(var ability in abilities)if(ability.CanReach(motor,end)){route=CastleBotRoute.Ability;return true;}
            return false;
        }
        // Evaluates hypothetical graph edges as well as the bot's current position.
        // The speed output is useful for a controlled walk-off to a lower landing.
        public static bool TryLink(CastleSurvivor motor,Vector3 start,Vector3 end,out CastleBotRoute route,out float speed)
        {
            route=CastleBotRoute.Walk;speed=motor.walkSpeed;
            float rise=end.y-start.y,distance=Vector3.ProjectOnPlane(end-start,Vector3.up).magnitude;
            if(distance<.05f||motor.gravity<=0||motor.walkSpeed<=0)return false;
            if(Mathf.Abs(rise)<.18f&&Walkable(motor,start,end))return true;
            if(rise>motor.jumpHeight+motor.vaultMaxRise-.15f||rise<-(motor.jumpHeight+motor.StandingHeight*2))return false;
            if(rise<-.3f&&DropArc(motor,start,end,out speed)){route=CastleBotRoute.Drop;return true;}
            if(rise<-.3f&&DropCatch(motor,start,end,out speed)){route=CastleBotRoute.Drop;return true;}
            speed=motor.walkSpeed;
            float v=Mathf.Sqrt(2*motor.gravity*motor.jumpHeight),disc=v*v-2*motor.gravity*rise;
            if(disc>=0)
            {
                float duration=(v+Mathf.Sqrt(disc))/motor.gravity;
                if(distance<=motor.walkSpeed*duration*.96f&&JumpArc(motor,start,end,duration,v))
                {route=CastleBotRoute.Jump;speed=distance/duration;return true;}
            }
            // A real face may be out of reach at takeoff but reachable near the apex.
            // Search the actual airborne intercept instead of requiring a ground-level face.
            if(VaultIntercept(motor,start,end,v,out float interceptSpeed)){route=CastleBotRoute.Vault;speed=interceptSpeed;return true;}
            return false;
        }
        static bool JumpArc(CastleSurvivor motor,Vector3 start,Vector3 end,float duration,float v)
        {
            var last=start+Vector3.up*.06f;
            int steps=Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(start,end)/.3f),8,24);
            for(int i=1;i<=steps;i++)
            {
                float t=duration*i/steps;var p=Vector3.Lerp(start,end,(float)i/steps);p.y=start.y+v*t-.5f*motor.gravity*t*t+.06f;
                if(!ClearSegment(motor,last,p))return false;last=p;
            }
            return true;
        }
        static bool VaultIntercept(CastleSurvivor motor,Vector3 start,Vector3 end,float v,out float speed)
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
                if(rise<.08f||rise>motor.vaultMaxRise-.04f||horizontal/t>motor.walkSpeed*.96f)continue;
                var intercept=start+direction*horizontal;intercept.y=y;
                var last=start+Vector3.up*.06f;bool clear=true;
                int steps=Mathf.Clamp(Mathf.CeilToInt(horizontal/.3f),6,20);
                for(int i=1;i<=steps;i++)
                {
                    float time=t*i/steps;var p=Vector3.Lerp(start,intercept,(float)i/steps);p.y=start.y+v*time-.5f*motor.gravity*time*time+.06f;
                    if(!ClearSegment(motor,last,p)){clear=false;break;}last=p;
                }
                var inside=face.point+direction*(motor.Capsule.radius+.12f);inside.y=top.point.y+.04f;
                var lifted=new Vector3(intercept.x,inside.y+.06f,intercept.z);
                if(clear&&Room(motor,inside)&&ClearSegment(motor,intercept+Vector3.up*.06f,lifted)&&ClearSegment(motor,lifted,inside+Vector3.up*.06f)){speed=horizontal/t;return true;}
            }
            return false;
        }
        static bool DropArc(CastleSurvivor motor,Vector3 start,Vector3 end,out float speed)
        {
            speed=0;var flat=Vector3.ProjectOnPlane(end-start,Vector3.up);float distance=flat.magnitude;var dir=flat.normalized;
            float edge=0;bool found=false;
            for(float d=.1f;d<distance;d+=.12f)
            {
                if(!Ground(start+dir*d+Vector3.up*.2f,.42f,out var hit)||Mathf.Abs(hit.point.y-start.y)>.2f){edge=Mathf.Max(0,d-.12f);found=true;break;}
            }
            if(!found)return false;
            float clearEdge=edge+motor.Capsule.radius+.04f,fallTime=Mathf.Sqrt(2*(start.y-end.y)/motor.gravity);
            speed=(distance-clearEdge)/Mathf.Max(.01f,fallTime);
            if(speed<.35f||speed>motor.walkSpeed*.96f)return false;
            float leaveTime=clearEdge/speed,total=leaveTime+fallTime;var last=start+Vector3.up*.06f;
            int steps=Mathf.Clamp(Mathf.CeilToInt(distance/.22f),8,28);
            for(int i=1;i<=steps;i++)
            {
                float t=total*i/steps,fall=Mathf.Max(0,t-leaveTime);var p=start+dir*(speed*t);p.y=start.y-.5f*motor.gravity*fall*fall+.06f;
                if(!ClearSegment(motor,last,p))return false;last=p;
            }
            return true;
        }
        static bool DropCatch(CastleSurvivor motor,Vector3 start,Vector3 end,out float speed)
        {
            speed=0;var flat=Vector3.ProjectOnPlane(end-start,Vector3.up);var dir=flat.normalized;
            if(!Ground(end+Vector3.up*.18f,.4f,out var top))return false;
            var faceStart=new Vector3(start.x,top.point.y-.1f,start.z);
            if(!Physics.Raycast(faceStart,dir,out var face,flat.magnitude+.05f,QueryMask,QueryTriggerInteraction.Ignore)||face.collider!=top.collider||Mathf.Abs(face.normal.y)>.35f)return false;
            float exit=-1;
            for(float d=.1f;d<flat.magnitude;d+=.12f)
                if(!Ground(start+dir*d+Vector3.up*.2f,.42f,out var hit)||Mathf.Abs(hit.point.y-start.y)>.2f){exit=Mathf.Max(0,d-.12f)+motor.Capsule.radius+.04f;break;}
            if(exit<0)return false;
            float catchDistance=Vector3.Dot(face.point-start,dir)-motor.Capsule.radius-.06f;
            if(catchDistance<=exit+.08f)return false;
            for(int sample=0;sample<3;sample++)
            {
                float rise=Mathf.Lerp(.2f,motor.vaultMaxRise*.8f,sample/2f);
                float fallTime=Mathf.Sqrt(2*(start.y-top.point.y+rise)/motor.gravity);
                float trialSpeed=(catchDistance-exit)/fallTime;
                if(trialSpeed<.35f||trialSpeed>motor.walkSpeed*.96f)continue;
                float leave=exit/trialSpeed,total=leave+fallTime;var last=start+Vector3.up*.06f;bool clear=true;
                int steps=Mathf.Clamp(Mathf.CeilToInt(catchDistance/.22f),8,28);
                for(int i=1;i<=steps;i++)
                {
                    float t=total*i/steps,fall=Mathf.Max(0,t-leave);var p=start+dir*(trialSpeed*t);p.y=start.y-.5f*motor.gravity*fall*fall+.06f;
                    if(!ClearSegment(motor,last,p)){clear=false;break;}last=p;
                }
                var intercept=start+dir*catchDistance;intercept.y=top.point.y-rise;
                var inside=face.point+dir*(motor.Capsule.radius+.12f);inside.y=top.point.y+.04f;
                var lifted=new Vector3(intercept.x,inside.y+.06f,intercept.z);
                if(clear&&Room(motor,inside)&&ClearSegment(motor,intercept+Vector3.up*.06f,lifted)&&ClearSegment(motor,lifted,inside+Vector3.up*.06f)){speed=trialSpeed;return true;}
            }
            return false;
        }
        public static void Nearby(CastleBotBrain bot,List<CastleBotLanding> candidates)
        {
            candidates.Clear();var motor=bot.Motor;var feet=motor.transform.position;
            var samples=new List<Vector3>();
            foreach(var rb in bot.Population.Session.world.Blocks)
            {
                if(!rb||!rb.gameObject.activeInHierarchy||Vector3.Dot(rb.rotation*Vector3.up,Vector3.up)<.93f)continue;
                if(!BotGeometrySamples.Near(rb,feet,6,6,9))continue;
                BotGeometrySamples.Fill(rb,samples);
                foreach(var p in samples)
                {
                    float distance=Vector3.ProjectOnPlane(p-feet,Vector3.up).magnitude,rise=p.y-feet.y;
                    if(distance<.6f||distance>7||rise>motor.jumpHeight+motor.vaultMaxRise-.15f||rise<-(motor.jumpHeight+motor.StandingHeight*2))continue;
                    var personality=bot.Personality;
                    float danger=rb.linearVelocity.magnitude*.8f+rb.angularVelocity.magnitude*2;
                    float threat=bot.Population.ThreatCost(p),crowd=bot.Population.Crowding(p,bot);
                    // No unconditional reward for climbing: local fallbacks should not pin every bot to the roof.
                    float score=-distance*.08f-danger*(1+personality.survivalPriority*3)-threat*(1+personality.survivalPriority*2)-crowd;
                    score+=bot.JourneyProgress(p)*1.1f-bot.RecentStopCost(p)*2-bot.RevisitCost(rb)*.3f;
                    score+=Mathf.PerlinNoise(p.x*.25f+bot.Seed,p.z*.25f+Time.time*.025f)*personality.exploration*1.4f;
                    score+=Vector3.Dot((p-feet).normalized,bot.WanderDirection)*.4f;
                    if(bot.Population.Session.Player.gameObject.activeInHierarchy)score-=Mathf.Min(10,Vector3.Distance(p,bot.Population.Session.Player.transform.position))*.025f*personality.sociability;
                    candidates.Add(new CastleBotLanding{surface=rb.transform,body=rb,local=rb.transform.InverseTransformPoint(p),score=score});
                }
            }
            candidates.Sort((a,b)=>b.score.CompareTo(a.score));
        }
    }
}
