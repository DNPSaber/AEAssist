using System.Buffers.Binary;
using System.Reflection;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.MemApi.NetworkCapture;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>覆盖 MultiMapEffect 机器码分类 fail-closed、CombatIpcDecoder 只读解码与 ReadOnlyPacketInterceptor 默认关闭无出站钩子不变量。</summary>
public sealed class BmrNetworkCaptureTests
{
    [Fact]
    public void TryClassifyMultiMapEffectHandlerDistinguishes4And8And12SlotsAndFailsClosed()
    {
        // Valid 4-slot pattern: movzx eax, word [rdx+10] ; movzx ecx, byte [rdx+18] + padding to >=16 bytes.
        ReadOnlySpan<byte> code4 =
        [
            0x0F, 0xB7, 0x42, 10,
            0x0F, 0xB6, 0x4A, 18,
            0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90
        ];
        Assert.True(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(code4, out var cap4, out var offLow4, out var offIdx4));
        Assert.Equal(4, cap4);
        Assert.Equal((byte)10, offLow4);
        Assert.Equal((byte)18, offIdx4);

        // Valid 8-slot pattern: disp8 18 and 34.
        ReadOnlySpan<byte> code8 =
        [
            0x0F, 0xB7, 0x42, 18,
            0x8A, 0x4A, 34,
            0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90
        ];
        Assert.True(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(code8, out var cap8, out var offLow8, out var offIdx8));
        Assert.Equal(8, cap8);
        Assert.Equal((byte)18, offLow8);
        Assert.Equal((byte)34, offIdx8);

        // Valid 12-slot pattern: disp8 26 and 50.
        ReadOnlySpan<byte> code12 =
        [
            0x0F, 0xB7, 0x42, 26,
            0x8D, 0x4A, 50,
            0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90, 0x90
        ];
        Assert.True(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(code12, out var cap12, out var offLow12, out var offIdx12));
        Assert.Equal(12, cap12);
        Assert.Equal((byte)26, offLow12);
        Assert.Equal((byte)50, offIdx12);

        // Stack-slot [rsp+disp8] (ModRM rm=4, SIB=0x24) must be ignored.
        ReadOnlySpan<byte> stackOnly =
        [
            0x0F, 0xB7, 0x44, 0x24, 10,
            0x0F, 0xB6, 0x4C, 0x24, 18,
            0x90, 0x90, 0x90, 0x90, 0x90, 0x90
        ];
        Assert.False(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(stackOnly, out _, out _, out _));

        // Ambiguous pattern mixing 4-slot and 8-slot offsets must fail closed.
        ReadOnlySpan<byte> ambiguous =
        [
            0x0F, 0xB7, 0x42, 10,
            0x0F, 0xB7, 0x42, 18,
            0x8A, 0x4A, 34,
            0x90, 0x90, 0x90, 0x90, 0x90
        ];
        Assert.False(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(ambiguous, out _, out _, out _));

        // Short buffer (<16 bytes) must fail closed.
        ReadOnlySpan<byte> tooShort = [0x0F, 0xB7, 0x42, 10, 0x0F, 0xB6, 0x4A, 18];
        Assert.False(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(tooShort, out _, out _, out _));

        // Hooked prologue (5-byte E9 rel32 containing deceptive 8A 4A 34 bytes) must be skipped so 4-slot body still classifies cleanly.
        ReadOnlySpan<byte> hooked4 =
        [
            0xE9, 0x8A, 0x4A, 34, 0x00,
            0x90, 0x90, 0x90,
            0x0F, 0xB7, 0x42, 10,
            0x0F, 0xB6, 0x4A, 18
        ];
        Assert.True(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(hooked4, out var hookedCap4, out var hookedLow4, out var hookedIdx4));
        Assert.Equal(4, hookedCap4);
        Assert.Equal((byte)10, hookedLow4);
        Assert.Equal((byte)18, hookedIdx4);

        // Hooked 14-byte FF 25 indirect jump prologue must also skip its embedded pointer bytes.
        ReadOnlySpan<byte> hooked8 =
        [
            0xFF, 0x25, 0x00, 0x00, 0x00, 0x00,
            0x8A, 0x4A, 10, 0x8D, 0x42, 50, 0x00, 0x00,
            0x0F, 0xB7, 0x42, 18,
            0x8A, 0x4A, 34
        ];
        Assert.True(MemApiCombatEventCapture.TryClassifyMultiMapEffectHandler(hooked8, out var hookedCap8, out var hookedLow8, out var hookedIdx8));
        Assert.Equal(8, hookedCap8);
        Assert.Equal((byte)18, hookedLow8);
        Assert.Equal((byte)34, hookedIdx8);
    }

    [Fact]
    public void CombatIpcDecoderFormatsMechanicsPacketsAndRejectsUnknown()
    {
        Assert.False(CombatIpcDecoder.IsMechanicsRelevant(CombatIpcPacketId.Unknown));
        Assert.True(CombatIpcDecoder.IsMechanicsRelevant(CombatIpcPacketId.ActorCast));
        Assert.True(CombatIpcDecoder.IsMechanicsRelevant(CombatIpcPacketId.MapEffect4));

        Span<byte> castPayload = stackalloc byte[0x10];
        BinaryPrimitives.WriteUInt16LittleEndian(castPayload, 1234);
        BinaryPrimitives.WriteUInt32LittleEndian(castPayload[4..], 45678u);
        BinaryPrimitives.WriteSingleLittleEndian(castPayload[8..], 3.50f);
        BinaryPrimitives.WriteUInt32LittleEndian(castPayload[12..], 0x10203040u);

        Assert.True(CombatIpcDecoder.TryFormatDiagnosticRecord(
            CombatIpcPacketId.ActorCast,
            sourceActor: 0x100u,
            targetActor: 0x200u,
            opcode: 0x011A,
            epoch: 99u,
            castPayload,
            out var line));
        Assert.Contains("action=45678", line);
        Assert.Contains("spell=1234", line);

        Assert.False(CombatIpcDecoder.TryFormatDiagnosticRecord(
            CombatIpcPacketId.Unknown, 0u, 0u, 0, 0u, castPayload, out _));
    }

    [Fact]
    public void ReadOnlyPacketInterceptorDefaultsOffAndHasZeroOutboundHooks()
    {
        var interop = DispatchProxyStub.Create<IGameInteropProvider>((_, _) => throw new NotSupportedException());
        using var interceptor = new ReadOnlyPacketInterceptor(interop);

        Assert.False(interceptor.IsActive);
        interceptor.SetEnabled(false);
        Assert.False(interceptor.IsActive);

        var type = typeof(ReadOnlyPacketInterceptor);
        var members = type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
        foreach (var member in members)
        {
            Assert.DoesNotContain("Send", member.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Outbound", member.Name, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("WritePacket", member.Name, StringComparison.OrdinalIgnoreCase);
        }
    }
}
