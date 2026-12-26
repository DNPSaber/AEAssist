using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 近战前瞻身位计划发布器：延迟解析宿主 <see cref="IMeleePositionalPlanChannel"/>（未注册时安全空降级），
/// 在每帧 <c>OnUpdate</c> 零堆分配发布 4 步 <see cref="MeleePositionalPlan"/> 并在退场/停用时清空。
/// </summary>
public sealed class MeleePositionalPlanPublisher
{
    private readonly Func<ICombatRoutineHostAbilities?>? _hostProvider;
    private ICombatRoutineHostAbilities? _host;
    private IMeleePositionalPlanChannel? _channel;
    private bool _resolved;

    /// <summary>使用宿主能力提供委托构造发布器，支持 <c>Start</c> 晚于构造时的延迟解析。</summary>
    public MeleePositionalPlanPublisher(Func<ICombatRoutineHostAbilities?> hostProvider)
    {
        _hostProvider = hostProvider;
    }

    /// <summary>直接绑定宿主能力实例构造发布器（可为 null，未注册通道时安全空操作）。</summary>
    public MeleePositionalPlanPublisher(ICombatRoutineHostAbilities? host = null)
    {
        _host = host;
    }

    /// <summary>直接绑定已知的身位计划通道实例（供单测或自定义宿主直连）。</summary>
    public MeleePositionalPlanPublisher(IMeleePositionalPlanChannel? channel)
    {
        _channel = channel;
        _resolved = true;
    }

    /// <summary>重新绑定宿主能力实例并重置通道解析缓存。</summary>
    public void AttachHost(ICombatRoutineHostAbilities? host)
    {
        _host = host;
        _channel = null;
        _resolved = false;
    }

    /// <summary>向宿主通道发布本帧最新 4 步近战身位计划；通道不可用时零开销空操作。</summary>
    public void Publish(in MeleePositionalPlan plan)
    {
        var channel = ResolveChannel();
        if (channel is not null)
            channel.Publish(in plan);
    }

    /// <summary>清空宿主通道中的近战身位计划（用于进退场、停用或脱战复位）。</summary>
    public void Clear()
    {
        var channel = ResolveChannel();
        if (channel is not null)
            channel.Clear();
    }

    private IMeleePositionalPlanChannel? ResolveChannel()
    {
        if (_resolved)
            return _channel;

        var host = _host ?? _hostProvider?.Invoke();
        if (host is null)
            return null;

        _host = host;
        _channel = host.Services.Get<IMeleePositionalPlanChannel>();
        _resolved = true;
        return _channel;
    }
}
