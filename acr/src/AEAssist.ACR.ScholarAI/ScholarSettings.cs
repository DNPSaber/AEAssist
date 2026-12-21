using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、减伤热键、更新日志与浮层窗格。</summary>
internal static class ScholarSettings
{
    public const string Heal = "heal";
    public const string Esuna = "esuna";
    public const string AutoFairy = "auto_fairy";
    public const string Potion = "potion";
    public const string CountdownPull = "countdown-pull";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string AetherflowReserve = "aetherflow-reserve";
    public const string AetherflowReserveAuto = "auto";
    public const string AetherflowReserveOne = "one";
    public const string AetherflowReserveOff = "off";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutEsunaOn = "mut.esuna.on";
    public const string MutAutoFairyOn = "mut.auto_fairy.on";
    public const string MutPotionOff = "mut.potion.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutAetherflowReserveAuto = "mut.aetherflow_reserve.auto";
    public const string MutAetherflowReserveOne = "mut.aetherflow_reserve.one";
    public const string MutAetherflowReserveOff = "mut.aetherflow_reserve.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeySacredSoil = "mit.party.sacred_soil";
    public const string HotkeyExpedient = "mit.party.expedient";
    public const string HotkeyFeyIllumination = "mit.party.fey_illumination";
    public const string HotkeySeraph = "mit.party.seraph";
    public const string HotkeySeraphism = "mit.party.seraphism";
    public const string HotkeyExcogitation = "mit.ally.excogitation";
    public const string HotkeyProtraction = "mit.ally.protraction";
    public const string HotkeySurecast = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    private static readonly IReadOnlyList<UiOption> AetherflowReserveOptions =
    [
        new(AetherflowReserveAuto, "ai.sch.aetherflow_reserve_auto"),
        new(AetherflowReserveOne, "ai.sch.aetherflow_reserve_one"),
        new(AetherflowReserveOff, "ai.sch.aetherflow_reserve_off"),
    ];

    /// <summary>学者声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    /// <summary>读取「能量吸收保留以太」模式；缺省或未知选项回退到自动。</summary>
    public static ScholarAetherflowReserveMode ReadAetherflowReserveMode(ICallbackContext? context)
    {
        var option = SettingQuery.ReadOptionOrDefault(context, AetherflowReserve, AetherflowReserveAuto);
        return option switch
        {
            AetherflowReserveOff => ScholarAetherflowReserveMode.Off,
            AetherflowReserveOne => ScholarAetherflowReserveMode.One,
            _ => ScholarAetherflowReserveMode.Auto,
        };
    }

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.sch", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                Heal,
                "ai.sch.heal", // 自动治疗
                "ai.sch.short.heal", // 自动治疗
                defaultValue: true,
                sectionKey: "ai.sch.section.healing", // 治疗、妖精与驱散
                descriptionKey: "ai.sch.heal_hint",
                includeInOverlay: true)
            .AddToggle(
                Esuna,
                "ai.sch.esuna", // 自动康复
                "ai.sch.short.esuna", // 自动康复
                defaultValue: true,
                sectionKey: "ai.sch.section.healing", // 治疗、妖精与驱散
                descriptionKey: "ai.sch.esuna_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoFairy,
                "ai.sch.auto_fairy", // 自动召唤朝日小仙女
                "ai.sch.short.auto_fairy", // 自动召唤
                defaultValue: true,
                sectionKey: "ai.sch.section.healing", // 治疗、妖精与驱散
                descriptionKey: "ai.sch.auto_fairy_hint",
                includeInOverlay: true)
            .AddSelectSetting(
                AetherflowReserve,
                "ai.sch.aetherflow_reserve", // 能量吸收保留以太
                AetherflowReserveAuto,
                AetherflowReserveOptions,
                sectionKey: "ai.sch.section.healing", // 治疗、妖精与驱散
                descriptionKey: "ai.sch.aetherflow_reserve_hint",
                isControl: true)
            .AddToggle(
                Potion,
                "ai.sch.potion", // 双数分钟爆发使用意念药
                "ai.sch.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.sch.section.combat", // 战斗与爆发
                descriptionKey: "ai.sch.potion_hint",
                includeInOverlay: true)
            .AddToggle(
                CountdownPull,
                "ai.sch.countdown_pull", // 倒计时预读极炎法
                "ai.sch.short.countdown_pull", // 倒计时预读
                defaultValue: true,
                sectionKey: "ai.sch.section.combat", // 战斗与爆发
                descriptionKey: "ai.sch.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.sch.dungeon_save_burst", // 四人本残血波次保留爆发
                "ai.sch.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.sch.section.dungeon", // 副本与日随
                descriptionKey: "ai.sch.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeySacredSoil,
                "ai.sch.hotkey.sacred_soil", // 野战治疗阵
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                ScholarActions.SacredSoil.CanonicalId)
            .AddOverlayHotkey(
                HotkeyExpedient,
                "ai.sch.hotkey.expedient", // 疾风怒涛之计
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                ScholarActions.Expedient.CanonicalId)
            .AddOverlayHotkey(
                HotkeySeraph,
                "ai.sch.hotkey.seraph", // 炽天召唤
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                ScholarActions.SummonSeraph.CanonicalId)
            .AddOverlayHotkey(
                HotkeyExcogitation,
                "ai.sch.hotkey.excogitation", // 深谋远虑之策
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                ScholarActions.Excogitation.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.sch.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                ScholarActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutHealOn,
                MutHealOff,
                Heal,
                "Enable automatic healing",
                "Silence automatic healing for high-end timeline play")
            .AddMutation(MutEsunaOn, Esuna, SettingValue.FromBool(true), "Enable automatic Esuna cleanse")
            .AddMutation(MutAutoFairyOn, AutoFairy, SettingValue.FromBool(true), "Enable automatic Summon Eos")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst mind potion")
            .AddMutation(MutAetherflowReserveAuto, AetherflowReserve, SettingValue.FromOptionKey(AetherflowReserveAuto), "Scale the Aetherflow healing reserve by party pressure (1/2/3)")
            .AddMutation(MutAetherflowReserveOne, AetherflowReserve, SettingValue.FromOptionKey(AetherflowReserveOne), "Always keep one Aetherflow stack for healing")
            .AddMutation(MutAetherflowReserveOff, AetherflowReserve, SettingValue.FromOptionKey(AetherflowReserveOff), "Dump Aetherflow with Energy Drain for DPS")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst and DoT on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddPreset(
                PresetHighEnd,
                MutHealOff,
                MutEsunaOn,
                MutAutoFairyOn,
                MutDungeonSaveBurstOff,
                MutAetherflowReserveOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutEsunaOn,
                MutAutoFairyOn,
                MutDungeonSaveBurstOn,
                MutPotionOff,
                MutAetherflowReserveAuto)
            .AddChangelog(
                "4.1.1",
                "2026-12-19",
                "ai.sch.changelog.4_1_1.title",
                "ai.sch.changelog.4_1_1.fixes")
            .AddChangelog(
                "4.1.0",
                "2026-12-15",
                "ai.sch.changelog.4_1_0.title",
                "ai.sch.changelog.4_1_0.healer",
                "ai.sch.changelog.4_1_0.dungeon",
                "ai.sch.changelog.4_1_0.fixes")
            .AddChangelog(
                "4.0.0",
                "2026-12-11",
                "ai.sch.changelog.4_0_0.title",
                "ai.sch.changelog.4_0_0.priority",
                "ai.sch.changelog.4_0_0.mitigation")
            .Build();
}
