using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.WhiteMage;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配治疗开关、减伤热键、更新日志与窗格。</summary>
internal static class WhiteMageSettings
{
    public const string Heal = "heal";
    public const string Esuna = "esuna";
    public const string MovingLily = "moving_lily";
    public const string BuildBloodLily = "build_blood_lily";
    public const string DelayCaress = "delay_caress";
    public const string Potion = "potion";
    public const string CountdownPull = "countdown-pull";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutEsunaOn = "mut.esuna.on";
    public const string MutMovingLilyOn = "mut.moving_lily.on";
    public const string MutMovingLilyOff = "mut.moving_lily.off";
    public const string MutBuildBloodLilyOn = "mut.build_blood_lily.on";
    public const string MutBuildBloodLilyOff = "mut.build_blood_lily.off";
    public const string MutDelayCaressOff = "mut.delay_caress.off";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyTemperance = "mit.party.temperance";
    public const string HotkeyLiturgy = "mit.party.liturgy";
    public const string HotkeyBenison = "mit.ally.benison";
    public const string HotkeySurecast = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>白魔法师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.whm", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                Heal,
                "ai.whm.heal", // 自动治疗
                "ai.whm.short.heal", // 自动治疗
                defaultValue: true,
                sectionKey: "ai.whm.section.healing", // 治疗与驱散
                descriptionKey: "ai.whm.heal_hint",
                includeInOverlay: true)
            .AddToggle(
                Esuna,
                "ai.whm.esuna", // 自动康复
                "ai.whm.short.esuna", // 自动康复
                defaultValue: true,
                sectionKey: "ai.whm.section.healing", // 治疗与驱散
                descriptionKey: "ai.whm.esuna_hint",
                includeInOverlay: true)
            .AddToggle(
                MovingLily,
                "ai.whm.moving_lily", // 移动蓝花
                "ai.whm.short.moving_lily", // 移动蓝花
                defaultValue: true,
                sectionKey: "ai.whm.section.healing", // 治疗与驱散
                descriptionKey: "ai.whm.moving_lily_hint",
                includeInOverlay: true)
            .AddToggle(
                BuildBloodLily,
                "ai.whm.build_blood_lily", // 主动攒红花
                "ai.whm.short.build_blood_lily", // 主动攒红花
                defaultValue: true,
                sectionKey: "ai.whm.section.healing", // 治疗与驱散
                descriptionKey: "ai.whm.build_blood_lily_hint", // 抬血压力小时开始
                includeInOverlay: true)
            .AddToggle(
                DelayCaress,
                "ai.whm.delay_caress", // 神爱延迟
                "ai.whm.short.delay_caress", // 神爱延迟
                defaultValue: false,
                sectionKey: "ai.whm.section.healing", // 治疗与驱散
                descriptionKey: "ai.whm.delay_caress_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.whm.potion", // 双数分钟爆发使用意念药
                "ai.whm.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.whm.section.combat", // 战斗与道中控制
                descriptionKey: "ai.whm.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.whm.countdown_pull", // 倒计时预读闪耀
                "ai.whm.short.countdown_pull", // 倒计时预读
                defaultValue: true,
                sectionKey: "ai.whm.section.combat", // 战斗与道中控制
                descriptionKey: "ai.whm.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.whm.dungeon_save_burst", // 四人本残血波次保留爆发
                "ai.whm.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.whm.section.combat", // 战斗与道中控制
                descriptionKey: "ai.whm.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyTemperance,
                "ai.whm.hotkey.temperance", // 节制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                WhiteMageActions.Temperance.CanonicalId)
            .AddOverlayHotkey(
                HotkeyLiturgy,
                "ai.whm.hotkey.liturgy", // 礼仪之铃
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                WhiteMageActions.Bell.CanonicalId)
            .AddOverlayHotkey(
                HotkeyBenison,
                "ai.whm.hotkey.benison", // 神祝祷
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                WhiteMageActions.Benison.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.whm.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                WhiteMageActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutHealOn,
                MutHealOff,
                Heal,
                "Enable automatic single-target and AoE healing",
                "Silence automatic healing for timeline-driven high-end duties")
            .AddMutation(MutEsunaOn, Esuna, SettingValue.FromBool(true), "Enable automatic Esuna cleansing")
            .AddBoolMutations(
                MutMovingLilyOn,
                MutMovingLilyOff,
                MovingLily,
                "Spend lilies while moving",
                "Hold non-capped lilies while moving")
            .AddBoolMutations(
                MutBuildBloodLilyOn,
                MutBuildBloodLilyOff,
                BuildBloodLily,
                "Build Blood Lily while stationary",
                "Reserve lilies for healing and overcap protection while stationary")
            .AddMutation(MutDelayCaressOff, DelayCaress, SettingValue.FromBool(false), "Cast Divine Caress immediately after Temperance")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst mind potion")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst and DoTs on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddPreset(
                PresetHighEnd,
                MutHealOff,
                MutEsunaOn,
                MutMovingLilyOff,
                MutBuildBloodLilyOn,
                MutDungeonSaveBurstOff,
                MutDelayCaressOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutEsunaOn,
                MutMovingLilyOff,
                MutBuildBloodLilyOff,
                MutDungeonSaveBurstOn,
                MutDelayCaressOff,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.whm.changelog.4_2_0.title",
                "ai.whm.changelog.4_2_0.healer_status",
                "ai.whm.changelog.4_2_0.dungeon",
                "ai.whm.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.whm.changelog.4_1_0.title",
                "ai.whm.changelog.4_1_0.ui",
                "ai.whm.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.whm.changelog.4_0_0.title",
                "ai.whm.changelog.4_0_0.priority",
                "ai.whm.changelog.4_0_0.timeline")
            .Build();
}
