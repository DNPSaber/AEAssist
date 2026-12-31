using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Hazard identities stay attached to their source when live collections change order.</summary>
public sealed class HazardIdentityRegressionTests
{
    private static readonly EncounterActor Player = new()
    {
        EntityId = 100, IsPlayer = true, IsLocalPlayer = true, InCombat = true,
        PositionYalms = new Vector3(100f, 0f, 100f)
    };

    [Fact]
    public void InstanceKeysKeepBothEntityHalvesAndShapeFamiliesSeparateFromActions()
    {
        const ulong actor = 0x300000012UL;
        const uint family = 18269;
        var id = HazardSpec.InstanceId(family, actor);
        Assert.Equal(id, HazardSpec.InstanceId(family, actor));
        Assert.NotEqual(id, HazardSpec.InstanceId(family, actor + 1));
        Assert.NotEqual(id, HazardSpec.InstanceId(family, actor + (1UL << 32)));
        Assert.NotEqual(id, HazardSpec.InstanceId(family + 1, actor));
        Assert.NotEqual(0u, HazardSpec.InstanceId(0, 0));
        Assert.NotEqual(family, id);
    }

    [Fact]
    public void BlackFlamePreservesBothShapesOnEachPieceOfFurnitureAcrossActorReordering()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(cache, "d09grand_cosmos", "D09grandCosmosEncounterScript.cs");
        var boss = Enemy(1, 0x2C13, 0, -340);
        var module = SelectBoss(loaded, boss);
        var chair = Enemy(2, 0x2C14, -3, -340);
        var table = Enemy(3, 0x2C15, 3, -340);
        module.DispatchEventIcon(Player, 25, Player.EntityId, 1f);

        var first = Emit(module, 18269, 1.1f, boss, chair, table);
        Assert.Equal(4, first.Length);
        Assert.Equal(4, first.Select(h => h.Id).Distinct().Count());
        var next = Emit(module, 18269, 1.2f, boss, table, chair);
        Assert.Equal(4, next.Length);
        foreach (var hazard in first)
        {
            var same = Assert.Single(next, h => h.OwnerEntityId == hazard.OwnerEntityId && h.Kind == hazard.Kind);
            Assert.Equal(hazard.Id, same.Id);
            Assert.Equal(hazard.Origin, same.Origin);
            Assert.Equal(5f, same.EndSec);
        }

