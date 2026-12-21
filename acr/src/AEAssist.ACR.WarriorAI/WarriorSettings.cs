using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;

namespace AEAssist.ACR.WarriorAI;

/// <summary>战士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class WarriorSettings
{
    public const string AutoPull = "auto-pull";
    public const string CountdownPull = "countdown-pull";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string HoldOnslaughtWhileMoving = "hold-onslaught-moving";
    public const string AutoInvuln = "auto-invuln";
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyShakeItOff = "mit.party.shake_it_off";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeyHolmgang = "mit.self.holmgang";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutAutoInvulnOn = "mut.auto_invuln.on";
    public const string MutAutoInvulnOff = "mut.auto_invuln.off";
    public const string MutHoldOnslaughtMovingOn = "mut.hold_onslaught_moving.on";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>战士声明的完整 UI、热键、变更、预设、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.war")
            .AddToggle(
                AutoPull,
                "ai.war.auto_pull", // 自动拉怪并维持一仇（迷宫）
                "ai.war.short.auto_pull", // 自动拉怪
                defaultValue: false,
                sectionKey: "ai.war.section.pull", // 开怪与拉怪
                descriptionKey: "ai.war.auto_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.war.countdown_pull", // 倒计时飞斧开怪
                "ai.war.short.countdown_pull", // 倒计时飞斧
                defaultValue: false,
                sectionKey: "ai.war.section.pull", // 开怪与拉怪
                descriptionKey: "ai.war.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.war.potion", // 双数分钟爆发使用力量药
                "ai.war.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.war.dungeon_save_burst", // 四人本残血波次保留爆发
                "ai.war.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoInvuln,
                "ai.war.auto_invuln", // 无敌参与自动减伤
                "ai.war.short.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.auto_invuln_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                HoldOnslaughtWhileMoving,
                "ai.war.hold_onslaught_moving", // 移动时暂缓猛攻突进
                defaultValue: true,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.hold_onslaught_moving_hint")
            .AddOverlayHotkey(
                ShirkOtherTank,
                "ai.war.hotkey.shirk_other_tank", // 退避给另一名坦克
                new HotkeyChord(VirtualKeys.VK_T, Control: true, Alt: true),
                WarriorActions.Shirk.CanonicalId,
                nameof(WarriorCommands.ShirkOtherTank))
            .AddOverlayHotkey(
                HotkeyReprisal,
                "ai.war.hotkey.reprisal", // 雪仇
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                WarriorActions.Reprisal.CanonicalId)
            .AddOverlayHotkey(
                HotkeyShakeItOff,
                "ai.war.hotkey.shake_it_off", // 摆脱
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                WarriorActions.Shake.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRampart,
                "ai.war.hotkey.rampart", // 铁壁
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                WarriorActions.Rampart.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.war.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                WarriorActions.ArmsLength.CanonicalId)
            .AddOverlayHotkey(
                HotkeyHolmgang,
                "ai.war.hotkey.holmgang", // 死斗
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                WarriorActions.Holmgang.CanonicalId)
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
                "Allow Holmgang in auto-mitigation",
                "Keep Holmgang manual (disable auto-invulnerability)")
            .AddMutation(MutHoldOnslaughtMovingOn, HoldOnslaughtWhileMoving, SettingValue.FromBool(true), "Hold Onslaught and non-expiring Primal Rend while moving")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutDungeonSaveBurstOff,
                MutHoldOnslaughtMovingOn,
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
                "ai.war.changelog.4_2_1.title",
                "ai.war.changelog.4_2_1.invuln")
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.war.changelog.4_2_0.title",
                "ai.war.changelog.4_2_0.dungeon",
                "ai.war.changelog.4_2_0.safety",
                "ai.war.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.war.changelog.4_1_0.title",
                "ai.war.changelog.4_1_0.ui",
                "ai.war.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.war.changelog.4_0_0.title",
                "ai.war.changelog.4_0_0.priority",
                "ai.war.changelog.4_0_0.timeline")
            .Build();
}
