using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using AEAssist4.Framework.Log;
using Dalamud.Game;
using Dalamud.Hooking;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.MemApi.NetworkCapture;

/// <summary>仅限只读收包观测的 IPC 拦截器（显式不包含任何出站发包钩子或缓冲区写入，默认关闭）。</summary>
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Receive detour executes strictly on the game/framework thread with bounded stack/scratch copies.")]
internal sealed unsafe class ReadOnlyPacketInterceptor(
    IGameInteropProvider interop,
    ISigScanner? sigScanner = null) : IDisposable
{
    private const int MaxPayloadCopyBytes = 2048;

    private static readonly string[] FetchSignatures =
    [
        "E8 ?? ?? ?? ?? 84 C0 0F 85 ?? ?? ?? ?? 48 8D 4C 24 ?? FF 15",
        "E8 ?? ?? ?? ?? 84 C0 0F 85 ?? ?? ?? ?? 44 0F B6 64 24",
    ];

    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    private struct ReceivedIpcPacket
    {
        [FieldOffset(0x20)] public uint SourceActor;
        [FieldOffset(0x24)] public uint TargetActor;
        [FieldOffset(0x30)] public ulong PacketSize;
        [FieldOffset(0x38)] public IpcHeader* PacketData;
    }

    [StructLayout(LayoutKind.Explicit, Pack = 1)]
    private struct ReceivedPacket
    {
        [FieldOffset(0x10)] public ReceivedIpcPacket* Ipc;
        [FieldOffset(0x18)] public long SendTimestamp;
    }

    private delegate bool FetchReceivedPacketDelegate(void* self, ReceivedPacket* outData);

    private readonly byte[] _payloadScratch = new byte[MaxPayloadCopyBytes];
    private Hook<FetchReceivedPacketDelegate>? _fetchHook;
    private ReadOnlyOpcodeMap? _opcodeMap;
    private bool _active;
    private bool _warnedUnavailable;

    /// <summary>只读收包采集当前是否处于启用状态。</summary>
    public bool IsActive => _active && _fetchHook?.IsEnabled == true;

    /// <summary>当前生效的操作码映射表（扫描失败时为 null）。</summary>
    public ReadOnlyOpcodeMap? OpcodeMap => _opcodeMap;

    /// <summary>收包观测事件（回调中传入的 payload 为只读复制切片，不可写回游戏内存）。</summary>
    public event Action<DateTime, uint, uint, ushort, uint, CombatIpcPacketId, ReadOnlySpan<byte>>? ServerIpcReceived;

    /// <summary>按配置开关启停只读收包钩子；默认关闭且绝不安装任何出站钩子。</summary>
    public void SetEnabled(bool enabled)
    {
        if (!enabled)
        {
            _active = false;
            if (_fetchHook is { IsEnabled: true })
                _fetchHook.Disable();
            return;
        }

        if (_fetchHook is null)
            TryInstallHook();

        if (_fetchHook is null)
            return;

        if (_opcodeMap is null && ReadOnlyOpcodeMap.TryScan(sigScanner, out var scanned))
            _opcodeMap = scanned;

        _active = true;
        if (!_fetchHook.IsEnabled)
            _fetchHook.Enable();
    }

    public void Dispose()
    {
        _active = false;
        var hook = Interlocked.Exchange(ref _fetchHook, null);
        hook?.Dispose();
    }

    private void TryInstallHook()
    {
        if (!OperatingSystem.IsWindows())
            return;

        try
        {
            var scanner = sigScanner ?? new SigScanner();
            nint targetAddress = 0;
            for (var i = 0; i < FetchSignatures.Length; i++)
            {
                if (scanner.TryScanText(FetchSignatures[i], out var addr)
                    && addr != 0
                    && NativeCaptureMemory.IsExecutable(addr))
                {
                    targetAddress = addr;
                    break;
                }
            }

            if (targetAddress == 0)
            {
                WarnOnceUnavailable("FetchReceivedPacket signature not found.");
                return;
            }

            var hook = interop.HookFromAddress<FetchReceivedPacketDelegate>(targetAddress, OnFetchReceivedPacket);
            Volatile.Write(ref _fetchHook, hook);
        }
        catch (Exception ex)
        {
            WarnOnceUnavailable($"Read-only packet capture unavailable: {ex.Message}");
        }
    }

    private bool OnFetchReceivedPacket(void* self, ReceivedPacket* outData)
    {
        var hook = Volatile.Read(ref _fetchHook);
        if (hook is null)
            return false;

        var result = hook.Original(self, outData);
        if (!_active || !result || outData == null)
            return result;

        try
        {
            Span<ReceivedPacket> pktCopy = stackalloc ReceivedPacket[1];
            if (!NativeCaptureMemory.TryCopy(outData, pktCopy) || pktCopy[0].Ipc == null)
                return result;

            Span<ReceivedIpcPacket> ipcCopy = stackalloc ReceivedIpcPacket[1];
            if (!NativeCaptureMemory.TryCopy(pktCopy[0].Ipc, ipcCopy) || ipcCopy[0].PacketData == null)
                return result;

            var ipc = ipcCopy[0];
            var headerSize = (ulong)sizeof(IpcHeader);
            if (ipc.PacketSize < headerSize)
                return result;

            Span<IpcHeader> headerCopy = stackalloc IpcHeader[1];
            if (!NativeCaptureMemory.TryCopy(ipc.PacketData, headerCopy))
                return result;

            var header = headerCopy[0];
            var payloadSize = (int)Math.Min(ipc.PacketSize - headerSize, MaxPayloadCopyBytes);
            ReadOnlySpan<byte> payload = [];
            if (payloadSize > 0)
            {
                var dest = _payloadScratch.AsSpan(0, payloadSize);
                if (!NativeCaptureMemory.TryCopy((byte*)(ipc.PacketData + 1), dest))
                    return result;
                payload = dest;
            }

            var packetId = _opcodeMap?.GetPacketId(header.MessageType) ?? CombatIpcPacketId.Unknown;
            CombatIpcDecoder.EmitDiagnostic(
                packetId, ipc.SourceActor, ipc.TargetActor, header.MessageType, header.Epoch, payload);

            var handler = ServerIpcReceived;
            if (handler is not null)
            {
                var ts = DateTimeOffset.FromUnixTimeMilliseconds(pktCopy[0].SendTimestamp).UtcDateTime;
                handler(ts, ipc.SourceActor, ipc.TargetActor, header.MessageType, header.Epoch, packetId, payload);
            }
        }
        catch (Exception ex)
        {
            WarnOnceUnavailable($"Read-only packet capture runtime error: {ex.Message}");
        }

        return result;
    }

    private void WarnOnceUnavailable(string message)
    {
        if (_warnedUnavailable)
            return;
        _warnedUnavailable = true;
        CoreLogger.Warning(message);
    }
}
