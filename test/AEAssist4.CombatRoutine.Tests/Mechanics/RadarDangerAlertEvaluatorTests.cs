using System.Numerics;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

// 验证战术雷达危险外框高亮的纯逻辑判定、配置默认值与存档持久化，不触碰原生 ImGui 上下文。
public sealed class RadarDangerAlertEvaluatorTests
{
    [Fact]
    public void DefaultSettingsEnableDangerHighlightAndMetricsScaleWithDpi()
    {
        var settings = new RadarUiSettings();
        Assert.True(settings.ShowDangerHighlight);

        var metrics = RadarDangerAlertEvaluator.ComputeWindowBorderMetrics(2f);
        Assert.True(metrics.StrokeThickness > 2f);
        Assert.True(metrics.GlowThickness > metrics.StrokeThickness);
        Assert.True(metrics.Inset > 0f);

        // 非有限或非法缩放回退 1 倍，保证描边参数始终有效。
        var fallback = RadarDangerAlertEvaluator.ComputeWindowBorderMetrics(float.NaN);
        Assert.Equal(metrics.StrokeThickness / 2f, fallback.StrokeThickness, 1e-4f);

        Assert.Equal(UiColors.Error with { W = 0.96f }, RadarDangerAlertEvaluator.ResolveStrokeColor());
        Assert.True(RadarDangerAlertEvaluator.ResolveGlowColor().W < 0.5f);
    }

    [Fact]
    public void SafeSnapshotDoesNotTriggerDangerHighlight()
    {
        var snapshot = new RadarRenderSnapshot
        {
            NowSec = 10f,
            SelfPosition = Vector2.Zero,
            NeedsMove = true,
            PlanNeedsMove = true,
            UrgencyTier = GuideUrgencyTier.Comfortable,
            SlackToDeadlineSec = 2.5f,
        };
        snapshot.Hazards[0] = new RadarHazardItem(CreateCircle(Vector2.Zero, 5f), RemainingSec: 5f);
        // 玩家站在危险圈外 4 米处，普通宽裕走位不应触发红色警报。
        snapshot.SelfPosition = new Vector2(9f, 0f);
        snapshot.HazardCount = 1;

        var alert = RadarDangerAlertEvaluator.Evaluate(snapshot);
        Assert.False(alert.InsideHazard);
        Assert.False(alert.ImminentHighDamage);
        Assert.False(alert.IsActive);
    }

    [Fact]
    public void StandingInsideCircleOrDonutRingTriggersInsideHazard()
    {
        var circleSnapshot = new RadarRenderSnapshot { NowSec = 10f, SelfPosition = new Vector2(1f, 0f) };
        circleSnapshot.Hazards[0] = new RadarHazardItem(CreateCircle(new Vector2(0f, 0f), 5f), RemainingSec: 5f);
        circleSnapshot.HazardCount = 1;

        var circleAlert = RadarDangerAlertEvaluator.Evaluate(circleSnapshot);
        Assert.True(circleAlert.InsideHazard);
        Assert.True(circleAlert.IsActive);

        var donutSnapshot = new RadarRenderSnapshot { NowSec = 10f, SelfPosition = new Vector2(7f, 0f) };
        var donut = new HazardPrimitive
        {
            Kind = HazardKind.Donut,
            Origin = Vector2.Zero,
            Param1 = 10f,
            Param2 = 4f,
            StartSec = 0f,
            EndSec = 20f,
            DangerWeight = 1f,
        };
        donutSnapshot.Hazards[0] = new RadarHazardItem(donut, RemainingSec: 10f);
        donutSnapshot.HazardCount = 1;

        Assert.True(RadarDangerAlertEvaluator.Evaluate(donutSnapshot).InsideHazard);

        // 站在月环内圈空洞中属于安全区，不应误报。
        donutSnapshot.SelfPosition = new Vector2(2f, 0f);
        Assert.False(RadarDangerAlertEvaluator.Evaluate(donutSnapshot).InsideHazard);
    }

    [Fact]
    public void InvertedSafeZoneFlagsOutsideSafeAreaAndExpiredHazardIsIgnored()
    {
        var inverted = new HazardPrimitive
        {
            Kind = HazardKind.Circle,
            Origin = Vector2.Zero,
            Param1 = 5f,
            StartSec = 0f,
            EndSec = 20f,
            DangerWeight = 1f,
            IsInvertedSafeZone = true,
        };
        var snapshot = new RadarRenderSnapshot { NowSec = 10f, SelfPosition = new Vector2(8f, 0f) };
        snapshot.Hazards[0] = new RadarHazardItem(inverted, RemainingSec: 10f);
        snapshot.HazardCount = 1;

        // 反向安全区在圆外危险，反向距离语义仍应由 SDF 正确识别。
        Assert.True(RadarDangerAlertEvaluator.Evaluate(snapshot).InsideHazard);

        snapshot.SelfPosition = new Vector2(1f, 0f);
        Assert.False(RadarDangerAlertEvaluator.Evaluate(snapshot).InsideHazard);

        var normalExpired = new RadarRenderSnapshot { NowSec = 10f, SelfPosition = Vector2.Zero };
        normalExpired.Hazards[0] = new RadarHazardItem(CreateCircle(Vector2.Zero, 5f), RemainingSec: 0f);
        normalExpired.HazardCount = 1;
        Assert.False(RadarDangerAlertEvaluator.Evaluate(normalExpired).InsideHazard);
    }

