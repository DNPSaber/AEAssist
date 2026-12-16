using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Simulation.Melee;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// <see cref="MeleeEncounterDriver"/> 的宿主侧可选增强桥接扩展，
/// 供测试端从时间轴命名事实源、调度服务快照或自定义身位读取回调驱动近战身位走位。
/// </summary>
public static class MeleeEncounterBridge
{
    private const string DesiredPositionalFactName = "melee.desired_positional";

    /// <summary>
    /// 从 <see cref="ITimelineFactSource"/> 读取 <c>melee.desired_positional</c> 命名事实（仅接受 <see cref="TimelineValueKind.Int64"/> 且位于 0..3），
    /// 缺失或非法时回退为 <see cref="JobActionPositional.None"/>，并推进 <see cref="MeleeEncounterDriver"/> 一步。
    /// </summary>
    public static void StepWithFactSource(this MeleeEncounterDriver driver, ITimelineFactSource? facts, long stepMs)
    {
        ArgumentNullException.ThrowIfNull(driver);

        var desired = JobActionPositional.None;
        if (facts is not null
            && facts.TryGetFact(DesiredPositionalFactName, out var value)
            && value.Kind == TimelineValueKind.Int64
            && value.Int64 is >= JobActionPositional.None and <= JobActionPositional.Front)
        {
            desired = (byte)value.Int64;
        }

        driver.Step(stepMs, desired);
    }

    /// <summary>
    /// 读取 <see cref="CombatRoutineService.Snapshot"/> 中的合并身位需求（覆盖已决策 GCD → ACR <c>melee.desired_positional</c> → 宿主兜底），
    /// 并推进 <see cref="MeleeEncounterDriver"/> 一步。
    /// </summary>
    public static void StepWithService(this MeleeEncounterDriver driver, CombatRoutineService service, long stepMs)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(service);

        driver.Step(stepMs, service.Snapshot.DesiredPositional);
    }

    /// <summary>
    /// 通过自定义委托读取期望身位（回调为 <c>null</c> 时回退为 <see cref="JobActionPositional.None"/>），
    /// 并推进 <see cref="MeleeEncounterDriver"/> 一步。
    /// </summary>
    public static void StepWithProvider(this MeleeEncounterDriver driver, Func<byte>? readDesiredPositional, long stepMs)
    {
        ArgumentNullException.ThrowIfNull(driver);

        driver.Step(stepMs, readDesiredPositional?.Invoke() ?? JobActionPositional.None);
    }
}
