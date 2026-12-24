using AEAssist4.Framework.MemApi;

namespace AEAssist4.Framework.Services;

// 标点侧信道纯编解码器：
// 将 7 bit 载荷（4 bit Flags + 3 bit Nonce）与校验标签（[1, 4686]）合并为一个整数，
// 拆分进 X/Y/Z 三个坐标各自 100mm（0.100m）桶内的低两位毫米余数，其中 X 轴限定在 [20, 79] 区间：
// 1. 原标点单轴最大偏移小于 100mm（无 Z 轴整米塌陷）；
// 2. X 轴按 2 位小数输出时正负数末位恒为 2~8，永不以 '1' 结尾，彻底避免误触发 AdvWm（/e ?user）；
// 3. 未激活标点基准高度放在 100.500m，且 tag >= 1 使整百/整十厘米常规标点永不误触发。
internal static class WaymarkPeerCodec
{
    public const int SlotShift = 3;
    public const int InactiveBaseXMm = 0;
    public const int InactiveBaseYMm = 100_500;
    public const int InactiveBaseZMm = 0;

    private const int BucketSizeMm = 100;
    private const int DxMin = 20;
    private const int DxSpan = 60;
    private const int PayloadBits = 7;
    private const int PayloadMask = (1 << PayloadBits) - 1;
    private const int TagModulus = 4686;
    private const uint ProtocolSalt = 0xAE415045u;

    /// <summary>将载荷编码到指定槽位的场地标点毫米坐标中。</summary>
    public static FieldMarkerState Encode(int slotIndex, FieldMarkerState current, WaymarkPeerFlags flags, byte nonce)
    {
        if ((uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));

        var (baseX, baseY, baseZ) = current.Active
            ? (BucketFloor(current.XMm), BucketFloor(current.YMm), BucketFloor(current.ZMm))
            : (InactiveBaseXMm, InactiveBaseYMm, InactiveBaseZMm);

        var maskedFlags = (WaymarkPeerFlags)((byte)flags & 0x0F);
        var maskedNonce = (byte)(nonce & 0x07);
        var payload = (((int)maskedFlags) << 3) | maskedNonce;
        var tag = ComputeTag(slotIndex, baseX, baseY, baseZ, maskedFlags, maskedNonce);
        var combined = (tag << PayloadBits) | payload;

        var dX = DxMin + (combined / 10_000);
        var dY = (combined / 100) % 100;
        var dZ = combined % 100;

        return new FieldMarkerState(true, baseX + dX, baseY + dY, baseZ + dZ);
    }

    /// <summary>尝试从场地标点坐标中解码并校验侧信道报文。</summary>
    public static bool TryDecode(int slotIndex, FieldMarkerState marker, out WaymarkPeerPacket packet)
    {
        packet = default;
        if (!marker.Active || (uint)slotIndex >= IMemApiFieldMarkers.SlotCount)
            return false;

        var baseX = BucketFloor(marker.XMm);
        var baseY = BucketFloor(marker.YMm);
        var baseZ = BucketFloor(marker.ZMm);

        var dX = marker.XMm - baseX;
        var dY = marker.YMm - baseY;
        var dZ = marker.ZMm - baseZ;

        if (dX < DxMin || dX >= DxMin + DxSpan || (uint)dY >= BucketSizeMm || (uint)dZ >= BucketSizeMm)
            return false;

        var combined = (((dX - DxMin) * BucketSizeMm) + dY) * BucketSizeMm + dZ;
        var tag = combined >> PayloadBits;
        if (tag is < 1 or > TagModulus)
            return false;

        var payload = combined & PayloadMask;
        var flags = (WaymarkPeerFlags)((payload >> 3) & 0x0F);
        var nonce = (byte)(payload & 0x07);

        if (tag != ComputeTag(slotIndex, baseX, baseY, baseZ, flags, nonce))
            return false;

        packet = new WaymarkPeerPacket(slotIndex, flags, nonce);
        return true;
    }

