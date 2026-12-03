using System;
using System.Collections.Generic;
using DeadlyJenga.Core;
using UnityEngine;

namespace DeadlyJenga.Modes
{
    public sealed partial class MatchModeRuntime
    {
        readonly Dictionary<string, PublishedActorRules> ruleCache = new Dictionary<string, PublishedActorRules>();
        readonly ModeRules ruleScratch = new ModeRules();
        uint rulePublication;

        readonly struct PublishedActorRules
        {
            public readonly GameObject actor;
            public readonly ModeRules rules;
            public readonly uint publication;
            public readonly bool authority;

            public PublishedActorRules(GameObject actor, ModeRules rules, uint publication, bool authority)
            {
                this.actor = actor;
                this.rules = rules;
                this.publication = publication;
                this.authority = authority;
            }
        }

        void AdvanceRulePublication()
        {
            unchecked { rulePublication++; }
            if (rulePublication == 0) ruleCache.Clear();
        }

        bool TryReadPublishedRules(string id, GameObject actor, bool authority, out ModeRules rules)
        {
            rules = null;
            if (id == null || !ruleCache.TryGetValue(id, out var entry) ||
                entry.publication != rulePublication || entry.authority != authority || !ReferenceEquals(entry.actor, actor))
                return false;
            rules = entry.rules;
            return true;
        }

        ModeRules PublishRules(string id, GameObject actor, bool authority)
        {
            // Motors may retain a returned object. Resolve into private scratch and never edit a published instance.
            ModeRules result = ruleCache.TryGetValue(id, out var entry) && entry.authority == authority &&
                ReferenceEquals(entry.actor, actor) && SameRuleFields(ruleScratch, entry.rules) ? entry.rules : ruleScratch.Copy();
            ruleCache[id] = new PublishedActorRules(actor, result, rulePublication, authority);
            return result;
        }

        // Keep the copy and equality checks aligned with the shallow ModeRules.Copy contract.
        static void CopyRuleFields(ModeRules source, ModeRules target)
        {
            target.mode = source.mode;
            target.island = source.island;
            target.spawn = source.spawn;
            target.metric = source.metric;
            target.teamCount = source.teamCount;
            target.tickets = source.tickets;
            target.flagTarget = source.flagTarget;
            target.defaultDagger = source.defaultDagger;
            target.blockDestruction = source.blockDestruction;
            target.sameHumanTeam = source.sameHumanTeam;
            target.punchEnabled = source.punchEnabled;
            target.healthEnabled = source.healthEnabled;
            target.deathEnabled = source.deathEnabled;
            target.fallDamage = source.fallDamage;
            target.friendlyFire = source.friendlyFire;
            target.flagWinByTwo = source.flagWinByTwo;
            target.starterInfected = source.starterInfected;
            target.enemyClimbBlocked = source.enemyClimbBlocked;
            target.punchDistance = source.punchDistance;
            target.punchDamage = source.punchDamage;
            target.punchCooldown = source.punchCooldown;
            target.hillInterval = source.hillInterval;
            target.hillRadius = source.hillRadius;
            target.claimSeconds = source.claimSeconds;
            target.reclaimSeconds = source.reclaimSeconds;
            target.claimDecaySeconds = source.claimDecaySeconds;
            target.pointsPerBlockSecond = source.pointsPerBlockSecond;
            target.handPowerSeconds = source.handPowerSeconds;
            target.roundSeconds = source.roundSeconds;
            target.countdownSeconds = source.countdownSeconds;
            target.victorySeconds = source.victorySeconds;
            target.sinkGraceSeconds = source.sinkGraceSeconds;
            target.sinkSpeed = source.sinkSpeed;
            target.sinkMoveScale = source.sinkMoveScale;
            target.fallDamageStart = source.fallDamageStart;
            target.fallDamagePerMeter = source.fallDamagePerMeter;
            target.carryingFlag = source.carryingFlag;
            target.sinking = source.sinking;
            target.sinkProgress = source.sinkProgress;
            target.canJump = source.canJump;
            target.canClimb = source.canClimb;
            target.canVault = source.canVault;
            target.moveScale = source.moveScale;
            target.vaultScale = source.vaultScale;
            target.environmentSkin = source.environmentSkin;
            target.automaticDisasters = source.automaticDisasters;
            target.disasterMinInterval = source.disasterMinInterval;
            target.disasterMaxInterval = source.disasterMaxInterval;
            target.disasterLateInterval = source.disasterLateInterval;
            target.disasterWarningSeconds = source.disasterWarningSeconds;
            target.maxConcurrentDisasters = source.maxConcurrentDisasters;
            target.lanternTarget = source.lanternTarget;
            target.lanternHoldSeconds = source.lanternHoldSeconds;
            target.lanternIdleSeconds = source.lanternIdleSeconds;
            target.gongInterval = source.gongInterval;
            target.gongSeconds = source.gongSeconds;
            target.mystery = source.mystery;
            target.downed = source.downed;
        }

