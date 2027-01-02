using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// 针对 Issue #215 (T837) 与 T1063 流程几何、看门狗尺蠖循环、斜坡直走误抑制、治疗等待超时冷却与占用帧阶段保真的回归测试。
/// </summary>
public sealed class DutyFlowIssue215And1063RegressionTests
{
    private static string FindFlowPath(string dutyKey)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", dutyKey, "flow.json");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Unable to locate data/packs/_official/duties/{dutyKey}/flow.json.");
    }

    private static DutyFlowDocument LoadOfficialFlow(string dutyKey)
    {
        var json = File.ReadAllText(FindFlowPath(dutyKey));
        var doc = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        return doc!;
    }

    [Fact]
    public void OfficialFlow837HasSurfaceFloorYAndConvexHillCrestWaypoints()
    {
        var doc = LoadOfficialFlow("d01holminster");

        // 以离线静态碰撞审计的地面高度为准。
        const float floorTolerance = 0.15f;
        var wp29 = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_29");
        Assert.Equal(0.243f, wp29.Position.Y, floorTolerance);

        var wp30 = Assert.Single(doc.Nodes, n => n.Id == "lgb_wp_30");
        Assert.Equal(1.883f, wp30.Position.Y, floorTolerance);
        Assert.NotEmpty(wp30.Waypoints);
        var uphillXZ = new Vector2(-14.293f, 185.252f);
        var uphill = Assert.Single(wp30.Waypoints, w => Vector2.Distance(new Vector2(w.X, w.Z), uphillXZ) <= floorTolerance);
        Assert.Equal(2.725f, uphill.Y, floorTolerance);

        // 从 lgb_wp_29 经山脊路点到 lgb_wp_30 再到 pull_7，每段相邻高差均不得超过 5.0y，且包含山脊高点。
        var pull7 = Assert.Single(doc.Nodes, n => n.Id == "pull_7");
        var chain = new List<Vector3> { wp29.Position.ToVector3() };
        chain.AddRange(wp30.Waypoints.Select(w => w.ToVector3()));
        chain.Add(wp30.Position.ToVector3());
        chain.Add(pull7.Position.ToVector3());

        Assert.Contains(wp30.Waypoints, w => w.Y >= 6.5f && w.Z is >= 155f and <= 175f);
        for (var i = 1; i < chain.Count; i++)
        {
            var dy = MathF.Abs(chain[i].Y - chain[i - 1].Y);
            Assert.True(dy <= 5.0f, $"Segment {i - 1}->{i} vertical jump too large: {dy:F3}y");
        }

        var boss2 = Assert.Single(doc.Nodes, n => n.Id == "boss_2_d012tesleenthe_forgiven");
        Assert.Equal(0f, boss2.Position.Y, precision: 3);
        Assert.NotNull(boss2.ArenaBounds);
        Assert.Equal(0f, boss2.ArenaBounds!.Center.Y, precision: 3);

        var chest15 = Assert.Single(doc.Nodes, n => n.Id == "chest_15");
        Assert.Equal(0f, chest15.Position.Y, precision: 3);
    }

    [Fact]
    public void OfficialFlow1063WaypointsProgressMonotonicallyWithoutBacktracking()
    {
        var doc = LoadOfficialFlow("d29keeper_of_the_lake");

        var wp7 = Assert.Single(doc.Nodes, n => n.Id == "wp_7");
        var boss1 = Assert.Single(doc.Nodes, n => n.Id == "boss_1_d291einhander");
        Assert.Single(wp7.Waypoints);

        var boss1Pos = boss1.Position.ToVector3();
        var wp7MidDist = Vector3.Distance(wp7.Waypoints[0].ToVector3(), boss1Pos);
        var wp7EndDist = Vector3.Distance(wp7.Position.ToVector3(), boss1Pos);
        Assert.True(wp7MidDist > wp7EndDist, $"wp_7 intermediate waypoint ({wp7MidDist:F2}y) must precede wp_7.position ({wp7EndDist:F2}y) toward boss_1.");

        var wp30 = Assert.Single(doc.Nodes, n => n.Id == "wp_30");
        var boss3 = Assert.Single(doc.Nodes, n => n.Id == "boss_3_d293midgardsormr");
        Assert.Equal(2, wp30.Waypoints.Count);

        var boss3Pos = boss3.Position.ToVector3();
        var d0 = Vector3.Distance(wp30.Waypoints[0].ToVector3(), boss3Pos);
        var d1 = Vector3.Distance(wp30.Waypoints[1].ToVector3(), boss3Pos);
        var dEnd = Vector3.Distance(wp30.Position.ToVector3(), boss3Pos);
        Assert.True(d0 > d1 && d1 > dEnd, $"wp_30 waypoints must approach boss_3 monotonically: {d0:F2} -> {d1:F2} -> {dEnd:F2}.");
    }

    [Fact]
    public void StuckWatchdogDoesNotResetToNormalOnMicroDeflectBurstWhileMacroNavIsFailing()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var target = new Vector3(0f, 0f, 100f);
        var pos = Vector3.Zero;

        Assert.Equal(StuckRecoveryStage.Normal, watchdog.Evaluate(pos, target - pos, true, nowSec: 0f, isExternallyPaused: false, isMacroNavFailing: true).Stage);

        // 3.1s 进入 MicroDeflect。
        var d1 = watchdog.Evaluate(pos, target - pos, true, nowSec: 3.1f, isExternallyPaused: false, isMacroNavFailing: true);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, d1.Stage);
        Assert.True(d1.ShouldDeflect);

        // 微偏推进 1.6y（>= StuckBubbleEscapeRadiusYalms=1.5y），但宏观 Navex 仍持续失败：
        // 不得重置为 Normal 导致下一帧再次停死 3.0s，应保持 MicroDeflect 并在 7.1s 平滑升阶至 NavexReplan。
        pos = new Vector3(1.0f, 0f, 1.3f);
        var d2 = watchdog.Evaluate(pos, target - pos, true, nowSec: 3.4f, isExternallyPaused: false, isMacroNavFailing: true);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, d2.Stage);
        Assert.True(d2.ShouldDeflect);
        Assert.False(d2.ShouldReplan);

        pos = new Vector3(1.8f, 0f, 2.8f);
        var d3 = watchdog.Evaluate(pos, target - pos, true, nowSec: 7.2f, isExternallyPaused: false, isMacroNavFailing: true);
        Assert.Equal(StuckRecoveryStage.NavexReplan, d3.Stage);
        Assert.True(d3.ShouldReplan);

        // 一旦 Navex 恢复（isMacroNavFailing=false）且产生有效脱离，立刻正常恢复为 Normal。
        pos = new Vector3(1.8f, 0f, 5.0f);
        var recovered = watchdog.Evaluate(pos, target - pos, true, nowSec: 7.5f, isExternallyPaused: false, isMacroNavFailing: false);
        Assert.Equal(StuckRecoveryStage.Normal, recovered.Stage);
    }

    [Fact]
    public void AutoSlopeBypassIsNotSuppressedByMicroDeflectRecoveryFromNavexFailure()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 837u,
            DutyKey = "slope_suppress_guard",
            DisplayName = "Slope Suppress Guard",
            MinLevel = 71,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "hill_node",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0f, 5.0f, 20f),
                    ToleranceYalms = 2.0f,
                    NavigationMode = DutyFlowNavigationMode.Auto
                }
            ]
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        var flatStart = new Vector3(0f, 0f, 60f); // 距离 40y > 30y，尚未进入斜坡直走阈值，先走 Navex。
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, flatStart, nowSec: 0f).IsValid);

        // 先在平地段触发 Navex 失败卡死 3.2s 进入 MicroDeflect。
        var s0 = engine.Tick(MakeContext(flatStart, nowSec: 0f, MacroNavigationBlockKind.NavexFailed, failures: 1));
        Assert.Equal(DutyFlowTravelMode.NavexPath, s0.MoveRequest.TravelMode);

        var sDeflect = engine.Tick(MakeContext(flatStart, nowSec: 3.2f, MacroNavigationBlockKind.NavexFailed, failures: 1));
        Assert.Equal(StuckRecoveryStage.MicroDeflect, sDeflect.StuckDecision.Stage);
        Assert.Equal(DutyFlowTravelMode.NavexPath, sDeflect.MoveRequest.TravelMode);

        // 玩家被微偏推入斜坡直走区间（距目标 25y、ΔY=5y、坡度 0.20 >= 0.12），同时触发 MicroDeflect 恢复（ShouldReplan=true, Stage=Normal）：
        // 由于上一帧并未在自动斜坡直走中，不得误置 HasSuppressedAutoSlopeBypass=true。
        var onSlope = new Vector3(0f, 0f, 45f);
        var sLatch = engine.Tick(MakeContext(onSlope, nowSec: 3.5f, MacroNavigationBlockKind.None, failures: 0));
        Assert.Equal(StuckRecoveryStage.Normal, sLatch.StuckDecision.Stage);
        Assert.True(sLatch.StuckDecision.ShouldReplan);
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, sLatch.MoveRequest.TravelMode);

        // 后续帧仍保持斜坡直走，绝不被错误打回失败的 Navex。
        var sFollow = engine.Tick(MakeContext(new Vector3(0f, 0.4f, 43f), nowSec: 3.8f, MacroNavigationBlockKind.None, failures: 0));
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, sFollow.MoveRequest.TravelMode);
    }

    [Fact]
    public void HealerWaitTimeoutPreservesCooldownAcrossAdjacentPullNodes()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 837u,
            DutyKey = "healer_wait_cooldown",
            DisplayName = "Healer Wait Cooldown",
            MinLevel = 71,
            Nodes =
            [
                new DutyFlowNode { Id = "pull_3", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 1f, 0f), ToleranceYalms = 2.5f },
                new DutyFlowNode { Id = "pull_4", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(25f, 1f, 0f), ToleranceYalms = 2.5f }
            ]
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), nowSec: 0f).IsValid);

        var lowMpHealer = new[]
        {
            new DutyFlowActor
            {
                GameObjectId = 200UL,
                Kind = DutyFlowActorKind.PartyMember,
                Role = DutyFlowRoleCategory.Healer,
                Position = new Vector3(0f, 1f, 0f),
                HpRatio = 1f,
                MpRatio = 0.05f,
                IsNpcBuddy = true
            }
        };

        // pull_3 等待治疗回蓝直到 30s 超时放行。
        var waiting = engine.Tick(MakeContext(new Vector3(0f, 1f, 0f), nowSec: 1f, party: lowMpHealer));
        Assert.False(waiting.MoveRequest.IsActive);

        var timedOut = engine.Tick(MakeContext(new Vector3(0f, 1f, 0f), nowSec: 31.1f, party: lowMpHealer));
        Assert.True(timedOut.MoveRequest.IsActive);

        // 抵达 pull_3 并推进到相邻节点 pull_4：治疗仍低蓝，但冷却窗口内不得立刻二次停等。
        var arrivedPull3 = engine.Tick(MakeContext(new Vector3(10f, 1f, 0f), nowSec: 33f, party: lowMpHealer));
        Assert.Equal("pull_4", arrivedPull3.NodeId);

        var movePull4 = engine.Tick(MakeContext(new Vector3(10f, 1f, 0f), nowSec: 33.5f, party: lowMpHealer));
        Assert.Equal("pull_4", movePull4.NodeId);
        Assert.True(movePull4.MoveRequest.IsActive);

        // 冷却窗口（20s，从 31.1s 到 51.1s）结束后，若治疗仍低蓝可重新正常触发等待。
        var afterCooldown = engine.Tick(MakeContext(new Vector3(12f, 1f, 0f), nowSec: 52.0f, party: lowMpHealer));
        Assert.False(afterCooldown.MoveRequest.IsActive);
    }

    [Fact]
    public void EngineWatchdogStageStaysFrozenDuringPlayerBusyBlinksWithoutFlippingToNormal()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1063u,
            DutyKey = "busy_freeze_stage",
            DisplayName = "Busy Freeze Stage",
            MinLevel = 50,
            Nodes =
            [
                new DutyFlowNode { Id = "pull_6", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(60f, 10f, 0f), ToleranceYalms = 2.5f }
            ]
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        var stuckPos = new Vector3(0f, 10f, 0f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, stuckPos, nowSec: 0f).IsValid);

        engine.Tick(MakeContext(stuckPos, nowSec: 0f));
        var deflect = engine.Tick(MakeContext(stuckPos, nowSec: 3.1f));
        Assert.Equal(StuckRecoveryStage.MicroDeflect, deflect.StuckDecision.Stage);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, engine.WatchdogStage);

        // 间歇性 IsPlayerBusy / ExternalPreemption 冻结帧：Engine 真实 WatchdogStage 始终保留 MicroDeflect，不回弹为 Normal。
        var busyFrame = engine.Tick(MakeContext(stuckPos, nowSec: 3.2f, isBusy: true));
        Assert.False(busyFrame.MoveRequest.IsActive);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, engine.WatchdogStage);

        var preemptFrame = engine.Tick(MakeContext(stuckPos, nowSec: 3.3f, MacroNavigationBlockKind.ExternalPreemption));
        Assert.Equal(StuckRecoveryStage.MicroDeflect, engine.WatchdogStage);
    }

    [Fact]
    public void AutoSlopeBypassIsSuppressedWhenMicroDeflectRecoversAfterDirectWalkStall()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 974u,
            DutyKey = "ktisis_opening_balcony_guard",
            DisplayName = "Ktisis Opening Balcony Guard",
            MinLevel = 87,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(0.125f, 500.0f, 218.113f),
                    ToleranceYalms = 2.5f,
                    NavigationMode = DutyFlowNavigationMode.Auto
                }
            ]
        };

        var engine = new DutyFlowEngine(new StubFlowPort());
        var balconyEdge = new Vector3(3.2f, 506.0f, 235.0f);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Ranged, balconyEdge, nowSec: 0f).IsValid);

        // 首帧水平 17.2y、高差 6.0y、坡度 0.35 触发自动斜坡直走。
        var s0 = engine.Tick(MakeContext(balconyEdge, nowSec: 0f));
        Assert.Equal(DutyFlowTravelMode.AutoSlopeDirect, s0.MoveRequest.TravelMode);

        // 顶在二楼阳台栏杆原地停滞 3.2s 进入 MicroDeflect。
        var sDeflect = engine.Tick(MakeContext(balconyEdge, nowSec: 3.2f));
        Assert.Equal(StuckRecoveryStage.MicroDeflect, sDeflect.StuckDecision.Stage);

        // 沿栏杆横移 1.6y 滑出气泡触发 MicroDeflect -> Normal（ShouldReplan=true）：
        // 由于上一帧正处于自动斜坡直走中，必须立即解除并抑制自动直走，交回 Navex 绕楼梯寻路。
        var slidAlongRailing = new Vector3(4.8f, 506.0f, 235.0f);
        var sRecovered = engine.Tick(MakeContext(slidAlongRailing, nowSec: 3.6f));
        Assert.Equal(StuckRecoveryStage.Normal, sRecovered.StuckDecision.Stage);
        Assert.True(sRecovered.StuckDecision.ShouldReplan);
        Assert.Equal(DutyFlowTravelMode.NavexPath, sRecovered.MoveRequest.TravelMode);

        // 后续帧仍保持回退 Navex，不再重新锁存自动斜坡直走撞栏杆。
        var sFollow = engine.Tick(MakeContext(new Vector3(5.6f, 506.0f, 235.0f), nowSec: 4.0f));
        Assert.Equal(DutyFlowTravelMode.NavexPath, sFollow.MoveRequest.TravelMode);
    }

    private static DutyFlowContext MakeContext(
        Vector3 pos,
        float nowSec,
        MacroNavigationBlockKind blockKind = MacroNavigationBlockKind.None,
        int failures = 0,
        bool isBusy = false,
        DutyFlowActor[]? party = null) => new()
    {
        NowSec = nowSec,
        TerritoryId = 837u,
        InDuty = true,
        IsDutyStarted = true,
        IsPlayerBusy = isBusy,
        PlayerRole = DutyFlowRoleCategory.Melee,
        PlayerGameObjectId = 100UL,
        PlayerPosition = pos,
        MacroBlockKind = blockKind,
        MacroNavConsecutiveFailures = failures,
        PartyActors = party ?? []
    };

    private sealed class StubFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.RunScripts;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }
}
