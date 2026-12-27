using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>action sampler 的声明项：candidate prepare 时从 action catalog 冻结出的每动作采样条目（宿主内部，非 ABI）。</summary>
public readonly record struct ActionSamplerEntry(
    ActionCatalogKey Key,
    // 规范动作 id。
    uint CanonicalId,
    // 动作种类（原始字节值，与 Contracts.ActionKind 对应）。
    byte Kind,
    // 目标兼容性（原始字节值，与 Contracts.ActionTargetCompatibility 对应）。
    byte TargetCompatibility,
    // 是否读取客户端解析后的动作 ID。
    bool RequiresReplacementResolution)
{
    /// <summary>按目录采集实时动作 ID，提交时仍以目录条目判定是否允许替换。</summary>
    public static ActionSamplerEntry FromCatalogEntry(ActionCatalogEntry entry) =>
        new(entry.Key, entry.CanonicalId, (byte)entry.Kind, (byte)entry.TargetCompatibility,
            entry.RequiresReplacementResolution || entry.RequiresExactActionId);
}
