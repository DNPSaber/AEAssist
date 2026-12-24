using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Framework.Automation;

// 特殊迷宫探索（V&C Dungeon）的多变技能。同一技能在不同等级/版本下有多个动作 ID，
// 归到同一个设置项；提交与确认仍使用槽位里当前实际的动作 ID。
internal enum VariantActionKind : byte
{
    Cure,
    Raise,
    RaiseIi,
    Rampart,
    SpiritDart,
    EagleEyeShot
}

internal readonly record struct VariantActionInfo(uint ActionId, uint SettingsId, VariantActionKind Kind, bool IsGcd)
{
    public ActionCatalogKey Key { get; } = new($"{DutyActionAutomation.KeyPrefix}{ActionId}");
    public bool TargetsDead => Kind is VariantActionKind.Raise or VariantActionKind.RaiseIi;
    // 复活由框架复活流程统一处理（读条/即刻/目标选择），并参与 ACR 即刻让位。
    public bool HandledByRaise => TargetsDead;
    // 纯伤害补位，只在 ACR 本帧没有动作时尝试，避免抢占循环和能力技插槽。
    public bool AfterRotation => Kind == VariantActionKind.EagleEyeShot;
}

// 多变技能目录。UiActions 是自动化页展示的一行，AllActions 是槽位可能返回的全部版本。
internal static class VariantActionCatalog
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "Static catalog array retained for System.Array.Find caller in AEAssist4.Simulator; never mutated.")]
    public static readonly VariantActionInfo[] UiActions =
    [
        new(29733, 29733, VariantActionKind.Rampart, IsGcd: false),
        new(29729, 29729, VariantActionKind.Cure, IsGcd: true),
        new(29731, 29731, VariantActionKind.Raise, IsGcd: true),
        new(29732, 29732, VariantActionKind.SpiritDart, IsGcd: false),
        new(46942, 46942, VariantActionKind.EagleEyeShot, IsGcd: false),
    ];

    public static readonly System.Collections.Immutable.ImmutableArray<uint> RaiseActionIds = [29731, 29734];

    private static readonly VariantActionInfo[] AllActions =
    [
        new(29729, 29729, VariantActionKind.Cure, IsGcd: true),
        new(33862, 29729, VariantActionKind.Cure, IsGcd: true),
        new(46939, 29729, VariantActionKind.Cure, IsGcd: true),
        new(29731, 29731, VariantActionKind.Raise, IsGcd: true),
        new(29734, 29731, VariantActionKind.RaiseIi, IsGcd: true),
        new(29733, 29733, VariantActionKind.Rampart, IsGcd: false),
        new(33864, 29733, VariantActionKind.Rampart, IsGcd: false),
        new(46941, 29733, VariantActionKind.Rampart, IsGcd: false),
        new(29732, 29732, VariantActionKind.SpiritDart, IsGcd: false),
        new(33863, 29732, VariantActionKind.SpiritDart, IsGcd: false),
        new(46940, 29732, VariantActionKind.SpiritDart, IsGcd: false),
        new(46942, 46942, VariantActionKind.EagleEyeShot, IsGcd: false),
    ];

    private static readonly Dictionary<uint, VariantActionInfo> ByActionId = BuildByActionId();

    public static bool TryGet(uint actionId, out VariantActionInfo info) => ByActionId.TryGetValue(actionId, out info);

    private static Dictionary<uint, VariantActionInfo> BuildByActionId()
    {
        var result = new Dictionary<uint, VariantActionInfo>(AllActions.Length);
        foreach (var action in AllActions)
            result[action.ActionId] = action;
        return result;
    }
}
