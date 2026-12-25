using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonActions;

namespace AEAssist.ACR.DragoonAI;

/// <summary>龙骑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪/爆发开关、热键、更新日志与浮层窗格。</summary>
internal static class DragoonSettings
{
    public const string HoldJumpWhileMoving = "hold-jump-moving";
    public const string StardiverStrictSingleWeave = "stardiver-strict-single-weave";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string AutoDamageDash = MobilitySettingKeys.AutoDamageDash;

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    private const string MutHoldJumpMovingOn = "mut.hold_jump_moving.on";
    private const string MutAutoRangedFillerOn = "mut.auto_ranged_filler.on";
    private const string MutAutoRangedFillerOff = "mut.auto_ranged_filler.off";
    private const string MutAutoDamageDashOn = "mut.auto_damage_dash.on";
    private const string MutAutoDamageDashOff = "mut.auto_damage_dash.off";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>龙骑士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.drg")
            .AddToggle(
                AutoRangedFiller,
                "ai.drg.auto_ranged_filler", // 自动贯穿尖
                "ai.drg.short.auto_ranged_filler", // 贯穿尖
                defaultValue: true,
                sectionKey: "ai.drg.section.combat", // 战斗与爆发
                descriptionKey: "ai.drg.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggle(
                AutoDamageDash,
                "ai.drg.auto_damage_dash", // 自动突进跳跃
                "ai.drg.short.auto_damage_dash", // 突进
                defaultValue: true,
                sectionKey: "ai.drg.section.combat", // 战斗与爆发
                descriptionKey: "ai.drg.auto_damage_dash_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggleSetting(
                HoldJumpWhileMoving,
                "ai.drg.hold_jump_moving", // 移动时暂缓跳跃位移
                defaultValue: true,
                sectionKey: "ai.drg.section.combat", // 战斗与爆发
                descriptionKey: "ai.drg.hold_jump_moving_hint")
            .AddToggleSetting(
                StardiverStrictSingleWeave,
                "ai.drg.stardiver_strict_single_weave", // 坠星冲严格单插
                defaultValue: false,
                sectionKey: "ai.drg.section.combat", // 战斗与爆发
                descriptionKey: "ai.drg.stardiver_strict_single_weave_hint")
            .AddOverlayHotkey(
                DragoonCommands.CommandMitPartyFeint,
                "ai.drg.hotkey.feint", // 牵制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                Feint.CanonicalId)
            .AddOverlayHotkey(
                DragoonCommands.CommandUtilTrueNorth,
                "ai.drg.hotkey.true_north", // 真北
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                DragoonCommands.CommandUtilAntiKb,
                "ai.drg.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddMutation(MutHoldJumpMovingOn, HoldJumpWhileMoving, SettingValue.FromBool(true), "Hold gap-closing and high-lock jumps while moving")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Piercing Talon fallback when disengaged",
                "Disable automatic Piercing Talon fallback")
            .AddBoolMutations(
                MutAutoDamageDashOn,
                MutAutoDamageDashOff,
                AutoDamageDash,
                "Enable automatic Dragonfire Dive and Stardiver gap-closers",
                "Disable automatic damaging gap-closing jumps")
            .AddPreset(
                PresetHighEnd,
                MutHoldJumpMovingOn)
            .AddPreset(
                PresetDungeon,
                MutHoldJumpMovingOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.drg.changelog.4_2_0.title",
                "ai.drg.changelog.4_2_0.rotation",
                "ai.drg.changelog.4_2_0.safety",
                "ai.drg.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.drg.changelog.4_1_0.title",
                "ai.drg.changelog.4_1_0.ui",
                "ai.drg.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.drg.changelog.4_0_0.title",
                "ai.drg.changelog.4_0_0.priority",
                "ai.drg.changelog.4_0_0.timeline")
            .Build();
}
