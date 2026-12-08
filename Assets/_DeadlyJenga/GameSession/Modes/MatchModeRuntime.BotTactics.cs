using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public static class ModeBotTactics
    {
        public static float CombatUtility(float distance,bool visible,float health,bool carrier)
            => Mathf.Clamp01(1-distance/20)*.5f+(visible?.3f+Mathf.Clamp01(1-health)*.25f+(carrier?.4f:0):0);
        // A small preference between otherwise legal, visible opponents leaves room to address an immediate threat.
        public static float OpponentRoleBonus(bool playerCompetition, bool spawnedEnemy, bool visible)
            => visible && (playerCompetition != spawnedEnemy) ? .12f : 0;
        // A teamless Demo uses its friendly-fire switch as the PvP switch: when it is off, players and
        // survivor bots cannot hurt each other. Spawned enemies (monsters) still fight everyone.
        public static bool PlayersMayHarmEachOther(ModeRules rules)
            => rules == null || rules.mode != GameModeKind.Demo || rules.friendlyFire || ModeSimulation.TeamMode(rules);
        public static BotRelationship PublicRelationship(GameModeKind mode, bool teamMode, bool punchesPermitted,
            int observerTeam, int observedTeam, bool observerInfected, bool observedInfected)
        {
            if (mode == GameModeKind.Infection || observerInfected || observedInfected)
                return observerInfected == observedInfected ? BotRelationship.Friendly : BotRelationship.Hostile;
            if (teamMode && observerTeam >= 0 && observerTeam == observedTeam) return BotRelationship.Friendly;
            if (mode == GameModeKind.MurderMystery) return BotRelationship.Unspecified;
            if (!punchesPermitted && mode is GameModeKind.Demo or GameModeKind.Survival) return BotRelationship.Neutral;
            return BotRelationship.Hostile;
        }
        public static bool Retreat(float health, bool lastLife, int enemies, int allies) => enemies > 0 && (health < .35f || lastLife && health < .65f && enemies > allies + 1);
        public static float EscortThreatUrgency(Vector3 escort, Vector3 protectedPosition, float protectedHealth, Vector3 threat)
        {
            if ((protectedPosition - escort).sqrMagnitude >= 64) return -1;
            float distance = Vector3.Distance(protectedPosition, threat);
            return distance < 7 ? 1 - distance / 7 + (1 - Mathf.Clamp01(protectedHealth)) * .5f : -1;
        }
        public static float EscapeUtility(Vector3 feet, Vector3 point, IList<Vector3> threats)
        {
            float before=30,after=30;
            foreach(var threat in threats){before=Mathf.Min(before,Vector3.Distance(feet,threat));after=Mathf.Min(after,Vector3.Distance(point,threat));}
            return Mathf.Clamp((after-before)*.25f-Vector3.Distance(feet,point)*.025f,-5,5);
        }
        public static float SupportUtility(Vector3 feet,Vector3 point,float water)
        {
            float rise = point.y - feet.y;
            // Prefer nearby climbing stages once a landing already gains a storey.
            float gain = Mathf.Min(rise, 4) * .18f + Mathf.Max(0, rise - 4) * .025f;
            float clearance = point.y - water;
            float waterSafety = Mathf.Clamp(clearance, -8, 0) * .25f + Mathf.Clamp(clearance, 0, 24) * .025f;
            return Mathf.Clamp(gain + waterSafety - Vector3.Distance(feet, point) * .035f, -5, 5);
        }
        public static bool BlockRefreshed(bool grounded,int standing,int block,int owner,int team,float emptySeconds)
            => grounded&&block>=0&&team>=0&&standing==block&&owner==team&&emptySeconds<=.05f;
        public static bool MysteryHostile(MysteryRole self,bool witnessed) => self==MysteryRole.Murderer||witnessed;
        public static bool NoticeDrawnWeapon(Vector3 observer,Quaternion facing,Vector3 target)
        {
            var delta=target-observer;
            return delta.sqrMagnitude<=225&&(delta.sqrMagnitude<.01f||Vector3.Dot(facing*Vector3.forward,delta.normalized)>.15f);
        }
    }

    public sealed partial class MatchModeRuntime : IBotRelationshipRuntime
    {
        public BotRelationship RelationshipFor(GameObject observer, GameObject observed)
        {
            if (!Authority || !observer || !observed || simulation == null ||
                !actorIds.TryGetValue(observer, out var observerId) || !actorIds.TryGetValue(observed, out var observedId))
                return BotRelationship.Unspecified;
            if (observer == observed) return BotRelationship.Friendly;
            var source = simulation.Find(observerId);
            var target = simulation.Find(observedId);
            if (source == null || !source.present || target == null || !target.present) return BotRelationship.Unspecified;
            return PublicRelationship(Rules, ModeSimulation.TeamMode(Rules), source.frame, target.frame);
        }

        BotRelationship PublicRelationship(ModeRules rules, bool teamMode, MatchPlayerFrame source, MatchPlayerFrame target)
        {
            bool punches = rules.punchEnabled && (ModeBotTactics.PlayersMayHarmEachOther(rules) ||
                SpawnedEnemy(source.id) || SpawnedEnemy(target.id));
            return ModeBotTactics.PublicRelationship(rules.mode, teamMode, punches,
                source.team, target.team, source.role=="infected", target.role=="infected");
        }
        bool SpawnedEnemy(string id) => SpawnedEnemy(FindActor(id));
        static bool SpawnedEnemy(IModeActor actor)
            => actor != null && actor.gameObject && actor.gameObject.GetComponent<IEnemyActor>()?.IsEnemy == true;

        sealed partial class MatchBotFacts
        {
            struct Visit { public float entered,until,last; }
            readonly Dictionary<(string actor,string target),Visit> visits=new Dictionary<(string,string),Visit>();
            readonly List<Vector3> threats=new List<Vector3>();
            readonly List<BotObjective> knownHostiles=new List<BotObjective>();
            readonly List<BotDirectorTarget> ranked=new List<BotDirectorTarget>(16);
            readonly List<MatchPlayerFrame> protectedCarriers=new();
            readonly List<MatchPlayerFrame> activeCarriers=new();
            readonly List<List<BotDirectorTarget>> escortLists=new();
            readonly Dictionary<string,List<BotDirectorTarget>> escortThreats=new();
            readonly Dictionary<string,BotDirectorTarget> observedVips=new();
            readonly Dictionary<string,(BotDirectorTarget target,float until)> escapes=new Dictionary<string,(BotDirectorTarget,float)>();
            static readonly string[] tacticQueries={"hill-threats","block-threats","home-threats","escort-threats","close-threats","owned-blocks","escape-routes","unarmed-escape-routes","regroup","patrol","survival-roam","mystery-refuge","friendly-vip","opposing-vip","remembered-vip","vip-search"};
            static readonly string[] tacticConditions={"threat-near","needs-retreat","visited","target-infected","target-revived","body-reported","sheriff-promoted","block-refreshed","is-vip"};

            void PruneTacticalMemory()
            {
                if(visits.Count<4096)return;
                var old=new List<(string,string)>();foreach(var v in visits)if(Time.time-v.Value.last>60)old.Add(v.Key);
                foreach(var key in old)visits.Remove(key);
                if(visits.Count>4096)visits.Clear();
            }
            void Known(BotDirectorActor actor)
            {knownHostiles.Clear();if(owner.MysteryActive&&!IsEnemy(actor.id)){if(!mysteries.TryGetValue(actor.id,out var goals)){goals=new List<BotObjective>();owner.CollectMystery(actor.id,goals,publicMystery);mysteries[actor.id]=goals;}foreach(var goal in goals)if(goal.kind==BotObjectiveKind.Attack||goal.kind==BotObjectiveKind.Evade)knownHostiles.Add(goal);}else Hostiles(actor,knownHostiles);}
            bool TestTactic(string name,BotDirectorActor actor,BotDirectorTarget target)
            {
                switch(name)
                {
                    case "is-vip": return Sim.Find(actor.id)?.frame.isVip == true;
                    case "threat-near": Known(actor);foreach(var h in knownHostiles)if((h.position-actor.position).sqrMagnitude<144)return true;return false;
                    case "needs-retreat":
                        Known(actor);int enemies=0,allies=0;foreach(var h in knownHostiles)if((h.position-actor.position).sqrMagnitude<100)enemies++;
                        foreach(var p in Sim.Participants)if(p.present&&p.frame.alive&&p.frame.id!=actor.id&&p.frame.team==actor.team&&(p.frame.position-actor.position).sqrMagnitude<100)allies++;
                        bool last=false;foreach(var team in owner.frame.teams)if(team.id==actor.team)last=team.tickets==0;
                        return ModeBotTactics.Retreat(Sim.Find(actor.id)?.frame.health??1,last,enemies,allies);
                    case "visited":
                        var key=(actor.id,target.id);bool remembered=visits.TryGetValue(key,out var visit);visit.last=Time.time;
                        if(Time.time<visit.until){visits[key]=visit;return true;}
                        if(Vector3.Distance(actor.position,target.position)>1.5f){visit.entered=0;if(remembered)visits[key]=visit;return false;}
                        if(visit.entered<=0)visit.entered=Time.time;
                        if(Time.time-visit.entered>=1.5f){visit.until=Time.time+12;visit.entered=0;visits[key]=visit;return true;}
                        visits[key]=visit;return false;
                    case "block-refreshed":
                        return int.TryParse(target.id,out int block)&&ModeBotTactics.BlockRefreshed(Sim.Find(actor.id).grounded,Sim.Find(actor.id).frame.standingBlock,block,Sim.OwnerOf(block),actor.team,Sim.EmptySecondsOf(block));
                    case "target-infected": return Sim.Find(target.id)?.frame.role=="infected";
                    case "target-revived": return owner.MysteryActive&&owner.mystery.Alive(TargetPerson(target.id))&&!owner.mystery.IsDowned(TargetPerson(target.id));
                    case "body-reported":
                        if(!owner.MysteryActive)return false;
                        foreach(var b in (publicMystery??owner.mystery.Public()).bodies)if(target.id=="investigate:"+b.id)return b.reported;return false;
                    case "sheriff-promoted": return owner.MysteryActive&&owner.mystery.Role(actor.id)==MysteryRole.Sheriff;
                    default: throw new ArgumentException("Unknown bot condition: "+name);
                }
            }
            static readonly string[] personPrefixes={"revive:","stalk:","witnessed:"};
            static string TargetPerson(string id)
            {
                foreach(var prefix in personPrefixes)if(id.StartsWith(prefix,StringComparison.Ordinal))return id.Substring(prefix.Length);
                return id;
            }
            bool PunchEnabled(BotDirectorActor actor) =>
                owner.TryReadActorRules(actor.body, out var rules) && rules.punchEnabled;

            void QueryTactic(string name,BotDirectorActor actor,List<BotDirectorTarget> results)
            {
                switch(name)
                {
                    case "close-threats":
                        if (!PunchEnabled(actor)) return;
                        var self=Sim.Find(actor.id);if(self==null)return;
                        List<BotObjective> contacts;
                        bool useMysteryRoles = owner.MysteryActive && !IsEnemy(actor.id);
                        if(useMysteryRoles)
                        {
                            if(!mysteries.TryGetValue(actor.id,out contacts))
                            {contacts=new List<BotObjective>();owner.CollectMystery(actor.id,contacts,publicMystery);mysteries[actor.id]=contacts;}
                        }
                        else {Known(actor);contacts=knownHostiles;}
                        // Keep pursuing an observed VIP through the last few steps of an existing attack.
                        // A guard at arm's length can otherwise interrupt every approach between nearby levels.
                        if (owner.Rules.mode == GameModeKind.Vip &&
                            observedVips.TryGetValue(actor.id, out var closeVip) && closeVip.subject &&
                            (closeVip.position - actor.position).sqrMagnitude <= 4f * 4f &&
                            owner.ObjectiveDirector.TryGet(actor.id, out var current, out _) &&
                            current.subject == closeVip.subject && current.id.StartsWith("attack-vip/", StringComparison.Ordinal))
                            return;
                        foreach(var h in contacts)
                        {
                            if(useMysteryRoles&&h.kind!=BotObjectiveKind.Attack&&h.kind!=BotObjectiveKind.Evade)continue;
                            if(!h.subject||(h.position-actor.position).sqrMagnitude>2.2f*2.2f||!owner.actorIds.TryGetValue(h.subject,out var id))continue;
                            var other=Sim.Find(id);
                            if(other==null||!other.present||!other.frame.alive||other.frame.dying||ModeActorRuleView.Read(owner, h.subject)?.downed == true)continue;
                            bool visible = useMysteryRoles ? owner.VisibleToActor(self.frame,other.frame) : visibleHostiles.Contains((actor.id,id));
                            if (!visible) continue;
                            Add(results,h.id,h.position,h.subject,0,1.1f);
                            var item=results[results.Count-1];item.utility=h.priority;results[results.Count-1]=item;
                            if(results.Count>=4)break;
                        }
                        return;
                    case "escape-routes": case "regroup": Escape(actor,results,false);return;
                    case "unarmed-escape-routes":
                        if (!PunchEnabled(actor)) Escape(actor,results,false);
                        return;
                    case "mystery-refuge": Escape(actor,results,true);return;
                    case "patrol": SafeSupports(actor,results,true);return;
                    case "survival-roam": SurvivalRoam(actor,results);return;
                    case "owned-blocks":
                        foreach(var pair in owner.blockIds)
                        {
                            if(!pair.Key||Sim.OwnerOf(pair.Value)!=actor.team)continue;
                            if(!BlockPoint(actor,pair.Key.GetComponent<Collider>(),out var point))continue;
                            Add(results,pair.Value.ToString(),point,pair.Key.gameObject,0,.25f);
                            var item=results[results.Count-1];item.utility=owner.Rules.claimDecaySeconds>0?Mathf.Clamp01(Sim.EmptySecondsOf(pair.Value)/owner.Rules.claimDecaySeconds)*1.5f:0;results[results.Count-1]=item;
                            if(results.Count>=12)break;
                        }
                        return;
                    case "friendly-vip":
                        if (owner.Rules.mode != GameModeKind.Vip) return;
                        var friendlyVip = Sim.VipForTeam(actor.team);
                        if (friendlyVip != null && friendlyVip.id != actor.id && friendlyVip.alive && !friendlyVip.dying)
                            Add(results, friendlyVip.id, friendlyVip.position, owner.FindActor(friendlyVip.id)?.gameObject);
                        return;
                    case "opposing-vip":
                        if (owner.Rules.mode != GameModeKind.Vip || !PunchEnabled(actor)) return;
                        Known(actor);
                        if (observedVips.TryGetValue(actor.id, out var opponent))
                        {
                            // Attack leases require a visible contact.
                            if (opponent.subject) results.Add(opponent);
                        }
                        return;
                    case "remembered-vip":
                        if (owner.Rules.mode != GameModeKind.Vip || !PunchEnabled(actor)) return;
                        Known(actor);
                        if (observedVips.TryGetValue(actor.id, out var memory) && !memory.subject)
                        {
                            var location = new BotDirectorTarget { id = PointId(memory.position), position = memory.position };
                            if (!TestTactic("visited", actor, location)) results.Add(location);
                        }
                        return;
                    case "vip-search":
                        ScoutForVip(actor,results);
                        return;
                    case "escort-threats":
                        if (!PunchEnabled(actor)) return;
                        if (!hostileCache.ContainsKey(actor.id))
                        {
                            knownHostiles.Clear();
                            Hostiles(actor,knownHostiles);
                        }
                        if (escortThreats.TryGetValue(actor.id,out var threats)) results.AddRange(threats);
                        return;
                    case "hill-threats": case "block-threats": case "home-threats":
                        if(!PunchEnabled(actor))return;
                        var home = name == "home-threats" ? Own(actor.team) : null;
                        if (name == "home-threats" && (home == null || Vector3.Distance(actor.position, home.home) >= 10)) return;
                        if (name == "hill-threats" && Vector3.Distance(actor.position, Sim.Hill) >= owner.Rules.hillRadius + 4) return;
                        var defender = Sim.Find(actor.id);
                        Known(actor);
                        ranked.Clear();
                        foreach (var hostile in knownHostiles)
                        {
                            if (!hostile.subject || (hostile.position - actor.position).sqrMagnitude > 100) continue;

                            float urgency;
                            switch (name)
                            {
                                case "hill-threats":
                                    float hillDistance = Vector3.Distance(hostile.position, Sim.Hill);
                                    if (hillDistance >= owner.Rules.hillRadius + 2) continue;
                                    urgency = 1 - Mathf.Clamp01(hillDistance / (owner.Rules.hillRadius + 2));
                                    break;
                                case "home-threats":
                                    float homeDistance = Vector3.Distance(hostile.position, home.home);
                                    if (homeDistance >= 8) continue;
                                    urgency = 1 - homeDistance / 8;
                                    break;
                                default: // block-threats
                                    int block = Sim.Find(hostile.id)?.frame.standingBlock ?? -1;
                                    if (block < 0) continue;
                                    bool sharedBlock = defender?.frame.standingBlock == block;
                                    if (!sharedBlock && Sim.OwnerOf(block) != actor.team) continue;
                                    urgency = sharedBlock ? 1 : .4f;
                                    break;
                            }
                            Rank(new BotDirectorTarget { id = hostile.id, position = hostile.position,
                                subject = hostile.subject, utility = hostile.priority + urgency * 2 }, 8);
                        }
                        results.AddRange(ranked);
                        return;
                    default: throw new ArgumentException("Unknown bot query: "+name);
                }
            }
            bool BlockPoint(BotDirectorActor actor,Collider collider,out Vector3 point)
            {
                point=default;if(!collider||!collider.enabled||(collider.bounds.ClosestPoint(actor.position)-actor.position).sqrMagnitude>1600)return false;
                var body=collider.attachedRigidbody;if(body&&body.linearVelocity.sqrMagnitude>.25f)return false;
                var bounds=collider.bounds;
                if(!collider.Raycast(new Ray(new Vector3(bounds.center.x,bounds.max.y+.5f,bounds.center.z),Vector3.down),out var hit,bounds.size.y+1)||hit.normal.y<.7f)return false;
                return Footing(actor,hit.point+.04f*Vector3.up,out point,1);
            }
            bool Footing(BotDirectorActor actor,Vector3 probe,out Vector3 point,float depth=8)
            {
                point=default;int mask=1|(1<<Layers.Block)|(1<<Layers.Surface);
                if(!Physics.Raycast(probe+Vector3.up*.4f,Vector3.down,out var hit,depth+.4f,mask,QueryTriggerInteraction.Ignore)||hit.normal.y<.7f)return false;
                point=hit.point+Vector3.up*.04f;
                if(point.y<=(Services.World?.WaterHeight(point)??-100)+.25f&&!(ModeActorRuleView.Read(owner, actor.body)?.island==IslandRule.Walkable&&hit.collider.gameObject.layer==0))return false;
                var body=owner.FindActor(actor.id);float height=body==null?1.8f:Mathf.Clamp(body.ViewPose.position.y-actor.position.y+.15f,.8f,5);
                float radius=Mathf.Min(.28f,height*.2f);
                return !Physics.CheckCapsule(point+Vector3.up*(radius+.04f),point+Vector3.up*(height-radius),radius,mask,QueryTriggerInteraction.Ignore);
            }
            void ScoutForVip(BotDirectorActor actor,List<BotDirectorTarget> results)
            {
                var world=Services.World;
                if (owner.Rules.mode!=GameModeKind.Vip || world==null || (actor.team < 0 || actor.team >= owner.Rules.teamCount) ||
                    !PunchEnabled(actor)) return;
                Known(actor);
                foreach (var hostile in knownHostiles)
                    if (hostile.subject) return;

                // Keep the selected approach through arrival. Distance and progress thresholds apply only to new candidates.
                if (owner.botDirector!=null && owner.botDirector.TryGet(actor.id,out var current,out _) &&
                    current.id.StartsWith("scout-vip/",StringComparison.Ordinal) &&
                    Footing(actor,current.position,out var footing,.3f) && Mathf.Abs(footing.y-current.position.y)<.2f)
                {
                    Add(results,PointId(current.position),current.position,null,0,current.radius);
                    return;
                }

                owner.RefreshSupportGoals();
                ranked.Clear();
                Vector3 anchor=VipSearchAnchor(actor,world);
                foreach (var point in owner.supportCandidates) AddVipScoutPoint(actor,anchor,point);
                if (ranked.Count==0)
                {
                    Vector3 direction=Vector3.ProjectOnPlane(anchor-actor.position,Vector3.up).normalized;
                    var across=Vector3.Cross(Vector3.up,direction);
                    for (int distance=8;distance<=24;distance+=8)
                        for (int lane=-1;lane<=1;lane++)
                            if (Footing(actor,actor.position+direction*distance+across*(lane*3)+Vector3.up*3,out var ground,13))
                                AddVipScoutPoint(actor,anchor,ground);
                }
                results.AddRange(ranked);
            }

            Vector3 VipSearchAnchor(BotDirectorActor actor,IWorldQuery world)
            {
                // Only public start areas and map bounds inform the search. VIP locations come from sight.
                uint seed=2166136261;
                foreach (char character in actor.id) seed=unchecked((seed^character)*16777619);
                Vector3 center=world.Center;
                var layout=owner.AuthoredLayout();
                Vector3 front=Vector3.zero;
                float reach=0;
                if (layout && layout.teams is { Length: >=2 } && layout.teams[0]?.spawns is { Length: >0 } first &&
                    layout.teams[1]?.spawns is { Length: >0 } second)
                {
                    if (actor.team==1) (first,second)=(second,first);
                    Vector3 from=Vector3.zero,to=Vector3.zero;
                    foreach (var point in first) from+=point;
                    foreach (var point in second) to+=point;
                    from=owner.LayoutPosition(from/first.Length);
                    to=owner.LayoutPosition(to/second.Length);
                    Vector3 delta=Vector3.ProjectOnPlane(to-from,Vector3.up);
                    if (delta.sqrMagnitude>100)
                    {
                        center=(from+to)*.5f;
                        front=delta.normalized;
                        reach=delta.magnitude*.5f;
                    }
                }
                if (front==Vector3.zero && owner.Rules.spawn==SpawnRule.TeamPoles)
                {
                    var size=world.PlayableBounds.extents;
                    bool eastWest=size.x>size.z;
                    front=(eastWest?Vector3.right:Vector3.forward)*(actor.team==0?-1:1);
                    reach=(eastWest?size.x:size.z)*SpawnRimFraction;
                }
                if (front==Vector3.zero)
                {
                    float angle=(seed%8)*Mathf.PI*.25f;
                    front=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                    reach=Mathf.Min(world.PlayableBounds.extents.x,world.PlayableBounds.extents.z)*.5f;
                }
                var side=Vector3.Cross(Vector3.up,front);
                float lane=((int)(seed%3)-1)*Mathf.Min(6,reach*.22f);
                return center+front*reach+side*lane;
            }

            void AddVipScoutPoint(BotDirectorActor actor,Vector3 anchor,Vector3 point)
            {
                if (!ModeSearchGeometry.VipScoutUtility(actor.position,anchor,point,out float utility)) return;
                var candidate=new BotDirectorTarget { id=PointId(point),position=point,utility=utility,radius=1.2f };
                if (!TestTactic("visited",actor,candidate)) Rank(candidate,6);
            }

            void SurvivalRoam(BotDirectorActor actor, List<BotDirectorTarget> results)
            {
                if (Sim.Find(actor.id)?.grounded != true) return;
                bool waterpark = MatchChoices.MapId == "mode-tycoon";
                // Broad, connected decks can offer longer walks within the same probe budget.
                // Keep local steps as fallback candidates behind the existing crossing objectives.
                float rotation = waterpark ? actor.id[^1] % 8 * 45f : 0f;
                float routeUtility = waterpark ? -1.5f : 0f;
                if (owner.botDirector.TryGet(actor.id, out var current, out _) &&
                    current.id.StartsWith("walk-the-platform/", StringComparison.Ordinal) &&
                    Footing(actor, current.position, out var previousFloor, .65f) &&
                    Mathf.Abs(previousFloor.y - current.position.y) < .2f)
                {
                    results.Add(new BotDirectorTarget
                    {
                        id = PointId(current.position), position = current.position,
                        radius = current.radius, utility = routeUtility
                    });
                    return;
                }

                // Snap the probes to stable cells so a moving actor can complete and remember a stop.
                Vector3 anchor = actor.position;
                anchor.x = Mathf.Round(anchor.x);
                anchor.z = Mathf.Round(anchor.z);
                for (int probe = 0; probe < 8 && results.Count < 3; probe++)
                {
                    float bearing = rotation + probe * 45;
                    float stride = waterpark && (probe & 1) == 0 ? 5f : 2f;
                    var offset = Quaternion.Euler(0, bearing, 0) * Vector3.forward * stride;
                    var sample = anchor + offset;
                    if ((sample - actor.position).sqrMagnitude < 1.5f ||
                        !Footing(actor, sample, out var floor, .65f) ||
                        Mathf.Abs(floor.y - anchor.y) > .35f ||
                        !Footing(actor, Vector3.Lerp(actor.position, floor, .5f), out var midway, .65f) ||
                        Mathf.Abs(midway.y - anchor.y) > .35f) continue;
                    var candidate = new BotDirectorTarget
                    {
                        id = PointId(floor), position = floor, radius = .65f,
                        utility = routeUtility
                    };
                    if (!TestTactic("visited", actor, candidate)) results.Add(candidate);
                }
            }

            void SafeSupports(BotDirectorActor actor,List<BotDirectorTarget> results,bool patrol)
            {
                BotObjective current = default;
                bool finishingLanding = !patrol && owner.botDirector != null &&
                    owner.botDirector.TryGet(actor.id, out current, out _) &&
                    current.id.StartsWith("high-ground/", StringComparison.Ordinal);
                if (finishingLanding)
                {
                    float remaining = (current.position - actor.position).sqrMagnitude;
                    finishingLanding = remaining > current.radius * current.radius && remaining <= 2.25f * 2.25f;
                }
                owner.RefreshSupportGoals();ranked.Clear();
                foreach(var point in owner.supportCandidates)
                {
                    var delta=point-actor.position;
                    if(delta.y>12||delta.y< -6||delta.sqrMagnitude>40*40)continue;
                    float water = patrol ? 0 : (Services.World?.WaterHeight(point) ?? 0);
                    var item=new BotDirectorTarget{id=PointId(point),position=point,radius=patrol?.8f:.65f,
                        utility=patrol?-.025f*delta.magnitude:ModeBotTactics.SupportUtility(actor.position,point,water)};
                    // Finish the last step onto a still-sampled dry ledge before choosing another summit.
                    if (finishingLanding && (point - current.position).sqrMagnitude < .01f &&
                        point.y > water + .25f) item.utility += 2;
                    if(patrol&&TestTactic("visited",actor,item))continue;
                    Rank(item,8);
                }
                if(ranked.Count==0&&Footing(actor,actor.position,out var local))Rank(new BotDirectorTarget{id=PointId(local),position=local,radius=.5f},8);
                results.AddRange(ranked);
            }
            void Escape(BotDirectorActor actor,List<BotDirectorTarget> results,bool mystery)
            {
                threats.Clear();
                if(mystery)
                {
                    if(!owner.MysteryActive||owner.mystery.Role(actor.id)!=MysteryRole.Innocent)return;
                    if(owner.witnessedMurderers.TryGetValue(actor.id,out var known))foreach(var id in known)
                    {
                        var enemy=Sim.Find(id);var self=Sim.Find(actor.id);
                        if(enemy!=null&&enemy.frame.alive&&owner.ObserveOpponent(self.frame,enemy.frame,out var point)&&(point-actor.position).sqrMagnitude<144)threats.Add(point);
                    }
                }
                else{Known(actor);foreach(var h in knownHostiles)if((h.position-actor.position).sqrMagnitude<225)threats.Add(h.position);}
                if(threats.Count==0)return;
                if(escapes.TryGetValue(actor.id,out var prior)&&Time.time<prior.until&&Vector3.Distance(actor.position,prior.target.position)>1&&ModeBotTactics.EscapeUtility(actor.position,prior.target.position,threats)>.05f&&Footing(actor,prior.target.position,out _))
                {results.Add(prior.target);return;}
                ranked.Clear();
                for(int i=0;i<16;i++)
                {
                    float angle=i*Mathf.PI*.25f;var offset=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*(i<8?4:7);
                    if(!Footing(actor,actor.position+offset,out var point))continue;
                    float drop=actor.position.y-point.y;if(drop>(owner.Rules.fallDamage?owner.Rules.fallDamageStart*.8f:10))continue;
                    float score=ModeBotTactics.EscapeUtility(actor.position,point,threats);
                    if(score<=.05f)continue;
                    Rank(new BotDirectorTarget{id=PointId(point),position=point,utility=score,radius=.4f},4);
                }
                if(ranked.Count>0){escapes[actor.id]=(ranked[0],Time.time+4);results.Add(ranked[0]);}
            }
            void Rank(BotDirectorTarget item,int limit)
                => Rank(ranked,item,limit);
            static void Rank(List<BotDirectorTarget> ranked,BotDirectorTarget item,int limit)
            {
                foreach(var existing in ranked)if(existing.id==item.id)return;
                int at=0;while(at<ranked.Count&&ranked[at].utility>=item.utility)at++;
                if(at>=limit)return;ranked.Insert(at,item);if(ranked.Count>limit)ranked.RemoveAt(limit);
            }
        }
    }
}
