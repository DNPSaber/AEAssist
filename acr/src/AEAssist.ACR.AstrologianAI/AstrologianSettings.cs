using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Astrologian;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、热键、更新日志与浮层窗格。</summary>
internal static class AstrologianSettings
{
    public const string Heal = "heal";
    public const string Esuna = "esuna";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string DivinationStar = "divination_star";
    public const string HotkeyDetonateStar = "ast.detonate_star";
    public const string HotkeyCollectiveUnconscious = "mit.party.collective_unconscious";
    public const string HotkeyNeutralSect = "mit.party.neutral_sect";
    public const string HotkeyExaltation = "mit.ally.exaltation";
    public const string HotkeySurecast = "util.anti_kb";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutEsunaOn = "mut.esuna.on";
    public const string MutDivinationStarOn = "mut.divination_star.on";
    public const string MutDivinationStarOff = "mut.divination_star.off";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>占星术士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.ast", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                Heal,
                "ai.ast.heal", // 自动治疗
                "ai.ast.short.heal", // 自动治疗
                defaultValue: true,
                sectionKey: "ai.ast.section.healing", // 治疗与驱散
                descriptionKey: "ai.ast.heal_hint",
                includeInOverlay: true)
            .AddToggle(
                Esuna,
                "ai.ast.esuna", // 自动康复
                "ai.ast.short.esuna", // 自动康复
                defaultValue: true,
                sectionKey: "ai.ast.section.healing", // 治疗与驱散
                descriptionKey: "ai.ast.esuna_hint",
                includeInOverlay: true)
            .AddToggle(
                DivinationStar,
                "ai.ast.divination_star", // 占卜地星
                "ai.ast.short.divination_star", // 占卜地星
                defaultValue: false,
                sectionKey: "ai.ast.section.healing", // 治疗与驱散
                descriptionKey: "ai.ast.divination_star_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.ast.potion", // 双数分钟爆发使用意念药
                "ai.ast.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.ast.section.combat", // 战斗控制
                descriptionKey: "ai.ast.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.ast.dungeon_save_burst", // 四人本残血波次保留爆发
                "ai.ast.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.ast.section.combat", // 战斗控制
                descriptionKey: "ai.ast.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyCollectiveUnconscious,
                "ai.ast.hotkey.collective_unconscious", // 命运之轮
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                AstrologianActions.CollectiveUnconscious.CanonicalId)
            .AddOverlayHotkey(
                HotkeyNeutralSect,
                "ai.ast.hotkey.neutral_sect", // 中间学派
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                AstrologianActions.NeutralSect.CanonicalId)
            .AddOverlayHotkey(
                HotkeyExaltation,
                "ai.ast.hotkey.exaltation", // 擢升
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                AstrologianActions.Exaltation.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.ast.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                AstrologianActions.Surecast.CanonicalId)
            .AddHotkey(
                HotkeyDetonateStar,
                "ai.ast.hotkey.detonate_star", // 引爆地星
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                new Binding(BindingKind.Command, HotkeyDetonateStar),
                iconActionId: AstrologianActions.StellarDetonation.CanonicalId,
                combatOnly: false, // 倒计时预放后也允许主动引爆；命令自身校验两阶段状态。
                includeInOverlay: true)
            .AddMutation(MutHealOn, Heal, SettingValue.FromBool(true), "Enable automatic healing")
            .AddMutation(MutHealOff, Heal, SettingValue.FromBool(false), "Disable automatic healing for timeline-driven high-end duties")
            .AddMutation(MutEsunaOn, Esuna, SettingValue.FromBool(true), "Enable automatic Esuna")
            .AddBoolMutations(
                MutDivinationStarOn,
                MutDivinationStarOff,
                DivinationStar,
                "Align Earthly Star with Divination",
                "Use Earthly Star flexibly for damage and healing")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst mind potion")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddPreset(
                PresetHighEnd,
                MutHealOff,
                MutEsunaOn,
                MutDungeonSaveBurstOff,
                MutDivinationStarOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutEsunaOn,
                MutDungeonSaveBurstOn,
                MutDivinationStarOff,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.ast.changelog.4_2_0.title",
                "ai.ast.changelog.4_2_0.dungeon",
                "ai.ast.changelog.4_2_0.safety",
                "ai.ast.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.ast.changelog.4_1_0.title",
                "ai.ast.changelog.4_1_0.ui",
                "ai.ast.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-12-11",
                "ai.ast.changelog.4_0_0.title",
                "ai.ast.changelog.4_0_0.priority",
                "ai.ast.changelog.4_0_0.timeline")
            .Build();
}
