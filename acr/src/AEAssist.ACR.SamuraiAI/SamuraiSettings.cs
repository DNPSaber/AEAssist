using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>武士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键、更新日志与窗格。</summary>
internal static class SamuraiSettings
{
    public const string HoldGyotenWhileMoving = "hold-gyoten-moving";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string AutoDamageDash = MobilitySettingKeys.AutoDamageDash;
    public const string AutoThirdEyeForKenki = "auto-third-eye-kenki";
    public const string TrashHiganbanaHpMultiple = "trash-higanbana-hp-multiple";

    // B15b 独立实验开关（默认关闭；每项独立，失败可单独关闭）。
    public const string ExperimentKaeshiReserve = "experiment-kaeshi-reserve";
    public const string ExperimentMeditate = "experiment-meditate";
    public const string ExperimentYaten = "experiment-yaten";

    public const int DefaultTrashHiganbanaHpMultiple = 5;
    public const int MinTrashHiganbanaHpMultiple = 2;
    public const int MaxTrashHiganbanaHpMultiple = 20;

    public const string HotkeyFeint = SamuraiCommands.CommandFeint;
    public const string HotkeyTengentsu = SamuraiCommands.CommandTengentsu;
    public const string HotkeyTrueNorth = SamuraiCommands.CommandTrueNorth;
    public const string HotkeyArmsLength = SamuraiCommands.CommandAntiKb;

    public const string MutHoldGyotenMovingOn = "mut.hold_gyoten_moving.on";
    private const string MutAutoRangedFillerOn = "mut.auto_ranged_filler.on";
    private const string MutAutoRangedFillerOff = "mut.auto_ranged_filler.off";
    private const string MutAutoDamageDashOn = "mut.auto_damage_dash.on";
    private const string MutAutoDamageDashOff = "mut.auto_damage_dash.off";
    private const string MutAutoThirdEyeForKenkiOn = "mut.auto_third_eye_kenki.on";
    private const string MutAutoThirdEyeForKenkiOff = "mut.auto_third_eye_kenki.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>武士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.sam")
            .AddIntSetting(
                TrashHiganbanaHpMultiple,
                "ai.sam.trash_higanbana_hp_multiple", // 小怪彼岸花厚血阈值（×玩家生命）
                defaultValue: DefaultTrashHiganbanaHpMultiple,
                minimum: MinTrashHiganbanaHpMultiple,
                maximum: MaxTrashHiganbanaHpMultiple,
                step: 1,
                sectionKey: "ai.sam.section.dungeon", // 副本与日随
                descriptionKey: "ai.sam.trash_higanbana_hp_multiple_hint")
            .AddToggle(
                AutoRangedFiller,
                "ai.sam.auto_ranged_filler", // 自动普通燕飞
                "ai.sam.short.auto_ranged_filler", // 普通燕飞
                defaultValue: true,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggle(
                AutoDamageDash,
                "ai.sam.auto_damage_dash", // 自动必杀剑·晓天
                "ai.sam.short.auto_damage_dash", // 晓天
                defaultValue: true,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.auto_damage_dash_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggle(
                AutoThirdEyeForKenki,
                "ai.sam.auto_third_eye_kenki", // 自动心眼 / 天眼通赚剑气
                "ai.sam.short.auto_third_eye_kenki", // 天眼剑气
                defaultValue: true,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.auto_third_eye_kenki_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggleSetting(
                HoldGyotenWhileMoving,
                "ai.sam.hold_gyoten_moving", // 移动时暂缓必杀剑·晓天突进
                defaultValue: true,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.hold_gyoten_moving_hint")
            .AddToggleSetting(
                ExperimentKaeshiReserve,
                "ai.sam.experiment_kaeshi_reserve", // 实验：脱离前预留回返
                defaultValue: false,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.experiment_kaeshi_reserve_hint")
            .AddToggleSetting(
                ExperimentMeditate,
                "ai.sam.experiment_meditate", // 实验：无目标窗口自动默想
                defaultValue: false,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.experiment_meditate_hint")
            .AddToggleSetting(
                ExperimentYaten,
                "ai.sam.experiment_yaten", // 实验：5y 内安全自动夜天
                defaultValue: false,
                sectionKey: "ai.sam.section.combat", // 战斗控制
                descriptionKey: "ai.sam.experiment_yaten_hint")
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.sam.hotkey.feint", // 牵制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTengentsu,
                "ai.sam.hotkey.tengentsu", // 心眼 / 天眼通
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                ThirdEye.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.sam.hotkey.true_north", // 真北
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.sam.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddMutation(MutHoldGyotenMovingOn, HoldGyotenWhileMoving, SettingValue.FromBool(true), "Hold Gyoten while moving")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic unenhanced Enpi fallback when disengaged",
                "Disable automatic unenhanced Enpi fallback")
            .AddBoolMutations(
                MutAutoDamageDashOn,
                MutAutoDamageDashOff,
                AutoDamageDash,
                "Enable automatic Hissatsu: Gyoten gap-closer",
                "Disable automatic Hissatsu: Gyoten gap-closer")
            .AddBoolMutations(
                MutAutoThirdEyeForKenkiOn,
                MutAutoThirdEyeForKenkiOff,
                AutoThirdEyeForKenki,
                "Enable automatic Third Eye / Tengentsu before guaranteed AoE hits for +10 Kenki",
                "Disable automatic Third Eye / Tengentsu for Kenki")
            .AddPreset(
                PresetHighEnd,
                MutHoldGyotenMovingOn)
            .AddPreset(
                PresetDungeon,
                MutHoldGyotenMovingOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.sam.changelog.4_2_0.title",
                "ai.sam.changelog.4_2_0.safety",
                "ai.sam.changelog.4_2_0.dungeon",
                "ai.sam.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.sam.changelog.4_1_0.title",
                "ai.sam.changelog.4_1_0.rotation",
                "ai.sam.changelog.4_1_0.timeline")
            .Build();
}
