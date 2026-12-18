using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperActions;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、策略选项、热键、更新日志与浮层窗格。</summary>
internal static class ReaperSettings
{
    public const string CountdownPull = "countdown-pull";
    public const string AutoSoulsow = "auto-soulsow";
    public const string Potion = "potion";
    public const string AutoEnshroud = "auto-enshroud";
    public const string AutoTrueNorth = "auto-true-north";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string BurstMode = "burst-mode";
    public const string BurstModeAuto = "auto";
    public const string BurstModeDouble = "double";
    public const string BurstModeTriple = "triple";
    public const string BurstModeStandard = "standard";

    public const string PotionCadence = "potion-cadence";
    public const string PotionCadence06 = "0-6";
    public const string PotionCadence28 = "2-8";

    public const string OpenerArcaneGcd = "opener-arcane-gcd";
    public const string OpenerGcd1 = "1g";
    public const string OpenerGcd2 = "2g";
    public const string OpenerGcd3 = "3g";

    public const string FirstPositional = "first-positional";
    public const string FirstPosAuto = "auto";
    public const string FirstPosFlank = "flank";
    public const string FirstPosRear = "rear";

    public const string HarvestMoonMode = "harvest-moon-mode";
    public const string HarvestMoonSmart = "smart";
    public const string HarvestMoonRangedAndCleave = "ranged-cleave";
    public const string HarvestMoonRangedOnly = "ranged";

    public const string DeathsDesignRefreshMs = "deaths-design-refresh-ms";

    public const string HotkeyFeint = ReaperCommands.CommandMitPartyFeint;
    public const string HotkeyArcaneCrest = ReaperCommands.CommandMitSelfArcaneCrest;
    public const string HotkeyTrueNorth = ReaperCommands.CommandUtilTrueNorth;
    public const string HotkeyArmsLength = ReaperCommands.CommandUtilAntiKb;

