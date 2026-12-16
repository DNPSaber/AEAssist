using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配倒计时开怪开关、热键、更新日志与浮层窗格。</summary>
internal static class PictomancerSettings
{
    public const string AutoPull = PictomancerOpener.AutoPull;
    public const string AutoPaint = "auto-paint";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string Potion = "potion";

    public const string MutAutoPullOn = "mut.countdown_pull.on";
    public const string MutAutoPullOff = "mut.countdown_pull.off";
    public const string MutAutoPaintOn = "mut.auto_paint.on";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyAddle = PictomancerCommands.CommandMitPartyAddle;
    public const string HotkeyTemperaGrassa = PictomancerCommands.CommandMitPartyTemperaGrassa;
    public const string HotkeyTemperaCoat = PictomancerCommands.CommandMitSelfTemperaCoat;
    public const string HotkeySurecast = PictomancerCommands.CommandUtilAntiKb;

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>绘灵法师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.pct", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                AutoPull,
                "ai.pct.countdown_pull", // 倒计时预读彩虹点滴
                "ai.pct.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.pct.section.opener", // 开怪与起手
                descriptionKey: "ai.pct.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoPaint,
                "ai.pct.auto_paint", // 脱战自动补画布
                "ai.pct.short.auto_paint", // 自动画画
                defaultValue: true,
                sectionKey: "ai.pct.section.dungeon", // 副本与日随
                descriptionKey: "ai.pct.auto_paint_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.pct.dungeon_save_burst", // 副本道中保留爆发
                "ai.pct.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.pct.section.dungeon", // 副本与日随
                descriptionKey: "ai.pct.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.pct.potion", // 双数分钟爆发使用智力药
                "ai.pct.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.pct.section.combat", // 战斗与爆发
                descriptionKey: "ai.pct.potion_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.pct.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                PictomancerActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTemperaGrassa,
                "ai.pct.hotkey.tempera_grassa", // 油性坦培拉涂层
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                PictomancerActions.TemperaGrassa.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTemperaCoat,
                "ai.pct.hotkey.tempera_coat", // 坦培拉涂层
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                PictomancerActions.TemperaCoat.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.pct.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                PictomancerActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutAutoPullOn,
                MutAutoPullOff,
                AutoPull,
                "Enable countdown Rainbow Drip precast",
                "Disable countdown Rainbow Drip precast")
            .AddMutation(MutAutoPaintOn, AutoPaint, SettingValue.FromBool(true), "Enable out-of-combat automatic motif painting")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst, muses, and motifs on dying dungeon trash",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst intelligence potion")
            .AddPreset(
                PresetHighEnd,
                MutAutoPullOn,
                MutAutoPaintOn,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutAutoPullOff,
                MutAutoPaintOn,
                MutDungeonSaveBurstOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.pct.changelog.4_2_0.title",
                "ai.pct.changelog.4_2_0.motion",
                "ai.pct.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.pct.changelog.4_1_0.title",
                "ai.pct.changelog.4_1_0.ui",
                "ai.pct.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.pct.changelog.4_0_0.title",
                "ai.pct.changelog.4_0_0.priority",
                "ai.pct.changelog.4_0_0.timeline")
            .Build();
}
