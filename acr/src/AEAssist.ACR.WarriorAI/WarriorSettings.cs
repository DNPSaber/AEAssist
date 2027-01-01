using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;

namespace AEAssist.ACR.WarriorAI;

/// <summary>战士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class WarriorSettings
{
    public const string AutoPull = "auto-pull";
    public const string HoldOnslaughtWhileMoving = "hold-onslaught-moving";
    public const string AutoInvuln = "auto-invuln";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string RangedFillerGcdWindowMs = MeleeEngagementSnapshot.RangedFillerGcdWindowMsSettingKey;
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyShakeItOff = "mit.party.shake_it_off";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeyHolmgang = "mit.self.holmgang";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutAutoInvulnOn = "mut.auto_invuln.on";
    public const string MutAutoInvulnOff = "mut.auto_invuln.off";
    public const string MutHoldOnslaughtMovingOn = "mut.hold_onslaught_moving.on";
    private const string MutAutoRangedFillerOn = "mut.auto_ranged_filler.on";
    private const string MutAutoRangedFillerOff = "mut.auto_ranged_filler.off";

    private static readonly UiDependency[] AutoRangedFillerEnabled =
    [
        new(AutoRangedFiller, UiDependencyOperator.Equals, SettingValue.FromBool(true))
    ];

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
                MobilitySettingKeys.ReserveDash,
                "ai.war.reserve_dash", // 保留一层突进
                "ai.war.short.reserve_dash", // 保留突进
                defaultValue: false,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.reserve_dash_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                AutoInvuln,
                "ai.war.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.auto_invuln_hint")
            .AddToggleSetting(
                HoldOnslaughtWhileMoving,
                "ai.war.hold_onslaught_moving", // 移动时暂缓猛攻突进
                defaultValue: true,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.hold_onslaught_moving_hint")
            .AddToggle(
                AutoRangedFiller,
                "ai.war.auto_ranged_filler", // 自动飞斧
                "ai.war.short.auto_ranged_filler", // 飞斧
                defaultValue: true,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddIntSetting(
                RangedFillerGcdWindowMs,
                "ai.war.ranged_filler_gcd_window_ms", // 远程填充排队窗口 (ms)
                defaultValue: MeleeEngagementSnapshot.DefaultRangedQueueCommitMs,
                minimum: 0,
                maximum: 500,
                step: 25,
                sectionKey: "ai.war.section.combat", // 战斗控制
                descriptionKey: "ai.war.ranged_filler_gcd_window_ms_hint",
                dependencies: AutoRangedFillerEnabled)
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
                MutAutoInvulnOn,
                MutAutoInvulnOff,
                AutoInvuln,
                "Allow Holmgang in auto-mitigation",
                "Keep Holmgang manual (disable auto-invulnerability)")
            .AddMutation(MutHoldOnslaughtMovingOn, HoldOnslaughtWhileMoving, SettingValue.FromBool(true), "Hold Onslaught and non-expiring Primal Rend while moving")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Tomahawk fallback when disengaged",
                "Disable automatic Tomahawk fallback")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutHoldOnslaughtMovingOn,
                MutAutoInvulnOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOn,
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