    /// <summary>
    /// 按实体 ID 升序排列小队成员并循环右移 <see cref="SlotShift"/> 位，生成确定性的 8 槽位映射表。
    /// 人数超过 8 时返回 -1。
    /// </summary>
    public static int BuildShiftedPartySlots(ReadOnlySpan<uint> partyEntityIds, Span<uint> shiftedSlots)
    {
        if (shiftedSlots.Length < IMemApiFieldMarkers.SlotCount)
            throw new ArgumentException("Destination span must have at least 8 slots.", nameof(shiftedSlots));

        Span<uint> sorted = stackalloc uint[IMemApiFieldMarkers.SlotCount];
        var count = CollectSortedPartyIds(partyEntityIds, sorted);
        if (count < 0)
            return -1;

        shiftedSlots[..IMemApiFieldMarkers.SlotCount].Clear();

        for (var slot = 0; slot < IMemApiFieldMarkers.SlotCount; slot++)
        {
            var idx = (slot + SlotShift) % IMemApiFieldMarkers.SlotCount;
            shiftedSlots[slot] = idx < count ? sorted[idx] : 0u;
        }

        return count;
    }

    /// <summary>在移位槽位映射表中查找指定实体 ID 对应的标点槽位（0–7），未找到返回 -1。</summary>
    public static int FindSlotForEntity(ReadOnlySpan<uint> shiftedSlots, uint entityId)
    {
        if (entityId is 0 or 0xE0000000)
            return -1;

        var limit = Math.Min(shiftedSlots.Length, IMemApiFieldMarkers.SlotCount);
        for (var i = 0; i < limit; i++)
        {
            if (shiftedSlots[i] == entityId)
                return i;
        }

        return -1;
    }

    /// <summary>
    /// 计算指定实体 ID 在升序去重小队中的 0 基顺位（0..count-1），人数超过 8 或未找到返回 -1。
    /// 用于副本开圈时错峰发起查询，避免多端同帧冲突。
    /// </summary>
    public static int GetSortedPartyRank(ReadOnlySpan<uint> partyEntityIds, uint entityId)
    {
        if (entityId is 0 or 0xE0000000)
            return -1;

        Span<uint> sorted = stackalloc uint[IMemApiFieldMarkers.SlotCount];
        var count = CollectSortedPartyIds(partyEntityIds, sorted);
        if (count < 0)
            return -1;

        for (var i = 0; i < count; i++)
        {
            if (sorted[i] == entityId)
                return i;
        }

        return -1;
    }

    private static int CollectSortedPartyIds(ReadOnlySpan<uint> partyEntityIds, Span<uint> sorted)
    {
        var count = 0;
        foreach (var id in partyEntityIds)
        {
            if (id is 0 or 0xE0000000)
                continue;

            var duplicate = false;
            for (var i = 0; i < count; i++)
            {
                if (sorted[i] == id)
                {
                    duplicate = true;
                    break;
                }
            }

            if (duplicate)
                continue;

            if (count >= IMemApiFieldMarkers.SlotCount)
                return -1;

            sorted[count++] = id;
        }

        sorted[..count].Sort();
        return count;
    }

    // 欧几里得向下取整到 100mm 桶边界，确保负数坐标余数同样落在 [0, 99]。
    private static int BucketFloor(int mm)
    {
        var q = mm / BucketSizeMm;
        if ((mm ^ BucketSizeMm) < 0 && mm % BucketSizeMm != 0)
            q--;
        return q * BucketSizeMm;
    }

    private static int ComputeTag(int slotIndex, int baseX, int baseY, int baseZ, WaymarkPeerFlags flags, byte nonce)
    {
        var hash = ProtocolSalt;
        hash = Mix(hash, (uint)slotIndex);
        hash = Mix(hash, unchecked((uint)baseX));
        hash = Mix(hash, unchecked((uint)baseY));
        hash = Mix(hash, unchecked((uint)baseZ));
        hash = Mix(hash, (uint)flags);
        hash = Mix(hash, nonce);
        // Murmur3 fmix32 终混。
        hash ^= hash >> 16;
        hash *= 0x85EBCA6Bu;
        hash ^= hash >> 13;
        hash *= 0xC2B2AE35u;
        hash ^= hash >> 16;
        return (int)(hash % TagModulus) + 1;
    }

    private static uint Mix(uint hash, uint value)
    {
        hash ^= value;
        hash *= 0x01000193u;
        return hash;
    }
}
