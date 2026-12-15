using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public static class ModeFrameValidation
    {
        static bool ValidSpikerCrystal(EquipmentKind kind, int crystal) =>
            crystal == 0 || kind == EquipmentKind.DualUzi && crystal >= 1 && crystal <= 10;

        static bool ValidSpikerMagazine(EquipmentState state)
        {
            if (state.spikerLeftSpent == 0 && state.spikerRightSpent == 0) return true;
            return state.kind == EquipmentKind.DualUzi && state.magazineInitialized &&
                state.spikerLeftSpent is >= 0 and <= 30 && state.spikerRightSpent is >= 0 and <= 30 &&
                state.spikerLeftSpent + state.spikerRightSpent == 60 - state.rounds;
        }

        static bool ValidCandyShot(EquipmentKind kind, int variant) =>
            kind is EquipmentKind.BananaSplit or EquipmentKind.DinerDashLong or EquipmentKind.CherryTwistBonbon
                ? variant >= 0 && variant < EquipmentSpecifications.Get(kind).magazine
                : ValidRocketCandy(kind,variant);

        static bool ValidRocketCandy(EquipmentKind kind,int variant) => variant>=0&&
            variant<=(kind==EquipmentKind.RocketLauncher?RocketCandy.VariantCount:0);

        static bool Number(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value)&&Mathf.Abs(value)<100000000;
        static bool Position(Vector3 p)=>Number(p.x)&&Number(p.y)&&Number(p.z);
        static bool Rotation(Quaternion q)=>Number(q.x)&&Number(q.y)&&Number(q.z)&&Number(q.w)&&q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w>.01f;
        static bool Text(string value,int max,bool optional=false)=>optional&&value==null||value!=null&&value.Length<=max&&(optional||value.Length>0);
        public static bool Rules(ModeRules rules)
        {
            if(rules==null||!Enum.IsDefined(typeof(GameModeKind),rules.mode)||!Enum.IsDefined(typeof(IslandRule),rules.island)||!Enum.IsDefined(typeof(SpawnRule),rules.spawn)||!Enum.IsDefined(typeof(ScoreMetric),rules.metric))return false;
            int minimumTeams = rules.mode == GameModeKind.Demo ? 1 : 2;
            if (rules.teamCount < minimumTeams || rules.teamCount > 8) return false;
            if (rules.mode == GameModeKind.Vip && (rules.teamCount is not (2 or 4) || rules.metric != ScoreMetric.TeamPoints || !rules.healthEnabled || !rules.deathEnabled)) return false;
            foreach(var field in typeof(ModeRules).GetFields())if(field.FieldType==typeof(float)&&!Number((float)field.GetValue(rules)))return false;
            return Text(rules.environmentSkin,40,true)&&MatchModeRuntime.ValidMysterySettings(rules.mystery);
        }
        public static bool EquipmentActions(MatchFrame frame)
        {
            if(frame==null||frame.equipmentActions==null||frame.equipmentActions.Length>32||frame.equipmentSequence<0||!Text(frame.equipmentEpoch,32,true))return false;
            if(frame.equipmentEpoch!=null&&frame.equipmentEpoch.Length>0&&!Guid.TryParseExact(frame.equipmentEpoch,"N",out _))return false;
            if(frame.equipmentSequence>0&&string.IsNullOrEmpty(frame.equipmentEpoch))return false;
            int last=0;
            foreach(var item in frame.equipmentActions)
            {
                if(item==null||item.id<=last||item.id>frame.equipmentSequence||!Text(item.actor,128)||item.kind<EquipmentKind.Speed||item.kind>EquipmentKind.CherryTwistBonbon||!Enum.IsDefined(typeof(EquipmentAction),item.action)||!ValidCandyShot(item.kind,item.rocketCandyVariant)||
                    !ValidSpikerCrystal(item.kind,item.spikerCrystal)||
                    item.spikerCrystal!=0&&item.action!=EquipmentAction.Shot&&item.action!=EquipmentAction.Impact||
                    item.rocketCandyVariant!=0&&item.action!=EquipmentAction.Shot&&item.action!=EquipmentAction.Impact||!Position(item.position)||!Number(item.remaining)||item.remaining<=0||item.remaining>.801f||item.endpoints==null||item.endpoints.Length>((item.kind is EquipmentKind.WaferDouble or EquipmentKind.CherryTwistBonbon)?8:7))return false;
                if(item.shotgun&&!EquipmentSpecifications.Get(item.kind).modeSwitch)return false;
                if(item.action==EquipmentAction.Shot)
                {
                    if(item.kind<EquipmentKind.Blaster)return false;
                    if((item.kind==EquipmentKind.DualRifle||item.kind==EquipmentKind.SheriffHammer)&&item.endpoints.Length!=(item.shotgun?7:1))return false;
                    if((item.kind is EquipmentKind.WaferDouble or EquipmentKind.CherryTwistBonbon) && item.endpoints.Length!=EquipmentSpecifications.Get(item.kind).pellets)return false;
                    if(item.kind!=EquipmentKind.WaferDouble&&item.kind!=EquipmentKind.CherryTwistBonbon&&item.kind!=EquipmentKind.DualRifle&&item.kind!=EquipmentKind.SheriffHammer&&item.endpoints.Length>1)return false;
                }
                else if(item.action==EquipmentAction.Bash)
                {
                    var spec=EquipmentSpecifications.Get(item.kind);
                    if(item.kind<EquipmentKind.Blaster||item.kind==EquipmentKind.PoweredArmor||spec.power||
                        spec.melee&&!(item.shotgun&&(item.kind==EquipmentKind.Chainsaw||item.kind==EquipmentKind.LaserAxe))||
                        item.endpoints.Length>1)return false;
                }
                else if(item.endpoints.Length!=0)return false;
                if((item.action==EquipmentAction.Draw||item.action==EquipmentAction.Holster)&&item.kind<EquipmentKind.Blaster)return false;
                if(item.action==EquipmentAction.Impact&&item.kind<EquipmentKind.MidnightMintLMG&&item.kind is not (EquipmentKind.Blaster or EquipmentKind.CompactSidearm)&&
                    (item.kind<EquipmentKind.RocketLauncher||item.kind>EquipmentKind.Dagger))return false;
                if(item.action==EquipmentAction.ModeSwitch&&!EquipmentSpecifications.Get(item.kind).modeSwitch)return false;
                float range=item.action==EquipmentAction.Bash?1.3f:item.kind==EquipmentKind.SheriffHammer?(item.shotgun?18:90):item.kind==EquipmentKind.DualRifle?(item.shotgun?14:65):item.kind>EquipmentKind.PoweredArmor?Mathf.Max(EquipmentSpecifications.Get(item.kind).range,35):1.4f;
                foreach(var end in item.endpoints)if(!Position(end)||(end-item.position).sqrMagnitude>(range+.05f)*(range+.05f))return false;
                last=item.id;
            }
            return true;
        }
        internal static bool Eliminations(MatchFrame frame)
        {
            var entries = frame.eliminations;
            if (!Text(frame.eliminationEpoch, 32, true)) return false;
            bool hasEpoch = !string.IsNullOrEmpty(frame.eliminationEpoch);
            if (hasEpoch && !Guid.TryParseExact(frame.eliminationEpoch, "N", out _)) return false;
            if (frame.rules.mode == GameModeKind.MurderMystery && hasEpoch) return false;
            if (entries == null || entries.Length == 0) return true;
            if (!hasEpoch || frame.rules.mode == GameModeKind.MurderMystery || entries.Length > EliminationFrame.Capacity)
                return false;
            int last = 0;
            foreach (var entry in entries)
            {
                if (entry == null || entry.sequence <= last || !Text(entry.victim, 128) ||
                    !Text(entry.killer, 128, true) || entry.killer == entry.victim) return false;
                last = entry.sequence;
            }
            return true;
        }

        static bool ValidEquipmentState(EquipmentState item) =>
            item != null && Text(item.actor, 128) &&
            item.kind >= EquipmentKind.Speed && item.kind <= EquipmentKind.CherryTwistBonbon &&
            Number(item.charge) && item.charge >= 0 && item.charge <= 1 &&
            ValidRocketCandy(item.kind, item.rocketCandyVariant) && ValidSpikerMagazine(item) &&
            item.rounds >= 0 && item.rounds <= 150 &&
            Number(item.reloadRemaining) && item.reloadRemaining >= 0 && item.reloadRemaining <= 10 &&
            Number(item.embedRemaining) && item.embedRemaining >= 0 && item.embedRemaining <= 5 &&
            Text(item.embeddedVictim, 128, true) && Position(item.embeddedPoint) &&
            (item.activePower == EquipmentKind.None ||
                (item.activePower is EquipmentKind.Speed or EquipmentKind.Jump) &&
                item.kind is not (EquipmentKind.Speed or EquipmentKind.Jump)) &&
            Number(item.powerRemaining) && item.powerRemaining >= 0 && item.powerRemaining <= 20 &&
            (!item.builtIn || item.kind is EquipmentKind.Dagger or EquipmentKind.BarbedBat) &&
            Number(item.remaining) && item.remaining >= 0 && item.remaining <= 20 &&
            (!item.drawn || item.kind >= EquipmentKind.Blaster) &&
            (!item.roleIssued || item.drawn) &&
            (!item.shotgun || EquipmentSpecifications.Get(item.kind).modeSwitch) &&
            (!item.thrust || item.kind == EquipmentKind.PoweredArmor && item.drawn);

        public static bool Frame(MatchFrame frame,int blockCount)
        {
            if(frame==null||!Rules(frame.rules)||!Enum.IsDefined(typeof(RoundPhase),frame.phase)||frame.revision<1||!Number(frame.elapsed)||frame.elapsed<0||!Number(frame.remaining)||!Position(frame.hill)||!Text(frame.winner,128,true)||!Text(frame.metricLabel,64))return false;
            if(frame.demoRespawnEquipment!=EquipmentKind.None&&!MatchModeRuntime.SupportsWorldEquipment(frame.demoRespawnEquipment))return false;
            if(!Replay(frame.mysteryReplay)||frame.mysteryReplay?.sequence>0&&(frame.rules.mode!=GameModeKind.MurderMystery||(frame.phase!=RoundPhase.Victory&&frame.phase!=RoundPhase.Results)||!frame.mysteryReplay.roundEnd))return false;
            if(frame.expressions==null||frame.expressions.Length>32||frame.expressionSequence<0)return false;
            int expressionId=0;foreach(var expression in frame.expressions){if(expression==null||expression.id<=expressionId||expression.id>frame.expressionSequence||!Text(expression.actor,128)||!Text(expression.name,64)||!Position(expression.position)||!Number(expression.remaining)||expression.remaining<=0||expression.remaining>3)return false;expressionId=expression.id;}
            if(!Eliminations(frame)||!EquipmentActions(frame)||!EnemyActionValidation.Valid(frame)||!MatchModeRuntime.ValidPowerupSpawns(frame.powerupSpawns)||frame.randomPickupCount<0||frame.randomPickupCount>32||!Number(frame.nextPowerupIn)||frame.nextPowerupIn<0||frame.nextPowerupIn>600)return false;
            if(frame.equipment==null||frame.equipment.Length>256||frame.pickups==null||frame.pickups.Length>128)return false;
            int randomCount=0;foreach(var pickup in frame.pickups)if(pickup!=null&&pickup.randomSpawn)randomCount++;
            if(randomCount!=frame.randomPickupCount)return false;
            var equipmentIds=new HashSet<string>();
            foreach (var item in frame.equipment)
                if (!ValidEquipmentState(item) || !equipmentIds.Add(item.actor)) return false;
            var stored = frame.pvpStoredPrimaries;
            if (stored != null && stored.Length > 0)
            {
                if (frame.rules.mode is not (GameModeKind.TeamTickets or GameModeKind.Vip) || stored.Length > 256)
                    return false;
                var activeSlots = new Dictionary<string, EquipmentState>();
                foreach (var item in frame.equipment)
                    if (MatchModeRuntime.PvpSlotWeapon(item.kind)) activeSlots.Add(item.actor, item);
                foreach (var item in stored)
                {
                    if (!ValidEquipmentState(item) || !activeSlots.Remove(item.actor, out var active) ||
                        !MatchModeRuntime.PvpSlotWeapon(item.kind) || active.roleIssued ||
                        item.drawn || item.roleIssued || item.thrust || item.triggerHeld)
                        return false;
                    bool sameSlot = EquipmentSpecifications.Get(item.kind).melee == EquipmentSpecifications.Get(active.kind).melee;
                    // Earlier frames exposed a virtual dagger even when a melee pickup occupied the old slot.
                    if (sameSlot && !(active.builtIn && !item.builtIn)) return false;
                }
            }
            var pickupIds=new HashSet<int>();
            foreach(var pickup in frame.pickups)if(pickup==null||pickup.id<1||!pickupIds.Add(pickup.id)||pickup.kind<EquipmentKind.Speed||pickup.kind>EquipmentKind.CherryTwistBonbon||!Position(pickup.position)||!ValidRocketCandy(pickup.kind,pickup.rocketCandyVariant)||pickup.rounds<-1||pickup.rounds>(pickup.kind==EquipmentKind.RocketLauncher?5:EquipmentSpecifications.Get(pickup.kind).magazine)||!Number(pickup.remaining)||pickup.remaining<=0||pickup.remaining>20||!Number(pickup.availableIn)||pickup.availableIn<0||pickup.availableIn>15||pickup.randomSpawn&&(pickup.station||pickup.supportBlock< -1||pickup.supportBlock>=blockCount||!Position(pickup.supportLocal)||!Number(pickup.expiresIn)||pickup.expiresIn<=0||pickup.expiresIn>600))return false;
            if(frame.weaponProjectiles==null||frame.weaponProjectiles.Length>64)return false;
            var projectileIds=new HashSet<int>();foreach(var shot in frame.weaponProjectiles)if(shot==null||shot.id<1||!projectileIds.Add(shot.id)||!Text(shot.owner,128)||!ValidCandyShot(shot.kind,shot.rocketCandyVariant)||!ValidSpikerCrystal(shot.kind,shot.spikerCrystal)||shot.kind!=EquipmentKind.RocketLauncher&&shot.kind!=EquipmentKind.GrenadeLauncher&&shot.kind!=EquipmentKind.Chainsaw&&shot.kind!=EquipmentKind.DualUzi&&shot.kind!=EquipmentKind.PretzelPinwheel&&shot.kind!=EquipmentKind.BananaSplit||!Position(shot.position)||!Position(shot.velocity)||shot.velocity.sqrMagnitude>10000||!Number(shot.remaining)||shot.remaining<=0||shot.remaining>5)return false;
            if(frame.blaster!=null)
            {
                if(frame.blaster.shots==null||frame.blaster.impacts==null||frame.blaster.shots.Length>64||frame.blaster.impacts.Length>64)return false;
                static bool PlasmaKind(EquipmentKind kind) =>
                    kind is EquipmentKind.None or EquipmentKind.Blaster or EquipmentKind.PoweredArmor;
                var projectiles=new HashSet<int>();foreach(var shot in frame.blaster.shots)if(shot==null||shot.id<1||!projectiles.Add(shot.id)||!PlasmaKind(shot.kind)||!Position(shot.position)||!Position(shot.velocity)||shot.velocity.sqrMagnitude>1600)return false;
                projectiles.Clear();foreach(var impact in frame.blaster.impacts)if(impact==null||impact.id<1||!projectiles.Add(impact.id)||!PlasmaKind(impact.kind)||!Position(impact.position)||!Number(impact.remaining)||impact.remaining<0||impact.remaining>.5f)return false;
            }
            if(frame.players==null||frame.players.Length>256||frame.topTen==null||frame.topTen.Length>10||frame.secondaryLeaders==null||frame.secondaryLeaders.Length>5||frame.teams==null||frame.teams.Length>8||frame.flags==null||frame.flags.Length>8||frame.claims==null||frame.claims.Length>Mathf.Max(0,blockCount))return false;
            bool vipMode = frame.rules.mode == GameModeKind.Vip;
            if (vipMode && frame.teams.Length != frame.rules.teamCount) return false;
            int vipTeams = 0;
            var ids=new HashSet<string>();
            foreach(var p in frame.players)
            {
                if(p==null||!Text(p.id,128)||!ids.Add(p.id)||!Text(p.name,64)||!Text(p.role,32)||!Text(p.spectating,128,true)||!Position(p.position)||!Position(p.viewPosition)||!Rotation(p.viewRotation)||!Number(p.health)||p.health<0||p.health>1||!Number(p.metric)||!Number(p.survivalSeconds)||!Number(p.averageHeight)||!Number(p.height)||!Number(p.claimProgress)||!Number(p.handPowerRemaining)||p.handPowerRemaining<0||p.handPowerRemaining>120||!Number(p.heightObservedSeconds)||p.heightObservedSeconds<0||!Number(p.deathRemaining)||p.deathRemaining<0||p.deathRemaining>10||!Text(p.pendingOutcome,32,true)||!Text(p.handReturnRole,32,true)||!Number(p.deathProgress)||!Number(p.sinkProgress)||p.sinkProgress<0||p.sinkProgress>1)return false;
                if(p.steals<0||!Number(p.lanternPoints)||p.lanternPoints<0)return false;
                if(p.deaths<0||p.captures<0||p.flagReturns<0||p.blocksClaimed<0||p.infections<0||p.bodyReports<0||p.revives<0||!Number(p.hillSeconds)||p.hillSeconds<0)return false;
                if(p.team<-2||p.team>=frame.teams.Length&&p.team>=0)return false;
                if (p.isVip)
                {
                    if (!vipMode || frame.phase == RoundPhase.Waiting || p.team < 0 ||
                        (vipTeams & (1 << p.team)) != 0 ||
                        (frame.phase is RoundPhase.Countdown or RoundPhase.Playing) &&
                            (!p.alive || p.dying || p.role != "survivor")) return false;
                    vipTeams |= 1 << p.team;
                }
            }
            var ranks=new HashSet<string>();foreach(var p in frame.topTen)if(p==null||!ids.Contains(p.id)||!ranks.Add(p.id)||p.rank<1||p.rank>10)return false;
            ranks.Clear();foreach(var p in frame.secondaryLeaders)if(p==null||!ids.Contains(p.id)||!ranks.Add(p.id)||p.rank<1||p.rank>5||!Number(p.metric))return false;
            var teamIds=new HashSet<int>();foreach(var t in frame.teams)if(t==null||t.id<0||t.id>=frame.teams.Length||!teamIds.Add(t.id)||!Number(t.points)||t.captures<0||t.tickets<0||t.ownedBlocks<0)return false;
            var claimIds=new HashSet<int>();foreach(var c in frame.claims)if(c==null||c.block<0||c.block>=blockCount||!claimIds.Add(c.block)||c.owner<-1||c.owner>=frame.teams.Length||c.claimant<-1||c.claimant>=frame.teams.Length||!Number(c.progress)||c.progress<0||c.progress>1||!Number(c.emptySeconds)||c.emptySeconds<0)return false;
            var flagIds=new HashSet<int>();foreach(var f in frame.flags)if(f==null||f.team<0||f.team>=frame.teams.Length||!flagIds.Add(f.team)||!Position(f.home)||!Position(f.position)||!string.IsNullOrEmpty(f.carrier)&&!ids.Contains(f.carrier))return false;
            var lantern=frame.lantern;if(lantern==null||!Position(lantern.position)||!Position(lantern.eventPosition)||!Number(lantern.gongRemaining)||lantern.gongRemaining<0||lantern.gongRemaining>60||!Number(lantern.gongNextIn)||!Number(lantern.holdRemaining)||lantern.holdRemaining<0||lantern.holdRemaining>600||lantern.eventSequence<0||!Text(lantern.eventKind,16,true)||!Text(lantern.eventActor,128,true)||!Text(lantern.eventVictim,128,true)||!string.IsNullOrEmpty(lantern.carrier)&&!ids.Contains(lantern.carrier))return false;
            if(frame.mystery==null||frame.mystery.bodies==null||frame.mystery.bodies.Length>256||frame.mystery.downed==null||frame.mystery.downed.Length>256)return false;
            foreach(var b in frame.mystery.bodies)if(b==null||!Text(b.id,128)||!Text(b.name,64)||!Position(b.position)||!Position(b.supportPoint)||!Number(b.reportedAge)||b.suspected==null||b.suspected.Length>3)return false;
            return true;
        }
        public static bool Replay(MysteryReplayCue cue)=>cue==null||(cue.sequence==0?cue.round==0&&!cue.roundEnd&&cue.elapsed==0&&string.IsNullOrEmpty(cue.murderer)&&string.IsNullOrEmpty(cue.sheriff)&&string.IsNullOrEmpty(cue.victim):cue.sequence>0&&cue.round>0&&Text(cue.murderer,128)&&Text(cue.sheriff,128,true)&&Text(cue.victim,128,true)&&Number(cue.elapsed)&&cue.elapsed>=0);
    }
}
