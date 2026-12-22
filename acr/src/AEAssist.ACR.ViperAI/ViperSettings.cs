using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Viper;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键与更新日志。</summary>
internal static class ViperSettings
{
    public const string HotkeyFeint = ViperCommands.CommandMitPartyFeint;
    public const string HotkeyTrueNorth = ViperCommands.CommandUtilTrueNorth;
    public const string HotkeyArmsLength = ViperCommands.CommandUtilAntiKb;

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>蝰蛇剑士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.vpr")
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.vpr.hotkey.feint", // 牵制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                ViperActions.Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.vpr.hotkey.true_north", // 手动真北
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                ViperActions.TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.vpr.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                ViperActions.ArmsLength.CanonicalId)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.vpr.changelog.4_2_0.title",
                "ai.vpr.changelog.4_2_0.followup",
                "ai.vpr.changelog.4_2_0.dungeon",
                "ai.vpr.changelog.4_2_0.ranged")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.vpr.changelog.4_1_0.title",
                "ai.vpr.changelog.4_1_0.ui",
                "ai.vpr.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.vpr.changelog.4_0_0.title",
                "ai.vpr.changelog.4_0_0.priority",
                "ai.vpr.changelog.4_0_0.timeline")
            .Build();
}
