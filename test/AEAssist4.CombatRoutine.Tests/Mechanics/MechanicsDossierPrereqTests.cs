using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Phase 2 Dossier 前置改造行为回归测试：
/// 覆盖 <see cref="EcsEncounterModule"/> 连线归属注册、<see cref="TileGridMapEffectComponent"/> 重置动作归属注册，
/// 以及 <see cref="ReplayInputLoader"/> 解析 FFLogs <c>headmarker.markerID</c> 与 <c>tether.tetherID</c> 语义。
/// </summary>
public sealed class MechanicsDossierPrereqTests
{
    private sealed class MinimalTetherEcsModule : EcsEncounterModule
    {
        public MinimalTetherEcsModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
        }

        public override string DutyKey => "test_ecs_tether";
        public override uint TerritoryId => 0u;

        protected override void BuildBlueprint(DutyEcsBuilder builder)
        {
            builder.Action(12345u, semanticTag: 100);
            builder.Icon(218u, semanticTag: 101);
        }
    }

    [Fact]
    public void EcsEncounterModule_Emit_RegistersOwnedTetherIdsWithDedupAndClear()
    {
        var module = new MinimalTetherEcsModule();
        var world = new EncounterWorldView
        {
            NowSec = 10f,
            Player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f) },
            Actors = [],
            Party = [],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };

        module.MechWorld.RegisterOwnedActionId(12345u);
        module.MechWorld.RegisterOwnedIconId(218u);
        module.MechWorld.RegisterOwnedTetherId(267u);
        module.MechWorld.RegisterOwnedTetherId(267u);
        module.MechWorld.RegisterOwnedTetherId(0u);
        module.MechWorld.RegisterOwnedTetherId(164u);

        Assert.Equal([267u, 164u], module.MechWorld.OwnedTetherIds.ToArray());

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        module.Emit(in world, sink);

        Assert.Contains(12345u, sink.EngineOwnedActionIds.ToArray());
        Assert.Contains(218u, sink.EngineOwnedHeadmarkerIds.ToArray());
        Assert.Equal([267u, 164u], sink.EngineOwnedTetherIds.ToArray());

        module.MechWorld.ClearOwnedIds();
        Assert.Empty(module.MechWorld.OwnedTetherIds.ToArray());
    }

    [Fact]
    public void TileGridMapEffectComponent_RegisterOwnedIds_IncludesResetAllOnCastFinishedActionId()
    {
        var module = new MinimalTetherEcsModule();
        var config = TileGridMapEffectConfig.CreateRegularGrid(
            baseBounds: ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f),
            originCenterXZ: new Vector2(100f, 100f),
            cols: 4,
            rows: 4,
            cellWidth: 10f,
            cellHeight: 10f,
            startMapEffectIndex: 0,
            brokenStates: [0x00200010u],
            resetAllOnCastFinishedActionId: 39100u,
            hazardActionId: 39099u);
        var comp = new TileGridMapEffectComponent(module, in config);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(0f);

        comp.RegisterOwnedIds(sink);

        var owned = sink.EngineOwnedActionIds.ToArray();
        Assert.Contains(39099u, owned);
        Assert.Contains(39100u, owned);
    }

    [Fact]
    public void TileGridMapEffectComponent_RegisterOwnedIds_OnlyResetIdStillRegistered()
    {
        var module = new MinimalTetherEcsModule();
        var config = TileGridMapEffectConfig.CreateRegularGrid(
            baseBounds: ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f),
            originCenterXZ: new Vector2(100f, 100f),
            cols: 2,
            rows: 2,
            cellWidth: 10f,
            cellHeight: 10f,
            startMapEffectIndex: 0,
            brokenStates: [0x00200010u],
            resetAllOnCastFinishedActionId: 39101u,
            hazardActionId: 0u);
        var comp = new TileGridMapEffectComponent(module, in config);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(0f);

        comp.RegisterOwnedIds(sink);

        Assert.Equal([39101u], sink.EngineOwnedActionIds.ToArray());
    }

    [Fact]
    public void BuildFromFflogs_ParsesHeadmarkerMarkerIdWithPlayerInSourceId()
    {
        const string json = """
        {
          "cacheSchemaVersion": 2,
          "reportCode": "TESTRPT",
          "fightId": 1,
          "encounterId": 100,
          "startTime": 10000,
          "endTime": 180000,
          "kill": true,
          "actors": [
            { "id": 4, "gameID": 0, "name": "Alice", "type": "Player", "subType": "Paladin" },
            { "id": 10, "gameID": 12345, "name": "Boss", "type": "NPC", "subType": "Boss" }
          ],
          "events": [
            { "timestamp": 75844, "type": "headmarker", "sourceID": 4, "targetID": -1, "abilityGameID": 0, "markerID": 218 },
            { "timestamp": 76000, "type": "headmarker", "sourceID": 4, "targetID": -1, "abilityGameID": 0 }
          ]
        }
        """;

        var timeline = ReplayInputLoader.LoadFromFflogsJson(json);

        var headmarkers = timeline.Events.Where(e => e.Kind == ReplayTimelineEventKind.Headmarker).ToArray();
        Assert.Single(headmarkers);
        var hm = headmarkers[0];
        Assert.Equal(65844L, hm.AtMs);
        Assert.Equal(4L, hm.SourceActorId);
        Assert.Equal(4L, hm.TargetActorId);
        Assert.Equal(218u, hm.ActionId);
        Assert.Equal(218u, hm.AuxValue);
    }

    [Fact]
    public void BuildFromFflogs_ParsesTetherIdAndFallsBackToExtraAbilityId()
    {
        const string json = """
        {
          "cacheSchemaVersion": 2,
          "reportCode": "TESTRPT",
          "fightId": 1,
          "encounterId": 100,
          "startTime": 10000,
          "endTime": 200000,
          "kill": true,
          "actors": [
            { "id": 7, "gameID": 0, "name": "Bob", "type": "Player", "subType": "Warrior" },
            { "id": 10, "gameID": 12345, "name": "Boss", "type": "NPC", "subType": "Boss" }
          ],
          "events": [
            { "timestamp": 132401, "type": "tether", "sourceID": 10, "targetID": 7, "abilityGameID": 0, "tetherID": 267 },
            { "timestamp": 135000, "type": "tether", "sourceID": 10, "targetID": 7, "abilityGameID": 30001, "extraAbilityGameID": 164 }
          ]
        }
        """;

        var timeline = ReplayInputLoader.LoadFromFflogsJson(json);

        var tethers = timeline.Events.Where(e => e.Kind == ReplayTimelineEventKind.Tether).ToArray();
        Assert.Equal(2, tethers.Length);

        Assert.Equal(122401L, tethers[0].AtMs);
        Assert.Equal(10L, tethers[0].SourceActorId);
        Assert.Equal(7L, tethers[0].TargetActorId);
        Assert.Equal(0u, tethers[0].ActionId);
        Assert.Equal(267u, tethers[0].AuxValue);

        Assert.Equal(125000L, tethers[1].AtMs);
        Assert.Equal(30001u, tethers[1].ActionId);
        Assert.Equal(164u, tethers[1].AuxValue);
    }

    [Fact]
    public void BuildFromFflogs_HeadmarkerWithNegativeSourceId_FallsBackToPositiveTargetId()
    {
        const string json = """
        {
          "cacheSchemaVersion": 2,
          "reportCode": "TESTRPT",
          "fightId": 1,
          "encounterId": 100,
          "startTime": 10000,
          "endTime": 180000,
          "kill": true,
          "actors": [
            { "id": 5, "gameID": 0, "name": "Carol", "type": "Player", "subType": "Sage" },
            { "id": 10, "gameID": 12345, "name": "Boss", "type": "NPC", "subType": "Boss" }
          ],
          "events": [
            { "timestamp": 20000, "type": "headmarker", "sourceID": -1, "targetID": 5, "abilityGameID": 0, "markerID": 93 },
            { "timestamp": 21000, "type": "headmarker", "sourceID": -1, "targetID": -1, "abilityGameID": 0, "markerID": 93 }
          ]
        }
        """;

        var timeline = ReplayInputLoader.LoadFromFflogsJson(json);

        var headmarkers = timeline.Events.Where(e => e.Kind == ReplayTimelineEventKind.Headmarker).ToArray();
        Assert.Equal(2, headmarkers.Length);
        Assert.Equal(5L, headmarkers[0].TargetActorId);
        Assert.Equal(93u, headmarkers[0].ActionId);
        Assert.Null(headmarkers[1].TargetActorId);
    }

    [Fact]
    public void AutoHazardSensor_ExemptsTowerOmens638To640_WhileKeepingRegularCircleHazard()
    {
        var map = new Dictionary<uint, ActionGeometryInfo>
        {
            [43106u] = new(CastType: 2, EffectRange: 3, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 638),
            [43107u] = new(CastType: 2, EffectRange: 3, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 639),
            [43108u] = new(CastType: 2, EffectRange: 3, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 640),
            [43092u] = new(CastType: 2, EffectRange: 4, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 20)
        };
        var data = DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint aid)
            {
                if (map.TryGetValue(aid, out var info))
                {
                    args[1] = info;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

        var sensor = new AutoHazardSensor(data);
        static EntitySnapshot MakeCaster(ulong id, uint aid, Vector3 pos) =>
            new(id, 9020u, CombatEntityCategory.Hostile, pos, 0.5f, 0f,
                false, true, aid, 3000L, false, true, false, true,
                100u, 100u, 0u, 0u, null)
            { ObjectKind = EntityObjectKind.BattleNpc };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1270u, 1UL),
            Player = new PlayerSnapshot(1UL, JobId.Paladin, 100, new Vector3(100f, 0f, 108f), 0f, 150_000u, 150_000u, 10_000u, 10_000u, InCombat: true)
            { Role = JobRole.Tank },
            Entities = new[]
            {
                MakeCaster(10UL, 43106u, new Vector3(95f, 0f, 100f)),
                MakeCaster(11UL, 43107u, new Vector3(100f, 0f, 100f)),
                MakeCaster(12UL, 43108u, new Vector3(105f, 0f, 100f)),
                MakeCaster(13UL, 43092u, new Vector3(100f, 0f, 94f))
            },
            Party = new PartyMemberSnapshot[]
            {
                new(0, 1UL, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 108f) }
            }
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = new HazardMetadata[8];
        var count = sensor.SenseHazards(in frame, dest, meta, nowSec: 10.0f);

        Assert.Equal(1, count);
        Assert.Equal(43092u, meta[0].ActionId);
        Assert.Equal(HazardKind.Circle, dest[0].Kind);
        Assert.Equal(4f, dest[0].Param1);
    }
}
