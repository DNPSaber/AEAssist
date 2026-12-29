using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// Issue #349（绝欧 T1122）回归测试：验证 CooperativeHazardResolver.ComputeActivationSec
/// 对 ShiftTime 产生的 float32 +1 ULP 舍入越界免疫，不在远期窗口（EndSec - nowSec > 5.0s）内单帧误升格，
/// 同时在真正进入 5.0s 前置窗与合法延迟起效预警时保持原有语义。
/// </summary>
public sealed class Issue349ShiftTimeSrdJitterTests
{
    private const ulong Ally1Id = 268591679UL;
    private const ulong Ally2Id = 268670786UL;
    private const ulong Ally3Id = 268669851UL;
    private const ulong Ally4Id = 268658555UL;

    private static AllyKinematicsTracker CreateTrackedParty(float nowSec)
    {
        var tracker = new AllyKinematicsTracker();
        AllySnapshot[] allies =
        [
            new() { EntityId = Ally1Id, Position = new Vector2(99.5f, 98.0f), Role = JobRole.Healer },
            new() { EntityId = Ally2Id, Position = new Vector2(100.0f, 115.1f), Role = JobRole.RangedDps },
            new() { EntityId = Ally3Id, Position = new Vector2(104.2f, 91.4f), Role = JobRole.MeleeDps },
            new() { EntityId = Ally4Id, Position = new Vector2(97.8f, 87.6f), Role = JobRole.Tank }
        ];
        tracker.Update(allies, new Vector2(100f, 100f), nowSec - 0.2f);
        tracker.Update(allies, new Vector2(100f, 100f), nowSec);
        return tracker;
    }

    [Fact]
    public void P1BlasterAndP2BladedancePlusOneUlpOvershootStayDeferredUntilFiveSecondWindow()
    {
        // 复现 Fight 1（0007）真实 IEEE-754 舍入：coordNowSec ~ 908s 时 1 ULP = 6.1035156e-5f。
        const float oneUlpSec = 6.1035156e-5f;
        var resolver = new CooperativeHazardResolver();
        Span<HazardPrimitive> resolved = new HazardPrimitive[16];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[16];

        // 1) P1 Blaster（31496，EndSec=37.283s，threshold=32.283s）：29.922s 与 32.281s 带 +1 ULP 越界时仍不得误升格。
        var p1Now = 29.922f;
        var p1End = 37.283f;
        var p1Kin = CreateTrackedParty(p1Now);
        ReadOnlySpan<HazardPrimitive> p1Blasters =
        [
            HazardPrimitive.CreateCircle(new Vector2(99.5f, 98.0f), 15f, startSec: p1Now + oneUlpSec, endSec: p1End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 0x7B0A00u),
            HazardPrimitive.CreateCircle(new Vector2(100.0f, 115.1f), 15f, startSec: p1Now + oneUlpSec, endSec: p1End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 0x7B0A01u)
        ];

        var p1Early = resolver.Resolve(p1Blasters, p1Kin, SrdResolverOptions.Default, new Vector2(85.13f, 99.913f), 6f, p1Now, 0.25f, resolved, visuals);
        Assert.Equal(0, p1Early.ResolvedHazardCount);
        Assert.False(p1Early.AnyFallbackEvade);

        // 进入 EndSec - 5.0s（32.522s）后正常稳定升格为 2 个确定性危险。
        var p1InsideNow = 32.522f;
        p1Kin.Update(
        [
            new() { EntityId = Ally1Id, Position = new Vector2(99.5f, 98.0f), Role = JobRole.Healer },
            new() { EntityId = Ally2Id, Position = new Vector2(100.0f, 115.1f), Role = JobRole.RangedDps }
        ], new Vector2(100f, 100f), p1InsideNow);
        ReadOnlySpan<HazardPrimitive> p1InsideBlasters =
        [
            HazardPrimitive.CreateCircle(new Vector2(99.5f, 98.0f), 15f, startSec: p1InsideNow, endSec: p1End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 0x7B0A00u),
            HazardPrimitive.CreateCircle(new Vector2(100.0f, 115.1f), 15f, startSec: p1InsideNow, endSec: p1End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 0x7B0A01u)
        ];
        var p1Inside = resolver.Resolve(p1InsideBlasters, p1Kin, SrdResolverOptions.Default, new Vector2(85.13f, 99.913f), 6f, p1InsideNow, 0.25f, resolved, visuals);
        Assert.Equal(2, p1Inside.ResolvedHazardCount);

        // 2) P2 Bladedance（32629，EndSec=218.467s，threshold=213.467s）：208.902s..213.458s 带 +1 ULP 越界时仍不得误升格。
        resolver.Reset();
        var p2Now = 208.902f;
        var p2End = 218.467f;
        var p2Kin = CreateTrackedParty(p2Now);
        ReadOnlySpan<HazardPrimitive> p2Cones =
        [
            HazardPrimitive.CreateCone(new Vector2(115.5f, 115.5f), -2.36f, 100f, MathF.PI * 0.25f, startSec: p2Now + oneUlpSec, endSec: p2End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally3Id, id: 32629u * 8u),
            HazardPrimitive.CreateCone(new Vector2(84.4f, 84.4f), 0.79f, 100f, MathF.PI * 0.25f, startSec: p2Now + oneUlpSec, endSec: p2End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally4Id, id: 32629u * 8u + 1u)
        ];

        var p2Early = resolver.Resolve(p2Cones, p2Kin, SrdResolverOptions.Default, new Vector2(100.072f, 96.917f), 6f, p2Now, 0.25f, resolved, visuals);
        Assert.Equal(0, p2Early.ResolvedHazardCount);

        // 跨过 213.467s（214.455s）后正常稳定升格。
        var p2InsideNow = 214.455f;
        p2Kin.Update(
        [
            new() { EntityId = Ally3Id, Position = new Vector2(104.2f, 91.4f), Role = JobRole.MeleeDps },
            new() { EntityId = Ally4Id, Position = new Vector2(97.8f, 87.6f), Role = JobRole.Tank }
        ], new Vector2(100f, 100f), p2InsideNow);
        ReadOnlySpan<HazardPrimitive> p2InsideCones =
        [
            HazardPrimitive.CreateCone(new Vector2(115.5f, 115.5f), -2.36f, 100f, MathF.PI * 0.25f, startSec: p2InsideNow, endSec: p2End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally3Id, id: 32629u * 8u),
            HazardPrimitive.CreateCone(new Vector2(84.4f, 84.4f), 0.79f, 100f, MathF.PI * 0.25f, startSec: p2InsideNow, endSec: p2End,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally4Id, id: 32629u * 8u + 1u)
        ];
        var p2Inside = resolver.Resolve(p2InsideCones, p2Kin, SrdResolverOptions.Default, new Vector2(100.072f, 96.917f), 6f, p2InsideNow, 0.25f, resolved, visuals);
        Assert.Equal(2, p2Inside.ResolvedHazardCount);
    }

