using System.Numerics;
using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// Issue #410（伪造天界格鲁格火山 T822，d05mt_gulg）流程回归测试：
/// 验证节点 [25] pull_19 在 TP 模式 + 拉 NPC 开启下打完首波偏见小怪后，
/// 不会在老三前巨石怪（D054ForgivenRevelry, DataId=10483）破墙动画未完成时提前 TP 跳过 pull_20 直奔老三。
/// </summary>
public sealed class DutyFlowIssue410RegressionTests
{
    private const ulong PlayerId = 268540672UL;
    private const ulong NpcTankId = 1073786236UL;
    private const ulong NpcHealerId = 1073786235UL;
    private const ulong NpcDpsId = 1073786234UL;
    private const ulong RevelryMobId = 1073786739UL;
    private const uint RevelryDataId = 10483u;

    private static readonly Vector3 RevelryPos = new(-240.101f, 204.573f, 190.661f);

    private sealed class TeleportFlowPort : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities =>
            DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn | DutyFlowCapabilities.DirectTeleport;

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

    private static DutyFlowDocument LoadOfficialMtGulgFlow()
    {
        var json = File.ReadAllText(FindFlowPath("d05mt_gulg"));
        var doc = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowDocument);
        Assert.NotNull(doc);
        var validation = DutyFlowValidator.Validate(doc!);
        Assert.True(validation.IsValid, string.Join("; ", validation.Issues.Select(i => $"{i.Code}:{i.Message}")));
        Assert.Empty(validation.Issues);
        return doc!;
    }

    private static DutyFlowContext MakeContext(
        float nowSec,
        Vector3 playerPos,
        bool inCombat,
        DutyFlowActor[]? nearbyActors = null,
        bool npcInCombat = false)
    {
        var party = new DutyFlowActor[]
        {
            new()
            {
                GameObjectId = PlayerId,
                Kind = DutyFlowActorKind.Player,
                Role = DutyFlowRoleCategory.Caster,
                Position = playerPos,
                HpRatio = 1f,
                MpRatio = 1f,
                InCombat = inCombat
            },
            new()
            {
                GameObjectId = NpcTankId,
                Kind = DutyFlowActorKind.PartyMember,
                Role = DutyFlowRoleCategory.Tank,
                Position = new Vector3(-237.69f, 204.37f, 185.687f),
                HpRatio = 1f,
                MpRatio = 1f,
                IsNpcBuddy = true,
                InCombat = npcInCombat
            },
            new()
            {
                GameObjectId = NpcHealerId,
                Kind = DutyFlowActorKind.PartyMember,
                Role = DutyFlowRoleCategory.Healer,
                Position = new Vector3(-239.368f, 204.37f, 175.067f),
                HpRatio = 1f,
                MpRatio = 1f,
                IsNpcBuddy = true,
                InCombat = npcInCombat
            },
            new()
            {
                GameObjectId = NpcDpsId,
                Kind = DutyFlowActorKind.PartyMember,
                Role = DutyFlowRoleCategory.Melee,
                Position = new Vector3(-238.636f, 204.37f, 181.079f),
                HpRatio = 1f,
                MpRatio = 1f,
                IsNpcBuddy = true,
                InCombat = npcInCombat
            }
        };

        return new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = 822u,
            InDuty = true,
            IsDutyStarted = true,
            InCombat = inCombat,
            EnableSetPosPullNpc = true,
            PlayerRole = DutyFlowRoleCategory.Caster,
            PlayerGameObjectId = PlayerId,
            PlayerPosition = playerPos,
            PartyActors = party,
            NearbyActors = nearbyActors ?? Array.Empty<DutyFlowActor>()
        };
    }

    private static DutyFlowActor MakeRevelryHostile(bool inCombat = false) => new()
    {
        GameObjectId = RevelryMobId,
        DataId = RevelryDataId,
        Kind = DutyFlowActorKind.Enemy,
        Position = RevelryPos,
        HpRatio = 1f,
        MpRatio = 1f,
        IsDead = false,
        IsHostile = true,
        InCombat = inCombat,
        HitboxRadiusYalms = 7.5f
    };

    [Fact]
    public void MtGulgPull19HasWaveGraceAndValidatesCleanly()
    {
        var doc = LoadOfficialMtGulgFlow();
        Assert.Equal("pull_19", doc.Nodes[25].Id);
        Assert.Equal("pull_20", doc.Nodes[26].Id);
        Assert.Equal("wp_21", doc.Nodes[27].Id);
        Assert.Equal("boss_3_d055forgiven_obscenity", doc.Nodes[28].Id);
        Assert.InRange(doc.Nodes[25].PostCombatWaveGraceSec, 8f, 15f);
    }

    [Fact]
    public void Pull19HoldsThroughRevelrySpawnAnimationAndEngagesPull20WithoutSkippingToWp21()
    {
        var doc = LoadOfficialMtGulgFlow();
        var pull19Pos = doc.Nodes[25].Position.ToVector3();
        var pull20Pos = doc.Nodes[26].Position.ToVector3();
        var engine = new DutyFlowEngine(new TeleportFlowPort());

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, pull19Pos, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(25, pull19Pos, nowSec: 0f));

        // 1. 在 pull_19 节点战斗并击杀首波偏见小怪。
        var inCombatStep = engine.Tick(MakeContext(1f, pull19Pos, inCombat: true, npcInCombat: true));
        Assert.Equal(DutyFlowState.CombatHold, inCombatStep.State);
        Assert.Equal("pull_19", inCombatStep.NodeId);

        // 2. 脱战瞬间，巨石怪 10483 正在播放破墙出场动画（尚不可选中，NearbyActors 无敌对怪）。
        // 旧缺陷在脱战 0.6s 后即推进 pull_20 并 1 帧 TP 跳过至 wp_21；修复后应在动画期间稳稳停留在 pull_19。
        var graceStart = engine.Tick(MakeContext(2.0f, pull19Pos, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, graceStart.State);
        Assert.Equal("pull_19", graceStart.NodeId);

        var duringAnimEarly = engine.Tick(MakeContext(3.0f, pull19Pos, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, duringAnimEarly.State);
        Assert.Equal("pull_19", duringAnimEarly.NodeId);

        var duringAnimMid = engine.Tick(MakeContext(8.0f, pull19Pos, inCombat: false));
        Assert.Equal(DutyFlowState.CombatHold, duringAnimMid.State);
        Assert.Equal("pull_19", duringAnimMid.NodeId);

        // 3. 假设 10483 在宽限结束前完成破墙动画变为可选中敌对怪但尚未主动开怪，宽限满后推进至 pull_20 并 TP 到达；
        // 到点后必须识别 7.9y 外的 10483 并进入 CombatHold，绝不可跳过至 wp_21。
        var revelryHostile = MakeRevelryHostile(inCombat: false);
        var afterGrace = engine.Tick(MakeContext(12.5f, pull19Pos, inCombat: false, nearbyActors: [revelryHostile]));
        Assert.Equal("pull_20", afterGrace.NodeId);
        Assert.True(afterGrace.MoveRequest.IsActive);

        // 模拟 TP 模式 1 帧瞬移到达 pull_20。
        var atPull20 = engine.Tick(MakeContext(12.54f, pull20Pos, inCombat: false, nearbyActors: [revelryHostile]));
        Assert.Equal("pull_20", atPull20.NodeId);
        Assert.Equal(DutyFlowState.CombatHold, atPull20.State);
    }

    [Fact]
    public void Pull19ReentersCombatImmediatelyWhenRevelryEngagesDuringWaveGrace()
    {
        var doc = LoadOfficialMtGulgFlow();
        var pull19Pos = doc.Nodes[25].Position.ToVector3();
        var engine = new DutyFlowEngine(new TeleportFlowPort());

        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Caster, pull19Pos, nowSec: 0f).IsValid);
        Assert.True(engine.JumpToNode(25, pull19Pos, nowSec: 0f));

        Assert.Equal(DutyFlowState.CombatHold, engine.Tick(MakeContext(1f, pull19Pos, inCombat: true, npcInCombat: true)).State);

        // 脱战后进入破墙动画宽限期。
        Assert.Equal(DutyFlowState.CombatHold, engine.Tick(MakeContext(2f, pull19Pos, inCombat: false)).State);
        Assert.Equal("pull_19", engine.Tick(MakeContext(6f, pull19Pos, inCombat: false)).NodeId);

        // 第 6.5s 时 10483 动画播完并进战（例如 NPC 坦克接怪），引擎必须停留在战斗中不跳过。
        var revelryEngaged = MakeRevelryHostile(inCombat: true);
        var reengaged = engine.Tick(MakeContext(6.5f, pull19Pos, inCombat: true, nearbyActors: [revelryEngaged], npcInCombat: true));
        Assert.Equal(DutyFlowState.CombatHold, reengaged.State);
        Assert.Equal("pull_19", reengaged.NodeId);
    }
}
