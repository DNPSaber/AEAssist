using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>客户端位置上报包的触发原因分类。</summary>
public enum PositionPacketFlushReason : byte
{
    /// <summary>首帧初始坐标上报。</summary>
    Initial = 0,
    /// <summary>移动中按 10Hz 节拍上报。</summary>
    Periodic10Hz = 1,
    /// <summary>急停触发即时位置冲刷。</summary>
    StopFlush = 2,
    /// <summary>大角度转向触发即时冲刷。</summary>
    SharpTurnFlush = 3,
    /// <summary>原地转向/锁向上报。</summary>
    FacingUpdate = 4,
    /// <summary>强制传送/回返/击退位移同步上报。</summary>
    ExplicitTeleport = 5
}

/// <summary>双向网络延迟、10Hz 位置包量化与服务端 tick 抖动仿真配置。</summary>
public readonly struct NetworkSimulationProfile
{
    /// <summary>标准 150ms 双向网络仿真配置。</summary>
    public static NetworkSimulationProfile Standard150Ms => new()
    {
        PositionReportIntervalMs = 100L,
        UplinkLatencyMs = 75L,
        DownlinkLatencyMs = 75L,
        ServerTickJitterMaxMs = 80L,
        SharpTurnFlushThresholdRad = MathF.PI / 4f,
        FacingChangeFlushThresholdRad = 0.08f
    };

    /// <summary>零延迟理想配置。</summary>
    public static NetworkSimulationProfile ZeroLatency => new()
    {
        PositionReportIntervalMs = 1L,
        UplinkLatencyMs = 0L,
        DownlinkLatencyMs = 0L,
        ServerTickJitterMaxMs = 0L,
        SharpTurnFlushThresholdRad = 0.01f,
        FacingChangeFlushThresholdRad = 0.01f
    };

    /// <summary>位置包上报周期（毫秒）。</summary>
    public long PositionReportIntervalMs { get; init; }
    /// <summary>上行单程延迟（毫秒）。</summary>
    public long UplinkLatencyMs { get; init; }
    /// <summary>下行单程延迟（毫秒）。</summary>
    public long DownlinkLatencyMs { get; init; }
    /// <summary>服务端 tick 抖动上界（毫秒）。</summary>
    public long ServerTickJitterMaxMs { get; init; }
    /// <summary>大转向冲刷阈值（弧度）。</summary>
    public float SharpTurnFlushThresholdRad { get; init; }
    /// <summary>原地朝向更新阈值（弧度）。</summary>
    public float FacingChangeFlushThresholdRad { get; init; }
    /// <summary>往返总延迟 RTT（毫秒）。</summary>
    public long TotalRttMs => Math.Max(0L, UplinkLatencyMs) + Math.Max(0L, DownlinkLatencyMs);
}

/// <summary>单条位置/朝向数据包记录。</summary>
public readonly record struct QuantizedPositionPacket(
    long ClientSentAtMs, long ServerArrivedAtMs, Vector2 PositionXZ, float FacingRad,
    bool IsMoving, PositionPacketFlushReason Reason);

/// <summary>服务端观测到的滞后玩家状态快照。</summary>
public readonly record struct ServerObservedPlayerState(
    Vector2 PositionXZ, float FacingRad, bool IsMoving, long PacketClientSentAtMs,
    long PacketServerArrivedAtMs, PositionPacketFlushReason PacketReason, bool HasArrived = true);

/// <summary>
/// 共享 FFXIV 10Hz 位置上报协议量化器与双向 150ms 延迟真值模型（供 Mechanics 测试与 CombatReplay 共用，消灭文件复制）。
/// </summary>
public sealed class ClientPositionPacketQuantizer
{
    /// <summary>默认最大历史包保留数量（0 表示不限）。</summary>
    public int MaxHistoryPackets { get; init; }

    private readonly List<QuantizedPositionPacket> _packets = new(256);
    private bool _hasSample;
    private long _lastFlushedClientMs;
    private Vector2 _lastFlushedPosXZ;
    private Vector2 _lastFlushedMoveDir;
    private bool _hasFlushedMoveDir;
    private float _lastFlushedFacingRad;
    private bool _lastSampleMoving;
    private Vector2 _lastSamplePosXZ;