    [Fact]
    public void ExactFight1Float32ShiftTimeSequenceNeverFlickersMultiAllyHazards()
    {
        // 直接按 Fight 1 实际时钟（originMs=674391，m=874391..914391，每 6ms 一帧）重放 ShiftTime 舍入。
        var resolver = new CooperativeHazardResolver();
        const long originMs = 674391L;
        const float endSec = 918.467f; // 对应 P2 218.467s + 700s 左右的长会话时钟。
        var kin = new AllyKinematicsTracker();
        var allies = new AllySnapshot[]
        {
            new() { EntityId = Ally1Id, Position = new Vector2(99.5f, 98.0f), Role = JobRole.Healer },
            new() { EntityId = Ally2Id, Position = new Vector2(100.0f, 115.1f), Role = JobRole.RangedDps }
        };
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        var firstNow = (originMs + 200000L) / 1000f;
        kin.Update(allies, new Vector2(100f, 100f), firstNow - 0.2f);
        kin.Update(allies, new Vector2(100f, 100f), firstNow);

        var flickerCount = 0;
        var prevCount = 0;
        for (var m = originMs + 200000L; m <= originMs + 240000L; m += 6L)
        {
            var coordNow = m / 1000f;
            var worldNow = MathF.Max(0f, (m - originMs) * 0.001f);
            var offset = coordNow - worldNow;
            var shiftedStart = worldNow + offset; // 未对齐前的原始 ShiftTime 结果。

            if (m % 200L == 0L)
                kin.Update(allies, new Vector2(100f, 100f), coordNow);

            ReadOnlySpan<HazardPrimitive> raw =
            [
                HazardPrimitive.CreateCircle(new Vector2(99.5f, 98.0f), 15f, shiftedStart, endSec,
                    HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 1u),
                HazardPrimitive.CreateCircle(new Vector2(100.0f, 115.1f), 15f, shiftedStart, endSec,
                    HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 2u)
            ];

            var outRes = resolver.Resolve(raw, kin, SrdResolverOptions.Default, new Vector2(85.13f, 99.913f), 6f, coordNow, 0.25f, resolved, visuals);
            if (coordNow < endSec - SrdResolverOptions.DefaultMultiAllyImmediateLeadSec - 0.05f)
                Assert.Equal(0, outRes.ResolvedHazardCount);
            if (outRes.ResolvedHazardCount < prevCount)
                flickerCount++;
            prevCount = outRes.ResolvedHazardCount;
        }

        Assert.Equal(0, flickerCount);
    }

    [Fact]
    public void GenuineDelayedTelegraphWithinLeadWindowStillUsesStartSec()
    {
        var resolver = new CooperativeHazardResolver();
        var nowSec = 100.0f;
        var kin = CreateTrackedParty(nowSec);
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];

        // 真正将在 2.0s 后生效（<= 5.0s）的多人点名即使 EndSec 在 10s 后，仍应按 StartSec 提前升格。
        ReadOnlySpan<HazardPrimitive> delayed =
        [
            HazardPrimitive.CreateCircle(new Vector2(99.5f, 98.0f), 6f, startSec: nowSec + 2.0f, endSec: nowSec + 10.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally1Id, id: 10u),
            HazardPrimitive.CreateCircle(new Vector2(100.0f, 115.1f), 6f, startSec: nowSec + 2.0f, endSec: nowSec + 10.0f,
                HazardCertainty.AllyOwnedDynamic, ownerEntityId: Ally2Id, id: 11u)
        ];

        var result = resolver.Resolve(delayed, kin, SrdResolverOptions.Default, new Vector2(100f, 100f), 6f, nowSec, 0.25f, resolved, visuals);
        Assert.Equal(2, result.ResolvedHazardCount);
    }
}
