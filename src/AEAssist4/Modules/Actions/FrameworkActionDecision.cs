using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.Actions;

// 框架按战斗事实和全局配置选择共通技能，交由战斗调度器校验和提交。
internal sealed class FrameworkActionDecision(CombatRoutineSettings settings, IMemApiAction actions, IMemApiData? data = null,
    DutyActionSettings? dutyActions = null, IMemApiDuty? duty = null)
{
    private const uint SecondWindId = 7541;
    private const uint BloodbathId = 7542;
    private const uint BloodbathStatusId = 84;
    private const uint LucidDreamingId = 7562;
    private const uint LucidDreamingStatusId = 1204;
    private const uint EsunaId = 7568;
    private const uint SwiftcastStatusId = 167;
    private const uint PelotonId = 7557;
    private const uint PelotonStatusId = 1199;
    internal const uint ArmsLengthId = 7548;
    internal const uint SurecastId = 7559;
    internal const long DefaultKnockbackLeadMs = 4_200L;
    internal const float AntiKnockbackConfirmWindowSec = 1.2f;
    private const float AntiKnockbackInFlightCooldownFloorMs = 117_000f;
    private const long AntiKnockbackInFlightHistoryWindowMs = 2_000L;
    private const long AntiKnockbackApplicationMarginMs = 650;
    private const long EsunaEffectGraceMs = 1_000;
    private const long RetryDelayMs = 250;
    private static readonly ActionCatalogKey SecondWindKey = new("host.action.second-wind");
    private static readonly ActionCatalogKey BloodbathKey = new("host.action.bloodbath");
    private static readonly ActionCatalogKey LucidDreamingKey = new("host.action.lucid-dreaming");
    private static readonly ActionCatalogKey EsunaKey = new("host.action.esuna");
    private static readonly ActionCatalogKey PelotonKey = new("host.action.peloton");
    private static readonly ActionCatalogKey TankStanceKey = new("host.action.tank-stance");
    private static readonly ActionCatalogKey ArmsLengthKey = new("host.action.arms-length");
    private static readonly ActionCatalogKey SurecastKey = new("host.action.surecast");
    private static readonly ActionCatalogKey TrueNorthKey = new("host.action.true-north");
    private readonly FrameworkRaiseDecision _raise = new(settings, actions, dutyActions, duty);
    private readonly FrameworkInterruptDecision _interrupt = new(settings, actions);
    private long _secondWindRetryAtMs = long.MinValue;
    private long _bloodbathRetryAtMs = long.MinValue;
    private long _lucidDreamingRetryAtMs = long.MinValue;
    private long _esunaRetryAtMs = long.MinValue;
    private long _pelotonRetryAtMs = long.MinValue;
    private long _tankStanceRetryAtMs = long.MinValue;
    private long _antiKnockbackRetryAtMs = long.MinValue;
    private long _trueNorthRetryAtMs = long.MinValue;

    public static bool OwnsKey(ActionCatalogKey key) =>
        key == SecondWindKey || key == BloodbathKey || key == LucidDreamingKey || key == EsunaKey || key == PelotonKey || IsTankStance(key)
        || key == ArmsLengthKey || key == SurecastKey || key == TrueNorthKey
        || FrameworkRaiseDecision.OwnsKey(key) || FrameworkInterruptDecision.OwnsKey(key);

    public static bool IsRaise(ActionCatalogKey key) => FrameworkRaiseDecision.IsRaise(key);
    public static bool IsInterrupt(ActionCatalogKey key) => FrameworkInterruptDecision.OwnsKey(key);
    public static bool IsAntiKnockback(ActionCatalogKey key) => key == ArmsLengthKey || key == SurecastKey;
    public static bool IsCleanse(ActionCatalogKey key) => key == EsunaKey;
    public static bool IsTrueNorth(ActionCatalogKey key) => key == TrueNorthKey;
    public static bool IsTankStance(ActionCatalogKey key) => key == TankStanceKey;

    public void NoteFailure(ActionCatalogKey key, long nowMs)
    {
        if (key == SecondWindKey)
            _secondWindRetryAtMs = nowMs + RetryDelayMs;
        else if (key == BloodbathKey)
            _bloodbathRetryAtMs = nowMs + RetryDelayMs;
        else if (key == LucidDreamingKey)
            _lucidDreamingRetryAtMs = nowMs + RetryDelayMs;
        else if (key == EsunaKey)
            _esunaRetryAtMs = nowMs + RetryDelayMs;
        else if (key == PelotonKey)
            _pelotonRetryAtMs = nowMs + RetryDelayMs;
        else if (key == TankStanceKey)
            _tankStanceRetryAtMs = nowMs + RetryDelayMs;
        else if (key == ArmsLengthKey || key == SurecastKey)
            _antiKnockbackRetryAtMs = nowMs + RetryDelayMs;
        else if (key == TrueNorthKey)
            _trueNorthRetryAtMs = nowMs + RetryDelayMs;
        else if (FrameworkRaiseDecision.OwnsKey(key))
            _raise.DelayRetryUntil(nowMs + RetryDelayMs);
        else if (FrameworkInterruptDecision.OwnsKey(key))
            _interrupt.DelayRetryUntil(nowMs + RetryDelayMs);
    }

    public void Reset()
    {
        _secondWindRetryAtMs = long.MinValue;
        _bloodbathRetryAtMs = long.MinValue;
        _lucidDreamingRetryAtMs = long.MinValue;
        _esunaRetryAtMs = long.MinValue;
        _pelotonRetryAtMs = long.MinValue;
        _tankStanceRetryAtMs = long.MinValue;
        _antiKnockbackRetryAtMs = long.MinValue;
        _trueNorthRetryAtMs = long.MinValue;
        _raise.DelayRetryUntil(long.MinValue);
        _interrupt.DelayRetryUntil(long.MinValue);
    }

    public FrameworkActionChoice? Select(in CombatFrame frame, bool canUseOgcd, out bool holdFrame,
        bool holdCasts = false, long? knockbackAtMs = null, Func<uint, bool>? hasSubmittedAction = null,
        bool suppressInterrupt = false, bool suppressCleanse = false, bool urgentOnly = false,
        bool acrUsesSwiftcast = false, ulong cleansePartyMask = 0,
        RaiseSelectionMode raiseMode = RaiseSelectionMode.All,
        long? raidwideAtMs = null, long? tankBusterAtMs = null, bool suppressRaise = false)
    {
        holdFrame = false;
        // 引导/结印/舞步保护：忍者结印/天地人、武士默想、骑士武装戍卫、机工火焰喷射器、舞者即兴表演/舞步、占星命运之轮
        // 激活期间或其 800ms 刚提交宽限期内，穿插任意宿主 oGCD 均会直接断印或打断引导。
        if (canUseOgcd && HostActionDisruptionGuard.IsActionDisruptive(in frame))
            canUseOgcd = false;

        if (canUseOgcd)
        {
            var immediate = SelectAntiKnockback(frame, knockbackAtMs, hasSubmittedAction)
                ?? (suppressInterrupt ? null : _interrupt.Select(frame))
                ?? (urgentOnly ? null : SelectSecondWind(frame))
                ?? (urgentOnly ? null : SelectBloodbath(frame));
            if (immediate is not null)
                return immediate;
        }
        var raise = _raise.Select(frame, canUseOgcd, out holdFrame, holdCasts, acrUsesSwiftcast,
            raiseMode, raidwideAtMs, tankBusterAtMs, suppressNormalRaise: suppressRaise);
        if (raise is not null || holdFrame)
            return raise;
        if (!suppressCleanse && SelectCleanse(frame, holdCasts, cleansePartyMask) is { } cleanse)
            return cleanse;
        return !canUseOgcd || urgentOnly
            ? null : SelectLucidDreaming(frame) ?? SelectPeloton(frame);
    }

    public FrameworkActionChoice? SelectUrgentAntiKnockback(
        in CombatFrame frame, long? knockbackAtMs, Func<uint, bool>? hasSubmittedAction = null)
    {
        if (HostActionDisruptionGuard.IsActionDisruptive(in frame))
            return null;
        return SelectAntiKnockback(frame, knockbackAtMs, hasSubmittedAction);
    }

    public FrameworkActionChoice? SelectDeferredHardcastRaise(in CombatFrame frame, bool canUseOgcd, out bool holdFrame,
        bool holdCasts = false, bool acrUsesSwiftcast = false, long? raidwideAtMs = null, long? tankBusterAtMs = null,
        bool suppressRaise = false)
        => _raise.Select(frame, canUseOgcd, out holdFrame, holdCasts, acrUsesSwiftcast,
            RaiseSelectionMode.HardcastOnly, raidwideAtMs, tankBusterAtMs, suppressNormalRaise: suppressRaise);

    public FrameworkActionChoice? SelectDeferredUtility(in CombatFrame frame, bool canUseOgcd)
        => !canUseOgcd || HostActionDisruptionGuard.IsActionDisruptive(in frame)
            ? null
            : SelectSecondWind(frame) ?? SelectBloodbath(frame) ?? SelectLucidDreaming(frame) ?? SelectPeloton(frame);

    private const float TrueNorthApproachWeaveMaxDistanceYalms = 8.0f;

    public FrameworkActionChoice? SelectTrueNorth(in CombatFrame frame, byte desiredPositional,
        Func<uint, bool>? hasSubmittedAction = null, bool emergencyWindow = false, bool allowEarlyWeave = false,
        bool trustPlannerDirective = false)
    {
        if (!settings.IsAutoTrueNorthActive(frame.Encounter)
            || frame.Header.SampledAtMs < _trueNorthRetryAtMs
            || frame.Encounter.InCombat != true
            || frame.Encounter.IsPvp == true
            || frame.Player is not { Role: JobRole.MeleeDps, IsDead: false, Level: >= JobActionPositional.TrueNorthLevel }
            || HostActionDisruptionGuard.IsActionDisruptive(in frame)
            || (!trustPlannerDirective && desiredPositional is not (JobActionPositional.Rear or JobActionPositional.Flank)))
        {
            return null;
        }

        if (frame.CurrentTarget.ObjectId is not (> 0 and var targetId)
            || !FrameQuery.TryFindEntity(in frame, targetId, out var target)
            || target.IsHostile == false
            || target.IsTargetable == false
            || target.IsDead == true
            || target.IsInvincible
            || JobActionPositional.IsTargetOmnidirectional(in frame, in target))
        {
            return null;
        }

        // 真北为自身增益无施法距离限制；规划器已下发 WeaveNow/EarlyWeaveNow 时允许在 8y 趋近距离内提前穿插（对齐 ACR 侧 CanWeaveSelfBuffTrueNorthInRange）。
        var maxDistance = trustPlannerDirective ? TrueNorthApproachWeaveMaxDistanceYalms : JobRangeFacts.MeleeAttackRange;
        if (FrameQuery.HitboxDistanceYalms(frame.Player, target) is not { } distance
            || distance > maxDistance)
        {
            return null;
        }

        if (frame.WorldHints.IsAvailable
            && frame.WorldHints.NextDowntimeInMs is >= 0 and < JobActionPositional.DefaultTrueNorthMinDowntimeMs)
        {
            return null;
        }

        var window = frame.ExecutionWindow;
        var gcdRemainingMs = window.GcdRemainingMs ?? 0;
        var weaveWindowMs = JobActionPositional.ComputeTrueNorthWeaveWindowMs(in window);
        if (emergencyWindow)
        {
            if ((window.GcdDurationMs ?? 0) <= 0
                || gcdRemainingMs < JobActionPositional.EmergencyTrueNorthMinGcdRemainingMs
                || gcdRemainingMs <= (window.GcdQueueOpenMs ?? 0)
                || gcdRemainingMs > weaveWindowMs)
            {
                return null;
            }
        }
        else if (window.RemainingWeaveCapacity < 1 || (!allowEarlyWeave && gcdRemainingMs > weaveWindowMs))
        {
            return null;
        }

        var worldHints = frame.WorldHints;
        // 规划器已明确下发 WeaveNow/EarlyWeaveNow 时信任其落点/未来锁定判定（避免玩家当前暂处背面但落点时刻被未来 AoE 封锁或 Step[0] 非身位时被瞬时扇区校验拦截）。
        var needsTrueNorth = trustPlannerDirective
            || (emergencyWindow
                ? JobActionPositional.NeedsTrueNorth(frame.Player, in target, desiredPositional)
                : JobActionPositional.NeedsTrueNorth(frame.Player, in target, desiredPositional, in worldHints, Math.Max(0L, gcdRemainingMs)));
        if (FrameQuery.HasPlayerStatus(in frame, JobActionPositional.TrueNorthStatusId)
            || hasSubmittedAction?.Invoke(JobActionPositional.TrueNorthActionId) == true
            || IsRecentActiveTrueNorth(in frame)
            || !needsTrueNorth
            || !CanUse(JobActionPositional.TrueNorthActionId))
        {
            return null;
        }

        return SelfAbility(TrueNorthKey, JobActionPositional.TrueNorthActionId, allowIdleOgcd: emergencyWindow);
    }

    private static bool IsRecentActiveTrueNorth(in CombatFrame frame)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - JobActionPositional.DefaultTrueNorthDebounceMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var candidate = ref entries[i];
            if (candidate.ActualId != JobActionPositional.TrueNorthActionId || candidate.OccurredAtMs < sinceMs)
                continue;
            if (!found || candidate.Sequence > latest.Sequence)
            {
                latest = candidate;
                found = true;
            }
        }

        return found && latest.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed;
    }

    public FrameworkActionChoice? SelectTankStance(in CombatFrame frame)
    {
        if (!settings.IsAutoTankStanceActive(frame.Encounter) || frame.Header.SampledAtMs < _tankStanceRetryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { JobId: { } job, Role: JobRole.Tank, IsDead: false }
            || HostActionDisruptionGuard.IsActionDisruptive(in frame))
            return null;

        var stance = JobCatalog.For(job)?.Client.TankStance ?? BaseTankStance(data?.GetBaseJob(job) ?? job);
        // 盾姿是常驻状态，剩余时间为 0 时仍然有效。状态未同步时也拒绝按钮的解除形态。
        if (stance is not { } entry || FrameQuery.HasPlayerStatus(in frame, entry.StatusId)
            || actions.CheckActionChange(entry.ActionId) != entry.ActionId || !CanUse(entry.ActionId))
            return null;

        return new(new(TankStanceKey, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.Self,
            Source: "host.action", PrePull: true), entry.ActionId);
    }

    // 未转职的基础职业不在内置职业目录里，用它们共用的盾姿兜底。
    private static (uint ActionId, uint StatusId)? BaseTankStance(JobId job) => job switch
    {
        JobId.Gladiator => (28, 79), // 钢铁信念
        JobId.Marauder => (48, 91), // 守护
        _ => null
    };

    private FrameworkActionChoice? SelectSecondWind(in CombatFrame frame)
    {
        var threshold = settings.EffectiveSecondWindHpThresholdPercent;
        if (threshold == 0 || frame.Header.SampledAtMs < _secondWindRetryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { Role: JobRole.MeleeDps or JobRole.RangedDps, InCombat: true,
                IsDead: not true, CurrentHp: > 0 and var hp, MaxHp: > 0 and var maxHp }
            || hp * 100L > maxHp * (long)threshold
            || !CanUse(SecondWindId))
            return null;

        return SelfAbility(SecondWindKey, SecondWindId);
    }

    private FrameworkActionChoice? SelectBloodbath(in CombatFrame frame)
    {
        var threshold = settings.EffectiveBloodbathHpThresholdPercent;
        if (threshold == 0 || frame.Header.SampledAtMs < _bloodbathRetryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { Role: JobRole.MeleeDps, InCombat: true,
                IsDead: not true, CurrentHp: > 0 and var hp, MaxHp: > 0 and var maxHp }
            || hp * 100L > maxHp * (long)threshold
            || FrameQuery.HasPlayerStatus(in frame, BloodbathStatusId)
            || !HasTargetableHostile(in frame)
            || !CanUse(BloodbathId))
            return null;

        return SelfAbility(BloodbathKey, BloodbathId);
    }

    private static bool HasTargetableHostile(in CombatFrame frame)
    {
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile == true && entity.IsDead != true && entity.IsTargetable != false && !entity.IsInvincible)
                return true;
        }

        return false;
    }

    private FrameworkActionChoice? SelectLucidDreaming(in CombatFrame frame)
    {
        var threshold = settings.EffectiveLucidDreamingMpThresholdPercent;
        if (threshold == 0 || frame.Header.SampledAtMs < _lucidDreamingRetryAtMs || frame.Encounter.IsPvp != false
            || frame.Player is not { Role: JobRole.Healer or JobRole.MagicDps, JobId: not JobId.BlackMage, InCombat: true, IsDead: false,
                CurrentMp: { } mp, MaxMp: > 0 and var maxMp }
            || mp >= maxMp || mp * 100L > maxMp * (long)threshold
            || FrameQuery.HasPlayerStatus(in frame, LucidDreamingStatusId)
            || !CanUse(LucidDreamingId))
            return null;

        return SelfAbility(LucidDreamingKey, LucidDreamingId);
    }

    private FrameworkActionChoice? SelectPeloton(in CombatFrame frame)
    {
        if (!settings.AutoPeloton || frame.Header.SampledAtMs < _pelotonRetryAtMs
            || frame.Encounter is not { IsPvp: false, InCombat: false }
            || !MatchesPelotonScene(frame.Encounter, settings.EffectivePelotonScope)
            || frame.Encounter.CountdownRemainingMs is >= 0
            || frame.Player is not { Role: JobRole.RangedDps, InCombat: false, IsDead: false, IsMoving: true }
            || FrameQuery.HasPlayerStatus(in frame, PelotonStatusId)
            || !CanUse(PelotonId))
            return null;

        return SelfAbility(PelotonKey, PelotonId);
    }

    internal static bool MatchesPelotonScene(EncounterSnapshot encounter, PelotonSceneScope scope) => scope switch
    {
        PelotonSceneScope.DutyOnly => IsInDutyScene(in encounter),
        PelotonSceneScope.DungeonOnly => IsInDutyScene(in encounter)
            && (encounter.IsDungeon == true || encounter.InDeepDungeon == true),
        PelotonSceneScope.DutyAndFate => IsInDutyScene(in encounter) || encounter.ActiveFateId is > 0,
        _ => true
    };

    private static bool IsInDutyScene(in EncounterSnapshot encounter) =>
        encounter.DutyState is DutyState.InProgress or DutyState.Complete
        || encounter.IsDutyStarted is not null
        || encounter.InDeepDungeon == true;

    /// <summary>按职能解析本职业对应的防击退技能 ID（无防击退返回 0）。</summary>
    internal static uint GetAntiKnockbackActionId(JobRole? role) => role switch
    {
        JobRole.Tank or JobRole.MeleeDps or JobRole.RangedDps => ArmsLengthId,
        JobRole.Healer or JobRole.MagicDps => SurecastId,
        _ => 0u
    };

    /// <summary>
    /// 判断防击退 Plan A 是否可用且处于安全确认窗口之前（剩余时间 &gt; 1.2s）：
    /// 允许机制求解器在 Buff 尚未上身前抑制 <c>KnockbackPreImage</c> 拉离，待确认窗超时（&lt;= 1.2s）再回退预定位保命。
    /// </summary>
    internal static bool IsAntiKnockbackPlanAAvailable(
        in CombatFrame frame,
        CombatRoutineSettings settings,
        IMemApiAction? actions,
        float kbRemainingSec)
    {
        if (!settings.IsAutoAntiKnockbackActive(frame.Encounter)
            || actions is null
            || !float.IsFinite(kbRemainingSec)
            || kbRemainingSec <= AntiKnockbackConfirmWindowSec)
        {
            return false;
        }

        if (frame.Encounter is not { DutyState: DutyState.InProgress, InCombat: true, IsPvp: false }
            || frame.Player is not { InCombat: true, IsDead: false, Role: var role })
        {
            return false;
        }

        var actionId = GetAntiKnockbackActionId(role);
        if (actionId == 0u || !actions.IsUnlocked(actionId) || !actions.IsLevelEnough(actionId))
            return false;

        if (actions.IsReady(actionId))
            return true;

        var cooldownMs = actions.GetCooldownMs(actionId);
        var confirmHeadroomMs = MathF.Max(0f, kbRemainingSec - AntiKnockbackConfirmWindowSec) * 1000f;
        if (float.IsFinite(cooldownMs) && cooldownMs >= 0f && cooldownMs <= confirmHeadroomMs)
            return true;

        // 刚提交防击退、等待服务器回包上 Buff 的在途窗（120s 冷却刚起转或历史记录 2s 内已提交）：
        // 只要仍在 1.2s 安全确认窗之前，不闪现回退拉离 Boss；若 1.2s 前仍未见 Buff 则自动兜底回退。
        if (float.IsFinite(cooldownMs) && cooldownMs >= AntiKnockbackInFlightCooldownFloorMs)
            return true;

        return IsRecentSubmittedAntiKnockback(in frame, actionId);
    }

    private static bool IsRecentSubmittedAntiKnockback(in CombatFrame frame, uint actionId)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - AntiKnockbackInFlightHistoryWindowMs;
        for (var i = entries.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref entries[i];
            if (entry.ActualId != actionId || entry.OccurredAtMs < sinceMs)
                continue;
            if (entry.State is ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed)
                return true;
        }

        return false;
    }

    private FrameworkActionChoice? SelectAntiKnockback(in CombatFrame frame, long? knockbackAtMs, Func<uint, bool>? hasSubmittedAction)
    {
        if (!settings.IsAutoAntiKnockbackActive(frame.Encounter) || knockbackAtMs is not { } impactAtMs)
            return null;

        if (frame.WorldHints.AntiKnockbackPlan == AntiKnockbackPlanMode.PlanBIntentionalPosition)
            return null;

        // 已进入 Plan B 回退走位（击退逆像已注入求解器）且玩家通过疾跑/位移/走位已处于击退安全起跳位时，不再浪费 120s 防击退冷却。
        if (frame.WorldHints.AntiKnockbackPlan == AntiKnockbackPlanMode.PlanBFallbackPrePosition
            && frame.WorldHints.IsPositionSafe == true)
        {
            return null;
        }

        var now = frame.Header.SampledAtMs;
        var remainingMs = impactAtMs - now;
        var antiKbWindow = frame.WorldHints.AntiKnockbackWindow;
        var inWindow = antiKbWindow.IsActive
            ? antiKbWindow.Contains(remainingMs)
            : remainingMs > AntiKnockbackApplicationMarginMs && remainingMs <= DefaultKnockbackLeadMs;
        if (now < _antiKnockbackRetryAtMs || !inWindow)
            return null;

        if (frame.Encounter is not { DutyState: DutyState.InProgress, InCombat: true, IsPvp: false }
            || frame.Player is not { InCombat: true, IsDead: false, Role: var role })
            return null;

        var (key, actionId) = role switch
        {
            JobRole.Tank or JobRole.MeleeDps or JobRole.RangedDps => (ArmsLengthKey, ArmsLengthId),
            JobRole.Healer or JobRole.MagicDps => (SurecastKey, SurecastId),
            _ => default
        };
        if (actionId == 0 || hasSubmittedAction?.Invoke(actionId) == true
            || HasKnockbackImmunity(frame, remainingMs) || !CanUse(actionId))
            return null;

        return SelfAbility(key, actionId);
    }

    private static bool HasKnockbackImmunity(in CombatFrame frame, long remainingMs)
    {
        var playerId = frame.Player.ObjectId;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId == playerId
                && KnockbackPreImage.IsAntiKnockbackImmunityStatus(status.StatusId)
                && (status.RemainingMs is null || status.RemainingMs.Value > remainingMs))
                return true;
        }
        return false;
    }

    private FrameworkActionChoice? SelectCleanse(in CombatFrame frame, bool holdCasts, ulong cleansePartyMask)
    {
        if (frame.HasAnyDispellableStatus == false)
            return null;

        var window = frame.ExecutionWindow;
        if (!settings.AutoCleanse || frame.Header.SampledAtMs < _esunaRetryAtMs || frame.Encounter.IsPvp != false
            || !window.CanSubmitGcd
            || frame.Player is not { Role: JobRole.Healer, IsDead: false, ObjectId: > 0 and var playerId }
            || HostActionDisruptionGuard.IsActionDisruptive(in frame)
            || FrameQuery.RecentlyUsedAction(frame, EsunaKey, EsunaEffectGraceMs))
            return null;

        if (frame.HasAnyDispellableStatus is null)
        {
            var hasDispellable = false;
            foreach (ref readonly var status in frame.Statuses.Span)
            {
                if (status.CanDispel == true)
                {
                    hasDispellable = true;
                    break;
                }
            }
            if (!hasDispellable)
                return null;
        }

        if (!actions.IsUnlocked(EsunaId) || !actions.IsLevelEnough(EsunaId) || !actions.IsResourceSufficient(EsunaId))
            return null;

        var gcdRemaining = window.GcdRemainingMs ?? 0;
        var cooldown = actions.GetCooldownMs(EsunaId);
        if (!(cooldown <= gcdRemaining + 1))
            return null;

        var instant = FrameQuery.HasPlayerStatus(in frame, SwiftcastStatusId);
        var castTimeMs = instant ? 0L : actions.GetCastTimeMs(EsunaId);
        if (castTimeMs > 0 && (holdCasts || frame.Player.IsMoving == true))
            return null;

        var range = actions.GetActionRange(EsunaId);
        var reverseOrder = frame.Player.PartyPosition == PartyPosition.H2;
        if (cleansePartyMask != 0UL
            && SelectCleanseTarget(in frame, playerId, range, cooldown, reverseOrder, cleansePartyMask) is { } preferred)
            return EsunaChoice(preferred, castTimeMs);

        return SelectCleanseTarget(in frame, playerId, range, cooldown, reverseOrder, cleansePartyMask: 0UL) is { } target
            ? EsunaChoice(target, castTimeMs)
            : null;
    }

    private ResolvedActionTarget? SelectCleanseTarget(
        in CombatFrame frame, ulong playerId, float range, float cooldown, bool reverseOrder, ulong cleansePartyMask)
    {
        var party = frame.Party.Span;
        if (!reverseOrder)
        {
            if (CanCleanseSelf(in frame, playerId, cleansePartyMask)
                && ResolveCleanseTarget(in frame, playerId, range, cooldown) is { } selfFirst)
                return selfFirst;

            for (var i = 0; i < party.Length; i++)
            {
                ref readonly var member = ref party[i];
                if (CanCleanseMember(in frame, in member, playerId, cleansePartyMask)
                    && ResolveCleanseTarget(in frame, member.ObjectId, range, cooldown) is { } partyTarget)
                    return partyTarget;
            }
            return null;
        }

        for (var i = party.Length - 1; i >= 0; i--)
        {
            ref readonly var member = ref party[i];
            if (CanCleanseMember(in frame, in member, playerId, cleansePartyMask)
                && ResolveCleanseTarget(in frame, member.ObjectId, range, cooldown) is { } partyTarget)
                return partyTarget;
        }

        return CanCleanseSelf(in frame, playerId, cleansePartyMask)
            && ResolveCleanseTarget(in frame, playerId, range, cooldown) is { } selfLast
            ? selfLast
            : null;
    }

    private static bool CanCleanseSelf(in CombatFrame frame, ulong playerId, ulong cleansePartyMask)
    {
        if (!FrameQuery.HasDispellableDebuff(in frame, playerId))
            return false;
        if (cleansePartyMask == 0UL)
            return true;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId != playerId)
                continue;
            return member.Slot is >= 1 and <= 64 && ((cleansePartyMask >> (member.Slot - 1)) & 1UL) != 0UL;
        }

        return (cleansePartyMask & 1UL) != 0UL;
    }

    private static bool CanCleanseMember(in CombatFrame frame, in PartyMemberSnapshot member, ulong playerId, ulong cleansePartyMask)
        => member.ObjectId != 0
            && member.ObjectId != playerId
            && member is { IsDead: false, IsTargetable: true }
            && (cleansePartyMask == 0UL || (member.Slot is >= 1 and <= 64 && (cleansePartyMask & (1UL << (member.Slot - 1))) != 0))
            && FrameQuery.HasDispellableDebuff(in frame, member.ObjectId);

    private ResolvedActionTarget? ResolveCleanseTarget(in CombatFrame frame, ulong targetId, float range, float cooldown)
    {
        if (!TargetSelection.TryFindEntity(frame, targetId, out var entity)
            || entity.IsTargetable != true || entity.IsDead != false)
            return null;
        if (range > 0 && (FrameQuery.HitboxDistanceYalms(frame.Player, entity) is not { } distance || distance > range))
            return null;
        var target = ActionTargetResolver.FreezeEntity(entity);
        if (actions.CheckActionRange(EsunaId, target) != ActionRangeCheck.Ok)
            return null;
        return (actions.IsReady(EsunaId) && actions.IsReadyOnTarget(EsunaId, targetId))
            || actions.CanQueueGcd(EsunaId, cooldown, targetId)
            ? target
            : null;
    }

    private static FrameworkActionChoice EsunaChoice(ResolvedActionTarget target, long castTimeMs) =>
        new(new(EsunaKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(target.ObjectId), Source: "host.action"),
            EsunaId, castTimeMs, target);

    private bool CanUse(uint actionId) => actions.IsUnlocked(actionId) && actions.IsLevelEnough(actionId) && actions.IsReady(actionId);

    private static FrameworkActionChoice SelfAbility(ActionCatalogKey key, uint actionId, bool allowIdleOgcd = false) =>
        new(new(key, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.Self, Source: "host.action")
        {
            OgcdWeavePolicy = allowIdleOgcd ? OgcdWeavePolicy.AllowIdle : OgcdWeavePolicy.Standard
        }, actionId);
}
