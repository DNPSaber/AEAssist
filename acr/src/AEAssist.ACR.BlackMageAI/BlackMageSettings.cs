using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪开关、热键、更新日志与浮层窗格。</summary>
internal static class BlackMageSettings
{
    public const string AutoLeyLines = "auto-ley-lines";
    public const string AutoRetrace = "auto-retrace";
    public const string AutoManafont = "auto-manafont";
    public const string AutoTriplecast = "auto-triplecast";
    public const string AutoSwiftcast = "auto-swiftcast";
    public const string SwiftcastIceEntry = "swiftcast-ice-entry";
    public const string AutoMobility = "auto-mobility";
    public const string SavePolyglot = "save-polyglot";

    // B15b 独立实验开关（默认关闭；独立于默认循环，失败可单独关闭）。
    public const string ExperimentDoubleLeyLines = "experiment-double-ley-lines";

    public const string MutAutoLeyLinesOn = "mut.auto_ley_lines.on";
    public const string MutAutoLeyLinesOff = "mut.auto_ley_lines.off";
    public const string MutAutoRetraceOn = "mut.auto_retrace.on";
    public const string MutAutoRetraceOff = "mut.auto_retrace.off";
    public const string MutAutoManafontOn = "mut.auto_manafont.on";
    public const string MutAutoManafontOff = "mut.auto_manafont.off";
    public const string MutAutoTriplecastOn = "mut.auto_triplecast.on";
    public const string MutAutoTriplecastOff = "mut.auto_triplecast.off";
    public const string MutAutoSwiftcastOn = "mut.auto_swiftcast.on";
    public const string MutAutoSwiftcastOff = "mut.auto_swiftcast.off";
    public const string MutSwiftcastIceEntryOn = "mut.swiftcast_ice_entry.on";
    public const string MutSwiftcastIceEntryOff = "mut.swiftcast_ice_entry.off";
    public const string MutAutoMobilityOn = "mut.auto_mobility.on";
    public const string MutAutoMobilityOff = "mut.auto_mobility.off";
    public const string MutSavePolyglotOn = "mut.save_polyglot.on";
    public const string MutSavePolyglotOff = "mut.save_polyglot.off";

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
            .AddToggle(
                AutoLeyLines,
                "ai.blm.auto_ley_lines",       // 自动黑魔纹
                "ai.blm.short.auto_ley_lines", // 黑魔纹
                defaultValue: true,
                sectionKey: "ai.blm.section.burst", // 爆发与魔纹
                descriptionKey: "ai.blm.auto_ley_lines_hint")
            .AddToggle(
                AutoRetrace,
                "ai.blm.auto_retrace",       // 自动魔纹重置
                "ai.blm.short.auto_retrace", // 魔纹重置
                defaultValue: true,
                sectionKey: "ai.blm.section.burst", // 爆发与魔纹
                descriptionKey: "ai.blm.auto_retrace_hint")
            .AddToggle(
                AutoManafont,
                "ai.blm.auto_manafont",       // 自动魔泉
                "ai.blm.short.auto_manafont", // 魔泉
                defaultValue: true,
                sectionKey: "ai.blm.section.burst", // 爆发与魔纹
                descriptionKey: "ai.blm.auto_manafont_hint")
            .AddToggle(
                AutoTriplecast,
                "ai.blm.auto_triplecast",       // 自动三连咏唱
                "ai.blm.short.auto_triplecast", // 三连
                defaultValue: true,
                sectionKey: "ai.blm.section.mobility", // 瞬发与位移
                descriptionKey: "ai.blm.auto_triplecast_hint")
            .AddToggle(
                AutoSwiftcast,
                "ai.blm.auto_swiftcast",       // 自动即刻咏唱
                "ai.blm.short.auto_swiftcast", // 即刻
                defaultValue: true,
                sectionKey: "ai.blm.section.mobility", // 瞬发与位移
                descriptionKey: "ai.blm.auto_swiftcast_hint")
            .AddToggle(
                SwiftcastIceEntry,
                "ai.blm.swiftcast_ice_entry",       // 即刻火转冰
                "ai.blm.short.swiftcast_ice_entry", // 即刻进冰
                defaultValue: false,
                sectionKey: "ai.blm.section.mobility", // 瞬发与位移
                descriptionKey: "ai.blm.swiftcast_ice_entry_hint")
            .AddToggle(
                AutoMobility,
                "ai.blm.auto_mobility",       // 自动魔纹步与以太步
                "ai.blm.short.auto_mobility", // 自动位移
                defaultValue: true,
                sectionKey: "ai.blm.section.mobility", // 瞬发与位移
                descriptionKey: "ai.blm.auto_mobility_hint")
            .AddToggle(
                SavePolyglot,
                "ai.blm.save_polyglot",       // 保留 1 层通晓
                "ai.blm.short.save_polyglot", // 留通晓
                defaultValue: false,
                sectionKey: "ai.blm.section.mobility", // 瞬发与位移
                descriptionKey: "ai.blm.save_polyglot_hint")
            .AddToggleSetting(
                ExperimentDoubleLeyLines,
                "ai.blm.experiment_double_ley_lines", // 实验：双锚点黑魔纹
                defaultValue: false,
                sectionKey: "ai.blm.section.burst", // 爆发与魔纹
                descriptionKey: "ai.blm.experiment_double_ley_lines_hint")
            .AddBoolMutations(
                MutAutoLeyLinesOn,
                MutAutoLeyLinesOff,
                AutoLeyLines,
                "Enable automatic Ley Lines placement",
                "Disable automatic Ley Lines placement")
            .AddBoolMutations(
                MutAutoRetraceOn,
                MutAutoRetraceOff,
                AutoRetrace,
                "Enable automatic Retrace relocation",
                "Disable automatic Retrace relocation")
            .AddBoolMutations(
                MutAutoManafontOn,
                MutAutoManafontOff,
                AutoManafont,
                "Enable automatic Manafont usage",
                "Disable automatic Manafont usage")
            .AddBoolMutations(
                MutAutoTriplecastOn,
                MutAutoTriplecastOff,
                AutoTriplecast,
                "Enable automatic Triplecast usage",
                "Disable automatic Triplecast usage")
            .AddBoolMutations(
                MutAutoSwiftcastOn,
                MutAutoSwiftcastOff,
                AutoSwiftcast,
                "Enable automatic Swiftcast usage",
                "Disable automatic Swiftcast usage")
            .AddBoolMutations(
                MutSwiftcastIceEntryOn,
                MutSwiftcastIceEntryOff,
                SwiftcastIceEntry,
                "Enable Swiftcast Transpose Blizzard III ice entry in live single-target combat",
                "Disable Swiftcast Transpose Blizzard III ice entry in live single-target combat")
            .AddBoolMutations(
                MutAutoMobilityOn,
                MutAutoMobilityOff,
                AutoMobility,
                "Enable automatic Between the Lines and Aetherial Manipulation",
                "Disable automatic Between the Lines and Aetherial Manipulation")
            .AddBoolMutations(
                MutSavePolyglotOn,
                MutSavePolyglotOff,
                SavePolyglot,
                "Reserve 1 Polyglot stack during stationary filler",
                "Disable stationary Polyglot reservation")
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
