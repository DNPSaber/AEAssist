namespace AEAssist4.DutyFlow;

/// <summary>职业队列项。配置中 0 跟随统一目标，启动时解析为实际目标。</summary>
public readonly record struct DutyLevelJob(byte JobId, int TargetLevel = 0)
{
    public int ResolveTarget(int sharedTarget) =>
        DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(TargetLevel > 0 ? TargetLevel : sharedTarget);
}
