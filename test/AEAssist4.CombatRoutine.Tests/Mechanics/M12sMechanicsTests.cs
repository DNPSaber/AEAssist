using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// M12S 林德布鲁姆 P1+P2（Territory 1327 / CFC 1075）机制脚本行为回归测试：
/// 覆盖 P1 幕间 Rotting Flesh (4763) 吃扇形 46237 与 46252 标记、P1 Act1 与 P2 Rep2 玩家面向
/// SubmitForbiddenFacingArc（延迟 ActivateAtSec=expirySec 且向外引导）、P1 Act3 安全点无 subOffset 越界、
/// P1 Icon 657/Tether 366 归属与 46273/Icon 161->47545、P2 Mutating Cells (4769/4770/4771) 无双重翻转、
/// P2 Idyllic Dream 4765->46328 / Tether 368&369 / 48303 / 46324 单人塔、P2 双圆岛精确边界、
/// P2 Rep2 多段结算去重与 46300 去重。
/// </summary>
public sealed class M12sMechanicsTests
{
    private const uint TerritoryM12s = 1327u;
    private const uint OidBossP1 = 0x4AFBu;
    private const uint OidBossP2 = 0x4B02u;
    private const ulong BossP1Id = 91_000UL;
    private const ulong BossP2Id = 92_000UL;
    private const ulong BasePartyId = 30_000UL;

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<SlotAssignmentSpec> SlotAssignments { get; } = [];
        public List<ForbiddenFacingArc> ForbiddenFacingArcs { get; } = [];
        public List<PlatformIslandSpec> PlatformIslands { get; } = [];
        public HashSet<uint> OwnedActions { get; } = [];
        public HashSet<uint> OwnedHeadmarkers { get; } = [];
        public HashSet<uint> OwnedTethers { get; } = [];

        public void ClearFrame()
        {
            Hazards.Clear();
            Goals.Clear();
            SlotAssignments.Clear();
            ForbiddenFacingArcs.Clear();
            PlatformIslands.Clear();
        }

