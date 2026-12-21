using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>暗黑骑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class DarkKnightSettings
{
    public const string AutoPull = "auto-pull";
    public const string CountdownPull = "countdown-pull";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string EmergencyAllyTbn = "emergency-ally-tbn";
    public const string AutoInvuln = "auto-invuln";
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyDarkMissionary = "mit.party.dark_missionary";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeyLivingDead = "mit.self.living_dead";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutEmergencyAllyTbnOff = "mut.emergency_ally_tbn.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutAutoInvulnOn = "mut.auto_invuln.on";
    public const string MutAutoInvulnOff = "mut.auto_invuln.off";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>暗黑骑士声明的完整 UI、热键、变更、预设、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.drk")
            .AddToggle(
                AutoPull,
                "ai.drk.auto_pull", // 自动拉怪并维持一仇（迷宫）
                "ai.drk.short.auto_pull", // 自动拉怪
                defaultValue: false,
                sectionKey: "ai.drk.section.pull", // 开怪与拉怪
                descriptionKey: "ai.drk.auto_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.drk.countdown_pull", // 倒计时伤残开怪
                "ai.drk.short.countdown_pull", // 倒计时伤残
                defaultValue: false,
                sectionKey: "ai.drk.section.pull", // 开怪与拉怪
                descriptionKey: "ai.drk.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.drk.potion", // 双数分钟爆发使用力量药
                "ai.drk.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.drk.dungeon_save_burst", // 四人本残血波次保留爆发
                "ai.drk.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoInvuln,
                "ai.drk.auto_invuln", // 无敌参与自动减伤
                "ai.drk.short.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.auto_invuln_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                EmergencyAllyTbn,
                "ai.drk.emergency_ally_tbn", // 紧急破低保队友至黑之夜
                defaultValue: false,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.emergency_ally_tbn_hint")
            .AddOverlayHotkey(
                ShirkOtherTank,
                "ai.drk.hotkey.shirk_other_tank", // 退避给另一名坦克
                new HotkeyChord(VirtualKeys.VK_T, Control: true, Alt: true),
                DarkKnightActions.Shirk.CanonicalId,
                nameof(DarkKnightCommands.ShirkOtherTank))
            .AddOverlayHotkey(
                HotkeyReprisal,
                "ai.drk.hotkey.reprisal", // 雪仇
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                DarkKnightActions.Reprisal.CanonicalId)
            .AddOverlayHotkey(
                HotkeyDarkMissionary,
                "ai.drk.hotkey.dark_missionary", // 暗黑布道
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                DarkKnightActions.DarkMissionary.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRampart,
                "ai.drk.hotkey.rampart", // 铁壁
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                DarkKnightActions.Rampart.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.drk.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                DarkKnightActions.ArmsLength.CanonicalId)
            .AddOverlayHotkey(
                HotkeyLivingDead,
                "ai.drk.hotkey.living_dead", // 行尸走肉
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                DarkKnightActions.LivingDead.CanonicalId)
            .AddBoolMutations(
                MutAutoPullOn,
                MutAutoPullOff,
                AutoPull,
                "Enable dungeon trash auto-pull",
                "Disable dungeon trash auto-pull")
            .AddMutation(MutEmergencyAllyTbnOff, EmergencyAllyTbn, SettingValue.FromBool(false), "Disable emergency ally The Blackest Night MP-reserve override")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddBoolMutations(
                MutAutoInvulnOn,
                MutAutoInvulnOff,
                AutoInvuln,
                "Allow Living Dead in auto-mitigation",
                "Keep Living Dead manual (disable auto-invulnerability)")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutEmergencyAllyTbnOff,
                MutDungeonSaveBurstOff,
                MutAutoInvulnOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOn,
                MutDungeonSaveBurstOn,
                MutPotionOff,
                MutAutoInvulnOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-18",
                "ai.drk.changelog.4_2_0.title",
                "ai.drk.changelog.4_2_0.invuln")
            .AddChangelog(
                "4.1.0",
                "2026-12-15",
                "ai.drk.changelog.4_1_0.title",
                "ai.drk.changelog.4_1_0.dungeon",
                "ai.drk.changelog.4_1_0.safety",
                "ai.drk.changelog.4_1_0.fixes")
            .AddChangelog(
                "4.0.0",
                "2026-12-11",
                "ai.drk.changelog.4_0_0.title",
                "ai.drk.changelog.4_0_0.priority",
                "ai.drk.changelog.4_0_0.timeline",
                "ai.drk.changelog.4_0_0.debug")
            .Build();
}
