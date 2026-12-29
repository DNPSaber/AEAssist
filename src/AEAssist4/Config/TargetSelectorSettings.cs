namespace AEAssist4.Config;

// 目标选择器的插件级设置，可独立于战斗循环启用。
[Serializable]
public sealed class TargetSelectorSettings
{
    // 控制自动切换或清除硬目标。
    public bool Enabled { get; set; }
    public bool DisableOnDeath { get; set; }
    public bool PrioritizeAttackMarkers { get; set; }
    public bool ExcludeIgnoreMarkedTargets { get; set; }
    public bool ExcludeTrainingDummies { get; set; }
    public bool AllowUnengagedInDeepDungeon { get; set; }
    public bool KeepCurrentTarget { get; set; }
    // 硬目标为队友或友方时，在不切换硬目标的前提下为战斗循环提供自动选中的敌对目标。
    public bool AttackEnemiesWhileTargetingAlly { get; set; }
    public TargetSelectorPriority Priority { get; set; } = TargetSelectorPriority.Nearest;
}
