using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键、设置、更新日志与窗格。</summary>
internal static class MachinistSettings
{
    public const string WildfireBossOnly = "wildfire-boss-only";
    public const string NoSplashKey = "no-splash";
    public const string RobotBattery = "robot-battery";
    public const string AutomaticRobotBattery = "auto";

    public const string MutWildfireBossOnlyOn = "mut.wildfire_boss_only.on";
    public const string MutWildfireBossOnlyOff = "mut.wildfire_boss_only.off";
    public const string MutRobotBatteryAuto = "mut.robot_battery.auto";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyTactician = "mit.party.tactician";
    public const string HotkeyDismantle = "mit.party.dismantle";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    private static readonly IReadOnlyList<UiOption> RobotBatteryOptions =
    [
        new(AutomaticRobotBattery, "ai.mch.robot_battery_auto"),
        new("50", "ai.mch.robot_battery_50"),
        new("60", "ai.mch.robot_battery_60"),
        new("70", "ai.mch.robot_battery_70"),
        new("80", "ai.mch.robot_battery_80"),
        new("90", "ai.mch.robot_battery_90"),
        new("100", "ai.mch.robot_battery_100"),
    ];

    /// <summary>机工士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    public static bool NoSplash(ICallbackContext? context) =>
        SettingQuery.ReadBoolOrDefault(context, NoSplashKey, false);

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.mch", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddSelectSetting(
                RobotBattery,
                "ai.mch.robot_battery", // 召唤电能
                AutomaticRobotBattery,
                RobotBatteryOptions,
                sectionKey: "ai.mch.section.combat", // 战斗控制
                descriptionKey: "ai.mch.robot_battery_hint",
                isControl: true)
            .AddToggle(
                NoSplashKey,
                "ai.mch.no_splash", // 禁止溅射
                shortLabelKey: "ai.mch.no_splash",
                defaultValue: false,
                sectionKey: "ai.mch.section.combat", // 战斗控制
                descriptionKey: "ai.mch.no_splash_hint",
                defaultHidden: false)
            .AddToggleSetting(
                WildfireBossOnly,
                "ai.mch.wildfire_boss_only", // 野火仅用于 Boss
                defaultValue: false,
                sectionKey: "ai.mch.section.burst", // 爆发对齐
                descriptionKey: "ai.mch.wildfire_boss_only_hint")
            .AddOverlayHotkey(
                HotkeyTactician,
                "ai.mch.hotkey.tactician", // 策动
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                MachinistActions.Tactician.CanonicalId)
            .AddOverlayHotkey(
                HotkeyDismantle,
                "ai.mch.hotkey.dismantle", // 武装解除
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                MachinistActions.Dismantle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.mch.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                MachinistActions.ArmsLength.CanonicalId)
            .AddBoolMutations(
                MutWildfireBossOnlyOn,
                MutWildfireBossOnlyOff,
                WildfireBossOnly,
                "Restrict automatic Wildfire to bosses and striking dummies",
                "Allow automatic Wildfire on any valid target")
            .AddMutation(MutRobotBatteryAuto, RobotBattery, SettingValue.FromOptionKey(AutomaticRobotBattery), "Automatically summon Automaton Queen on burst or overcap")
            .AddPreset(
                PresetHighEnd,
                MutWildfireBossOnlyOff,
                MutRobotBatteryAuto)
            .AddPreset(
                PresetDungeon,
                MutWildfireBossOnlyOn,
                MutRobotBatteryAuto)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.mch.changelog.4_2_0.title",
                "ai.mch.changelog.4_2_0.channel",
                "ai.mch.changelog.4_2_0.dungeon",
                "ai.mch.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.mch.changelog.4_1_0.title",
                "ai.mch.changelog.4_1_0.ui",
                "ai.mch.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.mch.changelog.4_0_0.title",
                "ai.mch.changelog.4_0_0.priority",
                "ai.mch.changelog.4_0_0.timeline")
            .Build();
}
