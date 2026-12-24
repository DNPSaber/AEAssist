using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Ui;

/// <summary>自定义热键的技能释放目标类型。</summary>
public enum CustomHotkeyTargetKind : byte
{
    /// <summary>智能默认（按技能目标兼容性自动选自己、当前目标或倒地队友）。</summary>
    Default = 0,
    /// <summary>玩家自己。</summary>
    Self = 1,
    /// <summary>当前硬目标。</summary>
    CurrentTarget = 2,
    /// <summary>当前目标的目标。</summary>
    TargetOfTarget = 3,
    /// <summary>焦点目标。</summary>
    FocusTarget = 4,
    /// <summary>鼠标悬停目标。</summary>
    MouseOver = 5,
    /// <summary>血量百分比最低的小队成员（复活类技能为倒地队友）。</summary>
    LowestHpPartyMember = 6,
    /// <summary>上次选中的敌对目标。</summary>
    LastSelectedHostile = 7,
    /// <summary>上次选中的小队成员。</summary>
    LastSelectedPartyMember = 8,
    /// <summary>指定小队槽位（1–8 号位）。</summary>
    PartySlot = 9,
}

/// <summary>用户为当前 ACR 添加的自定义技能热键定义（持久化于热键配置中）。</summary>
public sealed record CustomHotkeyDefinition(
    string Key,
    uint ActionId,
    string Label,
    CustomHotkeyTargetKind TargetKind = CustomHotkeyTargetKind.Default,
    byte PartySlot = 1,
    bool CombatOnly = false)
{
    /// <summary>自定义热键键名前缀，用于与 ACR 声明的热键区分。</summary>
    public const string KeyPrefix = "custom.hotkey.";

    /// <summary>判断给定热键键名是否为宿主自定义热键。</summary>
    public static bool IsCustomKey(string? key) =>
        !string.IsNullOrEmpty(key) && key.StartsWith(KeyPrefix, StringComparison.Ordinal);

    /// <summary>将小队槽位钳制在 1..8 合法区间。</summary>
    public static byte ClampPartySlot(byte slot) => Math.Clamp(slot, (byte)1, (byte)8);

    /// <summary>构造仅供界面展示、冲突检测与热键评估复用的虚拟 <see cref="RotationHotkey"/>。</summary>
    internal RotationHotkey ToRotationHotkey(string displayLabel) => new(
        Key,
        string.IsNullOrWhiteSpace(displayLabel) ? $"#{ActionId}" : displayLabel,
        default,
        new Binding(BindingKind.Command, Key),
        DefaultEnabled: true,
        Priority: 0,
        ConsumePolicy: HotkeyConsumePolicy.ConsumeOnAccepted,
        CombatOnly: CombatOnly)
    {
        IconActionId = ActionId,
    };
}

/// <summary>自定义热键释放对象选项表及本地化辅助。</summary>
internal static class CustomHotkeyTargets
{
    /// <summary>一个可选择的释放目标选项（通用种类 + 小队槽位 1..8 展平）。</summary>
    internal readonly record struct TargetChoice(CustomHotkeyTargetKind Kind, byte PartySlot);

    internal static readonly System.Collections.Immutable.ImmutableArray<TargetChoice> AllChoices =
    [
        new(CustomHotkeyTargetKind.Default, 1),
        new(CustomHotkeyTargetKind.Self, 1),
        new(CustomHotkeyTargetKind.CurrentTarget, 1),
        new(CustomHotkeyTargetKind.TargetOfTarget, 1),
        new(CustomHotkeyTargetKind.FocusTarget, 1),
        new(CustomHotkeyTargetKind.MouseOver, 1),
        new(CustomHotkeyTargetKind.LowestHpPartyMember, 1),
        new(CustomHotkeyTargetKind.LastSelectedHostile, 1),
        new(CustomHotkeyTargetKind.LastSelectedPartyMember, 1),
        new(CustomHotkeyTargetKind.PartySlot, 1),
        new(CustomHotkeyTargetKind.PartySlot, 2),
        new(CustomHotkeyTargetKind.PartySlot, 3),
        new(CustomHotkeyTargetKind.PartySlot, 4),
        new(CustomHotkeyTargetKind.PartySlot, 5),
        new(CustomHotkeyTargetKind.PartySlot, 6),
        new(CustomHotkeyTargetKind.PartySlot, 7),
        new(CustomHotkeyTargetKind.PartySlot, 8),
    ];

    internal static string LocalizationKey(CustomHotkeyTargetKind kind) => kind switch
    {
        CustomHotkeyTargetKind.Self => "combat.custom_hotkey_target_self",
        CustomHotkeyTargetKind.CurrentTarget => "combat.custom_hotkey_target_current",
        CustomHotkeyTargetKind.TargetOfTarget => "combat.custom_hotkey_target_tot",
        CustomHotkeyTargetKind.FocusTarget => "combat.custom_hotkey_target_focus",
        CustomHotkeyTargetKind.MouseOver => "combat.custom_hotkey_target_mouseover",
        CustomHotkeyTargetKind.LowestHpPartyMember => "combat.custom_hotkey_target_lowest_hp",
        CustomHotkeyTargetKind.LastSelectedHostile => "combat.custom_hotkey_target_last_hostile",
        CustomHotkeyTargetKind.LastSelectedPartyMember => "combat.custom_hotkey_target_last_party",
        CustomHotkeyTargetKind.PartySlot => "combat.custom_hotkey_target_party_slot",
        _ => "combat.custom_hotkey_target_default",
    };

    internal static string FormatChoice(CustomHotkeyTargetKind kind, byte partySlot, Func<string, object?[], string> localize) =>
        kind == CustomHotkeyTargetKind.PartySlot
            ? localize(LocalizationKey(kind), [CustomHotkeyDefinition.ClampPartySlot(partySlot)])
            : localize(LocalizationKey(kind), []);
}
