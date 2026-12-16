using System.Numerics;
using System.Threading.Channels;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

using System.Diagnostics.CodeAnalysis;
namespace AEAssist4.Framework.MemApi;

// 只截取同一次结算的伤害目标 ID；敌我、小队和读条关联在纯值帧上判断。
[Service(typeof(IMemApiEnemyActionEffects))]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "The hook runs on the game thread, which is the framework thread; the channel is a same-thread ring buffer.")]
internal sealed unsafe class MemApiEnemyActionEffects(IGameInteropProvider interop, IClock clock)
    : IMemApiEnemyActionEffects, IDisposable
{
    private const int MinTargets = 4;
    private const int MaxTargets = 32;
    private const byte DamageEffect = 3;
    private const byte BlockedDamageEffect = 5;
    private const byte ParriedDamageEffect = 6;
    private const byte AbsorbedDamageFlags = 6;
    private const byte EffectAtSource = 0x80;
    private readonly Channel<EnemyActionEffect> _pending = Channel.CreateBounded<EnemyActionEffect>(
        new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
    private Hook<ActionEffectHandler.Delegates.Receive>? _hook;
    private ActionEffectObserver? _eventObserver;
    private bool _aoeStarted;
    private volatile bool _captureActive;

    internal delegate void ActionEffectObserver(uint source, Character* caster, Vector3* position,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targets);

    public bool CaptureActive { set => _captureActive = value; }

    internal bool IsHookActive => Volatile.Read(ref _hook) is not null;

    public string? Start()
    {
        if (_aoeStarted)
            return null;

        _aoeStarted = true;
        var error = EnsureHookInstalled();
        if (error is not null)
            _aoeStarted = false;
        return error;
    }

    public void Stop()
    {
        _aoeStarted = false;
        _captureActive = false;
        ReleaseHookIfUnused();
        while (_pending.Reader.TryRead(out _)) { }
    }

    internal string? RegisterEventObserver(ActionEffectObserver? observer)
    {
        Volatile.Write(ref _eventObserver, observer);
        if (observer is not null)
        {
            var error = EnsureHookInstalled();
            if (error is not null)
                Volatile.Write(ref _eventObserver, null);
            return error;
        }

        ReleaseHookIfUnused();
        return null;
    }

    internal void ForwardActionEffectForTests(uint source, Character* caster, Vector3* position,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        if (_aoeStarted && _captureActive && TryReadDamagedTargets(source, header, effects, targets, clock.ElapsedMs, out var result))
            _pending.Writer.TryWrite(result);

        Volatile.Read(ref _eventObserver)?.Invoke(source, caster, position, header, effects, targets);
    }

    private string? EnsureHookInstalled()
    {
        if (_hook is not null)
            return null;

        var address = (nint)ActionEffectHandler.MemberFunctionPointers.Receive;
        if (sizeof(ActionEffectHandler.Header) != 0x28 || sizeof(ActionEffectHandler.TargetEffects) != 64 || sizeof(GameObjectId) != 8
            || !NativeCaptureMemory.IsExecutable(address))
            return "The installed action effect handler is unavailable or has an unsupported layout.";
        try
        {
            _hook = interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(address, Receive);
            _hook.Enable();
            return null;
        }
        catch (Exception exception)
        {
            ReleaseHookIfUnused();
            return exception.Message;
        }
    }

    private void ReleaseHookIfUnused()
    {
        if (_aoeStarted || Volatile.Read(ref _eventObserver) is not null)
            return;

        _hook?.Dispose();
        Volatile.Write(ref _hook, null);
    }

    public bool TryRead(out EnemyActionEffect effect) => _pending.Reader.TryRead(out effect);

    public void Dispose()
    {
        _aoeStarted = false;
        _captureActive = false;
        Volatile.Write(ref _eventObserver, null);
        ReleaseHookIfUnused();
        while (_pending.Reader.TryRead(out _)) { }
    }

    private void Receive(uint source, Character* caster, Vector3* position, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        var hook = Volatile.Read(ref _hook);
        if (hook is null)
            return;
        var original = hook.Original;
        try
        {
            if (_aoeStarted && _captureActive && TryReadDamagedTargets(source, header, effects, targets, clock.ElapsedMs, out var result))
                _pending.Writer.TryWrite(result);
            Volatile.Read(ref _eventObserver)?.Invoke(source, caster, position, header, effects, targets);
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Action effect capture failed: {exception.Message}");
        }
        finally
        {
            original(source, caster, position, header, effects, targets);
        }
    }

    internal static bool TryReadDamagedTargets(uint source, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targets, long receivedAtMs, out EnemyActionEffect result)
    {
        result = default;
        Span<ActionEffectHandler.Header> headerCopy = stackalloc ActionEffectHandler.Header[1];
        if (source == 0 || !NativeCaptureMemory.TryCopy(header, headerCopy)
            || headerCopy[0] is not { ActionType: (byte)ActionType.Action, ActionId: > 0, NumTargets: >= MinTargets and <= MaxTargets } action)
            return false;

        Span<ActionEffectHandler.TargetEffects> effectCopy = stackalloc ActionEffectHandler.TargetEffects[action.NumTargets];
        Span<ulong> targetIds = stackalloc ulong[action.NumTargets];
        if (!NativeCaptureMemory.TryCopy(effects, effectCopy) || !NativeCaptureMemory.TryCopy((ulong*)targets, targetIds))
            return false;

        Span<ulong> damaged = stackalloc ulong[MaxTargets];
        var count = 0;
        for (var i = 0; i < targetIds.Length; i++)
        {
            if (targetIds[i] == 0 || damaged[..count].Contains(targetIds[i]))
                continue;
            foreach (ref readonly var effect in effectCopy[i].Effects)
                if ((effect.Param4 & EffectAtSource) == 0 && effect.Type is DamageEffect or BlockedDamageEffect or ParriedDamageEffect
                    && (effect.Value > 0 || (effect.Param0 & AbsorbedDamageFlags) == AbsorbedDamageFlags))
                {
                    damaged[count++] = targetIds[i];
                    break;
                }
        }
        if (count < MinTargets)
            return false;

        result = new(source, action.ActionId, receivedAtMs, damaged[..count].ToArray());
        return true;
    }
}
