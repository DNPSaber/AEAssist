namespace AEAssist4.Scripting;

/// <summary>受控时间轴 C# 脚本的种类（职业对策脚本或副本感知脚本）。</summary>
public enum TimelineScriptKind : byte
{
    /// <summary>职业对策时间轴脚本（<see cref="AEAssist4.CombatRoutine.Contracts.ITimelineJobScript"/>）。</summary>
    Job = 0,

    /// <summary>副本机制感知脚本（<see cref="AEAssist4.CombatRoutine.Contracts.ITimelineEncounterScript"/>）。</summary>
    Encounter = 1,
}
