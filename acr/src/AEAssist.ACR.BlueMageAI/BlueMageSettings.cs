using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlueMage;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>青魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配治疗/爆发开关、减伤热键与更新日志。</summary>
internal static class BlueMageSettings
{
    public const string Heal = "heal";
    public const string Cleanse = "cleanse";
    public const string MoonFlute = "moon_flute";
    public const string FinalSting = "final_sting";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutCleanseOn = "mut.cleanse.on";
    public const string MutCleanseOff = "mut.cleanse.off";
    public const string MutMoonFluteOn = "mut.moon_flute.on";
    public const string MutMoonFluteOff = "mut.moon_flute.off";
    public const string MutFinalStingOn = "mut.final_sting.on";
    public const string MutFinalStingOff = "mut.final_sting.off";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>青魔法师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.blu", controlsPerRow: 4, hotkeysPerRow: 5)
            .AddToggle(
                Heal,
                "ai.blu.heal", // 自动治疗
                "ai.blu.short.heal", // 自动治疗
                defaultValue: true,
                sectionKey: "ai.blu.section.healing", // 治疗与驱散
                descriptionKey: "ai.blu.heal_hint",
                includeInOverlay: true)
            .AddToggle(
                Cleanse,
                "ai.blu.cleanse", // 自动蜕皮驱散
                "ai.blu.short.cleanse", // 蜕皮驱散
                defaultValue: true,
                sectionKey: "ai.blu.section.healing", // 治疗与驱散
                descriptionKey: "ai.blu.cleanse_hint",
                includeInOverlay: true)
            .AddToggle(
                MoonFlute,
                "ai.blu.moon_flute", // 自动月之笛爆发
                "ai.blu.short.moon_flute", // 月之笛
                defaultValue: true,
                sectionKey: "ai.blu.section.burst", // 爆发与输出
                descriptionKey: "ai.blu.moon_flute_hint",
                includeInOverlay: true)
            .AddToggle(
                FinalSting,
                "ai.blu.final_sting", // 终战终极针斩杀
                "ai.blu.short.final_sting", // 终极针
                defaultValue: false,
                sectionKey: "ai.blu.section.burst", // 爆发与输出
                descriptionKey: "ai.blu.final_sting_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.blu.potion", // 月之笛爆发使用意力药
                "ai.blu.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.blu.section.burst", // 爆发与输出
                descriptionKey: "ai.blu.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.blu.dungeon_save_burst", // 副本道中保留爆发
                "ai.blu.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.blu.section.dungeon", // 副本与日随
                descriptionKey: "ai.blu.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                BlueMageCommands.CommandAddle,
                "ai.blu.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                BlueMageActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                BlueMageCommands.CommandGobskin,
                "ai.blu.hotkey.gobskin", // 哥布防御
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                BlueMageActions.Gobskin.CanonicalId)
            .AddOverlayHotkey(
                BlueMageCommands.CommandDiamondback,
                "ai.blu.hotkey.diamondback", // 超硬化
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                BlueMageActions.Diamondback.CanonicalId)
            .AddOverlayHotkey(
                BlueMageCommands.CommandExuviation,
                "ai.blu.hotkey.exuviation", // 蜕皮
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                BlueMageActions.Exuviation.CanonicalId)
            .AddOverlayHotkey(
                BlueMageCommands.CommandSurecast,
                "ai.blu.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                BlueMageActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutHealOn,
                MutHealOff,
                Heal,
                "Enable automatic healing and raise",
                "Disable automatic healing and raise")
            .AddBoolMutations(
                MutCleanseOn,
                MutCleanseOff,
                Cleanse,
                "Enable automatic Exuviation cleanse",
                "Disable automatic Exuviation cleanse")
            .AddBoolMutations(
                MutMoonFluteOn,
                MutMoonFluteOff,
                MoonFlute,
                "Enable automatic Moon Flute burst windows",
                "Disable automatic Moon Flute burst windows")
            .AddBoolMutations(
                MutFinalStingOn,
                MutFinalStingOff,
                FinalSting,
                "Enable Final Sting end-of-fight finisher",
                "Disable Final Sting end-of-fight finisher")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst intelligence potion")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst and DoTs on dying dungeon trash packs",
                "Spend burst normally without dungeon trash hold")
            .AddPreset(
                PresetHighEnd,
                MutHealOn,
                MutCleanseOn,
                MutMoonFluteOn,
                MutFinalStingOff,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutCleanseOn,
                MutMoonFluteOn,
                MutFinalStingOff,
                MutDungeonSaveBurstOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.blu.changelog.4_2_0.title",
                "ai.blu.changelog.4_2_0.dungeon",
                "ai.blu.changelog.4_2_0.presets",
                "ai.blu.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.blu.changelog.4_1_0.title",
                "ai.blu.changelog.4_1_0.burst",
                "ai.blu.changelog.4_1_0.ui")
            .Build();
}
