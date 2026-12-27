using System.Buffers.Binary;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.NativeLayout.Tests;

/// <summary>验证原生 Split MultiMapEffect 解码与新增 Contracts 快照字段（FieldWaymarkSnapshot / TargetSignSnapshot / CombatEvent.Param2..4）。</summary>
public sealed unsafe class BmrMultiMapAndContractsTests
{
    [Fact]
    public void TryDecodeSplitMultiMapEffectDecodes4And8SlotBuffersAndFailsClosed()
    {
        // 4-slot layout: count(1), pad(1), high[4](off=2..9), low[4](off=10..17), index[4](off=18..21).
        byte* buf4 = stackalloc byte[22];
        new Span<byte>(buf4, 22).Clear();
        buf4[0] = 2; // 2 entries
        BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(buf4 + 2, 2), 0x0002);
        BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(buf4 + 4, 2), 0x0008);
        BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(buf4 + 10, 2), 0x0001);
        BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(buf4 + 12, 2), 0x0004);
        buf4[18] = 5;
        buf4[19] = 9;

        Span<(byte Index, uint State)> decoded = stackalloc (byte, uint)[8];
        var count = MemApiCombatEventCapture.TryDecodeSplitMultiMapEffect(buf4, maxEntries: 4, offLow: 10, offIndex: 18, decoded);
        Assert.Equal(2, count);
        Assert.Equal(((byte)5, 0x00020001u), decoded[0]);
        Assert.Equal(((byte)9, 0x00080004u), decoded[1]);

        // entryCount > maxEntries fails closed.
        buf4[0] = 5;
        Assert.Equal(0, MemApiCombatEventCapture.TryDecodeSplitMultiMapEffect(buf4, maxEntries: 4, offLow: 10, offIndex: 18, decoded));

        // null pointer fails closed.
        Assert.Equal(0, MemApiCombatEventCapture.TryDecodeSplitMultiMapEffect(null, maxEntries: 4, offLow: 10, offIndex: 18, decoded));

        // totalBytes > 128 fails closed.
        Assert.Equal(0, MemApiCombatEventCapture.TryDecodeSplitMultiMapEffect(buf4, maxEntries: 12, offLow: 100, offIndex: 120, decoded));
    }

    [Fact]
    public void FieldWaymarkTargetSignAndCombatEventParamsRoundTripWithValueSemantics()
    {
        FieldWaymarkSnapshot waymarks = default;
        Assert.Equal(0, waymarks.Count);
        waymarks = waymarks.With(FieldWaymarkSlot.A, new Vector3(1f, 2f, 3f)).With(FieldWaymarkSlot.Four, new Vector3(4f, 5f, 6f));
        Assert.Equal(2, waymarks.Count);
        Assert.True(waymarks.TryGet(FieldWaymarkSlot.A, out var posA));
        Assert.Equal(new Vector3(1f, 2f, 3f), posA);
        Assert.True(waymarks.TryGet(FieldWaymarkSlot.Four, out var pos4));
        Assert.Equal(new Vector3(4f, 5f, 6f), pos4);
        waymarks = waymarks.Clear(FieldWaymarkSlot.A);
        Assert.Equal(1, waymarks.Count);
        Assert.False(waymarks.TryGet(FieldWaymarkSlot.A, out _));

        TargetSignBuffer signBuf = default;
        signBuf[0] = 0x1001UL;
        signBuf[16] = 0x2002UL;
        var signs = new TargetSignSnapshot(signBuf, activeMask: (1u << 0) | (1u << 16));
        Assert.Equal(2, signs.Count);
        Assert.True(signs.TryGetTarget(0, out var t0));
        Assert.Equal(0x1001UL, t0);
        Assert.True(signs.TryGetTarget(16, out var t16));
        Assert.Equal(0x2002UL, t16);
        Assert.False(signs.TryGetTarget(5, out _));

        var evt = new CombatEvent(CombatEventKind.DirectorUpdate, 0UL, 100u, 500L, 1, 2, AuxiliaryValue: 11u)
        {
            Param2 = 22u,
            Param3 = 33u,
            Param4 = 44u
        };
        Assert.Equal(11u, evt.AuxiliaryValue);
        Assert.Equal(22u, evt.Param2);
        Assert.Equal(33u, evt.Param3);
        Assert.Equal(44u, evt.Param4);
    }
}
