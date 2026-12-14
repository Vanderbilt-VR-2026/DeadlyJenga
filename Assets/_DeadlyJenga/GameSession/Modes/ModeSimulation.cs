using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public enum EliminationOutcome { None, Respawn, FlyingHand, Infected, Spectator, Revive }

    // The host supplies observations. This model owns scores, teams, flags and round decisions.
    public sealed partial class ModeSimulation
    {
        public sealed class Participant
        {
            public readonly MatchPlayerFrame frame = new MatchPlayerFrame();
            public bool present = true, grounded;
            public bool deferredParticipation;
            public float heightIntegral, observedSeconds, nextPunch, powerUntil;
            public string previousRole, noun;
        }
        readonly Dictionary<string, Participant> players = new Dictionary<string, Participant>(StringComparer.Ordinal);
        readonly Dictionary<string,Participant> enemies=new Dictionary<string,Participant>(StringComparer.Ordinal);
        public IEnumerable<Participant> Enemies=>enemies.Values;
        public IEnumerable<Participant> CombatParticipants
        {get{foreach(var p in players.Values)yield return p;foreach(var p in enemies.Values)yield return p;}}
        public Participant RegisterEnemy(string id,Color color)
        {
            if(string.IsNullOrEmpty(id))return null;
            if(enemies.TryGetValue(id,out var old))return old;
            if(enemies.Count>=32)return null;
            var p=new Participant();p.frame.id=id;p.frame.name="Panther";p.frame.bot=p.frame.alive=true;p.frame.team=-2;p.frame.role="infected";p.frame.color=color;enemies[id]=p;return p;
        }
        readonly List<MatchTeamFrame> teams = new List<MatchTeamFrame>();
        readonly ModeNames names;
        readonly System.Random random;
        int sequence;
        int eliminationSequence;
        string eliminationEpoch;
        readonly Queue<EliminationFrame> eliminations = new Queue<EliminationFrame>(EliminationFrame.Capacity);
        bool restoring;
        float phaseTime;
        public ModeRules Rules { get; private set; }
        public RoundPhase Phase { get; private set; }
        public float Elapsed { get; private set; }
        public string Winner { get; private set; } = "";
        public int WinnerTeam { get; private set; } = -1;
        public Vector3 Hill { get; set; }
        public IEnumerable<Participant> Participants => players.Values;
        public event Action<string, EliminationOutcome> Eliminated;
        public event Action<RoundPhase> PhaseChanged;
        public event Action<int, int> OwnershipChanged;
        public event Action<string> PowerFinished;

        public ModeSimulation(ModeRules rules, int seed = 7281) { names = new ModeNames(seed); random=new System.Random(seed^471); Configure(rules); }
        // Demo is teamless unless the developer sets Teams to 2 or more.
        public static bool TeamMode(ModeRules rules) => rules!=null&&(TeamMode(rules.mode)||rules.mode==GameModeKind.Demo&&rules.teamCount>=2);
        public static bool TeamMode(GameModeKind mode) => mode == GameModeKind.BlockControl || mode == GameModeKind.CaptureFlag || mode == GameModeKind.TeamTickets || mode == GameModeKind.Vip;
        public static ModeRules Defaults(GameModeKind mode)
        {
            var r = new ModeRules { mode = mode, automaticDisasters = mode == GameModeKind.Survival };
            if (mode == GameModeKind.Demo) { r.roundSeconds=0; r.metric=ScoreMetric.AliveStatus; r.teamCount=1; }
            if (mode == GameModeKind.Survival) { r.healthEnabled=true; r.disasterMinInterval=r.disasterMaxInterval=r.disasterLateInterval=20; }
            if (mode == GameModeKind.KingOfHill) { r.island=IslandRule.Walkable; r.spawn=SpawnRule.Rim; r.punchEnabled=true; r.healthEnabled=true; r.metric=ScoreMetric.HillTime; r.hillInterval=30; }
            if (mode == GameModeKind.BlockControl) { r.spawn=SpawnRule.TeamPoles; r.island=IslandRule.Walkable; r.punchEnabled=true; r.healthEnabled=true; r.metric=ScoreMetric.TeamPoints; }
            if (mode == GameModeKind.CaptureFlag) { r.spawn=SpawnRule.TeamPoles; r.island=IslandRule.Walkable; r.punchEnabled=true; r.healthEnabled=true; r.punchDistance=1.8f; r.metric=ScoreMetric.FlagCaptures; r.roundSeconds=600; r.flagWinByTwo=false; }
            if (mode == GameModeKind.TeamTickets) { r.spawn=SpawnRule.TeamPoles; r.island=IslandRule.Sink; r.punchEnabled=true; r.healthEnabled=true; r.metric=ScoreMetric.Eliminations; r.roundSeconds=600; r.tickets=30; }
            if (mode == GameModeKind.Infection) { r.healthEnabled=true; r.punchEnabled=true; r.starterInfected=true; r.roundSeconds=300; r.metric=ScoreMetric.SurvivalTime; }
            if (mode == GameModeKind.MurderMystery) { r.healthEnabled=true; r.punchEnabled=true; r.punchDamage=8; r.punchDistance=.7f; r.roundSeconds=480; r.island=IslandRule.Walkable; r.spawn=SpawnRule.Rim; r.metric=ScoreMetric.AliveStatus; }
            if (mode == GameModeKind.Ninja) { r.island=IslandRule.Walkable; r.spawn=SpawnRule.Rim; r.punchEnabled=true; r.healthEnabled=true; r.punchDamage=22; r.punchDistance=2.2f; r.punchCooldown=.6f; r.metric=ScoreMetric.LanternPoints; r.roundSeconds=180; r.environmentSkin="ninja"; }
            if (mode == GameModeKind.Vip) { r.spawn=SpawnRule.TeamPoles; r.island=IslandRule.Walkable; r.punchEnabled=true; r.healthEnabled=true; r.deathEnabled=true; r.metric=ScoreMetric.TeamPoints; r.roundSeconds=240; }
            r.defaultDagger=mode==GameModeKind.Ninja||mode==GameModeKind.KingOfHill||mode==GameModeKind.BlockControl||mode==GameModeKind.CaptureFlag||mode==GameModeKind.TeamTickets;
            return r;
        }
        public void Configure(ModeRules input)
        {
            Rules = input?.Copy() ?? Defaults(GameModeKind.Demo);
            if(Rules.mode==GameModeKind.Survival)Rules.healthEnabled=true;
            Rules.teamCount = Mathf.Clamp(Rules.teamCount,Rules.mode==GameModeKind.Demo?1:2,8);
            Rules.claimSeconds = Mathf.Clamp(Rules.claimSeconds,.1f,120);
            Rules.reclaimSeconds = Mathf.Clamp(Rules.reclaimSeconds,.1f,120);
            Rules.claimDecaySeconds = Mathf.Max(0,Rules.claimDecaySeconds);
            Rules.hillInterval = Mathf.Max(1,Rules.hillInterval);
            Rules.hillRadius = Mathf.Max(.5f,Rules.hillRadius);
            Rules.flagTarget = Mathf.Clamp(Rules.flagTarget,1,100);
            Rules.lanternTarget=Mathf.Clamp(Rules.lanternTarget,1,600);
            Rules.lanternHoldSeconds=Mathf.Clamp(Rules.lanternHoldSeconds,1,120);
            Rules.lanternIdleSeconds=Mathf.Clamp(Rules.lanternIdleSeconds,3,180);
            Rules.gongInterval=Mathf.Clamp(Rules.gongInterval,5,300);
            Rules.gongSeconds=Mathf.Clamp(Rules.gongSeconds,1,60);
            Rules.tickets = Mathf.Max(0,Rules.tickets);
            Rules.punchCooldown = Mathf.Max(.25f,Rules.punchCooldown);
            Rules.punchDistance = Mathf.Clamp(Rules.punchDistance,0,20);
            Rules.punchDamage = Mathf.Clamp(Rules.punchDamage,0,100);
            Rules.roundSeconds = Rules.roundSeconds<=0?0:Mathf.Max(10,Rules.roundSeconds);
            if (Rules.mode == GameModeKind.Vip)
            {
                Rules.teamCount = Rules.teamCount == 4 ? 4 : 2;
                Rules.healthEnabled = Rules.deathEnabled = true;
                Rules.metric = ScoreMetric.TeamPoints;
            }
            ClearVipDesignations();
            teams.Clear();
            if (TeamMode(Rules)) for (int t = 0; t < Rules.teamCount; t++)
                teams.Add(new MatchTeamFrame { id=t,name=ModeNames.ColorNames[t],color=ModeNames.Colors[t],tickets=Rules.tickets });
            foreach(var p in players.Values){p.frame.team=-1;p.frame.color=SurvivorColor(p);}
            foreach (var p in players.Values) { AssignTeam(p); Rename(p); }
            claims.Clear(); flags.Clear(); Winner=""; WinnerTeam=-1; ResetLantern();
            ClearEliminations();
            ChangePhase(Rules.mode == GameModeKind.Demo ? RoundPhase.Playing : RoundPhase.Waiting);
        }
        public Participant Find(string id) => id!=null&&(players.TryGetValue(id,out var p)||enemies.TryGetValue(id,out p))?p:null;
        public bool Tune(ModeRules input)
        {
            if(input==null)return false;
            bool structural=input.mode!=Rules.mode||input.teamCount!=Rules.teamCount||input.sameHumanTeam!=Rules.sameHumanTeam;
            if(structural){Configure(input);return true;}
            int previousTickets=Rules.tickets;
            Rules=new ModeSimulation(input).Rules;
            if(Rules.tickets!=previousTickets)foreach(var team in teams)team.tickets=Mathf.Max(0,team.tickets+Rules.tickets-previousTickets);
            if(Rules.mode==GameModeKind.CaptureFlag)CheckFlagWin();
            return false;
        }
        public Participant Register(string id, Color color, bool bot, bool local)
        {
            bool deferred = players.TryGetValue(id ?? "", out var existing) && existing.deferredParticipation;
            return Register(id, color, bot, local, deferred);
        }
        internal Participant Register(string id, Color color, bool bot, bool local,bool deferParticipation)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 128) return null;
            if (players.TryGetValue(id,out var old)) { old.present=true; old.frame.local=local; SetDeferredParticipation(id,deferParticipation); return old; }
            if (players.Count >= 256) return null;
            var p=new Participant(); p.frame.id=id; p.frame.survivorColor=color;p.frame.color=SurvivorColor(p);
            p.frame.alive=!deferParticipation; p.frame.bot=bot; p.frame.local=local;p.deferredParticipation=deferParticipation;
            if(deferParticipation)p.frame.role="spectator";else AssignTeam(p);
            p.frame.name=names.Next(p.frame.color);p.noun=ModeNames.NounOf(p.frame.name); players.Add(id,p);
            if(deferParticipation)return p;
            if(Phase==RoundPhase.Playing&&Elapsed>1&&Rules.mode==GameModeKind.Survival){p.frame.alive=false;p.frame.role="spectator";Eliminated?.Invoke(id,EliminationOutcome.Spectator);}
            if(Phase==RoundPhase.Playing&&Elapsed>1&&Rules.mode==GameModeKind.MurderMystery){p.frame.alive=false;p.frame.role="spectator";Eliminated?.Invoke(id,EliminationOutcome.Spectator);}
            if(Phase==RoundPhase.Playing&&Elapsed>1&&Rules.mode==GameModeKind.Infection)MakeInfected(p);
            SelectVipForNewParticipant(p);
            return p;
        }
        public void PreserveIdentity(string id,string noun)
        {
            var p=Find(id);if(p==null||string.IsNullOrEmpty(noun))return;
            p.noun=noun;Rename(p);
        }
        void Rename(Participant p)
        {
            if(string.IsNullOrEmpty(p.noun))p.noun=ModeNames.NounOf(p.frame.name??"");
            names.Release(p.frame.name);p.frame.name=names.Preserve(p.frame.color,p.noun);
        }
        internal void SetDeferredParticipation(string id, bool deferred)
        {
            var p = Find(id);
            if (p == null) return;
            bool changed = p.deferredParticipation != deferred;
            p.deferredParticipation = deferred;
            if (deferred)
            {
                if (changed) DropFlags(id);
                var frame = p.frame;
                int previousTeam = frame.team;
                frame.alive = false;
                frame.role = "spectator";
                frame.team = -1;
                frame.dying = false;
                frame.deathProgress = frame.deathRemaining = 0;
                frame.pendingOutcome = null;
                frame.sinking = false;
                frame.sinkProgress = 0;
                frame.handPowerRemaining = 0;
                frame.handReturnRole = null;
                p.powerUntil = 0;
                p.previousRole = null;
                if (changed) RelinquishVip(p, previousTeam);
            }
            else if (changed)
            {
                AssignTeam(p);
                Rename(p);
            }
        }
        void AssignTeam(Participant p)
        {
            p.frame.team=-1;
            if(p.deferredParticipation)return;
            if(TeamMode(Rules))
            {
                if(Rules.sameHumanTeam&&!p.frame.bot)p.frame.team=0;
                else
                {
                    int first=Rules.sameHumanTeam?1:0,min=int.MaxValue;var candidates=new List<int>();
                    for(int team=first;team<Rules.teamCount;team++)
                    {
                        int count=0;foreach(var other in players.Values)if(other!=p&&other.present&&!other.deferredParticipation&&other.frame.team==team)count++;
                        if(count<min){min=count;candidates.Clear();}if(count==min)candidates.Add(team);
                    }
                    p.frame.team=candidates[random.Next(candidates.Count)];
                }
            }
            if (p.frame.team>=0) p.frame.color=teams[p.frame.team].color;
        }
        Color SurvivorColor(Participant p)
        {
            var color=p.frame.survivorColor;
            if(Rules.mode==GameModeKind.MurderMystery&&(color.r>color.g*1.5f&&color.r>color.b*1.5f||color.b>color.g*1.5f&&color.b>color.r*1.5f))return ModeNames.Colors[2+Mathf.Abs(p.frame.id.GetHashCode()%Mathf.Max(1,ModeNames.Colors.Length-2))];
            return Rules.mode==GameModeKind.Infection&&color.g>color.r&&color.g>color.b?ModeNames.Colors[1]:color;
        }
        public void Observe(string id, Vector3 feet, Quaternion viewRotation, float height, float health, bool grounded, int standingBlock)
        {
            var p=Find(id); if(p==null)return;
            p.present=true; p.grounded=grounded; p.frame.position=feet; p.frame.viewRotation=viewRotation;
            p.frame.height=Finite(height)?height:0; p.frame.health=Mathf.Clamp01(health);
            p.frame.standingBlock=grounded?standingBlock:-1;
        }
        public void Remove(string id)
        {
            if(id!=null&&enemies.Remove(id))return;
            var p=Find(id); if(p==null)return;
            DropFlags(id); p.present=false; p.frame.alive=false; p.frame.role="disconnected";
            RelinquishVip(p, p.frame.team);
        }
        public void StartRound()
        {
            Winner=""; WinnerTeam=-1; Elapsed=0; claims.Clear();
            ClearEliminations();
            foreach(var team in teams){team.points=0;team.captures=0;team.ownedBlocks=0;team.tickets=Rules.tickets;}
            foreach(var p in players.Values)
            {
                var f=p.frame; f.alive=p.present&&!p.deferredParticipation; f.role=p.deferredParticipation?"spectator":"survivor"; f.survivalSeconds=f.averageHeight=f.metric=0;f.kills=f.deaths=f.captures=f.flagReturns=f.blocksClaimed=f.infections=f.bodyReports=f.revives=f.steals=0;f.hillSeconds=f.lanternPoints=0;f.dying=false;f.deathProgress=0;f.sinking=false;f.sinkProgress=0;f.spectating=null;f.pendingOutcome=null;f.deathRemaining=0;f.handPowerRemaining=0;f.handReturnRole=null;
                if(!TeamMode(Rules)){f.team=-1;f.color=SurvivorColor(p);}
                if (Rules.mode == GameModeKind.Vip) f.health = 1;
                p.heightIntegral=p.observedSeconds=0;p.powerUntil=0;p.nextPunch=0;
            }
            foreach(var flag in flags){flag.carrier=null;flag.position=flag.home;flag.atHome=true;}
            ResetLantern();
            if (Rules.mode == GameModeKind.Vip) BeginVipRound();
            ChangePhase(Rules.mode==GameModeKind.Demo?RoundPhase.Playing:RoundPhase.Countdown);
        }
        void ChangePhase(RoundPhase value) { Phase=value;phaseTime=0;if(!restoring)PhaseChanged?.Invoke(value); }
        public void Tick(float seconds)
        {
            if(!Finite(seconds)||seconds<=0)return;
            seconds=Mathf.Min(seconds,.5f);phaseTime+=seconds;
            if(Phase==RoundPhase.Countdown){if(phaseTime>=Mathf.Max(0,Rules.countdownSeconds)){ChangePhase(RoundPhase.Playing); SeedInfection();}return;}
            if(Phase==RoundPhase.Victory){if(phaseTime>=Mathf.Max(0,Rules.victorySeconds))ChangePhase(RoundPhase.Results);return;}
            if(Phase!=RoundPhase.Playing)return;
            float previousElapsed = Elapsed;
            Elapsed+=seconds;
            TickVipRotation(previousElapsed);
            foreach(var p in players.Values)
            {
                if(!p.present||p.deferredParticipation)continue;
                var f=p.frame;
                if(f.alive && !f.dying && f.role!="infected" && f.role!="hand") f.survivalSeconds+=seconds;
                if(f.alive&&!f.dying){p.heightIntegral+=Mathf.Max(0,f.height)*seconds;p.observedSeconds+=seconds;f.averageHeight=p.heightIntegral/Mathf.Max(.001f,p.observedSeconds);}
                if(p.powerUntil>0 && Elapsed>=p.powerUntil){f.role=p.previousRole??"survivor";p.powerUntil=0;PowerFinished?.Invoke(f.id);}
                if(Rules.mode==GameModeKind.KingOfHill && f.alive && !f.dying && f.role!="hand" && f.role!="spectator" && p.grounded && Vector3.Distance(f.position,Hill)<=Rules.hillRadius){f.hillSeconds+=seconds;f.metric=f.hillSeconds;}
            }
            if(Rules.mode==GameModeKind.BlockControl)TickClaims(seconds);
            if(Rules.mode==GameModeKind.CaptureFlag)TickFlags();
            if(Rules.mode==GameModeKind.Ninja)TickLantern(seconds);
            TickSpectators();
            if(Rules.mode!=GameModeKind.Demo)CheckWinner();
        }
        void SeedInfection()
        {
            if(Rules.mode!=GameModeKind.Infection||!Rules.starterInfected)return;
            var list=new List<Participant>();foreach(var p in players.Values)if(p.present&&!p.deferredParticipation&&p.frame.alive&&!p.frame.dying&&p.frame.role!="spectator")list.Add(p);
            if(list.Count>1)MakeInfected(list[(sequence+17)%list.Count]);
        }
        internal event Action<string, string, MatchSoundCue?> DeathRecorded;

        public EliminationOutcome Kill(string id, string killerId) => Kill(id, killerId, null);

        internal EliminationOutcome Kill(string id, string killerId, MatchSoundCue? cause)
        {
            var p=Find(id);if(p==null||!p.frame.alive||p.frame.dying||Phase!=RoundPhase.Playing)return EliminationOutcome.None;
            if(enemies.ContainsKey(id)){p.frame.alive=false;Eliminated?.Invoke(id,EliminationOutcome.Spectator);return EliminationOutcome.Spectator;}
            DropFlags(id);p.frame.deaths++;
            var killer=Find(killerId);if(killer!=null&&killer!=p){killer.frame.kills++;if(Rules.mode==GameModeKind.Infection&&killer.frame.role=="infected"&&p.frame.role!="infected")killer.frame.infections++;}
            if (Rules.mode != GameModeKind.MurderMystery)
            {
                if (eliminations.Count == EliminationFrame.Capacity) eliminations.Dequeue();
                eliminations.Enqueue(new EliminationFrame
                {
                    sequence = ++eliminationSequence, victim = id, killer = killer != null && killer != p ? killerId : ""
                });
            }
            DeathRecorded?.Invoke(id, killer != null && killer != p ? killerId : null, cause);
            bool vipEliminated = Rules.mode == GameModeKind.Vip && p.frame.isVip;
            EliminationOutcome outcome;
            if(Rules.mode==GameModeKind.Demo || Rules.mode==GameModeKind.Ninja || Rules.mode==GameModeKind.KingOfHill || Rules.mode==GameModeKind.BlockControl || Rules.mode==GameModeKind.CaptureFlag || (Rules.mode == GameModeKind.Vip && (!vipEliminated || RotatingVip)))outcome=EliminationOutcome.Respawn;
            else if(Rules.mode==GameModeKind.Infection){MakeInfected(p);return EliminationOutcome.Infected;}
            else if(Rules.mode==GameModeKind.TeamTickets && p.frame.team>=0 && teams[p.frame.team].tickets>0){teams[p.frame.team].tickets--;outcome=EliminationOutcome.Respawn;}
            else outcome=EliminationOutcome.Spectator;
            if(outcome!=EliminationOutcome.Respawn){p.frame.alive=false;p.frame.role="spectator";}
            Eliminated?.Invoke(id,outcome);
            if (vipEliminated)
            {
                p.frame.health = 0;
                ResolveVipElimination(p, killer);
            }
            return outcome;
        }
        void ClearEliminations()
        {
            eliminations.Clear();
            eliminationSequence = 0;
            eliminationEpoch = Guid.NewGuid().ToString("N");
        }

        void MakeInfected(Participant p)
        {
            p.frame.role="infected";p.frame.team=-2;p.frame.color=new Color(.15f,1,.12f);p.frame.alive=true;
            Eliminated?.Invoke(p.frame.id,EliminationOutcome.Infected);
        }
        public void HandPower(string id,float duration)
        {
            var p=Find(id);if(p==null||!p.frame.alive||p.frame.dying||Phase!=RoundPhase.Playing)return;
            if (p.frame.isVip) return;
            DropFlags(id);
            if(p.frame.role!="hand"||string.IsNullOrEmpty(p.previousRole))p.previousRole=p.frame.role;p.frame.role="hand";p.powerUntil=Elapsed+Mathf.Clamp(duration,1,120);
            Eliminated?.Invoke(id,EliminationOutcome.FlyingHand);
        }
        public bool SetDevelopmentHand(string id,bool active)
        {
            var p=Find(id);if(p==null||!p.frame.alive||p.frame.dying)return false;
            if(active)
            {
                if (p.frame.isVip) return false;
                if(p.frame.role=="hand")return true;
                DropFlags(id);p.previousRole=p.frame.role;p.frame.role="hand";p.powerUntil=0;
            }
            else if(p.frame.role=="hand")
            {
                p.frame.role=string.IsNullOrEmpty(p.previousRole)?"survivor":p.previousRole;
                p.previousRole=null;p.powerUntil=0;
            }
            return true;
        }
        void CheckWinner()
        {
            if(Rules.mode==GameModeKind.MurderMystery)return;
            int present=0,alive=0;Participant last=null;
            foreach(var p in players.Values)if(p.present&&!p.deferredParticipation){present++;if(p.frame.alive&&p.frame.role!="infected"){alive++;last=p;}}
            if(present==0)return;
            bool deadlineReached=Rules.roundSeconds>0&&Elapsed>=Rules.roundSeconds;
            bool resolveEliminations=present>=2||deadlineReached;
            if(Rules.mode==GameModeKind.Survival && (alive==0 || resolveEliminations && alive==1)){Finish(last?.frame.name??"Nobody",-1);return;}
            if(Rules.mode==GameModeKind.Infection && resolveEliminations && alive==0){Finish("Infected",-2);return;}
            if(Rules.mode==GameModeKind.Ninja){CheckLanternWinner();if(Phase!=RoundPhase.Playing)return;}
            if(Rules.mode==GameModeKind.TeamTickets && resolveEliminations)
            {
                var active=new HashSet<int>();foreach(var p in players.Values)if(p.present&&p.frame.alive&&p.frame.team>=0)active.Add(p.frame.team);
                if(active.Count<=1){int t=-1;foreach(int value in active)t=value;Finish(t>=0?teams[t].name:"Nobody",t);return;}
            }
            if(!deadlineReached)return;
            if(Rules.mode==GameModeKind.Infection){Finish("Survivors",-1);return;}
            FinishByScore();
        }
        void FinishByScore()
        {
            if(teams.Count>0){int best=0;bool tie=false;for(int i=1;i<teams.Count;i++){float a=TeamScore(teams[i]),b=TeamScore(teams[best]);if(a>b){best=i;tie=false;}else if(a==b)tie=true;}Finish(tie?"Draw":teams[best].name,tie?-1:best);}
            else{var top=TopTen();Finish(top.Length==0?"Nobody":top.Length>1&&top[0].metric==top[1].metric?"Draw":top[0].name,-1);}
        }
        public void EndForDevelopmentReview()
        {
            if(Phase!=RoundPhase.Playing)return;
            if(Rules.mode==GameModeKind.MurderMystery){FinishMystery("Innocents");return;}
            if(Rules.mode==GameModeKind.Infection){bool alive=false;foreach(var p in players.Values)if(p.present&&p.frame.alive&&p.frame.role!="infected")alive=true;Finish(alive?"Survivors":"Infected",alive?-1:-2);return;}
            FinishByScore();
        }
        public float ScoreForTeam(int team)=>team>=0&&team<teams.Count?TeamScore(teams[team]):0;
        float TeamScore(MatchTeamFrame t)
        {
            if(Rules.mode==GameModeKind.CaptureFlag)return t.captures;
            if (Rules.mode == GameModeKind.Vip && !RotatingVip) return VipTeamScore(t.id);
            if(Rules.mode!=GameModeKind.TeamTickets)return t.points;
            int remaining=t.tickets;
            foreach(var p in players.Values)if(p.present&&p.frame.alive&&p.frame.team==t.id)remaining++;
            return remaining;
        }
        void Finish(string winner,int team){Winner=winner;WinnerTeam=team;ChangePhase(RoundPhase.Victory);}
        public void FinishMystery(string winner){if(Rules.mode==GameModeKind.MurderMystery&&Phase==RoundPhase.Playing)Finish(winner,-1);}
        static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
    }
}
