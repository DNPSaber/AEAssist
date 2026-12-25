using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Astrologian;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、热键、更新日志与浮层窗格。</summary>
internal static class AstrologianSettings
{
    public const string Heal = "heal";

    public const string DivinationStar = "divination_star";
    public const string HotkeyDetonateStar = "ast.detonate_star";
    public const string HotkeyCollectiveUnconscious = "mit.party.collective_unconscious";
    public const string HotkeyNeutralSect = "mit.party.neutral_sect";
    public const string HotkeyExaltation = "mit.ally.exaltation";
    public const string HotkeySurecast = "util.anti_kb";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutDivinationStarOn = "mut.divination_star.on";
    public const string MutDivinationStarOff = "mut.divination_star.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>占星术士声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.ast", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                Heal,
                "ai.ast.heal", // 自动治疗
                "ai.ast.short.heal", // 自动治疗
                defaultValue: true,
                sectionKey: "ai.ast.section.healing", // 治疗
                descriptionKey: "ai.ast.heal_hint",
                includeInOverlay: true,
                defaultHidden: false)
            .AddToggleSetting(
                DivinationStar,
                "ai.ast.divination_star", // 占卜地星
                defaultValue: false,
                sectionKey: "ai.ast.section.healing", // 治疗
                descriptionKey: "ai.ast.divination_star_hint")
            .AddOverlayHotkey(
                HotkeyCollectiveUnconscious,
                "ai.ast.hotkey.collective_unconscious", // 命运之轮
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                AstrologianActions.CollectiveUnconscious.CanonicalId)
            .AddOverlayHotkey(
                HotkeyNeutralSect,
                "ai.ast.hotkey.neutral_sect", // 中间学派
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                AstrologianActions.NeutralSect.CanonicalId)
            .AddOverlayHotkey(
                HotkeyExaltation,
                "ai.ast.hotkey.exaltation", // 擢升
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                AstrologianActions.Exaltation.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.ast.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                AstrologianActions.Surecast.CanonicalId)
            .AddHotkey(
                HotkeyDetonateStar,
                "ai.ast.hotkey.detonate_star", // 引爆地星
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                new Binding(BindingKind.Command, HotkeyDetonateStar),
                iconActionId: AstrologianActions.StellarDetonation.CanonicalId,
                combatOnly: false, // 倒计时预放后也允许主动引爆；命令自身校验两阶段状态。
                includeInOverlay: true)
            .AddMutation(MutHealOn, Heal, SettingValue.FromBool(true), "Enable automatic healing")
            .AddMutation(MutHealOff, Heal, SettingValue.FromBool(false), "Disable automatic healing for timeline-driven high-end duties")
            .AddBoolMutations(
                MutDivinationStarOn,
                MutDivinationStarOff,
                DivinationStar,
                "Align Earthly Star with Divination",
                "Use Earthly Star flexibly for damage and healing")
            .AddPreset(
                PresetHighEnd,
                MutHealOff,
                MutDivinationStarOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutDivinationStarOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.ast.changelog.4_2_0.title",
                "ai.ast.changelog.4_2_0.dungeon",
                "ai.ast.changelog.4_2_0.safety",
                "ai.ast.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.ast.changelog.4_1_0.title",
                "ai.ast.changelog.4_1_0.ui",
                "ai.ast.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-12-11",
                "ai.ast.changelog.4_0_0.title",
                "ai.ast.changelog.4_0_0.priority",
                "ai.ast.changelog.4_0_0.timeline")
            .Build();
}
