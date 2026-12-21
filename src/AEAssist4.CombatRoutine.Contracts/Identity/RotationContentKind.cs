namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// ACR 适用的内容类型（对应 AE3 的 AcrType）：决定它在日常/高难首选列表里的可选性，以及场景切换时是否兼容。
/// </summary>
public enum RotationContentKind : byte
{
    /// <summary>日常与高难通用。</summary>
    Both = 0,
    /// <summary>仅日常。</summary>
    Normal = 1,
    /// <summary>仅高难。</summary>
    HighEnd = 2,
    /// <summary>仅 PvP。</summary>
    Pvp = 3
}
