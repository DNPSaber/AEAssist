using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// ex74（格莱杨拉波尔歼殛战，Territory 1308）机制脚本回归测试：
/// 覆盖转场双 HM 412 死刑扇形、Derailment Siege 多段踩塔时长与清理、
/// 多车厢策略编排/Plummet 标点映射、全局延迟快照以及 Arcane Revelation 2:6/4:4 策略与晚到 SID 4719。
/// </summary>
public sealed class Ex74MechanicsTests
{
    private const uint OidDoomtrain = 0x4A37u;
    private const uint OidGhostTrain = 0x4B81u;
    private const uint OidAether = 0x4A3Au;
    private const uint OidArcaneRevelation = 0x4A36u;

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

    private static EncounterScriptLoadResult LoadEx74Script(out string tempCacheDir, out DutyDataBundle bundle)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex74_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "data", "packs", "_official", "duties", "ex74", "scripts", "Ex74EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex74 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);

        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(Path.Combine(repoRoot, "data", "packs", "_official"));
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.TryGetByDutyKey("ex74", out bundle!));
        bundle.EnsureAssetsLoaded();
        if (loaded.Script is EncounterModule mod)
            mod.AttachExternalStrategyCatalog(bundle.Strategies, bundle.Waymarks);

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
            // 忽略临时目录清理瞬态错误。
        }
    }

    private static EncounterActor[] BuildStandardParty(Vector2 center, int localSlot = 7) =>
    [
        new EncounterActor { EntityId = 101UL, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsLocalPlayer = localSlot == 0, PositionYalms = new Vector3(center.X - 4f, 0f, center.Y - 4f) },
        new EncounterActor { EntityId = 102UL, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsLocalPlayer = localSlot == 1, PositionYalms = new Vector3(center.X + 4f, 0f, center.Y - 4f) },
        new EncounterActor { EntityId = 103UL, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, IsLocalPlayer = localSlot == 2, PositionYalms = new Vector3(center.X - 4f, 0f, center.Y) },
        new EncounterActor { EntityId = 104UL, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsLocalPlayer = localSlot == 3, PositionYalms = new Vector3(center.X + 4f, 0f, center.Y) },
        new EncounterActor { EntityId = 105UL, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsLocalPlayer = localSlot == 4, PositionYalms = new Vector3(center.X - 3f, 0f, center.Y + 4f) },
        new EncounterActor { EntityId = 106UL, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, IsLocalPlayer = localSlot == 5, PositionYalms = new Vector3(center.X + 3f, 0f, center.Y + 4f) },
        new EncounterActor { EntityId = 107UL, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, IsLocalPlayer = localSlot == 6, PositionYalms = new Vector3(center.X - 5f, 0f, center.Y + 2f) },
        new EncounterActor { EntityId = 108UL, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsLocalPlayer = localSlot == 7, PositionYalms = new Vector3(center.X + 5f, 0f, center.Y + 2f) }
    ];

    [Theory]
    [InlineData(true, 10, false)]
    [InlineData(false, 10, false)]
    [InlineData(false, 60, false)]
    [InlineData(false, 10, true)]
    public void Ex74Car2_ElectrayReachesAnInteriorGapBeforeSnapshot(
        bool eastbound, int framesPerSecond, bool guardBudget)
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00020001u, ObservedAtSec = 52.392f });

            // Issue #469：保留两波 6 根雷转质射线的读条顺序与亚码偏移。
            var (x, z, castAt, moveAt, endAt) = eastbound
                ? (101.191f, 144.162f, 71.589f, 71.761f, 78.543f)
                : (92.478f, 160.468f, 88.124f, 88.833f, 95.081f);
            (uint Action, float Z)[] rays = eastbound
                ? [(45681u, 137.499f), (45681u, 152.483f), (45681u, 162.493f),
                   (45683u, 147.478f), (45681u, 142.474f), (45686u, 157.488f)]
                : [(45681u, 142.474f), (45681u, 137.499f), (45681u, 152.483f),
                   (45686u, 147.478f), (45681u, 162.493f), (45683u, 157.488f)];
            for (var i = 0; i < rays.Length; i++)
            {
                var turret = new EncounterActor { EntityId = 900UL + (uint)i, DataId = 0x4A39u, IsHostile = true };
                module.DispatchCastStarted(in turret, new ActorCastInfo
                {
                    ActionId = rays[i].Action, HasLocation = true,
                    LocationXZ = new Vector2(eastbound ? 84.978f : 114.977f, rays[i].Z),
                    RotationRad = eastbound ? 1.571f : -1.571f, StartSec = castAt, EndSec = endAt
                }, castAt);
            }

            var position = new Vector2(x, z);
            var healer = new EncounterActor
            {
                EntityId = 104UL, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer,
                IsLocalPlayer = true, PositionYalms = new Vector3(x, 0f, z)
            };
            var world = new EncounterWorldView
            {
                NowSec = moveAt, Player = healer, PlayerSlot = healer.PartySlot,
                Arena = module.CurrentBounds, RunState = module.RunState
            };
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(moveAt);
            module.Update(in world);
            module.Emit(in world, sink);
            Assert.Equal(6, sink.Hazards.Length);
            var arena = module.CurrentBounds.ToArenaBounds();
            var domain = WalkableDomain.FromArena(arena);
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var config = new MechanicsCoopSettings().ToSolverConfig();
            if (guardBudget)
                config = config with { MaxNarrowGapRetries = 1, MaxSippExpandedNodes = 256 };
            var caster = CombatValueField.CreateCaster(new Vector2(99.992f, 124.987f), 19.04f, false, 0f, 0f)
                .WithSoftDriftZone(1u, sink.Goal.TargetPosition, sink.Goal.DeadbandYalms, sink.Goal.UptimeWeight);
            var snapshot = sink.Hazards[0].StartSec;
            var frameSec = 1f / framesPerSecond;
            for (var now = moveAt; now < snapshot; now += frameSec)
            {
                var player = SolverPlayerState.Standing(position);
                var result = guardBudget
                    ? solver.Solve(workspace, in domain, sink.Hazards, GoalSpec.None(), in player, now, in config)
                    : solver.Solve(workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, in caster, in player, now, in config);
                if (!result.MovePermittedNow)
                    continue;

                Assert.True(result.NextWaypoint.X is > 90f and < 110f,
                    $"Electray at {now:F3}s directed {position} toward the drop at {result.NextWaypoint}.");
                var delta = result.NextWaypoint - position;
                var step = player.MoveSpeedYalmsPerSec * MathF.Min(frameSec, snapshot - now);
                position = delta.Length() <= step ? result.NextWaypoint : position + Vector2.Normalize(delta) * step;
                Assert.True(arena.ContainsPlayer(position),
                    $"Walk at {now:F3}s from {player.Position} to {result.NextWaypoint} crossed the boundary at {position}.");
            }

            foreach (var ray in sink.Hazards)
                Assert.True(ray.SignedDistance(position) > 0f, $"Electray still covers {position} at snapshot.");
            Assert.False(arena.ContainsPlayer(new Vector2(eastbound ? 110f : 90f, z)));
            Assert.False(arena.ContainsPlayer(new Vector2(107.575f, 147.575f)));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex74Intermission_DualHM412AetherialRay_EmitsBothTankConesAndClearsPerTargetWithDelayedStart()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var intermissionCenter = new Vector2(-400f, -400f);
            var aether = new EncounterActor { EntityId = 500UL, DataId = OidAether, IsHostile = true, PositionYalms = new Vector3(-400f, 0f, -400f) };
            var ghostTrain = new EncounterActor { EntityId = 501UL, DataId = OidGhostTrain, IsHostile = true, PositionYalms = new Vector3(-400f, 0f, -425f) };
            var party = BuildStandardParty(intermissionCenter, localSlot: 7);

            // Enter intermission and populate ghost train position.
            module.DispatchActorTargetable(in aether, 165.0f);
            var initView = new EncounterWorldView
            {
                NowSec = 166.0f,
                Player = party[7],
                PlayerSlot = 7,
                Party = party,
                Actors = [aether, ghostTrain, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in initView);

            // Horn at 166.5s -> dual HM 412 lands on BOTH tanks at 168.51s (and spread HM 638 at 169.0s).
            module.DispatchEventIcon(in ghostTrain, 639u, ghostTrain.EntityId, 166.5f);
            module.DispatchEventIcon(in party[0], 412u, party[0].EntityId, 168.51f);
            module.DispatchEventIcon(in party[1], 412u, party[1].EntityId, 168.51f);
            module.DispatchEventIcon(in party[7], 638u, party[7].EntityId, 169.0f);

            var activeView = initView with { NowSec = 169.5f };
            module.Update(in activeView);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(activeView.NowSec);
            module.Emit(in activeView, sink);

            // BOTH tank cones must be emitted with delayed StartSec, plus BOTH TankBuster hints.
            var activeNow = activeView.NowSec;
            var cones = sink.Hazards.ToArray().Where(h => h.Kind == HazardKind.Cone).ToArray();
            Assert.Equal(2, cones.Length);
            Assert.Contains(cones, c => c.OwnerEntityId == party[0].EntityId);
            Assert.Contains(cones, c => c.OwnerEntityId == party[1].EntityId);
            Assert.All(cones, c => Assert.True(c.StartSec > activeNow + 5.0f, $"Aetherial Ray cone must use delayed StartSec, got {c.StartSec:F2}."));

            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.Equal(2, sink.LiveTankBusterTargetIds.Length);
            Assert.True(sink.HasLiveTankBusterTarget(party[0].EntityId, activeNow));
            Assert.True(sink.HasLiveTankBusterTarget(party[1].EntityId, activeNow));

            // Aetherochar (45697) spreads must also use delayed StartSec.
            var spreads = sink.Hazards.ToArray().Where(h => h.Kind == HazardKind.Circle).ToArray();
            Assert.Equal(6, spreads.Length);
            Assert.All(spreads, s => Assert.True(s.StartSec > activeNow + 5.0f));

            // 1st EventCast(45693) targeting MT clears ONLY MT's cone; ST's cone must remain!
            module.DispatchEventCast(in ghostTrain, new ActorCastInfo { ActionId = 45693u, TargetEntityId = party[0].EntityId }, 176.14f);
            var viewAfter1 = activeView with { NowSec = 176.15f };
            var sinkAfter1 = new EncounterMechanicSink();
            sinkAfter1.BeginFrame(viewAfter1.NowSec);
            module.Emit(in viewAfter1, sinkAfter1);
            var remainingCone = Assert.Single(sinkAfter1.Hazards.ToArray(), h => h.Kind == HazardKind.Cone);
            Assert.Equal(party[1].EntityId, remainingCone.OwnerEntityId);

            // 2nd EventCast(45693) targeting ST clears the remaining cone cleanly.
            module.DispatchEventCast(in ghostTrain, new ActorCastInfo { ActionId = 45693u, TargetEntityId = party[1].EntityId }, 176.16f);
            var viewAfter2 = activeView with { NowSec = 176.17f };
            var sinkAfter2 = new EncounterMechanicSink();
            sinkAfter2.BeginFrame(viewAfter2.NowSec);
            module.Emit(in viewAfter2, sinkAfter2);
            Assert.DoesNotContain(sinkAfter2.Hazards.ToArray(), h => h.Kind == HazardKind.Cone);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex74DerailmentSiege_MultiHitTower_UsesCastEndSecAndSurvivesIntermediate45706Hits()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 235f) };
            var helper = new EncounterActor { EntityId = 901UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 250f) };
            var party = BuildStandardParty(new Vector2(100f, 250f), localSlot: 7);

            // 45704 (5-hit tower, 12s cast: 252.0s -> 264.0s).
            module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = 45704u,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 250f),
                EndSec = 264.0f
            }, 252.0f);

            // At t=261.20s (+9.2s, well past old 7.6s timeout) AND after intermediate 45706 hits (Hit 1 & Hit 2), tower MUST stay active!
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 45706u }, 261.15f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 45706u }, 262.13f);

            var viewMid = new EncounterWorldView
            {
                NowSec = 262.20f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, helper, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewMid);
            var sinkMid = new EncounterMechanicSink();
            sinkMid.BeginFrame(viewMid.NowSec);
            module.Emit(in viewMid, sinkMid);

            Assert.True(sinkMid.HasGoal && sinkMid.GoalIsMandatory);
            Assert.Equal(GoalHintKind.SoakDisk, sinkMid.LastGoalHintKind);
            Assert.True(Vector2.Distance(new Vector2(100f, 250f), sinkMid.Goal.TargetPosition) < 0.05f);
            // Verify unowned shell actions are registered.
            Assert.True(sinkMid.EngineOwnedActionIds.Contains(45648u));
            Assert.True(sinkMid.EngineOwnedActionIds.Contains(45700u));
            Assert.True(sinkMid.EngineOwnedActionIds.Contains(45701u));
            Assert.True(sinkMid.EngineOwnedActionIds.Contains(45709u));
            Assert.True(sinkMid.EngineOwnedActionIds.Contains(46489u));
            Assert.True(sinkMid.EngineOwnedActionIds.Contains(46490u));

            // Final hit 45707 clears tower cleanly.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 45707u }, 263.61f);
            var viewDone = viewMid with { NowSec = 263.65f };
            module.Update(in viewDone);
            var sinkDone = new EncounterMechanicSink();
            sinkDone.BeginFrame(viewDone.NowSec);
            module.Emit(in viewDone, sinkDone);
            Assert.False(sinkDone.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex74MultiCarStrategiesAndPlummet_ResolvesAnchorsInsideActiveCarAndProjectsCar1Waymarks()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out var bundle);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);

            // 1. Validate P3/P4/P5 choreography in strategies.json resolves relative to active car/intermission center (never Car 1 Z=100!).
            var phaseCenters = new (string PhaseId, long OffsetMs, Vector2 Center, ArenaBounds Bounds)[]
            {
                ("p3", 6_500L, new Vector2(100f, 200f), ArenaBounds.CreateRect(new Vector2(100f, 200f), 10f, 14.5f)),
                ("p3", 81_000L, new Vector2(-400f, -400f), ArenaBounds.CreateCircle(new Vector2(-400f, -400f), 14.495f)),
                ("p4", 62_000L, new Vector2(100f, 250f), ArenaBounds.CreateRect(new Vector2(100f, 250f), 10f, 15f)),
                ("p5", 144_000L, new Vector2(100f, 300f), ArenaBounds.CreateRect(new Vector2(100f, 300f), 10f, 14.5f))
            };
            foreach (var stratId in new[] { "default", "game8", "cn_moogle" })
            {
                var rt = bundle.Strategies.CreateRuntime(new DutyStrategySelection { StrategyId = stratId }, bundle.Waymarks);
                Assert.NotNull(rt);
                foreach (var (phaseId, offsetMs, center, bounds) in phaseCenters)
                {
                    var domain = WalkableDomain.FromArena(bounds);
                    var eval = PhaseChoreographyPlanner.Evaluate(rt, new PhaseChoreographyInput
                    {
                        NowSec = offsetMs / 1000f,
                        TimelinePhaseId = phaseId,
                        TimelinePhaseElapsedMs = offsetMs,
                        LocalPartyPosition = PartyPosition.MT,
                        ArenaCenterXZ = center,
                        PlayerXZ = center,
                        MoveSpeedYalmsPerSec = 6f
                    }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
                    Assert.True(eval.Stage is ChoreographyStage.SoftDrift or ChoreographyStage.HardCommit,
                        $"[{stratId}] {phaseId}@{offsetMs} should resolve choreography cue, got {eval.Stage}.");
                    Assert.True(Vector2.Distance(center, eval.ResolvedAnchorXZ) < 14.0f,
                        $"[{stratId}] {phaseId}@{offsetMs} anchor {eval.ResolvedAnchorXZ} must stay inside active arena centered at {center}!");
                }
            }

            // 2. Plummet under game8 (jp_waymark) in Car 5 (Z=300) with Car 1 waymark A=(100,88.5):
            //    must project Car 1 delta (0,-11.5) onto Car 5 center (100,300) -> (100,288.5), NOT (100,88.5)!
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            // Advance Car 1 -> 2 -> 3 -> 4 -> 5 via MapEffects and Derail finishes.
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u, ObservedAtSec = 100f }); // Car 3
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 150f); // Car 4
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 200f); // Car 5

            var mtCar5 = new EncounterActor { EntityId = 101UL, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(100f, 0f, 300f) };
            module.DispatchEventIcon(in mtCar5, 499u, mtCar5.EntityId, 250.0f);

            var fieldWaymarks = default(LiveWaymarkBuffer8);
            fieldWaymarks[0] = new LiveWaymarkEntry { IsActive = true, PositionYalms = new Vector3(100f, 0f, 88.5f) };
            var viewCar5 = new EncounterWorldView
            {
                NowSec = 250.5f,
                Player = mtCar5,
                PlayerSlot = 0,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = [mtCar5],
                Actors = [boss, mtCar5],
                FieldWaymarks = fieldWaymarks,
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewCar5);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(viewCar5.NowSec);
            module.Emit(in viewCar5, sink);

            Assert.True(sink.HasGoal);
            Assert.True(Vector2.Distance(new Vector2(100f, 288.5f), sink.Goal.TargetPosition) < 0.1f,
                $"Car 5 Plummet must project Car 1 waymark A to (100,288.5), got {sink.Goal.TargetPosition}.");
            // Plummet hazard must also use delayed StartSec.
            var plummetHaz = Assert.Single(sink.Hazards.ToArray());
            Assert.True(plummetHaz.StartSec > viewCar5.NowSec + 3.5f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex74DelayedSnapshots_InstantaneousHazardsDeferStartSecAcrossMechanics()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 85f) };
            var helper = new EncounterActor { EntityId = 901UL, DataId = 9020u, PositionYalms = new Vector3(95f, 0f, 85f) };
            var party = BuildStandardParty(new Vector2(100f, 100f), localSlot: 7);

            // Blastpipe (45679), PlasmaBeam (45671), Electray (45681), ThirdRail (45666), Derail (45711).
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45679u, HasLocation = true, LocationXZ = new Vector2(100f, 85f), EndSec = 17.0f }, 10.0f);
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = 45671u, RotationRad = 0f, EndSec = 16.9f }, 10.0f);
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = 45681u, HasLocation = true, LocationXZ = new Vector2(105f, 85f), RotationRad = 0f, EndSec = 17.0f }, 10.0f);
            module.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = 45666u, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 15.0f }, 10.0f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45711u, HasLocation = true, LocationXZ = new Vector2(100f, 85f), RotationRad = 0f, EndSec = 16.0f }, 10.0f);

            var view = new EncounterWorldView
            {
                NowSec = 10.5f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, helper, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.Equal(5, sink.Hazards.Length);
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                Assert.True(sink.Hazards[i].StartSec > view.NowSec + 3.5f,
                    $"Hazard {i} ({sink.Hazards[i].Kind}) must use delayed StartSec, got {sink.Hazards[i].StartSec:F2} vs now {view.NowSec:F2}.");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex74ArcaneRevelation_Supports26And44StrategyToggleAndLateSid4719ArrivalAndDelayedHail()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var center = new Vector2(100f, 250f);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 235f) };
            var indicator = new EncounterActor { EntityId = 950UL, DataId = OidArcaneRevelation, PositionYalms = new Vector3(100f, 0f, 240f) };
            var party = BuildStandardParty(center, localSlot: 7); // local = D4 (LP2, non-tank)

            // 1. Seed indicator prev pos, then cast 45658 (Hail visual 13.4s) BEFORE SID 4719 arrives!
            var viewInit = new EncounterWorldView
            {
                NowSec = 300.0f,
                Player = party[7],
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, indicator, .. party],
                Arena = ArenaBoundsSpec.Rect(center, 10f, 15f),
                RunState = module.RunState
            };
            module.Update(in viewInit);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 45658u }, 300.2f);

            // SID 4719 arrives AFTER 45658 on MT (LP1, tank) and H2 (LP2, non-tank).
            var condStatus = new ActorStatusEvent { StatusId = 4719u, RemainingSec = 13.2f };
            module.DispatchStatusGain(in party[0], in condStatus, 300.4f);
            module.DispatchStatusGain(in party[3], in condStatus, 300.4f);

            // Move indicator so Hail of Thunder AoE activates too.
            var indicatorMoved = indicator with { PositionYalms = new Vector3(104f, 0f, 240f) };
            var viewActive = viewInit with { NowSec = 300.5f, Actors = [boss, indicatorMoved, .. party] };

            // Under default (p4.arcane_revelation = "2_6"): MT slot is TanksMask (min=1,max=1), H2 slot is NonTanksMask (min=5,max=5).
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            module.Update(in viewActive);
            var sink26 = new EncounterMechanicSink();
            sink26.BeginFrame(viewActive.NowSec);
            module.Emit(in viewActive, sink26);

            // Hail of Thunder (16y circle) must use delayed StartSec (end - 0.50f > now + 12s).
            var hail = Assert.Single(sink26.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 16f) < 0.05f);
            Assert.True(hail.StartSec > viewActive.NowSec + 12.0f, $"Hail of Thunder 16y must delay StartSec, got {hail.StartSec:F2}.");

            Assert.Equal(1, sink26.SlotAssignments.Length);
            var spec26 = sink26.SlotAssignments[0];
            Assert.Equal((byte)2, spec26.SlotCount);
            Assert.Equal(PartyPositionMask.Tanks, spec26.Slots[0].AllowedPositions);
            Assert.Equal((byte)1, spec26.Slots[0].MinSoakers);
            Assert.Equal((byte)5, spec26.Slots[1].MinSoakers);

            // Under game8 (p4.arcane_revelation = "4_4"): switches to 4:4 LightParty split (min=3,max=3).
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            var sink44 = new EncounterMechanicSink();
            sink44.BeginFrame(viewActive.NowSec);
            module.Emit(in viewActive, sink44);

            Assert.Equal(1, sink44.SlotAssignments.Length);
            var spec44 = sink44.SlotAssignments[0];
            Assert.Equal((byte)2, spec44.SlotCount);
            Assert.Equal(ChoreographyParsing.Group1Mask, spec44.Slots[0].AllowedPositions);
            Assert.Equal(ChoreographyParsing.Group2Mask, spec44.Slots[1].AllowedPositions);
            Assert.Equal((byte)3, spec44.Slots[0].MinSoakers);
            Assert.Equal((byte)3, spec44.Slots[1].MinSoakers);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Issue496_Car1AndCar2_HighElevationPlasmaBeamsAreExcludedForGroundPlayers()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };

            // Car 1 (21.21s): 2 ground beams (45671, Y=0) + 2 high beams (45672, Y=5).
            {
                var c1 = new Vector2(100f, 100f);
                var groundPlayer = new EncounterActor { EntityId = 101UL, PartySlot = 0, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(97.5f, 0f, 100f) };
                var highPlayer = groundPlayer with { PositionYalms = new Vector3(97.5f, 5f, 100f) };
                var g1 = new EncounterActor { EntityId = 801UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(97.5f, 0f, 85f) };
                var g2 = new EncounterActor { EntityId = 802UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(107.5f, 0f, 85f) };
                var h1 = new EncounterActor { EntityId = 803UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(92.5f, 5f, 85f) };
                var h2 = new EncounterActor { EntityId = 804UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(102.5f, 5f, 85f) };

                module.DispatchCastStarted(in g1, new ActorCastInfo { ActionId = 45671u, RotationRad = 0f, EndSec = 22.15f }, 21.21f);
                module.DispatchCastStarted(in g2, new ActorCastInfo { ActionId = 45671u, RotationRad = 0f, EndSec = 22.15f }, 21.21f);
                module.DispatchCastStarted(in h1, new ActorCastInfo { ActionId = 45672u, RotationRad = 0f, EndSec = 22.15f }, 21.21f);
                module.DispatchCastStarted(in h2, new ActorCastInfo { ActionId = 45672u, RotationRad = 0f, EndSec = 22.15f }, 21.21f);

                var sinkGround = new EncounterMechanicSink();
                var worldGround = new EncounterWorldView { NowSec = 21.30f, Player = groundPlayer, PlayerSlot = 0, Arena = module.CurrentBounds, RunState = module.RunState };
                sinkGround.BeginFrame(worldGround.NowSec);
                module.Update(in worldGround);
                module.Emit(in worldGround, sinkGround);
                Assert.Equal(2, sinkGround.Hazards.Length);
                Assert.All(sinkGround.Hazards.ToArray(), h => Assert.True(MathF.Abs(h.Origin.X - 97.5f) < 0.2f || MathF.Abs(h.Origin.X - 107.5f) < 0.2f));

                var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
                var plan = solver.Solve(ws, in domain, sinkGround.Hazards, GoalSpec.None(), SolverPlayerState.Standing(new Vector2(97.5f, 100f)), worldGround.NowSec, in cfg);
                Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
                Assert.All(sinkGround.Hazards.ToArray(), h => Assert.True(h.SignedDistance(plan.TargetPoint) > 0f));

                var sinkHigh = new EncounterMechanicSink();
                var worldHigh = worldGround with { Player = highPlayer };
                sinkHigh.BeginFrame(worldHigh.NowSec);
                module.Emit(in worldHigh, sinkHigh);
                Assert.Equal(2, sinkHigh.Hazards.Length);
                Assert.All(sinkHigh.Hazards.ToArray(), h => Assert.True(MathF.Abs(h.Origin.X - 92.5f) < 0.2f || MathF.Abs(h.Origin.X - 102.5f) < 0.2f));

                module.ResetRun();
            }

            // Car 2 (108.59s): 45671 (X=97.5, Y=0) + 45673 (X=92.5, Y=0, len=20) + 2x 45672 (Y=5).
            {
                module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00020001u, ObservedAtSec = 52.0f });
                var groundPlayer = new EncounterActor { EntityId = 101UL, PartySlot = 0, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(97.5f, 0f, 150f) };
                var g1 = new EncounterActor { EntityId = 811UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(97.5f, 0f, 135f) };
                var g2 = new EncounterActor { EntityId = 812UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(92.5f, 0f, 135f) };
                var h1 = new EncounterActor { EntityId = 813UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(107.5f, 5f, 135f) };
                var h2 = new EncounterActor { EntityId = 814UL, DataId = 19000u, IsHostile = true, PositionYalms = new Vector3(102.5f, 5f, 135f) };

                module.DispatchCastStarted(in g1, new ActorCastInfo { ActionId = 45671u, RotationRad = 0f, EndSec = 109.55f }, 108.59f);
                module.DispatchCastStarted(in g2, new ActorCastInfo { ActionId = 45673u, RotationRad = 0f, EndSec = 109.55f }, 108.59f);
                module.DispatchCastStarted(in h1, new ActorCastInfo { ActionId = 45672u, RotationRad = 0f, EndSec = 109.55f }, 108.59f);
                module.DispatchCastStarted(in h2, new ActorCastInfo { ActionId = 45672u, RotationRad = 0f, EndSec = 109.55f }, 108.59f);

                var sink = new EncounterMechanicSink();
                var world = new EncounterWorldView { NowSec = 108.70f, Player = groundPlayer, PlayerSlot = 0, Arena = module.CurrentBounds, RunState = module.RunState };
                sink.BeginFrame(world.NowSec);
                module.Update(in world);
                module.Emit(in world, sink);
                Assert.Equal(2, sink.Hazards.Length);

                var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
                var plan = solver.Solve(ws, in domain, sink.Hazards, GoalSpec.None(), SolverPlayerState.Standing(new Vector2(97.5f, 150f)), world.NowSec, in cfg);
                Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
                Assert.True(plan.TargetPoint.X > 100f);

                module.DispatchCastFinished(in g1, new ActorCastInfo { ActionId = 45671u }, 109.58f);
                module.DispatchCastFinished(in g2, new ActorCastInfo { ActionId = 45673u }, 109.58f);
                module.DispatchCastFinished(in h1, new ActorCastInfo { ActionId = 45672u }, 109.58f);
                module.DispatchCastFinished(in h2, new ActorCastInfo { ActionId = 45672u }, 109.58f);

                var sinkAfter = new EncounterMechanicSink();
                var worldAfter = world with { NowSec = 109.60f };
                sinkAfter.BeginFrame(worldAfter.NowSec);
                module.Emit(in worldAfter, sinkAfter);
                Assert.Empty(sinkAfter.Hazards.ToArray());
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Issue496_AllStrategyChoreographyAnchorsStayClearOfCarObstacles()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out var bundle);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true };

            var carBounds = new Dictionary<int, ArenaBounds>();
            carBounds[1] = module.CurrentBounds.ToArenaBounds();
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00020001u, ObservedAtSec = 1f });
            carBounds[2] = module.CurrentBounds.ToArenaBounds();
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u, ObservedAtSec = 2f });
            carBounds[3] = module.CurrentBounds.ToArenaBounds();
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 3f);
            carBounds[4] = module.CurrentBounds.ToArenaBounds();
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 4f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 5f);
            carBounds[6] = module.CurrentBounds.ToArenaBounds();

            var phaseCars = new Dictionary<string, int[]>
            {
                ["p1"] = [1],
                ["p3"] = [2, 3],
                ["p4"] = [3, 4],
                ["p5"] = [4, 6]
            };

            foreach (var stratId in new[] { "default", "game8", "cn_moogle" })
            {
                Assert.True(bundle.Strategies.TryGetProfile(stratId, out var profile));
                foreach (var cue in profile!.Choreography)
                {
                    if (cue.PhaseId is null || !phaseCars.TryGetValue(cue.PhaseId, out var cars))
                        continue;
                    foreach (var carId in cars)
                    {
                        var bounds = carBounds[carId];
                        foreach (var assignment in cue.Assignments)
                        {
                            var worldPos = bounds.Center + new Vector2(assignment.Anchor.X, assignment.Anchor.Z);
                            Assert.True(bounds.ContainsPlayer(worldPos),
                                $"[{stratId}] {cue.Id} car{carId} ({string.Join('/', assignment.Roles ?? [])}) anchor rel=({assignment.Anchor.X},{assignment.Anchor.Z}) world={worldPos} overlaps obstacle or boundary!");
                        }
                    }
                }
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Issue496_Car2AndCar6_WindpipeWithFollowupBlastpipeUsesCrateShelter()
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true };
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f };

            // Car 2 (79.33s~80.35s): Windpipe 45696 + Blastpipe 45679.
            {
                module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00020001u, ObservedAtSec = 52f });
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45696u, HasLocation = true, LocationXZ = new Vector2(99.992f, 134.997f), EndSec = 80.35f }, 73.39f);
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45679u, HasLocation = true, LocationXZ = new Vector2(99.992f, 134.997f), EndSec = 82.13f }, 79.44f);

                var playerPos = new Vector2(102.50f, 147.51f);
                var player = new EncounterActor { EntityId = 101UL, PartySlot = 0, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) };
                var world = new EncounterWorldView { NowSec = 79.55f, Player = player, PlayerSlot = 0, Arena = module.CurrentBounds, RunState = module.RunState };
                var sink = new EncounterMechanicSink();
                sink.BeginFrame(world.NowSec);
                module.Update(in world);
                module.Emit(in world, sink);

                Assert.Equal(1, sink.Knockbacks.Length);
                var blast = Assert.Single(sink.Hazards.ToArray());
                Assert.True(blast.StartSec <= 80.35f + 1e-3f, $"Blastpipe must start by Windpipe impact (80.35s) while Windpipe active, got {blast.StartSec:F2}s.");
                Assert.True(blast.EndSec >= 82.34f, $"Blastpipe EndSec must include server-effect buffer, got {blast.EndSec:F2}s.");

                var arena = module.CurrentBounds.ToArenaBounds();
                var kbPrim = sink.Knockbacks[0].ToKnockbackPreImage().ToHazardPrimitive(in arena, id: 0x4B42_0001u);
                HazardPrimitive[] combined = [blast, kbPrim];
                var domain = WalkableDomain.FromArena(arena);
                var plan = solver.Solve(ws, in domain, combined, GoalSpec.None(), SolverPlayerState.Standing(playerPos), world.NowSec, in cfg);

                Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
                var safety = KnockbackPreImage.EvaluateLandingSafety(sink.Knockbacks[0], plan.TargetPoint, in arena, [blast], world.NowSec, out var landing, out _, 0.25f);
                Assert.Equal(KnockbackLandingSafety.Safe, safety);
                Assert.True(landing.Y >= 145.5f, $"Player must stop behind a Car 2 crate shelter outside Blastpipe [135,145], got landing={landing}.");
            }

            // Car 6 (535s): Windpipe uses center crate south face (102.5, 355.01).
            {
                module.ResetRun();
                module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u, ObservedAtSec = 100f });
                module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 200f);
                module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 300f);
                module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 400f);
                module.DispatchMapEffect(new MapEffectEvent { Index = 0x20, State = 0x00100001u, ObservedAtSec = 519f });

                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45696u, HasLocation = true, LocationXZ = new Vector2(99.992f, 334.981f), EndSec = 542.20f }, 535.20f);
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45679u, HasLocation = true, LocationXZ = new Vector2(99.992f, 334.981f), EndSec = 544.01f }, 541.31f);

                var playerPos = new Vector2(92.39f, 345.82f);
                var player = new EncounterActor { EntityId = 101UL, PartySlot = 0, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) };
                var world = new EncounterWorldView { NowSec = 541.40f, Player = player, PlayerSlot = 0, Arena = module.CurrentBounds, RunState = module.RunState };
                var sink = new EncounterMechanicSink();
                sink.BeginFrame(world.NowSec);
                module.Update(in world);
                module.Emit(in world, sink);

                Assert.Equal(1, sink.Knockbacks.Length);
                var blast = Assert.Single(sink.Hazards.ToArray());
                var arena = module.CurrentBounds.ToArenaBounds();
                var kbPrim = sink.Knockbacks[0].ToKnockbackPreImage().ToHazardPrimitive(in arena, id: 0x4B42_0002u);
                HazardPrimitive[] combined = [blast, kbPrim];
                var domain = WalkableDomain.FromArena(arena);
                var plan = solver.Solve(ws, in domain, combined, GoalSpec.None(), SolverPlayerState.Standing(playerPos), world.NowSec, in cfg);

                Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
                var safety = KnockbackPreImage.EvaluateLandingSafety(sink.Knockbacks[0], plan.TargetPoint, in arena, [blast], world.NowSec, out var landing, out _, 0.25f);
                Assert.Equal(KnockbackLandingSafety.Safe, safety);
                Assert.True(landing.Y >= 354.5f, $"Player must stop behind Car 6 crate shelter outside Blastpipe [335,345], got landing={landing}.");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Theory]
    [InlineData(0x0A, 212.5f)]
    [InlineData(0x0B, 262.5f)]
    [InlineData(0x0C, 312.5f)]
    public void Issue496_Cars3To6_DerailCastDoesNotConflictWithActiveLaunchpadGoal(byte mapEffectIdx, float expectedLaunchpadZ)
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true };
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u, ObservedAtSec = 100f }); // Car 3
            var targetCarSteps = mapEffectIdx - 0x0A;
            for (var s = 0; s < targetCarSteps; s++)
                module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 150f + s * 50f);
            if (mapEffectIdx == 0x0C)
            {
                // Replay the live Car 5 crate clears from 0003.jsonl so the central corridor to launchpad (100,312.5) is walkable.
                byte[] clearedCrates = [0x11, 0x12, 0x13, 0x14, 0x15, 0x17, 0x18, 0x1A, 0x1B, 0x1E];
                foreach (var crateIdx in clearedCrates)
                    module.DispatchMapEffect(new MapEffectEvent { Index = crateIdx, State = 0x00100001u, ObservedAtSec = 260f });
            }

            var carCenter = new Vector2(100f, 200f + 50f * targetCarSteps);
            var derailOrigin = new Vector2(100f, carCenter.Y - 15f);
            module.DispatchMapEffect(new MapEffectEvent { Index = mapEffectIdx, State = 0x00020001u, ObservedAtSec = 271.26f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45711u, HasLocation = true, LocationXZ = derailOrigin, RotationRad = 0f, EndSec = 276.33f }, 271.35f);

            var playerPos = new Vector2(99.36f, carCenter.Y - 7.89f);
            var player = new EncounterActor { EntityId = 101UL, PartySlot = 0, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(playerPos.X, 0f, playerPos.Y) };
            var world = new EncounterWorldView { NowSec = 271.40f, Player = player, PlayerSlot = 0, Arena = module.CurrentBounds, RunState = module.RunState };
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Update(in world);
            module.Emit(in world, sink);

            Assert.True(sink.HasGoal && sink.GoalIsMandatory);
            Assert.Equal(new Vector2(100f, expectedLaunchpadZ), sink.Goal.TargetPosition);
            Assert.Empty(sink.Hazards.ToArray());

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var goalSpec = sink.Goal;
            var plan = solver.Solve(ws, in domain, sink.Hazards, in goalSpec, SolverPlayerState.Standing(playerPos), world.NowSec, SolverConfig.Default);

            Assert.NotEqual(SolveTier.Unavoidable, plan.Tier);
            Assert.True(Vector2.Distance(plan.TargetPoint, new Vector2(100f, expectedLaunchpadZ)) <= 1.0f,
                $"Expected solver to drive toward launchpad (100,{expectedLaunchpadZ}), got {plan.TargetPoint}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Theory]
    [InlineData(4u, 103.504f, 246.216f, 103.5f, 247.5f, 107.33f, 247.51f, 245.0f)]
    [InlineData(6u, 97.644f, 349.115f, 96.5f, 350.0f, 92.48f, 350.0f, 345.0f)]
    public void Issue496_Car4AndCar6_BreathlightGuidesIntoPortalCenterUntilHighAndKeepsPlayerOnPlatform(
        uint car, float edgeX, float edgeZ, float portalX, float portalZ, float platX, float platZ, float northEdgeZ)
    {
        using var loaded = LoadEx74Script(out var cacheDir, out _);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 900UL, DataId = OidDoomtrain, IsHostile = true };
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x05, State = 0x00020001u, ObservedAtSec = 100f }); // Car 3
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 150f); // Car 4
            if (car == 6u)
            {
                module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 200f); // Car 5
                module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 45711u }, 250f); // Car 6
            }

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 45687u, EndSec = 300.63f }, 294.65f);

            // 1) Still on ground at old edge stop distance (1.28y~1.45y away from portal center): must NOT be satisfied yet.
            var groundPlayer = new EncounterActor { EntityId = 101UL, PartySlot = 0, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(edgeX, 0f, edgeZ) };
            var sinkGround = new EncounterMechanicSink();
            var worldGround = new EncounterWorldView { NowSec = 295.2f, Player = groundPlayer, PlayerSlot = 0, Arena = module.CurrentBounds, RunState = module.RunState };
            sinkGround.BeginFrame(worldGround.NowSec);
            module.Update(in worldGround);
            module.Emit(in worldGround, sinkGround);

            Assert.True(sinkGround.HasGoal && sinkGround.GoalIsMandatory);
            Assert.Equal(new Vector2(portalX, portalZ), sinkGround.Goal.TargetPosition);
            Assert.False(sinkGround.Goal.IsSatisfiedAt(new Vector2(edgeX, edgeZ)),
                $"Portal goal must not be satisfied at edge ({edgeX},{edgeZ}) before ascending.");
            Assert.All(sinkGround.Affordances.ToArray(), a => Assert.True(a.TriggerRadiusYalms <= 0.8f));

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var goalGround = sinkGround.Goal;
            var planGround = solver.Solve(ws, in domain, sinkGround.Hazards, in goalGround, SolverPlayerState.Standing(new Vector2(edgeX, edgeZ)), worldGround.NowSec, SolverConfig.Default);
            Assert.True(Vector2.Distance(planGround.TargetPoint, new Vector2(portalX, portalZ)) < 0.35f,
                $"Solver must continue into portal center ({portalX},{portalZ}), got {planGround.TargetPoint}.");

            // 2) Confirmed high (Y=5): switches to safe interior hold anchor south of the platform north cliff.
            var highPlayer = groundPlayer with { PositionYalms = new Vector3(platX, 5f, platZ) };
            var sinkHigh = new EncounterMechanicSink();
            var worldHigh = worldGround with { NowSec = 299.5f, Player = highPlayer };
            sinkHigh.BeginFrame(worldHigh.NowSec);
            module.Emit(in worldHigh, sinkHigh);

            Assert.True(sinkHigh.HasGoal && sinkHigh.GoalIsMandatory);
            Assert.True(sinkHigh.Goal.TargetPosition.Y > northEdgeZ + 1.5f,
                $"Platform hold anchor {sinkHigh.Goal.TargetPosition} must stay safely south of north edge Z={northEdgeZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