    /// <summary>构造量化器。</summary>
    public ClientPositionPacketQuantizer(NetworkSimulationProfile? profile = null, int maxHistoryPackets = 0)
    {
        Profile = profile ?? NetworkSimulationProfile.Standard150Ms;
        MaxHistoryPackets = Math.Max(0, maxHistoryPackets);
    }

    /// <summary>当前网络仿真配置。</summary>
    public NetworkSimulationProfile Profile { get; }
    /// <summary>累计发包数。</summary>
    public int TotalPacketsSent => _packets.Count;
    /// <summary>常规 10Hz 发包数。</summary>
    public int Periodic10HzPacketCount { get; private set; }
    /// <summary>急停冲刷包数。</summary>
    public int StopFlushPacketCount { get; private set; }
    /// <summary>大转向冲刷包数。</summary>
    public int SharpTurnFlushPacketCount { get; private set; }
    /// <summary>最大观测滞后距离。</summary>
    public float MaxObservedPositionLagYalms { get; private set; }
    /// <summary>历史包列表。</summary>
    public IReadOnlyList<QuantizedPositionPacket> Packets => _packets;

    /// <summary>重置全部状态。</summary>
    public void Reset()
    {
        _packets.Clear(); _hasSample = false; _lastFlushedClientMs = 0L;
        _lastFlushedPosXZ = Vector2.Zero; _lastFlushedMoveDir = Vector2.Zero; _hasFlushedMoveDir = false;
        _lastFlushedFacingRad = 0f; _lastSampleMoving = false; _lastSamplePosXZ = Vector2.Zero;
        Periodic10HzPacketCount = 0; StopFlushPacketCount = 0; SharpTurnFlushPacketCount = 0;
        MaxObservedPositionLagYalms = 0f;
    }

    /// <summary>采样单帧客户端物理位置与朝向。</summary>
    public bool RecordClientSample(long clientNowMs, Vector2 clientPosXZ, float clientFacingRad, bool isMoving, bool forceExplicitTeleport = false)
    {
        var normFacing = MechanicsMath.WrapAngleRad(clientFacingRad);
        if (!_hasSample)
        {
            _hasSample = true; _lastSampleMoving = isMoving; _lastSamplePosXZ = clientPosXZ;
            FlushPacket(clientNowMs, clientPosXZ, normFacing, isMoving, PositionPacketFlushReason.Initial, Vector2.Zero, false);
            return true;
        }

        var stepDelta = clientPosXZ - _lastSamplePosXZ;
        var stepDist = stepDelta.Length();
        var hasStepDir = stepDist > 1e-3f;
        var stepDir = hasStepDir ? stepDelta / stepDist : Vector2.Zero;
        var flushed = false;
        var elapsed = clientNowMs - _lastFlushedClientMs;
        var interval = Math.Max(1L, Profile.PositionReportIntervalMs);

        if (forceExplicitTeleport || (!isMoving && !_lastSampleMoving && Vector2.Distance(clientPosXZ, _lastFlushedPosXZ) > 0.20f))
        {
            FlushPacket(clientNowMs, clientPosXZ, normFacing, isMoving, PositionPacketFlushReason.ExplicitTeleport, stepDir, hasStepDir);
            flushed = true;
        }
        else if (_lastSampleMoving && !isMoving)
        {
            FlushPacket(clientNowMs, clientPosXZ, normFacing, false, PositionPacketFlushReason.StopFlush, Vector2.Zero, false);
            StopFlushPacketCount++; flushed = true;
        }
        else if (isMoving)
        {
            var sharpTurn = hasStepDir && _hasFlushedMoveDir &&
                            MathF.Acos(Math.Clamp(Vector2.Dot(stepDir, _lastFlushedMoveDir), -1f, 1f)) >= Profile.SharpTurnFlushThresholdRad;
            if (sharpTurn)
            {
                FlushPacket(clientNowMs, clientPosXZ, normFacing, true, PositionPacketFlushReason.SharpTurnFlush, stepDir, true);
                SharpTurnFlushPacketCount++; flushed = true;
            }
            else if (elapsed >= interval)
            {
                FlushPacket(clientNowMs, clientPosXZ, normFacing, true, PositionPacketFlushReason.Periodic10Hz, stepDir, hasStepDir);
                Periodic10HzPacketCount++; flushed = true;
            }
        }
        else
        {
            var delta = MathF.Abs(MechanicsMath.WrapAngleRad(normFacing - _lastFlushedFacingRad));
            if (delta >= Profile.SharpTurnFlushThresholdRad || (delta >= Profile.FacingChangeFlushThresholdRad && elapsed >= interval))
            {
                FlushPacket(clientNowMs, clientPosXZ, normFacing, false, PositionPacketFlushReason.FacingUpdate, Vector2.Zero, false);
                flushed = true;
            }
        }

        _lastSampleMoving = isMoving;
        _lastSamplePosXZ = clientPosXZ;
        var lag = Vector2.Distance(clientPosXZ, GetServerStateAt(clientNowMs).PositionXZ);
        if (lag > MaxObservedPositionLagYalms) MaxObservedPositionLagYalms = lag;
        return flushed;
    }

