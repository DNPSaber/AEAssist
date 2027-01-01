using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>暗黑骑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class DarkKnightSettings
{
    public const string AutoPull = "auto-pull";
    public const string EmergencyAllyTbn = "emergency-ally-tbn";
    public const string AutoInvuln = "auto-invuln";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string RangedFillerGcdWindowMs = MeleeEngagementSnapshot.RangedFillerGcdWindowMsSettingKey;
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyDarkMissionary = "mit.party.dark_missionary";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeyLivingDead = "mit.self.living_dead";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutEmergencyAllyTbnOff = "mut.emergency_ally_tbn.off";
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
                MobilitySettingKeys.ReserveDash,
                "ai.drk.reserve_dash", // 保留一层突进
                "ai.drk.short.reserve_dash", // 保留突进
                defaultValue: false,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.reserve_dash_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                AutoInvuln,
                "ai.drk.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.auto_invuln_hint")
            .AddToggleSetting(
                EmergencyAllyTbn,
                "ai.drk.emergency_ally_tbn", // 紧急破低保队友至黑之夜
                defaultValue: false,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.emergency_ally_tbn_hint")
            .AddToggle(
                AutoRangedFiller,
                "ai.drk.auto_ranged_filler", // 自动伤残
                "ai.drk.short.auto_ranged_filler", // 伤残
                defaultValue: true,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddIntSetting(
                RangedFillerGcdWindowMs,
                "ai.drk.ranged_filler_gcd_window_ms", // 远程填充排队窗口 (ms)
                defaultValue: MeleeEngagementSnapshot.DefaultRangedQueueCommitMs,
                minimum: 0,
                maximum: 500,
                step: 25,
                sectionKey: "ai.drk.section.combat", // 战斗控制
                descriptionKey: "ai.drk.ranged_filler_gcd_window_ms_hint",
                dependencies: AutoRangedFillerEnabled)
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
                MutAutoInvulnOn,
                MutAutoInvulnOff,
                AutoInvuln,
                "Allow Living Dead in auto-mitigation",
                "Keep Living Dead manual (disable auto-invulnerability)")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Unmend fallback when disengaged",
                "Disable automatic Unmend fallback")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutEmergencyAllyTbnOff,
                MutAutoInvulnOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOn,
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
