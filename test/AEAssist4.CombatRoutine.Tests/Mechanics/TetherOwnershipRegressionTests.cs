using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Exercises the compiled official scripts with recorded action and tether channels.</summary>
public sealed class TetherOwnershipRegressionTests
{
    private static EncounterScriptLoadResult Load(string key, string cache)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var pack = Path.Combine(root.FullName, "data", "packs", "_official");
        var folder = key.StartsWith("quest_", StringComparison.Ordinal)
            ? Path.Combine(pack, "global", "overworld", "scripts", key)
            : Path.Combine(pack, "duties", key, "scripts");
        var result = new EncounterScriptCompiler().CompileFromFiles(Directory.GetFiles(folder, "*.cs"), cache);
        Assert.True(result.Succeeded, result.ErrorSummary);
        return result;
    }

    private static EncounterActor Actor(ulong id, uint dataId, float x, float z = 0, bool hostile = true) => new()
    {
        EntityId = id, DataId = dataId, PositionYalms = new Vector3(x, 0, z), IsHostile = hostile,
        IsTargetable = true, CurrentHp = 10000, MaxHp = 10000, PartySlot = -1,
    };

    private static EncounterActor Player(ulong id, float x) => new()
    {
        EntityId = id, PositionYalms = new Vector3(x, 0, 5), IsPlayer = true, IsLocalPlayer = id == 1,
        Role = JobRole.RangedDps, Category = CombatEntityCategory.PartyMember, IsTargetable = true,
        CurrentHp = 10000, MaxHp = 10000, PartySlot = (int)id - 1,
    };

    private static EncounterModule GetModule(EncounterScriptLoadResult loaded, EncounterActor boss)
    {
        if (loaded.Script is not MultiBossEncounterScript multi)
            return Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

        var world = new EncounterWorldView
        {
            Player = Player(1, 0), PlayerSlot = 0, PrimaryBoss = boss, HasPrimaryBoss = true,
            Actors = new[] { boss }, RunState = new EncounterRunState(),
        };
        return Assert.IsAssignableFrom<EncounterModule>(multi.SyncActiveBoss(in world));
    }

    private static EncounterMechanicSink Emit(EncounterModule module, EncounterActor boss, float now,
        EncounterActor[] others, uint blockedStatus = 0u)
    {
        var self = Player(1, 0);
        EncounterActor[] actors = [self, boss, .. others];
        var world = new EncounterWorldView
        {
            Player = self, PlayerSlot = 0, PrimaryBoss = boss, HasPrimaryBoss = true, NowSec = now,
            Actors = actors, Party = actors.Where(a => a.IsPlayer).ToArray(), Arena = module.CurrentBounds,
            RunState = new EncounterRunState(),
            Statuses = blockedStatus == 0 ? [] : new[]
            {
                new EncounterStatus { TargetEntityId = self.EntityId, StatusId = blockedStatus, RemainingSec = 10f },
            },
        };
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(now);
        module.Update(in world);
        module.Emit(in world, sink);
        return sink;
    }

    private static ActorTetherEvent Link(uint tether, ulong target) =>
        new() { TetherId = tether, TargetEntityId = target };

    private static void VerifyOwnership(EncounterMechanicSink sink, uint tether, uint action)
    {
        Assert.True(sink.EngineOwnedActionIds.Contains(action));
        Assert.True(sink.EngineOwnedTetherIds.Contains(tether));
        Assert.False(sink.EngineOwnedTetherIds.Contains(action));
    }

    private static HazardPrimitive Hazard(EncounterMechanicSink sink, uint action)
    {
        var i = Array.FindIndex(sink.HazardMeta.ToArray(), m => m.ActionId == action);
        Assert.True(i >= 0, $"Missing action {action}");
        return sink.Hazards[i];
    }

    [Theory]
    [InlineData("a31mustadio", 0x25D7u, 14169u, 0u, 695u)]
    [InlineData("a31mustadio", 0x25A9u, 14523u, 0u, 0u)]
    [InlineData("ad01themerchantstale", 0x4A6Du, 45475u, 0u, 3619u)]
    [InlineData("barthepassage", 0x465Du, 41125u, 0x465Du, 0u)]
    [InlineData("quest_alpha_alligator", 0x4632u, 40562u, 0x4632u, 0u)]
    [InlineData("quest_dreams_of_anew_day_p1", 0x4481u, 39052u, 0x447Du, 0u)]
    [InlineData("quest_dreams_of_anew_day_p2", 0x44A1u, 39052u, 0x447Du, 0u)]
    public void InterceptionUsesTether84AndStopsForVulnerablePlayersOrSafeTargets(
        string key, uint bossId, uint action, uint protectedNpc, uint status)
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(key, cache.Path);
        var boss = Actor(10, bossId, 10);
        var module = GetModule(loaded, boss);
        var ally = protectedNpc == 0u ? Player(2, -5) : Actor(20, protectedNpc, -5, hostile: false);
        module.DispatchTethered(boss, Link(action, ally.EntityId), 1f);
        var initial = Emit(module, boss, 1f, [ally]);
        VerifyOwnership(initial, 84u, action);
        Assert.False(initial.HasGoal);

        module.DispatchTethered(boss, Link(84u, ally.EntityId), 2f);
        var active = Emit(module, boss, 2f, [ally]);
        Assert.True(active.HasGoal);
        Assert.Equal(GoalHintKind.PointAnchor, active.LastGoalHintKind);
        if (status != 0u)
            Assert.False(Emit(module, boss, 2.1f, [ally], status).HasGoal);
        module.DispatchUntethered(boss, Link(0u, 0UL), 2.2f);
        Assert.False(Emit(module, boss, 2.3f, [ally]).HasGoal);
        if (protectedNpc != 0u)
        {
            var intercepted = Player(2, 12);
            module.DispatchTethered(boss, Link(84u, intercepted.EntityId), 3f);
            Assert.False(Emit(module, boss, 3f, [intercepted]).HasGoal);
        }
    }

    [Theory]
    [InlineData("ex5rubicante", 0x3D8Cu, 84u, 32010u, HazardKind.Circle, 3f)]
    [InlineData("ex5varis", 0x2D45u, 84u, 19693u, HazardKind.Circle, 3f)]
    [InlineData("ex8seiryu", 0x25ECu, 84u, 14318u, HazardKind.Cone, 44f)]
    [InlineData("p3sphoinix", 0x353Fu, 89u, 26369u, HazardKind.Circle, 6f)]
    [InlineData("quest_second_order_rocksplitter", 0x3187u, 97u, 22952u, HazardKind.Circle, 6f)]
    [InlineData("t08avatar", 0u, 5u, 1991u, HazardKind.Circle, 8f)]
    public void TetherHazardFollowsCorrectEndpointAndExpiresAfterBreak(
        string key, uint bossId, uint tether, uint action, HazardKind shape, float range)
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(key, cache.Path);
        var boss = Actor(10, bossId, 10);
        var module = GetModule(loaded, boss);
        var target = tether == 97u ? Actor(20, 0x30FEu, 2, hostile: false) : Player(2, 2);
        var source = tether == 89u ? target : boss;
        var link = Link(tether, tether == 89u ? boss.EntityId : target.EntityId);
        module.DispatchTethered(source, link, 1f);
        var sink = Emit(module, boss, 1.1f, [target]);
        VerifyOwnership(sink, tether, action);
        var hazard = Hazard(sink, action);
        Assert.Equal(shape, hazard.Kind);
        Assert.Equal(range, hazard.Param1);
        Assert.Equal(shape == HazardKind.Cone ? boss.PosXZ : target.PosXZ, hazard.Origin);
        if (shape == HazardKind.Cone)
            Assert.Equal(MathF.PI / 6f, hazard.Param2, 4);
        module.DispatchUntethered(source, Link(0u, 0UL), 2f);
        var linger = Emit(module, boss, 2.2f, [target]);
        Assert.Equal(2.2f, Hazard(linger, action).StartSec, 3);
        Assert.False(linger.HasGoal);
        module.DispatchUntethered(source, link, 2.25f);
        Assert.DoesNotContain(Emit(module, boss, 2.4f, [target]).HazardMeta.ToArray(), h => h.ActionId == action);

        module.DispatchTethered(source, link, 3f);
        module.DispatchUntethered(source, link, 3.1f);
        module.ResetRun();
        Assert.DoesNotContain(Emit(module, boss, 3.2f, [target]).HazardMeta.ToArray(), h => h.ActionId == action);
    }

    [Fact]
    public void TwoCastersOnOnePlayerResolveOnlyTheirOwnTether()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load("ex5varis", cache.Path);
        var boss = Actor(10, 0x2D45u, 10);
        var other = Actor(10UL + (1UL << 32), 0x2D45u, -10);
        var target = Player(2, 4);
        var module = GetModule(loaded, boss);
        var hit = new ActorCastInfo { ActionId = 19693, TargetEntityId = target.EntityId };
        module.DispatchTethered(boss, Link(84, target.EntityId), 1f);
        module.DispatchTethered(other, Link(84, target.EntityId), 1f);
        module.DispatchEventCast(Actor(30, 1, 0), hit, 1.1f);
        var both = Emit(module, boss, 1.2f, [target, other]).HazardMeta.ToArray()
            .Where(m => m.ActionId == 19693).Select(m => m.RuleId).ToArray();
        Assert.Equal(2, both.Distinct().Count());

        module.DispatchEventCast(boss, hit, 1.3f);
        var remaining = Emit(module, boss, 1.4f, [target, other]);
        var last = Assert.Single(remaining.HazardMeta.ToArray(), m => m.ActionId == 19693);
        Assert.Equal(both[1], last.RuleId);
        module.DispatchEventCast(Actor(30, 1, 0), hit, 1.5f);
        Assert.DoesNotContain(Emit(module, boss, 1.6f, [target, other]).HazardMeta.ToArray(), m => m.ActionId == 19693);
    }

    [Fact]
    public void ReverseTethersDoNotCollapseOnASharedSelfTargetedHit()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load("p3sphoinix", cache.Path);
        var boss = Actor(10, 0x353Fu, 10);
        var first = Player(2, 2);
        var second = Player(3, 3);
        var module = GetModule(loaded, boss);
        module.DispatchTethered(first, Link(89, boss.EntityId), 1f);
        module.DispatchTethered(second, Link(89, boss.EntityId), 1f);
        var hit = new ActorCastInfo { ActionId = 26369, TargetEntityId = boss.EntityId };
        module.DispatchEventCast(boss, hit, 1.1f);
        Assert.Equal(2, Emit(module, boss, 1.2f, [first, second]).HazardMeta.ToArray().Count(m => m.ActionId == 26369));
        module.DispatchEventCast(boss, hit with { TargetEntityId = first.EntityId }, 1.3f);
        var remaining = Emit(module, boss, 1.4f, [first, second]);
        Assert.Equal(second.PosXZ, Hazard(remaining, 26369).Origin);
        module.DispatchEventCast(boss, hit, 1.5f);
        Assert.DoesNotContain(Emit(module, boss, 1.6f, [first, second]).HazardMeta.ToArray(), m => m.ActionId == 26369);
    }

    [Fact]
    public void GriauleRespectsSaplingAssignmentsTransfersAndResolution()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load("d02dohn_mheg", cache.Path);
        var boss = Actor(10, 0x98E, 7, -339);
        var module = GetModule(loaded, boss);
        var sapling = Actor(11, 0xEFB, 25, -339);
        var friend = Player(2, 15);
        var link = Link(84, boss.EntityId);
        module.DispatchActorCreated(sapling, 1f);
        module.DispatchTethered(sapling, link, 1.1f);
        var active = Emit(module, boss, 1.2f, [friend, sapling]);
        VerifyOwnership(active, 84, 8899);
        Assert.True(active.HasGoal);
        Assert.Equal(GoalHintKind.PointAnchor, active.LastGoalHintKind);
        module.DispatchTethered(sapling, Link(84, friend.EntityId), 2f);
        Assert.False(Emit(module, boss, 2f, [friend, sapling]).HasGoal);
        module.DispatchTethered(sapling, link, 3f);
        module.DispatchUntethered(sapling, Link(84, friend.EntityId), 3.1f);
        Assert.True(Emit(module, boss, 3.2f, [friend, sapling]).HasGoal);
        module.DispatchUntethered(sapling, Link(0, 0), 4f);
        Assert.False(Emit(module, boss, 4f, [friend, sapling]).HasGoal);
        module.DispatchTethered(sapling, link, 5f);
        module.DispatchEventCast(sapling, new ActorCastInfo { ActionId = 8899 }, 5.3f);
        Assert.False(Emit(module, boss, 5.4f, [friend, sapling]).HasGoal);
    }

    [Theory]
    [InlineData("d02dohn_mheg", 0x98Eu, 8906u, 8906u, 4f)]
    [InlineData("d02dohn_mheg", 0xF14u, 13547u, 13547u, 4f)]
    [InlineData("d02dohn_mheg", 0xF14u, 13952u, 13953u, 5f)]
    [InlineData("d03qitana_ravel", 0x27AFu, 15500u, 15500u, 8f)]
    public void DelayedImpactNeverReversesTimeAndStillExpires(
        string key, uint bossId, uint visual, uint action, float castTime)
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(key, cache.Path);
        var boss = Actor(10, bossId, 0, 315);
        var module = GetModule(loaded, boss);
        var cast = new ActorCastInfo { ActionId = visual, StartSec = 1, EndSec = 1 + castTime };
        if (key == "d03qitana_ravel")
            module.DispatchActorEAnim(Actor(20, 0, 10, 315), 4, 8, 1f);
        else
            module.DispatchCastStarted(boss, cast, 1f);

        var first = Hazard(Emit(module, boss, 1.1f, []), action);
        Assert.InRange(first.EndSec - first.StartSec, 0.34f, 0.36f);
        var late = first.EndSec + 0.1f;
        Assert.DoesNotContain(Emit(module, boss, late, []).HazardMeta.ToArray(), h => h.ActionId == action);
        Assert.DoesNotContain(Emit(module, boss, late + 2f, []).HazardMeta.ToArray(), h => h.ActionId == action);
        if (key != "d03qitana_ravel")
        {
            module.DispatchCastStarted(boss, cast, 30f);
            module.DispatchCastCancelled(boss, cast, 30.2f);
            Assert.DoesNotContain(Emit(module, boss, 30.3f, []).HazardMeta.ToArray(), h => h.ActionId == action);
        }
    }

    [Theory]
    [InlineData("criticalengagement", 0x32CBu, 0x32CCu, 4u, 24359u)]
    [InlineData("d03qitana_ravel", 0x2A40u, 0x28E8u, 37u, 15918u)]
    public void TetherTelegraphsAreOwnedAndClearOnResolution(
        string key, uint bossId, uint sourceId, uint tether, uint action)
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load(key, cache.Path);
        var boss = Actor(10, bossId, 0);
        var source = Actor(20, sourceId, 2);
        var module = GetModule(loaded, boss);
        module.DispatchTethered(source, Link(tether, boss.EntityId), 2f);
        var active = Emit(module, boss, 2.2f, [source]);
        VerifyOwnership(active, tether, action);
        var hazard = Hazard(active, action);
        Assert.Equal(35f, hazard.Param1);
        var effect = new ActorCastInfo { ActionId = action };
        if (tether == 4)
            module.DispatchCastFinished(source, effect, 22.9f);
        else
            module.DispatchEventCast(source, effect, 8f);
        Assert.DoesNotContain(Emit(module, boss, 23f, [source]).HazardMeta.ToArray(), h => h.ActionId == action);
    }

    [Fact]
    public void AkhMornZeroBreakOnlyClearsTheCurrentPairAndPuddleIdentityTracksTheObject()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = Load("un5", cache.Path);
        var boss = Actor(10, 0x4DDE, 30);
        var module = GetModule(loaded, boss);
        var partner = Player(2, 3);
        var other = Player(3, -3);
        module.DispatchTethered(partner, Link(22, 1), 2f);
        module.DispatchUntethered(other, Link(0, 0), 2.1f);
        Assert.NotNull(Emit(module, boss, 2.2f, [partner, other]).NextTankBusterInSec);
        module.DispatchUntethered(Player(1, 0), Link(0, partner.EntityId), 2.3f);
        Assert.Null(Emit(module, boss, 2.4f, [partner, other]).NextTankBusterInSec);
        module.DispatchTethered(partner, Link(22, 1), 2.5f);
        module.DispatchUntethered(partner, Link(0, 0), 2.6f);
        Assert.Null(Emit(module, boss, 2.7f, [partner, other]).NextTankBusterInSec);

        var puddle = Actor(0x100000003UL, 0x1EA7E9, 30);
        var next = Actor(0x200000003UL, 0x1EA7E9, 30);
        var first = Hazard(Emit(module, boss, 5f, [puddle]), 50293);
        Assert.Equal(14f, first.Param1);
        Assert.Equal(first.Id, Hazard(Emit(module, boss, 5.5f, [puddle]), 50293).Id);
        Assert.NotEqual(first.Id, Hazard(Emit(module, boss, 6f, [next]), 50293).Id);
    }
}
