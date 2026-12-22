using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、兽笛/借用热键与更新日志。</summary>
internal static class BeastmasterSettings
{
    public const string AutoCapture = "auto-capture";
    public const string UseFinalSting = "use-final-sting";
    public const string AutoBeastTech = "auto-beast-tech";

    public const string MutAutoCaptureOff = "mut.auto_capture.off";
    public const string MutUseFinalStingOff = "mut.final_sting.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    private const string HotkeyBattlehorn1 = "summon-battlehorn-1";
    private const string HotkeyBattlehorn2 = "summon-battlehorn-2";
    private const string HotkeyBattlehorn3 = "summon-battlehorn-3";
    private const string HotkeyBorrow = "borrow-instinct";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>驯兽师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.bst", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                AutoCapture,
                "ai.bst.auto_capture", // 低血量自动尝试捕获可捕获怪物
                "ai.bst.short.auto_capture", // 自动捕获
                defaultValue: false,
                sectionKey: "ai.bst.section.familiar", // 魔兽与召唤
                descriptionKey: "ai.bst.auto_capture_hint",
                includeInOverlay: true)
            .AddToggle(
                UseFinalSting,
                "ai.bst.final_sting", // 终战前自动释放最后一击收尾
                "ai.bst.short.final_sting", // 最后一击
                defaultValue: false,
                sectionKey: "ai.bst.section.combat", // 战斗控制
                descriptionKey: "ai.bst.final_sting_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                AutoBeastTech,
                "ai.bst.auto_beast_tech", // 魔兽技
                defaultValue: false,
                sectionKey: "ai.bst.section.combat", // 战斗控制
                descriptionKey: "ai.bst.auto_beast_tech_hint")
            .AddOverlayHotkey(
                HotkeyBattlehorn1,
                "ai.bst.hotkey.battlehorn_1", // 召唤一号兽笛
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                BeastmasterActions.Battlehorn1.CanonicalId,
                BeastmasterCommands.CommandBattlehorn1)
            .AddOverlayHotkey(
                HotkeyBattlehorn2,
                "ai.bst.hotkey.battlehorn_2", // 召唤二号兽笛
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                BeastmasterActions.Battlehorn2.CanonicalId,
                BeastmasterCommands.CommandBattlehorn2)
            .AddOverlayHotkey(
                HotkeyBattlehorn3,
                "ai.bst.hotkey.battlehorn_3", // 召唤三号兽笛
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                BeastmasterActions.Battlehorn3.CanonicalId,
                BeastmasterCommands.CommandBattlehorn3)
            .AddOverlayHotkey(
                HotkeyBorrow,
                "ai.bst.hotkey.borrow", // 借用同行魔兽本能
                new HotkeyChord(VirtualKeys.VK_B, Control: true, Alt: true),
                BeastmasterActions.Borrow.CanonicalId,
                BeastmasterCommands.CommandMitSelfBorrow)
            .AddMutation(MutAutoCaptureOff, AutoCapture, SettingValue.FromBool(false), "Disable automatic Capture during high-end encounters")
            .AddMutation(MutUseFinalStingOff, UseFinalSting, SettingValue.FromBool(false), "Disable automatic Final Sting in dungeon trash")
            .AddPreset(
                PresetHighEnd,
                MutAutoCaptureOff)
            .AddPreset(
                PresetDungeon,
                MutUseFinalStingOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.bst.changelog.4_2_0.title",
                "ai.bst.changelog.4_2_0.dungeon",
                "ai.bst.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.bst.changelog.4_1_0.title",
                "ai.bst.changelog.4_1_0.rotation",
                "ai.bst.changelog.4_1_0.debug")
            .Build();
}
