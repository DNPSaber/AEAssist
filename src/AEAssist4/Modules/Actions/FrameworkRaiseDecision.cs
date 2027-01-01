using System.Collections.Frozen;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.Actions;

// 框架复活选择模式：区分全量、仅瞬发（含即刻/无中生有准备）与仅硬读条（治疗让位给 ACR 治疗/辅助后再补位）。
internal enum RaiseSelectionMode : byte
{
    All,
    InstantOnly,
    HardcastOnly
}

// 所有常规复活法术共享目标筛选、瞬发准备和读条条件。
internal sealed class FrameworkRaiseDecision(CombatRoutineSettings settings, IMemApiAction actions,
    DutyActionSettings? dutyActions = null, IMemApiDuty? duty = null)
{
    private const uint Swiftcast = 7561;
    private const uint ThinAir = 7430;
    private const uint VariantRaiseII = 29734;
    private const uint RaisePendingStatus = 148;
    private const uint RaisePendingSpecialStatus = 1140;
    private const uint CannotBeRaisedStatus = 4263;
    private const float DefaultOccultRaiseRange = 30f;
    private const uint SwiftcastStatus = 167;
    private const uint ResurrectionRestrictedStatus = 3380;
    private const uint ThinAirStatus = 1217;
    private const uint DualcastStatus = 1249;
    private const uint LivingDeadStatus = 810;
    private const uint WalkingDeadStatus = 811;
    private const uint DoomHealToFullStatus = 1769;
    private const int EmergencyHp = 35;
    private const int StableHp = 55;
    private const int HealerTankEmergencyHp = 45;
    private const int HealerCriticalGroupHp = 45;
    private const int HealerHardcastSelfHp = 60;
    private const int HealerHardcastTankHp = 65;
    private const int HealerHardcastAllyHp = 60;
    private const int HealerHardcastGroupHp = 70;
    private const int HealerHardcastLightPartyGroupHp = 65;
    private const int GroupHurtCount = 3;
    private const int LightPartyGroupHurtCount = 2;
    private const int HealerHardcastTankBusterMinTankHp = 85;
    private const int HealerHardcastRaidwideMinAllyHp = 75;
    private const int HealerHardcastRaidwideSafeHp = 85;
    private const long MinImminentThreatWindowMs = 1_500;
    private const long CoHealerInstantSkipRemainingMs = 2_500;
    private const int CoHealerContestPenalty = 100;
    private const long StatusLandingMs = 1000;
    private static readonly ActionCatalogKey RaiseKey = new("host.action.raise");
    private static readonly ActionCatalogKey SwiftcastKey = new("host.action.raise.swiftcast");
    private static readonly ActionCatalogKey ThinAirKey = new("host.action.raise.thin-air");
    private long _retryAtMs = long.MinValue;

    internal static readonly FrozenSet<uint> RaiseActionIds = CollectRaiseActionIds();

    public static bool OwnsKey(ActionCatalogKey key) => key == RaiseKey || key == SwiftcastKey || key == ThinAirKey;
    public static bool IsRaise(ActionCatalogKey key) => key == RaiseKey;
    internal static bool IsRaiseAction(uint actionId) => actionId != 0 && RaiseActionIds.Contains(actionId);
    public void DelayRetryUntil(long atMs) => _retryAtMs = atMs;

    internal static bool IsHealerPlayer(in PlayerSnapshot player) =>
        player.Role == JobRole.Healer
        || player.JobId is JobId.Conjurer or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage;

    public FrameworkActionChoice? Select(in CombatFrame frame, bool canUseOgcd, out bool holdFrame, bool holdCasts = false,
        bool acrUsesSwiftcast = false, RaiseSelectionMode mode = RaiseSelectionMode.All,
        long? raidwideAtMs = null, long? tankBusterAtMs = null, bool suppressNormalRaise = false)
    {
        holdFrame = false;
        var window = frame.ExecutionWindow;
        if (!settings.AutoRaise || frame.Header.SampledAtMs < _retryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { JobId: { } job, IsDead: false }
            || (!window.CanSubmitGcd && !canUseOgcd)
            || FrameQuery.RecentlyUsedAction(frame, RaiseKey, StatusLandingMs))
            return null;

        if (HostActionDisruptionGuard.IsActionDisruptive(in frame))
            return null;

        var gcdRemaining = window.GcdRemainingMs ?? 0;
        var isHealer = IsHealerPlayer(frame.Player);

        var hasOccultRaise = TrySelectOccultRaise(frame, gcdRemaining, out var occultRaiseId, out var occultCooldown,
            out var occultCastTimeMs);
        // 瞬发新月岛辅助复活（苏生/魔复活）：不消耗 MP，可用时优先于常规复活与即刻准备，并保留血线门控；
        // 若未来新增带咏唱时长的辅助复活，不走此瞬发抢占快速路径，以免绕过移动/禁读条拦截或误抑制常规即刻复活。
        if (hasOccultRaise && occultCastTimeMs == 0L)
        {
            var occultRange = OccultRaiseRange(occultRaiseId);
            if (isHealer ? HasHealerEmergency(in frame, occultRange) : !PartyHealthy(frame, occultRange, EmergencyHp))
                return null;

            // GCD 尚未打开时先确认存在合法目标：若下个 GCD 即可交出辅助复活，直接返回 null 阻止常规复活提前抢交即刻/无中生有。
            var occultTarget = ChooseTarget(frame, occultRaiseId, occultRange,
                window.CanSubmitGcd ? occultCooldown : null, isHardcast: false);
            if (occultTarget is { } resolvedOccultTarget)
            {
                if (mode == RaiseSelectionMode.HardcastOnly || !window.CanSubmitGcd)
                    return null;

                return new(
                    new(RaiseKey, ContractActionKind.Gcd, ActionLane.Gcd,
                        ActionTarget.ForObjectId(resolvedOccultTarget.ObjectId), Source: "host.action"),
                    occultRaiseId,
                    occultCastTimeMs,
                    resolvedOccultTarget);
            }
        }

        var regularChoice = SelectRegularOrVariantRaise(in frame, job, gcdRemaining, isHealer, canUseOgcd, out holdFrame,
            holdCasts, acrUsesSwiftcast, mode, raidwideAtMs, tankBusterAtMs, suppressNormalRaise);
        if (regularChoice is not null || holdFrame)
            return regularChoice;

        // 兜底：若未来新增带咏唱时长的辅助复活，仅在常规/多变复活未命中时按硬读条与稳血门控执行，并透传真实咏唱时长给 CastSubmissionGate。
        if (hasOccultRaise && occultCastTimeMs > 0L)
            return TrySelectHardcastOccultRaise(in frame, occultRaiseId, occultCooldown, occultCastTimeMs, isHealer,
                holdCasts, mode, raidwideAtMs, tankBusterAtMs);

        return null;
    }

    private FrameworkActionChoice? SelectRegularOrVariantRaise(in CombatFrame frame, JobId job, float gcdRemaining,
        bool isHealer, bool canUseOgcd, out bool holdFrame, bool holdCasts, bool acrUsesSwiftcast,
        RaiseSelectionMode mode, long? raidwideAtMs, long? tankBusterAtMs, bool suppressNormalRaise)
    {
        holdFrame = false;
        var window = frame.ExecutionWindow;
        var normalRaiseId = ActionFor(job);
        var resurrectionRestricted = HasStatus(frame, frame.Player.ObjectId, ResurrectionRestrictedStatus);
        var normalRaiseAllowed = !suppressNormalRaise && normalRaiseId != 0 && Learned(normalRaiseId)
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

        var cooldown = actions.GetCooldownMs(raiseId);
        if (!(cooldown <= gcdRemaining + 1))
            return null;

        var range = actions.GetActionRange(raiseId);
        if (isHealer ? HasHealerEmergency(in frame, range) : !PartyHealthy(frame, range, EmergencyHp))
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
        if (mode == RaiseSelectionMode.HardcastOnly && (instant || swiftReady))
            return null;

        var castTimeMs = instant ? 0L : actions.GetCastTimeMs(raiseId);
        var allowHardcast = variantRaise ? dutyActions?.VariantRaiseAllowHardcast == true : settings.AllowHardcastRaise;
        var hardcast = mode != RaiseSelectionMode.InstantOnly
            && allowHardcast && !holdCasts && frame.Player.IsMoving == false
            && (isHealer
                ? IsHealerPartyStableForHardcast(in frame, range, castTimeMs, raidwideAtMs, tankBusterAtMs)
                : PartyHealthy(frame, range, StableHp));
        if (mode == RaiseSelectionMode.HardcastOnly && !hardcast)
            return null;

        var enoughMp = actions.IsResourceSufficient(raiseId);

        var waitingForSwift = !instant && mode != RaiseSelectionMode.HardcastOnly
            && FrameQuery.RecentlyUsedAction(frame, SwiftcastKey, StatusLandingMs);
        var thinAirRelevant = instant || swiftReady || waitingForSwift || hardcast;
        var waitingForThinAir = !variantRaise && job == JobId.WhiteMage && !thinAir && thinAirRelevant
            && FrameQuery.RecentlyUsedAction(frame, ThinAirKey, StatusLandingMs);
        var waitingForPreparation = waitingForSwift || waitingForThinAir;
        var preparation = waitingForPreparation || !canUseOgcd
            ? null : ChoosePreparation(job, thinAir, instant, swiftReady, hardcast, enoughMp, variantRaise);
        var castNow = !waitingForPreparation && preparation is null && window.CanSubmitGcd
            && enoughMp && (instant || (hardcast && !swiftReady));
        // 准备状态还在落地，或无中生有要留给即刻咏唱后的复活时，暂缓输出 GCD。
        var preserveGcd = window.CanSubmitGcd
            && (waitingForPreparation || (!variantRaise && thinAir && swiftReady && mode != RaiseSelectionMode.HardcastOnly));
        var isHardcastAttempt = !instant && !swiftReady && !waitingForSwift;
        if ((!castNow && preparation is null && !preserveGcd)
            || ChooseTarget(frame, raiseId, range, castNow ? cooldown : null, isHardcastAttempt) is not { } target)
            return null;

        if (castNow)
            return new(new(RaiseKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(target.ObjectId), Source: "host.action"),
                raiseId, castTimeMs, target);

        holdFrame = preparation is null && preserveGcd;
        return preparation;
    }

    private FrameworkActionChoice? TrySelectHardcastOccultRaise(in CombatFrame frame, uint raiseId, float cooldown,
        long castTimeMs, bool isHealer, bool holdCasts, RaiseSelectionMode mode, long? raidwideAtMs, long? tankBusterAtMs)
    {
        if (mode == RaiseSelectionMode.InstantOnly
            || !settings.AllowHardcastRaise || holdCasts || frame.Player.IsMoving != false
            || !frame.ExecutionWindow.CanSubmitGcd
            || HasStatus(frame, frame.Player.ObjectId, SwiftcastStatus))
            return null;

        var range = OccultRaiseRange(raiseId);
        if (isHealer
            ? HasHealerEmergency(in frame, range)
                || !IsHealerPartyStableForHardcast(in frame, range, castTimeMs, raidwideAtMs, tankBusterAtMs)
            : !PartyHealthy(frame, range, StableHp))
            return null;

        return ChooseTarget(frame, raiseId, range, cooldown, isHardcast: true) is { } target
            ? new(
                new(RaiseKey, ContractActionKind.Gcd, ActionLane.Gcd,
                    ActionTarget.ForObjectId(target.ObjectId), Source: "host.action"),
                raiseId,
                castTimeMs,
                target)
            : null;
    }

    private float OccultRaiseRange(uint raiseId)
    {
        var range = actions.GetActionRange(raiseId);
        return range > 0f ? range : DefaultOccultRaiseRange;
    }

    private FrameworkActionChoice? ChoosePreparation(JobId job, bool thinAir, bool instant, bool swiftReady, bool hardcast,
        bool enoughMp, bool variantRaise)
    {
        if (!variantRaise && job == JobId.WhiteMage && !thinAir && (instant || swiftReady || hardcast) && Ready(ThinAir))
            return Preparation(ThinAirKey, ThinAir);
        return swiftReady && enoughMp ? Preparation(SwiftcastKey, Swiftcast) : null;
    }

    // 蜃景幻界新月岛的辅助复活（苏生/魔复活）：仅在冷却于当前 GCD 结束前转好时命中，否则允许回退常规复活；
    // 优先命中瞬发辅助复活，带咏唱时长的动作仅作为兜底候选返回。
    private bool TrySelectOccultRaise(in CombatFrame frame, float gcdRemaining, out uint raiseId, out float cooldown,
        out long castTimeMs)
    {
        raiseId = 0;
        cooldown = 0;
        castTimeMs = 0;
        if (!OccultCrescentActionRules.InOccultCrescent(frame.Header.TerritoryId)
            || dutyActions is not { AutoUseOccultCrescentActions: true } occultSettings)
            return false;

        var active = OccultCrescentActionRules.ReadActions(actions, frame);
        for (var index = 0; index < PhantomActionSlots.Count; index++)
        {
            var id = active[index];
            if (!OccultCrescentCatalog.Actions.TryGetValue(id, out var rule)
                || !rule.TargetsDead
                || !occultSettings.IsActionEnabled(id, rule.OptInOnly))
                continue;
            var cd = actions.GetCooldownMs(id);
            if (!(cd <= gcdRemaining + 1))
                continue;
            var ct = Math.Max(0L, actions.GetCastTimeMs(id));
            if (ct == 0L)
            {
                raiseId = id;
                cooldown = cd;
                castTimeMs = 0L;
                return true;
            }
            if (raiseId == 0)
            {
                raiseId = id;
                cooldown = cd;
                castTimeMs = ct;
            }
        }
        return raiseId != 0;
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

    private ResolvedActionTarget? ChooseTarget(in CombatFrame frame, uint raiseId, float range, float? castingCooldown,
        bool isHardcast)
    {
        var scope = settings.EffectiveRaiseScope;
        ResolvedActionTarget? target = null;
        var bestPriority = int.MaxValue;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.ObjectId == frame.Player.ObjectId
                || member is not { IsDead: true, IsTargetable: true }
                || !TargetSelection.TryFindEntity(frame, member.ObjectId, out var entity)
                || !ActionTargetResolver.IsDeadPartyPlayer(frame, entity))
                continue;
            var priority = ActionTargetResolver.RaiseTargetPriority(member.Role ?? entity.Role, RaiseTargetScope.PartyOnly);
            if (priority >= bestPriority
                || ResolveCandidate(frame, entity, raiseId, range, castingCooldown, isHardcast, ref priority, bestPriority) is not { } resolved)
                continue;
            bestPriority = priority;
            target = resolved;
        }

        if (scope != RaiseTargetScope.PartyOnly)
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (!ActionTargetResolver.IsDeadFriendlyPlayer(frame, entity))
                    continue;
                var group = entity.IsAllianceMember ? RaiseTargetScope.PartyAndAlliance : RaiseTargetScope.AllPlayers;
                var priority = ActionTargetResolver.RaiseTargetPriority(entity.Role, group);
                if (group > scope || priority >= bestPriority
                    || ResolveCandidate(frame, entity, raiseId, range, castingCooldown, isHardcast, ref priority, bestPriority) is not { } resolved)
                    continue;
                bestPriority = priority;
                target = resolved;
            }

        return target;
    }

    internal static bool AllowsTarget(in CombatFrame frame, in EntitySnapshot entity, RaiseTargetScope scope) =>
        ActionTargetResolver.AllowsRaiseTarget(frame, entity, scope);

    private ResolvedActionTarget? ResolveCandidate(in CombatFrame frame, in EntitySnapshot entity, uint raiseId, float range,
        float? castingCooldown, bool isHardcast, ref int priority, int bestPriority)
    {
        if (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance || !(distance <= range)
            || HasPendingRaiseStatus(in frame, entity.ObjectId)
            || HasCannotBeRaisedStatus(in frame, entity.ObjectId))
            return null;
        if (IsAnotherPlayerCastingRaiseOn(in frame, entity.ObjectId, out var otherRemainMs))
        {
            if (isHardcast || otherRemainMs <= CoHealerInstantSkipRemainingMs)
                return null;
            priority += CoHealerContestPenalty;
            if (priority >= bestPriority)
                return null;
        }
        var target = ActionTargetResolver.FreezeEntity(entity);
        return actions.CheckActionRange(raiseId, target) == ActionRangeCheck.Ok
            && (castingCooldown is null || actions.IsReadyOnTarget(raiseId, entity.ObjectId)
                || actions.CanQueueGcd(raiseId, castingCooldown.Value, entity.ObjectId)) ? target : null;
    }

    internal static bool HasPendingRaiseStatus(in CombatFrame frame, ulong targetId) =>
        HasStatus(frame, targetId, RaisePendingStatus)
        || HasStatus(frame, targetId, RaisePendingSpecialStatus);

    internal static bool HasCannotBeRaisedStatus(in CombatFrame frame, ulong targetId) =>
        HasStatus(frame, targetId, CannotBeRaisedStatus);

    internal static bool IsAnotherPlayerCastingRaiseOn(in CombatFrame frame, ulong targetId, out long minRemainingMs)
    {
        minRemainingMs = long.MaxValue;
        if (targetId == 0)
            return false;

        var selfId = frame.Player.ObjectId;
        var found = false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0
                || entity.ObjectId == selfId
                || entity.IsDead == true
                || entity.IsHostile == true
                || entity.IsCasting != true
                || entity.CastActionId is not { } castActionId
                || !IsRaiseAction(castActionId)
                || entity.CastTargetObjectId != targetId)
            {
                continue;
            }

            found = true;
            var remaining = entity.CastRemainingMs is >= 0 and var r ? r : long.MaxValue;
            if (remaining < minRemainingMs)
                minRemainingMs = remaining;
        }

        return found;
    }

    internal static bool HasHealerEmergency(in CombatFrame frame, float range)
    {
        var selfId = frame.Player.ObjectId;
        if (FrameQuery.HpPercent(frame.Player) is not { } selfHp)
            return true;
        if (HasStatus(frame, selfId, WalkingDeadStatus) || HasStatus(frame, selfId, DoomHealToFullStatus))
            return true;

        var inCombat = frame.Encounter.InCombat == true;
        if (selfHp < EmergencyHp)
            return true;
        if (inCombat && frame.Player.Role == JobRole.Tank && selfHp < HealerTankEmergencyHp)
            return true;

        var criticalGroupCount = inCombat && selfHp <= HealerCriticalGroupHp ? 1 : 0;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.ObjectId == selfId
                || member is not { IsDead: false, IsTargetable: true }
                || FrameQuery.HitboxDistanceYalms(frame.Player, member) is not { } distance || distance > range)
                continue;

            if (HasStatus(frame, member.ObjectId, WalkingDeadStatus) || HasStatus(frame, member.ObjectId, DoomHealToFullStatus))
                return true;
            if (IsPendingLivingDead(in frame, member.ObjectId))
                continue;
            if (FrameQuery.HpPercent(member) is not { } memberHp)
                return true;
            if (memberHp < EmergencyHp)
                return true;
            if (inCombat && member.Role == JobRole.Tank && memberHp < HealerTankEmergencyHp)
                return true;
            if (inCombat && memberHp <= HealerCriticalGroupHp && ++criticalGroupCount >= GroupHurtCount)
                return true;
        }

        return false;
    }

    internal static bool IsHealerPartyStableForHardcast(
        in CombatFrame frame, float range, long castTimeMs, long? raidwideAtMs, long? tankBusterAtMs)
    {
        var selfId = frame.Player.ObjectId;
        if (FrameQuery.HpPercent(frame.Player) is not { } selfHp)
            return false;
        if (HasStatus(frame, selfId, WalkingDeadStatus) || HasStatus(frame, selfId, DoomHealToFullStatus))
            return false;

        if (frame.Encounter.InCombat != true)
        {
            if (selfHp < StableHp)
                return false;
            foreach (ref readonly var member in frame.Party.Span)
            {
                if (member.ObjectId == 0 || member.ObjectId == selfId
                    || member is not { IsDead: false, IsTargetable: true }
                    || FrameQuery.HitboxDistanceYalms(frame.Player, member) is not { } distance || distance > range)
                    continue;
                if (HasStatus(frame, member.ObjectId, WalkingDeadStatus) || HasStatus(frame, member.ObjectId, DoomHealToFullStatus))
                    return false;
                if (FrameQuery.HpPercent(member) is not { } memberHp || memberHp < StableHp)
                    return false;
            }
            return true;
        }

        if (selfHp < HealerHardcastSelfHp)
            return false;

        var nowMs = frame.Header.SampledAtMs;
        var effectiveCastMs = Math.Max(castTimeMs, MinImminentThreatWindowMs);
        var raidwideImminent = IsThreatImminent(nowMs, raidwideAtMs, frame.WorldHints.NextRaidwideInMs, effectiveCastMs);
        var tankBusterImminent = IsThreatImminent(nowMs, tankBusterAtMs, frame.WorldHints.NextTankBusterInMs, effectiveCastMs);
        if (raidwideImminent && selfHp < HealerHardcastRaidwideMinAllyHp)
            return false;

        var livingPartyCount = 1;
        var groupHurtCount = selfHp <= HealerHardcastGroupHp ? 1 : 0;
        var lightGroupHurtCount = selfHp <= HealerHardcastLightPartyGroupHp ? 1 : 0;
        var raidwideUnsafeCount = raidwideImminent && selfHp < HealerHardcastRaidwideSafeHp ? 1 : 0;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.ObjectId == selfId
                || member is not { IsDead: false, IsTargetable: true }
                || FrameQuery.HitboxDistanceYalms(frame.Player, member) is not { } distance || distance > range)
                continue;

            if (HasStatus(frame, member.ObjectId, WalkingDeadStatus)
                || HasStatus(frame, member.ObjectId, DoomHealToFullStatus)
                || IsPendingLivingDead(in frame, member.ObjectId))
                return false;

            if (FrameQuery.HpPercent(member) is not { } memberHp)
                return false;

            var isTank = member.Role == JobRole.Tank;
            if (memberHp < (isTank ? HealerHardcastTankHp : HealerHardcastAllyHp))
                return false;

            if (tankBusterImminent && isTank && memberHp < HealerHardcastTankBusterMinTankHp)
                return false;

            if (raidwideImminent)
            {
                if (memberHp < HealerHardcastRaidwideMinAllyHp)
                    return false;
                if (memberHp < HealerHardcastRaidwideSafeHp && ++raidwideUnsafeCount >= 2)
                    return false;
            }

            livingPartyCount++;
            if (memberHp <= HealerHardcastGroupHp)
                groupHurtCount++;
            if (memberHp <= HealerHardcastLightPartyGroupHp)
                lightGroupHurtCount++;
        }

        if (groupHurtCount >= GroupHurtCount)
            return false;
        if (livingPartyCount <= 4 && lightGroupHurtCount >= LightPartyGroupHurtCount)
            return false;

        return true;
    }

    internal static bool IsThreatImminent(long nowMs, long? eventAtMs, long? hintInMs, long windowMs)
    {
        if (eventAtMs is { } atMs)
        {
            var delta = atMs - nowMs;
            if (delta > 0 && delta <= windowMs)
                return true;
        }
        return hintInMs is > 0 and var inMs && inMs <= windowMs;
    }

    private static bool IsPendingLivingDead(in CombatFrame frame, ulong targetId) =>
        HasStatus(frame, targetId, LivingDeadStatus) && !HasStatus(frame, targetId, WalkingDeadStatus);

    private static bool PartyHealthy(in CombatFrame frame, float range, int minimumHp)
    {
        if (FrameQuery.HpPercent(frame.Player) is not { } hp || hp < minimumHp)
            return false;
        var selfId = frame.Player.ObjectId;
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId != selfId
                && member is { IsDead: false, IsTargetable: true }
                && FrameQuery.HitboxDistanceYalms(frame.Player, member) is { } distance && distance <= range
                && FrameQuery.HpPercent(member) is { } memberHp && memberHp < minimumHp)
                return false;
        return true;
    }

    private static FrozenSet<uint> CollectRaiseActionIds()
    {
        var ids = new HashSet<uint>
        {
            125u, // 复活（幻术师/白魔法师）
            173u  // 复生（秘术师/学者/召唤师）
        };
        foreach (var job in JobCatalog.All)
        {
            var actions = job.World.Actions;
            for (var index = 0; index < actions.Count; index++)
            {
                var spec = actions[index];
                if (!spec.RequiresDeadPlayer && !spec.RequiresDeadPartyMember)
                    continue;
                if (spec.ActionId != 0)
                    ids.Add(spec.ActionId);
                if (spec.CanonicalId != 0)
                    ids.Add(spec.CanonicalId);
                if (spec.ReplacementInto != 0)
                    ids.Add(spec.ReplacementInto);
            }
        }
        ids.UnionWith(VariantActionCatalog.RaiseActionIds);
        ids.UnionWith(OccultCrescentCatalog.RaiseActionIds);
        return ids.ToFrozenSet();
    }

    private bool Learned(uint actionId) => actions.IsLevelEnough(actionId) && actions.IsUnlocked(actionId);
    private bool Ready(uint actionId) => Learned(actionId) && actions.IsReady(actionId);

    private static bool HasStatus(in CombatFrame frame, ulong target, uint id) =>
        FrameQuery.HasStatus(in frame, target, id);

    private static FrameworkActionChoice Preparation(ActionCatalogKey key, uint id) =>
        new(new(key, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.Self, Source: "host.action"), id);
}
