using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Windows;

namespace AEAssist4.CombatRoutine.Ui;

// 绑定派发器接口：将 UI 交互、热键或时间轴触发的绑定与优先请求统一路由到当前活跃的 ACR 会话。
public interface IBindingDispatcher
{
    /// <summary>派发一个绑定。<paramref name="invokerKey"/> 是触发它的把手名（热键 key 等），只用于诊断来源；不传时按绑定名记。</summary>
    BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null);
    /// <summary>派发一个绑定并附带可选命令参数。</summary>
    BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
        => Dispatch(binding, sessionKey, invokerKey);
    BindingDispatchResult Dispatch(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey, PackageSessionKey? sessionKey = null) => new(BindingDispatchOutcome.Unavailable);
    /// <summary>派发用户自定义技能热键。</summary>
    BindingDispatchResult Dispatch(CustomHotkeyDefinition hotkey, PackageSessionKey? sessionKey = null) => new(BindingDispatchOutcome.Unavailable);
}
