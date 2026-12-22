using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// <see cref="ClientPositionPacketQuantizer"/> 回放专用扩展（不复制共享类本身）：
/// 计算服务端视角下的安全提前量并落实下行延迟与确定性抖动。
/// </summary>
internal static class ClientPositionPacketQuantizerExtensions
{
    /// <summary>计算给定快照时刻之前，服务端连续处于安全区内的提前时间（毫秒）。</summary>
    public static double ComputeSafetyLeadTimeMs(
        this ClientPositionPacketQuantizer quantizer,
        long serverNowMs,
        long originMs,
        Func<Vector2, bool> isSafePredicate)
    {
        var packets = quantizer.Packets;
        if (packets.Count == 0)
            return 0.0;

        var earliestSafeMs = serverNowMs;
        for (var i = packets.Count - 1; i >= 0; i--)
        {
            var pkt = packets[i];
            if (pkt.ServerArrivedAtMs > serverNowMs)
                continue;
            if (!isSafePredicate(pkt.PositionXZ))
                break;
            earliestSafeMs = Math.Max(originMs, pkt.ServerArrivedAtMs);
        }

        return Math.Max(0.0, serverNowMs - earliestSafeMs);
    }

    /// <summary>计算应用下行单程延迟与确定性服务端 tick 抖动后的客户端观测时间戳（毫秒）。</summary>
    public static long ComputeDownlinkArrivalMs(
        this ClientPositionPacketQuantizer quantizer,
        long serverEventMs,
        uint eventId,
        int seed)
    {
        var downlink = Math.Max(0L, quantizer.Profile.DownlinkLatencyMs);
        var jitter = ClientPositionPacketQuantizer.ComputeDeterministicJitterMs(
            eventId,
            seed,
            Math.Max(0L, quantizer.Profile.ServerTickJitterMaxMs));
        return serverEventMs + downlink + jitter;
    }
}
