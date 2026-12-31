using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

// 开怪窗口追踪器：维护倒计时归零后的开怪窗口状态机与帧时间边界，供未声明 opener 的 ACR 完成战斗外起手。
internal sealed class PullWindowTracker
{
    // 倒计时进入最后 100ms 视为到点，容忍最后一帧抖动。
    private const long PullLeadMs = 100;
    // 倒计时消失时，仅当上次读数 <= 1s 才补开开怪窗口（仅兜底最后一秒内被帧间隔跳过，如真机 349ms 读数）；1.4s–1.8s 等更早取消不开窗。
    private const long PullReacquireMs = 1_000;
    // 开怪窗口时长：覆盖第一发落地到服务器置 InCombat 的间隔，超时则回到战斗外静默。
    private const long PullWindowMs = 3_000;

    private long _pullWindowUntilMs;
    private long? _lastCountdownMs;

    /// <summary>开怪窗口还剩多少毫秒（0 = 未开启）。</summary>
    public long RemainingMs(long lastFrameMs) => Math.Max(0, _pullWindowUntilMs - lastFrameMs);

    /// <summary>开怪窗口是否仍然开放：跨越“倒计时归零 → 第一发落地 → 服务器置 InCombat”这几帧。</summary>
    public bool IsOpen(long nowMs) => nowMs < _pullWindowUntilMs;

    // 倒计时 → 开怪窗口。时间只取帧上的 SampledAtMs。
    // 窗口只在这两种输入上打开：①倒计时走进最后一刻；②倒计时从最后一秒内直接消失（帧间隔跳过那半秒）。
    // 中途取消不开窗：这一把不拉了，ACR 应继续在战斗外保持安静。
    public void Observe(in CombatFrame frame)
    {
        var countdown = frame.Encounter.CountdownRemainingMs;
        var now = frame.Header.SampledAtMs;
        if (countdown is { } remaining)
        {
            // A restarted countdown supersedes any grace period from the previous pull.
            _pullWindowUntilMs = remaining is >= 0 and <= PullLeadMs ? now + PullWindowMs : 0;
        }
        else if (_lastCountdownMs is { } last && last is > PullLeadMs and <= PullReacquireMs)
        {
            // 最后一秒被帧间隔跳过时补开一次窗口；已进过最后一秒的不重复续期。
            _pullWindowUntilMs = now + PullWindowMs;
        }

        _lastCountdownMs = countdown;
    }

    public void Reset()
    {
        _pullWindowUntilMs = 0;
        _lastCountdownMs = null;
    }
}
