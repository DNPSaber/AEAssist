namespace AEAssist4.Mechanics;

/// <summary>
/// 纯 C# ECS 副本脚本统一契约：暴露只读蓝图与内置机制世界，由宿主直接读取规则与活跃危险统计。
/// </summary>
public interface IEcsEncounterScript : IEncounterScript
{
    /// <summary>副本声明式 ECS 蓝图。</summary>
    DutyEcsBlueprint Blueprint { get; }

    /// <summary>脚本持有的机制世界实例。</summary>
    MechWorld MechWorld { get; }
}
