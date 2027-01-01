using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using NativeFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace AEAssist4.Framework.MemApi.NetworkCapture;

/// <summary>与战斗机制相关的服务端 IPC 稳定索引（对齐 BossModReborn <c>ServerIPC.PacketID</c>）。</summary>
internal enum CombatIpcPacketId
{
    Unknown = -1,
    RSVData = 128,
    StatusEffectList = 211,
    StatusEffectListEureka = 212,
    StatusEffectListBozja = 213,
    StatusEffectListForay3 = 214,
    StatusEffectListDouble = 215,
    EffectResult1 = 217,
    EffectResult4 = 218,
    EffectResult8 = 219,
    EffectResult16 = 220,
    EffectResultBasic1 = 222,
    EffectResultBasic4 = 223,
    EffectResultBasic8 = 224,
    EffectResultBasic16 = 225,
    EffectResultBasic32 = 226,
    EffectResultBasic64 = 227,
    ActorControl = 228,
    ActorControlSelf = 229,
    ActorControlTarget = 230,
    ActionEffect1 = 232,
    ActionEffect8 = 235,
    ActionEffect16 = 236,
    ActionEffect24 = 237,
    ActionEffect32 = 238,
    StatusEffectListPlayer = 241,
    StatusEffectListPlayerDouble = 242,
    ActorCast = 282,
    DirectorVars = 374,
    MapEffect1 = 407,
    MapEffect2 = 408,
    MapEffect3 = 409,
    MapEffect4 = 410,
    MapEffect5 = 411,
    MapEffect6 = 412,
    SystemLogMessage1 = 415,
    SystemLogMessage2 = 416,
    SystemLogMessage4 = 417,
    SystemLogMessage8 = 418,
    SystemLogMessage16 = 419,
    NpcYell = 455,
    PlayActionTimelineSync = 647,
}

/// <summary>服务端 IPC 包头只读布局。</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct IpcHeader
{
    public ushort Magic;
    public ushort MessageType;
    public uint Unknown1;
    public uint Unknown2;
    public uint Epoch;
}

/// <summary>只读的 7.2+ 动作/标点 ID 扰动字段快照。</summary>
internal readonly record struct IdScrambleSnapshot(
    uint GameSessionRandom,
    uint LastPacketRandom,
    uint Key0,
    uint Key1,
    uint Key2);

