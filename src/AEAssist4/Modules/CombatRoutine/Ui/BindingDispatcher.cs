using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine.Ui;

// 绑定派发接口：把命令/偏好（mutation）/优先级请求派发给调度服务。
// 绑定（命令/偏好/优先级请求）派发结果的类别。
public enum BindingDispatchOutcome : byte
{
    /// <summary>已成功派发。</summary>
    Accepted,
    /// <summary>业务上被拒绝（如当前状态不允许）。</summary>
    Rejected,
    /// <summary>当前无可用会话或能力不可用，无法派发。</summary>
    Unavailable
}

// 绑定派发的纯值结果。
public readonly record struct BindingDispatchResult(
    // 派发结果类别。
    BindingDispatchOutcome Outcome)
{
    /// <summary>是否已接受派发。</summary>
    public bool Accepted => Outcome == BindingDispatchOutcome.Accepted;
}

// 绑定派发实现：把命令/偏好/优先级请求派发给调度服务。
[Service(typeof(IBindingDispatcher))]
public sealed class BindingDispatcher(ICombatRoutineService combatRoutine, IRotationUiService ui) : IBindingDispatcher
{
    public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
        => Dispatch(binding, sessionKey, invokerKey, null);

    public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
    {
        var current = ui.Current;
        // 传了 key 就要求派发对象仍是那次加载，防的是"绑定的按钮指向已被重载替换掉的会话"。
        if (current is null || sessionKey is { } key && current.SessionKey != key)
            return new(BindingDispatchOutcome.Unavailable);
        if (binding.Kind == BindingKind.PriorityRequest)
        {
            var requests = current.Definition.PriorityRequests;
            for (var i = 0; i < requests.Count; i++)
            {
                if (string.Equals(requests[i].SourceKey, binding.Name, StringComparison.Ordinal))
                    return Dispatch(requests[i], InvocationKind.PriorityRequestSource, invokerKey ?? binding.Name, sessionKey);
            }
            return new(BindingDispatchOutcome.Rejected);
        }

        var accepted = binding.Kind switch
        {
            BindingKind.Command => combatRoutine.InvokeNamedCommand(binding.Name, invokerKey, arguments),
            BindingKind.Mutation when FrameworkBurst.IsMutation(binding.Name) =>
                SetBurstEnabled(binding.Name == FrameworkBurst.Enable),
            BindingKind.Mutation when FrameworkInterrupt.IsMutation(binding.Name) =>
                SetAutoInterruptEnabled(binding.Name == FrameworkInterrupt.Enable),
            BindingKind.Mutation when FrameworkAoe.IsMutation(binding.Name) =>
                SetAoeEnabled(binding.Name == FrameworkAoe.Enable),
            // 偏好：写一个已声明的设置值。哪一步做什么由 ACR 读设置后自己决定，派发方不再往下管。
            BindingKind.Mutation => current.ApplyMutation(binding.Name),
            // 预设：写一组已声明的设置值。和偏好档走同一条写入路径，只是逐条应用。
            BindingKind.Preset => current.ApplyPreset(binding.Name),
            _ => false
        };
        return new(accepted ? BindingDispatchOutcome.Accepted : BindingDispatchOutcome.Rejected);
    }

    private bool SetBurstEnabled(bool enabled)
    {
        combatRoutine.IsBurstEnabled = enabled;
        return true;
    }

    private bool SetAutoInterruptEnabled(bool enabled)
    {
        combatRoutine.IsAutoInterruptEnabled = enabled;
        return true;
    }

    private bool SetAoeEnabled(bool enabled)
    {
        combatRoutine.IsAoeEnabled = enabled;
        return true;
    }

    public BindingDispatchResult Dispatch(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey, PackageSessionKey? sessionKey = null)
    {
        var current = ui.Current;
        if (current is null || sessionKey is { } key && current.SessionKey != key) return new(BindingDispatchOutcome.Unavailable);
        var result = combatRoutine.SubmitPriorityRequest(template, sourceKind, sourceKey);
        return new(result.Outcome switch { PriorityRequestSubmitOutcome.Accepted => BindingDispatchOutcome.Accepted, PriorityRequestSubmitOutcome.Rejected => BindingDispatchOutcome.Rejected, _ => BindingDispatchOutcome.Unavailable });
    }

    public BindingDispatchResult Dispatch(CustomHotkeyDefinition hotkey, PackageSessionKey? sessionKey = null)
    {
        var current = ui.Current;
        if (current is null || sessionKey is { } key && current.SessionKey != key)
            return new(BindingDispatchOutcome.Unavailable);
        var result = combatRoutine.SubmitCustomHotkeyAction(hotkey);
        return new(result.Outcome switch
        {
            PriorityRequestSubmitOutcome.Accepted => BindingDispatchOutcome.Accepted,
            PriorityRequestSubmitOutcome.Rejected => BindingDispatchOutcome.Rejected,
            _ => BindingDispatchOutcome.Unavailable,
        });
    }
}
