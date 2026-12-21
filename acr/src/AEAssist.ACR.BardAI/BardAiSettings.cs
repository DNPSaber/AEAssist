using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BardAI;

/// <summary>
/// 诗人设置与控制面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配三大浮窗（图标热键栏 / 无圆点胶囊开关栏 / ACR 总览），
/// 并保留既有的控件键、热键键、变更键与浮层窗格布局键，确保本地设置存档与 <c>loc/*.json</c> 翻译表完全兼容。
/// </summary>
public static class BardAiSettings
{
    public const string DotEnabled = "dot";
    public const string AutoPotion = "auto_potion";
    public const string AutoMitigation = "auto_mitigation";
    public const string HoldApex = "hold_apex";
    public const string BannedActions = "ban";
    public const string LockSeconds = "lock_seconds";
    public const string IronJawsSafety = "iron_jaws_safety";
    public const string Opener = "opener";
    public const string BurstStartGcd = "burst_start_gcd";
    public const string DungeonSaveBurst = "dungeon-save-burst";

    public const string MutDotOn = "dots.on";
    public const string MutDotOff = "dots.off";
    public const string MutClearBan = "ban.clear";
    public const string MutAutoPotionOn = "auto_potion.on";
    public const string MutAutoPotionOff = "auto_potion.off";
    public const string MutAutoMitigationOn = "auto_mitigation.on";
    public const string MutAutoMitigationOff = "auto_mitigation.off";
    public const string MutHoldApexOn = "hold_apex.on";
    public const string MutHoldApexOff = "hold_apex.off";
    public const string MutDungeonSaveBurstOn = "dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "dungeon_save_burst.off";
    public const string PresetRestore = "preset.restore";
    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string HotkeyBurstOn = "ai.burst.on";
    public const string HotkeyBurstOff = "ai.burst.off";
    public const string HotkeyDotOn = "ai.dot.on";
    public const string HotkeyDotOff = "ai.dot.off";
    public const string HotkeySuppressBurst = "ai.burst.suppress";
    public const string HotkeySuppressDot = "ai.dot.suppress";

    public const string HotkeyTroubadour = "mit.party.troubadour";
    public const string HotkeyArmsLength = "util.anti_kb";
    public const string HotkeyNaturesMinne = "mit.party.natures_minne";
    public const string HotkeyWardensPaean = "util.cleanse.wardens_paean";
    public const string HotkeyPotion = "bard.potion";
    public const string HotkeyEmergencyCeasefire = "bard.emergency_ceasefire";
    public const string HotkeyCutSong = "bard.cut_song";
    public const string HotkeyRestoreDefaults = "bard.restore_defaults";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    private const uint PotionIconId = 20_705;

    /// <summary>伶牙俐齿安全冗余默认值（毫秒）。</summary>
    public const long DefaultIronJawsSafetyMs = 2_000;

    /// <summary>起手默认团辅落点 GCD 序号（第 3 发后开窗）。</summary>
    public const byte DefaultBurstStartGcd = 3;

    /// <summary>允许设置的最小团辅落点 GCD 序号。</summary>
    public const byte MinBurstStartGcd = 1;

    /// <summary>允许设置的最大团辅落点 GCD 序号。</summary>
    public const byte MaxBurstStartGcd = 4;

    private static readonly IReadOnlyList<UiOption> ActionOptions = BardActions.Defs
        .Where(static def => BardActions.IsRoutineAction(def.Id))
        .Select(static def => new UiOption(def.Key.Value, "ai.bard.action." + def.Key.Value)).ToArray();

    private static readonly IReadOnlyList<UiOption> OpenerOptions =
    [
        new UiOption("1g100", "ai.bard.opener.1g100"),
        new UiOption("2g100", "ai.bard.opener.2g100"),
        new UiOption("3g100", "ai.bard.opener.3g100"),
        new UiOption("4g100", "ai.bard.opener.4g100"),
    ];

