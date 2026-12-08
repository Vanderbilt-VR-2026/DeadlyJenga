using DeadlyJenga.Core;
using DeadlyJenga.CastleBots;
using UnityEngine;

namespace DeadlyJenga.Wildlife
{
    [DisallowMultipleComponent]
    public sealed class IslandAnimal : MonoBehaviour,IWildlifeActor
    {
        IslandWildlife population;
        IslandAnimalModel model;
        CharacterController controller;
        Transform visual;
        Vector3 home,goal;
        float nextThink,nextStep,nextPose,vertical,phase,travel,stuckAt;
        Vector3 lastPosition;
        uint random;
        IslandWildlife.Habitat? marinaHabitat;
        float sizeScale=1,visualBaseY;
        float stridePhase,visualMotion,lastPoseAt,visualTurn;
        bool followBlocked, takingDetour;
        int detourSide;
        // The heading of the last refused step (a bank too steep to step up, or ground the beach rules
        // exclude); wandering skips it for a while.
        Vector3 blockedHeading;
        float blockedUntil;
        bool HeadingBlocked(Vector3 delta) => Time.unscaledTime < blockedUntil && Vector3.Dot(delta.normalized, blockedHeading) > .7f;
        public string Species {get;private set;}
        public bool Tame => FollowTarget;
        public Transform FollowTarget {get;private set;}
        public float DistanceTravelled {get;private set;}
        public int Decisions {get;private set;}
        public bool Hovering => Species=="ray";
        internal static float BodyRadius(string species) => species=="crab"?.38f:IslandAnimalModel.IsGumdrop(species)?.42f:.27f;
        internal static float BodyHeight(string species) => IslandAnimalModel.IsGumdrop(species)?.97f:species=="fox"?1.14f:species=="otter"||species=="monkey"?1.0f:species=="jaguar"||species=="penguin"?.92f:.72f;
        public void Initialize(IslandWildlife owner,string species,int seed)
        {
            sizeScale=owner.BodyScale;
            population=owner;Species=species;random=(uint)(seed*7919+1);phase=Next()*20;
            home=goal=lastPosition=transform.position;
            var child=new GameObject("Visual");visual=child.transform;visual.SetParent(transform,false);
            model=child.AddComponent<IslandAnimalModel>();model.Build(species);visual.localScale=Vector3.one*sizeScale;
            if(sizeScale<1)
            {
                float bottom=float.PositiveInfinity;
                foreach(var renderer in model.GetComponentsInChildren<Renderer>())bottom=Mathf.Min(bottom,transform.InverseTransformPoint(renderer.bounds.min).y);
                if(!float.IsInfinity(bottom)&&!float.IsNaN(bottom))visualBaseY=-bottom;
                visual.localPosition=Vector3.up*visualBaseY;
            }
            gameObject.layer=2;
            controller=gameObject.AddComponent<CharacterController>();controller.radius=BodyRadius(species)*sizeScale;
            controller.height=BodyHeight(species)*sizeScale;
            if(sizeScale<1)controller.height=Mathf.Max(controller.height,controller.radius*2);
            controller.center=Vector3.up*(controller.height*.5f);
            controller.includeLayers=IslandWildlife.GroundMask;controller.layerOverridePriority=100;
            controller.skinWidth=.025f*sizeScale;controller.stepOffset=.15f*sizeScale;controller.slopeLimit=48;controller.minMoveDistance=0;
            // Wildlife is non-blocking to players. Its controller only sweeps against the map.
            int survivor=Layers.Survivor;controller.excludeLayers=(1<<2)|(survivor>=0?1<<survivor:0);
            nextThink=Time.unscaledTime+Next()*.3f;nextStep=Time.unscaledTime;
            lastPoseAt=Time.unscaledTime;
            stridePhase=phase;
        }
        internal void SetMarinaHabitat(IslandWildlife.Habitat habitat) => marinaHabitat = habitat;

