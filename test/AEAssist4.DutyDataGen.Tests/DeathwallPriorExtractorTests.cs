using System.Numerics;
using AEAssist4.DutyDataGen.Lumina;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

public sealed class DeathwallPriorExtractorTests
{
    [Fact]
    public void FruLikeAssets_PrefersVisualWallAndCenteredEventRange_OverLargerMapRange()
    {
        var mapRanges = new List<RawRangeEvidence>
        {
            new("planmap.lgb", "planmap", "MapRange", 1, "MapRange_Main", "TriggerBoxShapeCylinder", 10, true, 100f, 0f, 100f, 23f, 23f, 0f)
        };
        var eventRanges = new List<RawRangeEvidence>
        {
            new("planmap.lgb", "planmap", "EventRange", 2, "ER_Arena", "TriggerBoxShapeCylinder", 1, false, 100f, 0f, 100f, 20.5f, 20.5f, 0f)
        };
        var visualModels = new List<RawVisualModelEvidence>
        {
            new("bg.lgb", "bg", "", "bg/n4gw/bgparts/n4gw_a0_wall1.mdl", "wall1", 3, "None", false, "wall", "Wall", 100f, 0f, 100f, 20.0f, 20.0f, 20.0f, 100f, 100f)
        };
        var warnings = new List<string>();

        var prior = DeathwallPriorExtractor.SynthesizePrior(mapRanges, eventRanges, visualModels, [], warnings);

        Assert.Equal("Unverified", prior.Status);
        Assert.True(prior.ShouldOverrideWithReplayOrRuntime);
        Assert.Equal(PriorShapeKind.Circle, prior.Shape);
        Assert.Equal(100f, prior.CenterX);
        Assert.Equal(100f, prior.CenterZ);
        Assert.Equal(20.0f, prior.RadiusYalms);
        Assert.Equal(23.0f, prior.MapRangeEnvelopeRadiusYalms);
        Assert.Equal(PriorConfidenceLevel.MediumPrior, prior.Confidence);
        Assert.Equal("visual_wall_model", prior.EvidenceSource);
        Assert.Contains("--center 100,100 --shape circle", prior.SuggestedPhase1Args, StringComparison.Ordinal);
    }

    [Fact]
    public void TopLikeAssets_NoEventRange_FallsBackToMapRangeEnvelopeWithWarning()
    {
        var mapRanges = new List<RawRangeEvidence>
        {
            new("planmap.lgb", "planmap", "MapRange", 1, "MapRange_Z3OZ", "TriggerBoxShapeCylinder", 10, true, 100f, 0f, 100f, 23f, 23f, 0f)
        };
        var warnings = new List<string>();

        var prior = DeathwallPriorExtractor.SynthesizePrior(mapRanges, [], [], [], warnings);

        Assert.Equal(PriorShapeKind.Circle, prior.Shape);
        Assert.Equal(20.5f, prior.RadiusYalms);
        Assert.Equal(23.0f, prior.MapRangeEnvelopeRadiusYalms);
        Assert.Equal(PriorConfidenceLevel.RoughPrior, prior.Confidence);
        Assert.Equal("map_range_envelope_fallback", prior.EvidenceSource);
        Assert.NotEmpty(warnings);
    }

    [Fact]
    public void M5SLikeAssets_BoxMapRange_ProducesRectPriorAndRoughConfidence()
    {
        var mapRanges = new List<RawRangeEvidence>
        {
            new("planmap.lgb", "planmap", "MapRange", 1, "MapRange_X6R5", "TriggerBoxShapeBox", 10, true, 100f, 0f, 100f, 25f, 25f, 0f)
        };
        var warnings = new List<string>();

        var prior = DeathwallPriorExtractor.SynthesizePrior(mapRanges, [], [], [], warnings);

        Assert.Equal(PriorShapeKind.Rect, prior.Shape);
        Assert.Null(prior.RadiusYalms);
        Assert.Equal(22.5f, prior.HalfWidthYalms);
        Assert.Equal(22.5f, prior.HalfLengthYalms);
        Assert.Equal(PriorConfidenceLevel.RoughPrior, prior.Confidence);
        Assert.Contains("--shape rect", prior.SuggestedPhase1Args, StringComparison.Ordinal);
    }

