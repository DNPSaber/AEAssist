using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师面板声明：通过 <see cref="AcrStandardUiBuilder"/> 装配开怪开关、热键、更新日志与浮层窗格。</summary>
internal static class BlackMageSettings
{
    public const string AutoPull = BlackMageOpener.AutoPull;
    public const string AutoUmbralSoul = "auto-umbral-soul";
    public const string DungeonSaveBurst = "dungeon-save-burst";
    public const string Potion = "potion";
    public const string HotkeyAddle = BlackMageCommands.CommandMitPartyAddle;
    public const string HotkeyManaward = BlackMageCommands.CommandMitSelfManaward;
    public const string HotkeySurecast = BlackMageCommands.CommandUtilAntiKb;

    public const string MutCountdownPullOn = "mut.countdown_pull.on";
    public const string MutCountdownPullOff = "mut.countdown_pull.off";
    public const string MutAutoUmbralSoulOn = "mut.auto_umbral_soul.on";
    public const string MutAutoUmbralSoulOff = "mut.auto_umbral_soul.off";
    public const string MutDungeonSaveBurstOn = "mut.dungeon_save_burst.on";
    public const string MutDungeonSaveBurstOff = "mut.dungeon_save_burst.off";
    public const string MutPotionOff = "mut.potion.off";

    public const string PresetHighEnd = "preset.high_end";
    public const string PresetDungeon = "preset.dungeon";

    public const string OverlayPaneControls = "controls";
    public const string OverlayPaneHotkeys = "hotkeys";

    /// <summary>黑魔法师声明的完整 UI、热键、更新日志与浮层窗格。</summary>
    public static readonly RotationUi Ui = BuildUi();

    private static RotationUi BuildUi() =>
        new AcrStandardUiBuilder()
            .ConfigureStandardOverlayPanes("ai.blm", controlsPerRow: 4, hotkeysPerRow: 4)
            .AddToggle(
                AutoPull,
                "ai.blm.countdown_pull", // 倒计时预读爆炎
                "ai.blm.short.countdown_pull", // 倒计时开怪
                defaultValue: true,
                sectionKey: "ai.blm.section.opener", // 开怪与起手
                descriptionKey: "ai.blm.countdown_pull_hint",
                includeInOverlay: true)
            .AddToggle(
                AutoUmbralSoul,
                "ai.blm.auto_umbral_soul", // 脱战自动灵极魂
                "ai.blm.short.auto_umbral_soul", // 自动灵极魂
                defaultValue: true,
                sectionKey: "ai.blm.section.dungeon", // 副本与日随
                descriptionKey: "ai.blm.auto_umbral_soul_hint",
                includeInOverlay: true)
            .AddToggle(
                DungeonSaveBurst,
                "ai.blm.dungeon_save_burst", // 副本道中保留爆发
                "ai.blm.short.dungeon_save_burst", // 道中留爆发
                defaultValue: true,
                sectionKey: "ai.blm.section.dungeon", // 副本与日随
                descriptionKey: "ai.blm.dungeon_save_burst_hint",
                includeInOverlay: true)
            .AddToggle(
                Potion,
                "ai.blm.potion", // 双数分钟爆发使用智力药
                "ai.blm.short.potion", // 爆发药
                defaultValue: false,
                sectionKey: "ai.blm.section.combat", // 战斗与爆发
                descriptionKey: "ai.blm.potion_hint",
                includeInOverlay: true)
            .AddOverlayHotkey(
                HotkeyAddle,
                "ai.blm.hotkey.addle", // 昏乱
                new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true),
                BlackMageActions.Addle.CanonicalId)
            .AddOverlayHotkey(
                HotkeyManaward,
                "ai.blm.hotkey.manaward", // 魔罩
                new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true),
                BlackMageActions.Manaward.CanonicalId)
            .AddOverlayHotkey(
                HotkeySurecast,
                "ai.blm.hotkey.surecast", // 沉稳咏唱
                new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true),
                BlackMageActions.Surecast.CanonicalId)
            .AddBoolMutations(
                MutCountdownPullOn,
                MutCountdownPullOff,
                AutoPull,
                "Enable countdown precast Fire III opener",
                "Disable countdown precast Fire III opener")
            .AddBoolMutations(
                MutAutoUmbralSoulOn,
                MutAutoUmbralSoulOff,
                AutoUmbralSoul,
                "Enable out-of-combat Transpose and Umbral Soul upkeep",
                "Disable out-of-combat Umbral Soul upkeep")
            .AddBoolMutations(
                MutDungeonSaveBurstOn,
                MutDungeonSaveBurstOff,
                DungeonSaveBurst,
                "Save burst on dying dungeon packs",
                "Spend burst normally without dungeon trash hold")
            .AddMutation(MutPotionOff, Potion, SettingValue.FromBool(false), "Disable burst intelligence potion")
            .AddPreset(
                PresetHighEnd,
                MutCountdownPullOn,
                MutAutoUmbralSoulOn,
                MutDungeonSaveBurstOff)
            .AddPreset(
                PresetDungeon,
                MutCountdownPullOn,
                MutAutoUmbralSoulOn,
                MutDungeonSaveBurstOn,
                MutPotionOff)
            .AddChangelog(
                "4.3.0",
                "2026-12-15",
                "ai.blm.changelog.4_3_0.title",
                "ai.blm.changelog.4_3_0.common",
                "ai.blm.changelog.4_3_0.presets",
                "ai.blm.changelog.4_3_0.safety")
            .AddChangelog(
                "4.2.0",
                "2026-12-14",
                "ai.blm.changelog.4_2_0.title",
                "ai.blm.changelog.4_2_0.pull",
                "ai.blm.changelog.4_2_0.aoe",
                "ai.blm.changelog.4_2_0.dungeon")
            .AddChangelog(
                "4.1.0",
                "2026-12-11",
                "ai.blm.changelog.4_1_0.title",
                "ai.blm.changelog.4_1_0.ui",
                "ai.blm.changelog.4_1_0.debug")
            .AddChangelog(
                "4.0.0",
                "2026-11-28",
                "ai.blm.changelog.4_0_0.title",
                "ai.blm.changelog.4_0_0.priority",
                "ai.blm.changelog.4_0_0.timeline")
            .Build();
}
