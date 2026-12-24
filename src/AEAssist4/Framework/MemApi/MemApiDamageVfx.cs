using System.Diagnostics.CodeAnalysis;
using System.Text;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;
using GameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace AEAssist4.Framework.MemApi;

// 在游戏线程观察角色特效创建。只复制路径和对象标识，所有机制判断都在宿主帧上完成。
[Service(typeof(IMemApiDamageVfx))]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Guards the bounded pending VFX queue against off-thread Stop/Dispose while the game-thread hook enqueues.")]
internal sealed unsafe class MemApiDamageVfx(
    IGameInteropProvider interop,
    IFramework framework,
    IObjectTable objects,
    IClock clock,
    OnlineDataCenter? onlineData = null)
    : IMemApiDamageVfx, IDisposable
{
    private const int Capacity = 128;
    private const int MaxPathBytes = 256;
    private const int PageSize = 4096;
    // RotationSolverReborn ActorVfxCreate；国服客户端 2026.11.03 的 .text 中唯一命中。
    private const string ActorVfxCreateSignature = "40 53 55 56 57 48 81 EC ?? ?? ?? ?? 0F 29 B4 24 ?? ?? ?? ?? 48 8B 05 ?? ?? ?? ?? 48 33 C4 48 89 84 24 ?? ?? ?? ?? 0F B6 AC 24 ?? ?? ?? ?? 0F 28 F3 49 8B F8";
    private readonly Lock _pendingLock = new();
    private readonly Queue<DamageVfxObservation> _pending = new(Capacity);
    private Hook<ActorVfxCreate>? _hook;
    private bool _startAttempted;
    private volatile bool _captureActive;
    private bool _loggedCaptureFailure;

    // Windows x64 ABI：标志位由原生函数按 8 位读取，第六个参数宽 16 位。
    private delegate nint ActorVfxCreate(byte* path, nint target, nint source, float scale, byte flags, ushort effect, byte variant);

    public void SetCaptureActive(bool active)
    {
        if (active && !_startAttempted)
        {
            _startAttempted = true;
            Hook<ActorVfxCreate>? created = null;
            try
            {
                created = interop.HookFromSignature<ActorVfxCreate>(ActorVfxCreateSignature, Observe);
                if (!NativeCaptureMemory.IsExecutable(created.Address))
                    throw new InvalidOperationException("The actor VFX creation address is not executable.");
                Volatile.Write(ref _hook, created);
                created.Enable();
            }
            catch (Exception exception)
            {
                if (created is not null)
                {
                    Interlocked.CompareExchange(ref _hook, null, created);
                    created.Dispose();
                }
                CoreLogger.Warning($"Damage VFX capture unavailable: {exception.Message}");
            }
        }

        _captureActive = active && Volatile.Read(ref _hook) is not null;
        if (!_captureActive)
        {
            lock (_pendingLock)
                _pending.Clear();
        }
    }

    public bool TryRead(out DamageVfxObservation observation)
    {
        lock (_pendingLock)
            return _pending.TryDequeue(out observation);
    }

    public void Dispose()
    {
        _captureActive = false;
        Interlocked.Exchange(ref _hook, null)?.Dispose();
        lock (_pendingLock)
            _pending.Clear();
    }

    private nint Observe(byte* path, nint target, nint source, float scale, byte flags, ushort effect, byte variant)
    {
        var hook = Volatile.Read(ref _hook);
        if (hook is null)
            return 0;
        var original = hook.Original;
        if (framework.IsInFrameworkUpdateThread && _captureActive && target != 0)
            Capture(path, target);
        return original(path, target, source, scale, flags, effect, variant);
    }

    private void Capture(byte* path, nint target)
    {
        try
        {
            Span<byte> bytes = stackalloc byte[MaxPathBytes];
            if (!TryCopyCString(path, bytes, out var length) || length <= 4)
                return;

            var pathBytes = bytes[..length];
            if (!(pathBytes.StartsWith("vfx/"u8) || pathBytes.StartsWith("VFX/"u8)))
                return;

            // 先按 UTF-8/ASCII 字节前缀过滤，未命中已知伤害标记时不分配托管 string。
            if (onlineData is not null && !onlineData.MatchesAnyDamageVfx(pathBytes))
                return;

            Span<GameObject> actor = stackalloc GameObject[1];
            if (!NativeCaptureMemory.TryCopy((GameObject*)target, actor)
                || actor[0].ObjectIndex >= objects.Length
                || objects[actor[0].ObjectIndex] is not IBattleChara battle || battle.Address != target
                // 战斗帧的 ObjectId 使用 EntityId。
                || battle.EntityId is not (> 0 and not 0xE0000000 and var targetId))
                return;

            lock (_pendingLock)
            {
                if (_pending.Count == Capacity)
                    _pending.Dequeue();
                _pending.Enqueue(new(targetId, Encoding.ASCII.GetString(pathBytes), clock.ElapsedMs));
            }
        }
        catch (Exception exception)
        {
            if (!_loggedCaptureFailure)
            {
                _loggedCaptureFailure = true;
                CoreLogger.Warning($"Damage VFX capture failed: {exception.Message}");
            }
        }
    }

    // 分段读取至 4KB 页尾，避免短路径紧邻未提交页时固定 256 字节 ReadProcessMemory 跨页失败。
    private static bool TryCopyCString(byte* source, Span<byte> destination, out int length)
    {
        length = 0;
        if (source == null || destination.IsEmpty)
            return false;

        var offsetInPage = (int)((nuint)source & (PageSize - 1));
        var firstChunk = Math.Min(destination.Length, PageSize - offsetInPage);
        if (!NativeCaptureMemory.TryCopy(source, destination[..firstChunk]))
            return false;

        var nul = destination[..firstChunk].IndexOf((byte)0);
        if (nul >= 0)
        {
            length = nul;
            return true;
        }

        if (firstChunk == destination.Length)
            return false;

        var remainder = destination[firstChunk..];
        if (!NativeCaptureMemory.TryCopy(source + firstChunk, remainder))
            return false;

        nul = remainder.IndexOf((byte)0);
        if (nul < 0)
            return false;

        length = firstChunk + nul;
        return true;
    }
}
