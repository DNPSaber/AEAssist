using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 统一可行走域（全形状空洞线段/格心判断）、时间窗危险求值器（常驻与离散分离）与炮台模式纯评估器单元测试。
/// </summary>
public sealed class UnifiedGeometryAndRegimeTests
{
    [Fact]
    public void HasObstacleDomain_ReflectsCompositeAndFloorGridOnly()
    {
        var circleDomain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        Assert.False(circleDomain.HasObstacleDomain);

        var unbounded = WalkableDomain.FromArena(ArenaBounds.CreateUnbounded());
        Assert.False(unbounded.HasObstacleDomain);

        var outer = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        ReadOnlySpan<ArenaBounds> holes = [ArenaBounds.CreateCircle(Vector2.Zero, 4f)];
        var compositeDomain = WalkableDomain.FromArena(ArenaBounds.CreateComposite(outer, holes));
        Assert.True(compositeDomain.HasObstacleDomain);

        var fg = new DynamicFloorGrid();
        fg.SetAnchorCenteredAt(Vector2.Zero, elevationY: 0f);
        fg.SetCellState(DynamicFloorGrid.GridSide / 2, DynamicFloorGrid.GridSide / 2, DynamicFloorCellState.Walkable, 0f);
        var gridDomain = new WalkableDomain(ArenaBounds.CreateCircle(Vector2.Zero, 20f), floorGrid: fg);
        Assert.True(gridDomain.HasObstacleDomain);
    }

    [Fact]
    public void WalkableDomain_CircleHole_BlocksChordCutAndInnerCell_AllowsOutsideChordAndEdgeCell()
    {
        var outer = ArenaBounds.CreateCircle(Vector2.Zero, 20f, playerEdgeInsetYalms: 0.5f);
        ReadOnlySpan<ArenaBounds> holes = [ArenaBounds.CreateCircle(Vector2.Zero, 5f)];
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateComposite(outer, holes));

        // 穿过圆洞的弦（即使两端可行走）必须被连续拒绝；远离洞缘（>= 5.5y）的弦必须放行。
        Assert.False(domain.IsSegmentWalkable(new Vector2(-10f, 3f), new Vector2(10f, 3f), 0f, 2f));
        Assert.False(domain.IsSegmentWalkable(new Vector2(-10f, 5.2f), new Vector2(10f, 5.2f), 0f, 2f));
        Assert.True(domain.IsSegmentWalkable(new Vector2(-10f, 6.0f), new Vector2(10f, 6.0f), 0f, 2f));

