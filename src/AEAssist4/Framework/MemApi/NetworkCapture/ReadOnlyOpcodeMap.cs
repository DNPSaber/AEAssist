using System.Buffers.Binary;
using AEAssist4.Framework.Log;
using Dalamud.Game;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.MemApi.NetworkCapture;

/// <summary>只读网络消息操作码映射器（通过虚表分派跳转表安全扫描，版本漂移时静默降级而不抛异常）。</summary>
internal sealed unsafe class ReadOnlyOpcodeMap
{
    private const string DispatchSwitchSignature =
        "49 8B 40 10 4C 8B 50 38 41 0F B7 42 02 83 C0 ?? 3D ?? ?? ?? ?? 0F 87 ?? ?? ?? ?? 4C 8D 1D ?? ?? ?? ?? 48 98 45 8B 8C 83 ?? ?? ?? ??";

    private const int MinCaseOffset = 15;
    private const int JumpTableSizeOffset = 17;
    private const int DefaultAddrRvaOffset = 23;
    private const int ImageBaseRvaOffset = 30;
    private const int JumpTableRvaOffset = 40;
    private const int MaxJumpTableEntries = 4096;
    private const int MaxOpcodeValue = 0xFFFF;
    private const int MaxPacketId = 2048;
    private const int MaxVtableOffset = 0x4000;

    // mov rax, [rcx]; lea r9, [r10+10h]; jmp qword ptr [rax+vfoff]
    private static ReadOnlySpan<byte> BodyPrefix => [0x48, 0x8B, 0x01, 0x4D, 0x8D, 0x4A, 0x10, 0x48, 0xFF];

    private readonly List<int> _opcodeToId = [];
    private readonly List<int> _idToOpcode = [];

    /// <summary>是否已成功解析至少一条有效的操作码映射。</summary>
    public bool IsValid => _opcodeToId.Count > 0 && _idToOpcode.Count > 0;

    /// <summary>已映射的操作码数量。</summary>
    public int MappedCount { get; private set; }

    /// <summary>根据服务端操作码查询稳定索引；未映射时返回 <see cref="CombatIpcPacketId.Unknown"/>。</summary>
    public CombatIpcPacketId GetPacketId(int opcode) =>
        opcode >= 0 && opcode < _opcodeToId.Count && _opcodeToId[opcode] >= 0
            ? (CombatIpcPacketId)_opcodeToId[opcode]
            : CombatIpcPacketId.Unknown;

    /// <summary>根据稳定索引反查当前客户端的操作码；未映射时返回 -1。</summary>
    public int GetOpcode(CombatIpcPacketId id)
    {
        var index = (int)id;
        return index >= 0 && index < _idToOpcode.Count ? _idToOpcode[index] : -1;
    }

    /// <summary>尝试通过特征码扫描构建只读映射表；任何校验失败均安全返回 false。</summary>
    public static bool TryScan(ISigScanner? sigScanner, out ReadOnlyOpcodeMap map)
    {
        map = new ReadOnlyOpcodeMap();
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            var scanner = sigScanner ?? new SigScanner();
            if (!scanner.TryScanText(DispatchSwitchSignature, out var funcAddress) || funcAddress == 0)
                return false;

            if (!map.PopulateFromFunctionAddress(funcAddress))
            {
                map._opcodeToId.Clear();
                map._idToOpcode.Clear();
                map.MappedCount = 0;
                return false;
            }
            return map.IsValid;
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"ReadOnlyOpcodeMap scan skipped: {ex.Message}");
            return false;
        }
    }

    private bool PopulateFromFunctionAddress(nint funcAddress)
    {
        if (!NativeCaptureMemory.IsExecutable(funcAddress))
            return false;

        Span<byte> prologue = stackalloc byte[48];
        if (!NativeCaptureMemory.TryCopy((byte*)funcAddress, prologue))
            return false;

        var minCase = -(sbyte)prologue[MinCaseOffset];
        var rawMaxDelta = BinaryPrimitives.ReadInt32LittleEndian(prologue[JumpTableSizeOffset..]);
        if (rawMaxDelta < 0 || rawMaxDelta >= MaxJumpTableEntries)
            return false;

        var jumpTableSize = rawMaxDelta + 1;
        var defaultAddr = ResolveRel32(funcAddress, DefaultAddrRvaOffset, prologue);
        var imageBase = ResolveRel32(funcAddress, ImageBaseRvaOffset, prologue);
        if (imageBase == 0)
            return false;

        var jumpTableRva = BinaryPrimitives.ReadInt32LittleEndian(prologue[JumpTableRvaOffset..]);
        var jumpTableAddr = imageBase + jumpTableRva;
        if (jumpTableAddr <= 0)
            return false;

        var entries = new int[jumpTableSize];
        if (!NativeCaptureMemory.TryCopy((int*)jumpTableAddr, entries))
            return false;

        Span<byte> caseBody = stackalloc byte[16];
        for (var i = 0; i < jumpTableSize; i++)
        {
            var opcode = minCase + i;
            if (opcode is < 0 or > MaxOpcodeValue)
                continue;

            var bodyAddr = imageBase + entries[i];
            if (bodyAddr == 0 || bodyAddr == defaultAddr || !NativeCaptureMemory.IsExecutable(bodyAddr))
                continue;

            if (!NativeCaptureMemory.TryCopy((byte*)bodyAddr, caseBody))
                continue;

            var index = TryReadIndexForCaseBody(caseBody);
            if (index is < 0 or > MaxPacketId)
                continue;

            if (TryAddMapping(opcode, index))
                MappedCount++;
        }

        return MappedCount > 0;
    }

    internal static int TryReadIndexForCaseBody(ReadOnlySpan<byte> body)
    {
        var prefix = BodyPrefix;
        if (body.Length < prefix.Length + 2 || !body[..prefix.Length].SequenceEqual(prefix))
            return -1;

        var vtoff = body[prefix.Length] switch
        {
            0x60 => body[prefix.Length + 1],
            0xA0 when body.Length >= prefix.Length + 5 =>
                BinaryPrimitives.ReadInt32LittleEndian(body[(prefix.Length + 1)..]),
            _ => -1
        };

        if (vtoff < 0x10 || vtoff > MaxVtableOffset || (vtoff & 7) != 0)
            return -1;

        return (vtoff >> 3) - 2;
    }

    private static nint ResolveRel32(nint baseAddress, int offset, ReadOnlySpan<byte> code)
    {
        var rel = BinaryPrimitives.ReadInt32LittleEndian(code[offset..]);
        return baseAddress + offset + 4 + rel;
    }

    private bool TryAddMapping(int opcode, int id)
    {
        if (!TrySetEntry(_opcodeToId, opcode, id))
            return false;
        if (!TrySetEntry(_idToOpcode, id, opcode))
            return false;
        return true;
    }

    private static bool TrySetEntry(List<int> list, int index, int value)
    {
        if (list.Count <= index)
        {
            var needed = index + 1 - list.Count;
            for (var i = 0; i < needed; i++)
                list.Add(-1);
        }
        if (list[index] != -1)
            return false;

        list[index] = value;
        return true;
    }
}
