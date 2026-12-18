using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、减伤热键、更新日志与浮层窗格。</summary>
internal static class DancerSettings
{
    public const string AutoPull = DancerOpener.AutoPull;
    public const string AutoPartner = "auto-partner";
    public const string AutoImprovisation = "auto-improvisation";
    public const string Potion = "potion";
    public const string StrongAlign = "strong-align";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string AutoPreDance = "auto-pre-dance";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPreDanceOn = "mut.auto_pre_dance.on";
    public const string MutAutoPreDanceOff = "mut.auto_pre_dance.off";
    public const string MutAutoPartnerOn = "mut.auto_partner.on";
    public const string MutAutoImprovisationOn = "mut.auto_improvisation.on";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyShieldSamba = "mit.party.shield_samba";
    public const string HotkeyImprovisation = "mit.party.improvisation";
    public const string HotkeyCuringWaltz = "mit.party.curing_waltz";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>舞者声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.dnc", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                AutoPull,
                "ai.dnc.countdown_pull", // 倒计时结束双色标准舞步开怪
                "ai.dnc.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.dnc.section.opener", // 开怪与起手
                descriptionKey: "ai.dnc.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoPreDance,
                "ai.dnc.auto_pre_dance", // 脱战自动预跳标准舞步
                "ai.dnc.short.auto_pre_dance", // 脱战预跳
                defaultValue: false,
                sectionKey: "ai.dnc.section.opener", // 开怪与起手
                descriptionKey: "ai.dnc.auto_pre_dance_hint",
                includeInOverlay: false)
            .AddToggle(
                AutoPartner,
                "ai.dnc.auto_partner", // 自动指定闭式舞姿舞伴
                "ai.dnc.short.auto_partner", // 自动舞伴
                defaultValue: true,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.auto_partner_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoImprovisation,
                "ai.dnc.auto_improvisation", // 自动即兴表演（120s）
                "ai.dnc.short.auto_improvisation", // 自动即兴
                defaultValue: true,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.auto_improvisation_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.dnc.potion", // 双数分钟爆发使用巧力药
                "ai.dnc.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                StrongAlign,
                "ai.dnc.strong_align", // 强对齐
                "ai.dnc.short.strong_align", // 强对齐
                defaultValue: false,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.strong_align_hint", // 技巧舞步即将就绪时，暂缓普通填充和常规剑舞。从下次可出手时算起，最多等 0.6 个 GCD（上限 1.5 秒）。
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.dnc.dungeon_save_burst", // 副本道中保留爆发
                "ai.dnc.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyShieldSamba,
                "ai.dnc.hotkey.shield_samba", // 防守之桑巴
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                ShieldSamba.CanonicalId)
            .AddOverlayHotkey(
                HotkeyImprovisation,
                "ai.dnc.hotkey.improvisation", // 即兴表演
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                Improvisation.CanonicalId)
            .AddOverlayHotkey(
                HotkeyCuringWaltz,
                "ai.dnc.hotkey.curing_waltz", // 治疗之华尔兹
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                CuringWaltz.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.dnc.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddMutation(MutAutoPullOn, AutoPull, SettingValue.FromBool(true), "Enable countdown Double Standard Finish pull")
            .AddBoolMutations(
                MutAutoPreDanceOn,
                MutAutoPreDanceOff,
                AutoPreDance,
                "Enable out-of-combat Standard Step prep",
                "Disable out-of-combat Standard Step prep")
            .AddMutation(MutAutoPartnerOn, AutoPartner, SettingValue.FromBool(true), "Enable automatic Closed Position partner selection")
            .AddMutation(MutAutoImprovisationOn, AutoImprovisation, SettingValue.FromBool(true), "Enable automatic Improvisation weave and finish")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst dexterity potion")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst dances and cooldowns on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOn,
                MutAutoPreDanceOff,
                MutAutoPartnerOn,
                MutAutoImprovisationOn,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutAutoPreDanceOn,
                MutAutoPartnerOn,
                MutAutoImprovisationOn,
                MutDungeonSaveBurstOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.dnc.changelog.4_2_0.title",
                "ai.dnc.changelog.4_2_0.interrupt",
                "ai.dnc.changelog.4_2_0.rotation",
                "ai.dnc.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.dnc.changelog.4_1_0.title",
                "ai.dnc.changelog.4_1_0.ui",
                "ai.dnc.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.dnc.changelog.4_0_0.title",
                "ai.dnc.changelog.4_0_0.priority",
                "ai.dnc.changelog.4_0_0.timeline")
            .Build();
}