        module.DispatchEventCast(boss, new ActorCastInfo { ActionId = 18269 }, 5f);
        Assert.Empty(Emit(module, 18269, 5.1f, boss, chair, table));
    }

    [Fact]
    public void SkyblindAndFlameBlastKeepTheSurvivingCastAfterExpiryAndResolution()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(cache, "dsw2", "Dsw2EncounterScript.cs");
        var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
        var caster = Enemy(17, 0, 100, 100);
        foreach (var action in new uint[] { 25370, 26409 })
        {
            module.ResetRun();
            var a = new ActorCastInfo { ActionId = action, HasLocation = true, LocationXZ = new(94, 100), EndSec = 4f };
            var b = a with { LocationXZ = new(106, 100), EndSec = 6f };
            module.DispatchCastStarted(caster, a, 1f);
            module.DispatchCastStarted(caster, b, 1.1f);
            var first = Emit(module, action, 1.2f, caster);
            Assert.Equal(2, first.Length);
            var left = Assert.Single(first, h => h.Origin == a.LocationXZ);
            var right = Assert.Single(first, h => h.Origin == b.LocationXZ);
            Assert.NotEqual(left.Id, right.Id);

            if (action == 26409)
                module.DispatchEventCast(caster, a, 4f);
            var survivor = Assert.Single(Emit(module, action, 4.2f, caster));
            Assert.Equal(right.Id, survivor.Id);
            Assert.Equal(b.LocationXZ, survivor.Origin);
            Assert.Equal(6f, survivor.EndSec);

            module.ResetRun();
            Assert.Empty(Emit(module, action, 4.3f, caster));
        }
    }

    [Fact]
    public void AglaeaShotKeepsPendingAndActiveWindowsPerCaster()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(cache, "d05aitiascope", "D05aitiascopeEncounterScript.cs");
        var boss = Enemy(1, 0x3469, -6, 491);
        var module = SelectBoss(loaded, boss);
        var left = Enemy(2, 0, -12, 491);
        var right = Enemy(3, 0, 0, 491);
        HazardPrimitive[] Shots(uint action, float time) => Emit(module, action, time, boss, left, right);
        var cast = new ActorCastInfo { ActionId = 25670, EndSec = 4f };
        module.DispatchCastStarted(left, cast, 1f);
        module.DispatchCastStarted(right, cast with { EndSec = 3f }, 1f);
        module.DispatchCastFinished(right, cast, 3f);
        Assert.Equal(left.EntityId, Assert.Single(Shots(25670, 3.1f)).OwnerEntityId);
        module.DispatchCastFinished(left, cast, 4f);
        Assert.Equal(2, Shots(25671, 10f).Length);
        module.DispatchCastStarted(right, new ActorCastInfo { ActionId = 25671, EndSec = 13f }, 12f);
        var active = Shots(25671, 12.1f);
        Assert.Equal(2, active.Length);
        Assert.Equal(13f, Assert.Single(active, h => h.OwnerEntityId == right.EntityId).EndSec);
        Assert.Equal(14f, Assert.Single(active, h => h.OwnerEntityId == left.EntityId).EndSec);
        Assert.Empty(Shots(25670, 12.2f));
        Assert.Equal(left.EntityId, Assert.Single(Shots(25671, 13.1f)).OwnerEntityId);
        Assert.Empty(Shots(25671, 14.1f));
    }

    [Fact]
    public void PillarPierceKeepsItsIdentityWhenItsEndTimeIsResyncedAndAnotherCasterFinishes()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(cache, "d04ktisis_hyperboreia", "D04ktisisHyperboreiaEncounterScript.cs");
        var boss = Enemy(1, 0x3323, -144, 49);
        var module = SelectBoss(loaded, boss);
        var left = Enemy(2, 0, -150, 49);
        var right = Enemy(3, 0, -138, 49);
        var cast = new ActorCastInfo { ActionId = 25375, EndSec = 6f };
        module.DispatchCastStarted(left, cast, 1f);
        module.DispatchCastStarted(right, cast, 1f);
        var first = Emit(module, 25375, 1.2f, boss, left, right);
        Assert.Equal(2, first.Length);
        Assert.NotEqual(first[0].Id, first[1].Id);
        var keep = Assert.Single(first, h => h.OwnerEntityId == right.EntityId);

        module.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 25180, EndSec = 7f }, 2f);
        module.DispatchCastFinished(left, cast, 6f);
        var next = Assert.Single(Emit(module, 25375, 6.1f, boss, right));
        Assert.Equal(keep.Id, next.Id);
        Assert.Equal(right.PosXZ, next.Origin);
        Assert.Equal(6.65f, next.StartSec, 3);
        Assert.Equal(7f, next.EndSec);
        Assert.Empty(Emit(module, 25375, 7.1f, boss, right));
    }

    [Fact]
    public void DelayedBodySlamConfirmationNeverProducesAnInvertedSnapshot()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(cache, "d_d2d2_1065", "DD2d21065EncounterScript.cs");
        var boss = Enemy(1, 0x3970, 11.978f, 67.979f);
        var module = SelectBoss(loaded, boss);
        var cast = new ActorCastInfo { ActionId = 31234, EndSec = 5f };
        module.DispatchCastStarted(boss, cast, 1f);
        var normal = Assert.Single(Emit(module, 31234, 2f, boss), h => h.Kind == HazardKind.Donut);
        Assert.Equal(4.65f, normal.StartSec, 3);
        Assert.Equal(5f, normal.EndSec);

        Assert.DoesNotContain(Emit(module, 31234, 5.2f, boss), h => h.Kind == HazardKind.Donut);
        module.DispatchCastFinished(boss, cast, 5.3f);
        Assert.DoesNotContain(Emit(module, 31234, 5.4f, boss), h => h.Kind == HazardKind.Donut);
    }

    private static EncounterScriptLoadResult Load(TemporaryDirectory cache, string duty, string file)
    {
        var path = Path.Combine(RepoPaths.FindRepoRoot(), "data/packs/_official/duties", duty, "scripts", file);
        var loaded = new EncounterScriptCompiler().CompileFromFile(path, cache.Path);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
        return loaded;
    }

    private static EncounterActor Enemy(ulong id, uint dataId, float x, float z) => new()
    {
        EntityId = id, DataId = dataId, IsHostile = true, IsTargetable = true,
        PositionYalms = new Vector3(x, 0f, z), InCombat = true
    };

    private static EncounterModule SelectBoss(EncounterScriptLoadResult loaded, EncounterActor boss)
    {
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
        var world = new EncounterWorldView { Actors = new[] { boss }, RunState = new EncounterRunState() };
        return Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in world));
    }

    private static HazardPrimitive[] Emit(EncounterModule module, uint action, float now, params EncounterActor[] actors)
    {
        var world = new EncounterWorldView
        {
            NowSec = now, Player = Player, PlayerSlot = 0, Party = new[] { Player },
            Actors = actors, Arena = module.CurrentBounds, RunState = module.RunState
        };
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(now);
        module.Update(in world);
        module.Emit(in world, sink);
        var matches = new List<HazardPrimitive>();
        for (var i = 0; i < sink.Hazards.Length; i++)
            if (sink.HazardMeta[i].ActionId == action)
                matches.Add(sink.Hazards[i]);
        return matches.ToArray();
    }
}
