using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、减伤热键、更新日志与浮层窗格。</summary>
internal static class ScholarSettings
{
    public const string Heal = "heal";
    public const string QuickEnergyDrain = "quick-energy-drain";
    public const string AetherflowReserve = "aetherflow-reserve";
    public const string AetherflowReserveAuto = "auto";
    public const string AetherflowReserveOne = "one";
    public const string AetherflowReserveOff = "off";

    public const string MutHealOn = "mut.heal.on";
    public const string MutHealOff = "mut.heal.off";
    public const string MutQuickEnergyDrainOn = "mut.quick_energy_drain.on";
    public const string MutQuickEnergyDrainOff = "mut.quick_energy_drain.off";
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
        new(AetherflowReserveAuto, "ai.sch.aetherflow_reserve_auto"), // 自动（治疗优先）
        new(AetherflowReserveOne, "ai.sch.aetherflow_reserve_one"),
        new(AetherflowReserveOff, "ai.sch.aetherflow_reserve_off"),
    ];

    /// <summary>学者声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    /// <summary>快速清豆开启时临时覆盖储备策略，关闭后沿用原选项。缺省或未知选项回退到自动。</summary>
    public static ScholarAetherflowReserveMode ReadAetherflowReserveMode(ICallbackContext? context)
    {
        if (SettingQuery.ReadBoolOrDefault(context, QuickEnergyDrain, false))
            return ScholarAetherflowReserveMode.QuickDrain;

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
                sectionKey: "ai.sch.section.healing", // 治疗与妖精
                descriptionKey: "ai.sch.heal_hint",
                includeInOverlay: true,
                defaultHidden: false)
            .AddToggle(
                QuickEnergyDrain,
                "ai.sch.quick_energy_drain", // 快速能量吸收
                "ai.sch.short.quick_energy_drain", // 快速清豆
                defaultValue: false,
                sectionKey: "ai.sch.section.healing", // 治疗与妖精
                descriptionKey: "ai.sch.quick_energy_drain_hint",
                includeInOverlay: true)
            .AddSelectSetting(
                AetherflowReserve,
                "ai.sch.aetherflow_reserve", // 能量吸收保留以太
                AetherflowReserveAuto,
                AetherflowReserveOptions,
                sectionKey: "ai.sch.section.healing", // 治疗与妖精
                descriptionKey: "ai.sch.aetherflow_reserve_hint",
                isControl: true)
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
            .AddBoolMutations(
                MutQuickEnergyDrainOn,
                MutQuickEnergyDrainOff,
                QuickEnergyDrain,
                "Spend Aetherflow with Energy Drain whenever safe",
                "Resume the selected Aetherflow reserve policy")
            .AddMutation(MutAetherflowReserveAuto, AetherflowReserve, SettingValue.FromOptionKey(AetherflowReserveAuto), "Save all stacks for healing until Aetherflow is about to refresh and the party is safe")
            .AddMutation(MutAetherflowReserveOne, AetherflowReserve, SettingValue.FromOptionKey(AetherflowReserveOne), "Keep one Aetherflow stack outside refresh and end windows")
            .AddMutation(MutAetherflowReserveOff, AetherflowReserve, SettingValue.FromOptionKey(AetherflowReserveOff), "Dump Aetherflow with Energy Drain for DPS")
            .AddPreset(
                PresetHighEnd,
                MutHealOff,
                MutQuickEnergyDrainOff,
                MutAetherflowReserveOff)
            .AddPreset(
                PresetDungeon,
                MutHealOn,
                MutQuickEnergyDrainOff,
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
