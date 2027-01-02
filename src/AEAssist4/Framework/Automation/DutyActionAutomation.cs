using AEAssist4.Actions;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using ActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using static AEAssist4.Config.PhantomActionOption;

namespace AEAssist4.Framework.Automation;

// 副本技能的候选选择与提交复核。由战斗调度器调用，沿用同一条游戏动作提交链。
internal sealed class DutyActionAutomation(Configuration configuration, IMemApiAction actions, IMemApiData? data,
    IMemApiDuty? duty = null)
{
    public const string KeyPrefix = "host.duty-action.";
    private const string Source = "host.duty-action";
    private const long RetryDelayMs = 1500;

    private readonly OccultCrescentActionRules _occultCrescent = new(actions, data);
    private readonly VariantDungeonActionAutomation _variantDungeon = new(configuration, actions, duty);
    private readonly Dictionary<uint, long> _retryAt = new();

    public static bool OwnsKey(ActionCatalogKey key) => key.Value?.StartsWith(KeyPrefix, StringComparison.Ordinal) == true;

    public void Reset()
    {
        _retryAt.Clear();
        _occultCrescent.Reset();
        _variantDungeon.Reset();
    }

    public void NoteFailure(uint actionId, long nowMs)
    {
        _retryAt[actionId] = nowMs + RetryDelayMs;
        _variantDungeon.NoteFailure(actionId, nowMs);
    }

    public bool IsMitigationEnabled(in CombatFrame frame)
    {
        if (OccultCrescentActionRules.InOccultCrescent(frame.Header.TerritoryId)
            && configuration.DutyActions is { AutoUseOccultCrescentActions: true } settings)
            foreach (var action in OccultCrescentCatalog.Actions.Values)
                if (action.Mitigation != PhantomMitigation.None && settings.IsActionEnabled(action.Id, action.OptInOnly))
                    return true;
        return _variantDungeon.IsMitigationEnabled();
    }

    public DutyActionChoice? Select(in CombatFrame frame, bool gcdOpen, bool ogcdOpen, float gcdRemainingMs, Func<uint, bool> pending,
        MitigationRequest? damage = null, CastSubmissionGate castGate = default)
    {
        if ((!gcdOpen && !ogcdOpen) || frame.Player.IsDead != false || frame.Encounter.CountdownRemainingMs is >= 0
            || actions.ReadActionQueue() is { ActionId: > 0 })
            return null;

        if (_variantDungeon.InDungeon
            && configuration.DutyActions is { AutoUseVariantActions: true })
            return _variantDungeon.Select(frame, gcdOpen, ogcdOpen, pending, damage, castGate);

        if (configuration.DutyActions is not { AutoUseOccultCrescentActions: true } settings
            || !OccultCrescentActionRules.InOccultCrescent(frame.Header.TerritoryId))
            return null;

        var active = _occultCrescent.ReadActions(frame);
        DutyActionChoice? best = null;
        var bestRank = (Priority: int.MinValue, WeaknessPotency: 0);
        var gcdWaitMs = (long)Math.Ceiling(Math.Max(0, gcdRemainingMs));
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var id = active[index];
            if (!OccultCrescentCatalog.Actions.TryGetValue(id, out var rule)
                || rule.HandledByRaise
                || !settings.IsActionEnabled(id, rule.OptInOnly)
                || rule.IsRisky
                || (rule.IsGcd ? !gcdOpen : !ogcdOpen) || pending(id)
                || _retryAt.TryGetValue(id, out var retryAt) && frame.Header.SampledAtMs < retryAt)
                continue;

            var policy = rule.Policy(settings);
            var repeatMs = rule.MinimumIntervalMs;
            if (repeatMs > 0 && FrameQuery.RecentlyUsedAction(frame, rule.Key, repeatMs))
                continue;

            if (damage is null && rule.IsGcd && rule.Trigger is PhantomTrigger.Attack or PhantomTrigger.HpCostAttack
                && WouldBreakCombo(frame))
                continue;
            var selected = damage is { } incoming ? _occultCrescent.SelectMitigationTarget(frame, rule, incoming)
                : _occultCrescent.SelectTarget(frame, rule, settings, policy);
            if (selected is not { } proposed)
                continue;
            var castTime = actions.GetCastTimeMs(id);
            var kind = rule.IsGcd ? ActionKind.Gcd : ActionKind.Ogcd;
            if (castGate.Blocks(kind, castTime, rule.Key, id)
                || castTime > 0 && (frame.Player.IsMoving != false || policy[OnlyInstant] != 0))
                continue;
            var applicationDelayMs = castTime + (rule.IsGcd ? gcdWaitMs : 0);
            long? deadline = null;
            if (damage is { } request)
            {
                var now = frame.Header.SampledAtMs;
                deadline = IncomingDamageMitigation.Deadline(request) - applicationDelayMs;
                // 较长的咏唱需要提前开始；瞬发仍使用常规减伤窗口。
                if (deadline <= now || request.ImpactAtMs - now > Math.Max(IncomingDamageMitigation.LeadMs, applicationDelayMs + 1000))
                    continue;
            }
            var rank = OccultCrescentActionRules.Rank(frame, rule, proposed, applicationDelayMs);
            if (rank.CompareTo(bestRank) <= 0)
                continue;

            if (!CanSubmit(rule, proposed))
                continue;

            var intentTarget = proposed.ObjectId == frame.Player.ObjectId ? ActionTarget.Self : ActionTarget.ForObjectId(proposed.ObjectId);
            var intent = new ActionIntent(rule.Key, kind,
                rule.IsGcd ? ActionLane.Gcd : ActionLane.Ogcd, intentTarget, DeadlineMs: deadline, Source: Source);
            best = new(intent, id, castTime, proposed);
            bestRank = rank;
        }
        return best;
    }

    public DutyActionChoice? SelectAfterRotation(in CombatFrame frame, bool ogcdOpen, Func<uint, bool> pending,
        CastSubmissionGate castGate)
        => _variantDungeon.SelectAfterRotation(frame, ogcdOpen, pending, castGate);

    public ErrorCode Validate(in CombatFrame frame, ActionCatalogKey key, uint id, ResolvedActionTarget target,
        ICombatFrameSnapshotSource source)
    {
        if (OccultCrescentCatalog.Actions.ContainsKey(id))
            return ValidateOccult(frame, key, id, target, source);
        if (VariantActionCatalog.TryGet(id, out _))
            return _variantDungeon.Validate(frame, key, id, target, source);
        return ErrorCode.ActionUnavailable;
    }

    public ErrorCode ValidateOccultRaise(in CombatFrame frame, uint id, ResolvedActionTarget target,
        ICombatFrameSnapshotSource source)
    {
        if (!OccultCrescentCatalog.Actions.TryGetValue(id, out var rule) || !rule.TargetsDead)
            return ErrorCode.ActionUnavailable;
        return ValidateOccultCore(frame, rule, target, source);
    }

    private ErrorCode ValidateOccult(in CombatFrame frame, ActionCatalogKey key, uint id, ResolvedActionTarget target,
        ICombatFrameSnapshotSource source)
    {
        if (!OccultCrescentCatalog.Actions.TryGetValue(id, out var rule) || key != rule.Key)
            return ErrorCode.ActionUnavailable;
        return ValidateOccultCore(frame, rule, target, source);
    }

    private ErrorCode ValidateOccultCore(in CombatFrame frame, PhantomAction rule, ResolvedActionTarget target,
        ICombatFrameSnapshotSource source)
    {
        var id = rule.Id;
        if (!OccultCrescentActionRules.InOccultCrescent(frame.Header.TerritoryId)
            || configuration.DutyActions is not { AutoUseOccultCrescentActions: true } settings
            || !settings.IsActionEnabled(id, rule.OptInOnly)
            || rule.TargetsDead && !configuration.CombatRoutine.AutoRaise)
            return ErrorCode.ActionUnavailable;
        var active = _occultCrescent.ReadActions(frame);
        ReadOnlySpan<uint> activeIds = active;
        if (!activeIds.Contains(id))
            return ErrorCode.ActionUnavailable;
        // 复用框架帧来源复查目标身份与存活情况，再由游戏校验射程。
        if (target.Kind != ResolvedActionTargetKind.ObjectId
            || !source.TryReadLiveEntity(target.ObjectId, out var live) || live.IsTargetable != true
            || live.IsDead != rule.TargetsDead || live.DataId != target.FrozenDataId
            || TargetsInvincibleEnemy(frame, live) && OccultCrescentActionRules.RequiresDamageableEnemy(frame, rule, settings)
            || rule.TargetsDead && !ActionTargetResolver.AllowsRaiseTarget(frame, live, configuration.CombatRoutine.EffectiveRaiseScope)
            || rule.TargetsDead && (FrameworkRaiseDecision.HasPendingRaiseStatus(frame, live.ObjectId)
                || FrameworkRaiseDecision.HasCannotBeRaisedStatus(frame, live.ObjectId)))
            return ErrorCode.TargetUnavailable;
        return CanSubmit(rule, target) ? ErrorCode.None : ErrorCode.ActionUnavailable;
    }

    // Native live reads do not include the frame's status projection. Self-cast attacks use the current enemy.
    internal static bool TargetsInvincibleEnemy(in CombatFrame frame, in EntitySnapshot live)
    {
        var id = live.ObjectId == frame.Player.ObjectId ? frame.CurrentTarget.ObjectId : live.ObjectId;
        return live.IsInvincible || id is { } targetId
            && TargetSelection.TryFindEntity(frame, targetId, out var target) && target.IsInvincible;
    }

    // 连击尚未收尾时插入 GCD 攻击类幻影技会清空连击进度，必须跳过；已到连击收尾技（动作表标 BreaksCombo）或没有连击时插入不损失任何连击。
    private static bool WouldBreakCombo(in CombatFrame frame)
    {
        if (frame.Player.Combo is not { LastActionId: > 0, RemainingMs: > 0 } combo)
            return false;
        if (frame.Player.JobId is not { } job || frame.Player.Level is not { } level
            || JobCatalog.For(job)?.World is not { } world)
            return true;
        var specs = world.ActionsForLevel(level);
        for (var index = 0; index < specs.Count; index++)
        {
            var spec = specs[index];
            if (spec.ActionId == combo.LastActionId || spec.CanonicalId == combo.LastActionId)
                return !spec.BreaksCombo;
        }
        return true;
    }

    private bool CanSubmit(PhantomAction rule, in ResolvedActionTarget target) =>
        actions.CheckActionRange(rule.Id, target) == ActionRangeCheck.Ok
        && (actions.IsReadyOnTarget(rule.Id, target.ObjectId)
            || rule.IsGcd && actions.CanQueueGcd(rule.Id, actions.GetCooldownMs(rule.Id), target.ObjectId));
}
