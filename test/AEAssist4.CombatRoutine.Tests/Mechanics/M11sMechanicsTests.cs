using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M11S 暴君（Territory 1325 / CFC 1073）机制脚本行为回归测试：
/// 覆盖 6 武器 Assault Apex 扩容、剑/斧/镰刀后续机制与生命周期、Maelstrom 46120 门控、
/// Raw Steel 斧/镰刀独立清理、StretchTethers 27s 存活与 70y/场地钳制、Icon 244 8.3s 与彗星避让、
/// Icon 161 双重用途去重、Tether 356 归属、Triple Tyrannhilation LoS 窗口、12 线爆炸、
/// 双坦火墙、Avalanche Pick/Smash 分离、分岛塔击退站位及策略一致性。
/// </summary>
public sealed class M11sMechanicsTests
{
    private const uint TerritoryM11s = 1325u;
    private const uint OidBoss = 0x4AEBu;
    private const uint OidComet = 0x4AEDu;
    private const uint OidMaelstrom = 0x4AEFu;
    private const ulong BossId = 90_000UL;
    private const ulong BasePartyId = 20_000UL;

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<HazardSpec> FutureHazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<SlotAssignmentSpec> SlotAssignments { get; } = [];
        public List<CoupledBandSpec> CoupledBands { get; } = [];
        public List<LineOfSightShelterSpec> LoSShelters { get; } = [];
        public HashSet<uint> OwnedActions { get; } = [];
        public HashSet<uint> OwnedHeadmarkers { get; } = [];
        public HashSet<uint> OwnedTethers { get; } = [];

        public void ClearFrame()
        {
            Hazards.Clear();
            FutureHazards.Clear();
            Goals.Clear();
            SlotAssignments.Clear();
            CoupledBands.Clear();
            LoSShelters.Clear();
        }

