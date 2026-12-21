using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkActions;

namespace AEAssist.ACR.MonkAI;

/// <summary>武僧面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪准备、爆发药、热键与浮层窗格。</summary>
internal static class MonkSettings
{
    public const string AutoMeditation = "auto-meditation";
    public const string AutoFormShift = "auto-form-shift";
    public const string CountdownPull = "countdown-pull";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string HoldThunderclapWhileMoving = "hold-thunderclap-moving";

    public const string MutAutoMeditationOn = "mut.auto_meditation.on";
    public const string MutAutoFormShiftOn = "mut.auto_form_shift.on";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutHoldThunderclapMovingOn = "mut.hold_thunderclap_moving.on";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyFeint = "mit.party.feint";
    public const string HotkeyMantra = "mit.party.mantra";
    public const string HotkeyRiddleOfEarth = "mit.self.riddle_of_earth";
    public const string HotkeyTrueNorth = "util.true_north";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>武僧声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.mnk", controlsPerRow: 5, hotkeysPerRow: 5)
            .AddToggle(
                AutoMeditation,
                "ai.mnk.auto_meditation", // 战前与停手自动积蓄斗气
                "ai.mnk.short.auto_meditation", // 自动斗气
                defaultValue: true,
                sectionKey: "ai.mnk.section.opener", // 开怪与准备
                descriptionKey: "ai.mnk.auto_meditation_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoFormShift,
                "ai.mnk.auto_form_shift", // 倒计时与停手自动演武
                "ai.mnk.short.auto_form_shift", // 自动演武
                defaultValue: true,
                sectionKey: "ai.mnk.section.opener", // 开怪与准备
                descriptionKey: "ai.mnk.auto_form_shift_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.mnk.countdown_pull", // 倒计时结束自动开怪
                "ai.mnk.short.countdown_pull", // 倒计时开怪
                defaultValue: false,
                sectionKey: "ai.mnk.section.opener", // 开怪与准备
                descriptionKey: "ai.mnk.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.mnk.potion", // 偶数分钟爆发使用力量药
                "ai.mnk.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.mnk.section.combat", // 战斗控制
                descriptionKey: "ai.mnk.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.mnk.dungeon_save_burst", // 副本道中保留爆发
                "ai.mnk.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.mnk.section.dungeon", // 副本与日随
                descriptionKey: "ai.mnk.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                HoldThunderclapWhileMoving,
                "ai.mnk.hold_thunderclap_moving", // 移动时暂缓轻身步法突进
                defaultValue: true,
                sectionKey: "ai.mnk.section.combat", // 战斗控制
                descriptionKey: "ai.mnk.hold_thunderclap_moving_hint")
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.mnk.hotkey.feint", // 牵制（目标减伤）
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyMantra,
                "ai.mnk.hotkey.mantra", // 真言（团队受疗提高）
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                Mantra.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRiddleOfEarth,
                "ai.mnk.hotkey.riddle_of_earth", // 金刚极意 / 金刚周天
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                RiddleOfEarth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.mnk.hotkey.true_north", // 真北（无视身位）
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.mnk.hotkey.arms_length", // 亲疏自行（防击退）
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddMutation(MutAutoMeditationOn, AutoMeditation, SettingValue.FromBool(true), "Enable out-of-combat and downtime Meditation")
            .AddMutation(MutAutoFormShiftOn, AutoFormShift, SettingValue.FromBool(true), "Enable pre-pull and downtime Form Shift")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutHoldThunderclapMovingOn, HoldThunderclapWhileMoving, SettingValue.FromBool(true), "Hold Thunderclap gap-closer while moving")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddPreset(
                PresetHighEnd,
                MutAutoMeditationOn,
                MutAutoFormShiftOn,
                MutDungeonSaveBurstOff,
                MutHoldThunderclapMovingOn)
            .AddPreset(
                PresetDungeon,
                MutAutoMeditationOn,
                MutAutoFormShiftOn,
                MutDungeonSaveBurstOn,
                MutHoldThunderclapMovingOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.mnk.changelog.4_2_0.title",
                "ai.mnk.changelog.4_2_0.pb",
                "ai.mnk.changelog.4_2_0.burst",
                "ai.mnk.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.mnk.changelog.4_1_0.title",
                "ai.mnk.changelog.4_1_0.ui",
                "ai.mnk.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.mnk.changelog.4_0_0.title",
                "ai.mnk.changelog.4_0_0.priority",
                "ai.mnk.changelog.4_0_0.timeline")
            .Build();
}
