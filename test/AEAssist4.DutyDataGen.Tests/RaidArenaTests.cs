using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

public sealed class RaidArenaTests
{
    [Fact]
    public void DeadWakeKeepsSouthEdgeFixedAndRestoresTheFloor()
    {
        using var duty = new Duty("m09nvampfatale");
        var m = duty.Stage();
        m.DispatchCastStarted(default, new ActorCastInfo { ActionId = 45875 }, 1f);
        var sides = Step(m, 2f);
        Assert.True(sides.Hit(45875, 85, 100));
        Assert.True(sides.Hit(45875, 115, 100));
        Assert.False(sides.Hit(45875, 100, 100));
        Map(m, 0, 0x00020001);
        for (var i = 1; i <= 4; i++)
        {
            m.DispatchCastFinished(default, new ActorCastInfo { ActionId = 45877 }, 10f * i);
            Step(m, 10f * i);
            var edge = 80 + Math.Min(3, i) * 10;
            var bounds = m.CurrentBounds.ToArenaBounds();
            Assert.False(bounds.ContainsPlayer(new(100, edge - 1)));
            Assert.True(bounds.ContainsPlayer(new(100, edge + 1)));
            Assert.True(bounds.ContainsPlayer(new(100, 119)));
            Assert.False(bounds.ContainsPlayer(new(111, 115)));
        }
        Map(m, 0, 0x00080004);
        Assert.True(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(81, 81)));
        Map(m, 0x10, 0x00020001);
        Assert.False(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(81, 81)));
        m.ResetTransientCombatState();
        Assert.Equal(ArenaShape.Rect, m.CurrentBounds.Shape);
    }

    [Fact]
    public void FireAndThunderUseOppositeBanksAndSandFollowsMapEffects()
    {
        using var duty = new Duty("m06nsugarriot");
        var m = duty.Stage();
        Map(m, 4, 0x00020001);
        foreach (var action in new uint[] { 42588, 42590 })
        {
            var cast = new ActorCastInfo { ActionId = action, EndSec = 7f };
            m.DispatchCastStarted(default, cast, 1f);
            var danger = Step(m, 2f);
            Assert.Equal(action == 42590, danger.Hit(action, 100, 100));
            Assert.Equal(action == 42590, danger.Hit(action, 103, 84));
            Assert.Equal(action == 42588, danger.Hit(action, 101, 91));
            Assert.Equal(action == 42588, danger.Hit(action, 85, 85));
            m.DispatchCastFinished(default, cast, 7f);
            Assert.Empty(Step(m, 7f).Hazards);
        }
        Map(m, 4, 0x00200010);
        var bounds = m.CurrentBounds.ToArenaBounds();
        Assert.True(bounds.ContainsPlayer(new(101, 91)));
        Assert.False(bounds.ContainsPlayer(new(100, 100)));
        Map(m, 4, 0x08000004);
        Map(m, 0x22, 0x00020001);
        var sand = Assert.Single(Step(m, 2f).Hazards);
        Assert.Equal(new Vector2(120, 100), sand.OriginXZ);
        Assert.Equal(23f, sand.Param1);
        Assert.Equal(7f, sand.EndSec);
        Map(m, 0x22, 0x00080004);
        Assert.Empty(Step(m, 3f).Hazards);
    }

    [Theory]
    [InlineData(42588u)]
    [InlineData(42590u)]
    public void ElementalFloorRequiresShallowWater(uint action)
    {
        using var duty = new Duty("m06nsugarriot");
        var m = duty.Stage();
        var cast = new ActorCastInfo { ActionId = action, EndSec = 20f };
        bool Applies(float now) => Step(m, now).Hazards.Any(h => h.ActionId == action && h.Shape == HazardShape.Polygon);

        m.DispatchCastStarted(default, cast, 1f);
        Assert.False(Applies(1.1f));
        Map(m, 4, 0x00020001);
        Assert.False(Applies(1.2f));
        m.DispatchCastStarted(default, cast, 2f);
        Assert.True(Applies(2.1f));
        Map(m, 4, 0x08000004);
        Assert.False(Applies(2.2f));
        m.DispatchCastStarted(default, cast, 3f);
        Assert.False(Applies(3.1f));
        Map(m, 4, 0x00020001);
        Map(m, 4, 0x00800040);
        Assert.True(Step(m, 4f).Hit(0, 100, 100));
        m.DispatchCastStarted(default, cast, 5f);
        Assert.False(Applies(5.1f));
        Map(m, 4, 0x00200010);
        m.DispatchCastStarted(default, cast, 9f);
        Assert.False(Applies(9.1f));
        Map(m, 4, 0x00020001);
        m.ResetTransientCombatState();
        m.DispatchCastStarted(default, cast, 10f);
        Assert.False(Applies(10.1f));
    }

    [Fact]
    public void QuicksandRemainsActiveAfterTelegraphUntilClearOrTimeout()
    {
        using var duty = new Duty("m06nsugarriot");
        var m = duty.Stage();
        Map(m, 0x20, 0x00020001);
        var active = Assert.Single(Step(m, 12f).Hazards);
        Assert.Equal(new Vector2(100, 80), active.OriginXZ);
        Assert.Equal(12f, active.StartSec);
        Assert.True(active.EndSec >= 13f);
        Map(m, 0x21, 0x00080004);
        Assert.Single(Step(m, 20f).Hazards);
        Map(m, 0x20, 0x00080004);
        Assert.Empty(Step(m, 21f).Hazards);
        m.DispatchMapEffect(new MapEffectEvent { Index = 0x21, State = 0x00020001, ObservedAtSec = 22f });
        Assert.Single(Step(m, 32f).Hazards);
        Assert.Empty(Step(m, 80f).Hazards);
    }

    [Theory]
    [InlineData(0x00020001, 0x00200010, 107.5f)]
    [InlineData(0x02000100, 0x08000400, 92.5f)]
    public void BrokenFloorRestrictsMovementUntilBridgeReturns(int split, int repair, float z)
    {
        using var duty = new Duty("m12nlindwurm");
        var m = duty.Stage();
        m.DispatchEventCast(new EncounterActor { PositionYalms = new(95, 0, 100) }, new ActorCastInfo { ActionId = 46202 }, 0f);
        Assert.False(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(95, 100)));
        Map(m, 0, (uint)split);
        var phase = Step(m, 2f, 85, z);
        Assert.Equal(4, phase.Islands.Count);
        Assert.True(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(85, z)));
        Assert.False(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(105, z)));
        Map(m, 0, (uint)repair);
        Assert.Empty(Step(m, 3f, 85, z).Islands);
        var joined = m.CurrentBounds.ToArenaBounds();
        for (var x = 81; x <= 119; x++)
            Assert.True(joined.ContainsPlayer(new(x, 100)));
        Assert.False(joined.ContainsPlayer(new(85, 200f - z)));
        Map(m, 0, 0x10000004);
        Assert.True(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(85, 200f - z)));
    }

    [Fact]
    public void CoilAllowsWalkingOnlyThroughTheFacingGap()
    {
        using var duty = new Duty("m12nlindwurm");
        var m = duty.Stage();
        m.DispatchStatusGain(default, new ActorStatusEvent { StatusId = 2518 }, 1f);
        Assert.False(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(115, 100)));
        m.DispatchEventCast(new EncounterActor { FacingRad = 0 }, new ActorCastInfo { ActionId = 46195 }, 2f);
        var phase = Step(m, 2.1f);
        Assert.True(phase.Hit(46396, 111, 100));
        Assert.True(phase.Hit(46199, 100, 100));
        var open = m.CurrentBounds.ToArenaBounds();
        for (var i = 0; i <= 60; i++)
            Assert.True(open.ContainsPlayer(new(100f + i * 0.25f, 100f)));
        for (var deg = 20; deg <= 340; ++deg)
        {
            var rad = float.DegreesToRadians(deg);
            Assert.False(open.ContainsPlayer(new(100f + 11f * MathF.Cos(rad), 100f + 11f * MathF.Sin(rad))));
        }
        m.DispatchStatusGain(default, new ActorStatusEvent { StatusId = 2518 }, 4f);
        Step(m, 4.1f, 115f);
        Assert.False(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(100, 100)));
        m.DispatchEventCast(default, new ActorCastInfo { ActionId = 46199 }, 7f);
        Assert.Empty(Step(m, 7.1f).Hazards);
        Assert.True(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(111, 100)));
    }

    [Fact]
    public void HobbesKeepsEachPartyOnItsOwnPlatform()
    {
        using var duty = new Duty("a10multilegmediummodel");
        var m = duty.Stage(0x2C2B);
        foreach (var center in new Vector2[] { new(-831, -225), new(-805, -270), new(-779, -225) })
        {
            var sample = Step(m, 2f, center.X + 3, center.Y - 6);
            Assert.Equal(3, sample.Islands.Count);
            Assert.Equal(center, m.CurrentBounds.CenterXZ);
            Assert.Equal(20f, m.CurrentBounds.HalfWidthOrRadius);
            Assert.False(m.CurrentBounds.ToArenaBounds().ContainsPlayer(new(-805, -240)));
        }
    }

    [Fact]
    public void CrystalTowerConesCoverFiftyFiveDegreesButNotSixtyFive()
    {
        using var duty = new Duty("a10trash1");
        foreach (var (boss, caster, action) in new (uint, uint, uint)[]
        {
            (0x92B, 0x92B, 735), (0x92E, 0x930, 489), (0x967, 0x96A, 1775),
            (0x95E, 0x95E, 1790), (0x962, 0x961, 489)
        })
        {
            var m = duty.Stage(boss);
            var actor = new EncounterActor { DataId = caster, EntityId = 100, PositionYalms = new(100, 0, 100) };
            m.DispatchCastStarted(actor, new ActorCastInfo { ActionId = action, EndSec = 3, HasLocation = true, LocationXZ = actor.PosXZ }, 1);
            var view = new EncounterWorldView
            {
                Player = new EncounterActor { EntityId = 1 }, Actors = [actor],
                NowSec = 2f, Arena = m.CurrentBounds, RunState = m.RunState
            };
            m.Update(view);
            var sample = new Sink();
            m.Emit(view, sample);
            Assert.Single(sample.Hazards, h => h.ActionId == action);
            Assert.True(sample.Hit(action, 104.096f, 102.868f));
            Assert.False(sample.Hit(action, 104.532f, 102.113f));
        }
    }

    [Fact]
    public void E01EdenPrimeHandlesPureLightCleaveTetherSpreadVoidzoneAndHints()
    {
        using var duty = new Duty("e01edenprime");
        var m = duty.Stage();
        var boss = new EncounterActor { EntityId = 100UL, DataId = 0x2499u, PositionYalms = new(100f, 0f, 100f), HitboxRadius = 4f, IsHostile = true };
        var self = new EncounterActor { EntityId = 1UL, PositionYalms = new(100f, 0f, 106f), PartySlot = 0 };
        var mt = new EncounterActor { EntityId = 2UL, PositionYalms = new(100f, 0f, 94f), PartySlot = 1 };
        var add = new EncounterActor { EntityId = 200UL, DataId = 0x249Au, PositionYalms = new(113f, 0f, 100f), TargetId = mt.EntityId, IsHostile = true, IsTargetable = true };

        // 1. 15779 Pure Light emits half-width 30f (not 60f).
        m.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 15779u, EndSec = 84.7f, HasLocation = true, LocationXZ = new(113f, 87f), RotationRad = -0.7854f }, 74.5f);
        // 2. 15785 Raidwide, 15778 TankBuster, 15783 Interrupt hints.
        m.DispatchCastStarted(add, new ActorCastInfo { ActionId = 15785u, EndSec = 79.2f, HasLocation = true, LocationXZ = new(113f, 100f) }, 74.5f);
        m.DispatchCastStarted(boss, new ActorCastInfo { ActionId = 15778u, EndSec = 77.0f, TargetEntityId = mt.EntityId }, 74.5f);
        m.DispatchCastStarted(add, new ActorCastInfo { ActionId = 15783u, EndSec = 78.2f }, 74.5f);
        // 3. 17639 Tether 17 + Icon 172 stays alive past 6.89s (8.5s default) & emits TankBuster.
        m.DispatchTethered(self, new ActorTetherEvent { TetherId = 17u, TargetEntityId = boss.EntityId }, 74.5f);
        m.DispatchEventIcon(self, 172u, self.EntityId, 74.5f);
        // 4. 17640 Spread icon 28 stays alive past 6.0s (6.5s duration) before 17640u resolves.
        m.DispatchEventIcon(mt, 28u, mt.EntityId, 74.5f);

        // First check active hints at t=75.0s (before the 77..79s casts expire).
        var viewAt75 = new EncounterWorldView
        {
            Player = self,
            PlayerSlot = 0,
            Party = [self, mt],
            Actors = [boss, add, self, mt],
            HasPrimaryBoss = true,
            PrimaryBoss = boss,
            NowSec = 75.0f,
            Arena = m.CurrentBounds,
            RunState = m.RunState
        };
        m.Update(viewAt75);
        var sample75 = new Sink();
        m.Emit(viewAt75, sample75);
        Assert.Contains(sample75.CombatHints, h => h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 15785u);
        Assert.Contains(sample75.CombatHints, h => h.Kind == CombatHintKind.TankBuster && h.ActionOrStatusId == 15778u);
        Assert.Contains(sample75.CombatHints, h => h.Kind == CombatHintKind.Interrupt && h.ActionOrStatusId == 15783u);

        // Advance to t=80.7s (+6.2s): verify 15779 halfWidth=30f, 15782 active without cast, 17640 spread & 17639 tether still alive.
        var viewAt81 = viewAt75 with { NowSec = 80.7f };
        m.Update(viewAt81);
        var sample = new Sink();
        m.Emit(viewAt81, sample);

        var pureLight = Assert.Single(sample.Hazards, h => h.ActionId == 15779u);
        Assert.Equal(30f, pureLight.Param2, precision: 2);
        // 15782 active without CastStarted for non-MT.
        Assert.Single(sample.Hazards, h => h.ActionId == 15782u);
        // 17640 spread still alive at +6.2s (80.7 - 74.5 = 6.2 < 6.5).
        Assert.Single(sample.Hazards, h => h.ActionId == 17640u);
        // 17639 TankBuster hint still alive at +6.2s.
        Assert.Contains(sample.CombatHints, h => h.Kind == CombatHintKind.TankBuster && h.ActionOrStatusId == 17639u);

        // 5. Resolving 17640u with degenerate (0,0) clears the spread and creates zero (0,0) ghost voidzones.
        m.DispatchEventCast(boss, new ActorCastInfo { ActionId = 17640u, TargetEntityId = mt.EntityId, HasLocation = true, LocationXZ = Vector2.Zero }, 80.8f);
        var sampleAfterDrop = new Sink();
        m.Emit(viewAt81 with { NowSec = 80.9f }, sampleAfterDrop);
        Assert.DoesNotContain(sampleAfterDrop.Hazards, h => h.ActionId == 17640u);
        Assert.DoesNotContain(sampleAfterDrop.Hazards, h => h.OriginXZ == Vector2.Zero);
    }

    private static void Map(EncounterModule m, byte index, uint state) =>
        m.DispatchMapEffect(new MapEffectEvent { Index = index, State = state, ObservedAtSec = 1f });

    private static Sink Step(EncounterModule m, float time, float x = 100, float z = 100)
    {
        var player = new EncounterActor { EntityId = 1, PositionYalms = new(x, 0, z) };
        var view = new EncounterWorldView { Player = player, NowSec = time, Arena = m.CurrentBounds, RunState = m.RunState };
        m.Update(view);
        var sink = new Sink();
        m.Emit(view, sink);
        return sink;
    }

    private sealed class Duty : IDisposable
    {
        private readonly RoslynScriptCompileResult _result;
        private readonly IEncounterScript _script;

        public Duty(string key)
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
                root = root.Parent ?? throw new DirectoryNotFoundException();
        var dir = Path.Combine(root.FullName, "data", "packs", "_official", "duties", key, "scripts");
            var sources = Directory.GetFiles(dir, "*.cs").Order().Select(p => new ScriptSource(Path.GetFileName(p), p, File.ReadAllText(p))).ToArray();
            var mechanics = typeof(EncounterModule).Assembly;
            _result = new RoslynScriptCompiler().CompileOrLoadFromCache(sources, Path.Combine(root.FullName, "artifacts", "script-validate-cache"),
                new RoslynScriptCompileOptions
                {
                    CacheVersionSalt = "encounter-script-v1",
                    AssemblyNamePrefix = "EncScript_",
                    LoadContextPrefix = "EncScript",
                    SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
                    ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
                    ExtraSharedAssemblies = new Dictionary<string, Assembly> { [mechanics.GetName().Name!] = mechanics }.ToFrozenDictionary()
                });
            Assert.True(_result.Success);
            var type = _result.Assembly!.GetExportedTypes().Single(t => typeof(IEncounterScript).IsAssignableFrom(t) && !t.IsAbstract);
            _script = (IEncounterScript)Activator.CreateInstance(type)!;
        }

        public EncounterModule Stage(uint dataId = 0)
        {
            if (_script is EncounterModule direct)
                return direct;
            var boss = new EncounterActor { EntityId = 100, DataId = dataId, IsHostile = true };
            return Assert.IsAssignableFrom<EncounterModule>(((MultiBossEncounterScript)_script).SyncActiveBoss(new EncounterWorldView { Actors = [boss] }));
        }

        public void Dispose() => _result.LoadContext?.Unload();
    }

    private sealed class Sink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<PlatformIslandSpec> Islands { get; } = [];
        public List<CombatHintSpec> CombatHints { get; } = [];
        public bool Hit(uint action, float x, float z) =>
            Hazards.Any(h => h.ActionId == action && h.ToPrimitive().SignedDistance(new Vector2(x, z)) <= 0f);
        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitPlatformIsland(in PlatformIslandSpec spec) => Islands.Add(spec);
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
        public void SubmitCombatHint(in CombatHintSpec hint) => CombatHints.Add(hint);
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