        static bool SameRuleFields(ModeRules left, ModeRules right)
        {
            return left.mode == right.mode &&
                left.island == right.island &&
                left.spawn == right.spawn &&
                left.metric == right.metric &&
                left.teamCount == right.teamCount &&
                left.tickets == right.tickets &&
                left.flagTarget == right.flagTarget &&
                left.defaultDagger == right.defaultDagger &&
                left.blockDestruction == right.blockDestruction &&
                left.sameHumanTeam == right.sameHumanTeam &&
                left.punchEnabled == right.punchEnabled &&
                left.healthEnabled == right.healthEnabled &&
                left.deathEnabled == right.deathEnabled &&
                left.fallDamage == right.fallDamage &&
                left.friendlyFire == right.friendlyFire &&
                left.flagWinByTwo == right.flagWinByTwo &&
                left.starterInfected == right.starterInfected &&
                left.enemyClimbBlocked == right.enemyClimbBlocked &&
                BitConverter.SingleToInt32Bits(left.punchDistance) == BitConverter.SingleToInt32Bits(right.punchDistance) &&
                BitConverter.SingleToInt32Bits(left.punchDamage) == BitConverter.SingleToInt32Bits(right.punchDamage) &&
                BitConverter.SingleToInt32Bits(left.punchCooldown) == BitConverter.SingleToInt32Bits(right.punchCooldown) &&
                BitConverter.SingleToInt32Bits(left.hillInterval) == BitConverter.SingleToInt32Bits(right.hillInterval) &&
                BitConverter.SingleToInt32Bits(left.hillRadius) == BitConverter.SingleToInt32Bits(right.hillRadius) &&
                BitConverter.SingleToInt32Bits(left.claimSeconds) == BitConverter.SingleToInt32Bits(right.claimSeconds) &&
                BitConverter.SingleToInt32Bits(left.reclaimSeconds) == BitConverter.SingleToInt32Bits(right.reclaimSeconds) &&
                BitConverter.SingleToInt32Bits(left.claimDecaySeconds) == BitConverter.SingleToInt32Bits(right.claimDecaySeconds) &&
                BitConverter.SingleToInt32Bits(left.pointsPerBlockSecond) == BitConverter.SingleToInt32Bits(right.pointsPerBlockSecond) &&
                BitConverter.SingleToInt32Bits(left.handPowerSeconds) == BitConverter.SingleToInt32Bits(right.handPowerSeconds) &&
                BitConverter.SingleToInt32Bits(left.roundSeconds) == BitConverter.SingleToInt32Bits(right.roundSeconds) &&
                BitConverter.SingleToInt32Bits(left.countdownSeconds) == BitConverter.SingleToInt32Bits(right.countdownSeconds) &&
                BitConverter.SingleToInt32Bits(left.victorySeconds) == BitConverter.SingleToInt32Bits(right.victorySeconds) &&
                BitConverter.SingleToInt32Bits(left.sinkGraceSeconds) == BitConverter.SingleToInt32Bits(right.sinkGraceSeconds) &&
                BitConverter.SingleToInt32Bits(left.sinkSpeed) == BitConverter.SingleToInt32Bits(right.sinkSpeed) &&
                BitConverter.SingleToInt32Bits(left.sinkMoveScale) == BitConverter.SingleToInt32Bits(right.sinkMoveScale) &&
                BitConverter.SingleToInt32Bits(left.fallDamageStart) == BitConverter.SingleToInt32Bits(right.fallDamageStart) &&
                BitConverter.SingleToInt32Bits(left.fallDamagePerMeter) == BitConverter.SingleToInt32Bits(right.fallDamagePerMeter) &&
                left.carryingFlag == right.carryingFlag &&
                left.sinking == right.sinking &&
                BitConverter.SingleToInt32Bits(left.sinkProgress) == BitConverter.SingleToInt32Bits(right.sinkProgress) &&
                left.canJump == right.canJump &&
                left.canClimb == right.canClimb &&
                left.canVault == right.canVault &&
                BitConverter.SingleToInt32Bits(left.moveScale) == BitConverter.SingleToInt32Bits(right.moveScale) &&
                BitConverter.SingleToInt32Bits(left.vaultScale) == BitConverter.SingleToInt32Bits(right.vaultScale) &&
                ReferenceEquals(left.environmentSkin, right.environmentSkin) &&
                left.automaticDisasters == right.automaticDisasters &&
                BitConverter.SingleToInt32Bits(left.disasterMinInterval) == BitConverter.SingleToInt32Bits(right.disasterMinInterval) &&
                BitConverter.SingleToInt32Bits(left.disasterMaxInterval) == BitConverter.SingleToInt32Bits(right.disasterMaxInterval) &&
                BitConverter.SingleToInt32Bits(left.disasterLateInterval) == BitConverter.SingleToInt32Bits(right.disasterLateInterval) &&
                BitConverter.SingleToInt32Bits(left.disasterWarningSeconds) == BitConverter.SingleToInt32Bits(right.disasterWarningSeconds) &&
                left.maxConcurrentDisasters == right.maxConcurrentDisasters &&
                BitConverter.SingleToInt32Bits(left.lanternTarget) == BitConverter.SingleToInt32Bits(right.lanternTarget) &&
                BitConverter.SingleToInt32Bits(left.lanternHoldSeconds) == BitConverter.SingleToInt32Bits(right.lanternHoldSeconds) &&
                BitConverter.SingleToInt32Bits(left.lanternIdleSeconds) == BitConverter.SingleToInt32Bits(right.lanternIdleSeconds) &&
                BitConverter.SingleToInt32Bits(left.gongInterval) == BitConverter.SingleToInt32Bits(right.gongInterval) &&
                BitConverter.SingleToInt32Bits(left.gongSeconds) == BitConverter.SingleToInt32Bits(right.gongSeconds) &&
                ReferenceEquals(left.mystery, right.mystery) &&
                left.downed == right.downed;
        }
    }
}
