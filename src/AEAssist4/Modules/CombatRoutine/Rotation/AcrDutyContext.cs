namespace AEAssist4.CombatRoutine;

// ACR 首选偏向的内容场景：日常（含休闲与非高难副本）与高难；PvP 由 DisableInPvp 另行处理。
internal enum AcrDutyContext
{
    /// <summary>日常 / 普通内容。</summary>
    Normal,
    /// <summary>高难内容。</summary>
    HighEnd,
}
