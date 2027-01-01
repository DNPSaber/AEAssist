using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Ui;

// 交给 ACR 独立面板的绘制上下文：提供只读文案解析、弹出态标记及受控的宿主全局开关门面。
internal sealed class AcrPanelContext(
    bool isPoppedOut,
    IHostCombatControls? hostControls = null,
    IHostHotkeyBindings? hotkeyBindings = null,
    IHostMechanicsControls? mechanicsControls = null) : IAcrPanelContext
{
    public bool IsPoppedOut { get; } = isPoppedOut;

    public IHostCombatControls HostControls { get; } = hostControls ?? UnavailableHostCombatControls.Instance;
    public IHostHotkeyBindings HotkeyBindings { get; } = hotkeyBindings ?? UnavailableHostHotkeyBindings.Instance;
    public IHostMechanicsControls MechanicsControls { get; } = mechanicsControls ?? UnavailableHostMechanicsControls.Instance;

    public string Resolve(string textId) => App.Loc(textId);

    public string Resolve(string textId, params object?[] args) => App.Loc(textId, args);
}
