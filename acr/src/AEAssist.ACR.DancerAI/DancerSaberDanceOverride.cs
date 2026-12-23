using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.DancerAI;

/// <summary>时间轴仅在本轮战斗的当前阶段覆盖剑舞阈值，恢复时读取玩家最新设置。</summary>
internal sealed class DancerSaberDanceOverride(ICombatTimeline? timeline)
{
    // 以切换次数区分同名阶段的多次进入。没有覆盖与覆盖为自动是两种状态。
    private readonly record struct Scope(long Epoch, ulong Session, uint Territory, TimelineSchedule? Schedule,
        string? PhaseId, int TransitionCount);

    private (Scope Scope, byte? Threshold)? _active;

    public NamedCommandResult Set(ICombatFrame frame, INamedCommandContext context)
    {
        if (!context.TryGetArgument("value", out var arg) || arg.Kind != TimelineValueKind.Utf8String)
            return NamedCommandResult.Rejected;
        if (arg.Utf8String == DancerCommands.RestoreThreshold)
        {
            Reset();
            return NamedCommandResult.Completed;
        }

        var threshold = DancerSettings.ParseSaberDanceThreshold(arg.Utf8String);
        if (frame.Encounter.InCombat != true || (threshold is null && arg.Utf8String != DancerSettings.AutoThreshold))
            return NamedCommandResult.Rejected;

        _active = (CurrentScope(frame, context.ExecutionEpoch), threshold);
        return NamedCommandResult.Completed;
    }

    public void Reset() => _active = null;

    public void Observe(ICombatFrame frame, long epoch)
    {
        if (_active is { } active && (frame.Encounter.InCombat != true || active.Scope != CurrentScope(frame, epoch)))
            Reset();
    }

    // 选敌预判也可能先于本帧更新进入，读取时只校验范围，不推进状态。
    public byte? Read(ICombatFrame frame, ICallbackContext? context) =>
        _active is { } active && frame.Encounter.InCombat == true && context is not null
            && active.Scope == CurrentScope(frame, context.ExecutionEpoch)
            ? active.Threshold
            : DancerSettings.ReadSaberDanceThreshold(context);

    private Scope CurrentScope(ICombatFrame frame, long epoch)
    {
        var phase = timeline?.PhaseState ?? default;
        return new(epoch, frame.Header.RuntimeSessionId, frame.Header.TerritoryId, timeline?.Current,
            phase.PhaseId, phase.TransitionCount);
    }
}
