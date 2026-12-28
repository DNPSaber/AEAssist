using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>通用空间价值区集合、HazardGeometrySoa 与 JobStationCatalog / 量谱槽位读取行为测试。</summary>
public sealed class SpatialValueZoneAndSoaTests
{
    [Fact]
    public void SpatialValueZoneSet_CoexistsWithoutEvictingPartyBuffWhenSelfAnchorPresent()
    {
        var set = SpatialValueZoneSet.Empty;
        var selfAnchor = SpatialValueZone.CreateCircle(
            JobZoneTags.SelfCastSpeedAura, Vector2.Zero, 2.85f, 50.0f,
            ZonePriorityLayer.SelfAnchor,
            ZoneFlags.IsPrimarySelfAnchor | ZoneFlags.SampleBoundaryRing | ZoneFlags.SuppressExtraClearance,
            edgeSoftWeightScale: 0.15f, boundarySampleCount: 12);
        var partyBubble = SpatialValueZone.CreateCircle(
            JobZoneTags.FriendlyMitigationBubble, new Vector2(1f, 0f), 8.0f, 4.0f,
            ZonePriorityLayer.PartyBuff, ZoneFlags.None);
        var softDrift = SpatialValueZone.CreateCircle(
            JobZoneTags.ChoreographySoftDrift, new Vector2(10f, 0f), 1.5f, 0f,
            ZonePriorityLayer.SoftDrift, ZoneFlags.AllowPrePosSoftDrift,
            slopeWeight: 3.0f, maxPenaltyCap: 9.0f);

        Assert.True(set.TryAdd(in selfAnchor));
        Assert.True(set.TryAdd(in partyBubble));
        Assert.True(set.TryAdd(in softDrift));
        Assert.Equal(3, set.Count);

        Assert.True(set.TryGetPrimarySelfAnchor(out var foundSelf));
        Assert.Equal(JobZoneTags.SelfCastSpeedAura, foundSelf.ZoneTagId);
        Assert.True(set.TryGetByTag(JobZoneTags.FriendlyMitigationBubble, out _));
        Assert.True(set.TryGetSoftDriftZone(out _));

        // 离开自身锚点但仍在罩子内：仅累计自身锚点惩罚。
        var midPt = new Vector2(5f, 0f);
        Assert.True(set.ComputeAnchorPenalty(midPt, 0f) >= 50.0f);
        Assert.True(set.ComputeAnchorPenalty(midPt, 0f) < 54.0f);

        // 同时离开自身锚点与友方罩子：两者惩罚叠加（不再单槽覆盖）。
        var farPt = new Vector2(12f, 0f);
        Assert.True(set.ComputeAnchorPenalty(farPt, 0f) >= 54.0f);
        Assert.Equal(0.15f, set.ComputeMinEdgeSoftWeightScale(Vector2.Zero, 0f), 3);
    }

    [Fact]
    public void HazardGeometrySoa_RoundTripsSimplePolygonLoSAndKnockbackPreImage()
    {
        var soa = new HazardGeometrySoa(capacity: 16);
        var circle = HazardPrimitive.CreateCircle(new Vector2(2f, -3f), 5.0f, 1.0f, 3.0f, id: 10u);
        var kb = HazardPrimitive.CreateKnockbackPreImage(
            KnockbackPreImageMode.RadialInCircle, Vector2.Zero, Vector2.Zero,
            pushDistanceYalms: 10f, arenaEffectiveParam1: 20f, arenaEffectiveParam2: 20f,
            arenaRotationRadians: 0f, startSec: 2.0f, endSec: 4.0f, id: 20u);
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        kb = kb with { PreImageArena = arena };

        ReadOnlySpan<HazardPrimitive> src = [circle, kb];
        soa.CopyFrom(src);

        Assert.Equal(2, soa.Count);
        Assert.Equal(HazardGeometrySoa.NoAux, soa.AuxIndex[0]);
        Assert.NotEqual(HazardGeometrySoa.NoAux, soa.AuxIndex[1]);
        Assert.True((soa.Flags[1] & HazardGeometrySoa.FlagSkipInWindowSdf) != 0);

        var rt0 = soa.ReadPrimitive(0);
        Assert.Equal(10u, rt0.Id);
        Assert.Equal(HazardKind.Circle, rt0.Kind);
        Assert.Equal(5.0f, rt0.Param1, 3);

        var rt1 = soa.ReadPrimitive(1);
        Assert.Equal(20u, rt1.Id);
        Assert.Equal(HazardKind.KnockbackPreImage, rt1.Kind);
        Assert.Equal(20f, rt1.PreImageArena.Param1, 3);

        soa.Clear();
        Assert.Equal(0, soa.Count);
        Assert.Equal(0, soa.PreImagePoolCount);
        Assert.Equal(default, soa.PreImageArenaPool[0]);
    }

