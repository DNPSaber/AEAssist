using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 跨副本 AutoHazardSensor 连线/MapEffect 快照时机、多队友头标并发 SRD 晋升与脚本修复回归测试：
/// 覆盖敌对预告连线过滤、小队连线与 MapEffect 快照窗口、非脚本多队友分散头标晋升，
/// 以及 D02 直线分摊、M4S 2.3s 续期、D09 头标认领与 M8S 连线认领。
/// </summary>
public sealed class CrossDutySensorAndScriptRegressionTests
{
    private const ulong LocalPlayerId = 1000UL;
    private const ulong Ally1Id = 2001UL;
    private const ulong Ally2Id = 2002UL;
    private const ulong BossId = 9001UL;
    private const ulong CloneId = 9002UL;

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

    private static IMemApiData CreateEmptyActionGeometryData() =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 })
            {
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static EncounterScriptLoadResult CompileDutyScript(string relativePath, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_cross_duty_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var fullPath = Path.Combine(FindRepoRoot(), relativePath);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([fullPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Script compile failed ({relativePath}): {loaded.ErrorSummary}");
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
            // Ignore transient cleanup failures.
        }
    }

    private static PlayerSnapshot MakePlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.BlackMage, 100, pos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.MagicDps
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector3 pos) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 4f, 0f, false, false, null, null,
            true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, Ally1Id)
        {
            IsBoss = true,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static EntitySnapshot MakeAllyEntity(ulong id, Vector3 pos, JobRole role) =>
        new(id, 0u, CombatEntityCategory.PartyMember, pos, 0.5f, 0f, false, false, null, null,
            true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null)
        {
            Role = role,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    [Fact]
    public void AutoHazardSensorSkipsEnemyTelegraphTethersAndUsesSnapshotStartSecOnPartyTetherAndMapEffect()
    {
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var playerPos = new Vector3(0f, 0f, 0f);
        var allyPos = new Vector3(8f, 0f, 0f);
        var bossPos = new Vector3(0f, 0f, -10f);
        var clonePos = new Vector3(12f, 0f, -10f);

        var entities = new[]
        {
            MakeBoss(BossId, 0x1000u, bossPos),
            MakeBoss(CloneId, 0x1001u, clonePos),
            MakeAllyEntity(Ally1Id, allyPos, JobRole.Healer)
        };
        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(2, Ally1Id, allyPos, JobId.WhiteMage, JobRole.Healer)
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(20_000L, 9999u, 1UL),
            Player = MakePlayer(playerPos),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    // Enemy-to-enemy telegraph tether -> must NOT materialize.
                    new(CombatEventKind.Tether, BossId, 86u, 20_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: CloneId),
                    // Boss-to-ally tether -> materializes with snapshot StartSec (20 + 5.65 = 25.65s).
                    new(CombatEventKind.Tether, BossId, 87u, 20_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: Ally1Id),
                    // Positioned MapEffect -> materializes with snapshot StartSec (20 + 4.15 = 24.15s).
                    new(CombatEventKind.MapEffect, BossId, 0x00020001u, 20_000L, SourceOrdinal: 2, SourceSequence: 3, AuxiliaryValue: 1u)
                    {
                        EffectPositionYalms = new Vector3(-5f, 0f, 5f)
                    }
                })
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = stackalloc HazardMetadata[8];
        var count = sensor.SenseHazards(in frame, dest, meta, nowSec: 20.0f);

        Assert.Equal(2, count);
        var tetherHz = Assert.Single(dest[..count].ToArray(), h => h.Kind == HazardKind.Capsule);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, tetherHz.Certainty);
        Assert.Equal(Ally1Id, tetherHz.OwnerEntityId);
        Assert.InRange(tetherHz.StartSec, 25.64f, 25.66f);
        Assert.InRange(tetherHz.EndSec, 25.99f, 26.01f);

        var mapHz = Assert.Single(dest[..count].ToArray(), h => h.Kind == HazardKind.Circle);
        Assert.InRange(mapHz.StartSec, 24.14f, 24.16f);
        Assert.InRange(mapHz.EndSec, 24.49f, 24.51f);
    }

    [Fact]
    public void FourHeadsmenOnlyEnforcesTheAssignedCellAfterChainsLand()
    {
        using var loaded = CompileDutyScript("data/packs/_official/duties/d11meso_terminal/scripts/D11mesoTerminalEncounterScript.cs", out var cache);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var arena = new Vector2(60f, -258f);
            var cell = new Vector2(77.5f, -258f);
            var owner = MakeBoss(BossId, 18579u, new Vector3(77.47f, 0f, -258.015f));
            var south = MakeBoss(CloneId, 18577u, new Vector3(60f, 0f, -248f));
            var north = MakeBoss(9003UL, 18576u, new Vector3(60f, 0f, -268f));

            ArenaBounds Advance(long now, float x, float z, CombatEvent[]? events = null, bool bound = false, bool dead = false)
            {
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(now, 1292u, 1UL),
                    Player = MakePlayer(new Vector3(x, 0f, z)) with { IsDead = dead },
                    Entities = new[] { owner, south, north },
                    Statuses = bound ? new[] { new StatusSnapshot(LocalPlayerId, 3457u, BossId, 1000L, null) } : default,
                    Events = new CombatEventBatch(now - 16, now, new EventLoss(EventLossKind.Complete, null), events ?? [])
                };
                var world = tracker.ProcessFrame(in frame, script.SyncActiveBoss(in frame));
                sink.BeginFrame(world.NowSec);
                script.Update(in world);
                script.Emit(in world, sink);
                return sink.ArenaBounds;
            }

            Advance(3138, 62f, -238f, [new(CombatEventKind.StatusApplied, BossId, 4545u, 3138, 1, 1, TargetObjectId: LocalPlayerId)]);
            Advance(20968, 62f, -238f, [
                new(CombatEventKind.StatusApplied, CloneId, 2552u, 20809, 1, 2, AuxiliaryValue: 0x394u),
                new(CombatEventKind.StatusApplied, 9003UL, 2552u, 20900, 1, 3, AuxiliaryValue: 0x394u),
                new(CombatEventKind.StatusApplied, BossId, 2552u, 20968, 1, 4, AuxiliaryValue: 0x394u)
            ]);
            Assert.Equal(arena, Advance(22023, 62.796f, -238.568f, bound: true).Center);
            Assert.Equal(arena, Advance(22437, 71.643f, -250.259f, bound: true).Center);
            Assert.Equal(arena, Advance(22856, 75.946f, -255.947f, bound: true).Center);
            var landed = Advance(24020, cell.X, cell.Y);
            Assert.Equal(cell, landed.Center);
            Assert.True(landed.ContainsRawPoint(cell + new Vector2(7.7f, 0f)));
            Assert.False(landed.ContainsRawPoint(cell + new Vector2(7.9f, 0f)));

            owner = owner with { PositionYalms = new Vector3(74f, 0f, -258f) };
            Assert.Equal(cell, Advance(25000, 69f, -258f).Center);
            Assert.Equal(arena, Advance(94878, cell.X, cell.Y, dead: true).Center);
            Advance(94894, cell.X, cell.Y, [new(CombatEventKind.StatusRemoved, BossId, 2552u, 94894, 1, 5)], dead: true);
            Assert.Equal(arena, Advance(114434, cell.X, cell.Y).Center);
            Assert.Equal(arena, Advance(122103, 61.653f, -270.081f).Center);

            owner = owner with { PositionYalms = new Vector3(cell.X, 0f, cell.Y) };
            Assert.Equal(arena, Advance(122213, 61.653f, -270.081f, [
                new(CombatEventKind.Tether, BossId, 341u, 122199, 1, 6, TargetObjectId: LocalPlayerId),
                new(CombatEventKind.StatusApplied, BossId, 2552u, 122213, 1, 7, AuxiliaryValue: 0x394u)
            ]).Center);
            // A missing bind snapshot must not enforce the cell before entry.
            Assert.Equal(arena, Advance(123494, 69.8f, -263.9f).Center);
            Assert.Equal(arena, Advance(124634, cell.X, cell.Y, bound: true).Center);
            Assert.Equal(cell, Advance(125235, cell.X, cell.Y).Center);
            // Fugitive also releases the cell if its removal event is missing.
            Assert.Equal(arena, Advance(127193, cell.X, cell.Y, [
                new(CombatEventKind.StatusApplied, BossId, 4550u, 127193, 1, 8, TargetObjectId: LocalPlayerId)
            ]).Center);
        }
        finally
        {
            TryDeleteTempDir(cache);
        }
    }

    [Fact]
    public void ChortReturnsAnOuterRingPullToSafetyBeforeBleeding()
    {
        using var loaded = CompileDutyScript("data/packs/_official/duties/d13the_clyteum/scripts/D13theClyteumEncounterScript.cs", out var cache);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var gate = new BossArenaGate();
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var center = new Vector2(660f, -141f);
            var entrance = new Vector2(659.998f, -123.003f);

            SolverResult Advance(long now, Vector2 position, uint wallState = 0, bool casting = false,
                uint bleed = 0, bool inCombat = true, bool? bossInCombat = null, bool? expectSprint = null)
            {
                if (!inCombat)
                {
                    // A non-wipe combat end preserves the active boss script.
                    tracker.Reset();
                    gate.Reset();
                }

                CombatEvent[] events = wallState == 0 ? [] :
                    [new(CombatEventKind.MapEffect, 0UL, wallState, now, 2, (ulong)now, AuxiliaryValue: 0x0Bu)];
                var boss = MakeBoss(BossId, 19519u, new Vector3(center.X, -15f, center.Y));
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(now, 1345u, 1UL),
                    Player = MakePlayer(new Vector3(position.X, -15f, position.Y)) with { InCombat = inCombat },
                    Entities = new[] { boss with { InCombat = bossInCombat ?? inCombat } },
                    Statuses = bleed != 0
                        ? new[] { new StatusSnapshot(LocalPlayerId, bleed, 0UL, 14973L, null) }
                        : ReadOnlyMemory<StatusSnapshot>.Empty,
                    Events = new CombatEventBatch(now - 16, now, new EventLoss(EventLossKind.Complete, null), events)
                };
                gate.Observe(in frame);
                var world = tracker.ProcessFrame(in frame, script.SyncActiveBoss(in frame));
                sink.BeginFrame(world.NowSec);
                script.Update(in world);
                script.Emit(in world, sink);
                Assert.Equal(inCombat, gate.Allows(sink.ArenaBounds, position));
                if (!inCombat)
                    return default;

                var player = new SolverPlayerState
                {
                    Position = position,
                    MoveSpeedYalmsPerSec = 6f,
                    IsCasting = casting,
                    RemainingCastSec = casting ? 2f : 0f,
                    EffectiveGcdSec = 2.5f
                };
                var goal = GoalSpec.None();
                var result = solver.Solve(workspace, WalkableDomain.FromArena(sink.ArenaBounds), sink.Hazards,
                    goal, player, world.NowSec, SolverConfig.CasterTurret);
                if (expectSprint is { } shouldSprint)
                {
                    Assert.Equal(shouldSprint, MechanicsCoordinator.TryBuildSprintScheduleRequest(
                        in frame, in result, in goal, goalIsMandatory: false, sink.WantSprint, [],
                        world.NowSec, now, inCombat, isTurretMode: true, hasTimelineOrStrategySprintReserve: false,
                        out var request));
                    if (shouldSprint)
                        Assert.Equal(SprintSchedulePriority.MandatoryHard, request.Priority);
                }
                return result;
            }

            var pull = Advance(1000, entrance, expectSprint: false);
            Assert.True(pull.MovePermittedNow);
            Assert.True(Vector2.Distance(pull.TargetPoint, center) < 15f);
            Assert.False(Advance(1016, entrance, casting: true).MustInterruptCast);

            var wall = Advance(9779, entrance, 0x00020001u, casting: true, expectSprint: true);
            Assert.True(wall.MovePermittedNow);
            Assert.True(wall.MustInterruptCast);
            Assert.True(Vector2.Distance(wall.TargetPoint, center) < 15f);
            Assert.True(Vector2.Distance(wall.NextWaypoint, center) < Vector2.Distance(entrance, center));
            Assert.False(Advance(20026, new Vector2(663.703f, -127.253f), bleed: 3078u, expectSprint: false).PlanNeedsMove);
            Advance(20042, center + new Vector2(14.9f, 0f), expectSprint: false);
            Assert.True(sink.Hazards.IsEmpty);

            Advance(135342, center, 0x00080004u);
            gate.Reset();
            Assert.True(Advance(135500, entrance, expectSprint: false).MovePermittedNow);

            script.ResetRun();
            gate.Reset();
            Assert.True(Advance(136000, entrance, 0x00020001u, expectSprint: false).MovePermittedNow);
            Assert.True(Advance(136016, entrance, casting: true, expectSprint: true).MustInterruptCast);

            script.ResetRun();
            gate.Reset();
            Assert.True(Advance(137000, entrance, bleed: 3077u).MovePermittedNow);
            Assert.True(Advance(137016, entrance, casting: true, bleed: 3077u, expectSprint: true).MustInterruptCast);
            Assert.True(sink.Hazards.IsEmpty);

            Advance(138000, entrance, 0x00080004u, inCombat: false);
            Assert.True(Advance(139000, entrance, 0x00020001u).MovePermittedNow);
            Assert.True(Advance(139016, entrance, casting: true).MustInterruptCast);

            // The party is still fighting. Re-enter the active ring without another map event.
            Advance(140000, entrance, inCombat: false, bossInCombat: true);
            Assert.True(Advance(141000, entrance).MovePermittedNow);
            Assert.True(Advance(141016, entrance, casting: true).MustInterruptCast);

            // Chort also disengaged, but no ring removal event arrived.
            Advance(142000, entrance, inCombat: false);
            Assert.True(Advance(143000, entrance).MovePermittedNow);
            Assert.False(Advance(143016, entrance, casting: true).MustInterruptCast);

            Advance(144000, entrance, inCombat: false);
            Assert.True(Advance(145000, entrance, bleed: 3077u).MovePermittedNow);
            Assert.True(Advance(145016, entrance, casting: true, bleed: 3077u).MustInterruptCast);
        }
        finally
        {
            TryDeleteTempDir(cache);
        }
    }

    [Fact]
    public void YolAimsTheConeAtTheMarkedAllyUntilTheActionResolves()
    {
        using var loaded = CompileDutyScript("data/packs/_official/duties/d03bardams_mettle/scripts/D03bardamsMettleEncounterScript.cs", out var cache);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var player = new Vector3(37.712f, 0f, -484.104f);
            var ally = new Vector3(16.22f, 0f, -479.912f);
            var yol = MakeBoss(BossId, 6822u, new Vector3(23.972f, 0f, -475.517f)) with { IsTargetable = false };
            var add = MakeBoss(CloneId, 0x1AA7u, new Vector3(24f, 0f, -470f));

            void Advance(long now, EntitySnapshot enemy, params CombatEvent[] events)
            {
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(now, 1143u, 1UL),
                    Player = MakePlayer(player),
                    Entities = new[] { enemy, MakeAllyEntity(Ally1Id, ally, JobRole.Healer) },
                    Party = new[]
                    {
                        MakePartyMember(1, LocalPlayerId, player, JobId.BlackMage, JobRole.MagicDps),
                        MakePartyMember(2, Ally1Id, ally, JobId.WhiteMage, JobRole.Healer)
                    },
                    Events = new CombatEventBatch(now - 16, now, new EventLoss(EventLossKind.Complete, null), events)
                };
                var module = script.SyncActiveBoss(in frame);
                var world = tracker.ProcessFrame(in frame, module);
                sink.BeginFrame(world.NowSec);
                script.Update(in world);
                script.Emit(in world, sink);
            }

            var mark = new CombatEvent(CombatEventKind.Headmarker, Ally1Id, 16u, 1000, 2, 1, TargetObjectId: Ally1Id);
            Advance(1000, yol, mark);
            var cone = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(7951u, sink.HazardMeta[0].ActionId);
            Assert.Equal(HazardKind.Cone, cone.Kind);
            Assert.Equal(HazardCertainty.AllyOwnedDynamic, cone.Certainty);
            Assert.Equal(Ally1Id, cone.OwnerEntityId);
            Assert.Equal(new Vector2(23.972f, -475.517f), cone.Origin);
            Assert.True(cone.SignedDistance(new Vector2(ally.X, ally.Z)) < 0f);
            Assert.True(cone.SignedDistance(new Vector2(player.X, player.Z)) > 0f);
            Assert.InRange(5.328f, cone.StartSec, cone.EndSec);

            ally = new Vector3(35.463f, 0f, -487.634f);
            Advance(6313, yol, new CombatEvent(CombatEventKind.ActionEffect, CloneId, 7951u, 6313, 2, 2, LocalPlayerId));
            cone = Assert.Single(sink.Hazards.ToArray());
            Assert.InRange(cone.FacingRadians, 2.38f, 2.39f);
            Assert.True(cone.SignedDistance(new Vector2(player.X, player.Z)) < 0f);
            Advance(6328, yol, new CombatEvent(CombatEventKind.ActionEffect, BossId, 7951u, 6328, 2, 3, LocalPlayerId));
            Assert.True(sink.Hazards.IsEmpty);

            Advance(7000, yol, new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, 16u, 7000, 2, 4, LocalPlayerId));
            Assert.True(sink.Hazards.IsEmpty);
            Advance(8000, add, mark with { ObservedAtMs = 8000, SourceSequence = 5 });
            Assert.True(sink.Hazards.IsEmpty);
            Advance(8100, yol);
            Assert.Single(sink.Hazards.ToArray());
            Advance(8200, add);
            Assert.True(sink.Hazards.IsEmpty);
            Advance(14000, yol);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(cache);
        }
    }

    [Fact]
    public void UnscriptedMultiAllyHeadmarkerSpreadsPromoteImmediatelyThroughCooperativeHazardResolver()
    {
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var playerPos = new Vector3(0f, 0f, 0f);
        var ally1Pos = new Vector3(1.5f, 0f, 0f);
        var ally2Pos = new Vector3(9f, 0f, 0f);

        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(2, Ally1Id, ally1Pos, JobId.WhiteMage, JobRole.Healer),
            MakePartyMember(3, Ally2Id, ally2Pos, JobId.Monk, JobRole.MeleeDps)
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(30_000L, 9999u, 1UL),
            Player = MakePlayer(playerPos),
            Entities = new[] { MakeAllyEntity(Ally1Id, ally1Pos, JobRole.Healer), MakeAllyEntity(Ally2Id, ally2Pos, JobRole.MeleeDps) },
            Party = party,
            Events = new CombatEventBatch(29_984L, 30_000L, new EventLoss(EventLossKind.Complete, null),
                new CombatEvent[]
                {
                    new(CombatEventKind.Headmarker, LocalPlayerId, 345u, 30_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: LocalPlayerId),
                    new(CombatEventKind.Headmarker, Ally1Id, 345u, 30_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: Ally1Id),
                    new(CombatEventKind.Headmarker, Ally2Id, 345u, 30_000L, SourceOrdinal: 2, SourceSequence: 3, TargetObjectId: Ally2Id)
                })
        };

        Span<HazardPrimitive> sensed = new HazardPrimitive[8];
        var sensedCount = sensor.SenseHazards(in frame, sensed, nowSec: 30.0f);
        Assert.Equal(2, sensedCount);

        var kinematics = new AllyKinematicsTracker();
        kinematics.Update(
            [
                new AllySnapshot { EntityId = Ally1Id, Position = new Vector2(1.5f, 0f), Role = JobRole.Healer },
                new AllySnapshot { EntityId = Ally2Id, Position = new Vector2(9f, 0f), Role = JobRole.MeleeDps }
            ],
            Vector2.Zero,
            nowSec: 30.0f);

        var resolver = new CooperativeHazardResolver();
        Span<HazardPrimitive> resolved = new HazardPrimitive[8];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[8];
        var output = resolver.Resolve(sensed[..sensedCount], kinematics, SrdResolverOptions.Default, Vector2.Zero, 6f, 30.0f, 0.25f, resolved, visuals);

        Assert.Equal(2, output.ResolvedHazardCount);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[0].Certainty);
        Assert.Equal(HazardCertainty.DeterministicStatic, resolved[1].Certainty);
    }

    [Fact]
    public void BardamTrialReleasesForbiddenTargetsBeforeTheNextTrashPull()
    {
        using var loaded = CompileDutyScript("data/packs/_official/duties/d03bardams_mettle/scripts/D03bardamsMettleEncounterScript.cs", out var cache);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var targets = DispatchProxyStub.Create<IMemApiTarget>((method, _) =>
                method.Name == nameof(IMemApiTarget.TrySetHostileTarget) ? true : DispatchProxyStub.Default(method.ReturnType));
            var selector = new TargetSelectorService(
                new Configuration { TargetSelector = new() { Enabled = true, KeepCurrentTarget = true } },
                targets, [], priorityTargetSource: sink);

            CombatFrame Advance(long now, Vector3 position, bool inCombat, params EntitySnapshot[] enemies)
            {
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(now, 1143u, 1UL),
                    Encounter = new EncounterSnapshot(inCombat, now, null, 1143, 240, DutyState.InProgress, 1, false, false, false, 66),
                    Player = MakePlayer(position) with { InCombat = inCombat, JobId = JobId.Bard, Role = JobRole.RangedDps },
                    Entities = enemies,
                    EnemyList = new EnemyListSnapshot(Availability.Available, enemies.Select(e => new EnemyListEntry(e.ObjectId, 1)).ToArray())
                };
                var module = script.SyncActiveBoss(in frame);
                var world = tracker.ProcessFrame(in frame, module);
                sink.BeginFrame(world.NowSec);
                script.Update(in world);
                script.Emit(in world, sink);
                return frame;
            }

            var center = new Vector3(-28.5f, 0, -14.2f);
            var trial = Advance(1000, center, true, MakeBoss(BossId, 6821, center));
            Assert.True(sink.ForbidAllTargets);
            Assert.False(selector.TrySelectTarget(in trial, out _));
            Advance(2000, center, true);
            Assert.True(sink.ForbidAllTargets);
            Advance(2500, new Vector3(-44.331f, 0, -206.875f), true);
            Assert.True(sink.ForbidAllTargets);
            Advance(3000, new Vector3(-26.499f, 0, -31.821f), false);
            Assert.True(sink.ForbidAllTargets);
            Advance(5000, new Vector3(-44.331f, 0, -206.875f), false);
            Assert.False(sink.ForbidAllTargets);

            var trash = MakeBoss(CloneId, 7016, new Vector3(25.409f, 0, -346.637f)) with { IsBoss = false };
            var pull = Advance(6000, new Vector3(25.751f, 0, -326.593f), true, trash);
            Assert.True(selector.TrySelectTarget(in pull, out var selected));
            Assert.Equal(CloneId, selected);
            Assert.False(sink.ForbidAllTargets);

            var yol = new Vector3(24, 0, -475.7f);
            Advance(8000, yol, true, MakeBoss(BossId, 6822, yol));
            Assert.True(sink.HasArenaBounds);
            Assert.Equal(new Vector2(24, -475.7f), sink.ArenaBounds.Center);
        }
        finally
        {
            TryDeleteTempDir(cache);
        }
    }

    [Fact]
    public void FixedDutyScriptsEmitLineStackCorridorRenewMultiHit2Point3SecAndRegisterHeadmarkerAndTetherOwnership()
    {
        // 1. D02 Worqor Zormor Boss 3 (Gurfurlur 0x415Fu) SledgeHammerLineStack emits GoalHintKind.LineStack.
        using (var d02 = CompileDutyScript(Path.Combine("data", "packs", "_official", "duties", "d02worqor_zormor", "scripts", "D02worqorZormorEncounterScript.cs"), out var cacheDir))
        {
            try
            {
                var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(d02.Script);
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var bossPos = new Vector3(-54f, 0f, -195f);
                var allyPos = new Vector3(-54f, 0f, -185f);
                var playerPos = new Vector3(-48f, 0f, -190f);
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(10_000L, 1193u, 1UL),
                    Player = MakePlayer(playerPos),
                    Entities = new[] { MakeBoss(BossId, 0x415Fu, bossPos), MakeAllyEntity(Ally1Id, allyPos, JobRole.Healer) },
                    Party = new[]
                    {
                        MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
                        MakePartyMember(2, Ally1Id, allyPos, JobId.WhiteMage, JobRole.Healer)
                    },
                    Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                        new CombatEvent[] { new(CombatEventKind.ActionEffect, BossId, 36315u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: Ally1Id) })
                };
                multi.SyncActiveBoss(in frame);
                var mod = multi.ActiveBossModule;
                Assert.NotNull(mod);
                var world = tracker.ProcessFrame(in frame, mod!);
                sink.BeginFrame(world.NowSec);
                mod.Update(in world);
                mod.Emit(in world, sink);
                Assert.True(sink.HasGoal);
                Assert.Equal(GoalHintKind.LineStack, sink.LastGoalHintKind);
                Assert.Equal(GoalKind.SoakCorridor, sink.Goal.Kind);
            }
            finally
            {
                TryDeleteTempDir(cacheDir);
            }
        }

        // 2. M8S registers explicit party tether IDs (e.g. Winds of Decay) in EngineOwnedTetherIds.
        using (var m8s = CompileDutyScript(Path.Combine("data", "packs", "_official", "duties", "m8s", "scripts", "M8sEncounterScript.cs"), out var cacheDir))
        {
            try
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var mod = Assert.IsAssignableFrom<EncounterModule>(m8s.Script);
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(10_000L, 1263u, 1UL),
                    Player = MakePlayer(new Vector3(100f, 0f, 100f)),
                    Entities = new[] { MakeBoss(BossId, 0x475Eu, new Vector3(100f, 0f, 95f)) },
                    Party = new[] { MakePartyMember(1, LocalPlayerId, new Vector3(100f, 0f, 100f), JobId.BlackMage, JobRole.MagicDps) }
                };
                var world = tracker.ProcessFrame(in frame, mod);
                sink.BeginFrame(world.NowSec);
                mod.Update(in world);
                mod.Emit(in world, sink);
                Assert.NotEmpty(sink.EngineOwnedTetherIds.ToArray());
            }
            finally
            {
                TryDeleteTempDir(cacheDir);
            }
        }

        // 3. M4S WickedBoltBlazeComponent renews subsequent multi-hit deadline by 2.3s (not 1.1s).
        using (var m4s = CompileDutyScript(Path.Combine("data", "packs", "_official", "duties", "m4s", "scripts", "M4sEncounterScript.cs"), out var cacheDir))
        {
            try
            {
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var mod = Assert.IsAssignableFrom<EncounterModule>(m4s.Script);
                var playerPos = new Vector3(100f, 0f, 105f);
                var allyPos = new Vector3(100f, 0f, 100f);
                var entities = new[] { MakeBoss(BossId, 0x430Fu, new Vector3(100f, 0f, 95f)), MakeAllyEntity(Ally1Id, allyPos, JobRole.Healer) };
                var party = new[]
                {
                    MakePartyMember(1, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
                    MakePartyMember(2, Ally1Id, allyPos, JobId.WhiteMage, JobRole.Healer)
                };

                var iconFrame = new CombatFrame
                {
                    Header = new CombatFrameHeader(10_000L, 1232u, 1UL),
                    Player = MakePlayer(playerPos),
                    Entities = entities,
                    Party = party,
                    Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                        new CombatEvent[]
                        {
                            new(CombatEventKind.Headmarker, Ally1Id, 316u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: Ally1Id)
                        })
                };
                var w1 = tracker.ProcessFrame(in iconFrame, mod);
                sink.BeginFrame(w1.NowSec);
                mod.Update(in w1);
                mod.Emit(in w1, sink);

                var hitFrame = iconFrame with
                {
                    Header = new CombatFrameHeader(15_100L, 1232u, 1UL),
                    Events = new CombatEventBatch(15_084L, 15_100L, new EventLoss(EventLossKind.Complete, null),
                        new CombatEvent[]
                        {
                            new(CombatEventKind.ActionEffect, BossId, 38392u, 15_100L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: Ally1Id)
                        })
                };
                var w2 = tracker.ProcessFrame(in hitFrame, mod);
                sink.BeginFrame(w2.NowSec);
                mod.Update(in w2);
                mod.Emit(in w2, sink);
                Assert.True(sink.HasGoal);
                Assert.InRange(sink.GoalDeadlineSec, w2.NowSec + 2.29f, w2.NowSec + 2.31f);
            }
            finally
            {
                TryDeleteTempDir(cacheDir);
            }
        }

        // 4. D09 Grand Cosmos Boss 3 (Lugus 0x2C13u) FiresDomainComponent registers headmarkers 50u..53u.
        using (var d09 = CompileDutyScript(Path.Combine("data", "packs", "_official", "duties", "d09grand_cosmos", "scripts", "D09grandCosmosEncounterScript.cs"), out var cacheDir))
        {
            try
            {
                var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(d09.Script);
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var frame = new CombatFrame
                {
                    Header = new CombatFrameHeader(10_000L, 884u, 1UL),
                    Player = MakePlayer(new Vector3(0f, 0f, -340f)),
                    Entities = new[] { MakeBoss(BossId, 0x2C13u, new Vector3(0f, 0f, -340f)) },
                    Party = new[] { MakePartyMember(1, LocalPlayerId, new Vector3(0f, 0f, -340f), JobId.BlackMage, JobRole.MagicDps) }
                };
                multi.SyncActiveBoss(in frame);
                var mod = multi.ActiveBossModule;
                Assert.NotNull(mod);
                var world = tracker.ProcessFrame(in frame, mod!);
                sink.BeginFrame(world.NowSec);
                mod.Update(in world);
                mod.Emit(in world, sink);
                Assert.Contains(50u, sink.EngineOwnedHeadmarkerIds.ToArray());
                Assert.Contains(53u, sink.EngineOwnedHeadmarkerIds.ToArray());
            }
            finally
            {
                TryDeleteTempDir(cacheDir);
            }
        }
    }

    [Fact]
    public void M5nDeepCutDualTankHeadmarkersAimFromBossTowardEachTankAndClearOnActionEffect()
    {
        using var loaded = CompileDutyScript(
            Path.Combine("data", "packs", "_official", "duties", "m05ndancinggreen", "scripts", "M05ndancinggreenEncounterScript.cs"),
            out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var mod = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

            const ulong mtId = Ally1Id;
            const ulong stId = Ally2Id;
            var bossPos = new Vector3(100f, 0f, 100f);
            var mtPos = new Vector3(100f, 0f, 90f);   // 正北：Boss -> MT 朝向 PI
            var stPos = new Vector3(110f, 0f, 100f);  // 正东：Boss -> ST 朝向 PI/2
            var selfPos = new Vector3(100f, 0f, 108f);

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, 1256u, 1UL),
                Player = MakePlayer(selfPos),
                Entities = new[]
                {
                    MakeBoss(BossId, 0x47B6u, bossPos),
                    MakeAllyEntity(mtId, mtPos, JobRole.Tank),
                    MakeAllyEntity(stId, stPos, JobRole.Tank)
                },
                Party = new[]
                {
                    MakePartyMember(1, LocalPlayerId, selfPos, JobId.BlackMage, JobRole.MagicDps),
                    MakePartyMember(2, mtId, mtPos, JobId.Paladin, JobRole.Tank),
                    MakePartyMember(3, stId, stPos, JobId.Warrior, JobRole.Tank)
                },
                Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[]
                    {
                        new(CombatEventKind.Headmarker, mtId, 471u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: mtId),
                        new(CombatEventKind.Headmarker, stId, 471u, 10_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: stId)
                    })
            };

            var w1 = tracker.ProcessFrame(in frame, mod);
            sink.BeginFrame(w1.NowSec);
            mod.Update(in w1);
            mod.Emit(in w1, sink);

            Assert.Equal(2, sink.Hazards.Length);
            var mtCone = Assert.Single(sink.Hazards.ToArray(), h => h.OwnerEntityId == mtId);
            var stCone = Assert.Single(sink.Hazards.ToArray(), h => h.OwnerEntityId == stId);

            // 扇形原点必须在 Boss (100,100)，而不是坦克脚下。
            Assert.Equal(new Vector2(100f, 100f), mtCone.Origin);
            Assert.Equal(new Vector2(100f, 100f), stCone.Origin);
            Assert.Equal(HazardKind.Cone, mtCone.Kind);
            Assert.Equal(HazardKind.Cone, stCone.Kind);
            // MT 在正北 (100,90)：Boss -> MT 方向应覆盖 MT、不覆盖 Boss 南侧玩家。
            Assert.True(mtCone.SignedDistance(new Vector2(mtPos.X, mtPos.Z)) < 0f);
            Assert.True(mtCone.SignedDistance(new Vector2(selfPos.X, selfPos.Z)) > 0f);
            Assert.Equal(MathF.PI, MathF.Abs(mtCone.FacingRadians), precision: 3);
            // ST 在正东 (110,100)：Boss -> ST 方向应覆盖 ST、不覆盖 Boss 南侧玩家。
            Assert.True(stCone.SignedDistance(new Vector2(stPos.X, stPos.Z)) < 0f);
            Assert.True(stCone.SignedDistance(new Vector2(selfPos.X, selfPos.Z)) > 0f);
            Assert.Equal(MathF.PI * 0.5f, stCone.FacingRadians, precision: 3);

            // 结算 ActionEffect(Boss, 42695) 后应立即清空两条引导扇形。
            var hitFrame = frame with
            {
                Header = new CombatFrameHeader(15_700L, 1256u, 1UL),
                Events = new CombatEventBatch(15_684L, 15_700L, new EventLoss(EventLossKind.Complete, null),
                    new CombatEvent[]
                    {
                        new(CombatEventKind.ActionEffect, BossId, 42695u, 15_700L, SourceOrdinal: 2, SourceSequence: 3, TargetObjectId: mtId)
                    })
            };
            var w2 = tracker.ProcessFrame(in hitFrame, mod);
            sink.BeginFrame(w2.NowSec);
            mod.Update(in w2);
            mod.Emit(in w2, sink);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
