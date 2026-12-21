using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Ninja;

namespace AEAssist.ACR.NinjaAI;

/// <summary>忍者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配浮窗开关、热键、设置、更新日志与窗格。</summary>
internal static class NinjaSettings
{
    public const string CountdownPull = "countdown-pull";
    public const string AutoHide = "auto-hide";
    public const string Potion = "potion";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string HotkeyFeint = "mit.party.feint";
    public const string HotkeyShadeShift = "mit.self.shade_shift";
    public const string HotkeyTrueNorth = "util.true_north";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string MutCountdownPullOn = "mut.countdown_pull.on";
    public const string MutAutoHideOn = "mut.auto_hide.on";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutPotionOff = "mut.potion.off";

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
                CountdownPull,
                "ai.nin.countdown_pull", // 倒计时预备水遁开怪
                "ai.nin.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.nin.section.pull", // 开怪设置
                descriptionKey: "ai.nin.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoHide,
                "ai.nin.auto_hide", // 脱战自动隐遁刷忍术
                "ai.nin.short.auto_hide", // 自动隐遁
                defaultValue: true,
                sectionKey: "ai.nin.section.pull", // 开怪设置
                descriptionKey: "ai.nin.auto_hide_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.nin.potion", // 双数分钟爆发使用巧力药
                "ai.nin.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.nin.section.combat", // 战斗控制
                descriptionKey: "ai.nin.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.nin.dungeon_save_burst", // 副本道中保留爆发
                "ai.nin.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.nin.section.dungeon", // 副本与日随
                descriptionKey: "ai.nin.dungeon_save_burst_hint",
                includeInOverlay: true)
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
            .AddMutation(MutCountdownPullOn, CountdownPull, SettingValue.FromBool(true), "Enable pre-pull Suiton countdown opener")
            .AddMutation(MutAutoHideOn, AutoHide, SettingValue.FromBool(true), "Enable out-of-combat Hide mudra refresh")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst dexterity potion")
            .AddPreset(
                PresetHighEnd,
                MutCountdownPullOn,
                MutAutoHideOn,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutAutoHideOn,
                MutDungeonSaveBurstOn,
                MutPotionOff)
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
