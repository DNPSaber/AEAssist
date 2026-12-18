using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键、设置、更新日志与窗格。</summary>
internal static class MachinistSettings
{
    public const string WildfireBossOnly = "wildfire-boss-only";
    public const string RobotBattery = "robot-battery";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string AutomaticRobotBattery = "auto";

    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutWildfireBossOnlyOn = "mut.wildfire_boss_only.on";
    public const string MutWildfireBossOnlyOff = "mut.wildfire_boss_only.off";
    public const string MutRobotBatteryAuto = "mut.robot_battery.auto";
    public const string MutPotionOff = "mut.potion.off";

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
            .AddToggleSetting(
                WildfireBossOnly,
                "ai.mch.wildfire_boss_only", // 野火仅用于 Boss
                defaultValue: false,
                sectionKey: "ai.mch.section.burst", // 爆发对齐
                descriptionKey: "ai.mch.wildfire_boss_only_hint")
            .AddToggle(
                Potion,
                "ai.mch.potion", // 双数分钟爆发使用巧力药
                "ai.mch.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.mch.section.burst", // 爆发对齐
                // 爆发时在第一插自动使用巧力之宝药，优先让野火与超荷配对。过热或任意目标上有你的野火时不喝药。仅对首领和训练假人生效，默认关闭。
                descriptionKey: "ai.mch.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.mch.dungeon_save_burst", // 副本道中保留爆发
                "ai.mch.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.mch.section.combat", // 战斗控制
                descriptionKey: "ai.mch.dungeon_save_burst_hint",
                includeInOverlay: true)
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
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs and reserve 1 Drill/Reassemble charge for bosses",
                "Spend burst normally without dungeon trash hold")
            .AddBoolMutations(
                MutWildfireBossOnlyOn,
                MutWildfireBossOnlyOff,
                WildfireBossOnly,
                "Restrict automatic Wildfire to bosses and striking dummies",
                "Allow automatic Wildfire on any valid target")
            .AddMutation(MutRobotBatteryAuto, RobotBattery, SettingValue.FromOptionKey(AutomaticRobotBattery), "Automatically summon Automaton Queen on burst or overcap")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst dexterity potion")
            .AddPreset(
                PresetHighEnd,
                MutDungeonSaveBurstOff,
                MutWildfireBossOnlyOff,
                MutRobotBatteryAuto)
            .AddPreset(
                PresetDungeon,
                MutDungeonSaveBurstOn,
                MutWildfireBossOnlyOn,
                MutRobotBatteryAuto,
                MutPotionOff)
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