        public void RegisterOwnedActionId(uint actionId) => OwnedActions.Add(actionId);
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) => OwnedHeadmarkers.Add(headmarkerId);
        public void RegisterOwnedTetherId(uint tetherId) => OwnedTethers.Add(tetherId);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) { }
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec spec) => SlotAssignments.Add(spec);
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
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
        public void SubmitForbiddenFacingArc(in ForbiddenFacingArc arc) => ForbiddenFacingArcs.Add(arc);
        public void SubmitPlatformIsland(in PlatformIslandSpec spec) => PlatformIslands.Add(spec);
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

    private static EncounterScriptLoadResult LoadM12sScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_m12s_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "m12s", "scripts", "M12sEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"M12S script compile failed: {loaded.ErrorSummary}");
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

    private static EncounterModule ActivatePhase(MultiBossEncounterScript script, bool isP2)
    {
        var bossDataId = isP2 ? OidBossP2 : OidBossP1;
        var bossEntityId = isP2 ? BossP2Id : BossP1Id;
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, TerritoryM12s, 1UL),
            Player = new PlayerSnapshot(
                BasePartyId, JobId.Paladin, 100, new Vector3(100f, 0f, 105f),
                0f, 100_000u, 100_000u, 10_000u, 10_000u, true, false, null, null, false, true, bossEntityId)
            { Role = JobRole.Tank },
            Entities = new EntitySnapshot[]
            {
                new(
                    bossEntityId, bossDataId, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f),
                    4f, 0f, false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
                { IsBoss = true, ObjectKind = EntityObjectKind.BattleNpc }
            },
            Party = new PartyMemberSnapshot[]
            {
                new(0, BasePartyId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 105f) }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(9_980L, 10_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        var mod = script.SyncActiveBoss(in frame);
        Assert.NotNull(mod);
        return mod;
    }

    private static EncounterWorldView BuildWorld(
        float nowSec,
        bool isP2,
        int selfSlot = 0,
        Vector2[]? partyPositions = null,
        float selfFacingRad = 0f,
        EncounterActor[]? extraActors = null,
        EncounterStatus[]? statuses = null,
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
                FacingRad = i == selfSlot ? selfFacingRad : 0f,
                HitboxRadius = 0.5f,
                Role = roles[i],
                PartySlot = i,
                PartyPosition = positions[i],
                IsTargetable = true
            };
        }

        var boss = new EncounterActor
        {
            EntityId = isP2 ? BossP2Id : BossP1Id,
            DataId = isP2 ? OidBossP2 : OidBossP1,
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
            TerritoryId = TerritoryM12s,
            Arena = arena ?? (isP2
                ? ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f)
                : ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 15f)),
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            HasPrimaryBoss = true,
            PrimaryBoss = boss,
            Party = party,
            Actors = actors,
            Statuses = statuses ?? []
        };
    }

    [Fact]
    public void P1CurtainCall_RottingFleshSoaksRavenousReachAndTagsCellShedding46252()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p1 = ActivatePhase(script, isP2: false);
            var boss = new EncounterActor { EntityId = BossP1Id, DataId = OidBossP1, PositionYalms = new Vector3(100f, 0f, 88f) };

            // Slots 0..3 hold SID 4763 (Rotting Flesh); slots 4..7 do not.
            for (var s = 0; s < 4; s++)
            {
                var actor = new EncounterActor { EntityId = BasePartyId + (ulong)s, PartySlot = s };
                p1.DispatchStatusGain(in actor, new ActorStatusEvent { StatusId = 4763u, RemainingSec = 8f }, 250f);
            }

            p1.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 46237u,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 88f),
                RotationRad = 0f,
                EndSec = 256f
            }, 251f);

            var sink = new RecordingSink();

            // Local player in slot 0 (Rotting Flesh): must get SoakDisk inside 46237, NOT be targeted by 46237 hazard, and spreads tagged 46252!
            var worldRotting = BuildWorld(252f, isP2: false, selfSlot: 0);
            p1.Update(in worldRotting);
            p1.Emit(in worldRotting, sink);

            var reachHazard = Assert.Single(sink.Hazards, h => h.ActionId == 46237u);
            Assert.False(reachHazard.TargetPartyMask.Has(0), "Rotting Flesh player must NOT dodge 46237");
            Assert.True(reachHazard.TargetPartyMask.Has(4), "Non-rotting player MUST dodge 46237");
            Assert.Contains(sink.Goals, g => g.Kind == GoalHintKind.SoakDisk && g.TargetPartyMask.Has(0));

            var cellSheddingHazards = sink.Hazards.Where(h => h.ActionId == 46252u).ToArray();
            Assert.Equal(4, cellSheddingHazards.Length);
            Assert.DoesNotContain(sink.Hazards, h => h.ActionId == 4763u);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P1Act1DirectedGrotesquerie_EmitsOutwardForbiddenFacingArcWithExpiryActivation()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p1 = ActivatePhase(script, isP2: false);
            var selfActor = new EncounterActor { EntityId = BasePartyId, PartySlot = 0 };

            // SID 4976 expires at t=55.0s; SID 3558 = 0x40D (Right -> offset = -pi/2).
            p1.DispatchStatusGain(in selfActor, new ActorStatusEvent { StatusId = 3558u, ExtraParam = 0x40D, RemainingSec = 10f }, 50f);
            p1.DispatchStatusGain(in selfActor, new ActorStatusEvent { StatusId = 4976u, RemainingSec = 5f }, 50f);

            // Player stands South of center at (100, 110) facing North (pi, towards boss).
            var pos = new Vector2[8];
            pos[0] = new Vector2(100f, 110f);
            for (var i = 1; i < 8; i++) pos[i] = new Vector2(100f, 95f);

            var world = BuildWorld(51f, isP2: false, selfSlot: 0, partyPositions: pos, selfFacingRad: MathF.PI);
            p1.Update(in world);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            p1.Emit(in world, sink);

            var arc = Assert.Single(sink.ForbiddenFacingArcs.ToArray());
            // NEVER ActivateAtSec == nowSec; must be expirySec (55.0f)!
            Assert.Equal(55.0f, arc.ActivateAtSec, precision: 2);
            Assert.Equal(55.25f, arc.ExpireAtSec, precision: 2);
            Assert.False(sink.SuppressTargetFacingActions, "Must not suppress target-facing actions 4s before expiry");

            // In pre-lock window (t=54.9s), SyncRealtimeGuard must turn player so cone (facing - pi/2) points outward (~South, 0 rad).
            var budget = LatencyBudgetModel.Default;
            var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                currentFacingRad: MathF.PI,
                nowSec: 54.9f,
                in budget,
                sink.ForbiddenFacingArcs,
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                out var safeFacing);
            Assert.True(locked);
            var coneDir = MechanicsMath.WrapAngleRad(safeFacing - (MathF.PI * 0.5f));
            Assert.True(MathF.Abs(coneDir) <= (35f * MathF.PI / 180f), $"Expected cone aimed outward near South (0 rad), got {coneDir:F2}");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P2Rep2HemorrhagicProjection_EmitsOutwardForbiddenFacingArcWithExpiryActivation()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p2 = ActivatePhase(script, isP2: true);
            var boss = new EncounterActor { EntityId = BossP2Id, DataId = OidBossP2, PositionYalms = new Vector3(100f, 0f, 100f) };
            var wurm = new EncounterActor { EntityId = 65_001UL, DataId = 0x4B04u, PositionYalms = new Vector3(100f, 0f, 100f) };

            p2.DispatchActorPlayActionTimeline(in wurm, (ushort)0x1E46u, 100f);
            p2.DispatchTethered(in wurm, new ActorTetherEvent { TetherId = 367u, TargetEntityId = BasePartyId }, 101f);
            p2.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46307u, EndSec = 108f }, 102f);
            p2.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46311u, TargetEntityId = BasePartyId + 1UL }, 110f);

            // Local player stands East of center at (114, 100) facing West (-pi/2, toward boss).
            var pos = new Vector2[8];
            pos[0] = new Vector2(114f, 100f);
            for (var i = 1; i < 8; i++) pos[i] = new Vector2(100f, 100f);

            var world = BuildWorld(112f, isP2: true, selfSlot: 0, partyPositions: pos, selfFacingRad: -MathF.PI * 0.5f);
            p2.Update(in world);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            p2.Emit(in world, sink);

            var arc = Assert.Single(sink.ForbiddenFacingArcs.ToArray());
            Assert.Equal(117.3f, arc.ActivateAtSec, precision: 2);
            Assert.Equal(117.55f, arc.ExpireAtSec, precision: 2);
            Assert.False(sink.SuppressTargetFacingActions);

            var budget = LatencyBudgetModel.Default;
            var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
                currentFacingRad: -MathF.PI * 0.5f,
                nowSec: 117.2f,
                in budget,
                sink.ForbiddenFacingArcs,
                ReadOnlySpan<ForbiddenFacingArc>.Empty,
                out var safeFacing);
            Assert.True(locked);
            var errFromEast = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacing - (MathF.PI * 0.5f)));
            Assert.True(errFromEast <= (30f * MathF.PI / 180f), $"Expected Rep2 cone aimed East (+pi/2), got {safeFacing:F2}");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P1Act3SafeSpot_StaysInsideSafeTileAndExceeds9yMitoticPhaseSeparation()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p1 = ActivatePhase(script, isP2: false);
            var boss = new EncounterActor { EntityId = BossP1Id, DataId = OidBossP1 };

            p1.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46241u, EndSec = 205f }, 200f);
            var mt = new EncounterActor { EntityId = BasePartyId, PartySlot = 0 };
            var d1 = new EncounterActor { EntityId = BasePartyId + 4UL, PartySlot = 4 };
            p1.DispatchStatusGain(in mt, new ActorStatusEvent { StatusId = 3558u, ExtraParam = 1080, RemainingSec = 12f }, 201f);
            p1.DispatchStatusGain(in d1, new ActorStatusEvent { StatusId = 3558u, ExtraParam = 1080, RemainingSec = 12f }, 201f);

            var sinkMt = new RecordingSink();
            var wMt = BuildWorld(202f, isP2: false, selfSlot: 0);
            p1.Update(in wMt);
            p1.Emit(in wMt, sinkMt);
            var mtGoal = Assert.Single(sinkMt.Goals, g => g.Kind == GoalHintKind.PointAnchor);

            var sinkD1 = new RecordingSink();
            var wD1 = BuildWorld(202f, isP2: false, selfSlot: 4);
            p1.Update(in wD1);
            p1.Emit(in wD1, sinkD1);
            var d1Goal = Assert.Single(sinkD1.Goals, g => g.Kind == GoalHintKind.PointAnchor);

            // Tile [95..105, 85..95]: MT must be strictly inside (96, 86), NEVER pushed to X < 95!
            Assert.Equal(new Vector2(96f, 86f), mtGoal.TargetXZ);
            Assert.Equal(new Vector2(104f, 94f), d1Goal.TargetXZ);
            Assert.True(Vector2.Distance(mtGoal.TargetXZ, d1Goal.TargetXZ) > 11.0f, "Support and DPS must stay > 9y apart for MitoticPhase");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P1OwnedIds_Icon657_Tether366_Act2Circle46273_AndIcon161Uses47545()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p1 = ActivatePhase(script, isP2: false);
            var sink = new RecordingSink();
            var initWorld = BuildWorld(0f, isP2: false, selfSlot: 0);
            p1.Emit(in initWorld, sink);

            Assert.Contains(657u, sink.OwnedHeadmarkers);
            Assert.Contains(366u, sink.OwnedTethers);
            Assert.Contains(46252u, sink.OwnedActions);
            Assert.Contains(46273u, sink.OwnedActions);
            Assert.Contains(46398u, sink.OwnedActions);

            var boss = new EncounterActor { EntityId = BossP1Id, DataId = OidBossP1, PositionYalms = new Vector3(100f, 0f, 100f) };
            p1.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46273u, EndSec = 144.9f }, 141.9f);
            var h1 = new EncounterActor { EntityId = BasePartyId + 2UL, PartySlot = 2 };
            p1.DispatchEventIcon(in h1, 161u, BasePartyId + 2UL, 142f);
            var h2 = new EncounterActor { EntityId = BasePartyId + 3UL, PartySlot = 3 };
            p1.DispatchEventIcon(in h2, 161u, BasePartyId + 3UL, 142f);

            var world = BuildWorld(142.5f, isP2: false, selfSlot: 0);
            p1.Update(in world);
            sink.ClearFrame();
            p1.Emit(in world, sink);

            var circle46273 = Assert.Single(sink.Hazards, h => h.ActionId == 46273u);
            Assert.Equal(9f, circle46273.Param1, precision: 2);
            Assert.True(circle46273.StartSec > world.NowSec, "46273 must use delayed snapshot StartSec");

            var stack161 = Assert.Single(sink.SlotAssignments, s => s.RuleId == 47545u);
            Assert.Equal(2, stack161.SlotCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P2MutatingCells_AfterSwap4770_ForbidsLiveAlpha4769AndStacksLiveBeta4771()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p2 = ActivatePhase(script, isP2: true);
            var boss = new EncounterActor { EntityId = BossP2Id, DataId = OidBossP2, PositionYalms = new Vector3(100f, 0f, 100f) };

            // Initial assignment: slots 0..3 = 4769 (alpha), slots 4..7 = 4771 (beta).
            for (var s = 0; s < 4; s++)
                p2.DispatchStatusGain(new EncounterActor { EntityId = BasePartyId + (ulong)s, PartySlot = s }, new ActorStatusEvent { StatusId = 4769u, RemainingSec = 20f }, 190f);
            for (var s = 4; s < 8; s++)
                p2.DispatchStatusGain(new EncounterActor { EntityId = BasePartyId + (ulong)s, PartySlot = s }, new ActorStatusEvent { StatusId = 4771u, RemainingSec = 20f }, 190f);

            // SID 4770 (Mutating Cells) triggers, and the game swaps 4769 <-> 4771 on players at t=204.2s!
            for (var s = 0; s < 8; s++)
                p2.DispatchStatusGain(new EncounterActor { EntityId = BasePartyId + (ulong)s, PartySlot = s }, new ActorStatusEvent { StatusId = 4770u, RemainingSec = 5f }, 199f);

            // Live statuses after game swap: slots 0..3 now have 4771 (beta -> MUST soak), slots 4..7 have 4769 (alpha -> MUST avoid).
            var liveStatuses = new EncounterStatus[8];
            for (var s = 0; s < 4; s++)
                liveStatuses[s] = new EncounterStatus { TargetEntityId = BasePartyId + (ulong)s, StatusId = 4771u, RemainingSec = 20f };
            for (var s = 4; s < 8; s++)
                liveStatuses[s] = new EncounterStatus { TargetEntityId = BasePartyId + (ulong)s, StatusId = 4769u, RemainingSec = 20f };

            p2.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46379u, EndSec = 223.1f }, 218.8f);

            // Place slot 1 (beta) closest to boss so slot 1 is the stack baiter.
            var pos = new Vector2[8];
            for (var i = 0; i < 8; i++) pos[i] = new Vector2(100f + (i + 3), 100f);
            pos[1] = new Vector2(101f, 100f);

            // Slot 0 (live 4771 beta) MUST receive StackOnAlly goal, NOT avoidance hazard!
            var sinkBeta = new RecordingSink();
            var wBeta = BuildWorld(220f, isP2: true, selfSlot: 0, partyPositions: pos, statuses: liveStatuses);
            p2.Update(in wBeta);
            p2.Emit(in wBeta, sinkBeta);
            Assert.Contains(sinkBeta.Goals, g => g.Kind == GoalHintKind.StackOnAlly);
            Assert.DoesNotContain(sinkBeta.Hazards, h => h.ActionId == 46381u);

            // Slot 4 (live 4769 alpha) MUST receive 46381 avoidance hazard, NOT StackOnAlly!
            var sinkAlpha = new RecordingSink();
            var wAlpha = BuildWorld(220f, isP2: true, selfSlot: 4, partyPositions: pos, statuses: liveStatuses);
            p2.Update(in wAlpha);
            p2.Emit(in wAlpha, sinkAlpha);
            Assert.Contains(sinkAlpha.Hazards, h => h.ActionId == 46381u);
            Assert.DoesNotContain(sinkAlpha.Goals, g => g.Kind == GoalHintKind.StackOnAlly);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P2IdyllicDream_TracksPortent4765_Tether368And369_SnakingKick48303_And1ManTowers46324()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p2 = ActivatePhase(script, isP2: true);
            var boss = new EncounterActor { EntityId = BossP2Id, DataId = OidBossP2, PositionYalms = new Vector3(100f, 0f, 100f) };
            var sink = new RecordingSink();

            p2.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46345u, EndSec = 259.2f }, 254.2f);

            // 1. Tether 368 (spread defamation) on slot 1 + Tether 369 (stack) on slot 2 at 326.7s -> advance tracking active at 355s!
            p2.DispatchTethered(in boss, new ActorTetherEvent { TetherId = 368u, TargetEntityId = BasePartyId + 1UL }, 326.7f);
            p2.DispatchTethered(in boss, new ActorTetherEvent { TetherId = 369u, TargetEntityId = BasePartyId + 2UL }, 326.7f);

            var worldTether = BuildWorld(355f, isP2: true, selfSlot: 0);
            p2.Update(in worldTether);
            sink.ClearFrame();
            p2.Emit(in worldTether, sink);

            Assert.Contains(sink.Hazards, h => h.ActionId == 46360u && h.Param1 == 20f);
            Assert.Contains(sink.Goals, g => g.Kind == GoalHintKind.StackOnAlly && g.TargetEntityId == BasePartyId + 2UL);

            // 2. SID 4765 (Lindwurm's Portent -> 46328 Glare) + 2 elemental meteors (46324 1-man towers) at 399.5s..401s.
            p2.DispatchStatusGain(new EncounterActor { EntityId = BasePartyId + 3UL, PartySlot = 3 }, new ActorStatusEvent { StatusId = 4765u, RemainingSec = 10f }, 399.2f);
            var m1 = new EncounterActor { EntityId = 71_001UL, DataId = 0x1EBF25u, PositionYalms = new Vector3(92f, 0f, 92f) };
            var m2 = new EncounterActor { EntityId = 71_002UL, DataId = 0x1EBF26u, PositionYalms = new Vector3(108f, 0f, 108f) };
            p2.DispatchActorEAnim(in m1, 0x0001, 0x0002, 399.5f);
            p2.DispatchActorEAnim(in m2, 0x0001, 0x0002, 399.5f);

            var worldPortent = BuildWorld(401f, isP2: true, selfSlot: 0);
            p2.Update(in worldPortent);
            sink.ClearFrame();
            p2.Emit(in worldPortent, sink);

            Assert.Contains(sink.Hazards, h => h.ActionId == 46328u && h.Param1 == 6f);
            var towerSlot = Assert.Single(sink.SlotAssignments, s => s.RuleId == 46324u);
            Assert.Equal(SlotAssignmentMode.PriorityQueue, towerSlot.Mode);
            Assert.True(towerSlot.IsSingleSoakerTowerSet);
            Assert.Equal(1, towerSlot.Slots[0].MinSoakers);
            Assert.Equal(1, towerSlot.Slots[0].MaxSoakers);

            // 3. Direct Snaking Kick (48303, R=10, 5s cast) at 426.3s..431.3s.
            p2.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 48303u, EndSec = 431.3f }, 426.3f);
            var worldKick = BuildWorld(428f, isP2: true, selfSlot: 0);
            p2.Update(in worldKick);
            sink.ClearFrame();
            p2.Emit(in worldKick, sink);

            Assert.Contains(sink.Hazards, h => h.ActionId == 48303u && h.Param1 == 10f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P2TwinIslandsBounds_ExcludesDeadCornersAndEmitsPlatformIslands()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p2 = ActivatePhase(script, isP2: true);

            p2.DispatchMapEffect(new MapEffectEvent { Index = 0x21, State = 0x00800040u, ObservedAtSec = 300f });
            var bounds = p2.CurrentBounds.ToArenaBounds();

            Assert.True(bounds.ContainsRawPoint(new Vector2(86f, 100f)));
            Assert.True(bounds.ContainsRawPoint(new Vector2(114f, 100f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(100f, 100f)), "Central chasm must be outside bounds");
            Assert.False(bounds.ContainsRawPoint(new Vector2(76f, 88f)), "Old rectangular corner (76,88) is 5.6y into deathwall and must be outside bounds");
            Assert.False(bounds.ContainsRawPoint(new Vector2(124f, 112f)), "Old rectangular corner (124,112) must be outside bounds");

            var world = BuildWorld(301f, isP2: true, selfSlot: 0, arena: p2.CurrentBounds);
            p2.Update(in world);
            var sink = new RecordingSink();
            p2.Emit(in world, sink);

            Assert.Equal(2, sink.PlatformIslands.Count);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void P2Rep2MultiHitClearing_AndWingedScourge46300Dedup()
    {
        using var loaded = LoadM12sScript(out var cacheDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var p2 = ActivatePhase(script, isP2: true);
            var boss = new EncounterActor { EntityId = BossP2Id, DataId = OidBossP2, PositionYalms = new Vector3(100f, 0f, 100f) };
            var sink = new RecordingSink();

            // 1. WingedScourge (46300) dedup: Dash prediction superseded when real 46300 cast starts.
            var clone = new EncounterActor { EntityId = 66_001UL, PositionYalms = new Vector3(100f, 0f, 85f) };
            p2.DispatchCastStarted(in clone, new ActorCastInfo { ActionId = 46298u, EndSec = 40f }, 38f);
            p2.DispatchEventCast(in clone, new ActorCastInfo { ActionId = 46297u, HasLocation = true, LocationXZ = new Vector2(100f, 85f) }, 41f);
            p2.DispatchCastStarted(in clone, new ActorCastInfo { ActionId = 46300u, HasLocation = true, LocationXZ = new Vector2(100f, 85f), RotationRad = 0f, EndSec = 48f }, 45f);

            var worldWing = BuildWorld(46f, isP2: true, selfSlot: 0);
            p2.Update(in worldWing);
            sink.ClearFrame();
            p2.Emit(in worldWing, sink);
            Assert.Single(sink.Hazards, h => h.ActionId == 46300u);

            // 2. Rep2 multi-hit clearing: 2x 46312 Heavy Slam must NOT clear on 1st EventCast!
            var w1 = new EncounterActor { EntityId = 67_001UL, DataId = 0x4B04u };
            var w2 = new EncounterActor { EntityId = 67_002UL, DataId = 0x4B04u };
            p2.DispatchActorPlayActionTimeline(in w1, (ushort)0x1E46u, 100f);
            p2.DispatchActorPlayActionTimeline(in w2, (ushort)0x1E46u, 100f);
            p2.DispatchTethered(in w1, new ActorTetherEvent { TetherId = 369u, TargetEntityId = BasePartyId + 2UL }, 101f);
            p2.DispatchTethered(in w2, new ActorTetherEvent { TetherId = 369u, TargetEntityId = BasePartyId + 3UL }, 101f);
            p2.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46307u, EndSec = 108f }, 102f);
            p2.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46311u }, 110f);

            var worldRep2 = BuildWorld(112f, isP2: true, selfSlot: 0);
            p2.Update(in worldRep2);
            p2.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46312u, TargetEntityId = BasePartyId + 2UL }, 115f);

            sink.ClearFrame();
            p2.Emit(in worldRep2, sink);
            // 2nd stack holder (slot 3) must STILL emit a stack goal after 1st 46312 resolves!
            Assert.Contains(sink.Goals, g => g.Kind == GoalHintKind.StackOnAlly && g.TargetEntityId == BasePartyId + 3UL);

            p2.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 46312u, TargetEntityId = BasePartyId + 3UL }, 115.2f);
            sink.ClearFrame();
            p2.Emit(in worldRep2, sink);
            Assert.DoesNotContain(sink.Goals, g => g.Kind == GoalHintKind.StackOnAlly);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
