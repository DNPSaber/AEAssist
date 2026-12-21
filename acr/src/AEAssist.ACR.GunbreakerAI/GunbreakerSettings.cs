using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Gunbreaker;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>绝枪战士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class GunbreakerSettings
{
    public const string AutoPull = "auto-pull";
    public const string CountdownPull = "countdown-pull";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string AutoInvuln = "auto-invuln";
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyHeartOfLight = "mit.party.heart_of_light";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeySuperbolide = "mit.self.superbolide";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutAutoInvulnOn = "mut.auto_invuln.on";
    public const string MutAutoInvulnOff = "mut.auto_invuln.off";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>绝枪战士声明的完整 UI、热键、变更、预设、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.gnb")
            .AddToggle(
                AutoPull,
                "ai.gnb.auto_pull", // 自动拉怪并维持一仇（迷宫）
                "ai.gnb.short.auto_pull", // 自动拉怪
                defaultValue: false,
                sectionKey: "ai.gnb.section.pull", // 开怪与拉怪
                descriptionKey: "ai.gnb.auto_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.gnb.countdown_pull", // 倒计时闪雷弹开怪
                "ai.gnb.short.countdown_pull", // 倒计时闪雷弹
                defaultValue: false,
                sectionKey: "ai.gnb.section.pull", // 开怪与拉怪
                descriptionKey: "ai.gnb.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.gnb.potion", // 双数分钟爆发使用力量药
                "ai.gnb.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.gnb.dungeon_save_burst", // 四人本残血波次保留爆发
                "ai.gnb.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoInvuln,
                "ai.gnb.auto_invuln", // 无敌参与自动减伤
                "ai.gnb.short.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.auto_invuln_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                ShirkOtherTank,
                "ai.gnb.hotkey.shirk_other_tank", // 退避给另一名坦克
                new HotkeyChord(VirtualKeys.VK_T, Control: true, Alt: true),
                GunbreakerActions.Shirk.CanonicalId,
                nameof(GunbreakerCommands.ShirkOtherTank))
            .AddOverlayHotkey(
                HotkeyReprisal,
                "ai.gnb.hotkey.reprisal", // 雪仇
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                GunbreakerActions.Reprisal.CanonicalId)
            .AddOverlayHotkey(
                HotkeyHeartOfLight,
                "ai.gnb.hotkey.heart_of_light", // 光之心
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                GunbreakerActions.HeartOfLight.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRampart,
                "ai.gnb.hotkey.rampart", // 铁壁
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                GunbreakerActions.Rampart.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.gnb.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                GunbreakerActions.ArmsLength.CanonicalId)
            .AddOverlayHotkey(
                HotkeySuperbolide,
                "ai.gnb.hotkey.superbolide", // 超火流星
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                GunbreakerActions.Superbolide.CanonicalId)
            .AddBoolMutations(
                MutAutoPullOn,
                MutAutoPullOff,
                AutoPull,
                "Enable dungeon trash auto-pull",
                "Disable dungeon trash auto-pull")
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
                "Allow Superbolide in auto-mitigation",
                "Keep Superbolide manual (disable auto-invulnerability)")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutDungeonSaveBurstOff,
                MutAutoInvulnOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOn,
                MutDungeonSaveBurstOn,
                MutPotionOff,
                MutAutoInvulnOn)
            .AddChangelog(
                "4.2.1",
                "2026-12-18",
                "ai.gnb.changelog.4_2_1.title",
                "ai.gnb.changelog.4_2_1.invuln")
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.gnb.changelog.4_2_0.title",
                "ai.gnb.changelog.4_2_0.dungeon",
                "ai.gnb.changelog.4_2_0.safety",
                "ai.gnb.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.gnb.changelog.4_1_0.title",
                "ai.gnb.changelog.4_1_0.ui",
                "ai.gnb.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.gnb.changelog.4_0_0.title",
                "ai.gnb.changelog.4_0_0.priority",
                "ai.gnb.changelog.4_0_0.timeline")
            .Build();
}
