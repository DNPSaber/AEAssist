using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 可控单调时钟替身：用于确定性驱动节流、退避、文件时间戳碰撞与异步调度测试。
public sealed class FakeClock(long initialMs = 0) : IClock
{
    private long _elapsedMicroseconds = checked(initialMs * 1_000L);

    public long ElapsedMs
    {
        get => _elapsedMicroseconds / 1_000L;
        set => _elapsedMicroseconds = checked(value * 1_000L);
    }

    public long ElapsedMicroseconds
    {
        get => _elapsedMicroseconds;
        set => _elapsedMicroseconds = value;
    }

    public void Advance(long deltaMs)
        => _elapsedMicroseconds = checked(_elapsedMicroseconds + (deltaMs * 1_000L));

    public void AdvanceMicroseconds(long deltaMicroseconds)
        => _elapsedMicroseconds = checked(_elapsedMicroseconds + deltaMicroseconds);
}
