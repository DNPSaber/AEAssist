using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Sage;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配治疗/心关/驱散/道中留爆发开关、双预设、减伤热键与更新日志。</summary>
internal static class SageSettings
{
    public const string Heal = "heal";
    public const string Esuna = "esuna";
    public const string AutoKardia = "auto_kardia";
    public const string Potion = "potion";
    public const string CountdownPull = "countdown-pull";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutEsunaOn = "mut.esuna.on";
    public const string MutAutoKardiaOn = "mut.auto_kardia.on";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyKerachole = "mit.party.kerachole";
    public const string HotkeyHolos = "mit.party.holos";
    public const string HotkeyPanhaima = "mit.party.panhaima";
    public const string HotkeySurecast = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>贤者声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.sge", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                Heal,
                "ai.sge.heal", // 自动治疗
                "ai.sge.short.heal", // 自动治疗
                defaultValue: true,
                sectionKey: "ai.sge.section.healing", // 治疗、心关与驱散
                descriptionKey: "ai.sge.heal_hint",
                includeInOverlay: true)
            .AddToggle(
                Esuna,
                "ai.sge.esuna", // 自动康复
                "ai.sge.short.esuna", // 自动康复
                defaultValue: true,
                sectionKey: "ai.sge.section.healing", // 治疗、心关与驱散
                descriptionKey: "ai.sge.esuna_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoKardia,
                "ai.sge.auto_kardia", // 自动心关
                "ai.sge.short.auto_kardia", // 自动心关
                defaultValue: true,
                sectionKey: "ai.sge.section.healing", // 治疗、心关与驱散
                descriptionKey: "ai.sge.auto_kardia_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.sge.potion", // 双数分钟爆发使用意念药
                "ai.sge.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.sge.section.combat", // 战斗控制
                descriptionKey: "ai.sge.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.sge.countdown_pull", // 倒计时预读注药
                "ai.sge.short.countdown_pull", // 倒计时预读
                defaultValue: true,
                sectionKey: "ai.sge.section.combat", // 战斗控制
                descriptionKey: "ai.sge.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.sge.dungeon_save_burst", // 四人本残血波次保留爆发与 DoT
                "ai.sge.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.sge.section.combat", // 战斗控制
                descriptionKey: "ai.sge.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyKerachole,
                "ai.sge.hotkey.kerachole", // 坚角清汁
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                SageActions.Kerachole.CanonicalId)
            .AddOverlayHotkey(
                HotkeyHolos,
                "ai.sge.hotkey.holos", // 整体论
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                SageActions.Holos.CanonicalId)
            .AddOverlayHotkey(
                HotkeyPanhaima,
                "ai.sge.hotkey.panhaima", // 泛输血
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                SageActions.Panhaima.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.sge.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                SageActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutHealOn,
                MutHealOff,
                Heal,
                "Enable automatic healing",
                "Silence automatic healing while keeping Kardia, damage, and Esuna")
            .AddMutation(MutEsunaOn, Esuna, SettingValue.FromBool(true), "Enable automatic Esuna")
            .AddMutation(MutAutoKardiaOn, AutoKardia, SettingValue.FromBool(true), "Enable automatic Kardia assignment")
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
                MutAutoKardiaOn,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutEsunaOn,
                MutAutoKardiaOn,
                MutDungeonSaveBurstOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.sge.changelog.4_2_0.title",
                "ai.sge.changelog.4_2_0.healer",
                "ai.sge.changelog.4_2_0.dungeon",
                "ai.sge.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.sge.changelog.4_1_0.title",
                "ai.sge.changelog.4_1_0.ui",
                "ai.sge.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-12-11",
                "ai.sge.changelog.4_0_0.title",
                "ai.sge.changelog.4_0_0.priority",
                "ai.sge.changelog.4_0_0.timeline")
            .Build();
}