    /// <summary>将安全冗余秒数夹紧到 [0, 5] 秒并转为毫秒。</summary>
    public static long ClampSafetyMs(double seconds) =>
        double.IsFinite(seconds) && seconds > 0d
            ? (long)Math.Round(Math.Clamp(seconds, 0d, 5d) * 1_000d)
            : 0L;

    /// <summary>将起手团辅 GCD 序号夹紧到允许区间 [1, 4]。</summary>
    public static byte ClampBurstStartGcd(long burstStartGcd) =>
        (byte)Math.Clamp(burstStartGcd, MinBurstStartGcd, MaxBurstStartGcd);

    /// <summary>诗人包声明的完整 UI、热键、变更、预设、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureControlsPane(OverlayPaneControls, "ai.bard.overlay.controls_title", defaultPerRow: 4)
            .ConfigureHotkeysPane(OverlayPaneHotkeys, "ai.bard.overlay.hotkeys_title", defaultPerRow: 4)
            // ── Popup 2 无圆点胶囊开关（含简洁短标签） ────────────────────
            .AddToggle(
                DotEnabled,
                "ai.bard.dot", // 维持双 DoT
                "ai.bard.short.dot", // DoT
                defaultValue: true,
                sectionKey: "ai.bard.section.dot", // DoT
                descriptionKey: "ai.bard.dot_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoPotion,
                "ai.bard.auto_potion", // 自动爆发药
                "ai.bard.short.auto_potion", // 爆发药
                defaultValue: true,
                sectionKey: "ai.bard.section.combat", // 战斗控制
                descriptionKey: "ai.bard.auto_potion_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoMitigation,
                "ai.bard.auto_mitigation", // 自动减伤
                "ai.bard.short.auto_mitigation", // 行吟减伤
                defaultValue: true,
                sectionKey: "ai.bard.section.combat", // 战斗控制
                descriptionKey: "ai.bard.auto_mitigation_hint",
                includeInOverlay: true)
            .AddToggle(
                HoldApex,
                "ai.bard.hold_apex", // 暂缓绝峰箭
                "ai.bard.short.hold_apex", // 留绝峰
                defaultValue: false,
                sectionKey: "ai.bard.section.combat", // 战斗控制
                descriptionKey: "ai.bard.hold_apex_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.bard.dungeon_save_burst", // 副本道中保留爆发
                "ai.bard.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.bard.section.combat", // 战斗控制
                descriptionKey: "ai.bard.dungeon_save_burst_hint",
                includeInOverlay: false)
            // ── ACR 总览设置页其余控件与参数 ─────────────────────────────
            .AddSelectSetting(
                Opener,
                "ai.bard.opener", // 起手序列
                "3g100",
                OpenerOptions,
                sectionKey: "ai.bard.section.opener", // 起手
                descriptionKey: "ai.bard.opener_hint",
                isControl: true)
            .AddOrderedUniqueListSetting(
                BannedActions,
                "ai.bard.ban", // 禁用技能
                ActionOptions,
                capacity: 8,
                defaultItems: [],
                sectionKey: "ai.bard.section.ban", // 技能禁用
                descriptionKey: "ai.bard.ban_hint",
                discardUnknownOptionsOnLoad: true,
                isControl: true)
            .AddButton(
                "restore",
                "ai.bard.restore", // 恢复 DoT 并清空禁用技能
                new Binding(BindingKind.Preset, PresetRestore),
                sectionKey: "ai.bard.section.ban", // 技能禁用
                descriptionKey: "ai.bard.restore_hint")
            .AddSliderSetting(
                LockSeconds,
                "ai.bard.lock_seconds", // 临时禁用时长（秒）
                60,
                minimum: 15,
                maximum: 180,
                step: 5,
                sectionKey: "ai.bard.section.timing", // 时机与冗余
                descriptionKey: "ai.bard.lock_seconds_hint")
            .AddSliderSetting(
                IronJawsSafety,
                "ai.bard.iron_jaws_safety", // 伶牙俐齿安全冗余（秒）
                DefaultIronJawsSafetyMs / 1_000d,
                minimum: 0,
                maximum: 5,
                step: 0.5,
                sectionKey: "ai.bard.section.timing", // 时机与冗余
                descriptionKey: "ai.bard.iron_jaws_safety_hint")
            // ── Popup 1 图标热键栏（5 单技能图标 + 3 复合宏热键） ──────────
            .AddHotkey(
                HotkeyTroubadour,
                "ai.bard.hotkey.troubadour", // 行吟
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandTroubadour),
                iconActionId: BardActions.Of(BardAction.Troubadour).CanonicalId,
                includeInOverlay: true)
            .AddHotkey(
                HotkeyArmsLength,
                "ai.bard.hotkey.arms_length", // 亲疏自行
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandArmsLength),
                iconActionId: BardActions.Of(BardAction.ArmsLength).CanonicalId,
                includeInOverlay: true)
            .AddHotkey(
                HotkeyNaturesMinne,
                "ai.bard.hotkey.natures_minne", // 大地神
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandNaturesMinne),
                iconActionId: BardActions.Of(BardAction.NaturesMinne).CanonicalId,
                includeInOverlay: true)
            .AddHotkey(
                HotkeyWardensPaean,
                "ai.bard.hotkey.wardens_paean", // 光阴神
                new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandWardensPaean),
                iconActionId: BardActions.Of(BardAction.WardensPaean).CanonicalId,
                includeInOverlay: true)
            .AddHotkey(
                HotkeyPotion,
                "ai.bard.hotkey.potion", // 爆发药
                new HotkeyChord(VirtualKeys.VK_5, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandPotion),
                iconId: PotionIconId,
                includeInOverlay: true)
            .AddHotkey(
                HotkeyEmergencyCeasefire,
                "ai.bard.hotkey.emergency_ceasefire", // 紧急停火
                new HotkeyChord(VirtualKeys.VK_6, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandEmergencyCeasefire),
                includeInOverlay: true)
            .AddHotkey(
                HotkeyCutSong,
                "ai.bard.hotkey.cut_song", // 强切下首歌
                new HotkeyChord(VirtualKeys.VK_7, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandCutSong),
                includeInOverlay: true)
            .AddHotkey(
                HotkeyRestoreDefaults,
                "ai.bard.hotkey.restore_defaults", // 恢复默认控制
                new HotkeyChord(VirtualKeys.VK_8, Control: true, Alt: true),
                new Binding(BindingKind.Command, BardAiCommands.CommandRestoreDefaults),
                includeInOverlay: true)
            // ── 兼容既有键位热键（保留在总览「自定义面板」，不挤占 Popup 1 图标栏） ──
            .AddHotkey(
                HotkeyBurstOn,
                "ai.bard.hotkey.burst_on", // 开启爆发
                new HotkeyChord(VirtualKeys.VK_B, Control: true),
                new Binding(BindingKind.Mutation, FrameworkBurst.Enable),
                iconActionId: BardActions.Of(BardAction.RagingStrikes).CanonicalId,
                includeInOverlay: false)
            .AddHotkey(
                HotkeyBurstOff,
                "ai.bard.hotkey.burst_off", // 关闭爆发
                new HotkeyChord(VirtualKeys.VK_B, Control: true, Shift: true),
                new Binding(BindingKind.Mutation, FrameworkBurst.Disable),
                iconActionId: BardActions.Of(BardAction.RagingStrikes).CanonicalId,
                includeInOverlay: false)
            .AddHotkey(
                HotkeyDotOn,
                "ai.bard.hotkey.dot_on", // 开启 DoT 维持
                new HotkeyChord(VirtualKeys.VK_G, Control: true),
                new Binding(BindingKind.Mutation, MutDotOn),
                iconActionId: BardActions.Of(BardAction.CausticBite).CanonicalId,
                includeInOverlay: false)
            .AddHotkey(
                HotkeyDotOff,
                "ai.bard.hotkey.dot_off", // 关闭 DoT 维持
                new HotkeyChord(VirtualKeys.VK_G, Control: true, Shift: true),
                new Binding(BindingKind.Mutation, MutDotOff),
                iconActionId: BardActions.Of(BardAction.CausticBite).CanonicalId,
                includeInOverlay: false)
            .AddHotkey(
                HotkeySuppressBurst,
                "ai.bard.hotkey.suppress_burst", // 临时关爆发
                new HotkeyChord(VirtualKeys.VK_B, Control: true, Alt: true),
                new Binding(BindingKind.Command, nameof(BardAiCommands.SuppressBurst)),
                iconActionId: BardActions.Of(BardAction.RagingStrikes).CanonicalId,
                includeInOverlay: false)
            .AddHotkey(
                HotkeySuppressDot,
                "ai.bard.hotkey.suppress_dot", // 临时关 DoT 维持
                new HotkeyChord(VirtualKeys.VK_G, Control: true, Alt: true),
                new Binding(BindingKind.Command, nameof(BardAiCommands.SuppressDot)),
                iconActionId: BardActions.Of(BardAction.CausticBite).CanonicalId,
                includeInOverlay: false)
            // ── 设置变更、预设与更新日志 ─────────────────────────────────
            .AddMutation(MutDotOn, DotEnabled, SettingValue.FromBool(true), "Enable both DoTs upkeep")
            .AddMutation(MutDotOff, DotEnabled, SettingValue.FromBool(false), "Disable DoT upkeep")
            .AddMutation(MutClearBan, BannedActions, SettingValue.FromOrderedUniqueList([]), "Clear banned action list")
            .AddMutation(MutAutoPotionOn, AutoPotion, SettingValue.FromBool(true), "Enable automatic burst potion")
            .AddMutation(MutAutoPotionOff, AutoPotion, SettingValue.FromBool(false), "Disable automatic burst potion")
            .AddMutation(MutAutoMitigationOn, AutoMitigation, SettingValue.FromBool(true), "Enable automatic Troubadour mitigation")
            .AddMutation(MutAutoMitigationOff, AutoMitigation, SettingValue.FromBool(false), "Disable automatic Troubadour mitigation")
            .AddMutation(MutHoldApexOn, HoldApex, SettingValue.FromBool(true), "Hold Apex Arrow")
            .AddMutation(MutHoldApexOff, HoldApex, SettingValue.FromBool(false), "Allow Apex Arrow spending")
            .AddMutation(MutDungeonSaveBurstOn, DungeonSaveBurst, SettingValue.FromBool(true), "Save burst on dying dungeon packs")
            .AddMutation(MutDungeonSaveBurstOff, DungeonSaveBurst, SettingValue.FromBool(false), "Spend burst normally without dungeon trash hold")
            .AddPreset(PresetRestore, MutDotOn, MutClearBan)
            .AddPreset(
                PresetHighEnd,
                MutDotOn,
                MutAutoPotionOn,
                MutAutoMitigationOn,
                MutHoldApexOff,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutDotOn,
                MutAutoPotionOff,
                MutAutoMitigationOn,
                MutHoldApexOff,
                MutDungeonSaveBurstOn)
            .AddChangelog(
                "4.2.0",
                "2026-12-15",
                "ai.bard.changelog.4_2_0.title",
                "ai.bard.changelog.4_2_0.interrupt",
                "ai.bard.changelog.4_2_0.presets")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.bard.changelog.4_1_0.title",
                "ai.bard.changelog.4_1_0.ui",
                "ai.bard.changelog.4_1_0.commands",
                "ai.bard.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.bard.changelog.4_0_0.title",
                "ai.bard.changelog.4_0_0.priority",
                "ai.bard.changelog.4_0_0.timeline")
            .Build();
}
