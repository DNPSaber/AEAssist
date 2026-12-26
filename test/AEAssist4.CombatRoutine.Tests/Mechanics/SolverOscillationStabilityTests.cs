using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 求解器抗抖动稳定性回归测试：覆盖月环近/远对侧翻转、跨层 L0/L2 窄缝切换、
/// 安全优先零延迟抢占以及高重叠不可规避（Unavoidable）对称平局防抖。
/// </summary>
public sealed class SolverOscillationStabilityTests
{
    [Fact]
    public void SafeTargetHysteresis_HoldsCommittedDonutSideDuringMarginalFrames_AgainstLargeFlip()
    {
        var arenaCenter = new Vector2(68f, -124f);
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(arenaCenter, 19.5f));
        var donutCenter = new Vector2(58f, -117.021f);
        var donut = HazardPrimitive.CreateDonut(donutCenter, innerRadiusYalms: 5.0f, outerRadiusYalms: 60.0f, startSec: 2.5f, endSec: 5.5f, id: 25237u);
        ReadOnlySpan<HazardPrimitive> hazards = [donut];

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        var startPos = new Vector2(60.16f, -129.53f);
        var nearCommitted = new Vector2(58.725f, -121.311f);
        // 预先注入近侧已承诺安全目标（t=0.0s），模拟 T952 F8 15ms 后对侧远点竞争。
        solver.ApplyExternalCommitment(hasSafeTarget: true, safeTargetXZ: nearCommitted, safeTargetSec: 0.0f);

