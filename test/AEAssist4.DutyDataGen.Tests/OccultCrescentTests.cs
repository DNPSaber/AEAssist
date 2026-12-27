using System.Collections.Frozen;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>Replay Occult Crescent telegraphs and their resolving events.</summary>
public sealed class OccultCrescentTests(OccultCrescentTests.Scripts scripts) : IClassFixture<OccultCrescentTests.Scripts>
{
    [Fact]
    public void Roulette_ResolvesEachAnimationAgainstItsOwnEventObject()
    {
        var mod = scripts.Module(0x4D8F);
        var tracker = new EncounterWorldTracker();
        var frame = new CombatFrame
        {
            Header = new(1000, 1346, 1),
            Player = new PlayerSnapshot { ObjectId = 1, InCombat = true },
            Encounter = new EncounterSnapshot { TerritoryId = 1346 },
            Entities = new[]
            {
                new EntitySnapshot { ObjectId = 11, ObjectKind = EntityObjectKind.EventObj, DataId = 0x1EC02B, FacingRadians = 0.3f },
                new EntitySnapshot { ObjectId = 12, ObjectKind = EntityObjectKind.EventObj, DataId = 0x1EC02C, FacingRadians = 0.6f }
            },
            Events = new CombatEventBatch(990, 1000, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.EventObjectAnimation, 12, 0x40020, 1000, 1, 1),
                new(CombatEventKind.EventObjectState, 11, 0x40020, 1000, 1, 2),
                new(CombatEventKind.EventObjectAnimation, 11, 0x40010, 1000, 1, 3)
            })
        };
        var world = tracker.ProcessFrame(frame, mod);
        var sink = new Sink();
        mod.Update(world);
        mod.Emit(world, sink);
        var outer = sink.Active.Where(h => h.ActionId == 49790).ToArray();
        var inner = sink.Active.Where(h => h.ActionId == 49789).ToArray();
        Assert.Equal(2, outer.Length);
        Assert.Equal(2, inner.Length);
        Assert.Equal(0f, MechanicsMath.AngleDelta(0.3f + MathF.PI / 2, outer[0].FacingRad), 4);
        Assert.Equal(0f, MechanicsMath.AngleDelta(0.6f - MathF.PI, inner[0].FacingRad), 4);
        Assert.Equal(10f, outer[0].EndSec, 3);
    }

    [Theory]
    [InlineData(0x10, 90f, 60f)]
    [InlineData(0x20, -45f, -180f)]
    public void Roulette_OffsetsBothOppositeSectors(int state, float outer, float inner)
    {
        var mod = scripts.Module(0x4D8F);
        mod.DispatchCastFinished(default, new ActorCastInfo { ActionId = 49787 }, 1f);
        mod.DispatchActorEAnim(Actor(2, 0x1EC02B), 4, (ushort)state, 9f);
        mod.DispatchActorEAnim(Actor(3, 0x1EC02C), 4, (ushort)state, 9f);
        var result = Read(mod, 10f);
        Assert.Equal(5f, Assert.Single(result.Active, h => h.ActionId == 49788).Param1);
        CheckPair(49790, outer);
        CheckPair(49789, inner);
        mod.DispatchEventCast(default, new ActorCastInfo { ActionId = 49788 }, 19f);
        Assert.Empty(Read(mod, 19f).Active);

        void CheckPair(uint id, float degrees)
        {
            var sectors = result.Active.Where(h => h.ActionId == id).ToArray();
            Assert.Equal(2, sectors.Length);
            var angle = degrees * MathF.PI / 180f;
            Assert.Equal(0f, MechanicsMath.AngleDelta(angle, sectors[0].FacingRad), 4);
            Assert.Equal(0f, MechanicsMath.AngleDelta(angle + MathF.PI, sectors[1].FacingRad), 4);
        }
    }

    [Theory]
    [InlineData(49756u, 49766u, 48.789f, 53.749f, 53.782f, 54.813f, HazardShape.Circle)]
    [InlineData(49757u, 49767u, 41.672f, 46.633f, 46.706f, 47.708f, HazardShape.Donut)]
    public void TerritorialDispute_BlizzardPersistsUntilHelperHit(uint visual, uint hit, float start,
        float castEnd, float release, float impact, HazardShape shape)
    {
        var mod = scripts.Module(0x4D5E);
        var center = new Vector2(-90.013f, 865.995f);
        var boss = Actor(2, 0x4D5E);
        var helper = Actor(3, 19808);
        var cast = new ActorCastInfo { ActionId = visual, EndSec = castEnd, HasLocation = true, LocationXZ = center };
        var resolve = new ActorCastInfo { ActionId = hit };
        mod.DispatchCastStarted(boss, cast, start);
        var early = Assert.Single(Read(mod, castEnd - 0.1f).Active);
        Assert.True(early.StartSec <= castEnd && early.EndSec >= impact);
        mod.DispatchEventCast(boss, cast, release);
        mod.DispatchCastFinished(boss, cast, release + 0.019f);
        var hazard = Assert.Single(Read(mod, impact - 0.01f).Active);
        Assert.Equal(hit, hazard.ActionId);
        Assert.Equal(center, hazard.OriginXZ);
        Assert.Equal(shape, hazard.Shape);
        Assert.Equal(shape == HazardShape.Circle ? 10f : 40f, hazard.Param1);
        if (shape == HazardShape.Donut)
            Assert.Equal(10f, hazard.Param2);
        mod.DispatchEventCast(helper, resolve, impact);
        mod.DispatchEventCast(helper, resolve, impact);
        Assert.Empty(Read(mod, impact).Active);
    }

    [Fact]
    public void TerritorialDispute_BlizzardClearsOnCancelOrMissingHelper()
    {
        var mod = scripts.Module(0x4D5E);
        var boss = Actor(2, 0x4D5E);
        var cast = new ActorCastInfo { ActionId = 49757, EndSec = 5f };
        mod.DispatchCastStarted(boss, cast, 0f);
        mod.DispatchCastCancelled(boss, cast, 2f);
        Assert.Empty(Read(mod, 2.1f).Active);
        cast = cast with { EndSec = 10f };
        mod.DispatchCastStarted(boss, cast, 5f);
        mod.DispatchCastFinished(boss, cast, 10f);
        Assert.Single(Read(mod, 11.05f).Active);
        Assert.Empty(Read(mod, 11.3f).Active);
    }

    [Theory]
    [InlineData(49756u, 49766u, 48.789f, 53.782f, 54.813f)]
    [InlineData(49757u, 49767u, 41.672f, 46.706f, 47.708f)]
    public void TerritorialDispute_BlizzardTracksLateVisualRelease(uint visual, uint hit, float start,
        float release, float impact)
    {
        var mod = scripts.Module(0x4D5E);
        var boss = Actor(2, 0x4D5E);
        var cast = new ActorCastInfo { ActionId = visual, EndSec = start + 4.7f };
        mod.DispatchCastStarted(boss, cast, start);
        mod.DispatchCastFinished(boss, cast, cast.EndSec);
        mod.DispatchEventCast(boss, cast, release);
        Assert.Equal(hit, Assert.Single(Read(mod, impact - 0.01f).Active).ActionId);
        mod.DispatchEventCast(Actor(3, 19808), new ActorCastInfo { ActionId = hit }, impact);
        Assert.Empty(Read(mod, impact).Active);
    }

    [Fact]
    public void Unbridled_ReservesRingUntilJumpResolves()
    {
        var mod = scripts.Module(0x4703, 1252);
        var jump = new ActorCastInfo { ActionId = 37323, EndSec = 8f };
        mod.DispatchCastStarted(default, jump, 0f);
        var result = Read(mod, 6f);
        Assert.All(result.Active, h => Assert.Equal(37323u, h.ActionId));
        var disk = Assert.Single(result.Active, h => h.Shape == HazardShape.Circle);
        var ring = Assert.Single(result.Future);
        Assert.Equal(37807u, ring.ActionId);
        Assert.True(ring.StartSec > disk.EndSec);
        Assert.Equal(10.1f, ring.EndSec, 2);
        mod.DispatchEventCast(default, jump, 8f);
        mod.DispatchCastStarted(default, new ActorCastInfo { ActionId = 37807, EndSec = 10.3f }, 8.8f);
        var active = Assert.Single(Read(mod, 9f).Active);
        Assert.Equal(HazardShape.Donut, active.Shape);
        Assert.Equal(10.3f, active.EndSec, 2);
    }

    [Fact]
    public void RagingThrall_SortsTremorsAndAdvancesEightSwipes()
    {
        var mod = scripts.Module(0x4C26);
        for (var i = 2; i >= 0; --i)
            mod.DispatchCastStarted(default, new ActorCastInfo { ActionId = 47607u + (uint)i, EndSec = 6f + i * 2f }, 0f);
        var waves = Read(mod, 1f);
        Assert.Equal(10f, Assert.Single(waves.Active).Param1);
        Assert.Equal(new[] { 20f, 30f }, waves.Future.Select(h => h.Param1));
        for (var i = 0; i < 3; ++i)
        {
            var id = 47607u + (uint)i;
            Assert.Equal(id, Assert.Single(Read(mod, 5f + i * 2f).Active).ActionId);
            mod.DispatchCastFinished(default, new ActorCastInfo { ActionId = id }, 6f + i * 2f);
        }
        for (var i = 0; i < 8; ++i)
            mod.DispatchCastStarted(default, new ActorCastInfo { ActionId = 47601, RotationRad = i * 0.35f, EndSec = 13f + i }, 12f + i);
        for (var i = 0; i < 8; ++i)
        {
            var at = 21.3f + i * 2f;
            var cone = Assert.Single(Read(mod, at - 0.1f).Active);
            Assert.Equal(i * 0.35f, cone.FacingRad, 3);
            Assert.Equal(at, cone.EndSec, 3);
            mod.DispatchEventCast(default, new ActorCastInfo { ActionId = 47602u + (uint)(i % 4) }, at);
        }
        Assert.Empty(Read(mod, 36f).Active);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Duet_PairsElementWithMarkedTargetInEitherOrder(bool iconFirst)
    {
        var mod = scripts.Module(0x4C19);
        mod.DispatchCastStarted(default, new ActorCastInfo { ActionId = 47646, EndSec = 18f }, 1f);
        var mark = Actor(40, 0x4A35, 100f);
        if (iconFirst)
            mod.DispatchEventIcon(mark, 722, 40, 2f);
        mod.DispatchTethered(Actor(41, 0x4C1B), new ActorTetherEvent { TetherId = 411, TargetEntityId = 40 }, 2f);
        if (!iconFirst)
            mod.DispatchEventIcon(mark, 722, 40, 2f);
        mod.DispatchEventIcon(Actor(42, 0x4A35, 140f), 722, 42, 2f);
        mod.DispatchTethered(Actor(43, 0x4C1C), new ActorTetherEvent { TetherId = 411, TargetEntityId = 42 }, 2f);
        var result = Read(mod, 10f, [Actor(44, 0x4C1F, 101f), Actor(45, 0x4C20, 102f), Actor(46, 0x4C20, 141f)]);
        Assert.Equal(100f, Assert.Single(result.Active, h => h.ActionId == 50699).OriginXZ.X);
        Assert.Equal(140f, Assert.Single(result.Active, h => h.ActionId == 50700).OriginXZ.X);
        Assert.Equal(44UL, Assert.Single(result.Active, h => h.ActionId == 47714).OwnerEntityId);
        Assert.Equal(46UL, Assert.Single(result.Active, h => h.ActionId == 47715).OwnerEntityId);
    }

    [Fact]
    public void Cyclosword_ResolvesOnlyMatchingSwordAndReversesItsShape()
    {
        var mod = scripts.Module(0x4D7E);
        var a = Actor(3, 0x4D81) with { ModelState = 7, AnimState1 = 1 };
        var b = Actor(4, 0x4D81) with { ModelState = 5, AnimState1 = 1 };
        var status = new ActorStatusEvent { StatusId = 3558 };
        mod.DispatchStatusGain(a, status, 1f);
        mod.DispatchStatusGain(b, status, 1f);
        var result = Read(mod, 3f);
        Assert.Equal(49652u, Assert.Single(result.Active, h => h.OwnerEntityId == 3).ActionId);
        Assert.Equal(49650u, Assert.Single(result.Active, h => h.OwnerEntityId == 4).ActionId);
        mod.DispatchCastFinished(b, new ActorCastInfo { ActionId = 49650 }, 13.3f);
        var follow = Read(mod, 13.3f);
        Assert.Equal(49652u, Assert.Single(follow.Active).ActionId);
        var flipped = Assert.Single(follow.Future, h => h.OwnerEntityId == 4);
        Assert.Equal(49653u, flipped.ActionId);
        Assert.Equal(17.2f, flipped.EndSec, 2);
    }

    [Fact]
    public void ThreeGraves_OrdersHeadsByElementStatusAndSwitchesToCasts()
    {
        var mod = scripts.Module(0x4BE7);
        var boss = Actor(6, 0x4BE7);
        for (var i = 0; i < 3; ++i)
            mod.DispatchTethered(Actor((ulong)i + 10, 0x4BE8), new ActorTetherEvent { TetherId = (uint)i + 400 }, 1f);
        mod.DispatchStatusGain(boss, new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45B }, 2f);
        mod.DispatchStatusGain(boss, new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45A }, 4f);
        mod.DispatchStatusGain(boss, new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45C }, 6f);
        var result = Read(mod, 7f);
        Assert.Equal(47511u, Assert.Single(result.Active).ActionId);
        Assert.Equal(17.4f, Assert.Single(result.Future, h => h.ActionId == 47510).EndSec, 2);
        Assert.Equal(4, result.Future.Count(h => h.ActionId == 47513));
        mod.DispatchCastStarted(Actor(11, 0x4BE8), new ActorCastInfo { ActionId = 47511, EndSec = 11f }, 9.5f);
        Assert.Equal(11f, Assert.Single(Read(mod, 10f).Active, h => h.ActionId == 47511).EndSec);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThreeGraves_ExpiresBetweenRoundsWithoutReplayingResolvedElements(bool tetherFirst)
    {
        var mod = scripts.Module(0x4BE7);
        var boss = Actor(6, 0x4BE7);
        var fire = new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45A };
        var ice = new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45B };
        var lightning = new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45C };
        for (var i = 0; i < 3; ++i)
            mod.DispatchTethered(Actor((ulong)i + 10, 0x4BE8), new ActorTetherEvent { TetherId = (uint)i + 400 }, 1f);
        mod.DispatchStatusGain(boss, fire, 2f);
        mod.DispatchStatusGain(boss, fire, 2.1f);
        mod.DispatchStatusGain(boss, ice, 4f);
        mod.DispatchStatusGain(boss, lightning, 6f);
        Assert.Equal(10.9f, Assert.Single(Read(mod, 7f).Active).EndSec, 2);
        mod.DispatchStatusGain(boss, fire, 12f);
        var second = Read(mod, 13f);
        Assert.Equal(17.4f, Assert.Single(second.Active).EndSec, 2);
        Assert.Equal(4, second.Future.Count);
        Assert.All(second.Future, h => Assert.Equal(47513u, h.ActionId));
        var hit = new ActorCastInfo { ActionId = 47511, EndSec = 17.4f };
        mod.DispatchCastStarted(Actor(11, 0x4BE8), hit, 16f);
        mod.DispatchCastFinished(Actor(11, 0x4BE8), hit, 17.4f);

        var next = Actor(20, 0x4BE8, 105f);
        var tether = new ActorTetherEvent { TetherId = 401 };
        if (tetherFirst) mod.DispatchTethered(next, tether, 39f);
        mod.DispatchStatusGain(boss, ice, 40f);
        if (!tetherFirst) mod.DispatchTethered(next, tether, 40.1f);
        mod.DispatchStatusGain(boss, fire, 42f);
        var round = Read(mod, 43f);
        var cross = Assert.Single(round.Active);
        Assert.Equal(47511u, cross.ActionId);
        Assert.Equal(next.EntityId, cross.OwnerEntityId);
        Assert.Equal(48.9f, cross.EndSec, 2);
        Assert.Empty(round.Future);
    }

    [Fact]
    public void FertileGround_UsesTheLocalPlayersSide()
    {
        var mod = scripts.Module(0x4BE7);
        var head = Actor(11, 0x4BE8, 100f) with { PositionYalms = new Vector3(100, 0, 780) };
        mod.DispatchStatusGain(head, new ActorStatusEvent { StatusId = 2552, ExtraParam = 0x45D }, 1f);
        Assert.Empty(Read(mod, 3f).Active);
        var dread = Assert.Single(Read(mod, 3f, status: 5136).Active);
        var panic = Assert.Single(Read(mod, 3f, status: 5137).Active);
        Assert.Equal(MathF.PI, MathF.Abs(MechanicsMath.AngleDelta(dread.FacingRad, panic.FacingRad)), 4);
        mod.DispatchEventCast(default, new ActorCastInfo { ActionId = 47517 }, 14.7f);
        Assert.Empty(Read(mod, 14.8f, status: 5136).Active);
    }

    [Theory]
    [InlineData(0x44C, 48452)]
    [InlineData(0x44D, 48451)]
    public void Predict_ReplacesRotatedPredictionWithRealCast(int extra, int id)
    {
        var mod = scripts.Module(0x4B67);
        var actor = Actor(3, 0x4B6B) with { PositionYalms = new Vector3(0, 0, -618) };
        mod.DispatchStatusGain(actor, new ActorStatusEvent { StatusId = 2552, ExtraParam = (ushort)extra }, 1f);
        var prediction = Assert.Single(Read(mod, 2f).Active);
        Assert.Equal((uint)id, prediction.ActionId);
        Assert.Equal(-13.4234f, prediction.OriginXZ.X, 3);
        Assert.Equal(-620.25f, prediction.OriginXZ.Y, 3);
        Assert.Equal(10.8f, prediction.EndSec, 2);
        mod.DispatchCastStarted(actor, new ActorCastInfo { ActionId = (uint)id, HasLocation = true, LocationXZ = new(-12, -620), EndSec = 11f }, 10.5f);
        var real = Assert.Single(Read(mod, 10.6f).Active);
        Assert.Equal(new Vector2(-12, -620), real.OriginXZ);
        Assert.Equal(11f, real.EndSec);
    }

    [Theory]
    [InlineData(139.620f, 142.320f, 142.641f, -510.521f, -649.5f, -1.571f, -514.391f, -646.695f)]
    [InlineData(139.620f, 142.589f, 142.641f, -510.521f, -649.5f, -1.571f, -514.391f, -646.695f)]
    [InlineData(210.031f, 212.999f, 213.005f, -527.52f, -632.502f, 3.142f, -526.141f, -637.640f)]
    [InlineData(217.380f, 220.350f, 220.358f, -510.521f, -649.5f, -1.571f, -514.936f, -647.132f)]
    public void Acclaim_CoversLateJoinUntilTheActualHit(float start, float finish, float hit, float x, float z,
        float rotation, float playerX, float playerZ)
    {
        var mod = scripts.Module(0x4BBE);
        var caster = Actor(10, 0x4BBF) with { PositionYalms = new(x, 48, z) };
        var cast = new ActorCastInfo { ActionId = 47158, RotationRad = rotation, EndSec = finish };
        mod.DispatchCastStarted(caster, cast, start);
        mod.DispatchCastFinished(caster, cast, finish);
        var cone = Assert.Single(Read(mod, hit).Active, h => h.ActionId == 47158);
        Assert.Equal(HazardShape.Cone, cone.Shape);
        Assert.InRange(cone.EndSec, hit, hit + 0.3f);
        var player = new Vector2(playerX, playerZ);
        Assert.True(Vector2.Distance(player, cone.OriginXZ) < cone.Param1);
        Assert.True(MathF.Abs(MechanicsMath.AngleDelta(cone.FacingRad,
            MechanicsMath.FacingBetween(cone.OriginXZ, player))) < cone.Param2);
        mod.DispatchEventCast(caster, cast, hit);
        Assert.Empty(Read(mod, hit).Active);
    }

    [Fact]
    public void Acclaim_ReconcilesEachGolemWithoutConsumingItsNeighbors()
    {
        var mod = scripts.Module(0x4BBE);
        var a = Actor(2, 0x4BBF) with { PositionYalms = new(-510.521f, 48, -649.5f) };
        var b = Actor(3, 0x4BBF) with { PositionYalms = new(-527.52f, 48, -632.502f) };
        var markerA = a with { EntityId = 12 };
        var markerB = b with { EntityId = 13 };
        var first = new ActorCastInfo { ActionId = 47157, EndSec = 134.266f };
        mod.DispatchCastStarted(a, first, 122.295f);
        mod.DispatchCastStarted(b, first, 122.295f);
        mod.DispatchStatusGain(markerB, new ActorStatusEvent { StatusId = 2056, ExtraParam = 0x43B }, 123.856f);
        mod.DispatchStatusGain(markerA, new ActorStatusEvent { StatusId = 2056, ExtraParam = 0x43C }, 123.856f);
        Read(mod, 124, [markerA, markerB]);
        mod.DispatchEventCast(b, first, 134.298f);
        mod.DispatchEventCast(a, first, 134.298f);
        var forecast = Read(mod, 139).Active;
        Assert.Equal(2, forecast.Count);
        Assert.All(forecast, h => Assert.InRange(h.EndSec, 142.59f, 142.99f));
        var next = new ActorCastInfo { ActionId = 47158, EndSec = 142.589f, RotationRad = 1.571f };
        mod.DispatchCastStarted(b, next, 139.620f);
        var live = Read(mod, 142.6f).Active;
        Assert.Equal(2, live.Count);
        Assert.Equal(1.571f, Assert.Single(live, h => h.OriginXZ == b.PosXZ).FacingRad, 3);
        mod.DispatchEventCast(b, next, 142.641f);
        mod.DispatchEventCast(b, next, 142.641f);
        Assert.Equal(a.PosXZ, Assert.Single(Read(mod, 142.641f).Active).OriginXZ);
        mod.DispatchEventCast(a, next, 142.641f);
        Assert.Empty(Read(mod, 143).Active);
        Assert.Equal(2, Read(mod, 149.8f).Active.Count);
        Assert.Empty(Read(mod, 162).Active);
    }

    private static EncounterActor Actor(ulong id, uint type, float x = 0f) =>
        new() { EntityId = id, DataId = type, PositionYalms = new(x, 0, 0), IsHostile = true };

    private static Sink Read(EncounterModule module, float now, EncounterActor[]? actors = null, uint status = 0)
    {
        var player = new EncounterActor { EntityId = 1, PartySlot = 0 };
        var world = new EncounterWorldView
        {
            NowSec = now, Player = player, PlayerSlot = 0, Party = [player], Actors = actors ?? [],
            Arena = module.CurrentBounds, RunState = module.RunState,
            Statuses = [new EncounterStatus { TargetEntityId = 1, StatusId = status }]
        };
        var sink = new Sink();
        module.Update(in world);
        module.Emit(in world, sink);
        return sink;
    }

    public sealed class Scripts : IDisposable
    {
        private readonly Dictionary<int, RoslynScriptCompileResult> _loaded = [];

        public EncounterModule Module(uint boss, int territory = 1346)
        {
            if (!_loaded.TryGetValue(territory, out var result))
            {
                var root = new DirectoryInfo(AppContext.BaseDirectory);
                while (root is not null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
                    root = root.Parent;
                Assert.NotNull(root);
        var dir = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "scripts", $"criticalengagement_{territory}");
                var files = Directory.GetFiles(dir, "*.cs").Order(StringComparer.Ordinal)
                    .Select(path => new ScriptSource(Path.GetFileName(path), path, File.ReadAllText(path))).ToArray();
                var assembly = typeof(EncounterModule).Assembly;
                var options = new RoslynScriptCompileOptions
                {
                    CacheVersionSalt = "encounter-script-v1",
                    AssemblyNamePrefix = "EncScript_",
                    LoadContextPrefix = "EncScript",
                    SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
                    ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
                    ExtraSharedAssemblies = new[] { assembly }.ToFrozenDictionary(a => a.GetName().Name!, StringComparer.OrdinalIgnoreCase)
                };
                result = new RoslynScriptCompiler().CompileOrLoadFromCache(files, Path.Combine(root.FullName, "artifacts", "script-validate-cache"), options);
                Assert.True(result.Success);
                _loaded.Add(territory, result);
            }
            var type = result.Assembly!.GetExportedTypes().Single(t => typeof(MultiBossEncounterScript).IsAssignableFrom(t));
            var script = (MultiBossEncounterScript)Activator.CreateInstance(type)!;
            var view = new EncounterWorldView { Actors = [Actor(2, boss)] };
            return Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in view));
        }

        public void Dispose()
        {
            foreach (var result in _loaded.Values)
                result.LoadContext?.Unload();
        }
    }

    private sealed class Sink : IMechanicSink
    {
        public List<HazardSpec> Active { get; } = [];
        public List<HazardSpec> Future { get; } = [];
        public void SubmitHazard(in HazardSpec hazard) => Active.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) => Future.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
