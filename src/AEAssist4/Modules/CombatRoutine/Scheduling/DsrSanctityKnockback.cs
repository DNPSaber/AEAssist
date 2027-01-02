using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>识别骑神圣杖陨石及二塔的防击退校验窗口，兼顾未选择时间轴或途中重载。</summary>
internal sealed class DsrSanctityKnockback : IEncounterCombatHook
{
    internal const uint TerritoryId = 968;
    private const uint SanctityCastId = 25569;
    private const uint CometCastId = 25576;
    private const uint CometImpactId = 25577;
    private const uint SecondTowerCastId = 28650;
    private const uint KingThordanDataId = 12604;
    internal const uint GrinnauxDataId = 12602;
    internal const uint FaithUnmovingCastId = 25308;
    // 圣杖在 p1 约 94.8s 开始，旧预测约 136s，坚定信仰约 145s 结算。
    // 覆盖 10s 的最大击退提前量，并在骑神重新可选前结束守卫。
    private const long PhaseWindowStartMs = 125_000;
    private const long PhaseWindowEndMs = 152_000;
    private const long CastWindowStartMs = 30_000;
    private const long CastWindowEndMs = 57_000;

    private readonly Func<TimelinePhaseState>? _phaseProvider;
    private ulong _sessionId;
    private long? _lastCombatElapsedMs;
    private long? _sanctityStartedAtMs;
    private long? _fallbackEndsAtMs;

    /// <summary>构造骑神圣杖防击退钩子。</summary>
    public DsrSanctityKnockback(Func<TimelinePhaseState>? phaseProvider = null)
    {
        _phaseProvider = phaseProvider;
    }

    /// <inheritdoc />
    uint IEncounterCombatHook.TerritoryId => TerritoryId;

    /// <inheritdoc />
    public bool TryEvaluateKnockbackOverride(in CombatFrame frame, out long? knockbackAtMs)
    {
        var phase = _phaseProvider is not null ? _phaseProvider() : default;
        if (!Observe(in frame, phase))
        {
            knockbackAtMs = null;
            return false;
        }

        var remaining = frame.GetDistantCastRemainingMs(GrinnauxDataId, FaithUnmovingCastId, 4f);
        knockbackAtMs = remaining is { } ms ? frame.Header.SampledAtMs + ms : null;
        return true;
    }

    /// <inheritdoc />
    public void Reset()
    {
        _lastCombatElapsedMs = null;
        _sanctityStartedAtMs = null;
        _fallbackEndsAtMs = null;
    }

    /// <summary>记录本拉观察到的圣杖信号，并返回本帧是否处于校验窗口。</summary>
    public bool Observe(in CombatFrame frame, TimelinePhaseState phase)
    {
        if (frame.Header.TerritoryId != TerritoryId
            || frame.Encounter is not { InCombat: true, DutyState: DutyState.InProgress })
        {
            Reset();
            return false;
        }

        var elapsed = frame.Encounter.CombatElapsedMs;
        if (_sessionId != frame.Header.RuntimeSessionId || elapsed < _lastCombatElapsedMs)
        {
            _sanctityStartedAtMs = null;
            _fallbackEndsAtMs = null;
        }
        _sessionId = frame.Header.RuntimeSessionId;
        _lastCombatElapsedMs = elapsed;

        if (phase.PhaseId == "p5")
            return false;

        var now = frame.Header.SampledAtMs;
        if (_sanctityStartedAtMs is null)
        {
            foreach (ref readonly var ev in frame.Events.Events.Span)
            {
                if (ev is { Kind: CombatEventKind.CastStarted, ActionId: SanctityCastId })
                {
                    _sanctityStartedAtMs = ev.ObservedAtMs;
                    break;
                }
            }
        }
        if (_sanctityStartedAtMs is null)
        {
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (entity is { IsCasting: true, CastActionId: SanctityCastId })
                {
                    _sanctityStartedAtMs = now;
                    break;
                }
            }
        }

        if (_sanctityStartedAtMs is { } startedAt)
            return now - startedAt is >= CastWindowStartMs and <= CastWindowEndMs;

        if (_fallbackEndsAtMs is null)
        {
            foreach (ref readonly var ev in frame.Events.Events.Span)
            {
                var duration = ev switch
                {
                    { Kind: CombatEventKind.CastStarted, ActionId: CometCastId } => 30_000,
                    { Kind: CombatEventKind.CastStarted, ActionId: SecondTowerCastId } => 15_000,
                    { Kind: CombatEventKind.ActionEffect, ActionId: CometImpactId } => 15_000,
                    _ => 0
                };
                if (duration > 0)
                {
                    _fallbackEndsAtMs = ev.ObservedAtMs + duration;
                    break;
                }
            }
        }
        if (now <= _fallbackEndsAtMs)
            return true;

        var hasKingThordan = false;
        var hasUntargetableKingThordan = false;
        var hasFaithCast = false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (_fallbackEndsAtMs is null)
            {
                if (entity is { IsCasting: true, CastActionId: CometCastId })
                    _fallbackEndsAtMs = now + 30_000;
                else if (entity is { IsCasting: true, CastActionId: SecondTowerCastId })
                    _fallbackEndsAtMs = now + 15_000;
            }
            hasKingThordan |= entity is { DataId: KingThordanDataId, IsDead: not true };
            hasUntargetableKingThordan |= entity is
                { DataId: KingThordanDataId, InCombat: true, IsTargetable: false, IsDead: false };
            hasFaithCast |= entity is { DataId: GrinnauxDataId, IsCasting: true, CastActionId: FaithUnmovingCastId };
        }
        return now <= _fallbackEndsAtMs
            || phase is { PhaseId: "p1", PhaseElapsedMs: >= PhaseWindowStartMs and <= PhaseWindowEndMs }
            || (_fallbackEndsAtMs is null && hasKingThordan && hasFaithCast)
            || (_fallbackEndsAtMs is null && phase.PhaseId is null && hasUntargetableKingThordan);
    }

    /// <summary>创建宿主内置的副本战斗钩子集合（零硬编码泄漏至 <see cref="CombatRoutineService"/>）。</summary>
    internal static IEncounterCombatHook[] CreateDefaultHooks(Func<TimelinePhaseState>? phaseProvider) =>
        [new DsrSanctityKnockback(phaseProvider)];
}