    [Fact]
    public void SelfOwnedDynamicCircleDoesNotFalsePositiveButAllyOwnedDoes()
    {
        var selfCircle = CreateCircle(Vector2.Zero, 5f) with { Certainty = HazardCertainty.SelfOwnedDynamic };
        var snapshot = new RadarRenderSnapshot { NowSec = 10f, SelfPosition = Vector2.Zero };
        snapshot.Hazards[0] = new RadarHazardItem(selfCircle, RemainingSec: 4f);
        snapshot.HazardCount = 1;

        // 自身携带的点名圈圆心随人移动，即使已正确分散到无人区也不能亮红框。
        Assert.False(RadarDangerAlertEvaluator.Evaluate(snapshot).InsideHazard);

        // 队友携带的点名圈压在玩家身上仍需告警。
        snapshot.Hazards[0] = new RadarHazardItem(
            selfCircle with { Certainty = HazardCertainty.AllyOwnedDynamic },
            RemainingSec: 4f);
        Assert.True(RadarDangerAlertEvaluator.Evaluate(snapshot).InsideHazard);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnavoidableOrNegativeSlackMoveTriggersImminentHighDamage(bool unavoidable)
    {
        var snapshot = new RadarRenderSnapshot
        {
            NeedsMove = !unavoidable,
            IsUnavoidable = unavoidable,
            LastTier = unavoidable ? SolveTier.Unavoidable : SolveTier.L1CoarseSipp,
            UrgencyTier = unavoidable ? GuideUrgencyTier.Unavoidable : GuideUrgencyTier.Critical,
            SlackToDeadlineSec = unavoidable ? float.PositiveInfinity : -0.1f,
        };

        var alert = RadarDangerAlertEvaluator.Evaluate(snapshot);
        Assert.False(alert.InsideHazard);
        Assert.True(alert.ImminentHighDamage);
        Assert.True(alert.IsActive);
    }

    [Fact]
    public void UnsafeKnockbackLandingRespectsImmunityAndTimeWindow()
    {
        var snapshot = new RadarRenderSnapshot { SelfPosition = Vector2.Zero };
        snapshot.Knockbacks[0] = new KnockbackGuideItem(
            Vector2.Zero, 0f, 15f, true, 2f, ImmuneCanNegate: true,
            LandingSafety: KnockbackLandingSafety.OutOfBounds,
            ImmunityState: KnockbackImmunityState.NotImmune);
        snapshot.KnockbackCount = 1;

        Assert.True(RadarDangerAlertEvaluator.Evaluate(snapshot).ImminentHighDamage);

        snapshot.Knockbacks[0] = snapshot.Knockbacks[0] with { ImmunityState = KnockbackImmunityState.ImmuneCovered };
        Assert.False(RadarDangerAlertEvaluator.Evaluate(snapshot).ImminentHighDamage);

        snapshot.Knockbacks[0] = snapshot.Knockbacks[0] with
        {
            ImmunityState = KnockbackImmunityState.Unblockable,
            LandingSafety = KnockbackLandingSafety.Safe,
        };
        Assert.False(RadarDangerAlertEvaluator.Evaluate(snapshot).ImminentHighDamage);

        snapshot.Knockbacks[0] = snapshot.Knockbacks[0] with { LandingSafety = KnockbackLandingSafety.AmbiguousOrigin };
        Assert.True(RadarDangerAlertEvaluator.Evaluate(snapshot).ImminentHighDamage);

        // 已结算或过期击退不再触发。
        snapshot.Knockbacks[0] = snapshot.Knockbacks[0] with { RemainingSec = 0f };
        Assert.False(RadarDangerAlertEvaluator.Evaluate(snapshot).ImminentHighDamage);
    }

    [Fact]
    public void DangerHighlightSettingSurvivesJsonRoundTripAndNormalize()
    {
        var settings = new RadarUiSettings { ShowDangerHighlight = false, ZoomScale = 5f };
        settings.Normalize();

        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        var restored = System.Text.Json.JsonSerializer.Deserialize<RadarUiSettings>(json);
        Assert.NotNull(restored);
        Assert.False(restored.ShowDangerHighlight);

        // 旧存档缺少该字段时反序列化回退到开启默认值。
        var legacy = System.Text.Json.JsonSerializer.Deserialize<RadarUiSettings>("""{"Enabled":true}""");
        Assert.NotNull(legacy);
        Assert.True(legacy.ShowDangerHighlight);
    }

    [Fact]
    public void HasBoundedArenaBorderDetectsIslandsArenaAndLearnedDeathwall()
    {
        Assert.False(RadarDangerAlertEvaluator.HasBoundedArenaBorder(null));
        Assert.False(RadarDangerAlertEvaluator.HasBoundedArenaBorder(new RadarRenderSnapshot()));

        var withArena = new RadarRenderSnapshot
        {
            Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f),
        };
        Assert.True(RadarDangerAlertEvaluator.HasBoundedArenaBorder(withArena));

        var withIslands = new RadarRenderSnapshot { IslandCount = 1 };
        Assert.True(RadarDangerAlertEvaluator.HasBoundedArenaBorder(withIslands));

        var withDeathwall = new RadarRenderSnapshot
        {
            LearnedDeathwall = ArenaBounds.CreateRect(new Vector2(100f, 100f), 15f, 15f),
        };
        Assert.True(RadarDangerAlertEvaluator.HasBoundedArenaBorder(withDeathwall));
    }

    private static HazardPrimitive CreateCircle(Vector2 origin, float radius) => new()
    {
        Kind = HazardKind.Circle,
        Origin = origin,
        Param1 = radius,
        StartSec = 0f,
        EndSec = 20f,
        DangerWeight = 1f,
    };
}
