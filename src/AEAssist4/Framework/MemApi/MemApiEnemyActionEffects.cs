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
internal sealed unsafe class MemApiEnemyActionEffects(
    IGameInteropProvider interop,
    IClock clock,
    IObjectTable? objectTable = null,
    IFramework? framework = null)
    : IMemApiEnemyActionEffects, IDisposable
{
    private const int MinTargets = 4;
    private const int MaxTargets = 32;
    private const int MaxDamageSamples = 256;
    private const byte DamageEffect = 3;
    private const byte BlockedDamageEffect = 5;
    private const byte ParriedDamageEffect = 6;
    private const byte AbsorbedDamageFlags = 6;
    private const byte EffectAtSource = 0x80;
    private const byte HighDamageFlag = 0x40;
    private readonly Channel<EnemyActionEffect> _pending = Channel.CreateBounded<EnemyActionEffect>(
        new BoundedChannelOptions(64) { FullMode = BoundedChannelFullMode.DropOldest });
    private readonly Channel<EnemyActionDamage> _pendingDamage = Channel.CreateBounded<EnemyActionDamage>(
        new BoundedChannelOptions(MaxDamageSamples) { FullMode = BoundedChannelFullMode.DropOldest });
    private Hook<ActionEffectHandler.Delegates.Receive>? _hook;
    private ActionEffectObserver? _eventObserver;
    private volatile bool _aoeStarted;
    private volatile bool _damageStarted;
    private volatile bool _captureActive;
    private volatile bool _damageCaptureActive;

    internal delegate void ActionEffectObserver(uint source, Character* caster, Vector3* position,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targets);

    public bool CaptureActive { set => _captureActive = value; }

    public bool DamageSamplingActive { set => _damageCaptureActive = value; }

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

    public string? StartDamageSampling()
    {
        if (_damageStarted)
            return null;

        _damageStarted = true;
        var error = EnsureHookInstalled();
        if (error is not null)
            _damageStarted = false;
        return error;
    }

    public void StopDamageSampling()
    {
        _damageStarted = false;
        _damageCaptureActive = false;
        ReleaseHookIfUnused();
        while (_pendingDamage.Reader.TryRead(out _)) { }
    }

    public bool TryReadDamage(out EnemyActionDamage damage) => _pendingDamage.Reader.TryRead(out damage);

    internal string? RegisterEventObserver(ActionEffectObserver? observer)
    {
        if (observer is not null)
        {
            // 先确保钩子就绪再发布观察者引用，避免回调看到半初始化状态。
            var error = EnsureHookInstalled();
            if (error is not null)
                return error;
            Volatile.Write(ref _eventObserver, observer);
            return null;
        }

        Volatile.Write(ref _eventObserver, null);
        ReleaseHookIfUnused();
        return null;
    }

    internal void ForwardActionEffectForTests(uint source, Character* caster, Vector3* position,
        ActionEffectHandler.Header* header, ActionEffectHandler.TargetEffects* effects, GameObjectId* targets)
    {
        if (_aoeStarted && _captureActive && TryReadDamagedTargets(source, header, effects, targets, clock.ElapsedMs, out var result))
            _pending.Writer.TryWrite(result);
        if (_damageStarted && _damageCaptureActive && LocalPlayerId() is { } localPlayerId
            && TryReadDamageHits(source, header, effects, targets, clock.ElapsedMs, localPlayerId, LocalPlayerShieldPercent(), out var damage))
            _pendingDamage.Writer.TryWrite(damage);

        Volatile.Read(ref _eventObserver)?.Invoke(source, caster, position, header, effects, targets);
    }

    private string? EnsureHookInstalled()
    {
        if (Volatile.Read(ref _hook) is not null)
            return null;

        var address = (nint)ActionEffectHandler.MemberFunctionPointers.Receive;
        if (sizeof(ActionEffectHandler.Header) != 0x28 || sizeof(ActionEffectHandler.TargetEffects) != 64 || sizeof(GameObjectId) != 8
            || !NativeCaptureMemory.IsExecutable(address))
            return "The installed action effect handler is unavailable or has an unsupported layout.";
        Hook<ActionEffectHandler.Delegates.Receive>? created = null;
        try
        {
            created = interop.HookFromAddress<ActionEffectHandler.Delegates.Receive>(address, Receive);
            if (Interlocked.CompareExchange(ref _hook, created, null) is not null)
            {
                created.Dispose();
                return null;
            }
            created.Enable();
            return null;
        }
        catch (Exception exception)
        {
            // 安装/启用中途失败：先摘除引用再释放半成品钩子。
            if (created is not null)
            {
                Interlocked.CompareExchange(ref _hook, null, created);
                created.Dispose();
            }
            return exception.Message;
        }
    }

    private void ReleaseHookIfUnused()
    {
        if (_aoeStarted || _damageStarted || Volatile.Read(ref _eventObserver) is not null)
            return;

        Interlocked.Exchange(ref _hook, null)?.Dispose();
    }

    public bool TryRead(out EnemyActionEffect effect) => _pending.Reader.TryRead(out effect);

    public void Dispose()
    {
        _aoeStarted = false;
        _damageStarted = false;
        _captureActive = false;
        _damageCaptureActive = false;
        Volatile.Write(ref _eventObserver, null);
        ReleaseHookIfUnused();
        while (_pending.Reader.TryRead(out _)) { }
        while (_pendingDamage.Reader.TryRead(out _)) { }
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
            if (framework is null || framework.IsInFrameworkUpdateThread)
            {
                if (_aoeStarted && _captureActive && TryReadDamagedTargets(source, header, effects, targets, clock.ElapsedMs, out var result))
                    _pending.Writer.TryWrite(result);
                if (_damageStarted && _damageCaptureActive && LocalPlayerId() is { } localPlayerId
                    && TryReadDamageHits(source, header, effects, targets, clock.ElapsedMs, localPlayerId, LocalPlayerShieldPercent(), out var damage))
                    _pendingDamage.Writer.TryWrite(damage);
                Volatile.Read(ref _eventObserver)?.Invoke(source, caster, position, header, effects, targets);
            }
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
                    && (DecodeDamage(in effect) > 0 || (effect.Param0 & AbsorbedDamageFlags) == AbsorbedDamageFlags))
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

    private uint LocalPlayerId() => objectTable?.LocalPlayer?.EntityId ?? 0;

    private byte LocalPlayerShieldPercent() => objectTable?.LocalPlayer?.ShieldPercentage ?? 0;

    // Value 只有 16 位；>= 65536 的伤害会置位 Param4 的 0x40 并把高 8 位放进 Param3。
    internal static uint DecodeDamage(in ActionEffectHandler.Effect effect) =>
        effect.Value + ((effect.Param4 & HighDamageFlag) != 0 ? (uint)effect.Param3 << 16 : 0u);

    internal static bool TryReadDamageHits(uint source, ActionEffectHandler.Header* header,
        ActionEffectHandler.TargetEffects* effects, GameObjectId* targets, long receivedAtMs, uint targetObjectId,
        byte preHitShieldPercent, out EnemyActionDamage result)
    {
        result = default;
        if (source == 0 || targetObjectId == 0)
            return false;
        Span<ActionEffectHandler.Header> headerCopy = stackalloc ActionEffectHandler.Header[1];
        if (!NativeCaptureMemory.TryCopy(header, headerCopy)
            || headerCopy[0] is not { ActionType: (byte)ActionType.Action, ActionId: > 0, NumTargets: >= 1 and <= MaxTargets } action)
            return false;

        Span<ActionEffectHandler.TargetEffects> effectCopy = stackalloc ActionEffectHandler.TargetEffects[action.NumTargets];
        Span<ulong> targetIds = stackalloc ulong[action.NumTargets];
        if (!NativeCaptureMemory.TryCopy(effects, effectCopy) || !NativeCaptureMemory.TryCopy((ulong*)targets, targetIds))
            return false;

        for (var i = 0; i < targetIds.Length; i++)
        {
            if (targetIds[i] != targetObjectId)
                continue;
            uint amount = 0;
            var absorbed = false;
            var blocked = false;
            var parried = false;
            var saw = false;
            foreach (ref readonly var effect in effectCopy[i].Effects)
            {
                if ((effect.Param4 & EffectAtSource) != 0)
                    continue;
                switch (effect.Type)
                {
                    case DamageEffect:
                        saw = true;
                        if ((effect.Param0 & AbsorbedDamageFlags) == AbsorbedDamageFlags)
                            absorbed = true;
                        else
                            amount += DecodeDamage(in effect);
                        break;
                    case BlockedDamageEffect:
                        saw = true;
                        blocked = true;
                        break;
                    case ParriedDamageEffect:
                        saw = true;
                        parried = true;
                        break;
                }
            }
            if (!saw || (amount == 0 && !absorbed && !blocked && !parried))
                return false;

            result = new(source, action.ActionId, receivedAtMs, targetObjectId, amount, absorbed, blocked, parried, preHitShieldPercent);
            return true;
        }
        return false;
    }
}