    public const string MutCountdownPullOn = "mut.countdown_pull.on";
    public const string MutCountdownPullOff = "mut.countdown_pull.off";
    public const string MutAutoSoulsowOn = "mut.auto_soulsow.on";
    public const string MutAutoEnshroudOn = "mut.auto_enshroud.on";
    public const string MutAutoEnshroudOff = "mut.auto_enshroud.off";
    public const string MutAutoTrueNorthOn = "mut.auto_true_north.on";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutBurstAuto = "mut.burst_mode.auto";
    public const string MutBurstDouble = "mut.burst_mode.double";
    public const string MutBurstTriple = "mut.burst_mode.triple";
    public const string MutBurstStandard = "mut.burst_mode.standard";
    public const string MutPotionCadence06 = "mut.potion_cadence.06";
    public const string MutPotionCadence28 = "mut.potion_cadence.28";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>钐镰客声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.rpr")
            .AddToggle(
                CountdownPull,
                "ai.rpr.countdown_pull", // 倒计时勾刃开怪
                "ai.rpr.short.countdown_pull", // 倒计时勾刃
                defaultValue: true,
                sectionKey: "ai.rpr.section.opener", // 开怪与准备
                descriptionKey: "ai.rpr.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoSoulsow,
                "ai.rpr.auto_soulsow", // 脱战自动播魂种
                "ai.rpr.short.auto_soulsow", // 自动播魂种
                defaultValue: true,
                sectionKey: "ai.rpr.section.opener", // 开怪与准备
                descriptionKey: "ai.rpr.auto_soulsow_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.rpr.potion", // 爆发窗口使用力量药
                "ai.rpr.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoEnshroud,
                "ai.rpr.auto_enshroud", // 自动进入夜游魂衣
                "ai.rpr.short.auto_enshroud", // 自动附体
                defaultValue: true,
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.auto_enshroud_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoTrueNorth,
                "ai.rpr.auto_true_north", // 自动使用真北补身位
                "ai.rpr.short.auto_true_north", // 自动真北
                defaultValue: true,
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.auto_true_north_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.rpr.dungeon_save_burst", // 副本道中保留爆发
                "ai.rpr.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.rpr.section.dungeon", // 副本与日随
                descriptionKey: "ai.rpr.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddSelectSetting(
                BurstMode,
                "ai.rpr.burst_mode", // 120s 附体策略
                BurstModeAuto,
                [
                    new(BurstModeAuto, "ai.rpr.burst_mode.auto"), // 自动（0-6 双附体，2-8 药窗自动三附体）
                    new(BurstModeDouble, "ai.rpr.burst_mode.double"), // 仅双附体（保底 50 魂衣）
                    new(BurstModeTriple, "ai.rpr.burst_mode.triple"), // 强制三附体（蓄满 100 魂衣）
                    new(BurstModeStandard, "ai.rpr.burst_mode.standard"), // 暴食工整轴
                ],
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.burst_mode_hint",
                isControl: false)
            .AddSelectSetting(
                PotionCadence,
                "ai.rpr.potion_cadence", // 爆发药时间轴节奏
                PotionCadence06,
                [
                    new(PotionCadence06, "ai.rpr.potion_cadence.06"), // 0-6 药（开场 + 6 分钟双附体）
                    new(PotionCadence28, "ai.rpr.potion_cadence.28"), // 2-8 药（2 分钟 + 8 分钟三附体）
                ],
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.potion_cadence_hint",
                isControl: false)
            .AddSelectSetting(
                OpenerArcaneGcd,
                "ai.rpr.opener_arcane", // 开场神秘环对齐拍数
                OpenerGcd1,
                [
                    new(OpenerGcd1, "ai.rpr.opener_arcane.1g"), // 1G 起手（死亡之影后立即开神秘环）
                    new(OpenerGcd2, "ai.rpr.opener_arcane.2g"), // 2G 起手（灵魂切割后开神秘环 + 暴食）
                    new(OpenerGcd3, "ai.rpr.opener_arcane.3g"), // 3G 起手（延后 1 拍切割后开神秘环）
                ],
                sectionKey: "ai.rpr.section.opener", // 开怪与准备
                descriptionKey: "ai.rpr.opener_arcane_hint",
                isControl: false)
            .AddSelectSetting(
                FirstPositional,
                "ai.rpr.first_positional", // 无强化时的首段身位偏好
                FirstPosAuto,
                [
                    new(FirstPosAuto, "ai.rpr.first_positional.auto"), // 自动匹配当前站位（推荐）
                    new(FirstPosFlank, "ai.rpr.first_positional.flank"), // 优先侧面（绞决）
                    new(FirstPosRear, "ai.rpr.first_positional.rear"), // 优先背面（缢杀）
                ],
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.first_positional_hint",
                isControl: false)
            .AddSelectSetting(
                HarvestMoonMode,
                "ai.rpr.harvest_moon_mode", // 收获月施放策略
                HarvestMoonSmart,
                [
                    new(HarvestMoonSmart, "ai.rpr.harvest_moon_mode.smart"), // 智能（安全爆发空档/顺劈/远离/终战）
                    new(HarvestMoonRangedAndCleave, "ai.rpr.harvest_moon_mode.ranged_cleave"), // 远离与多目标优先
                    new(HarvestMoonRangedOnly, "ai.rpr.harvest_moon_mode.ranged"), // 仅远离/停手/终战
                ],
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.harvest_moon_mode_hint",
                isControl: false)
            .AddIntSetting(
                DeathsDesignRefreshMs,
                "ai.rpr.dd_refresh_ms", // 死亡烙印常规续期阈值（毫秒）
                defaultValue: 4_500,
                minimum: 2_000,
                maximum: 8_000,
                step: 500,
                sectionKey: "ai.rpr.section.combat", // 战斗控制
                descriptionKey: "ai.rpr.dd_refresh_ms_hint",
                isControl: false)
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.rpr.hotkey.feint", // 牵制
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArcaneCrest,
                "ai.rpr.hotkey.arcane_crest", // 神秘纹
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                ArcaneCrest.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.rpr.hotkey.true_north", // 真北
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.rpr.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddBoolMutations(
                MutCountdownPullOn,
                MutCountdownPullOff,
                CountdownPull,
                "Enable countdown Harpe pull on boss targets",
                "Disable countdown Harpe pull")
            .AddMutation(MutAutoSoulsowOn, AutoSoulsow, SettingValue.FromBool(true), "Enable out-of-combat Soulsow preparation")
            .AddBoolMutations(
                MutAutoEnshroudOn,
                MutAutoEnshroudOff,
                AutoEnshroud,
                "Enable automatic Enshroud entry",
                "Hold Enshroud for phase pushes or manual control")
            .AddMutation(MutAutoTrueNorthOn, AutoTrueNorth, SettingValue.FromBool(true), "Enable facing-aware automatic True North positional guard")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst strength potion")
            .AddMutation(MutBurstAuto, BurstMode, SettingValue.FromOptionKey(BurstModeAuto), "Auto double Enshroud (0-6) and triple Enshroud on 2-8 potion windows")
            .AddMutation(MutBurstDouble, BurstMode, SettingValue.FromOptionKey(BurstModeDouble), "Always hold 50 Shroud for double Enshroud")
            .AddMutation(MutBurstTriple, BurstMode, SettingValue.FromOptionKey(BurstModeTriple), "Pool 100 Shroud for triple Enshroud in next burst")
            .AddMutation(MutBurstStandard, BurstMode, SettingValue.FromOptionKey(BurstModeStandard), "Gluttony-aligned standard Enshroud cadence")
            .AddMutation(MutPotionCadence06, PotionCadence, SettingValue.FromOptionKey(PotionCadence06), "Use 0-6 double-Enshroud potion cadence")
            .AddMutation(MutPotionCadence28, PotionCadence, SettingValue.FromOptionKey(PotionCadence28), "Use 2-8 triple-Enshroud potion cadence")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddPreset(
                PresetHighEnd,
                MutCountdownPullOn,
                MutAutoSoulsowOn,
                MutAutoEnshroudOn,
                MutAutoTrueNorthOn,
                MutBurstAuto,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutCountdownPullOff,
                MutAutoSoulsowOn,
                MutAutoEnshroudOn,
                MutAutoTrueNorthOn,
                MutBurstAuto,
                MutDungeonSaveBurstOn,
                MutPotionOff)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.rpr.changelog.4_2_0.title",
                "ai.rpr.changelog.4_2_0.burst",
                "ai.rpr.changelog.4_2_0.dungeon",
                "ai.rpr.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.rpr.changelog.4_1_0.title",
                "ai.rpr.changelog.4_1_0.ui",
                "ai.rpr.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.rpr.changelog.4_0_0.title",
                "ai.rpr.changelog.4_0_0.priority",
                "ai.rpr.changelog.4_0_0.timeline")
            .Build();
}
