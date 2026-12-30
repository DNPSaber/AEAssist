using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.RedMage;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配倒计时开怪开关、更新日志与浮层窗格。</summary>
internal static class RedMageSettings
{
    public const string CustomOpener = "custom-opener";
    public const string Corps = "auto-corps";
    public const string Displace = "auto-displacement";
    public const string ReserveCorps = "reserve-corps";
    public const string ReserveDisplace = "reserve-displacement";
    public const string HoldDisplacementWhileMoving = "hold-displacement-moving";
    public const string HoldComboOutOfRange = "hold-combo-out-of-range";
    public const string AutoReprise = "auto-reprise";
    public const string Heal = "heal";
    public const string HealThreshold = "heal-threshold";
    public const double DefaultHealThreshold = 40d;
    public const string AutoRaise = "auto-raise";
    public const string RaiseDelaySec = "raise-delay-sec";
    public const double DefaultRaiseDelaySec = 2d;
    public const double MaxRaiseDelaySec = 10d;
    public const string RaiseSkipMeleeCombo = "raise-skip-melee-combo";

    public const string MutCustomOpenerOn = "mut.custom_opener.on";
    public const string MutCustomOpenerOff = "mut.custom_opener.off";
    public const string MutHoldDisplacementMovingOn = "mut.hold_displacement_moving.on";
    public const string MutHoldDisplacementMovingOff = "mut.hold_displacement_moving.off";
    public const string MutHealOff = "mut.heal.off";
    public const string MutAutoRaiseOn = "mut.auto_raise.on";
    public const string MutAutoRaiseOff = "mut.auto_raise.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";
    public const string HotkeyAddle = "mit.party.addle";
    public const string HotkeyMagickBarrier = "mit.party.magick_barrier";
    public const string HotkeySurecast = "util.anti_kb";

