namespace AEAssist4.Config;

/// <summary>框架自动速行允许触发的场景范围。</summary>
public enum PelotonSceneScope : byte
{
    /// <summary>所有 PvE 场景（默认）。</summary>
    AllPve = 0,
    /// <summary>仅副本内（含迷宫、讨伐、团本、深层迷宫等任务副本）。</summary>
    DutyOnly = 1,
    /// <summary>仅迷宫与深层迷宫。</summary>
    DungeonOnly = 2,
    /// <summary>副本内与进行中的 FATE。</summary>
    DutyAndFate = 3
}
