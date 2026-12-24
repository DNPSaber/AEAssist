using System.Globalization;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开关、减伤热键、更新日志与浮层窗格。</summary>
internal static class DancerSettings
{
    public const string AutoPartner = "auto-partner";
    public const string AutoImprovisation = "auto-improvisation";
    public const string StrongAlign = "strong-align";
    public const string SaberDanceThreshold = "saber-dance-threshold";
    public const string AutoThreshold = "auto";
    public const string AutoPreDance = "auto-pre-dance";
    public const string AutoDowntimeDance = "auto-downtime-dance";

    public const string MutAutoPreDanceOn = "mut.auto_pre_dance.on";
    public const string MutAutoPreDanceOff = "mut.auto_pre_dance.off";
    public const string MutAutoPartnerOn = "mut.auto_partner.on";
    public const string MutAutoImprovisationOn = "mut.auto_improvisation.on";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyShieldSamba = "mit.party.shield_samba";
    public const string HotkeyImprovisation = "mit.party.improvisation";
    public const string HotkeyCuringWaltz = "mit.party.curing_waltz";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    // 下拉框与时间轴命令使用同一组档位。
    public static readonly IReadOnlyList<UiOption> SaberDanceOptions =
    [
        new(AutoThreshold, "ai.dnc.saber_threshold.auto"), // 自动
        new("50", "ai.dnc.saber_threshold.50"),
        new("55", "ai.dnc.saber_threshold.55"),
        new("60", "ai.dnc.saber_threshold.60"),
        new("65", "ai.dnc.saber_threshold.65"),
        new("70", "ai.dnc.saber_threshold.70"),
        new("75", "ai.dnc.saber_threshold.75"),
        new("80", "ai.dnc.saber_threshold.80"),
        new("85", "ai.dnc.saber_threshold.85"),
        new("90", "ai.dnc.saber_threshold.90"),
    ];

    /// <summary>舞者声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    /// <summary>未指定有效档位时沿用自动策略，手动 80 与自动 80 在技巧舞步前的行为不同。</summary>
    public static byte? ReadSaberDanceThreshold(ICallbackContext? context) =>
        ParseSaberDanceThreshold(SettingQuery.ReadOptionOrDefault(context, SaberDanceThreshold, AutoThreshold));

    public static byte? ParseSaberDanceThreshold(string? option) =>
        option is { Length: 2 }
        && byte.TryParse(option, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        && value is >= EspritCost and <= DancerMicroRollout.SaberDanceCapThreshold && value % 5 == 0
            ? value : null;

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.dnc", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggleSetting(
                AutoPreDance,
                "ai.dnc.auto_pre_dance", // 脱战预跳
                defaultValue: false,
                sectionKey: "ai.dnc.section.opener", // 开怪与起手
                descriptionKey: "ai.dnc.auto_pre_dance_hint")
            .AddToggleSetting(
                AutoPartner,
                "ai.dnc.auto_partner", // 自动舞伴
                defaultValue: true,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.auto_partner_hint")
            .AddToggleSetting(
                AutoImprovisation,
                "ai.dnc.auto_improvisation", // 自动即兴
                defaultValue: true,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.auto_improvisation_hint")
            .AddToggleSetting(
                AutoDowntimeDance,
                "ai.dnc.auto_downtime_dance", // 停手期自动标准舞步
                defaultValue: true,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.auto_downtime_dance_hint")
            .AddToggleSetting(
                StrongAlign,
                "ai.dnc.strong_align", // 强对齐
                defaultValue: false,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.strong_align_hint")
            .AddSelectSetting(
                SaberDanceThreshold,
                "ai.dnc.saber_threshold", // 剑舞阈值
                AutoThreshold,
                SaberDanceOptions,
                sectionKey: "ai.dnc.section.combat", // 战斗与舞伴
                descriptionKey: "ai.dnc.saber_threshold_hint")
            .AddOverlayHotkey(
                HotkeyShieldSamba,
                "ai.dnc.hotkey.shield_samba", // 防守之桑巴
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                ShieldSamba.CanonicalId)
            .AddOverlayHotkey(
                HotkeyImprovisation,
                "ai.dnc.hotkey.improvisation", // 即兴表演
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                Improvisation.CanonicalId)
            .AddOverlayHotkey(
                HotkeyCuringWaltz,
                "ai.dnc.hotkey.curing_waltz", // 治疗之华尔兹
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                CuringWaltz.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.dnc.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddBoolMutations(
                MutAutoPreDanceOn,
                MutAutoPreDanceOff,
                AutoPreDance,
                "Enable out-of-combat Standard Step prep",
                "Disable out-of-combat Standard Step prep")
            .AddMutation(MutAutoPartnerOn, AutoPartner, SettingValue.FromBool(true), "Enable automatic Closed Position partner selection")
            .AddMutation(MutAutoImprovisationOn, AutoImprovisation, SettingValue.FromBool(true), "Enable automatic Improvisation weave and finish")
            .AddPreset(
                PresetHighEnd,
                MutAutoPreDanceOff,
                MutAutoPartnerOn,
                MutAutoImprovisationOn)
            .AddPreset(
                PresetDungeon,
                MutAutoPreDanceOn,
                MutAutoPartnerOn,
                MutAutoImprovisationOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.dnc.changelog.4_2_0.title",
                "ai.dnc.changelog.4_2_0.interrupt",
                "ai.dnc.changelog.4_2_0.rotation",
                "ai.dnc.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.dnc.changelog.4_1_0.title",
                "ai.dnc.changelog.4_1_0.ui",
                "ai.dnc.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.dnc.changelog.4_0_0.title",
                "ai.dnc.changelog.4_0_0.priority",
                "ai.dnc.changelog.4_0_0.timeline")
            .Build();
}
