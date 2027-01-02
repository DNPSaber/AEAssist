using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #512 极泽莲妮娅（ex72 / Territory 1271）圣护壁左右分散打球半场分级选球回归测试。
/// </summary>
public sealed class Issue512Ex72BlessedBarricadeTargetTests
{
    private const uint TerritoryId = 1271u;
    private const uint ContentId = 1031u;
    private const uint OrbDataId = 0x47C2u; // 18370
    private const uint OrbNameId = 13860u;

    private const ulong WnOrbId = 1073779619UL;
    private const ulong WsOrbId = 1073779618UL;
    private const ulong EnOrbId = 1073779617UL;
    private const ulong EsOrbId = 1073779616UL;
    private const ulong PlayerId = 268566687UL;

    private static readonly Vector2 WnPos = new(91.161f, 91.161f);
    private static readonly Vector2 WsPos = new(91.161f, 108.839f);
    private static readonly Vector2 EnPos = new(108.839f, 91.161f);
    private static readonly Vector2 EsPos = new(108.839f, 108.839f);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadEx72Module(out string tempCacheDir, string strategyId)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex72_i512_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var root = FindRepoRoot();
        var scriptPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex72", "scripts", "Ex72EncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex72 script compile failed: {loaded.ErrorSummary}");
        var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex72", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex72", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = strategyId });
        Assert.Equal(strategyId, module.ActiveStrategy.StrategyId);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Ignore transient cleanup failures in test temp folders.
        }
    }

    private static EncounterActor MakeOrbActor(ulong id, Vector2 xz, bool dead = false) => new()
    {
        EntityId = id,
        DataId = OrbDataId,
        IsHostile = true,
        IsTargetable = !dead,
        IsDead = dead,
        PositionYalms = new Vector3(xz.X, 0f, xz.Y),
    };

    private static EntitySnapshot MakeOrbEntity(ulong id, Vector2 xz, bool dead = false) => new(
        id, OrbDataId, CombatEntityCategory.Hostile, new Vector3(xz.X, 0f, xz.Y), 1f, 0f,
        false, false, null, null, IsTargetable: !dead, IsHostile: true, IsDead: dead, InCombat: true,
        dead ? 0u : 1_562_890u, 1_562_890u, 0, 0, null)
    {
        BattleNpcNameId = OrbNameId,
    };

    private static CombatFrame BuildFrame(long nowMs, Vector2 playerXZ, ulong? currentTargetId, EntitySnapshot[] entities, JobId job)
    {
        var enemyList = new EnemyListEntry[entities.Length];
        for (var i = 0; i < entities.Length; i++)
            enemyList[i] = new EnemyListEntry(entities[i].ObjectId, 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, 1),
            Player = new PlayerSnapshot(
                PlayerId, job, 100, new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f, 200_000, 200_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, nowMs, null, TerritoryId, ContentId, DutyState.InProgress, 1, false, true, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyList),
            Entities = entities,
            Statuses = ReadOnlyMemory<StatusSnapshot>.Empty,
        };
    }

    private static TargetSelectorService CreateSelector(EncounterMechanicSink sink, List<ulong> selectedIds)
    {
        var api = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                Record(selectedIds, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = false,
                Priority = TargetSelectorPriority.Nearest,
            }
        };
        return new TargetSelectorService(config, api, dutyRules: [], priorityTargetSource: sink);
    }

    private static bool Record(List<ulong> selectedIds, ulong objectId)
    {
        selectedIds.Add(objectId);
        return true;
    }

    private static EncounterMechanicSink EmitOrbs(
        EncounterModule module,
        PartyPosition partyPos,
        JobRole role,
        Vector2 playerXZ,
        EncounterActor[] actors,
        float nowSec)
    {
        var player = new EncounterActor
        {
            EntityId = PlayerId,
            PartySlot = 0,
            PartyPosition = partyPos,
            Role = role,
            IsLocalPlayer = true,
            PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y),
        };
        var view = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = player,
            PlayerSlot = 0,
            Party = [player],
            Actors = actors,
            Statuses = [],
            Arena = module.CurrentBounds,
            RunState = module.RunState,
        };
        module.Update(in view);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec);
        module.Emit(in view, sink);
        return sink;
    }

    private static int GetSubmittedPriority(EncounterMechanicSink sink, ulong entityId)
    {
        for (var i = 0; i < sink.PriorityTargetCount; i++)
        {
            var spec = sink.GetPriorityTarget(i);
            if (spec.EntityId == entityId)
                return spec.Priority;
        }
        return -1;
    }

    [Fact]
    public void DefaultSupportWest_NinjaD2SlightlyWestAtTransition_StillPicksNearestEastOrb()
    {
        using var loaded = LoadEx72Module(out var cacheDir, "default");
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            // West orbs intentionally placed first in memory order to reproduce the Fight 1/2/3 logs.
            EncounterActor[] actors =
            [
                MakeOrbActor(WsOrbId, WsPos),
                MakeOrbActor(WnOrbId, WnPos),
                MakeOrbActor(EnOrbId, EnPos),
                MakeOrbActor(EsOrbId, EsPos),
            ];
            EntitySnapshot[] entities =
            [
                MakeOrbEntity(WsOrbId, WsPos),
                MakeOrbEntity(WnOrbId, WnPos),
                MakeOrbEntity(EnOrbId, EnPos),
                MakeOrbEntity(EsOrbId, EsPos),
            ];

            // Fight 1 T=95403: P=(99.2, 102.6), 0.8y west of center.
            var playerXZ = new Vector2(99.2f, 102.6f);
            var sink = EmitOrbs(module, PartyPosition.D2, JobRole.MeleeDps, playerXZ, actors, nowSec: 95.4f);

            Assert.Equal(20, GetSubmittedPriority(sink, EsOrbId));
            Assert.Equal(20, GetSubmittedPriority(sink, EnOrbId));
            Assert.Equal(10, GetSubmittedPriority(sink, WsOrbId));
            Assert.Equal(10, GetSubmittedPriority(sink, WnOrbId));

            var selected = new List<ulong>();
            var selector = CreateSelector(sink, selected);
            var frame = BuildFrame(95_403, playerXZ, currentTargetId: null, entities, JobId.Ninja);
            Assert.True(selector.TrySelectTarget(in frame, out var picked));
            Assert.Equal(EsOrbId, picked);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void DefaultSupportWest_AfterEastSouthDies_NinjaD2CloserToWestOrb_StillPicksEastNorth()
    {
        using var loaded = LoadEx72Module(out var cacheDir, "default");
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            EncounterActor[] actors =
            [
                MakeOrbActor(WsOrbId, WsPos),
                MakeOrbActor(WnOrbId, WnPos),
                MakeOrbActor(EnOrbId, EnPos),
                MakeOrbActor(EsOrbId, EsPos, dead: true),
            ];
            EntitySnapshot[] entities =
            [
                MakeOrbEntity(WsOrbId, WsPos),
                MakeOrbEntity(WnOrbId, WnPos),
                MakeOrbEntity(EnOrbId, EnPos),
                MakeOrbEntity(EsOrbId, EsPos, dead: true),
            ];

            // Distance to WS is ~10.9y, distance to EN is ~18.2y.
            var playerXZ = new Vector2(102f, 108f);
            var sink = EmitOrbs(module, PartyPosition.D2, JobRole.MeleeDps, playerXZ, actors, nowSec: 120.8f);

            var selected = new List<ulong>();
            var selector = CreateSelector(sink, selected);
            var frame = BuildFrame(120_871, playerXZ, currentTargetId: null, entities, JobId.Ninja);
            Assert.True(selector.TrySelectTarget(in frame, out var picked));
            Assert.Equal(EnOrbId, picked);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void DefaultSupportWest_WhenBothEastOrbsDead_FallsBackToNearestWestOrb()
    {
        using var loaded = LoadEx72Module(out var cacheDir, "default");
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            EncounterActor[] actors =
            [
                MakeOrbActor(WnOrbId, WnPos),
                MakeOrbActor(WsOrbId, WsPos),
                MakeOrbActor(EnOrbId, EnPos, dead: true),
                MakeOrbActor(EsOrbId, EsPos, dead: true),
            ];
            EntitySnapshot[] entities =
            [
                MakeOrbEntity(WnOrbId, WnPos),
                MakeOrbEntity(WsOrbId, WsPos),
                MakeOrbEntity(EnOrbId, EnPos, dead: true),
                MakeOrbEntity(EsOrbId, EsPos, dead: true),
            ];

            // Player closer to WS than WN, while WN is placed first in array.
            var playerXZ = new Vector2(108f, 106f);
            var sink = EmitOrbs(module, PartyPosition.D2, JobRole.MeleeDps, playerXZ, actors, nowSec: 128f);

            Assert.Equal(10, GetSubmittedPriority(sink, WsOrbId));
            Assert.Equal(10, GetSubmittedPriority(sink, WnOrbId));

            var selected = new List<ulong>();
            var selector = CreateSelector(sink, selected);
            var frame = BuildFrame(128_000, playerXZ, currentTargetId: null, entities, JobId.Ninja);
            Assert.True(selector.TrySelectTarget(in frame, out var picked));
            Assert.Equal(WsOrbId, picked);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void StrategyAndRoleSwitching_PrioritizesCorrectHalf()
    {
        EncounterActor[] actors =
        [
            MakeOrbActor(WsOrbId, WsPos),
            MakeOrbActor(WnOrbId, WnPos),
            MakeOrbActor(EnOrbId, EnPos),
            MakeOrbActor(EsOrbId, EsPos),
        ];
        EntitySnapshot[] entities =
        [
            MakeOrbEntity(WsOrbId, WsPos),
            MakeOrbEntity(WnOrbId, WnPos),
            MakeOrbEntity(EnOrbId, EnPos),
            MakeOrbEntity(EsOrbId, EsPos),
        ];
        var center = new Vector2(100f, 100f);

        // 1) default (support_west): H2 prioritizes West orbs.
        using (var loaded = LoadEx72Module(out var cacheDir, "default"))
        {
            try
            {
                var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
                var sink = EmitOrbs(module, PartyPosition.H2, JobRole.Healer, center, actors, nowSec: 96f);
                Assert.Equal(20, GetSubmittedPriority(sink, WsOrbId));
                Assert.Equal(20, GetSubmittedPriority(sink, WnOrbId));
                Assert.Equal(10, GetSubmittedPriority(sink, EsOrbId));
                Assert.Equal(10, GetSubmittedPriority(sink, EnOrbId));
            }
            finally
            {
                TryDeleteTempDir(cacheDir);
            }
        }

        // 2) cn_moogle (g1_west): D2 (G2) prioritizes East, D1 (G1) prioritizes West.
        using (var loaded = LoadEx72Module(out var cacheDir, "cn_moogle"))
        {
            try
            {
                var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

                var sinkD2 = EmitOrbs(module, PartyPosition.D2, JobRole.MeleeDps, center, actors, nowSec: 96f);
                Assert.Equal(20, GetSubmittedPriority(sinkD2, EsOrbId));
                Assert.Equal(20, GetSubmittedPriority(sinkD2, EnOrbId));
                Assert.Equal(10, GetSubmittedPriority(sinkD2, WsOrbId));
                Assert.Equal(10, GetSubmittedPriority(sinkD2, WnOrbId));

                var selectedD2 = new List<ulong>();
                var frameD2 = BuildFrame(96_000, new Vector2(99f, 102f), null, entities, JobId.Ninja);
                Assert.True(CreateSelector(sinkD2, selectedD2).TrySelectTarget(in frameD2, out var pickedD2));
                Assert.Equal(EsOrbId, pickedD2);

                var sinkD1 = EmitOrbs(module, PartyPosition.D1, JobRole.MeleeDps, center, actors, nowSec: 96f);
                Assert.Equal(20, GetSubmittedPriority(sinkD1, WsOrbId));
                Assert.Equal(20, GetSubmittedPriority(sinkD1, WnOrbId));
                Assert.Equal(10, GetSubmittedPriority(sinkD1, EsOrbId));
                Assert.Equal(10, GetSubmittedPriority(sinkD1, EnOrbId));

                var selectedD1 = new List<ulong>();
                var frameD1 = BuildFrame(96_000, new Vector2(101f, 102f), null, entities, JobId.Samurai);
                Assert.True(CreateSelector(sinkD1, selectedD1).TrySelectTarget(in frameD1, out var pickedD1));
                Assert.Equal(WsOrbId, pickedD1);
            }
            finally
            {
                TryDeleteTempDir(cacheDir);
            }
        }
    }
}
