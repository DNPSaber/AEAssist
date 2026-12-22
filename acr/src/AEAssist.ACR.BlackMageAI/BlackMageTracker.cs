using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>元素切换后等待服务端量谱翻转的目标相态。</summary>
internal enum BlackMageElementTransition : byte
{
    None,
    ToUmbralIce,
    ToAstralFire,
}

/// <summary>黑魔法师跨帧追踪器的只读值快照，供纯求值阶段零可变写入地读取。</summary>
internal readonly record struct BlackMageTrackerSnapshot(
    long CombatStartSampledAtMs,
    long IceMpRestorePendingUntilMs,
    long IceHeartsPendingUntilMs,
    long PendingIceMpGainUntilMs,
    uint PendingIceMpGainAmount,
    uint PendingIceMpBaseline,
    BlackMageElementTransition ElementTransition,
    long ElementTransitionUntilMs,
    long TransposePendingUntilMs,
    BlackMageElementTransition TransposeDirection,
    long StarSpiritEntryUntilMs,
    long TargetLostDurationMs,
    long StationaryDurationMs,
    SelfBurstCadenceSnapshot BurstCadence)
{
    internal const long TransposeEffectGraceMs = 1_200;
    internal const long StarSpiritEntryGraceMs = 4_000;

    /// <summary>计算当前时间轴推进毫秒数。</summary>
    public long TimelineNowMs(ICombatFrame frame)
    {
        if (frame.Encounter.InCombat != true)
            return 0;
        if (frame.Encounter.CombatElapsedMs is { } elapsed)
            return Math.Max(0, elapsed);
        return CombatStartSampledAtMs != long.MinValue
            ? Math.Max(0, frame.Header.SampledAtMs - CombatStartSampledAtMs)
            : 0;
    }

    /// <summary>判断灵极冰刚咏唱冰澈/玄冰后的回蓝事件是否仍在宽限期内。</summary>
    public bool IsIceMpPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        gauge.InUmbralIce
        && gauge.UmbralIceStacks >= ElementStackCap
        && (frame.Player.CurrentMp ?? 0) < 9_000
        && frame.Header.SampledAtMs <= IceMpRestorePendingUntilMs;

    /// <summary>判断灵极冰刚咏唱冰澈/玄冰后的灵极心事件是否仍在宽限期内。</summary>
    public bool IsIceHeartsPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        gauge.InUmbralIce
        && gauge.UmbralHearts < UmbralHeartCap
        && frame.Header.SampledAtMs <= IceHeartsPendingUntilMs;

    /// <summary>获取冰相普通法术（冰结/冰冻/高冰冻/灵极魂）仍在途的预测回蓝增量。</summary>
    public uint GetPendingIceMpGain(ICombatFrame frame, in BlackMageGauge gauge)
    {
        if (!gauge.InUmbralIce || PendingIceMpGainAmount == 0 || frame.Header.SampledAtMs > PendingIceMpGainUntilMs)
            return 0;

        if (frame.Player.CurrentMp is { } mp && mp > PendingIceMpBaseline)
            return 0;

        return PendingIceMpGainAmount;
    }

    /// <summary>判断当前是否处于刚完成切冰/切火长读条等待量谱翻转的宽限期内。</summary>
    public bool IsElementTransitionPending(ICombatFrame frame, in BlackMageGauge gauge) =>
        frame.Header.SampledAtMs <= ElementTransitionUntilMs
        && ElementTransition switch
        {
            BlackMageElementTransition.ToUmbralIce => gauge.InAstralFire,
            BlackMageElementTransition.ToAstralFire => gauge.InUmbralIce,
            _ => false,
        };

    /// <summary>判断星灵移位切火/切冰状态是否仍在服务端回包宽限期内。</summary>
    public bool IsTransposeEffectPending(ICombatFrame frame, byte level, in BlackMageGauge gauge, bool iceMpPending, uint? effectiveIceMp)
    {
        if (gauge.InUmbralIce)
        {
            if (TransposeDirection == BlackMageElementTransition.ToAstralFire
                && frame.Header.SampledAtMs <= TransposePendingUntilMs)
            {
                return true;
            }

            return (gauge.UmbralIceStacks >= ElementStackCap || (level < BlizzardIIILevel && effectiveIceMp >= 9_000))
                && (effectiveIceMp >= 9_000 || iceMpPending)
                && FrameQuery.Action(frame, Transpose.Key) is { CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
                && tr.CooldownDurationMs - tr.CooldownRemainingMs <= TransposeEffectGraceMs;
        }

        if (gauge.InAstralFire)
        {
            if (TransposeDirection == BlackMageElementTransition.ToUmbralIce
                && frame.Header.SampledAtMs <= TransposePendingUntilMs)
            {
                return true;
            }

            return gauge.AstralFireStacks >= ElementStackCap
                && (frame.Player.CurrentMp ?? 0) < DespairMinMp
                && (level < FlareStarLevel || gauge.AstralSoulStacks < AstralSoulCap)
                && FrameQuery.Action(frame, Transpose.Key) is { CooldownDurationMs: > 0, CooldownRemainingMs: > 0 } tr
                && tr.CooldownDurationMs - tr.CooldownRemainingMs <= TransposeEffectGraceMs;
        }

        return false;
    }

    /// <summary>判断单体「星灵移位进冰 + 瞬发冰封 III」流程是否仍在宽限期内。</summary>
    public bool IsStarSpiritEntryActive(ICombatFrame frame) =>
        frame.Header.SampledAtMs <= StarSpiritEntryUntilMs;

    /// <summary>判断玩家当前是否已停稳且连续静止达到指定阈值。</summary>
    public bool IsSettled(ICombatFrame frame, long minStationaryMs) =>
        frame.Player.IsMoving != true && StationaryDurationMs >= minStationaryMs;
}

/// <summary>
/// 黑魔法师跨帧运行态追踪器：由 <see cref="Observe"/> 与提交后钩子维护星灵移位宽限、
/// 冰相回蓝/灵极心待生效窗口、元素切换防重放、战斗起始基准与移动/失目标时长，向求值阶段提供不可变值快照。
/// </summary>
internal sealed class BlackMageTracker
{
    private const long IcePendingGraceMs = 1_500;
    private const long ElementTransitionGraceMs = 1_200;
    private const long FailureLookupWindowMs = 5_000;

    private readonly MotionStateTracker _motion = new();
    private bool _inCombat;
    private long _combatStartSampledAtMs = long.MinValue;
    private byte _lastUmbralHearts;
    private bool _lastInstantReady;
    private bool _lastFirestarter;

    private uint? _lastCastActionId;
    private long _lastCastRemainingMs = long.MaxValue;
    private bool _lastCastStartedInUmbralIce;
    private bool _lastCastStartedInAstralFire;
    private byte _lastCastStartUiStacks;
    private uint _lastCastStartMp;

    private long _iceMpRestorePendingUntilMs = long.MinValue;
    private long _iceHeartsPendingUntilMs = long.MinValue;
    private uint _icePendingActionId;
    private ActionCatalogKey _icePendingActionKey;

    private long _pendingIceMpGainUntilMs = long.MinValue;
    private uint _pendingIceMpGainAmount;
    private uint _pendingIceMpBaseline;
    private uint _pendingIceMpActionId;
    private ActionCatalogKey _pendingIceMpActionKey;

    private BlackMageElementTransition _elementTransition;
    private long _elementTransitionUntilMs = long.MinValue;
    private uint _elementTransitionActionId;
    private ActionCatalogKey _elementTransitionActionKey;

    private long _transposePendingUntilMs = long.MinValue;
    private BlackMageElementTransition _transposeDirection;
    private long _starSpiritEntryUntilMs = long.MinValue;
    private long _handledInstantSequence;
    private SelfBurstCadenceTracker _burstCadence;

    /// <summary>重置所有跨帧追踪状态。</summary>
    public void Reset()
    {
        _motion.Reset();
        _inCombat = false;
        _combatStartSampledAtMs = long.MinValue;
        _lastUmbralHearts = 0;
        _lastInstantReady = false;
        _lastFirestarter = false;

        _lastCastActionId = null;
        _lastCastRemainingMs = long.MaxValue;
        _lastCastStartedInUmbralIce = false;
        _lastCastStartedInAstralFire = false;
        _lastCastStartUiStacks = 0;
        _lastCastStartMp = 0;

        ClearIceHeartAndMpPending();
        ClearPendingIceMpGain();
        ClearElementTransition();

        _transposePendingUntilMs = long.MinValue;
        _transposeDirection = BlackMageElementTransition.None;
        _starSpiritEntryUntilMs = long.MinValue;
        _handledInstantSequence = 0;
        _burstCadence.Reset();
    }

    /// <summary>在每帧更新时观测战斗起止、自身爆发节拍、冰相回蓝/灵极心窗口、切冰切火宽限、星灵移位回落与移动/失目标状态。</summary>
    public void Observe(ICombatFrame frame, bool hasAttackTarget)
    {
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_inCombat)
            _combatStartSampledAtMs = frame.Header.SampledAtMs;
        else if (!inCombat)
            _combatStartSampledAtMs = long.MinValue;
        _inCombat = inCombat;

        var leyLinesActive = HasOwnedStatus(frame, LeyLinesStatus);
        if (inCombat)
        {
            var ownBurstActive = leyLinesActive || FrameQuery.RecentlyUsedAction(frame, Amplifier.Key, 20_000);
            _burstCadence.ObserveOwnBurst(frame, ownBurstActive);
        }
        else
        {
            _burstCadence.ObserveOwnBurst(frame, false);
        }

        var gauge = frame.JobGauge?.BlackMage;
        var nowMs = frame.Header.SampledAtMs;
        var mp = frame.Player.CurrentMp ?? 0;
        var inUi = gauge is { InUmbralIce: true };
        var inAf = gauge is { InAstralFire: true };
        var ui = gauge?.UmbralIceStacks ?? 0;
        var uh = gauge?.UmbralHearts ?? 0;

        if ((_transposeDirection == BlackMageElementTransition.ToAstralFire && !inUi)
            || (_transposeDirection == BlackMageElementTransition.ToUmbralIce && !inAf)
            || nowMs > _transposePendingUntilMs)
        {
            _transposePendingUntilMs = long.MinValue;
            _transposeDirection = BlackMageElementTransition.None;
        }

        if (!inCombat
            || frame.Player.IsDead == true
            || (inUi && ui >= ElementStackCap)
            || nowMs > _starSpiritEntryUntilMs)
        {
            _starSpiritEntryUntilMs = long.MinValue;
        }

        // 1. 清理已满足或失效的待生效窗口（离冰/离火、已回蓝/满心、超时或施法取消/拒绝）。
        if (!inUi || (uh >= UmbralHeartCap && mp >= 9_000) || nowMs > Math.Max(_iceMpRestorePendingUntilMs, _iceHeartsPendingUntilMs))
        {
            ClearIceHeartAndMpPending();
        }
        else
        {
            if (uh >= UmbralHeartCap)
                _iceHeartsPendingUntilMs = long.MinValue;
            if (mp >= 9_000)
                _iceMpRestorePendingUntilMs = long.MinValue;
            if (_icePendingActionId != 0
                && (HasCastCancelledEvent(frame, _icePendingActionId)
                    || IsLatestActionFailed(frame, _icePendingActionKey, _icePendingActionId)))
            {
                ClearIceHeartAndMpPending();
            }
        }

        if (!inUi
            || mp > _pendingIceMpBaseline
            || nowMs > _pendingIceMpGainUntilMs
            || (_pendingIceMpActionId != 0
                && (HasCastCancelledEvent(frame, _pendingIceMpActionId)
                    || IsLatestActionFailed(frame, _pendingIceMpActionKey, _pendingIceMpActionId))))
        {
            ClearPendingIceMpGain();
        }

        if ((_elementTransition == BlackMageElementTransition.ToUmbralIce && !inAf)
            || (_elementTransition == BlackMageElementTransition.ToAstralFire && !inUi)
            || nowMs > _elementTransitionUntilMs
            || (_elementTransitionActionId != 0
                && (HasCastCancelledEvent(frame, _elementTransitionActionId)
                    || IsLatestActionFailed(frame, _elementTransitionActionKey, _elementTransitionActionId))))
        {
            ClearElementTransition();
        }

        var currentInstantReady = HasOwnedStatus(frame, SwiftcastStatus) || HasOwnedStatus(frame, TriplecastStatus);
        var currentFirestarter = HasOwnedStatus(frame, FirestarterStatus);
        var isCasting = frame.Player.IsCasting == true;

        // 2. 观测读条滑步完成（无 CastCancelled / 拒绝）或 ActionEffect / CastFinished 事件。
        if (!isCasting && _lastCastActionId is { } completedCastId && _lastCastRemainingMs <= 500)
        {
            var castKey = KeyForActionId(completedCastId);
            if (!HasCastCancelledEvent(frame, completedCastId)
                && !IsLatestActionFailed(frame, castKey, completedCastId))
            {
                ApplyCompletedCast(
                    nowMs,
                    completedCastId,
                    castKey,
                    inUi,
                    inAf,
                    _lastCastStartedInUmbralIce,
                    _lastCastStartedInAstralFire,
                    _lastCastStartUiStacks > 0 ? _lastCastStartUiStacks : ui,
                    _lastCastStartMp,
                    mp,
                    uh);
            }
        }

        ObserveCompletedEvents(frame, nowMs, inUi, inAf, ui, mp, uh);
        ObserveInstantExecutionHistory(frame, nowMs, inUi, inAf, ui, mp, uh, currentInstantReady, currentFirestarter);

        // 3. 兼容仅观测灵极心跃迁（无读条事件快照）的轻量帧测试。
        if (inUi && ui >= ElementStackCap && mp < 9_000 && uh >= UmbralHeartCap && _lastUmbralHearts < UmbralHeartCap)
        {
            _iceMpRestorePendingUntilMs = nowMs + IcePendingGraceMs;
            _iceHeartsPendingUntilMs = long.MinValue;
        }

        _lastUmbralHearts = uh;
        _lastInstantReady = currentInstantReady;
        _lastFirestarter = currentFirestarter;

        if (isCasting && frame.Player.CastActionId is { } castingId and > 0)
        {
            if (_lastCastActionId != castingId)
            {
                _lastCastStartedInUmbralIce = inUi;
                _lastCastStartedInAstralFire = inAf;
                _lastCastStartUiStacks = ui;
                _lastCastStartMp = mp;
            }
            _lastCastActionId = castingId;
            _lastCastRemainingMs = frame.Player.CastRemainingMs ?? long.MaxValue;
        }
        else
        {
            _lastCastActionId = null;
            _lastCastRemainingMs = long.MaxValue;
            _lastCastStartedInUmbralIce = false;
            _lastCastStartedInAstralFire = false;
            _lastCastStartUiStacks = 0;
            _lastCastStartMp = 0;
        }

        _motion.Observe(frame, hasAttackTarget);
    }

    /// <summary>在决策提交后记录星灵移位或瞬发冰相/切相法术的待生效窗口。</summary>
    public void TrackPostDecision(ICombatFrame frame, in ResolverResult result, string? matchedRuleId = null)
    {
        if (result.Outcome != ResolverOutcome.Execute)
            return;

        var key = result.Intent.ActionKey;
        var gauge = frame.JobGauge?.BlackMage;
        var nowMs = frame.Header.SampledAtMs;

        if (key == Transpose.Key
            && matchedRuleId == BlackMageOgcdRules.TransposeStarSpiritRuleId
            && gauge is { InAstralFire: true })
        {
            _starSpiritEntryUntilMs = nowMs + BlackMageTrackerSnapshot.StarSpiritEntryGraceMs;
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, Transpose.CanonicalId, Transpose.Key);
            return;
        }

        if (key == Transpose.Key && gauge is { UmbralIceStacks: > 0 })
        {
            _transposePendingUntilMs = nowMs + BlackMageTrackerSnapshot.TransposeEffectGraceMs;
            _transposeDirection = BlackMageElementTransition.ToAstralFire;
            return;
        }

        if (key == Transpose.Key && gauge is { AstralFireStacks: > 0 })
        {
            _transposePendingUntilMs = nowMs + BlackMageTrackerSnapshot.TransposeEffectGraceMs;
            _transposeDirection = BlackMageElementTransition.ToUmbralIce;
            return;
        }

        if (gauge is not { } g)
            return;

        var instantReady = HasOwnedStatus(frame, SwiftcastStatus) || HasOwnedStatus(frame, TriplecastStatus);
        var firestarter = HasOwnedStatus(frame, FirestarterStatus);
        var mp = frame.Player.CurrentMp ?? 0;

        if (key == UmbralSoul.Key)
        {
            if (g.InUmbralIce && mp < MaxMp)
                SetPendingIceMpGain(nowMs, UmbralSoul.CanonicalId, UmbralSoul.Key, g.UmbralIceStacks, mp);
            return;
        }

        var isSpellInstant = instantReady
            || (key == FireIII.Key && firestarter);
        if (!isSpellInstant)
            return;

        if ((key == BlizzardIV.Key || key == Freeze.Key) && g.InUmbralIce)
        {
            var entry = key == BlizzardIV.Key ? BlizzardIV : Freeze;
            SetIceHeartAndMpPending(nowMs, entry.CanonicalId, entry.Key, g.UmbralHearts, mp);
        }
        else if ((key == Blizzard.Key || key == BlizzardII.Key || key == HighBlizzardII.Key) && g.InUmbralIce && mp < MaxMp)
        {
            var entry = key == Blizzard.Key ? Blizzard : key == BlizzardII.Key ? BlizzardII : HighBlizzardII;
            SetPendingIceMpGain(nowMs, entry.CanonicalId, entry.Key, g.UmbralIceStacks, mp);
        }
        else if ((key == BlizzardIII.Key || key == HighBlizzardII.Key) && g.InAstralFire)
        {
            var entry = key == BlizzardIII.Key ? BlizzardIII : HighBlizzardII;
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, entry.CanonicalId, entry.Key);
        }
        else if ((key == FireIII.Key || key == HighFireII.Key) && g.InUmbralIce)
        {
            var entry = key == FireIII.Key ? FireIII : HighFireII;
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, entry.CanonicalId, entry.Key);
        }
    }

    /// <summary>采集当前帧只读追踪器快照（纯函数，不修改任何内部状态）。</summary>
    public BlackMageTrackerSnapshot CaptureSnapshot(ICombatFrame frame) =>
        new(
            _combatStartSampledAtMs,
            _iceMpRestorePendingUntilMs,
            _iceHeartsPendingUntilMs,
            _pendingIceMpGainUntilMs,
            _pendingIceMpGainAmount,
            _pendingIceMpBaseline,
            _elementTransition,
            _elementTransitionUntilMs,
            _transposePendingUntilMs,
            _transposeDirection,
            _starSpiritEntryUntilMs,
            _motion.TargetLostDurationMs(frame),
            _motion.StationaryDurationMs(frame),
            _burstCadence.Snapshot);

    private void ObserveCompletedEvents(
        ICombatFrame frame,
        long nowMs,
        bool inUi,
        bool inAf,
        byte uiStacks,
        uint mp,
        byte uh)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if ((e.Kind != CombatEventKind.ActionEffect && e.Kind != CombatEventKind.CastFinished)
                || e.ErrorCode != ErrorCode.None
                || e.ActorObjectId != playerId)
            {
                continue;
            }

            if (HasCastCancelledEvent(frame, e.ActionId))
                continue;

            var key = KeyForActionId(e.ActionId);
            if (key == default || IsLatestActionFailed(frame, key, e.ActionId))
                continue;

            ApplyCompletedCast(
                nowMs,
                e.ActionId,
                key,
                inUi,
                inAf,
                startedInUi: inUi,
                startedInAf: inAf,
                uiStacks,
                _pendingIceMpActionId == e.ActionId && nowMs <= _pendingIceMpGainUntilMs ? _pendingIceMpBaseline : mp,
                mp,
                uh);
        }
    }

    private void ObserveInstantExecutionHistory(
        ICombatFrame frame,
        long nowMs,
        bool inUi,
        bool inAf,
        byte uiStacks,
        uint mp,
        byte uh,
        bool currentInstantReady,
        bool currentFirestarter)
    {
        if (frame.Player.IsCasting == true || _lastCastActionId is not null)
            return;

        var sinceMs = nowMs - IcePendingGraceMs;
        var entries = frame.ExecutionHistory.Entries.Span;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.Sequence <= _handledInstantSequence
                || entry.OccurredAtMs < sinceMs
                || entry.ActorObjectId != frame.Player.ObjectId
                || entry.State is not (ExecutionHistoryState.Submitted or ExecutionHistoryState.Confirmed))
            {
                continue;
            }

            if (IsLatestActionFailed(frame, entry.ActionKey, entry.ActualId)
                || HasCastCancelledEvent(frame, entry.ActualId))
            {
                _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
                continue;
            }

            var isUmbralSoul = entry.ActionKey == UmbralSoul.Key;
            var isInstant = isUmbralSoul
                || currentInstantReady
                || _lastInstantReady
                || (entry.ActionKey == FireIII.Key && (currentFirestarter || _lastFirestarter));
            if (!isInstant)
                continue;

            var actionId = entry.ActualId != 0 ? entry.ActualId : CanonicalIdForKey(entry.ActionKey);
            if (actionId == 0)
                continue;

            _handledInstantSequence = Math.Max(_handledInstantSequence, entry.Sequence);
            ApplyCompletedCast(
                nowMs,
                actionId,
                entry.ActionKey,
                inUi,
                inAf,
                startedInUi: inUi,
                startedInAf: inAf,
                uiStacks,
                mp,
                mp,
                uh);
        }
    }

    private void ApplyCompletedCast(
        long nowMs,
        uint actionId,
        ActionCatalogKey key,
        bool inUi,
        bool inAf,
        bool startedInUi,
        bool startedInAf,
        byte uiStacks,
        uint baselineMp,
        uint currentMp,
        byte currentUh)
    {
        if ((actionId == BlizzardIV.CanonicalId || actionId == Freeze.CanonicalId) && inUi)
        {
            SetIceHeartAndMpPending(nowMs, actionId, key, currentUh, currentMp);
        }
        else if ((actionId == Blizzard.CanonicalId
                || actionId == BlizzardII.CanonicalId
                || actionId == HighBlizzardII.CanonicalId
                || actionId == UmbralSoul.CanonicalId)
            && inUi
            && (startedInUi || actionId == UmbralSoul.CanonicalId)
            && currentMp < MaxMp)
        {
            SetPendingIceMpGain(nowMs, actionId, key, uiStacks, baselineMp);
        }

        if ((actionId == BlizzardIII.CanonicalId || actionId == HighBlizzardII.CanonicalId) && inAf && startedInAf)
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToUmbralIce, actionId, key);
        }
        else if ((actionId == FireIII.CanonicalId || actionId == HighFireII.CanonicalId) && inUi && startedInUi)
        {
            SetElementTransition(nowMs, BlackMageElementTransition.ToAstralFire, actionId, key);
        }
    }

    private void SetIceHeartAndMpPending(long nowMs, uint actionId, ActionCatalogKey key, byte currentUh, uint currentMp)
    {
        _iceMpRestorePendingUntilMs = currentMp < 9_000 ? nowMs + IcePendingGraceMs : long.MinValue;
        _iceHeartsPendingUntilMs = currentUh < UmbralHeartCap ? nowMs + IcePendingGraceMs : long.MinValue;
        _icePendingActionId = actionId;
        _icePendingActionKey = key;
    }

    private void SetPendingIceMpGain(long nowMs, uint actionId, ActionCatalogKey key, byte uiStacks, uint baselineMp)
    {
        var gain = (uint)MpForUmbralIce(uiStacks);
        if (gain == 0 || baselineMp >= MaxMp)
            return;

        _pendingIceMpGainUntilMs = nowMs + IcePendingGraceMs;
        _pendingIceMpGainAmount = gain;
        _pendingIceMpBaseline = baselineMp;
        _pendingIceMpActionId = actionId;
        _pendingIceMpActionKey = key;
    }

    private void SetElementTransition(long nowMs, BlackMageElementTransition target, uint actionId, ActionCatalogKey key)
    {
        _elementTransition = target;
        _elementTransitionUntilMs = nowMs + ElementTransitionGraceMs;
        _elementTransitionActionId = actionId;
        _elementTransitionActionKey = key;
    }

    private void ClearIceHeartAndMpPending()
    {
        _iceMpRestorePendingUntilMs = long.MinValue;
        _iceHeartsPendingUntilMs = long.MinValue;
        _icePendingActionId = 0;
        _icePendingActionKey = default;
    }

    private void ClearPendingIceMpGain()
    {
        _pendingIceMpGainUntilMs = long.MinValue;
        _pendingIceMpGainAmount = 0;
        _pendingIceMpBaseline = 0;
        _pendingIceMpActionId = 0;
        _pendingIceMpActionKey = default;
    }

    private void ClearElementTransition()
    {
        _elementTransition = BlackMageElementTransition.None;
        _elementTransitionUntilMs = long.MinValue;
        _elementTransitionActionId = 0;
        _elementTransitionActionKey = default;
    }

    private static bool HasOwnedStatus(ICombatFrame frame, uint statusId)
    {
        if (FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, statusId) is > 0)
            return true;

        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId
                && status.SourceObjectId == playerId
                && status.StatusId == statusId
                && status.RemainingMs is > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasCastCancelledEvent(ICombatFrame frame, uint actionId)
    {
        var events = frame.Events.Events.Span;
        var playerId = frame.Player.ObjectId;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.CastCancelled
                && e.ActorObjectId == playerId
                && (e.ActionId == actionId || e.ActionId == 0))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsLatestActionFailed(ICombatFrame frame, ActionCatalogKey key, uint actionId)
    {
        var entries = frame.ExecutionHistory.Entries.Span;
        var sinceMs = frame.Header.SampledAtMs - FailureLookupWindowMs;
        var found = false;
        ExecutionHistoryEntry latest = default;
        for (var i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            if (entry.OccurredAtMs < sinceMs)
                continue;
            var matched = key != default ? entry.ActionKey == key : (actionId != 0 && entry.ActualId == actionId);
            if (!matched)
                continue;
            if (!found || entry.Sequence > latest.Sequence)
            {
                latest = entry;
                found = true;
            }
        }

        return found && latest.State is ExecutionHistoryState.Cancelled
            or ExecutionHistoryState.Rejected
            or ExecutionHistoryState.TimedOut;
    }

    private static ActionCatalogKey KeyForActionId(uint actionId)
    {
        if (actionId == BlizzardIV.CanonicalId) return BlizzardIV.Key;
        if (actionId == Freeze.CanonicalId) return Freeze.Key;
        if (actionId == Blizzard.CanonicalId) return Blizzard.Key;
        if (actionId == BlizzardII.CanonicalId) return BlizzardII.Key;
        if (actionId == HighBlizzardII.CanonicalId) return HighBlizzardII.Key;
        if (actionId == UmbralSoul.CanonicalId) return UmbralSoul.Key;
        if (actionId == BlizzardIII.CanonicalId) return BlizzardIII.Key;
        if (actionId == FireIII.CanonicalId) return FireIII.Key;
        if (actionId == HighFireII.CanonicalId) return HighFireII.Key;
        return default;
    }

    private static uint CanonicalIdForKey(ActionCatalogKey key)
    {
        if (key == BlizzardIV.Key) return BlizzardIV.CanonicalId;
        if (key == Freeze.Key) return Freeze.CanonicalId;
        if (key == Blizzard.Key) return Blizzard.CanonicalId;
        if (key == BlizzardII.Key) return BlizzardII.CanonicalId;
        if (key == HighBlizzardII.Key) return HighBlizzardII.CanonicalId;
        if (key == UmbralSoul.Key) return UmbralSoul.CanonicalId;
        if (key == BlizzardIII.Key) return BlizzardIII.CanonicalId;
        if (key == FireIII.Key) return FireIII.CanonicalId;
        if (key == HighFireII.Key) return HighFireII.CanonicalId;
        return 0;
    }
}