        public void SetCompanion(Transform target){FollowTarget=target;home=transform.position;nextThink=0;followBlocked=takingDetour=false;detourSide=0;}
        float Next(){random^=random<<13;random^=random>>17;random^=random<<5;return (random&0xffffff)/16777216f;}
        float Speed => IslandAnimalModel.IsGumdrop(Species)?.87f:Species=="tortoise"?.32f:Species=="seal"?.65f:Species=="boar"?1.05f:Species=="jaguar"?1.75f:1.25f;
        void Update()
        {
            if(!population||!controller)return;
            float now=Time.unscaledTime;
            var camera=population.Session?.ActiveCamera;
            float distance=camera?Vector3.Distance(camera.transform.position,transform.position):0;
            if(now>=nextThink){nextThink=now+.55f+Next()*.35f;Think();}
            if(now>=nextStep)
            {
                float step=distance>45?.18f:.05f;nextStep=now+step;Move(step,now);
            }
            if(now>=nextPose&&distance<65)
            {
                float dt=Mathf.Min(.15f,now-lastPoseAt);
                lastPoseAt=now;
                nextPose=now+(distance>30?.12f:.033f);
                visualMotion=Mathf.MoveTowards(visualMotion,travel,dt*6);
                stridePhase=Mathf.Repeat(stridePhase+dt*model.StrideRate*visualMotion,Mathf.PI*2);
                float lift=Species=="frog"&&!controller.isGrounded?Mathf.Clamp(vertical/3.5f,-1,1):0;
                model.Animate(now+phase,stridePhase,visualMotion,lift,visualTurn,out float bob,out Vector3 tilt);
                visual.localPosition=Vector3.up*(visualBaseY+bob*sizeScale);
                visual.localRotation=Quaternion.Euler(tilt);
            }
            if(transform.position.y<(population.World?.Center.y??0)-20)Destroy(gameObject);
        }
        void Think()
        {
            Decisions++;
            var feet = transform.position;
            float exposure = BotHazardRisk.Cost(feet);
            if (exposure >= 1)
            {
                takingDetour=false;
                ChooseEscape(feet, exposure);
                return;
            }
            if(FollowTarget)
            {
                var delta=FollowTarget.position-transform.position;delta.y=0;
                if(delta.sqrMagnitude>9*sizeScale*sizeScale)
                {
                    if(takingDetour && Vector3.ProjectOnPlane(goal-feet,Vector3.up).sqrMagnitude>.16f*sizeScale*sizeScale &&
                        BotHazardRisk.CorridorCost(feet,goal)<1)return;
                    takingDetour=false;
                    Vector3 desired=FollowTarget.position-delta.normalized*(1.8f*sizeScale);
                    if (!followBlocked && population.TryGround(desired, FollowTarget.position.y + 1, 5, out var floor) &&
                        BotHazardRisk.CorridorCost(feet, floor) < 1) goal = floor;
                    else ChooseFollowDetour(feet,delta.normalized);
                }
                else {goal=feet;followBlocked=takingDetour=false;detourSide=0;}
                return;
            }
            if((goal-transform.position).sqrMagnitude>.7f*sizeScale*sizeScale&&Time.unscaledTime-stuckAt<3)return;
            if (marinaHabitat is { } habitat)
            {
                ChooseHabitatGoal(feet, habitat);
                return;
            }
            if(Next()<.25f){goal=transform.position;return;}
            for(int i=0;i<6;i++)
            {
                float angle=Next()*Mathf.PI*2;float radius=i<3?1.0f+Next()*3.5f:.45f+Next()*.45f;
                var origin=i<3?home:transform.position;
                var candidate=origin+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
                if(population.TryGround(candidate,transform.position.y+1,3,out var p) && BotHazardRisk.CorridorCost(feet, p) < 1)
                {
                    var delta=p-transform.position;delta.y=0;
                    if(delta.sqrMagnitude>.1f*sizeScale*sizeScale&&!HeadingBlocked(delta)&&!Physics.SphereCast(transform.position+Vector3.up*(.4f*sizeScale),.20f*sizeScale,delta.normalized,out _,delta.magnitude,IslandWildlife.GroundMask,QueryTriggerInteraction.Ignore)){goal=p;break;}
                }
            }
            stuckAt=Time.unscaledTime;
        }
        void ChooseHabitatGoal(Vector3 feet, IslandWildlife.Habitat habitat)
        {
            goal = feet;
            for (int i = 0; i < 12; i++)
            {
                float angle = Next() * Mathf.PI * 2;
                float radius = Mathf.Lerp(1, 2.7f, Next());
                var sample = (i < 8 ? home : feet) + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * radius;
                if (!population.HabitatFloor(habitat, sample, out var floor)) continue;
                var delta = Vector3.ProjectOnPlane(floor - feet, Vector3.up);
                if (delta.sqrMagnitude < .25f || HeadingBlocked(delta) ||
                    !population.HabitatFloor(habitat, feet + delta * .5f, out _) ||
                    Physics.SphereCast(feet + Vector3.up * (controller.radius + .18f), controller.radius,
                        delta.normalized, out _, delta.magnitude, IslandWildlife.GroundMask, QueryTriggerInteraction.Ignore))
                    continue;
                goal = floor;
                stuckAt = Time.unscaledTime;
                return;
            }
        }