/// <summary>战斗机制相关服务端收包只读解码器（零写入、仅输出受限诊断记录）。</summary>
internal static unsafe class CombatIpcDecoder
{
    /// <summary>安全读取当前会话的只读 IDScramble 字段；不可读或脱离进程时返回 false。</summary>
    public static bool TryReadIdScramble(out IdScrambleSnapshot snapshot)
    {
        snapshot = default;
        try
        {
            var fw = NativeFramework.Instance();
            if (fw == null || fw->NetworkModuleProxy == null)
                return false;

            var receiver = fw->NetworkModuleProxy->ReceiverCallback;
            if (receiver == null)
                return false;

            snapshot = new IdScrambleSnapshot(
                receiver->GameSessionRandom,
                receiver->LastPacketRandom,
                receiver->Key0,
                receiver->Key1,
                receiver->Key2);
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    /// <summary>判断稳定索引是否属于需要诊断记录的战斗机制收包。</summary>
    public static bool IsMechanicsRelevant(CombatIpcPacketId id) => id is
        CombatIpcPacketId.ActorCast or
        CombatIpcPacketId.ActorControl or
        CombatIpcPacketId.ActorControlSelf or
        CombatIpcPacketId.ActorControlTarget or
        CombatIpcPacketId.MapEffect1 or
        CombatIpcPacketId.MapEffect2 or
        CombatIpcPacketId.MapEffect3 or
        CombatIpcPacketId.MapEffect4 or
        CombatIpcPacketId.MapEffect5 or
        CombatIpcPacketId.MapEffect6 or
        CombatIpcPacketId.ActionEffect1 or
        CombatIpcPacketId.ActionEffect8 or
        CombatIpcPacketId.ActionEffect16 or
        CombatIpcPacketId.ActionEffect24 or
        CombatIpcPacketId.ActionEffect32 or
        CombatIpcPacketId.EffectResult1 or
        CombatIpcPacketId.EffectResult4 or
        CombatIpcPacketId.EffectResult8 or
        CombatIpcPacketId.EffectResult16 or
        CombatIpcPacketId.EffectResultBasic1 or
        CombatIpcPacketId.EffectResultBasic4 or
        CombatIpcPacketId.EffectResultBasic8 or
        CombatIpcPacketId.EffectResultBasic16 or
        CombatIpcPacketId.EffectResultBasic32 or
        CombatIpcPacketId.EffectResultBasic64 or
        CombatIpcPacketId.StatusEffectList or
        CombatIpcPacketId.StatusEffectListEureka or
        CombatIpcPacketId.StatusEffectListBozja or
        CombatIpcPacketId.StatusEffectListForay3 or
        CombatIpcPacketId.StatusEffectListDouble or
        CombatIpcPacketId.StatusEffectListPlayer or
        CombatIpcPacketId.StatusEffectListPlayerDouble or
        CombatIpcPacketId.NpcYell or
        CombatIpcPacketId.SystemLogMessage1 or
        CombatIpcPacketId.SystemLogMessage2 or
        CombatIpcPacketId.SystemLogMessage4 or
        CombatIpcPacketId.SystemLogMessage8 or
        CombatIpcPacketId.SystemLogMessage16 or
        CombatIpcPacketId.PlayActionTimelineSync or
        CombatIpcPacketId.DirectorVars or
        CombatIpcPacketId.RSVData;

    /// <summary>尝试将一条机制相关收包格式化为紧凑只读诊断行。</summary>
    public static bool TryFormatDiagnosticRecord(
        CombatIpcPacketId id,
        uint sourceActor,
        uint targetActor,
        ushort opcode,
        uint epoch,
        ReadOnlySpan<byte> payload,
        out string record)
    {
        record = string.Empty;
        if (!IsMechanicsRelevant(id))
            return false;

        var detail = id switch
        {
            CombatIpcPacketId.ActorCast when payload.Length >= 0x10 =>
                $"spell={BinaryPrimitives.ReadUInt16LittleEndian(payload)} action={BinaryPrimitives.ReadUInt32LittleEndian(payload[4..])} cast={BinaryPrimitives.ReadSingleLittleEndian(payload[8..]):F2} target=0x{BinaryPrimitives.ReadUInt32LittleEndian(payload[12..]):X}",
            CombatIpcPacketId.ActorControl or CombatIpcPacketId.ActorControlSelf or CombatIpcPacketId.ActorControlTarget
                when payload.Length >= 0x10 =>
                $"cat={BinaryPrimitives.ReadUInt16LittleEndian(payload)} p1=0x{BinaryPrimitives.ReadUInt32LittleEndian(payload[4..]):X} p2=0x{BinaryPrimitives.ReadUInt32LittleEndian(payload[8..]):X} p3=0x{BinaryPrimitives.ReadUInt32LittleEndian(payload[12..]):X}",
            CombatIpcPacketId.MapEffect1 or CombatIpcPacketId.MapEffect2 or CombatIpcPacketId.MapEffect3
                or CombatIpcPacketId.MapEffect4 or CombatIpcPacketId.MapEffect5 or CombatIpcPacketId.MapEffect6
                when payload.Length >= 4 =>
                $"count={payload[0]} s0=0x{BinaryPrimitives.ReadUInt16LittleEndian(payload[2..]):X4}",
            CombatIpcPacketId.ActionEffect1 or CombatIpcPacketId.ActionEffect8 or CombatIpcPacketId.ActionEffect16
                or CombatIpcPacketId.ActionEffect24 or CombatIpcPacketId.ActionEffect32
                when payload.Length >= 0x14 =>
                $"action={BinaryPrimitives.ReadUInt32LittleEndian(payload[8..])} targets={payload[0x21 < payload.Length ? 0x21 : 0]}",
            CombatIpcPacketId.EffectResult1 or CombatIpcPacketId.EffectResult4 or CombatIpcPacketId.EffectResult8
                or CombatIpcPacketId.EffectResult16 or CombatIpcPacketId.EffectResultBasic1
                or CombatIpcPacketId.EffectResultBasic4 or CombatIpcPacketId.EffectResultBasic8
                or CombatIpcPacketId.EffectResultBasic16 or CombatIpcPacketId.EffectResultBasic32
                or CombatIpcPacketId.EffectResultBasic64
                when payload.Length >= 1 =>
                $"count={payload[0]}",
            CombatIpcPacketId.StatusEffectList or CombatIpcPacketId.StatusEffectListEureka
                or CombatIpcPacketId.StatusEffectListBozja or CombatIpcPacketId.StatusEffectListForay3
                or CombatIpcPacketId.StatusEffectListDouble or CombatIpcPacketId.StatusEffectListPlayer
                or CombatIpcPacketId.StatusEffectListPlayerDouble
                => $"len={payload.Length}",
            CombatIpcPacketId.NpcYell when payload.Length >= 0x0E =>
                $"source=0x{BinaryPrimitives.ReadUInt64LittleEndian(payload):X} msg={BinaryPrimitives.ReadUInt16LittleEndian(payload[0x0C..])}",
            CombatIpcPacketId.SystemLogMessage1 or CombatIpcPacketId.SystemLogMessage2 or CombatIpcPacketId.SystemLogMessage4
                or CombatIpcPacketId.SystemLogMessage8 or CombatIpcPacketId.SystemLogMessage16
                when payload.Length >= 8 =>
                $"entity=0x{BinaryPrimitives.ReadUInt32LittleEndian(payload):X} msg={BinaryPrimitives.ReadUInt32LittleEndian(payload[4..])}",
            CombatIpcPacketId.PlayActionTimelineSync when payload.Length >= 0x52 =>
                $"firstActor=0x{BinaryPrimitives.ReadUInt64LittleEndian(payload):X} firstTimeline={BinaryPrimitives.ReadUInt16LittleEndian(payload[0x50..])}",
            CombatIpcPacketId.DirectorVars when payload.Length >= 8 =>
                $"dir=0x{BinaryPrimitives.ReadUInt32LittleEndian(payload):X} seq={BinaryPrimitives.ReadUInt32LittleEndian(payload[4..])}",
            CombatIpcPacketId.RSVData when payload.Length >= 0x34 =>
                DecodeRsvSummary(payload),
            _ => $"len={payload.Length}"
        };

        record = $"IPC_RX {id} op=0x{opcode:X4} ep={epoch} src=0x{sourceActor:X} dst=0x{targetActor:X} {detail}";
        return true;
    }

    /// <summary>向战斗调试日志输出只读收包诊断行（仅在调试日志启用时产生字符串）。</summary>
    public static void EmitDiagnostic(
        CombatIpcPacketId id,
        uint sourceActor,
        uint targetActor,
        ushort opcode,
        uint epoch,
        ReadOnlySpan<byte> payload)
    {
        if (!CoreLogger.IsDebugEnabled)
            return;

        if (TryFormatDiagnosticRecord(id, sourceActor, targetActor, opcode, epoch, payload, out var record))
            CoreLogger.Debug(record);
    }

    private static string DecodeRsvSummary(ReadOnlySpan<byte> payload)
    {
        var valueLen = BinaryPrimitives.ReadInt32LittleEndian(payload);
        var keySlice = payload.Slice(4, Math.Min(48, payload.Length - 4));
        var nullIdx = keySlice.IndexOf((byte)0);
        if (nullIdx >= 0)
            keySlice = keySlice[..nullIdx];
        var key = Encoding.UTF8.GetString(keySlice);
        return $"key={key} valueLen={valueLen}";
    }
}
