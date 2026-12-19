using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 热键窗格 CD 置灰的判据：与 GCD 重合的读数归零（避免公共复唱让整排技能误灰），
// 不可读（+∞）与已就绪（0）不灰。这里只测纯函数，不触碰 ImGui。
public sealed class HotkeyCooldownGrayTests
{
    [Theory]
    [InlineData(2_500f, 2_450f, 0f)]      // GCD 内（差 50ms）：归零
    [InlineData(2_500f, 2_100f, 2_500f)]  // 差 400ms > 250ms 容差：保留，属于独立冷却
    [InlineData(8_000f, 0f, 8_000f)]      // 长冷却：原样保留
    [InlineData(0f, 1_200f, 0f)]          // 已就绪：归零
    [InlineData(float.PositiveInfinity, 1_200f, float.PositiveInfinity)] // 不可读：保持 +∞
    public void NormalizingFoldsGcdButKeepsIndependentCooldown(float remainingMs, float gcdMs, float expected)
        => Assert.Equal(expected, RotationOverlayRenderer.NormalizeRemainingCooldownMs(remainingMs, gcdMs));

    [Fact]
    public void GcdToleranceBoundaryUsesStrictLessThan()
    {
        // 差正好等于容差时不算 GCD（严格 <），确保边界不漂移。
        var tolerance = RotationOverlayRenderer.GcdCooldownToleranceMs;
        Assert.Equal(tolerance * 2f, RotationOverlayRenderer.NormalizeRemainingCooldownMs(
            tolerance * 2f, tolerance)); // 差 == 容差：保留
        Assert.Equal(0f, RotationOverlayRenderer.NormalizeRemainingCooldownMs(
            tolerance * 2f - 1f, tolerance)); // 差 == 容差-1：归零
    }

    [Theory]
    [InlineData(0f, false)]
    [InlineData(-1f, false)]
    [InlineData(1f, true)]
    [InlineData(12_000f, true)]
    [InlineData(float.PositiveInfinity, false)] // 读不到
    [InlineData(3_600_001f, true)]              // 超长冷却仍算"正在冷却"（不设上限，正常置灰）
    public void CoolingDownRequiresFinitePositiveRemaining(float remainingMs, bool expected)
        => Assert.Equal(expected, RotationOverlayRenderer.IsCoolingDown(remainingMs));

    // 冷却中点击：短冷却留在 3 秒预输入窗口内允许点击，长冷却才阻断；读不到(+∞)/NaN 不阻断。
    [Theory]
    [InlineData(0f, false)]
    [InlineData(1_000f, false)]
    [InlineData(3_000f, false)]
    [InlineData(3_001f, true)]
    [InlineData(12_000f, true)]
    [InlineData(float.PositiveInfinity, false)]
    [InlineData(float.NaN, false)]
    public void LongCooldownsBlockClicksWhilePreInputWindowStaysClickable(float remainingMs, bool expected)
        => Assert.Equal(expected, RotationOverlayRenderer.IsClickBlockedByCooldown(remainingMs));

    [Fact]
    public void ClickBlockingBoundaryMatchesThePreInputWindow()
    {
        var window = RotationOverlayRenderer.CooldownClickQueueMs;
        Assert.False(RotationOverlayRenderer.IsClickBlockedByCooldown(window));
        Assert.True(RotationOverlayRenderer.IsClickBlockedByCooldown(window + 1f));
    }
}
