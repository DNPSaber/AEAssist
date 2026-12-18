using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonActions;

namespace AEAssist.ACR.DragoonAI;

/// <summary>龙骑士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪/爆发开关、热键、更新日志与浮层窗格。</summary>
internal static class DragoonSettings
{
    public const string CountdownPull = "countdown-pull";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string HoldJumpWhileMoving = "hold-jump-moving";
    public const string StardiverStrictSingleWeave = "stardiver-strict-single-weave";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    private const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    private const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    private const string MutHoldJumpMovingOn = "mut.hold_jump_moving.on";
    private const string MutPotionOff = "mut.potion.off";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>龙骑士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.drg")
            .AddToggle(
                CountdownPull,
                "ai.drg.countdown_pull", // 倒计时末段开怪
                "ai.drg.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.drg.section.opener", // 开怪与起手
                descriptionKey: "ai.drg.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.drg.potion", // 双数分钟爆发使用力量药
                "ai.drg.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.drg.section.combat", // 战斗与爆发
                descriptionKey: "ai.drg.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.drg.dungeon_save_burst", // 副本道中保留爆发
                "ai.drg.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.drg.section.dungeon", // 副本与日随
                descriptionKey: "ai.drg.dungeon_save_burst_hint",
                includeInOverlay: true)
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
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutHoldJumpMovingOn, HoldJumpWhileMoving, SettingValue.FromBool(true), "Hold gap-closing and high-lock jumps while moving")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddPreset(
                PresetHighEnd,
                MutDungeonSaveBurstOff,
                MutHoldJumpMovingOn)
            .AddPreset(
                PresetDungeon,
                MutDungeonSaveBurstOn,
                MutHoldJumpMovingOn,
                MutPotionOff)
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
