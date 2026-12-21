using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.RedMage;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配倒计时开怪开关、更新日志与浮层窗格。</summary>
internal static class RedMageSettings
{
    public const string AutoPull = RedMageOpener.AutoPull;
    public const string CustomOpener = "custom-opener";
    public const string Corps = "auto-corps";
    public const string Engage = "auto-engagement";
    public const string Displace = "auto-displacement";
    public const string ReserveCorps = "reserve-corps";
    public const string ReserveDisplace = "reserve-displacement";
    public const string HoldDisplacementWhileMoving = "hold-displacement-moving";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string Potion = "potion";
    public const string Heal = "heal";
    public const string HealThreshold = "heal-threshold";
    public const double DefaultHealThreshold = 40d;

    public const string MutAutoPullOn = "mut.countdown_pull.on";
    public const string MutAutoPullOff = "mut.countdown_pull.off";
    public const string MutCustomOpenerOn = "mut.custom_opener.on";
    public const string MutCustomOpenerOff = "mut.custom_opener.off";
    public const string MutHoldDisplacementMovingOn = "mut.hold_displacement_moving.on";
    public const string MutHoldDisplacementMovingOff = "mut.hold_displacement_moving.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutHealOff = "mut.heal.off";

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
            .AddToggle(
                AutoPull,
                "ai.rdm.countdown_pull", // 倒计时预读赤暴风/赤疾风
                "ai.rdm.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.rdm.section.opener", // 开怪与起手
                descriptionKey: "ai.rdm.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(CustomOpener, "ai.rdm.custom_opener", "ai.rdm.short.custom_opener", defaultValue: true,
                sectionKey: "ai.rdm.section.opener", descriptionKey: "ai.rdm.custom_opener_hint", includeInOverlay: true)
            .AddToggle(Corps, "ai.rdm.corps", "ai.rdm.short.corps", defaultValue: true,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.corps_hint", includeInOverlay: true)
            .AddToggle(Engage, "ai.rdm.engage", "ai.rdm.short.engage", defaultValue: true,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.engage_hint", includeInOverlay: true)
            .AddToggle(Displace, "ai.rdm.displace", "ai.rdm.short.displace", defaultValue: false,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.displace_hint", includeInOverlay: true)
            // 短兵相接与移转分别保留一层，交剑与移转共用充能。
            .AddToggle(ReserveCorps, "ai.rdm.reserve_corps", "ai.rdm.short.reserve_corps", defaultValue: false,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.reserve_corps_hint", includeInOverlay: true)
            .AddToggle(ReserveDisplace, "ai.rdm.reserve_displace", "ai.rdm.short.reserve_displace", defaultValue: false,
                sectionKey: "ai.rdm.section.actions", descriptionKey: "ai.rdm.reserve_displace_hint", includeInOverlay: true)
            .AddToggleSetting(
                HoldDisplacementWhileMoving,
                "ai.rdm.hold_displacement_moving", // 移动时禁用突进与后跳
                defaultValue: true,
                sectionKey: "ai.rdm.section.actions",
                descriptionKey: "ai.rdm.hold_displacement_moving_hint")
            .AddToggle(
                DungeonSaveBurst,
                "ai.rdm.dungeon_save_burst", // 副本道中保留爆发
                "ai.rdm.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.rdm.section.dungeon", // 副本与日随
                descriptionKey: "ai.rdm.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.rdm.potion", // 双数分钟爆发使用智力药
                "ai.rdm.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.rdm.section.actions",
                descriptionKey: "ai.rdm.potion_hint",
                includeInOverlay: true)
            // 治疗：战斗中自身或可达队友血量低于阈值时自动赤治疗（默认关闭，按需开启）。
            .AddToggle(Heal, "ai.rdm.heal", "ai.rdm.short.heal", defaultValue: false,
                sectionKey: "ai.rdm.section.healing", descriptionKey: "ai.rdm.heal_hint", includeInOverlay: true)
            .AddSliderSetting(HealThreshold, "ai.rdm.heal_threshold", DefaultHealThreshold,
                minimum: 1, maximum: 100, step: 1,
                sectionKey: "ai.rdm.section.healing", descriptionKey: "ai.rdm.heal_threshold_hint")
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
                MutAutoPullOn,
                MutAutoPullOff,
                AutoPull,
                "Enable countdown pull opener",
                "Disable countdown pull opener")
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
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst and procs on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst intelligence potion")
            .AddMutation(MutHealOff, Heal, SettingValue.FromBool(false), "Keep Auto Vercure disabled by default")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOn,
                MutCustomOpenerOn,
                MutHoldDisplacementMovingOn,
                MutDungeonSaveBurstOff,
                MutHealOff)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOff,
                MutCustomOpenerOff,
                MutHoldDisplacementMovingOn,
                MutDungeonSaveBurstOn,
                MutPotionOff,
                MutHealOff)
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