    [Fact]
    public void M8SLikeAssets_NoisyEventRanges_FiltersPortalsPillarsAndFullArenaTriggers()
    {
        var mapRanges = new List<RawRangeEvidence>
        {
            new("planmap.lgb", "planmap", "MapRange", 1, "MapRange_Main", "TriggerBoxShapeCylinder", 10, true, 100f, 0f, 100f, 23f, 23f, 0f)
        };
        var eventRanges = new List<RawRangeEvidence>
        {
            new("planmap.lgb", "planmap", "EventRange", 2, "Portal_N", "TriggerBoxShapeCylinder", 1, true, 100f, 0f, 115f, 1.0f, 1.0f, 0f),
            new("planmap.lgb", "planmap", "EventRange", 3, "Pillar_1", "TriggerBoxShapeCylinder", 1, true, 108f, 0f, 100f, 5.0f, 5.0f, 0f),
            new("planmap.lgb", "planmap", "EventRange", 4, "Platform_Off", "TriggerBoxShapeCylinder", 1, true, 120f, 0f, 100f, 8.0f, 8.0f, 0f),
            new("planmap.lgb", "planmap", "EventRange", 5, "FullArena", "TriggerBoxShapeCylinder", 1, true, 100f, 0f, 100f, 50.0f, 50.0f, 0f),
        };
        var warnings = new List<string>();

        var prior = DeathwallPriorExtractor.SynthesizePrior(mapRanges, eventRanges, [], [], warnings);

        Assert.Equal("map_range_envelope_fallback", prior.EvidenceSource);
        Assert.Equal(PriorConfidenceLevel.RoughPrior, prior.Confidence);
        Assert.Equal(20.5f, prior.RadiusYalms);
    }

    [Fact]
    public void InstancedWallRing_ClusteredByAssetPath_EstimatesRingRadius()
    {
        var center = new Vector2(100f, 100f);
        var models = new List<RawVisualModelEvidence>();
        for (var i = 0; i < 8; i++)
        {
            var angle = MathF.Tau * i / 8f;
            var wx = center.X + MathF.Cos(angle) * 20.0f;
            var wz = center.Y + MathF.Sin(angle) * 20.0f;
            models.Add(new RawVisualModelEvidence(
                "bg.lgb", "bg", "bg/shared/wall_seg.sgb", "bg/shared/bgparts/seg_wall.mdl", $"seg_{i}", (uint)i,
                "None", false, "wall", "Wall", wx, 0f, wz, 3f, 1f, 2f, wx, wz));
        }

        var clusters = DeathwallPriorExtractor.BuildVisualRingClusters(models, center);
        Assert.Single(clusters);
        Assert.Equal(8, clusters[0].InstanceCount);
        Assert.InRange(clusters[0].EstimatedRadiusYalms, 19.9f, 20.1f);
        Assert.True(clusters[0].RadiusStdDevYalms < 0.1f);

        var prior = DeathwallPriorExtractor.SynthesizePrior([], [], models, clusters, []);
        Assert.Equal("visual_wall_ring_cluster", prior.EvidenceSource);
        Assert.Equal(PriorShapeKind.Circle, prior.Shape);
        Assert.InRange(prior.RadiusYalms!.Value, 19.9f, 20.1f);
    }

    [Fact]
    public void KeywordClassifier_DistinguishesWallsFloorsAndExcludedScenery()
    {
        var (wallKw, wallTier) = DeathwallPriorExtractor.ClassifyVisualAssetKeyword("bg/n4gw/bgparts/n4gw_a0_wall1.mdl", "", "");
        Assert.Equal("wall", wallKw);
        Assert.Equal("Wall", wallTier);

        var (floKw, floTier) = DeathwallPriorExtractor.ClassifyVisualAssetKeyword("bg/n4gw/bgparts/n4gw_a0_flo1.mdl", "", "");
        Assert.Equal("flo", floKw);
        Assert.Equal("Floor", floTier);

        var (skyKw, skyTier) = DeathwallPriorExtractor.ClassifyVisualAssetKeyword("bg/n4gw/bgparts/n4gw_sky_wall.mdl", "", "");
        Assert.Null(skyKw);
        Assert.Null(skyTier);

        var (pilKw, pilTier) = DeathwallPriorExtractor.ClassifyVisualAssetKeyword("bg/x6r8/bgparts/x6r8_pillar_ring.mdl", "", "");
        Assert.Null(pilKw);
        Assert.Null(pilTier);
    }
}
