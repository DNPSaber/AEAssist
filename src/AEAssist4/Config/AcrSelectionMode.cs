namespace AEAssist4.Config;

/// <summary>日常内容场景的 ACR 选择偏向：沿用该职业上次手选的 ACR，或优先使用日常首选 ACR。</summary>
public enum AcrSelectionMode : byte
{
    /// <summary>日常优先加载该职业上一次手动使用的 ACR。</summary>
    LastUsed = 0,
    /// <summary>日常优先使用日常首选 ACR（AE3 风格），未设置时回退到手选记忆。</summary>
    Preferred = 1,
}
