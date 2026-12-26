using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using ActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.Framework.Automation;

// 特殊迷宫探索（V&C Dungeon）的多变技能选择。
// 复活由 FrameworkRaiseDecision 统一处理；锐眼追击只在 ACR 本帧没有动作后补位。
internal sealed class VariantDungeonActionAutomation(Configuration configuration, IMemApiAction actions, IMemApiDuty? duty)
{
    private const string Source = "host.duty-action";
    private const long RetryDelayMs = 1500;
    // 多变铁壁（29733/33864/46941）的减伤状态；不是坦克职能那招普通铁壁（7531，状态 71）。
    private const uint RampartStatusId = 3360;
    private const uint SpiritDartStatusId = 3359;
    private const long RampartRefreshWindowMs = 2000;

    private readonly Dictionary<uint, long> _retryAt = new();

    public bool InDungeon => duty?.InVariantCriterionDungeon() == true;

    public void Reset() => _retryAt.Clear();

    public void NoteFailure(uint actionId, long nowMs) => _retryAt[actionId] = nowMs + RetryDelayMs;

    public bool IsMitigationEnabled()
    {
        if (!InDungeon || configuration.DutyActions is not { AutoUseVariantActions: true } settings
            || !settings.VariantRampartUseOnAoe
            || !VariantActionCatalog.TryGet(29733, out var rampart)
            || !settings.IsVariantActionEnabled(rampart.SettingsId))
            return false;
        return HasActiveAction(VariantActionKind.Rampart);
    }

    public DutyActionChoice? Select(in CombatFrame frame, bool gcdOpen, bool ogcdOpen, Func<uint, bool> pending,
        MitigationRequest? damage, CastSubmissionGate castGate)
    {
        if (!InDungeon || (!gcdOpen && !ogcdOpen) || frame.Player.IsDead != false || frame.Player.InCombat != true
            || frame.Encounter.CountdownRemainingMs is >= 0
            || configuration.DutyActions is not { AutoUseVariantActions: true } settings
            || actions.ReadActionQueue() is { ActionId: > 0 })
            return null;

        var active = actions.ReadPhantomActions();
        var hasBest = false;
        var best = default(VariantActionInfo);
        var bestTarget = default(ResolvedActionTarget);
        var bestCastTimeMs = 0L;
        var bestPriority = int.MinValue;

        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var rawId = active[index];
            if (rawId == 0)
                continue;

            var actionId = actions.CheckActionChange(rawId);
            if (!VariantActionCatalog.TryGet(actionId, out var rule))
            {
                actionId = rawId;
                if (!VariantActionCatalog.TryGet(actionId, out rule))
                    continue;
            }

            if (rule.HandledByRaise || rule.AfterRotation
                || !settings.IsVariantActionEnabled(rule.SettingsId) || pending(actionId)
                || _retryAt.TryGetValue(actionId, out var retryAt) && frame.Header.SampledAtMs < retryAt
                || (rule.IsGcd ? !gcdOpen : !ogcdOpen))
                continue;

            var selected = SelectTarget(frame, rule, actionId, settings);
            if (selected is not { } target)
                continue;
            if (!ShouldUse(frame, rule, settings, damage))
                continue;

            var castTimeMs = actions.GetCastTimeMs(actionId);
            if (castTimeMs > 0 && frame.Player.IsMoving != false)
                continue;

            var kind = rule.IsGcd ? ActionKind.Gcd : ActionKind.Ogcd;
            if (castGate.Blocks(kind, castTimeMs, rule.Key, actionId) || !CanSubmit(rule, actionId, target))
                continue;

            var priority = PriorityOf(rule.Kind, damage is not null);
            if (hasBest && priority <= bestPriority)
                continue;

            hasBest = true;
            best = rule;
            bestTarget = target;
            bestCastTimeMs = castTimeMs;
            bestPriority = priority;
        }

        if (!hasBest)
            return null;