    /// <summary>赤魔法师声明的完整 UI、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.rdm", controlsPerRow: 4)
            .AddToggleSetting(CustomOpener, "ai.rdm.custom_opener", defaultValue: true,
                sectionKey: "ai.rdm.section.opener", descriptionKey: "ai.rdm.custom_opener_hint")
            .AddToggle(Corps, "ai.rdm.corps", "ai.rdm.short.corps", defaultValue: true,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.corps_hint", includeInOverlay: true)
            .AddToggle(Displace, "ai.rdm.displace", "ai.rdm.short.displace", defaultValue: false,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.displace_hint", includeInOverlay: true)
            // 短兵相接与移转分别保留一层，交剑与移转共用充能。
            .AddToggleSetting(ReserveCorps, "ai.rdm.reserve_corps", defaultValue: false,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.reserve_corps_hint")
            .AddToggleSetting(ReserveDisplace, "ai.rdm.reserve_displace", defaultValue: false,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.reserve_displace_hint")
            .AddToggleSetting(
                HoldDisplacementWhileMoving,
                "ai.rdm.hold_displacement_moving", // 移动时禁用突进与后跳
                defaultValue: true,
                sectionKey: "ai.rdm.section.actions",
                descriptionKey: "ai.rdm.hold_displacement_moving_hint")
            // 连击超距等待：附魔连击下一步够不到时暂停其他 GCD，等待进入射程继续连击。
            .AddToggleSetting(
                HoldComboOutOfRange,
                "ai.rdm.hold_combo_out_of_range", // 魔三连打不到时等待
                defaultValue: false,
                sectionKey: "ai.rdm.section.actions", // 自动释放
                descriptionKey: "ai.rdm.hold_combo_out_of_range_hint")
            // 自动魔续斩：移动无法读条或战斗收尾时用魔续斩兜底，关闭后保留魔元给近战连击。
            .AddToggleSetting(
                AutoReprise,
                "ai.rdm.auto_reprise", // 自动魔续斩
                defaultValue: true,
                sectionKey: "ai.rdm.section.actions", // 自动释放
                descriptionKey: "ai.rdm.auto_reprise_hint")
            // 治疗：战斗中低于阈值时自动赤治疗（未选友方目标时最优先自己，默认关闭）。
            .AddToggle(Heal, "ai.rdm.heal", "ai.rdm.short.heal", defaultValue: false,
                sectionKey: "ai.rdm.section.healing", descriptionKey: "ai.rdm.heal_hint", includeInOverlay: true)
            .AddSliderSetting(HealThreshold, "ai.rdm.heal_threshold", DefaultHealThreshold,
                minimum: 1, maximum: 100, step: 1,
                sectionKey: "ai.rdm.section.healing", descriptionKey: "ai.rdm.heal_threshold_hint")
            // 复活：独立控制赤复活开关、倒地延迟与魔三连连击保护。
            .AddToggle(
                AutoRaise,
                "ai.rdm.auto_raise", // 自动赤复活
                "ai.rdm.short.auto_raise", // 赤复活
                defaultValue: true,
                sectionKey: "ai.rdm.section.raise", // 复活
                descriptionKey: "ai.rdm.auto_raise_hint",
                includeInOverlay: true)
            .AddSliderSetting(
                RaiseDelaySec,
                "ai.rdm.raise_delay_sec", // 赤复活延迟（秒）
                DefaultRaiseDelaySec,
                minimum: 0,
                maximum: MaxRaiseDelaySec,
                step: 0.5,
                sectionKey: "ai.rdm.section.raise", // 复活
                descriptionKey: "ai.rdm.raise_delay_sec_hint")
            .AddToggleSetting(
                RaiseSkipMeleeCombo,
                "ai.rdm.raise_skip_melee_combo", // 魔三连期间不拉人
                defaultValue: true,
                sectionKey: "ai.rdm.section.raise", // 复活
                descriptionKey: "ai.rdm.raise_skip_melee_combo_hint")
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.rdm.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                RedMageActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyMagickBarrier,
                "ai.rdm.hotkey.magick_barrier", // 魔障
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                RedMageActions.MagickBarrier.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.rdm.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                RedMageActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutCustomOpenerOn,
                MutCustomOpenerOff,
                CustomOpener,
                "Use custom Lv100 Acceleration precast opener",
                "Use standard Veraero III countdown precast")
            .AddBoolMutations(
                MutHoldDisplacementMovingOn,
                MutHoldDisplacementMovingOff,
                HoldDisplacementWhileMoving,
                "Hold Corps-a-corps and Displacement while moving",
                "Allow Corps-a-corps and Displacement while moving")
            .AddMutation(MutHealOff, Heal, SettingValue.FromBool(false), "Keep Auto Vercure disabled by default")
            .AddBoolMutations(
                MutAutoRaiseOn,
                MutAutoRaiseOff,
                AutoRaise,
                "Enable automatic Verraise",
                "Disable automatic Verraise")
            .AddPreset(
                PresetHighEnd,
                MutCustomOpenerOn,
                MutHoldDisplacementMovingOn,
                MutHealOff)
            .AddPreset(
                PresetDungeon,
                MutCustomOpenerOff,
                MutHoldDisplacementMovingOn,
                MutHealOff)
            .AddChangelog(
                "7.58.3",
                "2026-12-30",
                "ai.rdm.changelog.7_58_3.title",
                "ai.rdm.changelog.7_58_3.vercure",
                "ai.rdm.changelog.7_58_3.verraise")
            .AddChangelog(
                "7.58.2",
                "2026-12-15",
                "ai.rdm.changelog.7_58_2.title",
                "ai.rdm.changelog.7_58_2.movement",
                "ai.rdm.changelog.7_58_2.pitfalls",
                "ai.rdm.changelog.7_58_2.presets")
            .AddChangelog(
                "7.58.1",
                "2026-12-14",
                "ai.rdm.changelog.7_58_1.title",
                "ai.rdm.changelog.7_58_1.heal")
            .AddChangelog(
                "7.58.0",
                "2026-12-11",
                "ai.rdm.changelog.7_58_0.title",
                "ai.rdm.changelog.7_58_0.rotation",
                "ai.rdm.changelog.7_58_0.timeline")
            .Build();
}
