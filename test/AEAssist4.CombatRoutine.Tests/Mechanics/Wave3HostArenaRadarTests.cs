using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Wave 3 宿主侧机制接收槽重复 ID 检测、脏地板合并器与雷达裁切缓存回归测试。</summary>
public sealed class Wave3HostArenaRadarTests
{
    [Fact]
    public void EncounterMechanicSink_SubmitHazard_DetectsAndDisambiguatesDuplicateNonZeroIds()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1.0f);
        sink.SetActiveSource(HazardSourceKind.Script);

        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 1f, 4f, id: 0x1001u, actionId: 40001u));
        sink.SubmitHazard(HazardSpec.Circle(new Vector2(6f, 0f), 5f, 1f, 4f, id: 0x1001u, actionId: 40001u));
        sink.SubmitHazard(HazardSpec.Circle(new Vector2(12f, 0f), 5f, 1f, 4f, id: 0u, actionId: 40002u));
        sink.SubmitHazard(HazardSpec.Circle(new Vector2(18f, 0f), 5f, 1f, 4f, id: 0u, actionId: 40002u));

        Assert.Equal(4, sink.Hazards.Length);
        Assert.Equal(1, sink.DuplicateHazardIdCount);
        Assert.Equal(0x1001u, sink.Hazards[0].Id);
        Assert.NotEqual(0x1001u, sink.Hazards[1].Id);
        Assert.NotEqual(0u, sink.Hazards[1].Id);
        Assert.Equal(40001u, sink.Hazards[0].ActionId);
        Assert.Equal(40001u, sink.Hazards[1].ActionId);
        Assert.Equal(HazardSourceKind.Script, sink.Hazards[0].SourceKind);
        Assert.Equal(HazardSourceKind.Script, sink.Hazards[1].SourceKind);

        // Id = 0 允许重复且不计入冲突。
        Assert.Equal(0u, sink.Hazards[2].Id);
        Assert.Equal(0u, sink.Hazards[3].Id);

        // 下一帧清零。
        sink.BeginFrame(1.05f);
        Assert.Equal(0, sink.DuplicateHazardIdCount);

        // 稳态零堆分配。
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            sink.BeginFrame(2.0f + (i * 0.05f));
            sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 2f, 5f, id: 0x2001u, actionId: 40001u));
            sink.SubmitHazard(HazardSpec.Circle(new Vector2(4f, 0f), 5f, 2f, 5f, id: 0x2001u, actionId: 40001u));
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void FloorDirtyCoalescer_DeduplicatesCountsClustersAndAllocatesZero()
    {
        var coalescer = new FloorDirtyCoalescer();
        Assert.True(coalescer.MarkDirtyCell(5, 5));
        Assert.False(coalescer.MarkDirtyCell(5, 5));
        Assert.True(coalescer.MarkDirtyCell(6, 5));
        Assert.True(coalescer.MarkDirtyCell(20, 20));
        Assert.Equal(3, coalescer.PendingCount);
        Assert.Equal(1, coalescer.CoalescedDuplicateCount);

        Span<ushort> flushed = stackalloc ushort[64];
        var n = coalescer.FlushTo(flushed);
        Assert.Equal(3, n);
        Assert.Equal(0, coalescer.PendingCount);
        Assert.Equal(2, coalescer.LastClusterCount); // {(5,5),(6,5)} + {(20,20)}

        // 稳态零堆分配。
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
        {
            coalescer.MarkDirtyRect(2, 2, 4, 4);
            coalescer.MarkDirtyCell(3, 3);
            _ = coalescer.FlushTo(flushed);
        }
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void RadarArenaClipCache_CachesByArenaFingerprintAndInvalidatesOnChange()
    {
        var ws = new ArenaClipWorkspace();
        var cache = new MechanicsRadarOverlayRenderer.RadarArenaClipCache();
        var outer = ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f);
        var holeA = ArenaBounds.CreateCircle(new Vector2(5f, 0f), 3f, playerEdgeInsetYalms: 0f);
        var holeB = ArenaBounds.CreateCircle(new Vector2(-5f, 0f), 4f, playerEdgeInsetYalms: 0f);
        var arenaA = ArenaBounds.CreateComposite(outer, [holeA]);
        var arenaB = ArenaBounds.CreateComposite(outer, [holeB]);
        var fpA = ArenaTopologyResolver.ComputeArenaFingerprint(in arenaA);
        var fpB = ArenaTopologyResolver.ComputeArenaFingerprint(in arenaB);
        Assert.NotEqual(fpA, fpB);

        Assert.True(cache.TryPrepare(in arenaA, fpA, ws));
        Assert.Equal(1L, cache.MissCount);
        Assert.Equal(0L, cache.HitCount);
        Assert.True(cache.CachedPolygonCount > 0);

        // 相同指纹命中缓存且零堆分配。
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            Assert.True(cache.TryPrepare(in arenaA, fpA, ws));
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(1L, cache.MissCount);
        Assert.Equal(64L, cache.HitCount);

        // 指纹变化立即失效重裁切。
        Assert.True(cache.TryPrepare(in arenaB, fpB, ws));
        Assert.Equal(2L, cache.MissCount);
        Assert.Equal(fpB, cache.CachedFingerprint);
    }

    [Fact]
    public void AppendDynamicRadarHazards_DoesNotDropDistinctNonZeroIdsAndAllocatesZero()
    {
        var hazards = new RadarHazardItem[RadarRenderSnapshot.MaxHazards];
        var existing = HazardPrimitive.CreateCircle(new Vector2(2f, 0f), 4f, 10f, 14f, HazardCertainty.DeterministicStatic, ownerEntityId: 100UL, id: 5001u) with { ActionId = 0u, DangerWeight = 1f };
        hazards[0] = new RadarHazardItem(existing, 4f, 0u, 5001u, HazardSourceKind.Declarative, 0f);

        var raw = new HazardPrimitive[]
        {
            HazardPrimitive.CreateCircle(new Vector2(2f, 0f), 4f, 10f, 14f, HazardCertainty.AllyOwnedDynamic, ownerEntityId: 100UL, id: 5001u) with { ActionId = 0u, DangerWeight = 1f },
            HazardPrimitive.CreateCircle(new Vector2(8f, 0f), 4f, 10f, 14f, HazardCertainty.AllyOwnedDynamic, ownerEntityId: 100UL, id: 5002u) with { ActionId = 0u, DangerWeight = 1f },
        };

        // Warmup + assert distinct non-zero ID 5002u is NOT dropped even with identical OwnerEntityId/Kind/ActionId=0.
        var total = TacticalPlannerRuntime.AppendDynamicRadarHazards(hazards, writtenHazards: 1, raw, suppressKnockbackDependent: false, nowSec: 10f, playerY: 0f);
        Assert.Equal(2, total);
        Assert.Equal(5001u, hazards[0].RuleId);
        Assert.Equal(5002u, hazards[1].RuleId);

        // Zero-alloc check.
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 64; i++)
            _ = TacticalPlannerRuntime.AppendDynamicRadarHazards(hazards, writtenHazards: 1, raw, suppressKnockbackDependent: false, nowSec: 10f, playerY: 0f);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
