using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪开关、热键、更新日志与浮层窗格。</summary>
internal static class BlackMageSettings
{
    public const string HotkeyAddle = BlackMageCommands.CommandMitPartyAddle;
    public const string HotkeyManaward = BlackMageCommands.CommandMitSelfManaward;
    public const string HotkeySurecast = BlackMageCommands.CommandUtilAntiKb;

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>黑魔法师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.blm", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.blm.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                BlackMageActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyManaward,
                "ai.blm.hotkey.manaward", // 魔罩
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                BlackMageActions.Manaward.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.blm.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                BlackMageActions.Surecast.CanonicalId)
            .AddChangelog(
                "4.3.0",
                "2026-12-15",
                "ai.blm.changelog.4_3_0.title",
                "ai.blm.changelog.4_3_0.common",
                "ai.blm.changelog.4_3_0.presets",
                "ai.blm.changelog.4_3_0.safety")
            .AddChangelog(
                "4.2.0",
                "2026-12-14",
                "ai.blm.changelog.4_2_0.title",
                "ai.blm.changelog.4_2_0.pull",
                "ai.blm.changelog.4_2_0.aoe",
                "ai.blm.changelog.4_2_0.dungeon")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.blm.changelog.4_1_0.title",
                "ai.blm.changelog.4_1_0.ui",
                "ai.blm.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.blm.changelog.4_0_0.title",
                "ai.blm.changelog.4_0_0.priority",
                "ai.blm.changelog.4_0_0.timeline")
            .Build();
}
