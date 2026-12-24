using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配战斗开关、防御热键、更新日志与浮层窗格。</summary>
internal static class SummonerSettings
{
    public const string AutoCrimsonCyclone = "auto-crimson-cyclone";
    public const string CrimsonCycloneMeleeOnly = "crimson-cyclone-melee-only";
    public const string HoldCrimsonCycloneWhileMoving = "hold-crimson-cyclone-moving";
    public const string AutoSwiftcast = "auto-swiftcast";
    public const string GarudaSwiftcast = "garuda-swiftcast";
    public const string IfritSwiftcast = "ifrit-swiftcast";
    public const string SmartSwiftcast = "smart-swiftcast";
    public const string HotkeyAddle = "mit.party.addle";
    public const string HotkeyRadiantAegis = "mit.self.radiant_aegis";
    public const string HotkeySurecast = "util.anti_kb";

    public const string MutAutoCrimsonCycloneOn = "mut.auto_crimson_cyclone.on";
    public const string MutCrimsonCycloneMeleeOnlyOff = "mut.crimson_cyclone_melee_only.off";
    public const string MutHoldCrimsonCycloneMovingOn = "mut.hold_crimson_cyclone_moving.on";
    public const string MutHoldCrimsonCycloneMovingOff = "mut.hold_crimson_cyclone_moving.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    private static readonly UiDependency[] AutoSwiftcastEnabled =
    [
        new(AutoSwiftcast, UiDependencyOperator.Equals, SettingValue.FromBool(true))
    ];

    /// <summary>召唤师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.smn", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                AutoSwiftcast,
                "ai.smn.auto_swiftcast", // 自动即刻
                "ai.smn.short.auto_swiftcast", // 自动即刻
                defaultValue: true,
                sectionKey: "ai.smn.section.combat", // 战斗与蛮神
                descriptionKey: "ai.smn.auto_swiftcast_hint")
            .AddToggleSetting(
                GarudaSwiftcast,
                "ai.smn.garuda_swiftcast", // 风神即刻
                defaultValue: true,
                sectionKey: "ai.smn.section.swiftcast", // 即刻咏唱
                descriptionKey: "ai.smn.garuda_swiftcast_hint",
                dependencies: AutoSwiftcastEnabled)
            .AddToggleSetting(
                IfritSwiftcast,
                "ai.smn.ifrit_swiftcast", // 火神即刻
                defaultValue: false,
                sectionKey: "ai.smn.section.swiftcast", // 即刻咏唱
                descriptionKey: "ai.smn.ifrit_swiftcast_hint",
                dependencies: AutoSwiftcastEnabled)
            .AddToggleSetting(
                SmartSwiftcast,
                "ai.smn.smart_swiftcast", // 智能即刻
                defaultValue: true,
                sectionKey: "ai.smn.section.swiftcast", // 即刻咏唱
                descriptionKey: "ai.smn.smart_swiftcast_hint",
                dependencies: AutoSwiftcastEnabled)
            .AddToggle(
                AutoCrimsonCyclone,
                "ai.smn.auto_crimson_cyclone", // 自动深红旋风突进
                "ai.smn.short.auto_crimson_cyclone", // 深红旋风
                defaultValue: true,
                sectionKey: "ai.smn.section.combat", // 战斗与蛮神
                descriptionKey: "ai.smn.auto_crimson_cyclone_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                CrimsonCycloneMeleeOnly,
                "ai.smn.crimson_cyclone_melee_only", // 近战旋风
                defaultValue: false,
                sectionKey: "ai.smn.section.dash_limits", // 深红旋风限制
                descriptionKey: "ai.smn.crimson_cyclone_melee_only_hint")
            .AddToggleSetting(
                HoldCrimsonCycloneWhileMoving,
                "ai.smn.hold_crimson_cyclone_moving", // 移动时暂停深红旋风突进
                defaultValue: true,
                sectionKey: "ai.smn.section.dash_limits", // 深红旋风限制
                descriptionKey: "ai.smn.hold_crimson_cyclone_moving_hint")
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.smn.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                SummonerActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRadiantAegis,
                "ai.smn.hotkey.radiant_aegis", // 守护之光
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                SummonerActions.RadiantAegis.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.smn.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                SummonerActions.Surecast.CanonicalId)
            .AddMutation(MutAutoCrimsonCycloneOn, AutoCrimsonCyclone, SettingValue.FromBool(true), "Enable automatic Crimson Cyclone gap-closer")
            .AddMutation(MutCrimsonCycloneMeleeOnlyOff, CrimsonCycloneMeleeOnly, SettingValue.FromBool(false), "Allow Crimson Cyclone from caster range when safe")
            .AddBoolMutations(
                MutHoldCrimsonCycloneMovingOn,
                MutHoldCrimsonCycloneMovingOff,
                HoldCrimsonCycloneWhileMoving,
                "Hold Crimson Cyclone while moving when Ifrit favor is not urgent",
                "Allow Crimson Cyclone while moving")
            .AddPreset(
                PresetHighEnd,
                MutAutoCrimsonCycloneOn,
                MutCrimsonCycloneMeleeOnlyOff,
                MutHoldCrimsonCycloneMovingOn)
            .AddPreset(
                PresetDungeon,
                MutAutoCrimsonCycloneOn,
                MutCrimsonCycloneMeleeOnlyOff,
                MutHoldCrimsonCycloneMovingOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.smn.changelog.4_2_0.title",
                "ai.smn.changelog.4_2_0.movement",
                "ai.smn.changelog.4_2_0.pitfalls",
                "ai.smn.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.smn.changelog.4_1_0.title",
                "ai.smn.changelog.4_1_0.ui",
                "ai.smn.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.smn.changelog.4_0_0.title",
                "ai.smn.changelog.4_0_0.priority",
                "ai.smn.changelog.4_0_0.timeline")
            .Build();
}
