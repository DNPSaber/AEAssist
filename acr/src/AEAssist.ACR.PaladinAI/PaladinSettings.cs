using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;

namespace AEAssist.ACR.PaladinAI;

/// <summary>骑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、退避热键、更新日志与窗格。</summary>
internal static class PaladinSettings
{
    public const string AutoPull = "auto-pull";
    public const string HoldInterveneWhileMoving = "hold-intervene-moving";
    public const string AutoClemency = "auto-clemency";
    public const string AutoInvuln = "auto-invuln";
    public const string ReserveOath = "reserve-oath";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string RangedFillerGcdWindowMs = MeleeEngagementSnapshot.RangedFillerGcdWindowMsSettingKey;
    private const string ShirkOtherTank = "shirk-other-tank";
    private const string HotkeyReprisal = "mit.party.reprisal";
    private const string HotkeyDivineVeil = "mit.party.divine_veil";
    private const string HotkeyRampart = "mit.self.rampart";
    private const string HotkeyArmsLength = "util.anti_kb";
    private const string HotkeyHallowedGround = "mit.self.hallowed_ground";

    public const string MutAutoPullOn = "mut.auto_pull.on";
    public const string MutAutoPullOff = "mut.auto_pull.off";
    public const string MutAutoClemencyOff = "mut.auto_clemency.off";
    public const string MutAutoInvulnOn = "mut.auto_invuln.on";
    public const string MutAutoInvulnOff = "mut.auto_invuln.off";
    public const string MutHoldInterveneMovingOn = "mut.hold_intervene_moving.on";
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

    /// <summary>骑士声明的完整 UI、热键、变更、预设、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.pld")
            .AddToggle(
                AutoPull,
                "ai.pld.auto_pull", // 自动拉怪并维持一仇（迷宫）
                "ai.pld.short.auto_pull", // 自动拉怪
                defaultValue: false,
                sectionKey: "ai.pld.section.pull", // 开怪与拉怪
                descriptionKey: "ai.pld.auto_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                MobilitySettingKeys.ReserveDash,
                "ai.pld.reserve_dash", // 保留一层突进
                "ai.pld.short.reserve_dash", // 保留突进
                defaultValue: false,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.reserve_dash_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                AutoInvuln,
                "ai.pld.auto_invuln", // 自动无敌
                defaultValue: TankMitigationQuery.AutoInvulnDefault,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.auto_invuln_hint")
            .AddToggleSetting(
                HoldInterveneWhileMoving,
                "ai.pld.hold_intervene_moving", // 移动时暂缓调停突进
                defaultValue: true,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.hold_intervene_moving_hint")
            .AddToggleSetting(
                AutoClemency,
                "ai.pld.auto_clemency", // 濒死自动深仁厚泽自救
                defaultValue: false,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.auto_clemency_hint")
            .AddToggleSetting(
                ReserveOath,
                "ai.pld.reserve_oath", // 保留 50 忠义
                defaultValue: false,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.reserve_oath_hint")
            .AddToggle(
                AutoRangedFiller,
                "ai.pld.auto_ranged_filler", // 自动投盾
                "ai.pld.short.auto_ranged_filler", // 投盾
                defaultValue: true,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddIntSetting(
                RangedFillerGcdWindowMs,
                "ai.pld.ranged_filler_gcd_window_ms", // 远程填充排队窗口 (ms)
                defaultValue: MeleeEngagementSnapshot.DefaultRangedQueueCommitMs,
                minimum: 0,
                maximum: 500,
                step: 25,
                sectionKey: "ai.pld.section.combat", // 战斗控制
                descriptionKey: "ai.pld.ranged_filler_gcd_window_ms_hint",
                dependencies: AutoRangedFillerEnabled)
            .AddOverlayHotkey(
                ShirkOtherTank,
                "ai.pld.hotkey.shirk_other_tank", // 退避给另一名坦克
                new HotkeyChord(VirtualKeys.VK_T, Control: true, Alt: true),
                PaladinActions.Shirk.CanonicalId,
                nameof(PaladinCommands.ShirkOtherTank))
            .AddOverlayHotkey(
                HotkeyReprisal,
                "ai.pld.hotkey.reprisal", // 雪仇
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                PaladinActions.Reprisal.CanonicalId)
            .AddOverlayHotkey(
                HotkeyDivineVeil,
                "ai.pld.hotkey.divine_veil", // 圣光幕帘
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                PaladinActions.DivineVeil.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRampart,
                "ai.pld.hotkey.rampart", // 铁壁
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                PaladinActions.Rampart.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.pld.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                PaladinActions.ArmsLength.CanonicalId)
            .AddOverlayHotkey(
                HotkeyHallowedGround,
                "ai.pld.hotkey.hallowed_ground", // 神圣领域
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                PaladinActions.HallowedGround.CanonicalId)
            .AddBoolMutations(
                MutAutoPullOn,
                MutAutoPullOff,
                AutoPull,
                "Enable dungeon trash auto-pull",
                "Disable dungeon trash auto-pull")
            .AddMutation(MutAutoClemencyOff, AutoClemency, SettingValue.FromBool(false), "Disable automatic self-Clemency")
            .AddBoolMutations(
                MutAutoInvulnOn,
                MutAutoInvulnOff,
                AutoInvuln,
                "Allow Hallowed Ground in auto-mitigation",
                "Keep Hallowed Ground manual (disable auto-invulnerability)")
            .AddMutation(MutHoldInterveneMovingOn, HoldInterveneWhileMoving, SettingValue.FromBool(true), "Hold Intervene while moving")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Shield Lob fallback when disengaged",
                "Disable automatic Shield Lob fallback")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOff,
                MutAutoClemencyOff,
                MutHoldInterveneMovingOn,
                MutAutoInvulnOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOn,
                MutAutoInvulnOn)
            .AddChangelog(
                "4.2.1",
                "2026-12-18",
                "ai.pld.changelog.4_2_1.title",
                "ai.pld.changelog.4_2_1.invuln")
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.pld.changelog.4_2_0.title",
                "ai.pld.changelog.4_2_0.dungeon",
                "ai.pld.changelog.4_2_0.safety",
                "ai.pld.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.pld.changelog.4_1_0.title",
                "ai.pld.changelog.4_1_0.ui",
                "ai.pld.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-12-11",
                "ai.pld.changelog.4_0_0.title",
                "ai.pld.changelog.4_0_0.priority",
                "ai.pld.changelog.4_0_0.timeline")
            .Build();
}
