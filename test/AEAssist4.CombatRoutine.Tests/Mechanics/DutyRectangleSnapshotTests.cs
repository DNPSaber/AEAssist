using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>编译实际副本脚本并验证矩形的快照时间、方向和退场。</summary>
public sealed class DutyRectangleSnapshotTests
{
    private static readonly Vector2 OrigenicsCenter = new(-88f, -180f);

    [Theory]
    [InlineData(-1, false, 38518u, 35f)]
    [InlineData(-1, true, 38518u, 35f)]
    [InlineData(1, false, 38519u, 34f)]
    [InlineData(1, true, 38519u, 34f)]
    public void PodBurstKeepsCircleLocationsAndUsesCasterSideForItsRectangle(
        int side, bool reverse, uint actionId, float endSec)
    {
        const float castStartedSec = 30f;
        using var cache = new TemporaryDirectory();
        using var loaded = Compile(cache.Path, "d05origenics", "D05OrigenicsEncounterScript.cs");
        var runState = new EncounterRunState();
        var boss = MakeActor(1, 0x4185u, OrigenicsCenter);
        var module = ActivateBoss(loaded, in boss, runState, castStartedSec);
        var sink = new EncounterMechanicSink();

        // 两个助手在同一侧，各自的毒液落点分处中线两侧。
        Vector2[] locations = [OrigenicsCenter - new Vector2(2f, 3f), OrigenicsCenter + new Vector2(3f, 4f)];
        for (var offset = 0; offset < locations.Length; offset++)
        {
            var index = reverse ? locations.Length - 1 - offset : offset;
            var helper = MakeActor((ulong)(index + 2), 9020u, OrigenicsCenter + new Vector2(side * 4.5f, index));
            var cast = new ActorCastInfo
            {
                ActionId = actionId,
                HasLocation = true,
                LocationXZ = locations[index],
                StartSec = castStartedSec,
                EndSec = endSec
            };
            module.DispatchCastStarted(in helper, in cast, castStartedSec);
        }

        Emit(module, sink, runState, in boss, endSec - 0.2f);
        var hazards = sink.Hazards.ToArray();
        var circles = hazards.Where(hazard => hazard.Kind == HazardKind.Circle).OrderBy(hazard => hazard.Origin.X).ToArray();
        Assert.Equal(locations, circles.Select(circle => circle.Origin).ToArray());
        Assert.All(circles, circle =>
        {
            Assert.Equal(6f, circle.Param1);
            Assert.Equal(endSec - 0.35f, circle.StartSec, 4);
            Assert.Equal(endSec, circle.EndSec, 4);
        });

        var rectangle = Assert.Single(hazards, hazard => hazard.Kind == HazardKind.Rect);
        Assert.Equal(OrigenicsCenter, rectangle.Origin);
        Assert.Equal(endSec - 0.35f, rectangle.StartSec, 4);
        Assert.Equal(endSec, rectangle.EndSec, 4);
        Assert.Equal(0f, rectangle.Param3);
        var offsetFromCenter = new Vector2(side * 8f, 0f);
        Assert.True(rectangle.SignedDistance(OrigenicsCenter + offsetFromCenter) < 0f);
        Assert.True(rectangle.SignedDistance(OrigenicsCenter - offsetFromCenter) > 0f);
        Assert.All(sink.HazardMeta.ToArray(), metadata => Assert.Equal(actionId, metadata.ActionId));

        Emit(module, sink, runState, in boss, endSec + 0.6f);
        Assert.Empty(sink.Hazards.ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PodBurstMissingHelperPosition_KeepsActualImpactAndDoesNotChangeTheKnownSide(bool missingFirst)
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Compile(cache.Path, "d05origenics", "D05OrigenicsEncounterScript.cs");
        var runState = new EncounterRunState();
        var boss = MakeActor(1, 0x4185u, OrigenicsCenter);
        var module = ActivateBoss(loaded, in boss, runState, 30f);
        var sink = new EncounterMechanicSink();
        var known = MakeActor(2, 9020u, OrigenicsCenter - new Vector2(4.5f, 0f));
        var missing = new EncounterActor { EntityId = 3, DataId = missingFirst ? 0u : 9020u };
        var east = OrigenicsCenter + new Vector2(3f, 0f);
        var west = OrigenicsCenter - new Vector2(4f, 0f);

        void Start(EncounterActor helper, Vector2 impact)
        {
            var cast = new ActorCastInfo
            {
                ActionId = 38518u, HasLocation = true, LocationXZ = impact, StartSec = 30f, EndSec = 35f
            };
            module.DispatchCastStarted(in helper, in cast, 30f);
        }

        if (missingFirst)
        {
            Start(missing, east);
            Emit(module, sink, runState, in boss, 30f);
            var onlyImpact = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(HazardKind.Circle, onlyImpact.Kind);
            Assert.Equal(east, onlyImpact.Origin);
            Start(known, west);
        }
        else
        {
            Start(known, west);
            Start(missing, east);
        }

        Emit(module, sink, runState, in boss, 34.8f);
        var hazards = sink.Hazards.ToArray();
        Assert.Contains(hazards, h => h.Kind == HazardKind.Circle && h.Origin == east);
        Assert.Contains(hazards, h => h.Kind == HazardKind.Circle && h.Origin == west);
        var side = Assert.Single(hazards, h => h.Kind == HazardKind.Rect);
        Assert.True(side.SignedDistance(west) < 0f);
        Assert.True(side.SignedDistance(east) > 0f);
    }

    [Fact]
    public void StormSurgeUsesItsSnapshotWindowAndDoesNotExtendBehindTheHelper()
    {
        const float spawnedAtSec = 60f;
        var helperPosition = new Vector2(281f, -620f);
        using var cache = new TemporaryDirectory();
        using var loaded = Compile(cache.Path, "d12mistwake", "D12MistwakeEncounterScript.cs");
        var runState = new EncounterRunState();
        var boss = MakeActor(1, 0x4A65u, helperPosition);
        var module = ActivateBoss(loaded, in boss, runState, spawnedAtSec);
        var sink = new EncounterMechanicSink();
        var helper = MakeActor(2, 0x4A67u, helperPosition);
        module.DispatchActorCreated(in helper, spawnedAtSec);

        Emit(module, sink, runState, in boss, 65.8f);
        var rectangle = Assert.Single(sink.Hazards.ToArray());
        Assert.Equal(HazardKind.Rect, rectangle.Kind);
        Assert.Equal(helperPosition, rectangle.Origin);
        Assert.Equal(65.65f, rectangle.StartSec, 4);
        Assert.Equal(66f, rectangle.EndSec, 4);
        Assert.Equal(0f, rectangle.Param3);
        Assert.True(rectangle.SignedDistance(helperPosition + new Vector2(0f, 8f)) < 0f);
        Assert.True(rectangle.SignedDistance(helperPosition - new Vector2(0f, 8f)) > 0f);
        Assert.Equal(45299u, Assert.Single(sink.HazardMeta.ToArray()).ActionId);

        Emit(module, sink, runState, in boss, 66.6f);
        Assert.Empty(sink.Hazards.ToArray());
    }

    private static EncounterScriptLoadResult Compile(string cacheDirectory, string dutyDirectory, string fileName)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AEAssist4.sln")))
            directory = directory.Parent;
        if (directory is null)
            throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");

        var script = Path.Combine(directory.FullName, "data", "packs", "_official", "duties", dutyDirectory, "scripts", fileName);
        return new EncounterScriptCompiler().CompileFromFiles([script], cacheDirectory);
    }

    private static EncounterModule ActivateBoss(
        EncounterScriptLoadResult loaded, in EncounterActor boss, EncounterRunState runState, float nowSec)
    {
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Actors = new[] { boss },
            RunState = runState
        };
        var module = script.SyncActiveBoss(in world);
        Assert.NotNull(module);
        return module;
    }

    private static void Emit(
        EncounterModule module, EncounterMechanicSink sink, EncounterRunState runState, in EncounterActor boss, float nowSec)
    {
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = new EncounterActor { EntityId = 10, PositionYalms = boss.PositionYalms },
            PlayerSlot = 0,
            Arena = module.CurrentBounds,
            Actors = new[] { boss },
            RunState = runState
        };
        sink.BeginFrame(nowSec);
        module.Update(in world);
        module.Emit(in world, sink);
    }

    private static EncounterActor MakeActor(ulong id, uint dataId, Vector2 position) => new()
    {
        EntityId = id,
        DataId = dataId,
        PositionYalms = new Vector3(position.X, 0f, position.Y),
        IsHostile = true,
        IsTargetable = true
    };
}