    [Fact]
    public void HazardGeometrySoa_PreservesWallShelterAndPreemptionAcrossSlotReuse()
    {
        var soa = new HazardGeometrySoa(capacity: 1, loSPoolCapacity: 1);
        LineOfSightSegmentBlockerBuffer8 walls = default;
        walls[0] = new LineOfSightSegmentBlocker(new Vector2(-4f, 6f), new Vector2(4f, 6f));
        var los = HazardPrimitive.CreateLineOfSight(new LineOfSightShelterSpec
        {
            Mode = LineOfSightMode.Radial,
            MaxRangeYalms = 20f,
            SegmentBlockers = walls,
            SegmentBlockerCount = 1,
            EndSec = 5f
        }) with { SuppressSpatialPreemptionJitter = true };
        var behind = new Vector2(0f, 10f);
        Assert.True(los.SignedDistance(behind) > 0f);

        soa.CopyFrom([los]);
        var restored = soa.ReadPrimitive(0);
        Assert.Equal(los.SignedDistance(behind), restored.SignedDistance(behind));
        Assert.True(restored.SignedDistance(new Vector2(0f, 3f)) < 0f);
        Assert.True(restored.SuppressSpatialPreemptionJitter);

        soa.CopyFrom([los with { LoSSegmentBlockerCount = 0, SuppressSpatialPreemptionJitter = false }]);
        var exposed = soa.ReadPrimitive(0);
        Assert.True(exposed.SignedDistance(behind) < 0f);
        Assert.False(exposed.SuppressSpatialPreemptionJitter);
    }

    [Fact]
    public void JobStationCatalog_And_CustomGaugeSlotReader_ExposeExpectedFacts()
    {
        Assert.True(JobStationCatalog.TryGetByEntityDataId(JobStationCatalog.LeyLinesAnchorDataId, out var ll));
        Assert.Equal(JobZoneTags.SelfCastSpeedAura, ll.ZoneTagId);
        Assert.Equal(2.85f, ll.EffectiveRadiusYalms, 3);
        Assert.Equal(12, ll.BoundarySampleCount);
        Assert.True(ll.IsSelfAnchor);

        Assert.True(JobStationCatalog.TryGetByEntityDataId(JobStationCatalog.AsylumBubbleDataId, out var asylum));
        Assert.Equal(JobZoneTags.FriendlyMitigationBubble, asylum.ZoneTagId);
        Assert.False(asylum.IsSelfAnchor);

        var drgPayload = new JobGaugePayload(JobGaugeKind.Dragoon, 1, null)
        {
            Dragoon = new DragoonGauge(2, 1, true, 12_000)
        };
        Assert.True(JobCatalog.TryReadCustomGaugeField(JobId.Dragoon, in drgPayload, slot: 2, out var lifeActive));
        Assert.Equal(1, lifeActive);

        var samPayload = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(55, 1, SamuraiSen.None, SamuraiKaeshi.None)
        };
        Assert.True(JobCatalog.TryReadCustomGaugeField(JobId.Samurai, in samPayload, slot: 0, out var kenki));
        Assert.Equal(55, kenki);
    }

    [Fact]
    public void MobilityLease_SaturatesExpiryAndRejectsNonPositiveTimestamps()
    {
        var lease = MobilityLease.Grant(7419u, MobilityUsageFlags.ReturnToAnchor, validWindowMs: 5_000, issuedAtMs: long.MaxValue - 10);
        Assert.Equal(long.MaxValue, lease.ExpiresAtMs);

        var unissued = MobilityLease.Grant(7419u, MobilityUsageFlags.ReturnToAnchor, validWindowMs: 5_000, issuedAtMs: 0L);
        Assert.True(unissued.IsExpiredAt(1000L));

        var valid = MobilityLease.Grant(7419u, MobilityUsageFlags.ReturnToAnchor, validWindowMs: 5_000, issuedAtMs: 1000L);
        Assert.True(valid.IsExpiredAt(0L));
        Assert.False(valid.IsExpiredAt(3000L));
        Assert.True(valid.IsExpiredAt(7000L));
    }
}
