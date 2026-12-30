using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #350 回归测试：基于 T1196 白魔实战日志（20261229_142628_T1196_WHM_0051.jsonl）验证极蛇鸟双奶分摊、
/// 火山弹多段喷发、幽灵毒池、延迟快照 StartSec 及动作归因 ID，并复核普通难度 T1195。
/// </summary>
public sealed class Issue350ValigarmandaRegressionTests : IDisposable
{
    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _exScript;
    private readonly EncounterModule _exModule;
    private readonly EcsEncounterModule _exEcs;
    private readonly EncounterScriptLoadResult _nmScript;
    private readonly EncounterModule _nmModule;
    private readonly EncounterRunState _state = new();
    private readonly EncounterMechanicSink _sink = new();

    private readonly EncounterActor _boss = new() { EntityId = 1073753634UL, DataId = 0x4118u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 85f) };
    private readonly EncounterActor _helper = new() { EntityId = 1073753655UL, DataId = 9020u, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };

    public Issue350ValigarmandaRegressionTests()
    {
        var root = FindRepoRoot();
        var compiler = new EncounterScriptCompiler();

        var exFile = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "ex70a", "scripts", "Ex70aEncounterScript.cs");
        _exScript = compiler.CompileFromFiles([exFile], _cache.Path);
        Assert.True(_exScript.Succeeded, _exScript.ErrorSummary);
        _exModule = Assert.IsAssignableFrom<EncounterModule>(_exScript.Script);
        _exEcs = Assert.IsAssignableFrom<EcsEncounterModule>(_exModule);

        var nmFile = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "t_y6fa_1195", "scripts", "TY6fa1195EncounterScript.cs");
        _nmScript = compiler.CompileFromFiles([nmFile], _cache.Path);
        Assert.True(_nmScript.Succeeded, _nmScript.ErrorSummary);
        _nmModule = Assert.IsAssignableFrom<EncounterModule>(_nmScript.Script);
    }

    public void Dispose()
    {
        _exScript.Dispose();
        _nmScript.Dispose();
        _cache.Dispose();
    }

    private void StepFrame(EncounterModule module, float t, in EncounterActor self, EncounterActor[] party, EncounterActor[]? extraActors = null)
    {
        var actors = extraActors is { Length: > 0 }
            ? new[] { _boss, _helper }.Concat(party).Concat(extraActors).ToArray()
            : new[] { _boss, _helper }.Concat(party).ToArray();
        var world = new EncounterWorldView
        {
            NowSec = t,
            Player = self,
            PlayerSlot = self.PartySlot >= 0 ? self.PartySlot : 0,
            Party = party,
            Actors = actors,
            PrimaryBoss = _boss,
            HasPrimaryBoss = true,
            RunState = _state,
            Arena = module.CurrentBounds
        };
        module.Update(in world);
        _sink.BeginFrame(t);
        module.Emit(in world, _sink);
    }

    [Theory]
    [InlineData(126.004f, 103.811f, 105.576f, 100.497f, 99.445f)]
    [InlineData(274.443f, 96.590f, 101.540f, 104.501f, 105.229f)]
    public void DualHealerInferno508_SeparatesHealersAndDoesNotStackOnOtherHealer(
        float iconSec, float h1X, float h1Z, float h2X, float h2Z)
    {
        _exModule.ResetRun();
        var h1 = new EncounterActor { EntityId = 268566687UL, IsPlayer = true, PartySlot = 0, Role = JobRole.Healer, PositionYalms = new Vector3(h1X, 0f, h1Z) };
        var h2 = new EncounterActor { EntityId = 268569842UL, IsPlayer = true, PartySlot = 1, Role = JobRole.Healer, PositionYalms = new Vector3(h2X, 0f, h2Z) };
        var dps = new EncounterActor { EntityId = 268625403UL, IsPlayer = true, PartySlot = 2, Role = JobRole.RangedDps, PositionYalms = new Vector3(h1X - 0.5f, 0f, h1Z - 0.5f) };
        var party = new[] { h1, h2, dps };

        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 38340u, StartSec = 35.981f, EndSec = 46.981f }, 35.981f);
        _exModule.DispatchEventIcon(in h1, 508u, h1.EntityId, iconSec);
        _exModule.DispatchEventIcon(in h2, 508u, h2.EntityId, iconSec);

        // H1 本身也是 508 携带者：绝不能对 H2 下发 StackOnAlly，而应把 H2 当作 5y 排斥圆
        StepFrame(_exModule, iconSec + 0.1f, in h1, party);
        Assert.False(_sink.HasGoal);
        Assert.Contains(Enumerable.Range(0, _sink.Hazards.Length), i =>
            _sink.Hazards[i].Kind == HazardKind.Circle
            && Vector2.Distance(_sink.Hazards[i].Origin, h2.PosXZ) < 0.05f
            && MathF.Abs(_sink.Hazards[i].Param1 - 5f) < 0.05f
            && _sink.HazardMeta[i].ActionId == 36847u
            && _sink.Hazards[i].StartSec >= _sink.Hazards[i].EndSec - 0.36f);

        // 非 508 携带的 DPS 仍应获得指向最近治疗（H1）的 StackOnAlly
        StepFrame(_exModule, iconSec + 0.1f, in dps, party);
        Assert.True(_sink.HasGoal);
        Assert.Equal(GoalHintKind.StackOnAlly, _sink.LastGoalHintKind);
        Assert.Equal(h1.EntityId, _sink.ActiveStackGoalTargetId);
    }

    [Fact]
    public void ScourgeOfFire36847_IgnoresHelperCenterActionEffect_AndTracksRealEObjVoidzone()
    {
        _exModule.ResetRun();
        var h1 = new EncounterActor { EntityId = 268566687UL, IsPlayer = true, PartySlot = 0, Role = JobRole.Healer, PositionYalms = new Vector3(95.031f, 0f, 104.430f) };
        var party = new[] { h1 };

        // 来自场地中央 (100,100) 辅助实体且 HasLocation=false 的 36847 结算事件不得生成幽灵毒池
        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36847u, HasLocation = false, TargetEntityId = h1.EntityId }, 133.011f);
        StepFrame(_exModule, 133.1f, in h1, party);
        Assert.Empty(_sink.Hazards.ToArray());

        // 真实 0x1E8D9B 地面实体生成在分摊落点 (95.7,104.2) 和 (104.9,105.2) 时必须正常输出
        var eobj1 = new EncounterActor { EntityId = 1073754131UL, DataId = 0x1E8D9Bu, PositionYalms = new Vector3(95.7f, 0f, 104.2f) };
        var eobj2 = new EncounterActor { EntityId = 1073754132UL, DataId = 0x1E8D9Bu, PositionYalms = new Vector3(104.9f, 0f, 105.2f) };
        _exModule.DispatchActorCreated(in eobj1, 134.223f);
        _exModule.DispatchActorCreated(in eobj2, 134.223f);
        StepFrame(_exModule, 134.25f, in h1, party, [eobj1, eobj2]);
        Assert.Equal(2, _sink.Hazards.Length);
        Assert.Contains(_sink.Hazards.ToArray(), h => Vector2.Distance(h.Origin, new Vector2(95.7f, 104.2f)) < 0.05f && MathF.Abs(h.Param1 - 5f) < 0.05f);
        Assert.Contains(_sink.Hazards.ToArray(), h => Vector2.Distance(h.Origin, new Vector2(104.9f, 105.2f)) < 0.05f && MathF.Abs(h.Param1 - 5f) < 0.05f);
    }

    [Fact]
    public void VolcanicDrop_StaysActiveAcrossAllFivePulsesWhileFireballsCast()
    {
        _exModule.ResetRun();
        var h1 = new EncounterActor { EntityId = 268566687UL, IsPlayer = true, PartySlot = 0, Role = JobRole.Healer, PositionYalms = new Vector3(107.22f, 0f, 102.09f) };
        var party = new[] { h1 };

        // 第一波火山：56.966s MapEffect 0x0F state=0x00200010 -> 西侧圆心 (87,100), r=20
        _exModule.DispatchMapEffect(new MapEffectEvent { Index = 0x0F, State = 0x00200010u, ObservedAtSec = 56.966f });

        // 预告期远未喷发：StartSec 必须逼近 EndSec，避免误触即时护栏熔断与 15y 逃生位移
        StepFrame(_exModule, 57.0f, in h1, party);
        Assert.Single(_sink.Hazards.ToArray());
        var preVolc = _sink.Hazards[0];
        Assert.Equal(36838u, _sink.HazardMeta[0].ActionId);
        Assert.Equal(new Vector2(87f, 100f), preVolc.Origin);
        Assert.Equal(20f, preVolc.Param1);
        Assert.True(preVolc.StartSec >= preVolc.EndSec - 0.36f);

        // 64.197s 预告视觉 36837 + 小火球 36836 读条
        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36837u, HasLocation = true, LocationXZ = new Vector2(87f, 100f) }, 64.197f);
        var fbActor = new EncounterActor { EntityId = 1073753651UL, DataId = 9020u, IsHostile = true, PositionYalms = new Vector3(107.195f, 0f, 102.068f) };
        _exModule.DispatchCastStarted(in fbActor, new ActorCastInfo { ActionId = 36836u, HasLocation = true, LocationXZ = new Vector2(107.195f, 102.068f), StartSec = 65.247f, EndSec = 67.447f }, 65.247f);

        // 连续 4 次 36838 喷发后（含日志致死时刻 65.965s / 66.537s），火山危险区必须仍活跃且权重高于小火球
        float[] pulses = [64.766f, 65.429f, 65.965f, 66.537f];
        foreach (var p in pulses)
        {
            _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36838u, HasLocation = true, LocationXZ = new Vector2(87f, 100f) }, p);
            StepFrame(_exModule, p + 0.05f, in h1, party);
            var volcIdx = FindHazardByActionId(36838u);
            Assert.True(volcIdx >= 0, $"Volcano dropped prematurely after pulse at {p}s");
            Assert.Equal(20f, _sink.Hazards[volcIdx].Param1);
            Assert.True(_sink.Hazards[volcIdx].DangerWeight > 2f);
        }

        // 小火球 36836 同样使用延迟快照 StartSec
        var fbIdx = FindHazardByActionId(36836u);
        Assert.True(fbIdx >= 0);
        Assert.True(_sink.Hazards[fbIdx].StartSec >= _sink.Hazards[fbIdx].EndSec - 0.36f);

        // 第 5 次脉冲后立即清除
        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36838u, HasLocation = true, LocationXZ = new Vector2(87f, 100f) }, 67.146f);
        StepFrame(_exModule, 67.20f, in h1, party);
        Assert.True(FindHazardByActionId(36838u) < 0);

        // 第二波验证 MapEffect 0x02000100 也能干净清除
        _exModule.DispatchMapEffect(new MapEffectEvent { Index = 0x0F, State = 0x00200010u, ObservedAtSec = 149.685f });
        StepFrame(_exModule, 150.0f, in h1, party);
        Assert.True(FindHazardByActionId(36838u) >= 0);
        _exModule.DispatchMapEffect(new MapEffectEvent { Index = 0x0F, State = 0x02000100u, ObservedAtSec = 161.889f });
        StepFrame(_exModule, 162.0f, in h1, party);
        Assert.True(FindHazardByActionId(36838u) < 0);
    }

    [Fact]
    public void DelayedTelegraphs_UseSnapshotStartSec_AndCorrectActionIds()
    {
        _exModule.ResetRun();
        var h1 = new EncounterActor { EntityId = 268566687UL, IsPlayer = true, PartySlot = 0, Role = JobRole.Healer, PositionYalms = new Vector3(100f, 0f, 100f) };
        var h2 = new EncounterActor { EntityId = 268569842UL, IsPlayer = true, PartySlot = 1, Role = JobRole.Healer, PositionYalms = new Vector3(105f, 0f, 100f) };
        var party = new[] { h1, h2 };

        // 开局冰柱突刺与碎裂：StartSec 均须逼近 EndSec，避免开局即触发 15y 位移逃生
        _exModule.DispatchMapEffect(new MapEffectEvent { Index = 4, State = 0x00020004u, ObservedAtSec = 9.258f });
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 39261u, HasLocation = true, LocationXZ = new Vector2(97.5f, 87.5f), StartSec = 25.798f, EndSec = 26.998f }, 25.798f);
        StepFrame(_exModule, 12.663f, in h1, party);
        Assert.All(Enumerable.Range(0, _sink.Hazards.Length), i => Assert.True(_sink.Hazards[i].StartSec >= _sink.Hazards[i].EndSec - 0.36f));

        // 火阶段姿态 36808 + 火之灾祸 36804：77.496s 结算后至 78.226s 间 36804 必须持续有效且归因准确
        _exModule.ResetRun();
        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 36807u, StartSec = 70.281f, EndSec = 76.481f }, 70.281f);
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 36808u, HasLocation = true, LocationXZ = new Vector2(100f, 75f), StartSec = 70.281f, EndSec = 77.281f }, 70.281f);
        StepFrame(_exModule, 74.796f, in h1, party);
        var stanceIdx = FindHazardByActionId(36808u);
        Assert.True(stanceIdx >= 0);
        Assert.True(_sink.Hazards[stanceIdx].StartSec >= _sink.Hazards[stanceIdx].EndSec - 0.36f);

        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36808u }, 77.496f);
        StepFrame(_exModule, 78.200f, in h1, party);
        var charIdx = FindHazardByActionId(36804u);
        Assert.True(charIdx >= 0);
        Assert.True(_sink.Hazards[charIdx].StartSec >= _sink.Hazards[charIdx].EndSec - 0.36f);
        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36804u, TargetEntityId = h1.EntityId }, 78.226f);
        StepFrame(_exModule, 78.300f, in h1, party);
        Assert.True(FindHazardByActionId(36804u) < 0);

        // 骤羽 36893..36898：归因 ActionId 不再误标为 36831，且 StartSec 逼近 EndSec
        _exModule.ResetRun();
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 36893u, HasLocation = true, LocationXZ = new Vector2(85f, 100f), StartSec = 288.791f, EndSec = 294.791f }, 288.791f);
        StepFrame(_exModule, 289.0f, in h1, party);
        var hailIdx = FindHazardByActionId(36893u);
        Assert.True(hailIdx >= 0);
        Assert.True(_sink.Hazards[hailIdx].StartSec >= _sink.Hazards[hailIdx].EndSec - 0.36f);

        // 雷吐息 36835、奥能闪电 39002、灾落水池 39130 归因与快照时间均须正确
        _exModule.ResetRun();
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 36835u, HasLocation = true, LocationXZ = new Vector2(100f, 85f), StartSec = 10f, EndSec = 17.9f }, 10f);
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 39002u, HasLocation = true, LocationXZ = new Vector2(90f, 100f), StartSec = 10f, EndSec = 18.6f }, 10f);
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 39130u, HasLocation = true, LocationXZ = new Vector2(108f, 100f), StartSec = 10f, EndSec = 19.5f }, 10f);
        StepFrame(_exModule, 11.0f, in h1, party);
        Assert.True(FindHazardByActionId(36835u) >= 0);
        Assert.True(FindHazardByActionId(39002u) >= 0);
        Assert.True(FindHazardByActionId(39130u) >= 0);
        Assert.All(Enumerable.Range(0, _sink.Hazards.Length), i => Assert.True(_sink.Hazards[i].StartSec >= _sink.Hazards[i].EndSec - 0.36f));
    }

    [Fact]
    public void TY6fa1195_RuinfallTower_NonTankHazardUsesSnapshotStartSec()
    {
        _nmModule.ResetRun();
        var healer = new EncounterActor { EntityId = 268566687UL, IsPlayer = true, PartySlot = 0, Role = JobRole.Healer, PositionYalms = new Vector3(100f, 0f, 100f) };
        var party = new[] { healer };

        _nmModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 36187u, HasLocation = true, LocationXZ = new Vector2(105f, 100f), StartSec = 100f, EndSec = 105.6f }, 100f);
        StepFrame(_nmModule, 100.5f, in healer, party);
        var idx = FindHazardByActionId(36187u);
        Assert.True(idx >= 0);
        Assert.True(_sink.Hazards[idx].StartSec >= 105.2f);
    }

    private (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachEx70aStrategies()
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "ex70a", "strategies.json");
        var wmPath = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "ex70a", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        _exModule.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        return (stratDoc, wmDoc!);
    }

    [Fact]
    public void BlightedBolt36831_KeepsGroundPlatformRequirementBefore36833Spawns_AndClearsOnFinishOrTimeout()
    {
        _exModule.ResetRun();
        var d3 = new EncounterActor { EntityId = 268625403UL, IsPlayer = true, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(100f, 0f, 100f) };
        var party = new[] { d3 };

        // Frame 1 after 36831u starts casting (before any 36833u feather casts spawn): ground tile requirement MUST remain active.
        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 36831u, StartSec = 100f, EndSec = 105.0f }, 100f);
        StepFrame(_exModule, 100.1f, in d3, party);
        Assert.True(FindHazardByActionId(36840u) >= 0, "Ground-tile platform requirement was wiped on frame 1 before 36833u spawned.");

        StepFrame(_exModule, 103.0f, in d3, party);
        Assert.True(FindHazardByActionId(36840u) >= 0);

        // Clears immediately when 36831u cast finishes.
        _exModule.DispatchCastFinished(in _boss, new ActorCastInfo { ActionId = 36831u }, 105.0f);
        StepFrame(_exModule, 105.05f, in d3, party);
        Assert.True(FindHazardByActionId(36840u) < 0);

        // Fallback timeout when cast finish is missed: stays active past endSec, clears after endSec + 1.5f.
        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 36831u, StartSec = 200f, EndSec = 205.0f }, 200f);
        StepFrame(_exModule, 205.5f, in d3, party);
        Assert.True(FindHazardByActionId(36840u) >= 0);
        StepFrame(_exModule, 206.6f, in d3, party);
        Assert.True(FindHazardByActionId(36840u) < 0);
    }

    [Fact]
    public void Triscourge_ClearsPerTarget_EmitsIceDefamationCornerAnchor_AndTrimsFireChillMoveWindow()
    {
        _exModule.ResetRun();
        AttachEx70aStrategies();
        _exEcs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });

        var d3 = new EncounterActor { EntityId = 268625403UL, IsPlayer = true, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(100f, 0f, 100f) };
        var d4 = new EncounterActor { EntityId = 268625404UL, IsPlayer = true, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(102f, 0f, 100f) };
        var party = new[] { d3, d4 };

        // Enter Ice phase and dispatch IceDefamation (Icon 509) on both D3 and D4.
        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 36817u, StartSec = 10f, EndSec = 16f }, 10f);
        _exModule.DispatchEventIcon(in d3, 509u, d3.EntityId, 30f);
        _exModule.DispatchEventIcon(in d4, 509u, d4.EntityId, 30f);

        StepFrame(_exModule, 31f, in d3, party);
        Assert.True(_sink.HasGoal);
        Assert.Equal(GoalHintKind.PointAnchor, _sink.LastGoalHintKind);
        Assert.Equal(new Vector2(83f, 112f), _sink.Goal.TargetPosition);
        var d4HazIdx = FindHazardByActionId(36844u);
        Assert.True(d4HazIdx >= 0);
        Assert.Equal(16f, _sink.Hazards[d4HazIdx].Param1);

        // Resolving D3's 36844u clears ONLY D3; D4's 16y hazard MUST remain active.
        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36844u, TargetEntityId = d3.EntityId }, 37.0f);
        StepFrame(_exModule, 37.05f, in d3, party);
        Assert.False(_sink.HasGoal);
        Assert.True(FindHazardByActionId(36844u) >= 0, "1st 36844u EventCast wiped D4's still-pending IceDefamation.");

        // Resolving D4 clears the remaining hazard.
        _exModule.DispatchEventCast(in _helper, new ActorCastInfo { ActionId = 36844u, TargetEntityId = d4.EntityId }, 37.1f);
        StepFrame(_exModule, 37.15f, in d3, party);
        Assert.True(FindHazardByActionId(36844u) < 0);

        // Game8 strategy moves defamation anchors to north corners.
        _exEcs.ApplyStrategy(new DutyStrategySelection { StrategyId = "game8" });
        _exModule.DispatchEventIcon(in d3, 509u, d3.EntityId, 40f);
        StepFrame(_exModule, 41f, in d3, party);
        Assert.True(_sink.HasGoal);
        Assert.Equal(new Vector2(83f, 88f), _sink.Goal.TargetPosition);

        // Fire phase FireChillMove: Freezing lead window trimmed from full 7s to final ~3s.
        _exModule.ResetRun();
        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 38340u, StartSec = 100f, EndSec = 106f }, 100f);
        _exModule.DispatchEventIcon(in d3, 509u, d3.EntityId, 110f); // EndSec = 117.0f, lead starts at 114.0f
        StepFrame(_exModule, 110.5f, in d3, party);
        Assert.Equal(WorldSpecialMode.None, _sink.ImminentSpecialMode);
        StepFrame(_exModule, 113.8f, in d3, party);
        Assert.Equal(WorldSpecialMode.None, _sink.ImminentSpecialMode);
        StepFrame(_exModule, 114.2f, in d3, party);
        Assert.Equal(WorldSpecialMode.Freezing, _sink.ImminentSpecialMode);
    }

    [Fact]
    public void MountainFire_Suppresses330DegConeForAssignedTankDuringTower_AndHonorsStrategyFirstTank()
    {
        _exModule.ResetRun();
        AttachEx70aStrategies();
        _exEcs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });

        var mt = new EncounterActor { EntityId = 268560001UL, IsPlayer = true, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 105f) };
        var st = new EncounterActor { EntityId = 268560002UL, IsPlayer = true, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 105f) };
        var d3 = new EncounterActor { EntityId = 268560003UL, IsPlayer = true, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(100f, 0f, 105f) };
        var party = new[] { mt, st, d3 };

        _exModule.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 36876u, StartSec = 50f, EndSec = 54f }, 50f);
        _exModule.DispatchCastStarted(in _helper, new ActorCastInfo { ActionId = 36889u, HasLocation = true, LocationXZ = new Vector2(100f, 92f), RotationRad = 0f, StartSec = 54f, EndSec = 57.5f }, 54f);

        // MT is assigned hit 1 (default mt_first) and is 13y away walking toward tower: MUST get SoakDisk and NO 36890u cone hazard.
        StepFrame(_exModule, 54.5f, in mt, party);
        Assert.True(_sink.HasGoal);
        Assert.Equal(GoalHintKind.SoakDisk, _sink.LastGoalHintKind);
        Assert.True(FindHazardByActionId(36890u) < 0, "330-deg cone hazard blocked assigned tank from walking into MountainFire tower.");

        // Non-assigned ST and DPS MUST see both the tower circle (36889u) and the 330-deg cone (36890u).
        StepFrame(_exModule, 54.5f, in st, party);
        Assert.False(_sink.HasGoal);
        Assert.True(FindHazardByActionId(36889u) >= 0);
        Assert.True(FindHazardByActionId(36890u) >= 0);

        StepFrame(_exModule, 54.5f, in d3, party);
        Assert.True(FindHazardByActionId(36890u) >= 0);

        // Strategy override mountain_fire.first_tank = st_first assigns ST to hit 1 with cone suppressed.
        _exEcs.ApplyStrategy(new DutyStrategySelection
        {
            StrategyId = "default",
            OptionOverrides = new Dictionary<string, string> { ["mountain_fire.first_tank"] = "st_first" }
        });
        StepFrame(_exModule, 54.6f, in st, party);
        Assert.True(_sink.HasGoal);
        Assert.Equal(GoalHintKind.SoakDisk, _sink.LastGoalHintKind);
        Assert.True(FindHazardByActionId(36890u) < 0);
        StepFrame(_exModule, 54.6f, in mt, party);
        Assert.True(FindHazardByActionId(36890u) >= 0);
    }

    [Fact]
    public void ExternalStrategiesAndWaymarks_AttachCleanly_AndDriveCalamitousCryOrder()
    {
        _exModule.ResetRun();
        var (stratDoc, wmDoc) = AttachEx70aStrategies();
        Assert.Equal("ex70a", stratDoc.DutyKey);
        Assert.Equal(3, stratDoc.Strategies.Count);
        Assert.Equal(833u, wmDoc.MapId);
        Assert.Equal(3, wmDoc.Presets.Count);
        foreach (var s in stratDoc.Strategies)
            Assert.Equal(8, s.RolePriorityOrder.Distinct().Count());

        var mt = new EncounterActor { EntityId = 268560001UL, IsPlayer = true, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 95f) };
        var st = new EncounterActor { EntityId = 268560002UL, IsPlayer = true, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 98f) };
        var h1 = new EncounterActor { EntityId = 268560003UL, IsPlayer = true, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(100f, 0f, 110f) };
        var party = new[] { mt, st, h1 };

        _exModule.DispatchEventCast(in _boss, new ActorCastInfo { ActionId = 34722u, TargetEntityId = h1.EntityId }, 100f);

        // Default: MT is lead tank (closer to boss at Z=85 -> ratio 0.35 -> Z = 85 + 25*0.35 = 93.75), ST is second (0.60 -> Z = 100).
        _exEcs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });
        StepFrame(_exModule, 100.5f, in mt, party);
        var mtDefaultZ = _sink.Goal.TargetPosition.Y;
        StepFrame(_exModule, 100.5f, in st, party);
        var stDefaultZ = _sink.Goal.TargetPosition.Y;
        Assert.True(mtDefaultZ < stDefaultZ, $"Expected MT closer to boss in default ({mtDefaultZ} < {stDefaultZ}).");

        // Game8 (calamitous_cry.first_tank = st_first): ST is lead tank on hit 0.
        _exEcs.ApplyStrategy(new DutyStrategySelection { StrategyId = "game8" });
        StepFrame(_exModule, 100.6f, in mt, party);
        var mtGame8Z = _sink.Goal.TargetPosition.Y;
        StepFrame(_exModule, 100.6f, in st, party);
        var stGame8Z = _sink.Goal.TargetPosition.Y;
        Assert.True(stGame8Z < mtGame8Z, $"Expected ST closer to boss in game8 ({stGame8Z} < {mtGame8Z}).");

        // Moogle alias resolves to cn_moogle cleanly.
        _exEcs.ApplyStrategy(new DutyStrategySelection { StrategyId = "Moogle" });
        Assert.Equal("cn_moogle", _exModule.ActiveStrategy.StrategyId);
    }

    private int FindHazardByActionId(uint actionId)
    {
        for (var i = 0; i < _sink.Hazards.Length; i++)
        {
            if (_sink.HazardMeta[i].ActionId == actionId)
                return i;
        }
        return -1;
    }

    private static DirectoryInfo FindRepoRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        return root;
    }
}
