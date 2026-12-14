using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        BotObjectiveDirector botDirector;
        BotObjectiveDirector enemyDirector;
        MatchBotFacts enemyFacts;
        readonly List<BotDirectorActor> enemyDirectorActors=new List<BotDirectorActor>();
        MatchBotFacts botFacts;
        GameModeKind directorMode;
        float nextBotDirector;
        bool botDefinitionFailed;
        readonly List<BotDirectorActor> directorActors = new List<BotDirectorActor>();
        public BotObjectiveDirector ObjectiveDirector => botDirector;
        public static List<string> ValidateBotDefinition(BotModeDefinition definition) => BotModeValidation.Validate(definition, new MatchBotFacts(null));

        BotObjectiveDirector DirectorFor(GameObject actor) =>
            actor && actor.TryGetComponent<IEnemyActor>(out var enemy) && enemy.IsEnemy ? enemyDirector : botDirector;

        public void Collect(GameObject bot, List<BotObjective> goals)
        {
            if (!Authority || !bot || goals == null || simulation == null || simulation.Phase != RoundPhase.Playing) return;
            RefreshBotDirector();
            var director = DirectorFor(bot);
            if (actorIds.TryGetValue(bot, out var id) && director != null && director.TryGet(id, out var objective, out _)) goals.Add(objective);
        }

        void ResetObjectiveDirector(string reason)
        {
            botDirector?.Reset(Time.time, reason);
            enemyDirector?.Reset(Time.time,reason);enemyDirector=null;enemyFacts=null;
            botDirector = null; botFacts = null; nextBotDirector = 0; botDefinitionFailed = false;
        }

        void RefreshBotDirector()
        {
            if(!Authority||simulation==null||simulation.Phase!=RoundPhase.Playing)return;
            if (botDirector != null && directorMode != Rules.mode) ResetObjectiveDirector("Mode changed");
            if (botDefinitionFailed) return;
            try
            {
                if (botDirector == null)
                {
                    directorMode = Rules.mode; botFacts = new MatchBotFacts(this);
                    var asset = Resources.Load<TextAsset>("BotModes/" + directorMode);
                    if (!asset) throw new InvalidOperationException("Missing bot definition for " + directorMode + ". Create a validated BotModes TextAsset; no legacy fallback is applied.");
                    botDirector = new BotObjectiveDirector(BotModeDefinition.FromJson(asset.text), botFacts);
                }
                if (Time.time < nextBotDirector) return;
                nextBotDirector = Time.time + .5f; directorActors.Clear();
                foreach (var p in simulation.Participants)
                {
                    var f = p.frame;
                    if (!p.present || !f.bot || !f.alive || f.dying || f.role == "hand" || f.role == "spectator" || f.role == "downed") continue;
                    var actor = FindActor(f.id); if (actor == null) continue;
                    directorActors.Add(new BotDirectorActor { id = f.id, team = f.team, body = actor.gameObject, position = f.position });
                }
                directorActors.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
                botFacts.BeginSample(); botDirector.Tick(Time.time, directorActors);
                RefreshPvpBotSlots();
                if(enemyDirector==null)
                {
                    var infection=Resources.Load<TextAsset>("BotModes/Infection");if(!infection)throw new InvalidOperationException("Missing infected behavior for enemies");
                    enemyFacts=new MatchBotFacts(this);enemyDirector=new BotObjectiveDirector(BotModeDefinition.FromJson(infection.text),enemyFacts);
                }
                enemyDirectorActors.Clear();
                foreach(var p in simulation.Enemies)
                {
                    var actor=FindActor(p.frame.id);if(actor==null||!p.frame.alive||p.frame.dying)continue;
                    enemyDirectorActors.Add(new BotDirectorActor{id=p.frame.id,team=-2,body=actor.gameObject,position=actor.transform.position});
                }
                enemyFacts.BeginSample();enemyDirector.Tick(Time.time,enemyDirectorActors);
            }
            catch (Exception e)
            {
                botDirector?.Reset(Time.time, "Definition or facts failure"); botDirector = null; botDefinitionFailed = true;
                Debug.LogError("Bot objective contract failed: " + e.Message, this);
            }
        }

        public bool TryGetPolicy(GameObject actor, string objectiveId, out BotExecutionPolicy policy)
        {
            policy = default;
            var director = DirectorFor(actor);
            return Authority && actor && actorIds.TryGetValue(actor, out var id) && director != null &&
                director.TryGet(id, out var objective, out policy) && objective.id == objectiveId;
        }
        public void Report(GameObject actor, BotExecutionFeedback feedback)
        {
            var director = DirectorFor(actor);
            if (Authority && actor && actorIds.TryGetValue(actor, out var id)) director?.Report(id, feedback);
        }

        // This adapter translates authoritative mode state into the director's small vocabulary.
        // Queries may reveal only information allowed by the mode's public/observed rules.
        sealed partial class MatchBotFacts : IBotModeFacts
        {
            readonly MatchModeRuntime owner;
            MysteryPublicFrame publicMystery;
            readonly List<BotObjective> legacy = new List<BotObjective>();
            readonly Dictionary<string, List<BotObjective>> hazards = new Dictionary<string, List<BotObjective>>();
            readonly List<List<BotObjective>> refugeLists = new();
            readonly Dictionary<string, List<BotObjective>> mysteries = new Dictionary<string, List<BotObjective>>();
            readonly Dictionary<string, List<BotObjective>> hostileCache = new Dictionary<string, List<BotObjective>>();
            readonly List<List<BotObjective>> hostileLists = new List<List<BotObjective>>();
            readonly List<ModeSimulation.Participant> combatants = new List<ModeSimulation.Participant>();
            readonly List<ModeSimulation.Participant> infectedCombatants = new List<ModeSimulation.Participant>();
            readonly List<ModeSimulation.Participant> survivorCombatants = new List<ModeSimulation.Participant>();
            readonly HashSet<(string observer, string target)> visibleHostiles = new HashSet<(string, string)>();
            int livingSurvivors;
            readonly Dictionary<string, bool> enemyCache = new Dictionary<string, bool>();
            static readonly HashSet<string> queries = new HashSet<string>(StringComparer.Ordinal)
            { "pickups", "ready-ranged-pickups", "hazard-refuge", "hill", "unowned-blocks", "high-ground", "midfield", "outer-crossings", "infection-search", "hostiles", "home", "enemy-bases", "enemy-flags", "own-dropped-flag", "return-enemy-flag", "return-own-flag", "friendly-carriers", "hostile-carriers", "stolen-flag-search", "mystery-travel", "mystery-guard", "mystery-attack", "mystery-evade", "mystery-revive", "mystery-bodies", "mystery-badge", "lantern", "lantern-carrier", "lantern-escape" };
            static readonly HashSet<string> conditions = new HashSet<string>(StringComparer.Ordinal)
            { "pickup-collected", "carrying", "infected", "own-flag-missing", "has-hostile", "carrying-enemy", "carrying-own", "scored", "own-flag-home", "block-owned", "target-dead", "carrying-lantern" };
            public MatchBotFacts(MatchModeRuntime owner) { this.owner = owner; }
            public void BeginSample()
            {
                hazards.Clear(); mysteries.Clear(); hostileCache.Clear(); enemyCache.Clear(); visibleHostiles.Clear();
                escortThreats.Clear();
                observedVips.Clear();
                activeCarriers.Clear();
                if (owner.Rules.mode == GameModeKind.CaptureFlag)
                    foreach (var flag in Sim.Flags)
                    {
                        var carrier = Sim.Find(flag.carrier);
                        if (carrier != null && carrier.present && carrier.frame.alive && !carrier.frame.dying)
                            activeCarriers.Add(carrier.frame);
                    }
                if (owner.Rules.mode == GameModeKind.Vip)
                    for (int team = 0; team < owner.Rules.teamCount; team++)
                    {
                        var vip = Sim.VipForTeam(team);
                        if (vip != null && vip.alive && !vip.dying) activeCarriers.Add(vip);
                    }
                combatants.Clear(); infectedCombatants.Clear(); survivorCombatants.Clear(); livingSurvivors = 0;
                foreach (var p in Sim.CombatParticipants)
                {
                    var frame = p.frame;
                    if (!p.present || !frame.alive || frame.dying || frame.role is "hand" or "spectator" or "downed") continue;
                    combatants.Add(p);
                    if (frame.role == "infected") infectedCombatants.Add(p);
                    else survivorCombatants.Add(p);
                    if (frame.role == "survivor") livingSurvivors++;
                }
                PruneTacticalMemory(); publicMystery=owner!=null&&owner.MysteryActive?owner.mystery.Public():null;
            }
            public bool SupportsQuery(string name) => name != null && (queries.Contains(name)||Array.IndexOf(tacticQueries,name)>=0);
            public bool SupportsCondition(string name) => name != null && (conditions.Contains(name)||Array.IndexOf(tacticConditions,name)>=0);
            public bool SupportsInteraction(string name) => name=="collect-pickup";
            ModeSimulation Sim => owner.simulation;
            FlagFrame Own(int team) { foreach (var f in Sim.Flags) if (f.team == team) return f; return null; }
            public bool Test(string name, BotDirectorActor actor, BotDirectorTarget target)
            {
                var self = Sim.Find(actor.id); if (self == null) return false;
                switch (name)
                {
                    case "pickup-collected": return int.TryParse(target.id,out int pickup)&&owner.botPickupReceipts.ContainsKey((actor.id,pickup));
                    case "carrying": return Sim.CarriesFlag(actor.id)||Sim.CarriesLantern(actor.id);
                    case "carrying-lantern": return Sim.CarriesLantern(actor.id);
                    case "infected": return self.frame.role == "infected";
                    case "own-flag-missing": return Own(actor.team)?.atHome == false;
                    case "own-flag-home": return Own(actor.team)?.atHome == true;
                    case "carrying-enemy": foreach (var f in Sim.Flags) if (f.carrier == actor.id && f.team != actor.team) return true; return false;
                    case "carrying-own": foreach (var f in Sim.Flags) if (f.carrier == actor.id && f.team == actor.team) return true; return false;
                    case "scored": return Sim.CapturesBy(actor.id) > target.value;
                    case "has-hostile": legacy.Clear(); Hostiles(actor, legacy); return legacy.Count > 0;
                    case "target-dead": var p = Sim.Find(TargetPerson(target.id)); return p != null && p.present && (!p.frame.alive || p.frame.dying);
                    case "block-owned": return actor.team>=0&&int.TryParse(target.id,out int block)&&Sim.OwnerOf(block)==actor.team;
                    default: return TestTactic(name,actor,target);
                }
            }
            public void Query(string name, BotDirectorActor actor, List<BotDirectorTarget> results)
            {
                var self = Sim.Find(actor.id); if (self == null) return;
                if (LanternQuery(name, actor, results)) return;
                switch (name)
                {
                    case "pickups": PickupQuery(actor,results);return;
                    case "ready-ranged-pickups": PickupQuery(actor,results,waitingForReload:true);return;
                    case "hazard-refuge":
                        if (!owner.HasTacticalHazards()) return;
                        if (!hazards.TryGetValue(actor.id, out var refuge))
                        {
                            int slot=hazards.Count;
                            if(slot==refugeLists.Count)refugeLists.Add(new List<BotObjective>(3));
                            refuge=refugeLists[slot];
                            refuge.Clear();
                            owner.CollectHazardTactics(owner.FindActor(actor.id),refuge);
                            hazards.Add(actor.id,refuge);
                        }
                        AddLegacy(refuge, results); return;
                    case "hill": Add(results, "hill", Sim.Hill, null, 0, owner.Rules.hillRadius); return;
                    case "home":
                        var baseFlag = Own(actor.team);
                        if (baseFlag != null) Add(results, baseFlag.team.ToString(), baseFlag.home);
                        return;
                    case "return-enemy-flag": case "return-own-flag":
                        var returnFlag = Own(actor.team);
                        if (returnFlag == null) return;
                        foreach (var f in Sim.Flags)
                            if (f.carrier == actor.id && (name == "return-own-flag") == (f.team == actor.team))
                            {
                                Add(results, f.team.ToString(), returnFlag.home, null, Sim.CapturesBy(actor.id));
                            }
                        return;
                    case "enemy-bases": foreach (var f in Sim.Flags) if (f.team != actor.team) Add(results, f.team.ToString(), f.home); return;
                    case "enemy-flags": case "own-dropped-flag":
                        foreach (var f in Sim.Flags)
                            if (f.carrier == null && (name == "enemy-flags" ? f.team != actor.team : f.team == actor.team && !f.atHome)) Add(results, f.team.ToString(), f.position);
                        return;
                    case "friendly-carriers": case "hostile-carriers":
                        foreach (var f in Sim.Flags)
                        {
                            if (f.carrier == null || f.carrier == actor.id) continue;
                            var p = Sim.Find(f.carrier); if (p == null || !p.frame.alive || p.frame.dying) continue;
                            bool friendly = p.frame.team == actor.team;
                            if ((name == "friendly-carriers") != friendly) continue;
                            Vector3 point = p.frame.position;
                            bool visible = friendly;
                            if (!friendly && !owner.ObserveOpponent(self.frame, p.frame, out point, out visible)) continue;
                            // Memory supplies a position, never a live enemy transform.
                            var body = visible ? owner.FindActor(p.frame.id)?.gameObject : null;
                            Add(results, p.frame.id, point, body);
                        }
                        return;
                    case "stolen-flag-search":
                        var home = Own(actor.team);
                        if (home == null || home.atHome || home.carrier == null) return;
                        var thief = Sim.Find(home.carrier);
                        if (thief == null || thief.frame.team == actor.team || owner.ObserveOpponent(self.frame, thief.frame, out _)) return;
                        if(owner.botSightings.TryGetValue((actor.id,thief.frame.id),out var last)&&Time.time-last.seen<30)
                        {Add(results,"last-seen:"+thief.frame.id,last.position);var item=results[results.Count-1];item.utility=.5f;results[results.Count-1]=item;}
                        foreach (var f in Sim.Flags) if (f.team != actor.team) Add(results, f.team.ToString(), f.home);
                        owner.RefreshSupportGoals();
                        if(Services.World!=null){owner.midfieldSupports.Select(actor.position, Services.World.Center, owner.supportCandidates, owner.searchStages);for(int i=0;i<Mathf.Min(4,owner.searchStages.Count);i++)Add(results,PointId(owner.searchStages[i]),owner.searchStages[i]);}
                        return;
                    case "hostiles": if(!owner.RulesFor(actor.body).punchEnabled)return; legacy.Clear(); Hostiles(actor, legacy); AddLegacy(legacy, results); return;
                    case "high-ground": SafeSupports(actor,results,false); return;
                    case "midfield": case "outer-crossings": case "infection-search":
                        owner.RefreshSupportGoals();
                        if (Services.World == null) return;
                        if (name == "midfield") owner.midfieldSupports.Select(actor.position, Services.World.Center, owner.supportCandidates, owner.searchStages);
                        else if(name=="outer-crossings")
                        {
                            var rules=owner.RulesFor(actor.body);
                            ModeSearchGeometry.OuterCrossings(actor.position,Services.World.Center,owner.supportCandidates,
                                rules.fallDamage?Mathf.Max(1,rules.fallDamageStart*.9f):36,owner.searchStages);
                        }
                        else ModeSearchGeometry.Select(actor.position, owner.supportCandidates, false, owner.searchStages);
                        for (int i = 0; i < owner.searchStages.Count; i++)
                        {
                            Vector3 point = owner.searchStages[i];
                            if (name != "infection-search") { Add(results, PointId(point), point); continue; }

                            // Minor motion/settling within the same search area should preserve the lease and cooldown.
                            var cell = new Vector3(Mathf.Round(point.x*.8f), Mathf.Round(point.y*.8f), Mathf.Round(point.z*.8f));
                            string id = PointId(cell*1.25f);
                            bool duplicate = false;
                            foreach (var prior in results) if (prior.id==id) { duplicate = true; break; }
                            if (duplicate) continue;
                            var delta = point-actor.position;
                            results.Add(new BotDirectorTarget { id=id, position=point,
                                utility=ModeSearchGeometry.AscentUtility(delta.y,Vector3.ProjectOnPlane(delta,Vector3.up).magnitude) });
                        }
                        if(results.Count==0)SafeSupports(actor,results,true); return;
                    case "unowned-blocks":
                        foreach (var pair in owner.blockIds)
                        {
                            if (!pair.Key || Sim.OwnerOf(pair.Value) == actor.team) continue;
                            var collider = pair.Key.GetComponent<Collider>(); if (!collider) continue;
                            if(!BlockPoint(actor,collider,out var point))continue;
                            Add(results, pair.Value.ToString(), point, pair.Key.gameObject,0,.25f);
                            var target=results[results.Count-1];target.utility=Sim.ProgressOf(pair.Value)*.7f+(self.frame.standingBlock==pair.Value?.8f:0);results[results.Count-1]=target;
                            if (results.Count >= 24) break;
                        }
                        return;
                    default:
                        if(Array.IndexOf(tacticQueries,name)>=0){QueryTactic(name,actor,results);return;}
                        if(!name.StartsWith("mystery-",StringComparison.Ordinal)){QueryTactic(name,actor,results);return;}
                        if(name=="mystery-travel"){SafeSupports(actor,results,true);return;}
                        if (!mysteries.TryGetValue(actor.id, out var goals)) { goals = new List<BotObjective>(); owner.CollectMystery(actor.id, goals,publicMystery); mysteries[actor.id] = goals; }
                        var kind = name == "mystery-attack" ? BotObjectiveKind.Attack : name == "mystery-evade" ? BotObjectiveKind.Evade : BotObjectiveKind.Guard;
                        string prefix=name=="mystery-revive"?"revive:":name=="mystery-bodies"?"investigate:":name=="mystery-badge"?"badge:":"";
                        foreach (var g in goals) if (g.kind == kind && g.id.StartsWith(prefix,StringComparison.Ordinal) && results.Count < 24)
                        {Add(results,g.id,g.position,g.subject,0,g.radius);var item=results[results.Count-1];item.utility=g.priority-1;results[results.Count-1]=item;}
                        return;
                }
            }
            bool IsEnemy(string id)
            {
                if (enemyCache.TryGetValue(id, out bool enemy)) return enemy;
                var source = owner.FindActor(id)?.gameObject;
                enemy = source && source.TryGetComponent<IEnemyActor>(out var actor) && actor.IsEnemy;
                enemyCache.Add(id, enemy);
                return enemy;
            }

            void Hostiles(BotDirectorActor actor, List<BotObjective> results)
            {
                if(hostileCache.TryGetValue(actor.id,out var cached)){results.AddRange(cached);return;}
                var self = Sim.Find(actor.id); if (self == null) return;
                bool infection = owner.Rules.mode == GameModeKind.Infection;
                bool demo = owner.Rules.mode == GameModeKind.Demo;
                bool predator = IsEnemy(actor.id);
                bool infected = self.frame.role == "infected";
                bool publicBlip = infection && (!infected || livingSurvivors <= 2);
                bool evadePredators = demo && !predator && !owner.RulesFor(actor.body).punchEnabled;
                bool teamMode = ModeSimulation.TeamMode(owner.Rules);
                bool playerCompetition = teamMode || infection || owner.Rules.mode is GameModeKind.KingOfHill or GameModeKind.Ninja;
                var opponents = infection || predator ? (infected ? survivorCombatants : infectedCombatants) :
                    evadePredators ? infectedCombatants : combatants;
                protectedCarriers.Clear();
                foreach (var carrier in activeCarriers)
                    if (carrier.id != actor.id && carrier.team == actor.team &&
                        (carrier.position - actor.position).sqrMagnitude < 64)
                        protectedCarriers.Add(carrier);
                List<BotDirectorTarget> defendersTargets = null;
                if (protectedCarriers.Count > 0)
                {
                    int slot = escortThreats.Count;
                    if (slot == escortLists.Count) escortLists.Add(new List<BotDirectorTarget>(9));
                    defendersTargets = escortLists[slot];
                    defendersTargets.Clear();
                    escortThreats.Add(actor.id, defendersTargets);
                }
                foreach (var p in opponents)
                {
                    if (p == self) continue;
                    if (demo && !predator)
                    {
                        bool close = (p.frame.position - actor.position).sqrMagnitude <= 18 * 18;
                        if ((evadePredators || !close) &&
                            !IsEnemy(p.frame.id)) continue;
                    }
                    var relationship = owner.PublicRelationship(owner.Rules, teamMode, self.frame, p.frame);
                    if (relationship is BotRelationship.Friendly or BotRelationship.Neutral) continue;

                    // Spawned enemies in other modes receive only normal perception and memory.
                    Vector3 point = p.frame.position;
                    bool visible;
                    if (publicBlip) visible = owner.VisibleToActor(self.frame, p.frame);
                    else if (!owner.ObserveOpponent(self.frame, p.frame, out point, out visible)) continue;
                    if (visible && (point - actor.position).sqrMagnitude <= 2.2f * 2.2f)
                        visibleHostiles.Add((actor.id, p.frame.id));
                    var body = publicBlip || visible ? owner.FindActor(p.frame.id)?.gameObject : null;
                    float utility=ModeBotTactics.CombatUtility(Vector3.Distance(actor.position,point),visible,p.frame.health,visible&&Sim.CarriesFlag(p.frame.id));
                    if (!predator && visible)
                        utility += ModeBotTactics.OpponentRoleBonus(playerCompetition, IsEnemy(p.frame.id), visible);
                    var candidate=new BotObjective { id = p.frame.id, position = point, subject = body, priority=utility };
                    if (owner.Rules.mode == GameModeKind.Vip && p.frame.isVip &&
                        (!observedVips.TryGetValue(actor.id, out var priorVip) ||
                         (body != null && priorVip.subject == null) ||
                         ((body != null) == (priorVip.subject != null) && utility > priorVip.utility)))
                        observedVips[actor.id] = new BotDirectorTarget { id = candidate.id, position = point,
                            subject = body, utility = utility };
                    if (defendersTargets != null && visible && body)
                    {
                        float urgency = -1;
                        foreach (var carrier in protectedCarriers)
                            urgency = Mathf.Max(urgency, ModeBotTactics.EscortThreatUrgency(actor.position,
                                carrier.position, carrier.health, point));
                        if (urgency >= 0)
                            Rank(defendersTargets, new BotDirectorTarget { id = candidate.id, position = point,
                                subject = body, utility = utility + urgency * 2 }, 8);
                    }
                    int at=0;while(at<results.Count&&(results[at].priority>utility||results[at].priority==utility&&string.CompareOrdinal(results[at].id,candidate.id)<0))at++;
                    if(at<24){results.Insert(at,candidate);if(results.Count>24)results.RemoveAt(24);}
                }
                int index = hostileCache.Count;
                if (index == hostileLists.Count) hostileLists.Add(new List<BotObjective>(24));
                var cachedResults = hostileLists[index];
                cachedResults.Clear();
                cachedResults.AddRange(results);
                hostileCache.Add(actor.id, cachedResults);
            }
            readonly Dictionary<Vector3Int,string> pointIds=new Dictionary<Vector3Int,string>();
            string PointId(Vector3 p)
            {
                var key=new Vector3Int(Mathf.RoundToInt(p.x*10),Mathf.RoundToInt(p.y*10),Mathf.RoundToInt(p.z*10));
                if(pointIds.TryGetValue(key,out var id))return id;
                if(pointIds.Count>=4096)pointIds.Clear();
                return pointIds[key]=key.x+":"+key.y+":"+key.z;
            }
            static void Add(List<BotDirectorTarget> results, string id, Vector3 position, GameObject body = null, float value = 0, float radius = 0)
            { results.Add(new BotDirectorTarget { id = id, position = position, subject = body, value = value, radius = radius }); }
            static void AddLegacy(List<BotObjective> goals, List<BotDirectorTarget> results)
            { foreach (var g in goals) { if(results.Count>=32)break; Add(results, g.id, g.position, g.subject,0,g.radius);var item=results[results.Count-1];item.utility=Mathf.Clamp(g.priority,-5,5);results[results.Count-1]=item; } }
        }
        bool VisibleToActor(MatchPlayerFrame observer, MatchPlayerFrame target)
        {
            var delta = target.position - observer.position;
            return (delta.sqrMagnitude < 16 || Vector3.Dot(observer.viewRotation * Vector3.forward, delta.normalized) > -.15f) && VisibleTo(observer.position, target.position);
        }
    }
}
