using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Viper;

namespace AEAssist.ACR.ViperAI;

/// <summary>蝰蛇剑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键与更新日志。</summary>
internal static class ViperSettings
{
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;

    public const string HotkeyFeint = ViperCommands.CommandMitPartyFeint;
    public const string HotkeyTrueNorth = ViperCommands.CommandUtilTrueNorth;
    public const string HotkeyArmsLength = ViperCommands.CommandUtilAntiKb;

    private const string MutAutoRangedFillerOn = "mut.auto_ranged_filler.on";
    private const string MutAutoRangedFillerOff = "mut.auto_ranged_filler.off";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>蝰蛇剑士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.vpr")
            .AddToggle(
                AutoRangedFiller,
                "ai.vpr.auto_ranged_filler", // 自动飞蛇之牙
                "ai.vpr.short.auto_ranged_filler", // 飞蛇之牙
                defaultValue: true,
                sectionKey: "ai.vpr.section.combat", // 战斗控制
                descriptionKey: "ai.vpr.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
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
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Writhing Snap fallback when disengaged",
                "Disable automatic Writhing Snap fallback")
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
