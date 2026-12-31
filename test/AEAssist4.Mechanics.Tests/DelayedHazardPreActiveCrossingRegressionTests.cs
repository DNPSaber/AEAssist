using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 静态延迟快照 AoE 在尚未进入快照缓冲窗前允许直线穿出、进入快照缓冲窗后仍严格拒绝深入/晚脱出的求解器行为回归测试。
/// </summary>
public sealed class DelayedHazardPreActiveCrossingRegressionTests
{
    [Fact]
    public void DelayedStaticPuddleCluster_BeforeSnapshotCushion_WalksStraightThroughToMandatoryGoalWithoutDetour()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var nowSec = 47.25f;
        // 8 颗中心诱导黄圈在 49.24s 激活（49.59s 结束），距 nowSec 尚有 1.99s，在进入快照缓冲窗（48.89s）前直线即可彻底穿出。
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(101.5f, 98.8f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(97.8f, 96.9f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(99.6f, 100.3f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(100.5f, 101.6f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(99.2f, 100.1f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(100.4f, 100.5f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(100.4f, 99.4f), 5.0f, startSec: 49.24f, endSec: 49.59f),
            HazardPrimitive.CreateCircle(new Vector2(99.4f, 100.5f), 5.0f, startSec: 49.24f, endSec: 49.59f)
        ];

        var goalAnchor = new Vector2(91.9f, 91.9f);
        var goal = GoalSpec.CreateSoakDisk(goalAnchor, effectiveRadiusYalms: 1.8f, soakWeight: 8.0f) with { DeadlineSec = 50.6f };
        var player = new SolverPlayerState
        {
            Position = new Vector2(101.6f, 98.8f),
            MoveSpeedYalmsPerSec = 6.0f
        };

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec, SolverConfig.Default);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.NeedsMove);
        // 必须直接向西北目标前进，不得因未激活的 (97.8,96.9) 黄圈先反向逃向东北/东侧绕大圈。
        Assert.True(res.NextWaypoint.X < player.Position.X - 3.0f && res.NextWaypoint.Y < player.Position.Y - 3.0f,
            $"Expected direct NW move toward {goalAnchor}, got nextWp={res.NextWaypoint}, target={res.TargetPoint}, tier={res.Tier}.");
        Assert.True(Vector2.Distance(res.TargetPoint, goalAnchor) <= 2.2f,
            $"Expected target on NW goal {goalAnchor}, got {res.TargetPoint} (tier={res.Tier}).");
    }

    [Fact]
    public void DelayedStaticPuddle_WhenCannotExitBeforeStartSec_StillRejectsStraightCrossing()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var nowSec = 48.8f;
        // 仅剩 0.30s 到 StartSec（已进入 SnapshotCushionSec=0.35s），直线穿过 (97.8,96.9) 到达 (91.9,91.9) 在 StartSec 时仍在圈内。
        HazardPrimitive[] hazards =
        [
            HazardPrimitive.CreateCircle(new Vector2(97.8f, 96.9f), 5.0f, startSec: 49.1f, endSec: 49.6f)
        ];

        var goalAnchor = new Vector2(91.9f, 91.9f);
        var goal = GoalSpec.CreateSoakDisk(goalAnchor, effectiveRadiusYalms: 1.8f, soakWeight: 8.0f) with { DeadlineSec = 50.6f };
        var player = new SolverPlayerState
        {
            Position = new Vector2(101.6f, 98.8f),
            MoveSpeedYalmsPerSec = 6.0f
        };

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var res = solver.Solve(ws, in domain, hazards, in goal, in player, nowSec, SolverConfig.Default);

        // 此时距 StartSec 仅 0.30s，穿圆中心必然在快照时仍在圈内，因此首航点绝不能直接向圆心深入。
        var distStartToCenter = Vector2.Distance(player.Position, new Vector2(97.8f, 96.9f));
        var stepPos = Vector2.Lerp(player.Position, res.NextWaypoint, MathF.Min(1f, 1.8f / MathF.Max(0.01f, Vector2.Distance(player.Position, res.NextWaypoint))));
        var distStepToCenter = Vector2.Distance(stepPos, new Vector2(97.8f, 96.9f));
        Assert.True(distStepToCenter >= distStartToCenter - 0.15f,
            $"Must not step deeper into imminent puddle (0.30s to StartSec): startDist={distStartToCenter:F2}, stepDist={distStepToCenter:F2}, nextWp={res.NextWaypoint}.");
    }
}