        var player = SolverPlayerState.Standing(startPos, moveSpeedYalmsPerSec: 7.8f);
        var res1 = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0.05f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res1.Tier);
        Assert.True(
            Vector2.Distance(res1.TargetPoint, nearCommitted) <= 1.0f,
            $"Expected solver to hold near committed Donut edge {nearCommitted}, got {res1.TargetPoint} (dist={Vector2.Distance(res1.TargetPoint, nearCommitted):F2}y).");

        // 连续微幅推进 10 帧（0.05s..0.40s），绝不得翻转到月环远端 (z > -117)。
        for (var i = 1; i <= 7; i++)
        {
            var t = 0.05f + (i * 0.05f);
            var pos = Vector2.Lerp(startPos, nearCommitted, i * 0.06f);
            var stepPlayer = SolverPlayerState.Standing(pos, moveSpeedYalmsPerSec: 7.8f);
            var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in stepPlayer, nowSec: t, in cfg);
            Assert.True(
                res.TargetPoint.Y < donutCenter.Y,
                $"Frame {i} (t={t:F2}s) flipped across Donut center to far side {res.TargetPoint}.");
        }
    }

    [Fact]
    public void SafeTargetHysteresis_HoldsCrossTierTargetAcrossMarginalConeWedgeFrames()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(68f, -124f), 19.5f));
        var origin = new Vector2(67.979f, -134.02f);
        // 构造 T952 F8 类似的 12 方向辐射锥（间隔 30°，半角 10°）。
        var cones = new HazardPrimitive[12];
        for (var i = 0; i < 12; i++)
        {
            cones[i] = HazardPrimitive.CreateCone(
                origin,
                facingRadians: i * (MathF.PI / 6f),
                radiusYalms: 40.5f,
                halfAngleRadians: 0.175f,
                startSec: 0.5f,
                endSec: 4.5f,
                id: 25238u + (uint)i);
        }

        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        var startPos = new Vector2(74.941f, -130.242f);
        var p0 = SolverPlayerState.Standing(startPos, moveSpeedYalmsPerSec: 6.0f);
        var first = solver.Solve(ws, in domain, cones, GoalSpec.None(), in p0, nowSec: 0.0f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, first.Tier);
        var committed = first.TargetPoint;

        var switches = 0;
        var prevTarget = committed;
        for (var i = 1; i <= 10; i++)
        {
            var t = i * 0.04f;
            var pos = startPos + new Vector2(0.08f * MathF.Sin(i * 1.7f), 0.08f * MathF.Cos(i * 1.3f));
            var step = SolverPlayerState.Standing(pos, moveSpeedYalmsPerSec: 6.0f);
            var res = solver.Solve(ws, in domain, cones, GoalSpec.None(), in step, nowSec: t, in cfg);
            Assert.True(res.TargetMinHazardSdf >= 0f);
            if (Vector2.Distance(res.TargetPoint, prevTarget) > 3.5f)
                switches++;
            prevTarget = res.TargetPoint;
        }

        Assert.Equal(0, switches);
    }

    [Fact]
    public void SafeTargetHysteresis_SwitchesImmediatelyWithZeroDwellWhenHeldTargetBecomesUnsafe()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        var oldSafe = new Vector2(8f, 0f);
        solver.ApplyExternalCommitment(hasSafeTarget: true, safeTargetXZ: oldSafe, safeTargetSec: 0.0f);

        // t=0.05s（仍在 0.45s 最小承诺窗内）：新大圆直接覆盖 oldSafe，必须立即零延迟改道至安全点。
        var hazardOnCommitted = HazardPrimitive.CreateCircle(oldSafe, radiusYalms: 6.0f, startSec: 1.5f, endSec: 5.5f, id: 7001u);
        ReadOnlySpan<HazardPrimitive> hazards = [hazardOnCommitted];
        var player = SolverPlayerState.Standing(new Vector2(2f, 0f), moveSpeedYalmsPerSec: 6.0f);

        var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec: 0.05f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.TargetMinHazardSdf >= 0f);
        Assert.True(
            Vector2.Distance(res.TargetPoint, oldSafe) >= 6.0f,
            $"Unsafe held target {oldSafe} should be abandoned immediately, got {res.TargetPoint}.");
    }

    [Fact]
    public void EmergencyEscape_HoldsDirectionAcrossSymmetricOverlapAndUpgradesImmediatelyToSafeSpot()
    {
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f));
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default;

        // 对称全覆盖高重叠不可规避场景：左右两侧均处于相同深度威胁中。
        var centerBig = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 25f, startSec: 0.1f, endSec: 2.0f, id: 8001u);
        ReadOnlySpan<HazardPrimitive> hazards = [centerBig];
        var p0 = SolverPlayerState.Standing(Vector2.Zero, moveSpeedYalmsPerSec: 6.0f);

        var first = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in p0, nowSec: 0.0f, in cfg);
        Assert.Equal(SolveTier.Unavoidable, first.Tier);
        var committed = first.TargetPoint;
        var signX = committed.X >= 0f ? 1f : -1f;

        // 连续 6 帧微幅横移（0.05s..0.30s）：不得在对称平局间左右大跳翻转。
        for (var i = 1; i <= 6; i++)
        {
            var t = i * 0.05f;
            var pos = new Vector2(-signX * 0.15f * i, 0.05f * (i % 2 == 0 ? 1f : -1f));
            var step = SolverPlayerState.Standing(pos, moveSpeedYalmsPerSec: 6.0f);
            var res = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in step, nowSec: t, in cfg);
            Assert.Equal(SolveTier.Unavoidable, res.Tier);
            Assert.True(
                Vector2.Distance(res.TargetPoint, committed) <= 1.5f,
                $"Unavoidable frame {i} flipped from {committed} to {res.TargetPoint}.");
        }

        // 一旦出现真正安全点（sdf >= 0），立即零延迟跳出应急锁定。
        var smallerCircle = HazardPrimitive.CreateCircle(Vector2.Zero, radiusYalms: 5.0f, startSec: 2.0f, endSec: 4.5f, id: 8002u);
        ReadOnlySpan<HazardPrimitive> escapable = [smallerCircle];
        var pEsc = SolverPlayerState.Standing(Vector2.Zero, moveSpeedYalmsPerSec: 6.0f);
        var esc = solver.Solve(ws, in domain, escapable, GoalSpec.None(), in pEsc, nowSec: 0.35f, in cfg);
        Assert.NotEqual(SolveTier.Unavoidable, esc.Tier);
        Assert.True(esc.TargetMinHazardSdf >= 0f);
    }
}
