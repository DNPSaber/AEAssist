using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.Actions;

// 所有常规复活法术共享目标筛选、瞬发准备和读条条件。
internal sealed class FrameworkRaiseDecision(CombatRoutineSettings settings, IMemApiAction actions,
    DutyActionSettings? dutyActions = null, IMemApiDuty? duty = null)
{
    private const uint Swiftcast = 7561;
    private const uint ThinAir = 7430;
    private const uint VariantRaiseII = 29734;
    private const uint RaisePendingStatus = 148;
    private const uint SwiftcastStatus = 167;
    private const uint ResurrectionRestrictedStatus = 3380;
    private const uint ThinAirStatus = 1217;
    private const uint DualcastStatus = 1249;
    private const int EmergencyHp = 35;
    private const int StableHp = 55;
    private const long StatusLandingMs = 1000;
    private static readonly ActionCatalogKey RaiseKey = new("host.action.raise");
    private static readonly ActionCatalogKey SwiftcastKey = new("host.action.raise.swiftcast");
    private static readonly ActionCatalogKey ThinAirKey = new("host.action.raise.thin-air");
    private long _retryAtMs = long.MinValue;

    public static bool OwnsKey(ActionCatalogKey key) => key == RaiseKey || key == SwiftcastKey || key == ThinAirKey;
    public static bool IsRaise(ActionCatalogKey key) => key == RaiseKey;
    public void DelayRetryUntil(long atMs) => _retryAtMs = atMs;

    public FrameworkActionChoice? Select(in CombatFrame frame, bool canUseOgcd, out bool holdFrame, bool holdCasts = false,
        bool acrUsesSwiftcast = false)
    {
        holdFrame = false;
        var window = frame.ExecutionWindow;
        if (!settings.AutoRaise || frame.Header.SampledAtMs < _retryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { JobId: { } job, IsDead: false }
            || (!window.CanSubmitGcd && !canUseOgcd)
            || FrameQuery.RecentlyUsedAction(frame, RaiseKey, StatusLandingMs))
            return null;

        var normalRaiseId = ActionFor(job);
        var resurrectionRestricted = HasStatus(frame, frame.Player.ObjectId, ResurrectionRestrictedStatus);
        var normalRaiseAllowed = normalRaiseId != 0 && Learned(normalRaiseId)
            && !resurrectionRestricted;
        var hasVariantRaise = TrySelectVariantRaise(resurrectionRestricted, out var variantRaiseId);
        var variantRaise = false;
        uint raiseId;
        if (hasVariantRaise && (variantRaiseId == VariantRaiseII || !normalRaiseAllowed))
        {
            raiseId = variantRaiseId;
            variantRaise = true;
        }
        else if (normalRaiseAllowed)
            raiseId = normalRaiseId;
        else
            return null;

        var gcdRemaining = window.GcdRemainingMs ?? 0;
        var cooldown = actions.GetCooldownMs(raiseId);
        if (!(cooldown <= gcdRemaining + 1))
            return null;

        var range = actions.GetActionRange(raiseId);
        if (!PartyHealthy(frame, range, EmergencyHp))
            return null;

        var self = frame.Player.ObjectId;
        var variantSwiftcastAllowed = variantRaise && dutyActions is { VariantRaiseUseSwiftcast: true }
            && !acrUsesSwiftcast;
        // 不再替 ACR 或玩家消耗已经挂上的即刻咏唱；等它被正常消耗后再继续硬读条。
        if (variantRaise && !variantSwiftcastAllowed && HasStatus(frame, self, SwiftcastStatus))
            return null;
        var instant = variantRaise
            ? variantSwiftcastAllowed && HasStatus(frame, self, SwiftcastStatus)
            : HasStatus(frame, self, SwiftcastStatus) || (job == JobId.RedMage && HasStatus(frame, self, DualcastStatus));
        var thinAir = !variantRaise && job == JobId.WhiteMage && HasStatus(frame, self, ThinAirStatus);
        var swiftReady = !instant && Ready(Swiftcast) && (!variantRaise || variantSwiftcastAllowed);
        var allowHardcast = variantRaise ? dutyActions?.VariantRaiseAllowHardcast == true : settings.AllowHardcastRaise;
        var hardcast = allowHardcast && !holdCasts && frame.Player.IsMoving == false && PartyHealthy(frame, range, StableHp);
        var enoughMp = actions.IsResourceSufficient(raiseId);

        var waitingForPreparation = (!instant && FrameQuery.RecentlyUsedAction(frame, SwiftcastKey, StatusLandingMs))
            || (!variantRaise && job == JobId.WhiteMage && !thinAir && FrameQuery.RecentlyUsedAction(frame, ThinAirKey, StatusLandingMs));
        var preparation = waitingForPreparation || !canUseOgcd
            ? null : ChoosePreparation(job, thinAir, instant, swiftReady, hardcast, enoughMp, variantRaise);
        var castNow = !waitingForPreparation && preparation is null && window.CanSubmitGcd
            && enoughMp && (instant || (hardcast && !swiftReady));
        // 准备状态还在落地，或无中生有要留给即刻咏唱后的复活时，暂缓输出 GCD。
        var preserveGcd = window.CanSubmitGcd && (waitingForPreparation || (!variantRaise && thinAir && swiftReady));
        if ((!castNow && preparation is null && !preserveGcd)
            || ChooseTarget(frame, raiseId, range, castNow ? cooldown : null) is not { } target)
            return null;

        if (castNow)
            return new(new(RaiseKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(target.ObjectId), Source: "host.action"),
                raiseId, instant ? 0 : actions.GetCastTimeMs(raiseId), target);

        holdFrame = preparation is null && preserveGcd;
        return preparation;
    }

    private FrameworkActionChoice? ChoosePreparation(JobId job, bool thinAir, bool instant, bool swiftReady, bool hardcast,
        bool enoughMp, bool variantRaise)
    {
        if (!variantRaise && job == JobId.WhiteMage && !thinAir && (instant || swiftReady || hardcast) && Ready(ThinAir))
            return Preparation(ThinAirKey, ThinAir);
        return swiftReady && enoughMp ? Preparation(SwiftcastKey, Swiftcast) : null;
    }

    // 特殊迷宫探索的多变复活：只读取当前槽位里实际存在的复活动作。
    // 目标选择、读条/即刻与射程继续复用常规复活流程。
    private bool TrySelectVariantRaise(bool resurrectionRestricted, out uint raiseId)
    {
        raiseId = 0;
        if (duty?.InVariantCriterionDungeon() != true
            || dutyActions is not { AutoUseVariantActions: true } variantSettings)
            return false;

        var active = actions.ReadPhantomActions();
        var fallbackId = 0u;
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
            if (!rule.TargetsDead || !variantSettings.IsVariantActionEnabled(rule.SettingsId))
                continue;
            if (rule.Kind == VariantActionKind.RaiseIi)
            {
                // 异闻的复活 II 每场限一次，默认不自动消耗。
                if (!variantSettings.VariantRaiseUseLimitedRaiseII)
                    continue;
                raiseId = actionId;
                return true;
            }
            // 无法复活（3380）时只有复活 II 可用。
            if (resurrectionRestricted)
                continue;
            if (fallbackId == 0)
                fallbackId = actionId;
        }
        raiseId = fallbackId;
        return raiseId != 0;
    }

    private static uint ActionFor(JobId job) =>
        JobCatalog.For(job)?.Client.RaiseActionId ?? job switch
        {
            JobId.Conjurer => 125u, // 复活
            JobId.Arcanist => 173u, // 复生
            _ => 0u
        };

    private ResolvedActionTarget? ChooseTarget(in CombatFrame frame, uint raiseId, float range, float? castingCooldown)
    {
        var scope = settings.EffectiveRaiseScope;
        ResolvedActionTarget? target = null;
        var bestPriority = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            var priority = Priority(member.Role, RaiseTargetScope.PartyOnly);
            if (priority >= bestPriority || member.ObjectId == 0 || member.ObjectId == frame.Player.ObjectId
                || member is not { IsDead: true, IsTargetable: true }
                || !TargetSelection.TryFindEntity(frame, member.ObjectId, out var entity)
                || !IsDeadPartyPlayer(frame, entity)
                || ResolveCandidate(frame, entity, raiseId, range, castingCooldown) is not { } resolved)
                continue;
            bestPriority = priority;
            target = resolved;
        }

        if (scope != RaiseTargetScope.PartyOnly)
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (!IsDeadFriendlyPlayer(frame, entity))
                    continue;
                var group = entity.IsAllianceMember ? RaiseTargetScope.PartyAndAlliance : RaiseTargetScope.AllPlayers;
                var priority = Priority(entity.Role, group);
                if (group > scope || priority >= bestPriority
                    || ResolveCandidate(frame, entity, raiseId, range, castingCooldown) is not { } resolved)
                    continue;
                bestPriority = priority;
                target = resolved;
            }

        return target;
    }

    // 治疗、坦克、其他职能的顺序保持一致；同职能优先小队，再团队。
    private static int Priority(JobRole? role, RaiseTargetScope group) =>
        3 * (role switch { JobRole.Healer => 0, JobRole.Tank => 1, _ => 2 }) + (int)group;

    internal static bool AllowsTarget(in CombatFrame frame, in EntitySnapshot entity, RaiseTargetScope scope) =>
        IsDeadPartyPlayer(frame, entity)
        || (scope != RaiseTargetScope.PartyOnly && IsDeadFriendlyPlayer(frame, entity)
            && (entity.IsAllianceMember || scope == RaiseTargetScope.AllPlayers));

    private static bool IsDeadFriendlyPlayer(in CombatFrame frame, in EntitySnapshot entity) =>
        entity.ObjectId != 0 && entity.ObjectId != frame.Player.ObjectId
        && entity is { Category: CombatEntityCategory.Friendly, IsPlayerCharacter: true, IsTargetable: true, IsDead: true, IsHostile: false };

    private static bool IsDeadPartyPlayer(in CombatFrame frame, in EntitySnapshot entity) =>
        entity.IsPlayerCharacter != false && ActionTargetResolver.IsDeadPartyMember(frame, entity);

    private ResolvedActionTarget? ResolveCandidate(in CombatFrame frame, in EntitySnapshot entity, uint raiseId, float range, float? castingCooldown)
    {
        if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance || !(distance <= range)
            || HasStatus(frame, entity.ObjectId, RaisePendingStatus))
            return null;
        var target = ActionTargetResolver.FreezeEntity(entity);
        return actions.CheckActionRange(raiseId, target) == ActionRangeCheck.Ok
            && (castingCooldown is null || actions.IsReadyOnTarget(raiseId, entity.ObjectId)
                || actions.CanQueueGcd(raiseId, castingCooldown.Value, entity.ObjectId)) ? target : null;
    }

    private static bool PartyHealthy(in CombatFrame frame, float range, int minimumHp)
    {
        if (FrameQuery.HpPercent(frame.Player) is not { } hp || hp < minimumHp)
            return false;
        foreach (ref readonly var member in frame.Party.Span)
            if (member is { IsDead: false, IsTargetable: true }
                && FrameQuery.HitboxDistanceYalms(frame.Player, member) is { } distance && distance <= range
                && FrameQuery.HpPercent(member) is { } memberHp && memberHp < minimumHp)
                return false;
        return true;
    }

    private bool Learned(uint actionId) => actions.IsLevelEnough(actionId) && actions.IsUnlocked(actionId);
    private bool Ready(uint actionId) => Learned(actionId) && actions.IsReady(actionId);

    private static bool HasStatus(in CombatFrame frame, ulong target, uint id) =>
        FrameQuery.Status(frame, target, id) is { } status && (status.RemainingMs is null or > 0);

    private static FrameworkActionChoice Preparation(ActionCatalogKey key, uint id) =>
        new(new(key, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.Self, Source: "host.action"), id);
}
