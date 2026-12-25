using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BaseClassAI;

/// <summary>基础职业循环 UI 构建器：按职能提供最小实用控件与 30 级前通用热键，不生成空窗格或空白调试面板。</summary>
internal static class BaseClassUi
{
    public const string CmdMitRampart = "mit.self.rampart";
    public const string CmdMitReprisal = "mit.party.reprisal";
    public const string CmdMitThrill = "mit.self.thrill";
    public const string CmdMitFeint = "mit.party.feint";
    public const string CmdMitAddle = "mit.party.addle";
    public const string CmdMitSecondWind = "mit.self.second_wind";
    public const string CmdMitBloodbath = "mit.self.bloodbath";
    public const string CmdMitShadeShift = "mit.self.shade_shift";
    public const string CmdMitManaward = "mit.self.manaward";
    public const string CmdMitRadiantAegis = "mit.self.radiant_aegis";
    public const string CmdUtilInterrupt = "util.interrupt";
    public const string CmdUtilSwiftcast = "util.swiftcast";
    public const string CmdUtilLucid = "util.lucid";

    /// <summary>构建坦克基础职业（剑术师/斧术师）界面：自动拉怪开关 + 铁壁/雪仇/插言（可选战栗）热键。</summary>
    public static RotationUi BuildTank(
        string rotationId,
        string autoPullKey,
        uint rampartId,
        uint reprisalId,
        uint interruptId,
        uint? thrillId = null)
    {
        var builder = new AcrStandardUiBuilder()
            .AddToggle(
                autoPullKey,
                "ai.bc.ctrl.auto_pull", // 自动拉怪
                "ai.bc.ctrl.auto_pull.short", // 拉怪
                defaultValue: false,
                sectionKey: "ai.bc.section.controls",
                descriptionKey: "ai.bc.ctrl.auto_pull.desc",
                includeInOverlay: false)
            .AddOverlayHotkey(CmdMitRampart, "ai.bc.hk.rampart", new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true), rampartId)
            .AddOverlayHotkey(CmdMitReprisal, "ai.bc.hk.reprisal", new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true), reprisalId)
            .AddOverlayHotkey(CmdUtilInterrupt, "ai.bc.hk.interrupt", new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true), interruptId);

        string[] hotkeys;
        if (thrillId is { } thrill)
        {
            builder.AddOverlayHotkey(CmdMitThrill, "ai.bc.hk.thrill", new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true), thrill);
            hotkeys = [CmdMitRampart, CmdMitReprisal, CmdUtilInterrupt, CmdMitThrill];
        }
        else
        {
            hotkeys = [CmdMitRampart, CmdMitReprisal, CmdUtilInterrupt];
        }

        return Finalize(builder, rotationId, controls: [autoPullKey], hotkeys: hotkeys);
    }

    /// <summary>构建幻术师界面：自动治疗开关 + 即刻咏唱/醒梦热键。</summary>
    public static RotationUi BuildConjurer(
        string rotationId,
        string autoHealKey,
        uint swiftcastId,
        uint lucidId)
    {
        var builder = new AcrStandardUiBuilder()
            .AddToggle(
                autoHealKey,
                "ai.bc.ctrl.auto_heal", // 自动治疗
                "ai.bc.ctrl.auto_heal.short", // 治疗
                defaultValue: true,
                sectionKey: "ai.bc.section.controls",
                descriptionKey: "ai.bc.ctrl.auto_heal.desc",
                includeInOverlay: false)
            .AddOverlayHotkey(CmdUtilSwiftcast, "ai.bc.hk.swiftcast", new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true), swiftcastId)
            .AddOverlayHotkey(CmdUtilLucid, "ai.bc.hk.lucid", new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true), lucidId);

        return Finalize(builder, rotationId, controls: [autoHealKey], hotkeys: [CmdUtilSwiftcast, CmdUtilLucid], defaultHiddenControls: []);
    }

    /// <summary>构建近战基础职业（格斗家/枪术师/双剑士）界面：牵制/内丹/浴血（可选残影）热键。</summary>
    public static RotationUi BuildMelee(
        string rotationId,
        uint feintId,
        uint secondWindId,
        uint bloodbathId,
        uint? shadeShiftId = null)
    {
        var builder = new AcrStandardUiBuilder()
            .AddOverlayHotkey(CmdMitFeint, "ai.bc.hk.feint", new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true), feintId)
            .AddOverlayHotkey(CmdMitSecondWind, "ai.bc.hk.second_wind", new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true), secondWindId)
            .AddOverlayHotkey(CmdMitBloodbath, "ai.bc.hk.bloodbath", new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true), bloodbathId);

        string[] hotkeys;
        if (shadeShiftId is { } shadeShift)
        {
            builder.AddOverlayHotkey(CmdMitShadeShift, "ai.bc.hk.shade_shift", new HotkeyChord(VirtualKeys.VK_4, Control: true, Alt: true), shadeShift);
            hotkeys = [CmdMitFeint, CmdMitSecondWind, CmdMitBloodbath, CmdMitShadeShift];
        }
        else
        {
            hotkeys = [CmdMitFeint, CmdMitSecondWind, CmdMitBloodbath];
        }

        return Finalize(builder, rotationId, controls: [], hotkeys: hotkeys);
    }

    /// <summary>构建弓箭手界面：伤头/内丹热键。</summary>
    public static RotationUi BuildArcher(string rotationId, uint headGrazeId, uint secondWindId)
    {
        var builder = new AcrStandardUiBuilder()
            .AddOverlayHotkey(CmdUtilInterrupt, "ai.bc.hk.head_graze", new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true), headGrazeId)
            .AddOverlayHotkey(CmdMitSecondWind, "ai.bc.hk.second_wind", new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true), secondWindId);

        return Finalize(builder, rotationId, controls: [], hotkeys: [CmdUtilInterrupt, CmdMitSecondWind]);
    }

    /// <summary>构建法系基础职业（咒术师/秘术师）界面：昏乱/即刻咏唱与专属护盾热键。</summary>
    public static RotationUi BuildCaster(
        string rotationId,
        uint addleId,
        uint swiftcastId,
        string shieldCommand,
        string shieldLabelKey,
        uint shieldId)
    {
        var builder = new AcrStandardUiBuilder()
            .AddOverlayHotkey(CmdMitAddle, "ai.bc.hk.addle", new HotkeyChord(VirtualKeys.VK_1, Control: true, Alt: true), addleId)
            .AddOverlayHotkey(CmdUtilSwiftcast, "ai.bc.hk.swiftcast", new HotkeyChord(VirtualKeys.VK_2, Control: true, Alt: true), swiftcastId)
            .AddOverlayHotkey(shieldCommand, shieldLabelKey, new HotkeyChord(VirtualKeys.VK_3, Control: true, Alt: true), shieldId);

        return Finalize(builder, rotationId, controls: [], hotkeys: [CmdMitAddle, CmdUtilSwiftcast, shieldCommand]);
    }

    private static RotationUi Finalize(
        AcrStandardUiBuilder builder,
        string rotationId,
        string[] controls,
        string[] hotkeys,
        string[]? defaultHiddenControls = null)
    {
        if (controls.Length > 0)
            builder.AddOverlayPane(new OverlayPane($"{rotationId}-controls", "ai.bc.overlay.controls_title", OverlayPaneKind.Controls, controls, 1)
            {
                DefaultHiddenKeys = defaultHiddenControls ?? controls,
            });
        if (hotkeys.Length > 0)
            builder.AddOverlayPane(new OverlayPane($"{rotationId}-hotkeys", "ai.bc.overlay.hotkeys_title", OverlayPaneKind.Hotkeys, hotkeys, Math.Min(4, hotkeys.Length)));

        return builder
            .AddChangelog("1.0.0", "2026-12-24", "ai.bc.changelog.1_0_0.title", "ai.bc.changelog.1_0_0.body")
            .Build();
    }
}