        var deadline = damage is { } mitigation ? IncomingDamageMitigation.Deadline(mitigation) : (long?)null;
        var intent = new ActionIntent(
            best.Key,
            best.IsGcd ? ActionKind.Gcd : ActionKind.Ogcd,
            best.IsGcd ? ActionLane.Gcd : ActionLane.Ogcd,
            bestTarget.ObjectId == frame.Player.ObjectId ? ActionTarget.Self : ActionTarget.ForObjectId(bestTarget.ObjectId),
            DeadlineMs: deadline, Source: Source);
        return new DutyActionChoice(intent, best.ActionId, bestCastTimeMs, bestTarget);
    }

    // ACR 本帧没有选出动作时才会走到这里。锐眼追击作为纯伤害补位，不抢占循环和能力技队列。
    public DutyActionChoice? SelectAfterRotation(in CombatFrame frame, bool ogcdOpen, Func<uint, bool> pending,
        CastSubmissionGate castGate)
    {
        if (!InDungeon || !ogcdOpen || frame.Player.IsDead != false || frame.Player.InCombat != true
            || frame.Encounter.CountdownRemainingMs is >= 0
            || configuration.DutyActions is not { AutoUseVariantActions: true } settings
            || actions.ReadActionQueue() is { ActionId: > 0 })
            return null;

        var active = actions.ReadPhantomActions();
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var rawId = active[index];
            if (rawId == 0)
                continue;
            var actionId = actions.CheckActionChange(rawId);
            if (!VariantActionCatalog.TryGet(actionId, out var rule))
            {
                actionId = rawId;
                if (!VariantActionCatalog.TryGet(actionId, out rule))
                    continue;
            }

            if (!rule.AfterRotation || !settings.IsVariantActionEnabled(rule.SettingsId) || pending(actionId)
                || _retryAt.TryGetValue(actionId, out var retryAt) && frame.Header.SampledAtMs < retryAt)
                continue;

            var castTimeMs = actions.GetCastTimeMs(actionId);
            if (castTimeMs > 0 && frame.Player.IsMoving != false)
                continue;
            if (castGate.Blocks(ActionKind.Ogcd, castTimeMs, rule.Key, actionId))
                continue;

            var target = SelectCurrentEnemy(frame, actionId);
            if (target is not { } proposed || !CanSubmit(rule, actionId, proposed))
                continue;

            var intent = new ActionIntent(rule.Key, ActionKind.Ogcd, ActionLane.Ogcd,
                ActionTarget.ForObjectId(proposed.ObjectId), Source: Source);
            return new DutyActionChoice(intent, rule.ActionId, castTimeMs, proposed);
        }
        return null;
    }

    public ErrorCode Validate(in CombatFrame frame, ActionCatalogKey key, uint id, ResolvedActionTarget target,
        ICombatFrameSnapshotSource source)
    {
        if (!InDungeon || configuration.DutyActions is not { AutoUseVariantActions: true } settings
            || !VariantActionCatalog.TryGet(id, out var rule) || key != rule.Key
            || !settings.IsVariantActionEnabled(rule.SettingsId) || !IsActiveInSlots(id))
            return ErrorCode.ActionUnavailable;

        if (target.Kind != ResolvedActionTargetKind.ObjectId
            || !source.TryReadLiveEntity(target.ObjectId, out var live) || live.IsTargetable != true
            || live.IsDead != rule.TargetsDead || live.DataId != target.FrozenDataId)
            return ErrorCode.TargetUnavailable;

        if (rule.Kind == VariantActionKind.Cure)
        {
            if (live.ObjectId != frame.Player.ObjectId
                && (!settings.VariantCureAllowParty || live.Category != CombatEntityCategory.PartyMember))
                return ErrorCode.TargetUnavailable;
        }
        else if (rule.Kind == VariantActionKind.Rampart && live.ObjectId != frame.Player.ObjectId)
            return ErrorCode.TargetUnavailable;
        if (rule.Kind is VariantActionKind.SpiritDart or VariantActionKind.EagleEyeShot
            && (live.IsHostile != true || DutyActionAutomation.TargetsInvincibleEnemy(frame, live)))
            return ErrorCode.TargetUnavailable;
        if (rule.TargetsDead && !ActionTargetResolver.IsDeadPartyMember(frame, live))
            return ErrorCode.TargetUnavailable;

        return CanSubmit(rule, id, target) ? ErrorCode.None : ErrorCode.ActionUnavailable;
    }

    private static bool ShouldUse(in CombatFrame frame, VariantActionInfo rule, DutyActionSettings settings,
        MitigationRequest? damage)
    {
        if (rule.Kind == VariantActionKind.Rampart)
            return ShouldUseRampart(frame, settings, damage);

        if (damage is not null)
            return false;

        return rule.Kind switch
        {
            VariantActionKind.Cure => true,
            VariantActionKind.SpiritDart => ShouldRefreshSpiritDart(frame, settings.EffectiveVariantSpiritDartRemainingMs),
            _ => false
        };
    }

    // 来袭 AOE 或点名自己的死刑在开关开启时触发；坦克在无来袭提示时按小怪/首领状态轮转。
    // 自身血量阈值是额外可选条件（0 关闭）。
    private static bool ShouldUseRampart(in CombatFrame frame, DutyActionSettings settings, MitigationRequest? damage)
    {
        if (damage is { } incoming)
        {
            if (!settings.VariantRampartUseOnAoe
                || (incoming.TargetObjectId != 0 && incoming.TargetObjectId != frame.Player.ObjectId))
                return false;
            return true;
        }

        var threshold = settings.EffectiveVariantRampartHpPercent;
        if (threshold > 0 && FrameQuery.HpPercent(frame.Player) is { } hp && hp <= threshold)
            return true;

        if (frame.Player.Role != JobRole.Tank || !TryGetCurrentTarget(frame, out var target))
            return false;

        // 非首领目标：冷却好就补。
        if (target.IsBoss != true)
            return true;
        // 首领目标：状态快结束时补，而不是每个 AOE 都硬等。
        return !HasStatus(frame, frame.Player.ObjectId, RampartStatusId, RampartRefreshWindowMs);
    }

    private static bool TryGetCurrentTarget(in CombatFrame frame, out EntitySnapshot target)
    {
        target = default;
        return frame.CurrentTarget.ObjectId is { } objectId
            && TargetSelection.TryFindEntity(frame, objectId, out target)
            && target is { IsHostile: true, IsTargetable: true, IsDead: false };
    }

    private static bool ShouldRefreshSpiritDart(in CombatFrame frame, int remainingBelowMs)
    {
        if (frame.CurrentTarget.ObjectId is not { } targetId)
            return false;
        if (FrameQuery.Status(frame, targetId, SpiritDartStatusId) is not { } status)
            return true;
        return status.RemainingMs is not { } remaining || remaining < remainingBelowMs;
    }

    private ResolvedActionTarget? SelectTarget(in CombatFrame frame, VariantActionInfo rule, uint actionId,
        DutyActionSettings settings)
    {
        return rule.Kind switch
        {
            VariantActionKind.Rampart
                => TargetSelection.TryFindEntity(frame, frame.Player.ObjectId, out var self) ? Lock(frame, actionId, self) : null,
            VariantActionKind.Cure => SelectCureTarget(frame, actionId, settings),
            VariantActionKind.SpiritDart => SelectCurrentEnemy(frame, actionId),
            _ => null
        };
    }

    private ResolvedActionTarget? SelectCureTarget(in CombatFrame frame, uint actionId, DutyActionSettings settings)
    {
        var threshold = settings.EffectiveVariantCureHpPercent;
        var best = default(ResolvedActionTarget);
        var hasBest = false;
        var bestHp = int.MaxValue;
        var bestId = ulong.MaxValue;

        if (FrameQuery.HpPercent(frame.Player) is { } selfHp && selfHp <= threshold
            && TargetSelection.TryFindEntity(frame, frame.Player.ObjectId, out var self)
            && Lock(frame, actionId, self) is { } selfTarget)
        {
            best = selfTarget;
            bestHp = selfHp;
            bestId = frame.Player.ObjectId;
            hasBest = true;
        }

        if (!settings.VariantCureAllowParty)
            return hasBest ? best : null;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == frame.Player.ObjectId || member.IsDead != false || member.IsTargetable != true
                || FrameQuery.HpPercent(member) is not { } hp || hp > threshold
                || !TargetSelection.TryFindEntity(frame, member.ObjectId, out var entity)
                || entity is not { IsTargetable: true, IsDead: false }
                || Lock(frame, actionId, entity) is not { } target)
                continue;
            if (hasBest && (bestHp < hp || bestHp == hp && bestId <= member.ObjectId))
                continue;

            best = target;
            bestHp = hp;
            bestId = member.ObjectId;
            hasBest = true;
        }

        return hasBest ? best : null;
    }

    private ResolvedActionTarget? SelectCurrentEnemy(in CombatFrame frame, uint actionId)
    {
        if (frame.CurrentTarget.ObjectId is not { } targetId
            || !TargetSelection.TryFindEntity(frame, targetId, out var target)
            || target is not { IsHostile: true, IsTargetable: true, IsDead: false, InCombat: true, IsInvincible: false })
            return null;

        return Lock(frame, actionId, target);
    }

    private ResolvedActionTarget? Lock(in CombatFrame frame, uint actionId, in EntitySnapshot entity)
    {
        if (entity.ObjectId == 0 || entity.IsTargetable != true)
            return null;

        var frozen = ActionTargetResolver.FreezeEntity(entity);
        return actions.CheckActionRange(actionId, frozen) == ActionRangeCheck.Ok ? frozen : null;
    }

    private bool CanSubmit(VariantActionInfo rule, uint actionId, ResolvedActionTarget target) =>
        actions.CheckActionRange(actionId, target) == ActionRangeCheck.Ok
        && (actions.IsReadyOnTarget(actionId, target.ObjectId)
            || rule.IsGcd && actions.CanQueueGcd(actionId, actions.GetCooldownMs(actionId), target.ObjectId));

    private bool IsActiveInSlots(uint id)
    {
        var active = actions.ReadPhantomActions();
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var rawId = active[index];
            if (rawId == 0)
                continue;
            var actionId = actions.CheckActionChange(rawId);
            if (actionId == id
                || !VariantActionCatalog.TryGet(actionId, out _) && rawId == id)
                return true;
        }
        return false;
    }

    private bool HasActiveAction(VariantActionKind kind)
    {
        var active = actions.ReadPhantomActions();
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var rawId = active[index];
            if (rawId == 0)
                continue;
            var actionId = actions.CheckActionChange(rawId);
            if (!VariantActionCatalog.TryGet(actionId, out var rule))
            {
                actionId = rawId;
                if (!VariantActionCatalog.TryGet(actionId, out rule))
                    continue;
            }
            if (rule.Kind == kind)
                return true;
        }
        return false;
    }

    private static bool HasStatus(in CombatFrame frame, ulong objectId, uint statusId, long minimumRemainingMs = 0)
        => statusId != 0 && FrameQuery.Status(frame, objectId, statusId) is { } value
            && (value.RemainingMs is not { } remaining || remaining > minimumRemainingMs);

    private static int PriorityOf(VariantActionKind kind, bool incomingDamage) => incomingDamage
        ? kind == VariantActionKind.Rampart ? 200 : 0
        : kind switch
        {
            VariantActionKind.Rampart => 110,
            VariantActionKind.Cure => 100,
            VariantActionKind.SpiritDart => 90,
            _ => 0
        };
}
