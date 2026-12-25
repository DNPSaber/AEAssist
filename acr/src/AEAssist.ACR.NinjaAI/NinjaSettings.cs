using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Ninja;

namespace AEAssist.ACR.NinjaAI;

/// <summary>忍者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键、设置、更新日志与窗格。</summary>
internal static class NinjaSettings
{
    public const string AutoHide = "auto-hide";
    public const string AutoRangedFiller = MobilitySettingKeys.AutoRangedFiller;
    public const string AutoDamageDash = MobilitySettingKeys.AutoDamageDash;

    public const string HotkeyFeint = "mit.party.feint";
    public const string HotkeyShadeShift = "mit.self.shade_shift";
    public const string HotkeyTrueNorth = "util.true_north";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string MutAutoHideOn = "mut.auto_hide.on";
    private const string MutAutoRangedFillerOn = "mut.auto_ranged_filler.on";
    private const string MutAutoRangedFillerOff = "mut.auto_ranged_filler.off";
    private const string MutAutoDamageDashOn = "mut.auto_damage_dash.on";
    private const string MutAutoDamageDashOff = "mut.auto_damage_dash.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>忍者声明的完整 UI、热键、变更、预设、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.nin")
            .AddToggle(
                AutoRangedFiller,
                "ai.nin.auto_ranged_filler", // 自动飞刀
                "ai.nin.short.auto_ranged_filler", // 飞刀
                defaultValue: true,
                sectionKey: "ai.nin.section.combat", // 战斗控制
                descriptionKey: "ai.nin.auto_ranged_filler_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggle(
                AutoDamageDash,
                "ai.nin.auto_damage_dash", // 自动月影雷兽爪突进
                "ai.nin.short.auto_damage_dash", // 雷兽爪
                defaultValue: true,
                sectionKey: "ai.nin.section.combat", // 战斗控制
                descriptionKey: "ai.nin.auto_damage_dash_hint",
                includeInOverlay: true,
                defaultHidden: true)
            .AddToggleSetting(
                AutoHide,
                "ai.nin.auto_hide", // 自动隐遁
                defaultValue: true,
                sectionKey: "ai.nin.section.pull", // 开怪设置
                descriptionKey: "ai.nin.auto_hide_hint")
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.nin.hotkey.feint", // 牵制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                NinjaActions.Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyShadeShift,
                "ai.nin.hotkey.shade_shift", // 残影
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                NinjaActions.ShadeShift.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.nin.hotkey.true_north", // 真北
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                NinjaActions.TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.nin.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                NinjaActions.ArmsLength.CanonicalId)
            .AddMutation(MutAutoHideOn, AutoHide, SettingValue.FromBool(true), "Enable out-of-combat Hide mudra refresh")
            .AddBoolMutations(
                MutAutoRangedFillerOn,
                MutAutoRangedFillerOff,
                AutoRangedFiller,
                "Enable automatic Throwing Dagger fallback when disengaged",
                "Disable automatic Throwing Dagger fallback")
            .AddBoolMutations(
                MutAutoDamageDashOn,
                MutAutoDamageDashOff,
                AutoDamageDash,
                "Enable automatic Forked Raiju gap-closer",
                "Disable automatic Forked Raiju gap-closer")
            .AddPreset(
                PresetHighEnd,
                MutAutoHideOn)
            .AddPreset(
                PresetDungeon,
                MutAutoHideOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.nin.changelog.4_2_0.title",
                "ai.nin.changelog.4_2_0.dungeon",
                "ai.nin.changelog.4_2_0.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.nin.changelog.4_1_0.title",
                "ai.nin.changelog.4_1_0.ui",
                "ai.nin.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.nin.changelog.4_0_0.title",
                "ai.nin.changelog.4_0_0.priority",
                "ai.nin.changelog.4_0_0.timeline")
            .Build();
}
