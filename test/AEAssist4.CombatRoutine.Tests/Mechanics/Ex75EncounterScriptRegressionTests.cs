using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// ex75（恩欧歼殛战，Territory 1362）机制脚本回归测试：
/// 覆盖 Roslyn 编译、动态场地半径回收（死亡/销毁/P3 读条兜底）、
/// 非 0 槽位下的 Gauntlet 禁打/集火目标归因，以及小怪转火分层优先级。
/// </summary>
public sealed class Ex75EncounterScriptRegressionTests
{
    private const uint TerritoryEx75 = 1362u;
    private const uint OidEnuo = 0x4DC1u;
    private const uint OidVoidSoakSmall = 0x4DC5u;
    private const uint OidLoomingShadow = 0x4DC7u;
    private const uint OidProtectiveShadow = 0x4DC8u;
    private const uint OidAggressiveShadow = 0x4DC9u;
    private const uint OidSoothingShadow = 0x4DCAu;
    private const uint OidBeaconInTheDark = 0x4DCBu;
    private const uint AidLoomingEmptinessKillzone = 49369u;
    private const uint AidLightlessWorldCastbar = 50029u;
    private const uint AidAlmagest = 49972u;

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

    private static EncounterScriptLoadResult LoadEx75Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex75_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "ex75", "scripts", "Ex75EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex75 script compile failed: {loaded.ErrorSummary}");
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
            // 忽略临时目录清理瞬态错误。
        }
    }

    [Fact]
    public void Ex75ArenaChanges_RecoversTo20YalmsOnBeaconDeathBeaconDestroyedAndP3RaidwideCasts()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            var boss = new EncounterActor { EntityId = 100UL, DataId = OidEnuo, IsHostile = true };
            var beacon = new EncounterActor { EntityId = 200UL, DataId = OidBeaconInTheDark, IsHostile = true };
            var expandCast = new ActorCastInfo { ActionId = AidLoomingEmptinessKillzone, EndSec = 10f };

            // 1. Beacon 死亡后必须收回 20f。
            module.DispatchCastStarted(in boss, in expandCast, 5f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            module.DispatchActorDeath(in beacon, 20f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            // 2. Beacon 直接销毁（未触发死亡事件）后必须收回 20f。
            module.DispatchCastStarted(in boss, in expandCast, 25f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            module.DispatchActorDestroyed(in beacon, 40f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            // 3. 进入 P3 读条 LightlessWorld / Almagest 兜底必须收回 20f。
            module.DispatchCastStarted(in boss, in expandCast, 45f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            var lightlessCast = new ActorCastInfo { ActionId = AidLightlessWorldCastbar, EndSec = 65f };
            module.DispatchCastStarted(in boss, in lightlessCast, 60f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            module.DispatchCastStarted(in boss, in expandCast, 70f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            var almagestCast = new ActorCastInfo { ActionId = AidAlmagest, EndSec = 85f };
            module.DispatchCastStarted(in boss, in almagestCast, 80f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75Gauntlet_WithLocalPlayerAtSlot5AndSlot0Teammate_EmitsCorrectFocusAndForbiddenTargets()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong basePlayerId = 20_000UL;
            const ulong bossId = 90_000UL;
            var slot0Id = basePlayerId;
            var localSlot5Id = basePlayerId + 5UL;

            var party = new PartyMemberSnapshot[8];
            for (var i = 0; i < 8; i++)
            {
                party[i] = new PartyMemberSnapshot(
                    Slot: (byte)(i + 1),
                    ObjectId: basePlayerId + (ulong)i,
                    JobId: i < 2 ? JobId.Paladin : i < 4 ? JobId.WhiteMage : JobId.BlackMage,
                    Level: 100,
                    CurrentHp: 100_000u,
                    MaxHp: 100_000u,
                    CurrentMp: 10_000u,
                    MaxMp: 10_000u,
                    IsDead: false)
                {
                    Role = i < 2 ? JobRole.Tank : i < 4 ? JobRole.Healer : JobRole.MagicDps,
                    PositionYalms = new Vector3(100f + i, 0f, 100f)
                };
            }

            var entities = new EntitySnapshot[9];
            entities[0] = new EntitySnapshot(
                bossId, OidEnuo, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 4f, 0f,
                false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
            {
                IsBoss = true
            };
            for (var i = 0; i < 8; i++)
            {
                entities[i + 1] = new EntitySnapshot(
                    50_000UL + (ulong)i, OidProtectiveShadow, CombatEntityCategory.Hostile,
                    new Vector3(95f + i, 0f, 105f), 1.5f, 0f,
                    false, false, null, null, true, true, false, true, 50_000u, 50_000u, 0u, 0u, null);
            }

            var events = new CombatEvent[10];
            // 本地玩家（slot 5）持有 5364（order=7 -> 对应 5372 小怪）；0 号队友持有 5357（order=0 -> 对应 5365 小怪）。
            events[0] = new CombatEvent(CombatEventKind.StatusApplied, bossId, 5364u, 1_000L, 1, 1, TargetObjectId: localSlot5Id);
            events[1] = new CombatEvent(CombatEventKind.StatusApplied, bossId, 5357u, 1_000L, 1, 2, TargetObjectId: slot0Id);
            for (var i = 0; i < 8; i++)
            {
                events[2 + i] = new CombatEvent(
                    CombatEventKind.StatusApplied, bossId, 5365u + (uint)i, 1_000L, 1, (ulong)(3 + i),
                    TargetObjectId: 50_000UL + (ulong)i);
            }

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx75, 1UL),
                Player = new PlayerSnapshot(
                    localSlot5Id, JobId.BlackMage, 100, new Vector3(105f, 0f, 100f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.MagicDps
                },
                Party = party,
                Entities = entities,
                Events = new CombatEventBatch(980L, 1_000L, new EventLoss(EventLossKind.Complete, null), events)
            };

            var world = tracker.ProcessFrame(in frame, module, primaryBossDataId: OidEnuo);
            Assert.Equal(5, world.PlayerSlot);
            Assert.Equal(5, world.Player.PartySlot);

            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Emit(in world, sink);

            var focus = Assert.Single(sink.PriorityTargets.ToArray(), p => p.ReasonCode == "gauntlet_target");
            Assert.Equal(50_007UL, focus.EntityId);
            Assert.Equal(PriorityTargetKind.FocusAdd, focus.Kind);
            Assert.Equal(50, focus.Priority);

            var forbidden = sink.ForbiddenTargets.ToArray().Where(p => p.ReasonCode == "gauntlet_forbidden").ToArray();
            Assert.Equal(7, forbidden.Length);
            Assert.All(forbidden, p =>
            {
                Assert.Equal(PriorityTargetKind.Forbidden, p.Kind);
                Assert.Equal(100, p.Priority);
                Assert.NotEqual(50_007UL, p.EntityId);
            });
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75AddsPriority_RanksBeaconAboveSmallAddsAboveLoomingShadow()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var entities = new[]
            {
                new EntitySnapshot(101UL, OidBeaconInTheDark, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 95f), 2f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(102UL, OidProtectiveShadow, CombatEntityCategory.Hostile, new Vector3(95f, 0f, 100f), 1.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(103UL, OidSoothingShadow, CombatEntityCategory.Hostile, new Vector3(105f, 0f, 100f), 1.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(104UL, OidAggressiveShadow, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 105f), 1.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(105UL, OidLoomingShadow, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 110f), 2.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null)
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx75, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Entities = entities
            };

            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Emit(in world, sink);

            var targets = sink.PriorityTargets.ToArray();
            var beacon = Assert.Single(targets, p => p.DataId == OidBeaconInTheDark);
            var protective = Assert.Single(targets, p => p.DataId == OidProtectiveShadow);
            var soothing = Assert.Single(targets, p => p.DataId == OidSoothingShadow);
            var aggressive = Assert.Single(targets, p => p.DataId == OidAggressiveShadow);
            var looming = Assert.Single(targets, p => p.DataId == OidLoomingShadow);

            Assert.Equal(25, beacon.Priority);
            Assert.Equal("focus_beacon", beacon.ReasonCode);
            Assert.Equal(20, protective.Priority);
            Assert.Equal("focus_small_add", protective.ReasonCode);
            Assert.Equal(20, soothing.Priority);
            Assert.Equal("focus_small_add", soothing.ReasonCode);
            Assert.Equal(20, aggressive.Priority);
            Assert.Equal("focus_small_add", aggressive.ReasonCode);
            Assert.Equal(10, looming.Priority);
            Assert.Equal("focus_looming_shadow", looming.ReasonCode);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    private static EncounterScriptLoadResult LoadScriptFromDuty(string dutyKey, string fileName, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_{dutyKey}_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", dutyKey, "scripts", fileName);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"{dutyKey} script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static PartyMemberSnapshot[] CreateStandard8Party(ulong basePlayerId, Vector3 defaultPos)
    {
        var jobs = new[]
        {
            (JobId.Paladin, JobRole.Tank),
            (JobId.Warrior, JobRole.Tank),
            (JobId.WhiteMage, JobRole.Healer),
            (JobId.Scholar, JobRole.Healer),
            (JobId.Samurai, JobRole.MeleeDps),
            (JobId.Viper, JobRole.MeleeDps),
            (JobId.Bard, JobRole.RangedDps),
            (JobId.BlackMage, JobRole.MagicDps)
        };
        var party = new PartyMemberSnapshot[8];
        for (var i = 0; i < 8; i++)
        {
            party[i] = new PartyMemberSnapshot(
                Slot: (byte)(i + 1),
                ObjectId: basePlayerId + (ulong)i,
                JobId: jobs[i].Item1,
                Level: 100,
                CurrentHp: 100_000u,
                MaxHp: 100_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsDead: false)
            {
                Role = jobs[i].Item2,
                PositionYalms = defaultPos
            };
        }
        return party;
    }

    [Fact]
    public void Ex75StrategiesAndMeltdown_H2AnchorsAtCenterBeforeChainsAndUsesDelayedHazardStartSec()
    {
        // 1. Validate all 3 ex75 strategy presets anchor H2 at center (100,100) before Meltdown 4562,
        //    never drifting toward Marker C (100,109.5), and remove the 6 mis-timed/wrong cues.
        var catalog = new DutyDataCatalog();
        var loadReport = catalog.LoadFromDirectory(Path.Combine(FindRepoRoot(), "data", "packs", "_official"));
        Assert.True(loadReport.IsSuccess, string.Join(Environment.NewLine, loadReport.Errors));
        Assert.True(catalog.TryGetByDutyKey("ex75", out var bundle));
        bundle.EnsureAssetsLoaded();

        var removedCues = new[]
        {
            "ex75_p1_meteorain_clock",
            "ex75_p1_meltdown_pairs",
            "ex75_p1_deep_freeze_spread",
            "ex75_p2_empty_shadow_prestage",
            "ex75_p3_lightless_world_clock",
            "ex75_p3_shrouded_holy_spread",
            "ex75_p3_dimension_zero_prestage"
        };
        var domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        foreach (var stratId in new[] { "default", "game8", "cn_moogle" })
        {
            var rt = bundle.Strategies.CreateRuntime(new DutyStrategySelection { StrategyId = stratId }, bundle.Waymarks);
            Assert.NotNull(rt);
            var cues = rt.ChoreographyCues.ToArray();
            foreach (var badId in removedCues)
                Assert.DoesNotContain(cues, c => string.Equals(c.Id, badId, StringComparison.OrdinalIgnoreCase));

            var eval = PhaseChoreographyPlanner.Evaluate(rt, new PhaseChoreographyInput
            {
                NowSec = 43.7f,
                TimelinePhaseId = "p1",
                TimelinePhaseElapsedMs = 43_700L,
                LocalPartyPosition = PartyPosition.H2,
                ArenaCenterXZ = new Vector2(100f, 100f),
                PlayerXZ = new Vector2(101.4f, 99.5f),
                MoveSpeedYalmsPerSec = 6f
            }, in domain, ReadOnlySpan<HazardPrimitive>.Empty);
            Assert.Equal(ChoreographyStage.HardCommit, eval.Stage);
            Assert.Equal("ex75_p1_meltdown_center_stack", eval.CueId);
            Assert.True(Vector2.Distance(new Vector2(100f, 100f), eval.ResolvedAnchorXZ) < 0.05f,
                $"[{stratId}] H2 must anchor at center (100,100), got {eval.ResolvedAnchorXZ}.");

            // Once 50040 starts casting, handoffActionIds yields immediately.
            ReadOnlySpan<uint> casting50040 = [50040u];
            var yielded = PhaseChoreographyPlanner.Evaluate(rt, new PhaseChoreographyInput
            {
                NowSec = 43.7f,
                TimelinePhaseId = "p1",
                TimelinePhaseElapsedMs = 43_700L,
                LocalPartyPosition = PartyPosition.H2,
                ArenaCenterXZ = new Vector2(100f, 100f),
                PlayerXZ = new Vector2(101.4f, 99.5f),
                MoveSpeedYalmsPerSec = 6f
            }, in domain, ReadOnlySpan<HazardPrimitive>.Empty, casting50040);
            Assert.Equal(ChoreographyStage.YieldedToRuntimeSensor, yielded.Stage);
        }

        // 2. Ex75MeltdownComponent runtime timeline (Fight #1 exact timestamps):
        //    50040 casts -> mandatory center anchor -> 50041/50042 start (315ms before SID 4562) ->
        //    releases center anchor, arms proactive NoMovement, uses delayed StartSec -> clears cleanly on SID 4562 loss.
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            const ulong playerId = 268566687UL;
            const ulong bossId = 1073746014UL;
            const ulong helper1Id = 1073746050UL;
            const ulong helper2Id = 1073746051UL;
            var boss = new EncounterActor { EntityId = bossId, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var player = new EncounterActor { EntityId = playerId, PartySlot = 3, Role = JobRole.Healer, IsLocalPlayer = true, PositionYalms = new Vector3(101.4f, 0f, 99.5f) };
            var helper1 = new EncounterActor { EntityId = helper1Id, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
            var helper2 = new EncounterActor { EntityId = helper2Id, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };

            // 50040 starts at t=40.7s (end 44.6s) -> center anchor active through 44.8s bridge before 50041.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 50040u, EndSec = 44.6f }, 40.7f);
            var w1 = new EncounterWorldView
            {
                NowSec = 44.8f,
                Player = player,
                PlayerSlot = 3,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = [player],
                Actors = [boss, player],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in w1);
            var sink1 = new EncounterMechanicSink();
            sink1.BeginFrame(w1.NowSec);
            module.Emit(in w1, sink1);
            Assert.True(sink1.HasGoal);
            Assert.True(sink1.GoalIsMandatory);
            Assert.True(Vector2.Distance(new Vector2(100f, 100f), sink1.Goal.TargetPosition) < 0.05f);

            // 50041 (4.2s) & 50042 (5.2s) start at t=44.905s (315ms before SID 4562 applies at 45.220s).
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 50040u }, 44.6f);
            module.DispatchCastStarted(in helper1, new ActorCastInfo { ActionId = 50041u, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 49.105f }, 44.905f);
            module.DispatchCastStarted(in helper2, new ActorCastInfo { ActionId = 50042u, TargetEntityId = playerId, EndSec = 50.105f }, 44.905f);
            var w2 = w1 with { NowSec = 44.95f, Actors = [boss, player, helper1, helper2] };
            module.Update(in w2);
            var sink2 = new EncounterMechanicSink();
            sink2.BeginFrame(w2.NowSec);
            module.Emit(in w2, sink2);
            Assert.False(sink2.HasGoal);
            Assert.Equal(WorldSpecialMode.NoMovement, sink2.ImminentSpecialMode);
            Assert.True(sink2.StillnessWindow.IsActive);
            Assert.Equal(2, sink2.Hazards.Length);
            // Delayed StartSec (endSec - 0.35f) must be >3s in the future, never nowSec!
            for (var i = 0; i < sink2.Hazards.Length; i++)
                Assert.True(sink2.Hazards[i].StartSec > w2.NowSec + 3.0f, $"Meltdown hazard {i} StartSec must be delayed, got {sink2.Hazards[i].StartSec:F2} vs now {w2.NowSec:F2}.");

            // SID 4562 applies at t=45.220s and expires at t=47.185s -> NoMovement clears cleanly while 50041/50042 still have >1.5s.
            var status4562 = new ActorStatusEvent { StatusId = 4562u, RemainingSec = 1.965f };
            module.DispatchStatusGain(in player, in status4562, 45.220f);
            var w3 = w2 with
            {
                NowSec = 45.25f,
                Statuses = [new EncounterStatus { TargetEntityId = playerId, StatusId = 4562u, SourceEntityId = bossId, RemainingSec = 1.935f }]
            };
            module.Update(in w3);
            var sink3 = new EncounterMechanicSink();
            sink3.BeginFrame(w3.NowSec);
            module.Emit(in w3, sink3);
            Assert.Equal(WorldSpecialMode.NoMovement, sink3.ImminentSpecialMode);

            module.DispatchStatusLose(in player, in status4562, 47.185f);
            var w4 = w2 with { NowSec = 47.20f, Statuses = ReadOnlySpan<EncounterStatus>.Empty };
            module.Update(in w4);
            var sink4 = new EncounterMechanicSink();
            sink4.BeginFrame(w4.NowSec);
            module.Emit(in w4, sink4);
            Assert.Equal(WorldSpecialMode.None, sink4.ImminentSpecialMode);
            Assert.False(sink4.StillnessWindow.IsActive);
            Assert.Equal(2, sink4.Hazards.Length);
            Assert.True(sink4.Hazards[0].StartSec > w4.NowSec + 1.0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75AndTEnuo1361Vacuum_DonutSectorOriginUsesCastLocationAndCoversLiveHitCoordinate()
    {
        // Real Fight #2 #2037/#2135 coordinates: 50000 caster=(100,100), cast=(110.948,114.275, rot=-1.964),
        // hit player at (98.069, 103.030) at t=115.562s (231ms past castTotalMs=3700 before CastFinished).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var helper = new EncounterActor { EntityId = 1073745334UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
            var player = new EncounterActor { EntityId = 268566687UL, PartySlot = 3, PositionYalms = new Vector3(98.069f, 0f, 103.030f) };
            module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = 50000u,
                HasLocation = true,
                LocationXZ = new Vector2(110.948f, 114.275f),
                RotationRad = -1.964f,
                EndSec = 115.331f
            }, 111.631f);

            var view = new EncounterWorldView
            {
                NowSec = 115.562f,
                Player = player,
                PlayerSlot = 3,
                Party = [player],
                Actors = [player, helper],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.True(sink.EngineOwnedActionIds.Contains(50001u));
            Assert.Equal(1, sink.Hazards.Length);
            var prim = sink.Hazards[0];
            Assert.Equal(HazardKind.DonutSector, prim.Kind);
            Assert.True(Vector2.Distance(new Vector2(110.948f, 114.275f), prim.Origin) < 0.01f);
            Assert.True(prim.EndSec > view.NowSec, "Live arc cast must stay active until CastFinished.");
            var sdfAtVictim = prim.SignedDistance(new Vector2(98.069f, 103.030f));
            Assert.True(sdfAtVictim < 0f, $"Player hit coord (98.069,103.030) must be inside DonutSector, got SDF={sdfAtVictim:F3}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }

        // Cross-duty TEnuo1361 49948 must also center DonutSector on cast.LocationXZ.
        using var loadedNormal = LoadScriptFromDuty("t_enuo_1361", "TEnuo1361EncounterScript.cs", out var normalCache);
        try
        {
            var modNormal = Assert.IsAssignableFrom<EncounterModule>(loadedNormal.Script);
            var helper = new EncounterActor { EntityId = 500UL, DataId = 19899u, PositionYalms = new Vector3(100f, 0f, 100f) };
            var player = new EncounterActor { EntityId = 1UL, PartySlot = 0, PositionYalms = new Vector3(98.069f, 0f, 103.030f) };
            modNormal.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = 49948u,
                HasLocation = true,
                LocationXZ = new Vector2(110.948f, 114.275f),
                RotationRad = -1.964f,
                EndSec = 139.0f
            }, 135.33f);
            var view = new EncounterWorldView
            {
                NowSec = 136.0f,
                Player = player,
                PlayerSlot = 0,
                Party = [player],
                Actors = [player, helper],
                Arena = modNormal.CurrentBounds,
                RunState = modNormal.RunState
            };
            modNormal.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            modNormal.Emit(in view, sink);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.DonutSector, sink.Hazards[0].Kind);
            Assert.True(Vector2.Distance(new Vector2(110.948f, 114.275f), sink.Hazards[0].Origin) < 0.01f);
            Assert.True(sink.Hazards[0].SignedDistance(new Vector2(98.069f, 103.030f)) < 0f);
        }
        finally
        {
            TryDeleteTempDir(normalCache);
        }
    }

    [Fact]
    public void Ex75GazeOfTheVoidOrbs_UsesFullNonTankSlotMaskWithoutGoalOverrideAndPadsMovingOrbHazard()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 100UL, DataId = OidEnuo, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = new EncounterActor[8];
            for (var i = 0; i < 8; i++)
            {
                party[i] = new EncounterActor
                {
                    EntityId = 1000UL + (ulong)i,
                    PartySlot = i,
                    Role = i < 2 ? JobRole.Tank : i < 4 ? JobRole.Healer : JobRole.MagicDps,
                    IsLocalPlayer = i == 3,
                    PositionYalms = new Vector3(98.15f, 0f, 97.15f)
                };
            }
            var orb1 = new EncounterActor { EntityId = 2001UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100f, 0f, 115.55f) };
            var orb2 = new EncounterActor { EntityId = 2002UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(114f, 0f, 92f) };
            var orb3 = new EncounterActor { EntityId = 2003UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(103.34f, 0f, 96.63f) };

            module.DispatchTethered(in orb1, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);
            module.DispatchTethered(in orb2, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);
            module.DispatchTethered(in orb3, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);

            // Without vuln: local H2 (slot 3) gets a 3-slot assignment with full non-tank mask (bits 2..7), NEVER an in-loop SubmitGoal.
            var viewSoak = new EncounterWorldView
            {
                NowSec = 91f,
                Player = party[3],
                PlayerSlot = 3,
                Party = party,
                Actors = [boss, party[3], orb1, orb2, orb3],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewSoak);
            var sinkSoak = new EncounterMechanicSink();
            sinkSoak.BeginFrame(viewSoak.NowSec);
            module.Emit(in viewSoak, sinkSoak);

            Assert.True(sinkSoak.EngineOwnedActionIds.Contains(50008u));
            Assert.False(sinkSoak.HasGoal, "Orb soak must use SubmitSlotAssignment only, never in-loop SubmitGoal.");
            Assert.Equal(1, sinkSoak.SlotAssignments.Length);
            var assign = sinkSoak.SlotAssignments[0];
            Assert.Equal((byte)3, assign.SlotCount);
            Assert.Equal((byte)0, assign.Slots[0].SlotIndex);
            Assert.Equal((byte)1, assign.Slots[1].SlotIndex);
            Assert.Equal((byte)2, assign.Slots[2].SlotIndex);
            Assert.True(assign.AllowedPartyMask.Count >= 6, $"Expected full non-tank mask (6 members), got count={assign.AllowedPartyMask.Count}.");

            // With Magic Vuln Up (2941) at real Fight #1 t=103.932s coords (player (98.15,97.15) vs orb3 (103.34,96.63), dist=5.21y):
            // hazard radius must include hitbox pad (>=6f) so player is classified INSIDE danger (SDF < 0).
            module.DispatchStatusGain(in party[3], new ActorStatusEvent { StatusId = 2941u, RemainingSec = 5f }, 100.5f);
            var viewVuln = viewSoak with { NowSec = 103.932f };
            module.Update(in viewVuln);
            var sinkVuln = new EncounterMechanicSink();
            sinkVuln.BeginFrame(viewVuln.NowSec);
            module.Emit(in viewVuln, sinkVuln);
            Assert.Equal(0, sinkVuln.SlotAssignments.Length);
            var orb3Haz = sinkVuln.Hazards.ToArray().Single(h => Vector2.Distance(h.Origin, new Vector2(103.34f, 96.63f)) < 0.05f);
            Assert.True(orb3Haz.Param1 >= 6.0f);
            Assert.True(orb3Haz.SignedDistance(new Vector2(98.15f, 97.15f)) < 0f, "Creeping orb at 5.21y must be unsafe for vuln player.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75EmptyShadowTowers_DefersForHeadmarker721UsesTight5p5CoreAndDelayedConeStart()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var towerCaster = new EncounterActor { EntityId = 3001UL, DataId = 9020u, PositionYalms = new Vector3(123.094f, 0f, 109.545f) };
            var player = new EncounterActor { EntityId = 268566687UL, PartySlot = 3, IsLocalPlayer = true, PositionYalms = new Vector3(117.25f, 0f, 105.71f) };
            var coneAlly = new EncounterActor { EntityId = 268551987UL, PartySlot = 2, PositionYalms = new Vector3(105f, 0f, 105f) };

            module.DispatchCastStarted(in towerCaster, new ActorCastInfo
            {
                ActionId = 50013u,
                HasLocation = true,
                LocationXZ = new Vector2(123.094f, 109.545f),
                EndSec = 209.7f
            }, 202.7f);

            // 64ms after 50013 CastStarted (before Headmarker 721 arrives): tower slot must be briefly deferred.
            var viewBefore721 = new EncounterWorldView
            {
                NowSec = 202.74f,
                Player = player,
                PlayerSlot = 3,
                Party = [coneAlly, player],
                Actors = [player, coneAlly, towerCaster],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewBefore721);
            var sinkBefore = new EncounterMechanicSink();
            sinkBefore.BeginFrame(viewBefore721.NowSec);
            module.Emit(in viewBefore721, sinkBefore);
            Assert.True(sinkBefore.EngineOwnedActionIds.Contains(50014u));
            Assert.Equal(0, sinkBefore.SlotAssignments.Length);

            // Once Headmarker 721 arrives on ally, tower slot emits immediately with CoreRadius <= 5.5f (6.99y is outside!),
            // and 50038 cone uses delayed StartSec (> nowSec + 5s).
            module.DispatchEventIcon(in coneAlly, 721u, coneAlly.EntityId, 202.764f);
            var viewAfter721 = viewBefore721 with { NowSec = 202.78f };
            module.Update(in viewAfter721);
            var sinkAfter = new EncounterMechanicSink();
            sinkAfter.BeginFrame(viewAfter721.NowSec);
            module.Emit(in viewAfter721, sinkAfter);

            Assert.Equal(1, sinkAfter.SlotAssignments.Length);
            var slot = sinkAfter.SlotAssignments[0].Slots[0];
            Assert.True(slot.CoreRadiusYalms <= 5.5f, $"Tower CoreRadiusYalms must be <=5.5f inside Lumina 6y range, got {slot.CoreRadiusYalms}.");
            Assert.True(Vector2.Distance(new Vector2(117.25f, 105.71f), slot.AnchorXZ) > slot.CoreRadiusYalms);

            Assert.Equal(1, sinkAfter.Hazards.Length);
            Assert.True(sinkAfter.Hazards[0].StartSec > viewAfter721.NowSec + 5.0f, "50038 cone StartSec must be delayed.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75AddsMechanics_ClearsCancelled50021TracksReal50023GazeWithin20yAndOwnsTether284()
    {
        // Combines Issue #307 BUG-5 (50021 OnCastCancelled) and Issue #329 Symptom B1 (50022 vs 50023 + 20y range + Tether 284).
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var player = new EncounterActor { EntityId = 1UL, PartySlot = 0, IsLocalPlayer = true, PositionYalms = new Vector3(75.822f, 0f, 113.490f) };
            var ally = new EncounterActor { EntityId = 2UL, PartySlot = 1, PositionYalms = new Vector3(122f, 0f, 106f) };

            // 1. 50021 Weight of Nothing cancelled -> immediately cleared (0 ghost rects).
            var addWeight = new EncounterActor { EntityId = 4001UL, DataId = OidAggressiveShadow, PositionYalms = new Vector3(120f, 0f, 100f) };
            module.DispatchCastStarted(in addWeight, new ActorCastInfo { ActionId = 50021u, TargetEntityId = ally.EntityId, EndSec = 225.0f }, 220.3f);
            var vActive = new EncounterWorldView { NowSec = 220.4f, Player = player, PlayerSlot = 0, Party = [player, ally], Actors = [player, ally, addWeight], Arena = module.CurrentBounds, RunState = module.RunState };
            module.Update(in vActive);
            var sActive = new EncounterMechanicSink();
            sActive.BeginFrame(vActive.NowSec);
            module.Emit(in vActive, sActive);
            Assert.Equal(1, sActive.Hazards.Length);
            Assert.True(sActive.Hazards[0].StartSec > vActive.NowSec + 3.0f);

            module.DispatchCastCancelled(in addWeight, new ActorCastInfo { ActionId = 50021u }, 220.521f);
            var vCancelled = vActive with { NowSec = 220.707f };
            module.Update(in vCancelled);
            var sCancelled = new EncounterMechanicSink();
            sCancelled.BeginFrame(vCancelled.NowSec);
            module.Emit(in vCancelled, sCancelled);
            Assert.Equal(0, sCancelled.Hazards.Length);

            // 2. Real Issue #329 Fight #1 P2 Demon Eye coordinates (4x 50022 + 4x 50023).
            var eyeCoords = new[]
            {
                new Vector3(76.90f, 0f, 109.57f),  // 4.07y from player (within 20y)
                new Vector3(76.91f, 0f, 90.42f),   // 23.10y (>20y)
                new Vector3(109.57f, 0f, 76.90f),  // 49.78y (>20y)
                new Vector3(123.10f, 0f, 109.56f)  // 47.44y (>20y)
            };
            var visibleAdds = new EncounterActor[4];
            var helperEyes = new EncounterActor[4];
            for (var i = 0; i < 4; i++)
            {
                visibleAdds[i] = new EncounterActor { EntityId = 5000UL + (ulong)i, DataId = OidAggressiveShadow, PositionYalms = eyeCoords[i] };
                helperEyes[i] = new EncounterActor { EntityId = 6000UL + (ulong)i, DataId = 9020u, PositionYalms = eyeCoords[i] };
                module.DispatchCastStarted(in visibleAdds[i], new ActorCastInfo { ActionId = 50022u, HasLocation = true, LocationXZ = new Vector2(eyeCoords[i].X, eyeCoords[i].Z), EndSec = 190.701f }, 185.790f);
                module.DispatchCastStarted(in helperEyes[i], new ActorCastInfo { ActionId = 50023u, HasLocation = true, LocationXZ = new Vector2(eyeCoords[i].X, eyeCoords[i].Z), EndSec = 190.701f }, 185.790f);
            }

            // Visible 50022 cancels ~1.0s early at t=189.731s; at t=189.921s real gaze 50023 MUST still be active!
            for (var i = 0; i < 4; i++)
                module.DispatchCastCancelled(in visibleAdds[i], new ActorCastInfo { ActionId = 50022u }, 189.731f);

            var vGaze = vActive with { NowSec = 189.921f };
            module.Update(in vGaze);
            var sGaze = new EncounterMechanicSink();
            sGaze.BeginFrame(vGaze.NowSec);
            module.Emit(in vGaze, sGaze);

            Assert.True(sGaze.EngineOwnedActionIds.Contains(50023u));
            Assert.True(sGaze.EngineOwnedActionIds.Contains(50022u));
            Assert.True(sGaze.EngineOwnedTetherIds.Contains(284u));
            Assert.True(sGaze.EngineOwnedTetherIds.Contains(425u));
            Assert.True(sGaze.EngineOwnedActionIds.Contains(50030u));
            Assert.True(sGaze.EngineOwnedActionIds.Contains(50031u));
            Assert.True(sGaze.EngineOwnedActionIds.Contains(50045u));
            Assert.True(sGaze.EngineOwnedActionIds.Contains(50025u));
            Assert.True(sGaze.EngineOwnedActionIds.Contains(50050u));
            Assert.True(sGaze.EngineOwnedHeadmarkerIds.Contains(318u));

            Assert.Equal(1, sGaze.Gazes.Length);
            var gaze = sGaze.Gazes[0];
            Assert.Equal(50023u, gaze.ActionId);
            Assert.Equal(6000UL, gaze.SourceEntityId);
            Assert.Equal(20f, gaze.DistanceYalms);
            Assert.True(Vector2.Distance(new Vector2(76.90f, 109.57f), gaze.OriginXZ) < 0.05f);

            // Client CastFinished preserves +0.25s post-cast grace; ActionEffect clears immediately.
            module.DispatchCastFinished(in helperEyes[0], new ActorCastInfo { ActionId = 50023u }, 190.701f);
            var vGrace = vActive with { NowSec = 190.85f };
            module.Update(in vGrace);
            var sGrace = new EncounterMechanicSink();
            sGrace.BeginFrame(vGrace.NowSec);
            module.Emit(in vGrace, sGrace);
            Assert.Equal(1, sGrace.Gazes.Length);

            module.DispatchEventCast(in helperEyes[0], new ActorCastInfo { ActionId = 50023u }, 190.86f);
            var vResolved = vActive with { NowSec = 190.87f };
            module.Update(in vResolved);
            var sResolved = new EncounterMechanicSink();
            sResolved.BeginFrame(vResolved.NowSec);
            module.Emit(in vResolved, sResolved);
            Assert.Equal(0, sResolved.Gazes.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75DeepFreeze_ArmsFreezingNearCastEndBridgesIntoSid3523AndClearsOnRemoval()
    {
        // Real Issue #329 Fight #1 timestamps: 50044 CastStarted 127.243s, CastFinished 133.218s, SID 3523 [133.319s, 135.292s].
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            const ulong playerId = 1UL;
            const ulong allyId = 2UL;
            const ulong bossId = 100UL;
            const ulong helper1Id = 7001UL;
            const ulong helper2Id = 7002UL;
            var boss = new EncounterActor { EntityId = bossId, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var player = new EncounterActor { EntityId = playerId, PartySlot = 0, Role = JobRole.MeleeDps, IsLocalPlayer = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var ally = new EncounterActor { EntityId = allyId, PartySlot = 1, Role = JobRole.Healer, PositionYalms = new Vector3(110f, 0f, 100f) };
            var helper1 = new EncounterActor { EntityId = helper1Id, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
            var helper2 = new EncounterActor { EntityId = helper2Id, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };

            module.DispatchCastStarted(in helper1, new ActorCastInfo { ActionId = 50044u, TargetEntityId = allyId, EndSec = 133.218f }, 127.243f);
            module.DispatchCastStarted(in helper2, new ActorCastInfo { ActionId = 50044u, TargetEntityId = playerId, EndSec = 133.218f }, 127.243f);

            var baseView = new EncounterWorldView
            {
                NowSec = 128.0f,
                Player = player,
                PlayerSlot = 0,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = [player, ally],
                Actors = [boss, player, ally, helper1, helper2],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };

            // 1. At t=128.0s (5.2s before cast end): Freezing must NOT be active yet; flares use r=15f & delayed StartSec.
            module.Update(in baseView);
            var sEarly = new EncounterMechanicSink();
            sEarly.BeginFrame(baseView.NowSec);
            module.Emit(in baseView, sEarly);
            Assert.True(sEarly.EngineOwnedActionIds.Contains(50043u));
            Assert.True(sEarly.EngineOwnedActionIds.Contains(50044u));
            Assert.True(sEarly.EngineOwnedHeadmarkerIds.Contains(327u));
            Assert.Equal(WorldSpecialMode.None, sEarly.ImminentSpecialMode);
            Assert.False(sEarly.SuppressActions);
            Assert.Equal(2, sEarly.Hazards.Length);
            Assert.Equal(15f, sEarly.Hazards[0].Param1);
            Assert.True(sEarly.Hazards[0].StartSec > baseView.NowSec + 4.0f);

            // 2. At t=132.30s (within 1s pre-arm window): Freezing IS active and never sets SuppressActions.
            var vPreArm = baseView with { NowSec = 132.30f };
            module.Update(in vPreArm);
            var sPreArm = new EncounterMechanicSink();
            sPreArm.BeginFrame(vPreArm.NowSec);
            module.Emit(in vPreArm, sPreArm);
            Assert.Equal(WorldSpecialMode.Freezing, sPreArm.ImminentSpecialMode);
            Assert.False(sPreArm.SuppressActions);

            // 3. First caster finishes at 133.218s -> only helper1 flare clears; helper2 remains until its CastFinished; Freezing bridge STAYS active at 133.25s!
            module.DispatchCastFinished(in helper1, new ActorCastInfo { ActionId = 50044u }, 133.218f);
            var vBridge = baseView with { NowSec = 133.25f };
            module.Update(in vBridge);
            var sBridge = new EncounterMechanicSink();
            sBridge.BeginFrame(vBridge.NowSec);
            module.Emit(in vBridge, sBridge);
            Assert.Equal(1, sBridge.Hazards.Length);
            Assert.Equal(WorldSpecialMode.Freezing, sBridge.ImminentSpecialMode);
            Assert.False(sBridge.SuppressActions);

            // 4. SID 3523 applies at 133.319s -> continuously active at 134.5s -> clears cleanly on removal at 135.292s.
            module.DispatchCastFinished(in helper2, new ActorCastInfo { ActionId = 50044u }, 133.260f);
            var status3523 = new ActorStatusEvent { StatusId = 3523u, RemainingSec = 1.951f };
            module.DispatchStatusGain(in player, in status3523, 133.319f);
            var vCold = baseView with
            {
                NowSec = 134.50f,
                Statuses = [new EncounterStatus { TargetEntityId = playerId, StatusId = 3523u, SourceEntityId = bossId, RemainingSec = 0.792f }]
            };
            module.Update(in vCold);
            var sCold = new EncounterMechanicSink();
            sCold.BeginFrame(vCold.NowSec);
            module.Emit(in vCold, sCold);
            Assert.Equal(WorldSpecialMode.Freezing, sCold.ImminentSpecialMode);
            Assert.False(sCold.SuppressActions);

            module.DispatchStatusLose(in player, in status3523, 135.292f);
            var vDone = baseView with { NowSec = 135.30f, Statuses = ReadOnlySpan<EncounterStatus>.Empty };
            module.Update(in vDone);
            var sDone = new EncounterMechanicSink();
            sDone.BeginFrame(vDone.NowSec);
            module.Emit(in vDone, sDone);
            Assert.Equal(WorldSpecialMode.None, sDone.ImminentSpecialMode);
            Assert.False(sDone.SuppressActions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    private static void AttachEx75Strategies(EncounterModule module)
    {
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(Path.Combine(FindRepoRoot(), "data", "packs", "_official"));
        Assert.True(report.IsSuccess, string.Join(Environment.NewLine, report.Errors));
        Assert.True(catalog.TryGetByDutyKey("ex75", out var bundle));
        bundle.EnsureAssetsLoaded();
        module.AttachExternalStrategyCatalog(bundle.Strategies, bundle.Waymarks);
    }

    [Fact]
    public void Ex75Strategies_SingleSourceOfTruthFromStrategiesJson_NoInlineBuildStrategyCatalogSplitBrain()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            // Without external strategies.json attached, module must not have a hardcoded inline catalog overriding strategies.json.
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            Assert.Equal("default", module.ActiveStrategy.StrategyId);

            // Once strategies.json is attached (matching EncounterHost runtime), all 3 presets resolve cleanly.
            AttachEx75Strategies(module);
            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            Assert.Equal("game8", module.ActiveStrategy.StrategyId);
            Assert.Equal("jp_clock", module.ActiveStrategy.GetOption("p1.meteorain"));
            Assert.Equal("jp_kb_spread", module.ActiveStrategy.GetOption("p2.empty_shadow"));

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "cn_moogle" });
            Assert.Equal("cn_moogle", module.ActiveStrategy.StrategyId);
            Assert.Equal("cn_moogle_hemi", module.ActiveStrategy.GetOption("p1.meteorain"));
            Assert.Equal("cn_lp_spread", module.ActiveStrategy.GetOption("p2.empty_shadow"));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75NaughtGrows_WildChargeTether430SingleAndDouble_Tracks9p5sDurationAndBossDonutOuter40f()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = new EncounterActor { EntityId = 9000UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var party = new[]
            {
                new EncounterActor { EntityId = 101UL, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 94f) },
                new EncounterActor { EntityId = 102UL, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 106f) },
                new EncounterActor { EntityId = 103UL, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(92f, 0f, 100f) },
                new EncounterActor { EntityId = 104UL, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(108f, 0f, 100f), IsDead = true },
                new EncounterActor { EntityId = 105UL, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(95f, 0f, 105f) },
                new EncounterActor { EntityId = 106UL, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(105f, 0f, 105f), IsLocalPlayer = true },
                new EncounterActor { EntityId = 107UL, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(95f, 0f, 95f) },
                new EncounterActor { EntityId = 108UL, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(108f, 0f, 95f) }
            };

            // 1. Boss Donut (49980): Lumina confirmed inner=6f, outer=40f.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 49980u, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 28.0f }, 20.0f);

            // 2. Single Wild Charge: HM 702 lands on Enuo (hostile!) and Tether 430 arrives Player(D4) -> Enuo at same timestamp.
            module.DispatchEventIcon(in boss, 702u, boss.EntityId, 22.49f);
            module.DispatchTethered(in party[7], new ActorTetherEvent { TetherId = 430u, TargetEntityId = boss.EntityId }, 22.49f);

            var viewDonut = new EncounterWorldView
            {
                NowSec = 24.0f,
                Player = party[5],
                PlayerSlot = 5,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = party,
                Actors = [boss, .. party],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewDonut);
            var sinkDonut = new EncounterMechanicSink();
            sinkDonut.BeginFrame(viewDonut.NowSec);
            module.Emit(in viewDonut, sinkDonut);
            var donut = Assert.Single(sinkDonut.Hazards.ToArray(), h => h.Kind == HazardKind.Donut);
            Assert.Equal(40f, donut.Param1, precision: 2);
            Assert.Equal(6f, donut.Param2, precision: 2);

            // At t=31.40s (+8.91s, past old 7.0s expiry, before 49984 at +9.13s), single WC goal & radar MUST still be active!
            var viewSingle = viewDonut with { NowSec = 31.40f };
            module.Update(in viewSingle);
            var sinkSingle = new EncounterMechanicSink();
            sinkSingle.BeginFrame(viewSingle.NowSec);
            module.Emit(in viewSingle, sinkSingle);

            Assert.True(sinkSingle.HasGoal && sinkSingle.GoalIsMandatory);
            Assert.Equal(GoalHintKind.StackOnAlly, sinkSingle.LastGoalHintKind);
            Assert.Equal(party[7].EntityId, sinkSingle.Goal.TargetEntityId);
            Assert.True(sinkSingle.RadarMarkers.Length >= 1);

            // Resolve single WC.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 49984u, TargetEntityId = party[7].EntityId }, 31.62f);

            // 3. Double Wild Charge with H2 dead: HM 701 on Enuo + Tether 430 on H1 (LP1) and D4 (LP2).
            module.DispatchEventIcon(in boss, 701u, boss.EntityId, 60.32f);
            module.DispatchTethered(in party[2], new ActorTetherEvent { TetherId = 430u, TargetEntityId = boss.EntityId }, 60.32f);
            module.DispatchTethered(in party[7], new ActorTetherEvent { TetherId = 430u, TargetEntityId = boss.EntityId }, 60.32f);

            var viewDouble = viewSingle with { NowSec = 65.0f };
            module.Update(in viewDouble);
            var sinkDouble = new EncounterMechanicSink();
            sinkDouble.BeginFrame(viewDouble.NowSec);
            module.Emit(in viewDouble, sinkDouble);

            Assert.Equal(1, sinkDouble.SlotAssignments.Length);
            var spec = sinkDouble.SlotAssignments[0];
            Assert.Equal(SlotAssignmentMode.RoleBalancedPairStack, spec.Mode);
            Assert.Equal((byte)2, spec.SlotCount);
            // Opposite LP (H1) charge is emitted as a delayed Rect hazard (StartSec = end - 0.35f > now + 4s).
            var oppRect = Assert.Single(sinkDouble.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.OwnerEntityId == party[2].EntityId);
            Assert.True(oppRect.StartSec > viewDouble.NowSec + 4.0f, $"Opposite WC Rect must use delayed StartSec, got {oppRect.StartSec:F2} vs now {viewDouble.NowSec:F2}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75DimensionZero_HM719OnEnuo_UsesBossFacingWithTankInFrontOffset()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            // Boss facing roughly East (+X -> FacingRad = +PI/2, NOT hardcoded South (0,1)!).
            var eastFacingRad = MathF.PI * 0.5f;
            var boss = new EncounterActor
            {
                EntityId = 9000UL,
                DataId = OidEnuo,
                IsHostile = true,
                PositionYalms = new Vector3(100f, 0f, 100f),
                FacingRad = eastFacingRad
            };
            var tank = new EncounterActor { EntityId = 101UL, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(103f, 0f, 100f) };
            var dps = new EncounterActor { EntityId = 105UL, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, IsLocalPlayer = true, PositionYalms = new Vector3(108f, 0f, 100f) };

            // FFLogs: HM 719 fires on Enuo (targetEntityId == boss.EntityId).
            module.DispatchEventIcon(in boss, 719u, boss.EntityId, 342.68f);

            // 1. Tank view: corridor oriented East (along boss.FacingRad), front range closer to boss.
            var viewTank = new EncounterWorldView
            {
                NowSec = 343.0f,
                Player = tank,
                PlayerSlot = 0,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = [tank, dps with { IsLocalPlayer = false }],
                Actors = [boss, tank, dps with { IsLocalPlayer = false }],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in viewTank);
            var sinkTank = new EncounterMechanicSink();
            sinkTank.BeginFrame(viewTank.NowSec);
            module.Emit(in viewTank, sinkTank);

            Assert.True(sinkTank.HasGoal && sinkTank.GoalIsMandatory);
            Assert.Equal(GoalHintKind.LineStack, sinkTank.LastGoalHintKind);
            Assert.Equal(GoalKind.SoakCorridor, sinkTank.Goal.Kind);
            Assert.True(MathF.Abs(sinkTank.Goal.TargetFacingRadians - eastFacingRad) < 0.05f,
                $"Dimension Zero must follow boss.FacingRad ({eastFacingRad:F2}), got {sinkTank.Goal.TargetFacingRadians:F2}.");
            Assert.True(sinkTank.Goal.MinRangeYalms <= 2.5f && sinkTank.Goal.CorridorLengthYalms <= 8.0f);

            // 2. DPS view: same East corridor, positioned behind Tank (MinRangeYalms >= 5.5f).
            var viewDps = viewTank with { Player = dps, PlayerSlot = 4 };
            var sinkDps = new EncounterMechanicSink();
            sinkDps.BeginFrame(viewDps.NowSec);
            module.Emit(in viewDps, sinkDps);

            Assert.True(sinkDps.HasGoal && sinkDps.GoalIsMandatory);
            Assert.Equal(GoalKind.SoakCorridor, sinkDps.Goal.Kind);
            Assert.True(MathF.Abs(sinkDps.Goal.TargetFacingRadians - eastFacingRad) < 0.05f);
            Assert.True(sinkDps.Goal.MinRangeYalms >= 5.5f, $"Non-tank must stand behind tank, got MinRangeYalms={sinkDps.Goal.MinRangeYalms:F2}.");

            // 3. Clears only after all 3 hits of 50048.
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 50048u }, 348.12f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 50048u }, 349.50f);
            var sinkAfter2 = new EncounterMechanicSink();
            sinkAfter2.BeginFrame(350.0f);
            module.Emit(in viewDps, sinkAfter2);
            Assert.True(sinkAfter2.HasGoal);

            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 50048u }, 350.92f);
            var sinkAfter3 = new EncounterMechanicSink();
            sinkAfter3.BeginFrame(351.0f);
            module.Emit(in viewDps, sinkAfter3);
            Assert.False(sinkAfter3.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75AddsMechanics_OwnsHM471And50020_EmitsTankBusterHint_AndRefreshesMovingDemonEyeOrigin()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var mt = new EncounterActor { EntityId = 101UL, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(100f, 0f, 95f) };
            var st = new EncounterActor { EntityId = 102UL, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(100f, 0f, 105f) };
            var add1 = new EncounterActor { EntityId = 4001UL, DataId = OidAggressiveShadow, PositionYalms = new Vector3(115f, 0f, 95f) };
            var add2 = new EncounterActor { EntityId = 4002UL, DataId = OidAggressiveShadow, PositionYalms = new Vector3(115f, 0f, 105f) };
            var eyeStart = new EncounterActor { EntityId = 6001UL, DataId = 9020u, PositionYalms = new Vector3(106f, 0f, 95f) };

            module.DispatchCastStarted(in add1, new ActorCastInfo { ActionId = 50021u, TargetEntityId = mt.EntityId, EndSec = 223.2f }, 218.5f);
            module.DispatchCastStarted(in add2, new ActorCastInfo { ActionId = 50021u, TargetEntityId = st.EntityId, EndSec = 223.2f }, 218.5f);
            module.DispatchCastStarted(in eyeStart, new ActorCastInfo { ActionId = 50023u, HasLocation = true, LocationXZ = new Vector2(106f, 95f), EndSec = 223.5f }, 218.5f);

            // Move the eye caster to (112, 95) before Update -> Gaze OriginXZ must refresh to live position!
            var eyeMoved = eyeStart with { PositionYalms = new Vector3(112f, 0f, 95f) };
            var view = new EncounterWorldView
            {
                NowSec = 220.0f,
                Player = mt,
                PlayerSlot = 0,
                Party = [mt, st],
                Actors = [mt, st, add1, add2, eyeMoved],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };
            module.Update(in view);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(view.NowSec);
            module.Emit(in view, sink);

            Assert.True(sink.EngineOwnedHeadmarkerIds.Contains(471u));
            Assert.True(sink.EngineOwnedActionIds.Contains(50020u));
            Assert.True(sink.EngineOwnedTetherIds.Contains(393u));
            Assert.True(sink.EngineOwnedTetherIds.Contains(395u));
            Assert.True(sink.EngineOwnedTetherIds.Contains(396u));

            Assert.True(sink.NextTankBusterInSec.HasValue);
            Assert.True(sink.HasLiveTankBusterTarget(mt.EntityId, view.NowSec));
            Assert.True(sink.HasLiveTankBusterTarget(st.EntityId, view.NowSec));
            Assert.Equal(2, sink.LiveTankBusterTargetIds.Length);

            var gaze = Assert.Single(sink.Gazes.ToArray(), g => g.ActionId == 50023u);
            Assert.True(Vector2.Distance(new Vector2(112f, 95f), gaze.OriginXZ) < 0.05f,
                $"Demon Eye Gaze OriginXZ must refresh to live actor pos (112,95), got {gaze.OriginXZ}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75Strategies_DifferentiatesP1MeteorainJpClockAndP2EmptyShadowJpKbSpread()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            AttachEx75Strategies(module);
            var boss = new EncounterActor { EntityId = 100UL, DataId = OidEnuo, IsHostile = true, PositionYalms = new Vector3(100f, 0f, 100f) };
            var d4 = new EncounterActor { EntityId = 108UL, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, IsLocalPlayer = true, PositionYalms = new Vector3(106f, 0f, 94f) };

            // 1. p1.meteorain: South-boundary orb (100,116) breaks tie CW (D1) under std_cw vs CCW (D2) under jp_clock.
            var southOrb = new EncounterActor { EntityId = 2001UL, DataId = OidVoidSoakSmall, PositionYalms = new Vector3(100f, 0f, 116f) };
            module.DispatchTethered(in southOrb, new ActorTetherEvent { TetherId = 407u, TargetEntityId = boss.EntityId }, 90f);
            var viewOrb = new EncounterWorldView
            {
                NowSec = 91f,
                Player = d4,
                PlayerSlot = 7,
                PrimaryBoss = boss,
                HasPrimaryBoss = true,
                Party = [d4],
                Actors = [boss, d4, southOrb],
                Arena = module.CurrentBounds,
                RunState = module.RunState
            };

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            module.Update(in viewOrb);
            var sinkStd = new EncounterMechanicSink();
            sinkStd.BeginFrame(viewOrb.NowSec);
            module.Emit(in viewOrb, sinkStd);
            var prefStd = sinkStd.SlotAssignments[0].Slots[0].PreferredPosition;

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            var sinkJp = new EncounterMechanicSink();
            sinkJp.BeginFrame(viewOrb.NowSec);
            module.Emit(in viewOrb, sinkJp);
            var prefJp = sinkJp.SlotAssignments[0].Slots[0].PreferredPosition;

            Assert.Equal(PartyPosition.D1, prefStd);
            Assert.Equal(PartyPosition.D2, prefJp);

            // 2. p2.empty_shadow: jp_kb_spread uses tighter 12.5y cone-bait radius vs 14.0y std_spread.
            module.ResetRun();
            module.DispatchEventIcon(in d4, 721u, d4.EntityId, 180f);
            var viewCone = viewOrb with { NowSec = 180.5f, Actors = [boss, d4] };

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "default" });
            module.Update(in viewCone);
            var sinkConeStd = new EncounterMechanicSink();
            sinkConeStd.BeginFrame(viewCone.NowSec);
            module.Emit(in viewCone, sinkConeStd);
            var distStd = Vector2.Distance(new Vector2(100f, 100f), sinkConeStd.SlotAssignments[0].Slots[0].AnchorXZ);

            module.ApplyStrategySelection(new DutyStrategySelection { StrategyId = "game8" });
            var sinkConeJp = new EncounterMechanicSink();
            sinkConeJp.BeginFrame(viewCone.NowSec);
            module.Emit(in viewCone, sinkConeJp);
            var distJp = Vector2.Distance(new Vector2(100f, 100f), sinkConeJp.SlotAssignments[0].Slots[0].AnchorXZ);

            Assert.Equal(14.0f, distStd, precision: 2);
            Assert.Equal(12.5f, distJp, precision: 2);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