        public void RegisterOwnedActionId(uint actionId) => OwnedActions.Add(actionId);
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) => OwnedHeadmarkers.Add(headmarkerId);
        public void RegisterOwnedTetherId(uint tetherId) => OwnedTethers.Add(tetherId);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) => FutureHazards.Add(hazard);
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec spec) => SlotAssignments.Add(spec);
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec spec) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
        public void SubmitCoupledBand(in CoupledBandSpec spec) => CoupledBands.Add(spec);
        public void SubmitLineOfSightShelter(in LineOfSightShelterSpec spec) => LoSShelters.Add(spec);
    }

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

    private static EncounterScriptLoadResult LoadM11sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m11s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m11s", "scripts", "M11sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M11S script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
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
            // Ignore transient cleanup failure.
        }
    }

    private static EncounterWorldView BuildWorld(
        float nowSec,
        int selfSlot = 0,
        Vector2[]? partyPositions = null,
        EncounterActor[]? extraActors = null,
        ArenaBoundsSpec? arena = null)
    {
        var roles = new[]
        {
            JobRole.Tank, JobRole.Tank, JobRole.Healer, JobRole.Healer,
            JobRole.MeleeDps, JobRole.MeleeDps, JobRole.RangedDps, JobRole.MagicDps
        };
        var positions = new[]
        {
            PartyPosition.MT, PartyPosition.ST, PartyPosition.H1, PartyPosition.H2,
            PartyPosition.D1, PartyPosition.D2, PartyPosition.D3, PartyPosition.D4
        };
        var defaultXZ = new[]
        {
            new Vector2(100f, 92f), new Vector2(100f, 108f), new Vector2(92f, 100f), new Vector2(108f, 100f),
            new Vector2(94f, 106f), new Vector2(106f, 106f), new Vector2(94f, 94f), new Vector2(106f, 94f)
        };

        var party = new EncounterActor[8];
        for (var i = 0; i < 8; i++)
        {
            var xz = partyPositions is not null && i < partyPositions.Length ? partyPositions[i] : defaultXZ[i];
            party[i] = new EncounterActor
            {
                EntityId = BasePartyId + (ulong)i,
                Category = CombatEntityCategory.PartyMember,
                PositionYalms = new Vector3(xz.X, 0f, xz.Y),
                HitboxRadius = 0.5f,
                Role = roles[i],
                PartySlot = i,
                PartyPosition = positions[i],
                IsTargetable = true
            };
        }

        var boss = new EncounterActor
        {
            EntityId = BossId,
            DataId = OidBoss,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = new Vector3(100f, 0f, 100f),
            HitboxRadius = 4f,
            IsHostile = true,
            IsTargetable = true
        };

        var extraLen = extraActors?.Length ?? 0;
        var actors = new EncounterActor[1 + 8 + extraLen];
        actors[0] = boss;
        for (var i = 0; i < 8; i++)
            actors[1 + i] = party[i];
        for (var i = 0; i < extraLen; i++)
            actors[9 + i] = extraActors![i];

        return new EncounterWorldView
        {
            NowSec = nowSec,
            TerritoryId = TerritoryM11s,
            Arena = arena ?? ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f),
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            HasPrimaryBoss = true,
            PrimaryBoss = boss,
            Party = party,
            Actors = actors,
            Statuses = ReadOnlySpan<EncounterStatus>.Empty
        };
    }

    private static EncounterActor BossActor(Vector2? pos = null)
    {
        var p = pos ?? new Vector2(100f, 100f);
        return new EncounterActor
        {
            EntityId = BossId,
            DataId = OidBoss,
            Category = CombatEntityCategory.Hostile,
            PositionYalms = new Vector3(p.X, 0f, p.Y),
            IsHostile = true,
            IsTargetable = true
        };
    }

    [Fact]
    public void AssaultApex_SixWeaponSequence_EmitsHazardsForWeapons4To6WithoutDropping()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = BossActor();

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 47085u, EndSec = 10f }, 5f);

            ushort[] timelines = [0x11D1, 0x11D2, 0x11D3, 0x11D1, 0x11D2, 0x11D3];
            uint[] castAids = [46106u, 46104u, 46105u, 46106u, 46104u, 46105u];
            for (var i = 0; i < 6; i++)
            {
                var weapon = new EncounterActor
                {
                    EntityId = 50_000UL + (ulong)i,
                    PositionYalms = new Vector3(95f + i * 2f, 0f, 95f),
                    FacingRad = 0f
                };
                module.DispatchActorPlayActionTimeline(in weapon, timelines[i], 10.5f + i * 0.2f);
            }

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 47086u, EndSec = 15f }, 12f);

            var sink = new RecordingSink();
            for (var i = 0; i < 6; i++)
            {
                var t = 16f + i * 4f;
                var weapon = new EncounterActor
                {
                    EntityId = 50_000UL + (ulong)i,
                    PositionYalms = new Vector3(95f + i * 2f, 0f, 95f),
                    FacingRad = 0f
                };
                module.DispatchCastStarted(in weapon, new ActorCastInfo
                {
                    ActionId = castAids[i],
                    HasLocation = true,
                    LocationXZ = weapon.PosXZ,
                    RotationRad = 0f,
                    EndSec = t + 2f
                }, t);

                var world = BuildWorld(t + 1.0f);
                module.Update(in world);
                sink.ClearFrame();
                module.Emit(in world, sink);

                Assert.Contains(sink.Hazards, h => h.ActionId == castAids[i]);
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void AssaultEvolved_SharpTasteIsLpLineStackAndHeavyWeightIs8ManStack()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = BossActor();
            var sink = new RecordingSink();

            // 1. Sword: 46405 SwordDash -> 46109 Sharp Taste is 2x 4-man LP line stacks on healers.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46405u, HasLocation = true, LocationXZ = new Vector2(100f, 100f) }, 20f);
            // CastFinished(46106) at t=21.5s MUST NOT clear _swordActive before 46109 resolves!
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 46106u }, 21.5f);

            var worldD1 = BuildWorld(21.7f, selfSlot: 4); // D1 (G1)
            module.Update(in worldD1);
            sink.ClearFrame();
            module.Emit(in worldD1, sink);

            var swordSlot = Assert.Single(sink.SlotAssignments, s => s.RuleId == 46109u);
            Assert.Equal(2, swordSlot.SlotCount);
            // D1 (G1) must avoid ONLY opposite-LP healer (H2, slot 3), NOT own-LP healer (H1, slot 2)!
            var swordHazards = sink.Hazards.Where(h => h.ActionId == 46109u).ToArray();
            var h2Avoid = Assert.Single(swordHazards);
            Assert.Equal(BasePartyId + 3UL, h2Avoid.OwnerEntityId);

            // 1st EventCast(46109) keeps active; 2nd EventCast(46109) clears.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46109u }, 21.85f);
            sink.ClearFrame();
            module.Emit(in worldD1, sink);
            Assert.Contains(sink.SlotAssignments, s => s.RuleId == 46109u);

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46109u }, 21.95f);
            sink.ClearFrame();
            module.Emit(in worldD1, sink);
            Assert.DoesNotContain(sink.SlotAssignments, s => s.RuleId == 46109u);

            // 2. Axe: 46403 AxeDash -> 46107 Heavy Weight is a SINGLE 8-man stack (no opposite healer avoid circle).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46403u, HasLocation = true, LocationXZ = new Vector2(100f, 100f) }, 30f);
            var worldAxe = BuildWorld(31.0f, selfSlot: 4);
            module.Update(in worldAxe);
            sink.ClearFrame();
            module.Emit(in worldAxe, sink);

            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46107u);
            Assert.DoesNotContain(sink.SlotAssignments, s => s.RuleId == 46107u);
            Assert.Contains(sink.Goals, g => g.Kind == GoalHintKind.StackOnAlly);

            // Clears on 1x EventCast(46107).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46107u }, 31.8f);
            sink.ClearFrame();
            module.Emit(in worldAxe, sink);
            Assert.DoesNotContain(sink.Goals, g => g.Kind == GoalHintKind.StackOnAlly);

            // 3. Scythe: CastFinished(46105) must NOT clear 46108; clears only on 8x EventCast(46108).
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46404u, HasLocation = true, LocationXZ = new Vector2(100f, 100f) }, 40f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 46105u }, 41.5f);
            var worldScythe = BuildWorld(41.7f, selfSlot: 0);
            module.Update(in worldScythe);
            sink.ClearFrame();
            module.Emit(in worldScythe, sink);
            Assert.Equal(7, sink.Hazards.Count(h => h.ActionId == 46108u));

            for (var k = 0; k < 8; k++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46108u }, 41.85f);
            sink.ClearFrame();
            module.Emit(in worldScythe, sink);
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46108u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Maelstrom_GatesPowerfulGustConesOnImmortalReign46120()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = BossActor();
            var maelstroms = new EncounterActor[]
            {
                new() { EntityId = 60_001UL, DataId = OidMaelstrom, PositionYalms = new Vector3(100f, 0f, 88f) },
                new() { EntityId = 60_002UL, DataId = OidMaelstrom, PositionYalms = new Vector3(112f, 0f, 100f) },
                new() { EntityId = 60_003UL, DataId = OidMaelstrom, PositionYalms = new Vector3(100f, 0f, 112f) },
                new() { EntityId = 60_004UL, DataId = OidMaelstrom, PositionYalms = new Vector3(88f, 0f, 100f) }
            };

            // Before 46120 (Immortal Reign): ONLY 4y static voidzones emit; ZERO 46119 cones or bait goals.
            var worldBefore = BuildWorld(195f, selfSlot: 0, extraActors: maelstroms);
            module.Update(in worldBefore);
            var sink = new RecordingSink();
            module.Emit(in worldBefore, sink);

            Assert.Equal(4, sink.Hazards.Count(h => h.ActionId == 46117u));
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46119u);
            Assert.Empty(sink.Goals);

            // On CastStarted(46120): cones + bait goal arm with delayed StartSec.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46120u, EndSec = 229.6f }, 226.6f);
            var worldAfter = BuildWorld(227.0f, selfSlot: 0, extraActors: maelstroms);
            module.Update(in worldAfter);
            sink.ClearFrame();
            module.Emit(in worldAfter, sink);

            var gustCones = sink.Hazards.Where(h => h.ActionId == 46119u).ToArray();
            Assert.NotEmpty(gustCones);
            var afterNow = worldAfter.NowSec;
            Assert.All(gustCones, c => Assert.True(c.StartSec > afterNow, "46119 cones must use delayed snapshot StartSec"));
            Assert.Contains(sink.Goals, g => g.Kind == GoalHintKind.PointAnchor);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void RawSteelTrophy_AxeTankStackDoesNotCancelImpactSpreadsAndScytheRequiresBoth()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = BossActor();
            var sink = new RecordingSink();

            // Axe mode: 46091 resolves at t=24.9s, 6x 46092 resolves at t=26.1s.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46114u, EndSec = 18.6f }, 16.9f);
            var world1 = BuildWorld(24.9f, selfSlot: 4); // D1
            module.Update(in world1);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46091u }, 24.9f);

            var world2 = BuildWorld(25.5f, selfSlot: 4);
            module.Update(in world2);
            sink.ClearFrame();
            module.Emit(in world2, sink);

            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46091u);
            Assert.Equal(5, sink.Hazards.Count(h => h.ActionId == 46092u));

            for (var i = 0; i < 6; i++)
                module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46092u }, 26.1f);
            sink.ClearFrame();
            module.Emit(in world2, sink);
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46092u);

            // Scythe mode: 1x HeavyHitter (46096) alone must NOT wipe 2x tank cones (46095).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46115u, EndSec = 52.0f }, 50.3f);
            var worldScythe = BuildWorld(58.0f, selfSlot: 4);
            module.Update(in worldScythe);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46096u }, 58.1f);

            sink.ClearFrame();
            module.Emit(in worldScythe, sink);
            Assert.Equal(2, sink.Hazards.Count(h => h.ActionId == 46095u));

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46095u }, 58.3f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46095u }, 58.3f);
            sink.ClearFrame();
            module.Emit(in worldScythe, sink);
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46095u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void StretchTethers_Survive27sInSplitArenaUse70yLengthAndClampInStampede()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new RecordingSink();

            // Enter SplitArena (0x02)
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x02u, ObservedAtSec = 370f });

            var src = new EncounterActor { EntityId = 70_001UL, PositionYalms = new Vector3(124f, 0f, 82f) };
            module.DispatchTethered(in src, new ActorTetherEvent { TetherId = 57u, TargetEntityId = BasePartyId + 1UL }, 380f);

            // At t=400s (+20s, past old 14s prune!), tether MUST still be active with 70y rect length!
            var worldSplit = BuildWorld(400f, selfSlot: 0, extraActors: [src],
                arena: ArenaBoundsSpec.CustomDiff(new Vector2(100f, 100f), 25f, 20f, new Vector2(100f, 100f), 5f, 20f));
            module.Update(in worldSplit);
            sink.ClearFrame();
            module.Emit(in worldSplit, sink);

            var rect = Assert.Single(sink.Hazards, h => h.ActionId == 46147u);
            Assert.Equal(70f, rect.Param1, precision: 2);
            Assert.True(rect.EndSec >= 406.5f);

            // Return to 20x20 initial arena (Ecliptic Stampede): MinDistanceYalms must be clamped to reachable distance (< 30f from center).
            module.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x01u, ObservedAtSec = 520f });
            var centerSrc = new EncounterActor { EntityId = 70_002UL, PositionYalms = new Vector3(100f, 0f, 100f) };
            module.DispatchTethered(in centerSrc, new ActorTetherEvent { TetherId = 57u, TargetEntityId = BasePartyId }, 525f);

            var worldStampede = BuildWorld(526f, selfSlot: 0, extraActors: [centerSrc]);
            module.Update(in worldStampede);
            sink.ClearFrame();
            module.Emit(in worldStampede, sink);

            var band = Assert.Single(sink.CoupledBands);
            Assert.InRange(band.MinDistanceYalms, 15f, 29f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void CosmicKissIcon244_Lasts8Point3sAndAvoidsLiveComets_AndIcon161DedupesDuringDance()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = BossActor();
            var selfActor = new EncounterActor { EntityId = BasePartyId, PartySlot = 0 };
            var comet = new EncounterActor { EntityId = 80_001UL, DataId = OidComet, PositionYalms = new Vector3(95f, 0f, 95f) };
            var sink = new RecordingSink();

            // Icon 244 at t=295.6s -> at t=303.0s (+7.4s, past old 5.5s prune!), carrier still gets 5y comet avoidance!
            module.DispatchEventIcon(in selfActor, 244u, BasePartyId, 295.6f);
            var worldComet = BuildWorld(303.0f, selfSlot: 0, extraActors: [comet]);
            module.Update(in worldComet);
            sink.ClearFrame();
            module.Emit(in worldComet, sink);

            var cometAvoid = Assert.Single(sink.Hazards, h => h.ActionId == 46133u && h.OwnerEntityId == comet.EntityId);
            Assert.Equal(5f, cometAvoid.Param1, precision: 2);

            // Dance of Domination (47035): Icon 161 + CastStarted(46116) must NOT emit duplicate 46101 + 46116 stacks.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 47035u, EndSec = 145f }, 140f);
            module.DispatchEventIcon(in selfActor, 161u, BasePartyId + 2UL, 147.2f);
            module.DispatchEventIcon(in selfActor, 161u, BasePartyId + 3UL, 147.2f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46116u, TargetEntityId = BasePartyId + 2UL, EndSec = 152.2f }, 147.3f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46116u, TargetEntityId = BasePartyId + 3UL, EndSec = 152.2f }, 147.3f);

            var worldDance = BuildWorld(148.0f, selfSlot: 0);
            module.Update(in worldDance);
            sink.ClearFrame();
            module.Emit(in worldDance, sink);

            Assert.DoesNotContain(sink.SlotAssignments, s => s.RuleId == 46101u);
            Assert.Single(sink.SlotAssignments, s => s.RuleId == 46116u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void OwnedIdsIncludeTether356_AndTripleTyrannhilationLoSShelterTimingMatchesShockwaves()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var sink = new RecordingSink();
            var initWorld = BuildWorld(0f);
            module.Emit(in initWorld, sink);

            Assert.Contains(356u, sink.OwnedTethers);
            Assert.Contains(46120u, sink.OwnedActions);
            Assert.Contains(46137u, sink.OwnedActions);
            Assert.Contains(46143u, sink.OwnedActions);

            var boss = BossActor();
            var comet = new EncounterActor { EntityId = 80_002UL, DataId = OidComet, PositionYalms = new Vector3(95f, 0f, 100f), HitboxRadius = 2.16f };
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46140u, EndSec = 345.2f }, 337.2f);

            var world1 = BuildWorld(345.0f, selfSlot: 0, extraActors: [comet]);
            module.Update(in world1);
            sink.ClearFrame();
            module.Emit(in world1, sink);

            var los1 = Assert.Single(sink.LoSShelters);
            Assert.Equal(346.4f, los1.EndSec, precision: 2);
            Assert.Equal(345.9f, los1.StartSec, precision: 2);

            // After Shockwave #1 at 346.4s, next wave targets 348.0s (+1.6f), NOT +4f.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46141u }, 346.4f);
            var world2 = BuildWorld(346.5f, selfSlot: 0, extraActors: [comet]);
            module.Update(in world2);
            sink.ClearFrame();
            module.Emit(in world2, sink);

            var los2 = Assert.Single(sink.LoSShelters);
            Assert.Equal(348.0f, los2.EndSec, precision: 2);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Dance12Lines_GreatWallDualTank_AvalancheSmashOnly_AndFinalTowersExcludeAtomic()
    {
        using var loaded = LoadM11sScript(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = BossActor();
            var sink = new RecordingSink();

            // 1. 12 Dance of Domination lines (6x46112 + 6x47036, 0.5s apart) all active (not capped at 8).
            for (var i = 0; i < 6; i++)
            {
                var c1 = new EncounterActor { EntityId = 81_000UL + (ulong)i, PositionYalms = new Vector3(85f + i * 5f, 0f, 80f) };
                var c2 = new EncounterActor { EntityId = 82_000UL + (ulong)i, PositionYalms = new Vector3(85f + i * 5f, 0f, 120f) };
                module.DispatchCastStarted(in c2, new ActorCastInfo { ActionId = 47036u, EndSec = 152.9f }, 147.4f);
                module.DispatchCastStarted(in c1, new ActorCastInfo { ActionId = 46112u, EndSec = 152.4f }, 147.4f);
            }
            var worldLines = BuildWorld(150.0f);
            module.Update(in worldLines);
            sink.ClearFrame();
            module.Emit(in worldLines, sink);
            Assert.Equal(12, sink.Hazards.Count(h => h.ActionId is 46112u or 47036u));

            // 2. Great Wall of Fire (46123): tracks BOTH tanks past CastFinished(46123) until 2x 46124.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46123u, EndSec = 254.6f, TargetEntityId = BasePartyId }, 249.6f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 46123u }, 254.6f);
            var worldWall = BuildWorld(254.9f, selfSlot: 4); // D1
            module.Update(in worldWall);
            sink.ClearFrame();
            module.Emit(in worldWall, sink);
            Assert.Equal(2, sink.Hazards.Count(h => h.ActionId == 46124u));

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46124u, TargetEntityId = BasePartyId }, 255.1f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46124u, TargetEntityId = BasePartyId + 1UL }, 255.1f);
            sink.ClearFrame();
            module.Emit(in worldWall, sink);
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46124u);

            // 3. Arcadion Avalanche: Pick (46154) emits ZERO 40x40 hazard; Smash (46155) emits 40x40 hazard.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46154u, EndSec = 460f }, 450f);
            var worldPick = BuildWorld(451f);
            module.Update(in worldPick);
            sink.ClearFrame();
            module.Emit(in worldPick, sink);
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 46154u);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46155u, EndSec = 460f }, 456f);
            var worldSmash = BuildWorld(457f);
            module.Update(in worldSmash);
            sink.ClearFrame();
            module.Emit(in worldSmash, sink);
            Assert.Contains(sink.Hazards, h => h.ActionId == 46155u);

            // 4. FinalTowers excludes active Icon 30 (Atomic Impact) carrier from Weighty Impact (46167).
            var atomicActor = new EncounterActor { EntityId = BasePartyId + 4UL, PartySlot = 4 };
            module.DispatchEventIcon(in atomicActor, 30u, BasePartyId + 4UL, 545.4f);
            var t1 = new EncounterActor { EntityId = 83_001UL, PositionYalms = new Vector3(92f, 0f, 100f) };
            var t2 = new EncounterActor { EntityId = 83_002UL, PositionYalms = new Vector3(108f, 0f, 100f) };
            module.DispatchCastStarted(in t1, new ActorCastInfo { ActionId = 46167u, EndSec = 553f }, 548f);
            module.DispatchCastStarted(in t2, new ActorCastInfo { ActionId = 46167u, EndSec = 553f }, 548f);

            var worldAtomicCarrier = BuildWorld(549f, selfSlot: 4); // D1 holds Icon 30
            module.Update(in worldAtomicCarrier);
            sink.ClearFrame();
            module.Emit(in worldAtomicCarrier, sink);

            Assert.Equal(2, sink.Hazards.Count(h => h.ActionId == 46167u));
            Assert.DoesNotContain(sink.SlotAssignments, s => s.RuleId == 46167u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void StrategiesJson_AllProfilesHaveSafeFlatlinerMarginAndGame8SplitMatchesTowers()
    {
        var path = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m11s", "strategies.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var strategies = doc.RootElement.GetProperty("strategies");

        var checkedGame8 = false;
        foreach (var strat in strategies.EnumerateArray())
        {
            var id = strat.GetProperty("strategyId").GetString();
            JsonElement? flatliner = null;
            JsonElement? towers = null;
            foreach (var cue in strat.GetProperty("choreography").EnumerateArray())
            {
                var cueId = cue.GetProperty("id").GetString();
                if (cueId == "m11s_p3_flatliner_split") flatliner = cue;
                else if (cueId == "m11s_p3_majestic_meteor_towers") towers = cue;
            }

            Assert.NotNull(flatliner);
            foreach (var a in flatliner.Value.GetProperty("assignments").EnumerateArray())
            {
                var x = a.GetProperty("anchor").GetProperty("x").GetDouble();
                Assert.True(Math.Abs(x) <= 7.5, $"Strategy {id} flatliner_split x={x} lacks 15y KB safety margin");
            }

            if (id == "game8")
            {
                checkedGame8 = true;
                Assert.NotNull(towers);
                // game8 puts Group2 West (x < 0) and Group1 East (x > 0), so ST/D4 & H2/D2 must be at x=85, MT/D3 & H1/D1 at x=115.
                foreach (var a in towers.Value.GetProperty("assignments").EnumerateArray())
                {
                    var x = a.GetProperty("anchor").GetProperty("x").GetDouble();
                    var roleList = a.GetProperty("roles").EnumerateArray().Select(r => r.GetString()).ToArray();
                    if (roleList.Contains("ST") || roleList.Contains("H2"))
                        Assert.True(x < 100.0, "game8 G2 tower anchor must be on West platform (x < 100)");
                    if (roleList.Contains("MT") || roleList.Contains("H1"))
                        Assert.True(x > 100.0, "game8 G1 tower anchor must be on East platform (x > 100)");
                }
            }
        }
        Assert.True(checkedGame8);
    }
}
