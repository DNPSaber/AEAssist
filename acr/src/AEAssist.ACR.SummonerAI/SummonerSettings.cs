using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Summoner;

namespace AEAssist.ACR.SummonerAI;

/// <summary>召唤师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配倒计时开怪开关、防御热键、更新日志与浮层窗格。</summary>
internal static class SummonerSettings
{
    public const string AutoPull = SummonerOpener.AutoPull;
    public const string AutoCarbuncle = "auto-carbuncle";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string AutoCrimsonCyclone = "auto-crimson-cyclone";
    public const string CrimsonCycloneMeleeOnly = "crimson-cyclone-melee-only";
    public const string HoldCrimsonCycloneWhileMoving = "hold-crimson-cyclone-moving";
    public const string Potion = "potion";
    public const string HotkeyAddle = "mit.party.addle";
    public const string HotkeyRadiantAegis = "mit.self.radiant_aegis";
    public const string HotkeySurecast = "util.anti_kb";

    public const string MutCountdownPullOn = "mut.countdown_pull.on";
    public const string MutCountdownPullOff = "mut.countdown_pull.off";
    public const string MutAutoCarbuncleOn = "mut.auto_carbuncle.on";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutAutoCrimsonCycloneOn = "mut.auto_crimson_cyclone.on";
    public const string MutCrimsonCycloneMeleeOnlyOff = "mut.crimson_cyclone_melee_only.off";
    public const string MutHoldCrimsonCycloneMovingOn = "mut.hold_crimson_cyclone_moving.on";
    public const string MutHoldCrimsonCycloneMovingOff = "mut.hold_crimson_cyclone_moving.off";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>召唤师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.smn", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                AutoPull,
                "ai.smn.countdown_pull", // 倒计时预读毁荡
                "ai.smn.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.smn.section.opener", // 开怪与起手
                descriptionKey: "ai.smn.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoCarbuncle,
                "ai.smn.auto_carbuncle", // 脱战自动召唤宝石兽
                "ai.smn.short.auto_carbuncle", // 自动宝石兽
                defaultValue: true,
                sectionKey: "ai.smn.section.dungeon", // 副本与日随
                descriptionKey: "ai.smn.auto_carbuncle_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.smn.dungeon_save_burst", // 副本道中保留爆发
                "ai.smn.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.smn.section.dungeon", // 副本与日随
                descriptionKey: "ai.smn.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoCrimsonCyclone,
                "ai.smn.auto_crimson_cyclone", // 自动深红旋风突进
                "ai.smn.short.auto_crimson_cyclone", // 深红旋风
                defaultValue: true,
                sectionKey: "ai.smn.section.combat", // 战斗与蛮神
                descriptionKey: "ai.smn.auto_crimson_cyclone_hint",
                includeInOverlay: true)
            .AddToggle(
                CrimsonCycloneMeleeOnly,
                "ai.smn.crimson_cyclone_melee_only", // 深红旋风仅近战距离释放
                "ai.smn.short.crimson_cyclone_melee_only", // 近战旋风
                defaultValue: false,
                sectionKey: "ai.smn.section.combat", // 战斗与蛮神
                descriptionKey: "ai.smn.crimson_cyclone_melee_only_hint",
                includeInOverlay: true)
            .AddToggleSetting(
                HoldCrimsonCycloneWhileMoving,
                "ai.smn.hold_crimson_cyclone_moving", // 移动时暂停深红旋风突进
                defaultValue: true,
                sectionKey: "ai.smn.section.combat", // 战斗与蛮神
                descriptionKey: "ai.smn.hold_crimson_cyclone_moving_hint")
            .AddToggle(
                Potion,
                "ai.smn.potion", // 双数分钟爆发使用智力药
                "ai.smn.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.smn.section.combat", // 战斗与蛮神
                descriptionKey: "ai.smn.potion_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.smn.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                SummonerActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRadiantAegis,
                "ai.smn.hotkey.radiant_aegis", // 守护之光
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                SummonerActions.RadiantAegis.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.smn.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                SummonerActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutCountdownPullOn,
                MutCountdownPullOff,
                AutoPull,
                "Enable countdown precast Ruin opener",
                "Disable countdown precast Ruin opener")
            .AddMutation(MutAutoCarbuncleOn, AutoCarbuncle, SettingValue.FromBool(true), "Enable out-of-combat auto Carbuncle summon")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon trash and dying dungeon bosses",
                "Spend burst normally without dungeon hold")
            .AddMutation(MutAutoCrimsonCycloneOn, AutoCrimsonCyclone, SettingValue.FromBool(true), "Enable automatic Crimson Cyclone gap-closer")
            .AddMutation(MutCrimsonCycloneMeleeOnlyOff, CrimsonCycloneMeleeOnly, SettingValue.FromBool(false), "Allow Crimson Cyclone from caster range when safe")
            .AddBoolMutations(
                MutHoldCrimsonCycloneMovingOn,
                MutHoldCrimsonCycloneMovingOff,
                HoldCrimsonCycloneWhileMoving,
                "Hold Crimson Cyclone while moving when Ifrit favor is not urgent",
                "Allow Crimson Cyclone while moving")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst intelligence potion")
            .AddPreset(
                PresetHighEnd,
                MutCountdownPullOn,
                MutAutoCarbuncleOn,
                MutDungeonSaveBurstOff,
                MutAutoCrimsonCycloneOn,
                MutCrimsonCycloneMeleeOnlyOff,
                MutHoldCrimsonCycloneMovingOn)
            .AddPreset(
                PresetDungeon,
                MutCountdownPullOff,
                MutAutoCarbuncleOn,
                MutDungeonSaveBurstOn,
                MutAutoCrimsonCycloneOn,
                MutCrimsonCycloneMeleeOnlyOff,
                MutHoldCrimsonCycloneMovingOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.smn.changelog.4_2_0.title",
                "ai.smn.changelog.4_2_0.movement",
                "ai.smn.changelog.4_2_0.pitfalls",
                "ai.smn.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.smn.changelog.4_1_0.title",
                "ai.smn.changelog.4_1_0.ui",
                "ai.smn.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.smn.changelog.4_0_0.title",
                "ai.smn.changelog.4_0_0.priority",
                "ai.smn.changelog.4_0_0.timeline")
            .Build();
}
