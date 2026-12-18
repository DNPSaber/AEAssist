using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键、更新日志与窗格。</summary>
internal static class SamuraiSettings
{
    public const string AutoTrueNorth = "auto-true-north";
    public const string Potion = "potion";
    public const string CountdownPull = "countdown-pull";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string HoldGyotenWhileMoving = "hold-gyoten-moving";
    public const string TrashHiganbanaHpMultiple = "trash-higanbana-hp-multiple";

    public const int DefaultTrashHiganbanaHpMultiple = 5;
    public const int MinTrashHiganbanaHpMultiple = 2;
    public const int MaxTrashHiganbanaHpMultiple = 20;

    public const string HotkeyFeint = SamuraiCommands.CommandFeint;
    public const string HotkeyTengentsu = SamuraiCommands.CommandTengentsu;
    public const string HotkeyTrueNorth = SamuraiCommands.CommandTrueNorth;
    public const string HotkeyArmsLength = SamuraiCommands.CommandAntiKb;

    public const string MutAutoTrueNorthOn = "mut.auto_true_north.on";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutCountdownPullOff = "mut.countdown_pull.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutHoldGyotenMovingOn = "mut.hold_gyoten_moving.on";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>武士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.sam")
            .AddToggle(
                AutoTrueNorth,
                "ai.sam.auto_true_north", // 自动真北覆盖月光/花车身位
                "ai.sam.short.auto_true_north", // 自动真北
                defaultValue: true,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.auto_true_north_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.sam.potion", // 双数分钟爆发使用刚力药
                "ai.sam.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.sam.countdown_pull", // 倒计时燕飞开怪
                "ai.sam.short.countdown_pull", // 倒计时燕飞
                defaultValue: false,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.sam.dungeon_save_burst", // 副本道中保留爆发
                "ai.sam.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.sam.section.dungeon", // 副本与日随
                descriptionKey: "ai.sam.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddIntSetting(
                TrashHiganbanaHpMultiple,
                "ai.sam.trash_higanbana_hp_multiple", // 小怪彼岸花厚血阈值（×玩家生命）
                defaultValue: DefaultTrashHiganbanaHpMultiple,
                minimum: MinTrashHiganbanaHpMultiple,
                maximum: MaxTrashHiganbanaHpMultiple,
                step: 1,
                sectionKey: "ai.sam.section.dungeon", // 副本与日随
                descriptionKey: "ai.sam.trash_higanbana_hp_multiple_hint")
            .AddToggleSetting(
                HoldGyotenWhileMoving,
                "ai.sam.hold_gyoten_moving", // 移动时暂缓必杀剑·晓天突进
                defaultValue: true,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.hold_gyoten_moving_hint")
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.sam.hotkey.feint", // 牵制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTengentsu,
                "ai.sam.hotkey.tengentsu", // 心眼 / 天眼通
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                ThirdEye.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.sam.hotkey.true_north", // 真北
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.sam.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddMutation(MutAutoTrueNorthOn, AutoTrueNorth, SettingValue.FromBool(true), "Enable automatic True North for Gekko and Kasha positionals")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddMutation(MutCountdownPullOff, CountdownPull, SettingValue.FromBool(false), "Disable automatic countdown Enpi pull")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutHoldGyotenMovingOn, HoldGyotenWhileMoving, SettingValue.FromBool(true), "Hold Gyoten while moving")
            .AddPreset(
                PresetHighEnd,
                MutAutoTrueNorthOn,
                MutDungeonSaveBurstOff,
                MutHoldGyotenMovingOn)
            .AddPreset(
                PresetDungeon,
                MutAutoTrueNorthOn,
                MutDungeonSaveBurstOn,
                MutHoldGyotenMovingOn,
                MutPotionOff,
                MutCountdownPullOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.sam.changelog.4_2_0.title",
                "ai.sam.changelog.4_2_0.safety",
                "ai.sam.changelog.4_2_0.dungeon",
                "ai.sam.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.sam.changelog.4_1_0.title",
                "ai.sam.changelog.4_1_0.rotation",
                "ai.sam.changelog.4_1_0.timeline")
            .Build();
}