        // 完全位于圆洞禁区内的粗格必须不可通行；跨越洞缘的粗格必须保留可行走性。
        Assert.False(domain.EvaluateCellWalkability(Vector2.Zero, halfSize: 1.5f, nowSec: 0f));
        Assert.False(domain.EvaluateCellWalkability(new Vector2(2f, 2f), halfSize: 1.0f, nowSec: 0f));
        Assert.True(domain.EvaluateCellWalkability(new Vector2(5.5f, 0f), halfSize: 1.0f, nowSec: 0f));
    }

    [Fact]
    public void WalkableDomain_RotatedRectHole_BlocksChordCutAndInnerCell()
    {
        var outer = ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f, playerEdgeInsetYalms: 0.5f);
        // 45° 旋转矩形空洞（半宽 3y、半长 6y）。
        ReadOnlySpan<ArenaBounds> holes = [ArenaBounds.CreateRect(Vector2.Zero, 3f, 6f, MathF.PI * 0.25f)];
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateComposite(outer, holes));

        // 沿着 (1, 1) 主轴延伸至 ±4.24y 附近；横切洞体的线段必须被拒，远离角点的线段必须放行。
        Assert.False(domain.IsSegmentWalkable(new Vector2(0f, 6f), new Vector2(6f, 0f), 0f, 2f));
        Assert.True(domain.IsSegmentWalkable(new Vector2(-12f, 12f), new Vector2(12f, 12f), 0f, 2f));

        // 洞内粗格被剔除，洞外远角粗格可通行，斜向边缘跨界粗格保留。
        Assert.False(domain.EvaluateCellWalkability(Vector2.Zero, halfSize: 1.0f, nowSec: 0f));
        Assert.True(domain.EvaluateCellWalkability(new Vector2(5f, 5f), halfSize: 1.0f, nowSec: 0f));
        Assert.True(domain.EvaluateCellWalkability(new Vector2(10f, 10f), halfSize: 1.0f, nowSec: 0f));
    }

    [Fact]
    public void WalkableDomain_ConvexPolygonHole_BlocksChordCutAndInnerCell()
    {
        var outer = ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f, playerEdgeInsetYalms: 0.5f);
        ReadOnlySpan<Vector2> diamond =
        [
            new(0f, 5f),
            new(5f, 0f),
            new(0f, -5f),
            new(-5f, 0f)
        ];
        ReadOnlySpan<ArenaBounds> holes = [ArenaBounds.CreateConvexPolygon(diamond)];
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateComposite(outer, holes));

        Assert.False(domain.IsSegmentWalkable(new Vector2(-8f, 1f), new Vector2(8f, 1f), 0f, 2f));
        Assert.True(domain.IsSegmentWalkable(new Vector2(-8f, 7f), new Vector2(8f, 7f), 0f, 2f));
        Assert.False(domain.EvaluateCellWalkability(Vector2.Zero, halfSize: 1.5f, nowSec: 0f));
        Assert.True(domain.EvaluateCellWalkability(new Vector2(4f, 4f), halfSize: 1.0f, nowSec: 0f));
    }

    [Fact]
    public void WalkableDomain_ComplexPolygonHole_BlocksChordCutAndDeepInnerCell()
    {
        ReadOnlySpan<Vector2> outerVerts =
        [
            new(-20f, -20f),
            new(20f, -20f),
            new(20f, 20f),
            new(-20f, 20f)
        ];
        ReadOnlySpan<Vector2> lShapeHole =
        [
            new(-6f, -6f),
            new(6f, -6f),
            new(6f, 0f),
            new(0f, 0f),
            new(0f, 6f),
            new(-6f, 6f)
        ];
        var complex = ComplexPolygonArena.Create(
            new[] { outerVerts.ToArray() },
            new[] { lShapeHole.ToArray() });
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateComplexPolygon(complex, playerEdgeInsetYalms: 0.5f));

        // 穿过 L 型洞水平臂与垂直臂均须拒绝；右上象限空地须放行。
        Assert.False(domain.IsSegmentWalkable(new Vector2(-10f, -3f), new Vector2(10f, -3f), 0f, 2f));
        Assert.True(domain.IsSegmentWalkable(new Vector2(2f, 8f), new Vector2(12f, 8f), 0f, 2f));

        // 复合外框包裹 ComplexPolygon 洞时，EvaluateCellWalkability 也须剔除深处内格。
        var outerRect = ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f, playerEdgeInsetYalms: 0.5f);
        var cpHole = ArenaBounds.CreateComplexPolygon(ComplexPolygonArena.FromPolygon(lShapeHole));
        ReadOnlySpan<ArenaBounds> holes = [cpHole];
        var compositeDomain = WalkableDomain.FromArena(ArenaBounds.CreateComposite(outerRect, holes));
        Assert.False(compositeDomain.EvaluateCellWalkability(new Vector2(-3f, -3f), halfSize: 0.75f, nowSec: 0f));
        Assert.True(compositeDomain.EvaluateCellWalkability(new Vector2(3f, 3f), halfSize: 0.75f, nowSec: 0f));
    }

    [Fact]
    public void WalkableDomain_IsSegmentWalkable_RespectsAllowExitStartBlocked()
    {
        var outer = ArenaBounds.CreateCircle(Vector2.Zero, 20f, playerEdgeInsetYalms: 0.5f);
        ReadOnlySpan<ArenaBounds> holes = [ArenaBounds.CreateCircle(Vector2.Zero, 5f)];
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateComposite(outer, holes));

        // 从洞内出发向外走出：禁止退出起点受阻时为 false，允许时单调脱出至合法点为 true。
        Assert.False(domain.IsSegmentWalkable(Vector2.Zero, new Vector2(8f, 0f), 0f, 1f, allowExitStartBlocked: false));
        Assert.True(domain.IsSegmentWalkable(Vector2.Zero, new Vector2(8f, 0f), 0f, 1f, allowExitStartBlocked: true));
    }

    [Fact]
    public void HazardTemporalEvaluator_ContinuousHazard_AffectsMinSdfButNotDiscreteDeadline()
    {
        var continuous = new HazardPrimitive
        {
            Id = 1u,
            Kind = HazardKind.Circle,
            Origin = Vector2.Zero,
            Param1 = 5f,
            StartSec = 10f,
            EndSec = 3610f,
            DangerWeight = 1f,
            IsContinuousAvoidance = true
        };
        var discrete = new HazardPrimitive
        {
            Id = 2u,
            Kind = HazardKind.Circle,
            Origin = Vector2.Zero,
            Param1 = 5f,
            StartSec = 12f,
            EndSec = 13f,
            DangerWeight = 1f,
            IsContinuousAvoidance = false
        };

        ReadOnlySpan<HazardPrimitive> onlyContinuous = [continuous];
        var minSdfIncluded = HazardTemporalEvaluator.EvaluateWindowMinSdf(
            onlyContinuous, Vector2.Zero, fromSec: 10f, toSec: 15f, snapshotCushionSec: 0.35f, safetyMarginYalms: 0.25f,
            out var threatOnlyCont, includeContinuousInMinSdf: true);
        Assert.True(minSdfIncluded < 0f);
        Assert.True(float.IsPositiveInfinity(threatOnlyCont));

        var minSdfExcluded = HazardTemporalEvaluator.EvaluateWindowMinSdf(
            onlyContinuous, Vector2.Zero, fromSec: 10f, toSec: 15f, snapshotCushionSec: 0.35f, safetyMarginYalms: 0.25f,
            out var threatExcluded, includeContinuousInMinSdf: false);
        Assert.True(float.IsPositiveInfinity(minSdfExcluded));
        Assert.True(float.IsPositiveInfinity(threatExcluded));

        ReadOnlySpan<HazardPrimitive> both = [continuous, discrete];
        var combinedSdf = HazardTemporalEvaluator.EvaluateWindowMinSdf(
            both, Vector2.Zero, fromSec: 10f, toSec: 15f, snapshotCushionSec: 0.35f, safetyMarginYalms: 0.25f,
            out var combinedThreat, includeContinuousInMinSdf: true);
        Assert.True(combinedSdf < 0f);
        Assert.Equal(12f, combinedThreat, precision: 3);
    }

    [Fact]
    public void HazardTemporalEvaluator_InstantAndNaNAndFilters_BehaveSafely()
    {
        var active = new HazardPrimitive
        {
            Id = 1u,
            Kind = HazardKind.Circle,
            Origin = Vector2.Zero,
            Param1 = 4f,
            StartSec = 10.2f,
            EndSec = 11f,
            DangerWeight = 1f
        };
        var zeroWeight = active with { Id = 2u, Param1 = 10f, DangerWeight = 0f };
        var knockback = active with { Id = 3u, Kind = HazardKind.KnockbackPreImage, Param1 = 12f };
        ReadOnlySpan<HazardPrimitive> instantList = [active];

        // 10.0s 尚未进入 10.2s 原语但已在 0.35s 缓冲窗内。
        Assert.True(HazardTemporalEvaluator.EvaluateInstantMinSdf(instantList, Vector2.Zero, 10.0f, 0.25f, 0.35f) < 0f);
        Assert.True(float.IsPositiveInfinity(HazardTemporalEvaluator.EvaluateInstantMinSdf(instantList, Vector2.Zero, 10.0f, 0.25f, 0f)));

        ReadOnlySpan<HazardPrimitive> filteredList = [zeroWeight, knockback];
        var sdf = HazardTemporalEvaluator.EvaluateWindowMinSdf(
            filteredList, Vector2.Zero, 10f, 12f, 0.35f, 0.25f, out _,
            skipNonPositiveWeight: true, skipKnockbackPreImage: true);
        Assert.True(float.IsPositiveInfinity(sdf));

        // NaN 坐标必须安全退化为 NegativeInfinity。
        var nanSdf = HazardTemporalEvaluator.EvaluateInstantMinSdf(instantList, new Vector2(float.NaN, 0f), 10.5f, 0.25f);
        Assert.Equal(float.NegativeInfinity, nanSdf);
    }

    [Fact]
    public void TurretRegimeEvaluator_ContinuousAvoidance_RespectsConcurrentDiscreteDeadline()
    {
        var pureContinuous = new TurretRegimeInput
        {
            TurretModeEnabled = true,
            PlanNeedsMove = true,
            Tier = SolveTier.L0Analytic,
            EffectiveDeadlineSec = float.PositiveInfinity,
            SlackSec = float.PositiveInfinity,
            SlackWithSprint = float.PositiveInfinity,
            IsInsideContinuousAvoidance = true,
            IsCasting = true,
            CastWaitSec = 1.0f,
            SlideWindowSec = 0.45f
        };
        var dPure = TurretRegimeEvaluator.Evaluate(in pureContinuous);
        Assert.True(dPure.IsContinuousEscapeMove);
        Assert.False(dPure.HasUrgentDiscreteDeadline);
        Assert.Equal(CasterMovementRegime.PlannedInstant, dPure.Regime);
        Assert.True(dPure.MovePermittedNow);
        Assert.False(dPure.MustInterruptCast);
        Assert.Equal(0f, dPure.TimeUntilMandatoryMoveSec);
        Assert.Equal(GuideUrgencyTier.Comfortable, dPure.UrgencyTier);

        // 并发紧迫离散死线（slack < 0 & 疾跑可救）：禁止被 PlannedInstant 覆写。
        var concurrentUrgent = pureContinuous with
        {
            EffectiveDeadlineSec = 11f,
            NowSec = 10f,
            SlackSec = -0.2f,
            SlackWithSprint = 0.3f,
            WantSprint = true,
            MinSdf = 0.5f
        };
        var dUrgent = TurretRegimeEvaluator.Evaluate(in concurrentUrgent);
        Assert.False(dUrgent.IsContinuousEscapeMove);
        Assert.True(dUrgent.HasUrgentDiscreteDeadline);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, dUrgent.Regime);
        Assert.True(dUrgent.MustInterruptCast);
        Assert.Equal(GuideUrgencyTier.SprintRequired, dUrgent.UrgencyTier);
    }

    [Fact]
    public void TurretRegimeEvaluator_NonTurretMelee_HoldsSafeCastAndInterruptsUnavoidable()
    {
        var safeMeleeCast = new TurretRegimeInput
        {
            TurretModeEnabled = false,
            PlanNeedsMove = true,
            Tier = SolveTier.L2AnalyticRefined,
            EffectiveDeadlineSec = 13f,
            NowSec = 10f,
            BudgetSec = 0.35f,
            SlackSec = 1.5f,
            SlackWithSprint = 2.0f,
            IsCasting = true,
            CastWaitSec = 0.8f,
            SlideWindowSec = 0.45f,
            CombatValueActive = true,
            CombatValueIsCasting = true
        };
        var dHold = TurretRegimeEvaluator.Evaluate(in safeMeleeCast);
        Assert.Equal(CasterMovementRegime.TurretHold, dHold.Regime);
        Assert.False(dHold.NeedsMove);
        Assert.False(dHold.MustInterruptCast);
        Assert.Equal(GuideUrgencyTier.PreviewHold, dHold.UrgencyTier);

        // Unavoidable 且读条超出 slack 仍必须打断求生。
        var unavoidableMeleeCast = safeMeleeCast with
        {
            Tier = SolveTier.Unavoidable,
            SlackSec = 0.2f,
            CastWaitSec = 0.9f
        };
        var dBreak = TurretRegimeEvaluator.Evaluate(in unavoidableMeleeCast);
        Assert.Equal(CasterMovementRegime.EmergencyBreak, dBreak.Regime);
        Assert.True(dBreak.MustInterruptCast);
        Assert.Equal(GuideUrgencyTier.Unavoidable, dBreak.UrgencyTier);
    }

    [Fact]
    public void TurretRegimeEvaluator_PreferStayImmediateMoveRatchetAndNextCastDelay()
    {
        // ImmediateMove 跳过棘轮与站桩，但不打断非紧急读条。
        var immediate = new TurretRegimeInput
        {
            TurretModeEnabled = true,
            HoldPolicyMode = TimelineTurretHoldMode.ImmediateMove,
            PlanNeedsMove = true,
            Tier = SolveTier.L0Analytic,
            EffectiveDeadlineSec = 14f,
            NowSec = 10f,
            SlackSec = 2.0f,
            SlackWithSprint = 2.5f,
            IsCasting = true,
            SlidecastWindowActive = false,
            CastWaitSec = 0.8f,
            SlideWindowSec = 0.45f
        };
        Assert.False(TurretRegimeEvaluator.ShouldConsiderSlidecastRatchet(in immediate, out _));
        var dImm = TurretRegimeEvaluator.Evaluate(in immediate);
        Assert.Equal(CasterMovementRegime.PlannedInstant, dImm.Regime);
        Assert.False(dImm.MovePermittedNow);
        Assert.False(dImm.MustInterruptCast);

        // PreferStay 的 +0.25s 软宽裕可把 sCur = -0.15s 抬至 >= 0 并启用滑步棘轮。
        var preferStay = immediate with
        {
            HoldPolicyMode = TimelineTurretHoldMode.PreferStay,
            SlackSec = 0.85f,
            CastWaitSec = 1.0f
        };
        Assert.True(TurretRegimeEvaluator.ShouldConsiderSlidecastRatchet(in preferStay, out var holdSlack));
        Assert.True(holdSlack >= 0f);
        var dRatchet = TurretRegimeEvaluator.Evaluate(in preferStay, ratchetPlanned: true, ratchetSteps: 2);
        Assert.Equal(CasterMovementRegime.SlidecastRatchet, dRatchet.Regime);
        Assert.Equal((byte)2, dRatchet.SlidecastStepsPlanned);
        Assert.False(dRatchet.MovePermittedNow);

        // 下一发已知读条：仅在可滑步时享受滑步信用。
        var nextCastInput = new TurretRegimeInput
        {
            TurretModeEnabled = true,
            HoldPolicyMode = TimelineTurretHoldMode.Default,
            PlanNeedsMove = true,
            Tier = SolveTier.L0Analytic,
            EffectiveDeadlineSec = 14f,
            NowSec = 10f,
            SlackSec = 1.2f,
            SlackWithSprint = 1.8f,
            IsCasting = false,
            SlideWindowSec = 0.45f,
            NextCastDurationSec = 1.5f,
            NextCastSlidecastEligible = true
        };
        var dDelayEligible = TurretRegimeEvaluator.Evaluate(in nextCastInput);
        Assert.Equal(CasterMovementRegime.TurretHold, dDelayEligible.Regime);
        Assert.Equal(1.2f, dDelayEligible.TimeUntilMandatoryMoveSec, precision: 3);

        var dDelayIneligible = TurretRegimeEvaluator.Evaluate(nextCastInput with { NextCastSlidecastEligible = false });
        Assert.Equal(CasterMovementRegime.PlannedInstant, dDelayIneligible.Regime);
        Assert.True(dDelayIneligible.MovePermittedNow);
    }
}
