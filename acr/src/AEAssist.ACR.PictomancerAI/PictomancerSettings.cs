using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配倒计时开怪开关、热键、更新日志与浮层窗格。</summary>
internal static class PictomancerSettings
{

    public const string HotkeyAddle = PictomancerCommands.CommandMitPartyAddle;
    public const string HotkeyTemperaGrassa = PictomancerCommands.CommandMitPartyTemperaGrassa;
    public const string HotkeyTemperaCoat = PictomancerCommands.CommandMitSelfTemperaCoat;
    public const string HotkeySurecast = PictomancerCommands.CommandUtilAntiKb;

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>绘灵法师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.pct", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.pct.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                PictomancerActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTemperaGrassa,
                "ai.pct.hotkey.tempera_grassa", // 油性坦培拉涂层
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                PictomancerActions.TemperaGrassa.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTemperaCoat,
                "ai.pct.hotkey.tempera_coat", // 坦培拉涂层
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                PictomancerActions.TemperaCoat.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.pct.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                PictomancerActions.Surecast.CanonicalId)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.pct.changelog.4_2_0.title",
                "ai.pct.changelog.4_2_0.motion",
                "ai.pct.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.pct.changelog.4_1_0.title",
                "ai.pct.changelog.4_1_0.ui",
                "ai.pct.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.pct.changelog.4_0_0.title",
                "ai.pct.changelog.4_0_0.priority",
                "ai.pct.changelog.4_0_0.timeline")
            .Build();
}
