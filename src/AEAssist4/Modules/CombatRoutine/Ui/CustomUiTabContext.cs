using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Ui;

// 交给 ACR 自定义 tab 的绘制上下文：代查本地化文案，并挂载受控的宿主全局开关门面。
internal sealed class CustomUiTabContext(
    IHostCombatControls? hostControls = null,
    IHostHotkeyBindings? hotkeyBindings = null,
    IHostMechanicsControls? mechanicsControls = null) : ICustomUiTabContext
{
    public IHostCombatControls HostControls { get; } = hostControls ?? UnavailableHostCombatControls.Instance;
    public IHostHotkeyBindings HotkeyBindings { get; } = hotkeyBindings ?? UnavailableHostHotkeyBindings.Instance;
    public IHostMechanicsControls MechanicsControls { get; } = mechanicsControls ?? UnavailableHostMechanicsControls.Instance;

    // 词条查不到时 App.Loc 原样返回 id，与契约里写的回退一致。
    public string Resolve(string textId) => App.Loc(textId);

    public string Resolve(string textId, params object?[] args) => App.Loc(textId, args);
}