        void ChooseFollowDetour(Vector3 feet, Vector3 forward)
        {
            if(detourSide==0)detourSide=(random&1)==0?1:-1;
            float distance=Mathf.Max(controller.radius*4,Speed*1.1f);
            var origin=feet+Vector3.up*(controller.height*.5f+.06f);
            goal=feet;
            for(int i=0;i<6;i++)
            {
                int side=i<3?detourSide:-detourSide;
                var direction=Quaternion.AngleAxis(side*(45+45*(i%3)),Vector3.up)*forward;
                if(Physics.SphereCast(origin,controller.radius*.9f,direction,out _,distance,IslandWildlife.GroundMask,QueryTriggerInteraction.Ignore))continue;
                if(!population.TryGround(feet+direction*distance,feet.y+.8f,1.6f,out var floor) ||
                    BotHazardRisk.CorridorCost(feet,floor)>=1)continue;
                goal=floor;
                takingDetour=true;
                followBlocked=false;
                detourSide=side;
                break;
            }
        }
        void ChooseEscape(Vector3 feet, float exposure)
        {
            // Think runs on the animal's staggered decision timer. The motor still checks
            // support on each step, including when the proposed floor collapses later.
            float best = exposure;
            float angle = Next() * Mathf.PI * 2;
            goal = feet;
            for (int i = 0; i < 6; i++)
            {
                var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                angle += Mathf.PI / 3;
                float distance = Mathf.Clamp(Speed * 3.5f, 2, 6);
                if (!population.TryGround(feet + direction * distance, feet.y + 1, 2, out var floor)) continue;
                float risk = BotHazardRisk.Cost(floor);
                if (risk >= best || !BotHazardRisk.EscapeCorridorSafe(feet,floor)) continue;
                if (Physics.SphereCast(feet + Vector3.up * controller.height * .5f, controller.radius,
                    direction, out _, distance, IslandWildlife.GroundMask, QueryTriggerInteraction.Ignore)) continue;
                best = risk;
                goal = floor;
            }
        }
        void Move(float dt,float now)
        {
            var direction=goal-transform.position;direction.y=0;
            bool go=direction.sqrMagnitude>.10f*sizeScale*sizeScale;
            float turn = go ? Mathf.Clamp(Vector3.SignedAngle(transform.forward, direction, Vector3.up) / 65, -1, 1) : 0;
            visualTurn = Mathf.MoveTowards(visualTurn, turn, dt * 5);
            if(go)
            {
                direction.Normalize();
                var probe=transform.position+direction*(controller.radius+.30f);
                // Stop at unsupported edges instead of walking off platforms or teleporting.
                bool supported = !Tame && marinaHabitat is { } habitat
                    ? population.HabitatFloor(habitat, probe, out _)
                    : population.TryGround(probe,transform.position.y+.8f,1.6f,out _);
                if(!supported){blockedHeading=direction;blockedUntil=now+3;go=false;goal=transform.position;nextThink=now+.4f;followBlocked=Tame;takingDetour=false;}
                else transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(direction),dt*170);
            }
            float speed=Speed*(Tame?1.25f:1);
            vertical=controller.isGrounded?-1:Mathf.Max(-12,vertical-20*dt);
            if(Species=="frog"&&go&&controller.isGrounded&&Mathf.Sin(now*3+phase)>.92f)vertical=3.5f;
            var motion=(go?direction*speed:Vector3.zero)+Vector3.up*vertical;
            var flags=controller.Move(motion*dt);
            // Without remembering refused steps, the next decision picked the same step again and the
            // beetle stood still on the bank behind the Marina gift shop.
            if(go&&(flags&CollisionFlags.Sides)!=0){blockedHeading=direction;blockedUntil=now+3;goal=transform.position;nextThink=now+.15f;followBlocked=Tame;takingDetour=false;}
            var delta=transform.position-lastPosition;delta.y=0;DistanceTravelled+=delta.magnitude;lastPosition=transform.position;
            travel=Mathf.Clamp01(delta.magnitude/Mathf.Max(.001f,speed*dt));
        }
    }
}