    /// <summary>查询服务端观测状态（若尚无在 <paramref name="serverNowMs"/> 前抵达的包，返回默认哨兵且 <see cref="ServerObservedPlayerState.HasArrived"/> 为 false）。</summary>
    public ServerObservedPlayerState GetServerStateAt(long serverNowMs)
    {
        var idx = FindLatestArrivedIndex(serverNowMs);
        if (idx < 0)
            return new ServerObservedPlayerState(Vector2.Zero, 0f, false, 0L, 0L, PositionPacketFlushReason.Initial, HasArrived: false);
        var pkt = _packets[idx];
        return new ServerObservedPlayerState(pkt.PositionXZ, pkt.FacingRad, pkt.IsMoving, pkt.ClientSentAtMs, pkt.ServerArrivedAtMs, pkt.Reason, HasArrived: true);
    }

    /// <summary>校验静止快照时刻服务端是否观测到绝对静止。</summary>
    public bool WasServerStationaryAt(long serverSnapMs, long stationarityWindowMs = 100L)
    {
        var idx = FindLatestArrivedIndex(serverSnapMs);
        if (idx < 0) return true;
        var latest = _packets[idx];
        if (latest.IsMoving) return false;
        var windowStart = serverSnapMs - Math.Max(0L, stationarityWindowMs);
        for (var i = idx - 1; i >= 0; i--)
        {
            var prev = _packets[i];
            if (Vector2.Distance(prev.PositionXZ, latest.PositionXZ) > 0.02f)
                return latest.ServerArrivedAtMs <= windowStart;
            if (prev.ServerArrivedAtMs <= windowStart) break;
        }
        return true;
    }

    /// <summary>计算确定性哈希抖动。</summary>
    public static long ComputeDeterministicJitterMs(uint eventId, int seed, long maxJitterMs)
    {
        if (maxJitterMs <= 0L) return 0L;
        unchecked
        {
            var h = 2166136261u;
            h = (h ^ eventId) * 16777619u;
            h = (h ^ (uint)seed) * 16777619u;
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return (long)(h % (ulong)(maxJitterMs + 1L));
        }
    }

    private int FindLatestArrivedIndex(long serverNowMs)
    {
        if (_packets.Count == 0 || serverNowMs < _packets[0].ServerArrivedAtMs)
            return -1;
        int lo = 0, hi = _packets.Count - 1, best = 0;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (_packets[mid].ServerArrivedAtMs <= serverNowMs) { best = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return best;
    }

    private void FlushPacket(long clientNowMs, Vector2 pos, float facing, bool moving, PositionPacketFlushReason reason, Vector2 dir, bool hasDir)
    {
        if (MaxHistoryPackets > 0 && _packets.Count >= MaxHistoryPackets)
            _packets.RemoveAt(0);
        _packets.Add(new QuantizedPositionPacket(clientNowMs, clientNowMs + Math.Max(0L, Profile.UplinkLatencyMs), pos, facing, moving, reason));
        _lastFlushedClientMs = clientNowMs; _lastFlushedPosXZ = pos; _lastFlushedFacingRad = facing;
        if (hasDir) { _lastFlushedMoveDir = dir; _hasFlushedMoveDir = true; }
        else if (!moving) { _hasFlushedMoveDir = false; _lastFlushedMoveDir = Vector2.Zero; }
    }
}
