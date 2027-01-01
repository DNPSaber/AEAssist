using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Gunbreaker;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>绝枪战士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class GunbreakerSettings
{
    public const string AutoPull = "auto-pull";
    public const string AutoInvuln = "auto-invuln";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string RangedFillerGcdWindowMs = MeleeEngagementSnapshot.RangedFillerGcdWindowMsSettingKey;
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyHeartOfLight = "mit.party.heart_of_light";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeySuperbolide = "mit.self.superbolide";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutAutoInvulnOn = "mut.auto_invuln.on";
    public const string MutAutoInvulnOff = "mut.auto_invuln.off";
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
                MobilitySettingKeys.ReserveDash,
                "ai.gnb.reserve_dash", // 保留一层突进
                "ai.gnb.short.reserve_dash", // 保留突进
                defaultValue: false,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.reserve_dash_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                AutoInvuln,
                "ai.gnb.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.auto_invuln_hint")
            .AddToggle(
                AutoRangedFiller,
                "ai.gnb.auto_ranged_filler", // 自动闪雷弹
                "ai.gnb.short.auto_ranged_filler", // 闪雷弹
                defaultValue: true,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddIntSetting(
                RangedFillerGcdWindowMs,
                "ai.gnb.ranged_filler_gcd_window_ms", // 远程填充排队窗口 (ms)
                defaultValue: MeleeEngagementSnapshot.DefaultRangedQueueCommitMs,
                minimum: 0,
                maximum: 500,
                step: 25,
                sectionKey: "ai.gnb.section.combat", // 战斗控制
                descriptionKey: "ai.gnb.ranged_filler_gcd_window_ms_hint",
                dependencies: AutoRangedFillerEnabled)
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
                MutAutoInvulnOn,
                MutAutoInvulnOff,
                AutoInvuln,
                "Allow Superbolide in auto-mitigation",
                "Keep Superbolide manual (disable auto-invulnerability)")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Lightning Shot fallback when disengaged",
                "Disable automatic Lightning Shot fallback")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutAutoInvulnOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOn,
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
