namespace AEAssist4.Mechanics;

/// <summary>
/// 副本机制 C# 脚本统一接口（共用 <see cref="IMechanicSink"/>）。
/// 脚本编译与沙箱加载由独立的 <c>AEAssist4.Scripting</c> 负责，本库保持零 Roslyn 依赖。
/// </summary>
public interface IEncounterScript
{
    /// <summary>副本唯一稳定标识（与 <c>duties.json</c> 的 <c>dutyKey</c> 对齐）。</summary>
    string DutyKey { get; }

    /// <summary>脚本关联的副本区域 TerritoryId（0 表示仅按 DutyKey 匹配）。</summary>
    uint TerritoryId { get; }

    /// <summary>整场战斗开始或团灭重置时调用。</summary>
    void ResetRun();

    /// <summary>应用指定攻略选择（传 null 恢复默认策略）。</summary>
    void ApplyStrategy(DutyStrategySelection? selection);

    /// <summary>注入宿主已加载的声明式攻略目录与标点集，供未覆写 BuildStrategyCatalog 的脚本共享。</summary>
    void AttachStrategyCatalog(DutyStrategyCatalog? catalog, DutyWaymarksDocument? waymarks = null) { }

    /// <summary>每帧推进内部逻辑（热路径 0 B 堆分配）。</summary>
    void Update(in EncounterWorldView world);

    /// <summary>向统一机制槽提交当前帧的全部危险、目标、提示与雷达标注（热路径 0 B 堆分配）。</summary>
    void Emit(in EncounterWorldView world, IMechanicSink sink);
}
