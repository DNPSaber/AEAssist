using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>用实测位置变化和宿主缓存验证，临近结算时不能在场边的圈内点和可走的圈外点间反复换向。</summary>
public sealed class WallCircleDispatchTests
{
    [Theory]
    [InlineData(6f, false)]
    [InlineData(6f, true)]
    [InlineData(7.8f, true)]
    public void ExpiringCircleDoesNotPullTheNextWaypointBackToTheWall(float speed, bool preview)
    {
        var config = new Configuration();
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.Coop.SnapshotCushionSec = 0.45f;
        config.Mechanics.Coop.ExtraSafetyClearanceYalms = 1f;
        using var dispatcher = new MechanicsSolveDispatcher(config, new StopwatchComputeClock());
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var domain = WalkableDomain.FromArena(arena);
        var center = new Vector2(-17.777f, 5.203f);
        var enemy = new Vector2(9.476f, 0.259f);
        var value = CombatValueField.CreateCaster(enemy, 5.5f, false, 0f, 0f, default, maxRangeYalms: 24f, softMarginYalms: 0.75f);
        var goal = GoalSpec.CreateRangedCircle(enemy, 29.5f, 2f) with { SoftMarginYalms = 0.75f, EdgeSoftWeight = 0.5f };

        SolverResult Solve(int ms, Vector2 position, float remaining)
        {
            var now = ms / 1000f;
            var player = SolverPlayerState.Standing(position, speed) with
            {
                EffectiveGcdSec = 2.47f, NextCastDurationSec = 1.5f, StopFlushMarginSec = 0.06f
            };
            var circle = HazardPrimitive.CreateCircle(center, 8f, now + remaining - 0.35f, now + remaining, id: 1);
            return dispatcher.SolveFrame(in domain, in arena, [circle], in goal, in player, now, ms,
                Vector2.Zero, 1.57f, default, playerInDangerHint: true, turretModeEnabled: true,
                futureHazards: preview && circle.StartSec > now + 0.15f ? [circle] : [], combatValue: value);
        }

        // 预备帧只用于让宿主自然生成可走的圈外目标，原始记录没有逐帧保存承诺。
        var seed = Solve(1000, new Vector2(-17.202f, 6.144f), 1.55f);
        Assert.True(seed.NeedsMove && Vector2.Distance(seed.TargetPoint, center) >= 8f);
        var previous = seed.TargetPoint;
        (int Ms, float X, float Z)[] samples =
        [
            (2313, -17.907f, 5.225f), (2326, -17.968f, 5.194f),
            (2333, -17.933f, 5.216f), (2340, -17.970f, 5.195f),
            (2347, -17.934f, 5.216f), (2353, -17.962f, 5.200f),
            (2358, -17.934f, 5.214f), (2363, -17.960f, 5.199f)
        ];

        foreach (var (ms, x, z) in samples)
        {
            var result = Solve(ms, new Vector2(x, z), 0.30f);
            Assert.True(result.NeedsMove);
            Assert.True(domain.ContainsWalkable(result.TargetPoint, ms / 1000f));
            Assert.True(Vector2.Distance(result.NextWaypoint, center) >= 8f, $"At {ms}ms the next waypoint was {result.NextWaypoint}.");
            Assert.True(Vector2.Distance(result.TargetPoint, center) >= 8f);
            Assert.InRange(Vector2.Distance(previous, result.TargetPoint), 0f, 2f);
            previous = result.TargetPoint;
        }
    }
}
