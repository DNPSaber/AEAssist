using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using static AEAssist4.Config.PhantomActionOption;

namespace AEAssist4.Framework.Automation;

// 新月岛触发条件只读同期战斗快照。可用技能槽和目标射程以游戏当前状态为准。
internal sealed class OccultCrescentActionRules(IMemApiAction actions, IMemApiData? data)
{
    private const uint Predict = 41636;
    private const uint Dance = 46598;
    private const uint RaisePending = 148;
    private const uint RaisePendingSpecial = 1140;
    private const uint CannotBeRaised = 4263;
    private const int StarfallMinimumHp = 99;
    private static readonly uint[] OffensivePredictions = [41637, 41638, 41640];

    public static bool InOccultCrescent(uint territoryId) => territoryId is 1252 or 1346;

    public PhantomActionSlots ReadActions(in CombatFrame frame)
    {
        var active = actions.ReadPhantomActions();
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var id = active[index];
            if (id == 0)
                continue;
            // 变招占用原来的槽；已显示的变招优先，部分客户端仍在副本槽报告基础动作。
            var actual = actions.CheckActionChange(id);
            active[index] = actual != id && OccultCrescentCatalog.Actions.ContainsKey(actual) ? actual : id switch
            {
                Predict => StatusAction(frame, 4265, 41637, Predict),
                Dance => StatusAction(frame, 4794, 46599, Dance),
                _ => id
            };
        }
        return active;
    }

    private static uint StatusAction(in CombatFrame frame, uint firstStatus, uint firstAction, uint fallback)
    {
        for (uint offset = 0; offset < 4; offset++)
            if (HasStatus(frame, frame.Player.ObjectId, firstStatus + offset))
                return firstAction + offset;
        return fallback;
    }

    public static (int Priority, int WeaknessPotency) Rank(in CombatFrame frame, PhantomAction action,
        in ResolvedActionTarget target, long timeUntilCastCompletesMs)
    {
        // 能打中弱点的技能排在其他进攻动作前，治疗与防护仍有更高优先级。
        if (HasStatus(frame, target.ObjectId, (uint)action.Weakness, timeUntilCastCompletesMs))
            return (55, action.WeaknessPotency);

        var priority = action.Trigger switch
        {
            PhantomTrigger.Raise => 100,
            PhantomTrigger.EmergencyGuard => 95,
            PhantomTrigger.Cleanse => 85,
            PhantomTrigger.SelfHeal or PhantomTrigger.Heal or PhantomTrigger.PartyHeal or PhantomTrigger.AreaHealTarget
                or PhantomTrigger.WhiteWind or PhantomTrigger.PartyElixir or PhantomTrigger.Chakra => 75,
            PhantomTrigger.SelfDefense or PhantomTrigger.PartyDefense => 65,
            PhantomTrigger.Vampire => 60,
            PhantomTrigger.CombatBuff or PhantomTrigger.Dance or PhantomTrigger.Predict
                or PhantomTrigger.ExposeWeakness => 50,
            PhantomTrigger.EnemyControl or PhantomTrigger.PointBlankControl or PhantomTrigger.EnemyDebuff => 40,
            PhantomTrigger.Attack or PhantomTrigger.HpCostAttack or PhantomTrigger.Missile => 30,
            _ => 35
        };
        if (action.Id is 49076 or 49084 or 49101)
            priority += 2;
        return (priority, 0);
    }

    public ResolvedActionTarget? SelectTarget(in CombatFrame frame, PhantomAction rule, DutyActionSettings settings,
        PhantomActionPolicy policy, RaiseTargetScope raiseScope)
    {
        var player = frame.Player;
        var playerId = player.ObjectId;
        if (!TargetSelection.TryFindEntity(frame, playerId, out var self))
            return null;
        var inCombat = player.InCombat == true;
        var target = CurrentEnemy(frame);
        var current = target ?? default;
        if (current.IsInvincible && RequiresDamageableEnemy(frame, rule, settings))
            return null;
        var engaged = inCombat && current.InCombat == true;
        var hp = FrameQuery.HpPercent(player);
        var hpThreshold = policy[HpAtMost];
        // 防护留给已知机制。残血自保和紧急保命仍可独立触发。
        if (rule.Mitigation != PhantomMitigation.None
            && rule.Trigger != PhantomTrigger.EmergencyGuard && !(rule.Trigger == PhantomTrigger.SelfDefense && hp <= 45))
            return null;
        var mp = FrameQuery.MpPercent(player) ?? 101;
        var gap = FrameQuery.HitboxDistanceYalms(player, current) ?? float.PositiveInfinity;
        var status = rule.Parameter;

        return rule.Trigger switch
        {
            PhantomTrigger.Attack => engaged && AttackCondition(rule.Id, current, gap, policy) ? Lock(current) : null,
            PhantomTrigger.Missile => engaged && current.IsBoss == false && FrameQuery.HpPercent(current) >= 50 ? Lock(current) : null,
            PhantomTrigger.HpCostAttack => engaged && hp >= 35 ? Lock(current) : null,
            PhantomTrigger.Vampire => engaged && hp <= 55 && IsThreatened(frame, self)
                && !HasStatus(frame, playerId, status) ? Lock(current) : null,
            PhantomTrigger.EnemyDebuff => engaged && !HasStatus(frame, current.ObjectId, status)
                && (rule.Id != 41642 || current.IsBoss == false)
                && (rule.Id != 41630 || !HasStatus(frame, current.ObjectId, 4802))
                && (rule.Id != 46605 || !HasStatus(frame, current.ObjectId, 4264)) ? Lock(current) : null,
            PhantomTrigger.EnemyControl => engaged && current.IsCasting == true && current.IsBoss == false
                && !HasStatus(frame, current.ObjectId, status) ? Lock(current) : null,
            PhantomTrigger.ExposeWeakness => engaged && !HasKnownWeakness(frame, current.ObjectId) ? Lock(current) : null,
            PhantomTrigger.PointBlankDamage => engaged && gap <= status ? Lock(self) : null,
            PhantomTrigger.PointBlankControl => engaged && gap <= status && current.IsCasting == true
                && !HasStatus(frame, current.ObjectId, 4248) ? Lock(self) : null,
            PhantomTrigger.Starfall => engaged && gap <= status && hp >= StarfallMinimumHp && !IsThreatened(frame, self) ? Lock(self) : null,
            PhantomTrigger.CombatBuff => engaged && !HasStatus(frame, playerId, status)
                && (rule.Id != 41599 || !HasStatus(frame, playerId, 4241))
                && (rule.Id != 41608 || !HasStatus(frame, playerId, 4250)) ? Lock(self) : null,
            PhantomTrigger.SelfHeal => hp <= hpThreshold ? Lock(self) : null,
            PhantomTrigger.SelfRegen => hp <= hpThreshold && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Chakra => hp <= hpThreshold || mp <= policy[MpAtMost] ? Lock(self) : null,
            PhantomTrigger.Raise => SelectRaiseTarget(frame, rule, raiseScope),
            PhantomTrigger.Heal or PhantomTrigger.ManaHeal or PhantomTrigger.Cleanse
                or PhantomTrigger.DelayedHeal or PhantomTrigger.AreaHealTarget or PhantomTrigger.ThreatenedAlly
                or PhantomTrigger.EmergencyGuard => SelectAlly(frame, rule, self, policy),
            PhantomTrigger.PartyHeal => PartyNeedsRecovery(frame, self, status, hpThreshold) ? Lock(self) : null,
            PhantomTrigger.WhiteWind => hp >= 45 && PartyNeedsRecovery(frame, self, status, hpThreshold) ? Lock(self) : null,
            PhantomTrigger.PartyElixir => PartyNeedsRecovery(frame, self, status, hpThreshold, policy[MpAtMost]) ? Lock(self) : null,
            PhantomTrigger.SelfDefense => inCombat && hp <= 45 && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.PartyDefense => inCombat && PartyUnderThreat(frame, self) && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.SelfMaintenance => inCombat && !HasStatus(frame, playerId, status, 5000) ? Lock(self) : null,
            PhantomTrigger.PreEngage => player.InCombat == false && target.HasValue && gap <= 15 && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Travel => player.InCombat == false && player.IsMoving == true
                && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Float => player.InCombat == false && NearTrapControl(frame, 15)
                && !HasStatus(frame, playerId, status) ? Lock(self) : null,
            PhantomTrigger.Weather => frame.Encounter.WeatherId is 1 or 2
                ? PartyNeedsRecovery(frame, self, 15, OccultCrescentCatalog.Actions[41613].Policy(settings)[HpAtMost]) ? Lock(self) : null
                : engaged ? Lock(self) : null,
            PhantomTrigger.Predict => engaged && !HasStatus(frame, playerId, 4269)
                && CanStartPrediction(frame, self, settings, gap, hp) ? Lock(self) : null,
            PhantomTrigger.Dance => engaged && gap <= 30
                && (settings.IsActionEnabled(46599) || settings.IsActionEnabled(46600) || settings.IsActionEnabled(46601) || settings.IsActionEnabled(46602)) ? Lock(self) : null,
            _ => null
        };
    }

    internal static bool RequiresDamageableEnemy(in CombatFrame frame, PhantomAction rule, DutyActionSettings settings)
    {
        // Counterattacks and defensive buffs can protect against an invincible caster.
        if (rule.Mitigation != PhantomMitigation.None)
            return false;

        return rule.Trigger switch
        {
            PhantomTrigger.Attack or PhantomTrigger.HpCostAttack or PhantomTrigger.Missile
                or PhantomTrigger.ExposeWeakness or PhantomTrigger.PointBlankDamage or PhantomTrigger.Starfall
                or PhantomTrigger.Dance or PhantomTrigger.PreEngage => true,
            // Mage Masher, Pilfer Weapon and Mesmerize reduce incoming damage without a damaging hit.
            PhantomTrigger.EnemyDebuff => rule.Id is not (41624 or 41649 or 46605),
            PhantomTrigger.CombatBuff => rule.Id != 41610, // Hero's Rime also grants mitigation and stronger healing.
            PhantomTrigger.Predict => !TargetSelection.TryFindEntity(frame, frame.Player.ObjectId, out var self)
                || !NeedsHealingPrediction(frame, self, settings),
            // Drain Touch prevents lethal damage independently of HP absorption. Its trigger requires low HP and a threat.
            PhantomTrigger.Vampire => false,
            _ => false
        };
    }

    private static bool AttackCondition(uint id, in EntitySnapshot target, float gap, PhantomActionPolicy policy)
    {
        // 限制踢击位移距离，避免对远处敌人突进。偷盗留到敌人低血量时使用。
        return id switch
        {
            41595 => gap <= 5,
            41606 => policy[OnlyBoss] == 0 || target.IsBoss == true,
            41645 => FrameQuery.HpPercent(target) <= 30,
            _ => true
        };
    }

    private static bool NeedsHealingPrediction(in CombatFrame frame, in EntitySnapshot self, DutyActionSettings settings)
    {
        var blessing = OccultCrescentCatalog.Actions[41639];
        return settings.IsActionEnabled(blessing.Id)
            && PartyNeedsRecovery(frame, self, blessing.Parameter, blessing.Policy(settings)[HpAtMost]);
    }

    private static bool CanStartPrediction(in CombatFrame frame, in EntitySnapshot self, DutyActionSettings settings,
        float gap, int? hp)
    {
        if (NeedsHealingPrediction(frame, self, settings))
            return true;
        foreach (var id in OffensivePredictions)
        {
            if (!settings.IsActionEnabled(id))
                continue;
            var card = OccultCrescentCatalog.Actions[id];
            if (gap <= card.Parameter && (id != 41640 || hp >= StarfallMinimumHp && !IsThreatened(frame, self)))
                return true;
        }
        return false;
    }

    public ResolvedActionTarget? SelectMitigationTarget(in CombatFrame frame, PhantomAction rule, MitigationRequest request)
    {
        if (rule.Mitigation == PhantomMitigation.None
            || rule.DamageType is { } required && (request.EnemyActionId == 0 || data?.GetActionDamageType(request.EnemyActionId) != required))
            return null;

        var playerId = frame.Player.ObjectId;
        var recipientId = request.TargetObjectId;
        var buster = recipientId != 0;
        if (!buster)
            recipientId = request.MarkerKind is DamageMarkerKind.Stack or DamageMarkerKind.MultiHitStack
                && DamageMarkerTracker.IsPartyRecipient(frame, request.MarkerTargetObjectId) ? request.MarkerTargetObjectId
                : playerId;
        if (!TargetSelection.TryFindEntity(frame, recipientId, out var recipient) || recipient.IsDead != false)
            return null;

        var untilImpactMs = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (HasStatus(frame, rule.Mitigation == PhantomMitigation.Self ? playerId : recipientId, rule.Parameter, untilImpactMs))
            return null;

        switch (rule.Mitigation)
        {
            case PhantomMitigation.Ally:
                if (rule.Trigger == PhantomTrigger.EmergencyGuard && (!buster || rule.Id == 41644 && recipientId == playerId))
                    return null;
                return Lock(recipient);
            case PhantomMitigation.Self when buster && recipientId != playerId:
                return null;
            case PhantomMitigation.Party when recipientId != playerId
                && !Within(frame.Player.PositionYalms, recipient.PositionYalms, rule.MitigationRadius):
                return null;
            case PhantomMitigation.Counterattack:
                // 魔跳跃的减伤只有两秒，等到近命中时再对施法者出招。
                if (buster && recipientId != playerId || untilImpactMs > 1850)
                    return null;
                var enemy = request.CasterObjectId == 0 ? CurrentEnemy(frame)
                    : TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster) ? caster : (EntitySnapshot?)null;
                return enemy is { IsHostile: true, IsDead: false } hostile ? Lock(hostile) : null;
            default:
                return TargetSelection.TryFindEntity(frame, playerId, out var self) ? Lock(self) : null;
        }
    }

    private ResolvedActionTarget? SelectRaiseTarget(in CombatFrame frame, PhantomAction rule, RaiseTargetScope raiseScope)
    {
        ResolvedActionTarget? best = null;
        var bestScore = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.ObjectId == frame.Player.ObjectId
                || member.IsDead != true || member.IsTargetable == false
                || !TargetSelection.TryFindEntity(frame, member.ObjectId, out var entity)
                || !ActionTargetResolver.IsDeadPartyPlayer(frame, entity))
                continue;
            var score = ActionTargetResolver.RaiseTargetPriority(member.Role ?? entity.Role, RaiseTargetScope.PartyOnly);
            if (score >= bestScore || ResolveRaiseCandidate(frame, rule, entity) is not { } resolved)
                continue;
            best = resolved;
            bestScore = score;
        }

        if (raiseScope != RaiseTargetScope.PartyOnly)
        {
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (!ActionTargetResolver.IsDeadFriendlyPlayer(frame, entity))
                    continue;
                var group = entity.IsAllianceMember ? RaiseTargetScope.PartyAndAlliance : RaiseTargetScope.AllPlayers;
                var score = ActionTargetResolver.RaiseTargetPriority(entity.Role, group);
                if (group > raiseScope || score >= bestScore
                    || ResolveRaiseCandidate(frame, rule, entity) is not { } resolved)
                    continue;
                best = resolved;
                bestScore = score;
            }
        }

        return best;
    }

    private ResolvedActionTarget? ResolveRaiseCandidate(in CombatFrame frame, PhantomAction rule, in EntitySnapshot entity)
    {
        var id = entity.ObjectId;
        if (HasStatus(frame, id, RaisePending) || HasStatus(frame, id, RaisePendingSpecial) || HasStatus(frame, id, CannotBeRaised)
            || FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance || distance > 30
            || Lock(entity) is not { } frozen || actions.CheckActionRange(rule.Id, frozen) != ActionRangeCheck.Ok)
            return null;
        return actions.IsReadyOnTarget(rule.Id, id)
            || rule.IsGcd && actions.CanQueueGcd(rule.Id, actions.GetCooldownMs(rule.Id), id) ? frozen : null;
    }

    private ResolvedActionTarget? SelectAlly(in CombatFrame frame, PhantomAction rule, in EntitySnapshot self, PhantomActionPolicy policy)
    {
        ResolvedActionTarget? best = null;
        var bestScore = int.MaxValue;
        var selfOnly = policy[SelfOnly] != 0;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            var isSelf = entity.ObjectId == self.ObjectId;
            if (entity.IsTargetable != true || entity.IsDead != false
                || !isSelf && (entity.Category != CombatEntityCategory.PartyMember || selfOnly)
                || isSelf && rule.Id == 41644)
                continue;
            if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance || distance > 30)
                continue;
            var score = AllyScore(frame, rule, entity, policy);
            if (score >= bestScore)
                continue;
            if (Lock(entity) is not { } frozen || actions.CheckActionRange(rule.Id, frozen) != ActionRangeCheck.Ok)
                continue;
            best = frozen;
            bestScore = score;
        }
        return best;
    }

    private static int AllyScore(in CombatFrame frame, PhantomAction rule, in EntitySnapshot entity, PhantomActionPolicy policy)
    {
        var id = entity.ObjectId;
        var hp = FrameQuery.HpPercent(entity) ?? 101;
        var mp = FrameQuery.MpPercent(entity) ?? 101;
        var parameter = rule.Parameter;
        return rule.Trigger switch
        {
            PhantomTrigger.Heal when hp <= policy[HpAtMost] => hp,
            PhantomTrigger.ManaHeal when mp <= policy[MpAtMost] => mp,
            PhantomTrigger.Cleanse when !HasStatus(frame, id, parameter) && FrameQuery.HasDispellableDebuff(frame, id) => hp,
            PhantomTrigger.DelayedHeal when !HasStatus(frame, id, parameter) && IsThreatened(frame, entity) => hp,
            PhantomTrigger.AreaHealTarget when PartyNeedsRecovery(frame, entity, parameter, policy[HpAtMost]) => hp,
            PhantomTrigger.ThreatenedAlly when !HasStatus(frame, id, parameter) && IsThreatened(frame, entity) => hp,
            PhantomTrigger.EmergencyGuard when hp <= 35 && !HasStatus(frame, id, parameter) && IsThreatened(frame, entity) => hp,
            _ => int.MaxValue
        };
    }

    private static EntitySnapshot? CurrentEnemy(in CombatFrame frame) =>
        frame.CurrentTarget.ObjectId is { } id && TargetSelection.TryFindEntity(frame, id, out var target)
            && target is { IsHostile: true, IsTargetable: true, IsDead: false, IsDummy: not true } ? target : null;

    private static bool IsThreatened(in CombatFrame frame, in EntitySnapshot ally)
    {
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not { IsHostile: true, IsDead: false, InCombat: true })
                continue;
            if (enemy.CastTargetObjectId == ally.ObjectId && enemy.CastRemainingMs is > 0 and <= 5000
                || enemy.CurrentTargetObjectId == ally.ObjectId && Within(enemy.PositionYalms, ally.PositionYalms, 8))
                return true;
        }
        return false;
    }

    private static bool PartyUnderThreat(in CombatFrame frame, in EntitySnapshot self)
    {
        if (IsThreatened(frame, self))
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.IsDead == false && Within(member.PositionYalms, self.PositionYalms, 20)
                && TargetSelection.TryFindEntity(frame, member.ObjectId, out var entity) && IsThreatened(frame, entity))
                return true;
        return false;
    }

    private static bool PartyNeedsRecovery(in CombatFrame frame, in EntitySnapshot center, float radius, int hpThreshold, int? mpThreshold = null)
    {
        var player = frame.Player;
        if (Within(player.PositionYalms, center.PositionYalms, radius)
            && (FrameQuery.HpPercent(player) <= hpThreshold || FrameQuery.MpPercent(player) <= mpThreshold))
            return true;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.IsDead == false && Within(member.PositionYalms, center.PositionYalms, radius)
                && (FrameQuery.HpPercent(member) <= hpThreshold || FrameQuery.MpPercent(member) <= mpThreshold))
                return true;
        return false;
    }

    private static bool HasKnownWeakness(in CombatFrame frame, ulong id)
        => HasStatus(frame, id, (uint)PhantomWeakness.Fire) || HasStatus(frame, id, (uint)PhantomWeakness.Ice)
            || HasStatus(frame, id, (uint)PhantomWeakness.Lightning) || HasStatus(frame, id, (uint)PhantomWeakness.Wind);

    private static bool HasStatus(in CombatFrame frame, ulong id, uint status, long minimumMs = 0)
        => status != 0 && FrameQuery.Status(frame, id, status) is { } value
            && (value.RemainingMs is not { } remaining || remaining > minimumMs);

    private static bool NearTrapControl(in CombatFrame frame, float range)
    {
        foreach (ref readonly var entity in frame.Entities.Span)
            if (entity.DataId is >= 2014563 and <= 2014566 or 2014573 or 2014574
                && Within(frame.Player.PositionYalms, entity.PositionYalms, range))
                return true;
        return false;
    }

    private static bool Within(Vector3? left, Vector3? right, float range) =>
        left is { } a && right is { } b && Vector3.DistanceSquared(a, b) <= range * range;

    private static ResolvedActionTarget? Lock(in EntitySnapshot entity) =>
        entity.ObjectId != 0 && entity.IsTargetable == true ? ActionTargetResolver.FreezeEntity(entity) : null;
}
