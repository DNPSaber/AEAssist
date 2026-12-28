using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>多波求解须保留反向威胁，同时避免显式预告和主列表重复占用前瞻槽。</summary>
public sealed class DirectionalWaveLookaheadTests
{
    [Theory]
    [InlineData(11u)]
    [InlineData(12u)]
    public void OppositeConesRemainInBothHalvesEvenIfSourceIdIsReused(uint secondId)
    {
        var north = HazardPrimitive.CreateCone(Vector2.Zero, MathF.PI, 12f, 0.25f, 4f, 4.35f, id: 11);
        var duplicate = north with { Id = 13, FacingRadians = -MathF.PI };
        var south = north with { Id = secondId, FacingRadians = 0f };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var player = SolverPlayerState.Standing(new Vector2(10f, 0f), 6f);
        var workspace = new SolverWorkspace();

        _ = new HybridAvoidanceSolver().Solve(workspace, in domain, [duplicate, south],
            HardConstraintBuffer.Empty, CombatValueField.None, in player, 0f, SolverConfig.Default, [north]);

        var waves = workspace.ActiveFutureHazards.ToArray();
        Assert.Equal(2, waves.Length);
        Assert.Single(waves, h => h.SignedDistance(new Vector2(0f, -6f)) < 0f);
        Assert.Single(waves, h => h.SignedDistance(new Vector2(0f, 6f)) < 0f);
    }
}
