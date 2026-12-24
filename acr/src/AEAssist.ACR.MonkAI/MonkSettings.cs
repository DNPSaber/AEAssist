using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkActions;

namespace AEAssist.ACR.MonkAI;

/// <summary>武僧面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪准备、爆发药、热键与浮层窗格。</summary>
internal static class MonkSettings
{
    public const string HoldThunderclapWhileMoving = "hold-thunderclap-moving";

    public const string MutHoldThunderclapMovingOn = "mut.hold_thunderclap_moving.on";

    public const string OpenerBlitz = "opener-blitz";
    public const string OpenerBlitzAuto = "auto";
    public const string OpenerBlitzYinYang = "yin-yang";
    public const string OpenerBlitzYangYin = "yang-yin";
    public const string OpenerBlitzDoubleYin = "double-yin";
    public const string OpenerBlitzDoubleYang = "double-yang";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyFeint = "mit.party.feint";
    public const string HotkeyMantra = "mit.party.mantra";
    public const string HotkeyRiddleOfEarth = "mit.self.riddle_of_earth";
    public const string HotkeyTrueNorth = "util.true_north";
    public const string HotkeyArmsLength = "util.anti_kb";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    private static readonly IReadOnlyList<UiOption> OpenerBlitzOptions =
    [
        new(OpenerBlitzAuto, "ai.mnk.opener_blitz_auto"), // 自动
        new(OpenerBlitzYinYang, "ai.mnk.opener_blitz_yin_yang"), // 阴阳（太阴→太阳）
        new(OpenerBlitzYangYin, "ai.mnk.opener_blitz_yang_yin"), // 阳阴（太阳→太阴）
        new(OpenerBlitzDoubleYin, "ai.mnk.opener_blitz_double_yin"), // 双阴（双太阴→太阳）
        new(OpenerBlitzDoubleYang, "ai.mnk.opener_blitz_double_yang"), // 双阳（双太阳→太阴）
    ];

    /// <summary>武僧声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    /// <summary>读取起手必杀技命轮组合；缺失或未知值回退自动策略。</summary>
    public static MonkOpenerBlitzPattern ReadOpenerBlitzPattern(ICallbackContext? context) =>
        SettingQuery.ReadOptionOrDefault(context, OpenerBlitz, OpenerBlitzAuto) switch
        {
            OpenerBlitzYinYang => MonkOpenerBlitzPattern.YinYang,
            OpenerBlitzYangYin => MonkOpenerBlitzPattern.YangYin,
            OpenerBlitzDoubleYin => MonkOpenerBlitzPattern.DoubleYin,
            OpenerBlitzDoubleYang => MonkOpenerBlitzPattern.DoubleYang,
            _ => MonkOpenerBlitzPattern.Auto,
        };

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.mnk", controlsPerRow: 5, hotkeysPerRow: 5)
            .AddToggleSetting(
                HoldThunderclapWhileMoving,
                "ai.mnk.hold_thunderclap_moving", // 移动时暂缓轻身步法突进
                defaultValue: true,
                sectionKey: "ai.mnk.section.combat", // 战斗控制
                descriptionKey: "ai.mnk.hold_thunderclap_moving_hint")
            .AddSelectSetting(
                OpenerBlitz,
                "ai.mnk.opener_blitz", // 起手必杀技
                OpenerBlitzAuto,
                OpenerBlitzOptions,
                sectionKey: "ai.mnk.section.combat", // 战斗控制
                descriptionKey: "ai.mnk.opener_blitz_hint")
            .AddOverlayHotkey(
                HotkeyFeint,
                "ai.mnk.hotkey.feint", // 牵制（目标减伤）
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                Feint.CanonicalId)
            .AddOverlayHotkey(
                HotkeyMantra,
                "ai.mnk.hotkey.mantra", // 真言（团队受疗提高）
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                Mantra.CanonicalId)
            .AddOverlayHotkey(
                HotkeyRiddleOfEarth,
                "ai.mnk.hotkey.riddle_of_earth", // 金刚极意 / 金刚周天
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                RiddleOfEarth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyTrueNorth,
                "ai.mnk.hotkey.true_north", // 真北（无视身位）
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                TrueNorth.CanonicalId)
            .AddOverlayHotkey(
                HotkeyArmsLength,
                "ai.mnk.hotkey.arms_length", // 亲疏自行（防击退）
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                ArmsLength.CanonicalId)
            .AddMutation(MutHoldThunderclapMovingOn, HoldThunderclapWhileMoving, SettingValue.FromBool(true), "Hold Thunderclap gap-closer while moving")
            .AddPreset(
                PresetHighEnd,
                MutHoldThunderclapMovingOn)
            .AddPreset(
                PresetDungeon,
                MutHoldThunderclapMovingOn)
            .AddChangelog(
                "4.3.0",
                "2026-12-24",
                "ai.mnk.changelog.4_3_0.title",
                "ai.mnk.changelog.4_3_0.opener")
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.mnk.changelog.4_2_0.title",
                "ai.mnk.changelog.4_2_0.pb",
                "ai.mnk.changelog.4_2_0.burst",
                "ai.mnk.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.mnk.changelog.4_1_0.title",
                "ai.mnk.changelog.4_1_0.ui",
                "ai.mnk.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.mnk.changelog.4_0_0.title",
                "ai.mnk.changelog.4_0_0.priority",
                "ai.mnk.changelog.4_0_0.timeline")
            .Build();
}
