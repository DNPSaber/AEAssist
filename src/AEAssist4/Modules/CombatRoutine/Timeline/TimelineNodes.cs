using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 一份已解析的时间轴发布：关联的副本时间轴快照、C# 脚本路径、确定性提取的职业计划与已编译脚本实例，
/// 绑定到产出它的包会话。
/// </summary>
public sealed record TimelinePublication(
    // 产出这份发布的包会话；宿主发布时校验它仍是当前会话。
    PackageSessionKey OwnerSessionKey,
    // 副本环境轴；纯脚本清单尚未绑定或未指定时可为 null。
    TimelineSchedule? Schedule = null,
    // 关联的 C# 脚本相对路径数组；无脚本时为 null 或空数组。
    string[]? ScriptPaths = null,
    // 从已编译脚本提取并校验的阶段感知职业时间轴计划。
    TimelineCompiledJobPlan? JobPlan = null,
    // 已编译并装载进可回收 ALC 的脚本集合（供宿主构造运行时脚本宿主）。
    CompiledTimelineScript? CompiledScript = null,
    // 关联的副本机制感知 C# 脚本相对路径数组；无脚本时为 null 或空数组。
    string[]? EncounterScriptPaths = null,
    // 从已编译副本感知脚本提取并校验的阶段感知副本感知计划。
    TimelineCompiledEncounterPlan? EncounterPlan = null,
    // 已编译并装载进可回收 ALC 的副本感知脚本集合（供宿主构造运行时感知宿主）。
    CompiledTimelineScript? CompiledEncounterScript = null,
    // 绑定的可选 forecast v1 注解；缺失/不适用/已隔离时为 null（v4 轴与现场提示照常工作）。
    EncounterForecastAnnotation? ForecastAnnotation = null,
    // 伴随文件来源路径（隔离时用于记录来源）。
    string? ForecastSourcePath = null,
    // 隔离原因（格式/哈希/阶段/槽位/歧义）；null 表示未隔离。
    string? ForecastIsolationReason = null,
    // 预报内容修订号（内容变化时递增，与帧/代次无关）。
    long ForecastContentRevision = 0);
