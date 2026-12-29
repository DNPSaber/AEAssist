using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #336（T836 避暑离宫马利卡大井开局卡寻路）回归测试：
/// 复现旧流程 lgb_wp_1 (75.7, 120.0, 59.2) 偏离可行走走廊导致的开局寻路失败与撞墙，
/// 验证修正后的开局路线经实测第一、二、三波怪群坐标单调衔接至 lgb_wp_2 且通过严格校验。
/// </summary>
public sealed class DutyFlowIssue336RegressionTests
{
    private static readonly Vector3 OldOffMeshNode = new(75.7f, 120f, 59.2f);
    private static readonly Vector3 OpeningSpawn = new(89.0f, 118.5f, 160.7f);
    private static readonly Vector3 Pack1PlayerPos = new(54.933f, 120f, 140.664f);
    private static readonly Vector3 Pack2ColossusPos = new(19.186f, 120f, 74.454f);
    private static readonly Vector3 Pack3LizardPos = new(-9.323f, 119.97f, 44.327f);

    private sealed class RecordingFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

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
        Assert.Empty(validation.Issues);
        return doc!;
    }

    private static DutyFlowContext MakeContext(
        Vector3 playerPos,
        float nowSec,
        bool inCombat = false,
        DutyFlowActor[]? nearby = null) => new()
        {
            NowSec = nowSec,
            TerritoryId = 836u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = inCombat,
            PlayerRole = DutyFlowRoleCategory.Melee,
            PlayerGameObjectId = 268545221UL,
            PlayerPosition = playerPos,
            NearbyActors = nearby ?? []
        };

    private static float HorizontalDistance(Vector3 a, Vector3 b) =>
        MathF.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    [Fact]
    public void OfficialFlow836ReplacesOffMeshOpeningNodeWithVerifiedCorridorAnchors()
    {
        var doc = LoadOfficialFlow("d04malikahs_well");
        Assert.Equal(836u, doc.TerritoryId);

        // 不得再包含真机日志 5/5 次 targetOnMesh=False 的旧节点 (75.7, 120.0, 59.2)。
        Assert.DoesNotContain(doc.Nodes, n => Vector3.Distance(n.Position.ToVector3(), OldOffMeshNode) < 1.0f);

        var entrance = doc.Nodes[0];
        var pack1 = doc.Nodes[1];
        var pack2 = doc.Nodes[2];
        var pack3 = doc.Nodes[3];
        var nextCorridor = doc.Nodes[4];

        Assert.Equal("wp_entrance_0", entrance.Id);
        Assert.Equal("lgb_wp_1", pack1.Id);
        Assert.Equal("pull_2", pack2.Id);
        Assert.Equal("pull_3", pack3.Id);
        Assert.Equal("lgb_wp_2", nextCorridor.Id);

        Assert.True(Vector3.Distance(pack1.Position.ToVector3(), Pack1PlayerPos) < 0.05f);
        Assert.True(Vector3.Distance(pack2.Position.ToVector3(), Pack2ColossusPos) < 0.05f);
        Assert.True(Vector3.Distance(pack3.Position.ToVector3(), Pack3LizardPos) < 0.05f);

        // 开局三段实测步长控制在 80y 内，且 pack3 -> lgb_wp_2 满足 120y 相邻节点约束且高差平稳。
        Assert.InRange(HorizontalDistance(entrance.Position.ToVector3(), pack1.Position.ToVector3()), 10f, 80f);
        Assert.InRange(HorizontalDistance(pack1.Position.ToVector3(), pack2.Position.ToVector3()), 10f, 80f);
        Assert.InRange(HorizontalDistance(pack2.Position.ToVector3(), pack3.Position.ToVector3()), 10f, 80f);
        Assert.InRange(HorizontalDistance(pack3.Position.ToVector3(), nextCorridor.Position.ToVector3()), 10f, 120f);
        Assert.True(MathF.Abs(pack2.Position.Y - pack1.Position.Y) <= 2.0f);
        Assert.True(MathF.Abs(pack3.Position.Y - pack2.Position.Y) <= 2.0f);
    }

    [Fact]
    public void OpeningFlowRoutesThroughPack1Pack2AndPack3WithoutTargetingOffMeshPoint()
    {
        var doc = LoadOfficialFlow("d04malikahs_well");
        var engine = new DutyFlowEngine(new RecordingFlowPort());
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, OpeningSpawn, nowSec: 0f).IsValid);

        // 1. 从入口 (89.0, 118.5, 160.7) 出发：应立即路由至实测可通行的第一波怪锚点 lgb_wp_1。
        var toPack1 = engine.Tick(MakeContext(OpeningSpawn, nowSec: 0.5f));
        Assert.Equal(DutyFlowState.RunningNode, toPack1.State);
        Assert.Equal("lgb_wp_1", toPack1.NodeId);
        Assert.True(toPack1.MoveRequest.IsActive);
        Assert.True(Vector3.Distance(toPack1.MoveRequest.TargetPosition, Pack1PlayerPos) < 0.05f);
        Assert.True(Vector3.Distance(toPack1.MoveRequest.TargetPosition, OldOffMeshNode) > 50f);

        // 2. 第一波怪在 (52.726, 120.164, 142.799) 与 (45.853, 120, 137.224) 开战：正常进入 CombatHold。
        var pack1MobA = new DutyFlowActor
        {
            GameObjectId = 1073756508UL, DataId = 10540u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            Position = new Vector3(52.726f, 120.164f, 142.799f), InCombat = true, CurrentTargetObjectId = 1073756497UL
        };
        var pack1MobB = new DutyFlowActor
        {
            GameObjectId = 1073756510UL, DataId = 10539u, Kind = DutyFlowActorKind.Enemy, IsHostile = true,
            Position = new Vector3(45.853f, 120f, 137.224f), InCombat = true, CurrentTargetObjectId = 1073756497UL
        };
        var combatStep = engine.Tick(MakeContext(Pack1PlayerPos, nowSec: 10f, inCombat: true, nearby: [pack1MobA, pack1MobB]));
        Assert.Equal(DutyFlowState.CombatHold, combatStep.State);
        Assert.Equal("lgb_wp_1", combatStep.NodeId);

        // 3. 第一波清完脱战：经过脱战防抖后应推进至 pull_2 (19.186, 120, 74.454)。
        engine.Tick(MakeContext(Pack1PlayerPos, nowSec: 20f, inCombat: false));
        var toPack2 = engine.Tick(MakeContext(Pack1PlayerPos, nowSec: 21f, inCombat: false));
        Assert.Equal(DutyFlowState.RunningNode, toPack2.State);
        Assert.Equal("pull_2", toPack2.NodeId);
        Assert.True(toPack2.MoveRequest.IsActive);
        Assert.True(Vector3.Distance(toPack2.MoveRequest.TargetPosition, Pack2ColossusPos) < 0.05f);

        // 4. 抵达第二波锚点后推进至 pull_3 (-9.323, 119.97, 44.327)。
        var toPack3 = engine.Tick(MakeContext(Pack2ColossusPos, nowSec: 35f, inCombat: false));
        Assert.Equal(DutyFlowState.RunningNode, toPack3.State);
        Assert.Equal("pull_3", toPack3.NodeId);
        Assert.True(toPack3.MoveRequest.IsActive);
        Assert.True(Vector3.Distance(toPack3.MoveRequest.TargetPosition, Pack3LizardPos) < 0.05f);

        // 5. 抵达第三波锚点后推进至 lgb_wp_2，全程未请求旧离网点。
        var toWp2 = engine.Tick(MakeContext(Pack3LizardPos, nowSec: 45f, inCombat: false));
        Assert.Equal(DutyFlowState.RunningNode, toWp2.State);
        Assert.Equal("lgb_wp_2", toWp2.NodeId);
        Assert.True(Vector3.Distance(toWp2.MoveRequest.TargetPosition, OldOffMeshNode) > 50f);
    }
}
