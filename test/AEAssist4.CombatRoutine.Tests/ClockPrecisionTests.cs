using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 亚帧读数判据：`ElapsedMicroseconds` 须细于毫秒、换算不溢出且单调，契约层原样转发微秒（保障帧内搜索预算粒度）。
public sealed class ClockPrecisionTests
{
    // 连续读取必须出现至少两个不同值且小于毫秒粒度，排除毫秒乘千的粗粒度实现。
    [Fact]
    public void ConsecutiveReadsAdvanceFinerThanAMillisecond()
    {
        IClock clock = new Clock();
        var first = clock.ElapsedMicroseconds;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var distinct = 1;
        for (var index = 0; index < 100_000 && distinct == 1 && sw.ElapsedMilliseconds < 100; index++)
        {
            if (clock.ElapsedMicroseconds != first) distinct++;
        }

        Assert.True(
            distinct > 1,
            "ElapsedMicroseconds did not advance within bounded consecutive reads, "
            + "so the reading is quantised to a millisecond or coarser; a frame-long search "
            + "budget cannot be expressed at that resolution.");
    }

    // 微秒与毫秒必须同源：先读毫秒再读微秒（防止采样间隔调度导致微秒落后毫秒的假红）。
    [Fact]
    public void MicrosecondsAndMillisecondsShareOneTimebase()
    {
        IClock clock = new Clock();
        var millis = clock.ElapsedMs;
        var micros = clock.ElapsedMicroseconds;

        Assert.True(micros >= 0, $"ElapsedMicroseconds must never be negative, got {micros}.");
        Assert.True(
            micros / 1_000 >= millis - 1,
            $"ElapsedMicroseconds ({micros}) and ElapsedMs ({millis}) disagree by more than a "
            + "rounding step, so they are not readings of the same stopwatch.");
    }

    // 大 ticks 下换算结果仍须为正：朴素乘法 `ticks * 1_000_000` 在 9e15（乘积 9e21）处越界溢出。
    [Theory]
    [InlineData(1_000_000L)]              // 1 秒 @ 1MHz
    [InlineData(86_400_000_000L)]         // 1 天 @ 1MHz
    [InlineData(200_000_000_000L)]        // 2.315 天 @ 1MHz（不是溢出处：乘积 2e17 < 9.22e18）
    [InlineData(9_000_000_000_000_000L)]  // 乘积 9e21 越界 —— 唯一打中溢出的刻度
    public void TheConversionStaysPositiveAtLargeTickCounts(long ticks)
    {
        const long frequency = 1_000_000L;
        var micros = Clock.MicrosecondsOf(ticks, frequency);

        Assert.True(
            micros > 0,
            $"MicrosecondsOf({ticks}, {frequency}) returned {micros}; a non-positive reading at a "
            + "large tick count is the overflow the naive ticks*1000000/frequency form produces.");
    }

    // 跨过朴素乘法翻转临界 tick（1MHz 下 9_223_372_036_854）时读数仍须单调不倒退。
    [Fact]
    public void TheConversionNeverGoesBackwardsAcrossTheTickCountWhereTheNaiveFormFlips()
    {
        const long frequency = 1_000_000L;

        // 朴素式的乘积 = ticks * 1_000_000，越过 long.MaxValue 的临界点。
        const long flip = long.MaxValue / 1_000_000L;
        Assert.Equal(9_223_372_036_854L, flip);

        var previous = Clock.MicrosecondsOf(flip - 2, frequency);
        for (var ticks = flip - 1; ticks <= flip + 3; ticks++)
        {
            var micros = Clock.MicrosecondsOf(ticks, frequency);
            Assert.True(
                micros >= previous,
                $"MicrosecondsOf went backwards at ticks={ticks}: {previous} then {micros}. "
                + "A negative reading that also decreases is worse than a negative reading: every "
                + "deadline built before the flip would report a huge positive remaining budget.");
            previous = micros;
        }

        // 1MHz 上两级换算是恒等的，逐点对上才说明它不是靠某个巧合躲过去的。
        for (var ticks = flip - 2; ticks <= flip + 3; ticks++)
        {
            Assert.Equal(ticks, Clock.MicrosecondsOf(ticks, frequency));
        }
    }

    // 契约层 provider 须原样转发微秒而非毫秒乘千（注入非整数毫秒替身区分两种实现）。
    [Fact]
    public void TheProviderForwardsMicrosecondsInsteadOfRescalingMilliseconds()
    {
        var clock = new FractionalClock();
        ICombatRoutineClock routine = new CombatRoutineClockProvider(clock);

        Assert.Equal(1_234_567L, routine.ElapsedMicroseconds);

        // 毫秒读数在这里是 1_234，乘一千会得到 1_234_000 —— 差 567，足够分开两种实现。
        Assert.Equal(1_234_567L, clock.ElapsedMicroseconds);
        Assert.Equal(1_234L, clock.ElapsedMs);
    }

    // 微秒读数刻意不落在毫秒边界上。
    private sealed class FractionalClock : IClock, IComputeClock
    {
        public long ElapsedMs => 1_234L;

        public long ElapsedMicroseconds => 1_234_567L;
    }

}
