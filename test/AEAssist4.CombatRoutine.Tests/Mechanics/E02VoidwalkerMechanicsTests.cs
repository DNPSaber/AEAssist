using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>e02voidwalker</c> (Eden's Gate: Descent / E2N, Territory 850, CFC 684):
/// verifies three-bucket ownership, zero E2S ID contamination, 6.0s immediate stack/spread windows,
/// Empty Hate knockback bound to 15942 (6.0s), immediate and delayed Shadoweye gaze,
/// delayed Spell-in-Waiting stack/spread countdown activation, and clean ResetRun state clearing.
/// </summary>
public sealed class E02VoidwalkerMechanicsTests
{
    private const uint TerritoryE2N = 850u;
    private const uint OidBoss = 0x290Cu;
    private const uint OidHandOfErebos = 0x290Eu;

    private const uint AidDoomvoidGuillotine = 15931u;
    private const uint AidDoomvoidSlicer = 15932u;
    private const uint AidNyxAttack = 15933u;
    private const uint AidSpellInWaiting = 15934u;
    private const uint AidUnholyDarknessCast = 15935u;
    private const uint AidUnholyDarknessResolve = 15936u;
    private const uint AidUnholyDarknessDelayed = 15937u;
    private const uint AidDarkFireCast = 15938u;
    private const uint AidDarkFireResolve = 15939u;
    private const uint AidDarkFireDelayed = 15940u;
    private const uint AidEmptyHateShell = 15941u;
    private const uint AidEmptyHateKnockback = 15942u;
    private const uint AidPunishingRay = 15943u;
    private const uint AidShadowflameA = 15949u;
    private const uint AidShadowflameB = 15950u;
    private const uint AidEntropyResolve = 15982u;
    private const uint AidShadoweyeCast = 16566u;
    private const uint AidShadoweyeResolve = 16567u;
    private const uint AidShadoweyeDelayed = 16568u;

    private const uint IconUnholyDarkness = 62u;
    private const uint IconDarkFire = 76u;
    private const uint IconShadoweye = 179u;
    private const uint IconDelayedUnholyDarkness = 180u;
    private const uint IconDelayedDarkFire = 181u;
    private const uint IconDelayedShadoweye = 183u;
    private const uint IconDelayedResolveCountdown = 184u;

    private const uint TetherHandOfErebos = 92u;

    private const uint SidDelayedUnholyDarkness = 1809u;
    private const uint SidDelayedDarkFire = 1810u;
    private const uint SidDelayedShadoweye = 1812u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong Ally2Id = 0x1000_0003UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HandEntityId = 0x4000_0200UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_e02voidwalker_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "e02voidwalker", "scripts", "E02voidwalkerEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"e02voidwalker script compile failed: {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static bool ContainsId(ReadOnlySpan<uint> span, uint target)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == target)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeBoss() => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(100f, 0f, 100f),
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 5_000_000u,
        MaxHp: 5_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static EntitySnapshot MakeHand(Vector2 posXZ, float facingRad, bool isCasting, uint? castActionId, long? castRemainingMs) => new(
        ObjectId: HandEntityId,
        DataId: OidHandOfErebos,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 2f,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: false,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryE2N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 150_000u,
                MaxHp: 150_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: BossEntityId)
            {
                Role = JobRole.Tank
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(106f, 0f, 100f)
                },
                new(2, Ally2Id, JobId.Dragoon, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(94f, 0f, 104f)
                }
            },
            Statuses = statuses,
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnedIds_MatchVerifiedE2N_AndExcludeSavageIds()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            var bounds = module.CurrentBounds.ToArenaBounds();
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(new Vector2(100f, 100f), bounds.Center);
            Assert.Equal(15f, bounds.Param1, 2);
            Assert.Equal(20f, bounds.Param2, 2);

            uint[] expectedActions =
            [
                AidDoomvoidGuillotine,
                AidDoomvoidSlicer,
                AidSpellInWaiting,
                AidUnholyDarknessCast,
                AidUnholyDarknessResolve,
                AidUnholyDarknessDelayed,
                AidDarkFireCast,
                AidDarkFireResolve,
                AidDarkFireDelayed,
                AidEmptyHateKnockback,
                AidShadowflameA,
                AidShadowflameB,
                AidEntropyResolve,
                AidShadoweyeCast,
                AidShadoweyeResolve,
                AidShadoweyeDelayed
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            // Unverified/auto-ignored IDs and empty-hate 0-dmg shell must not be forcibly owned.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidPunishingRay));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidNyxAttack));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidEmptyHateShell));

            // Strictly zero E2S Savage ID contamination.
            for (var sid = 15951u; sid <= 15980u; sid++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, sid), $"E2S ID {sid} leaked into E2N script");
            for (var sid = 15983u; sid <= 15988u; sid++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, sid), $"E2S ID {sid} leaked into E2N script");
            for (var sid = 16563u; sid <= 16565u; sid++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, sid), $"E2S ID {sid} leaked into E2N script");

            uint[] expectedIcons =
            [
                IconUnholyDarkness,
                IconDarkFire,
                IconShadoweye,
                IconDelayedUnholyDarkness,
                IconDelayedDarkFire,
                IconDelayedShadoweye,
                IconDelayedResolveCountdown
            ];
            for (var i = 0; i < expectedIcons.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, expectedIcons[i]), $"Missing owned HeadmarkerId {expectedIcons[i]}");

            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherHandOfErebos));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ImmediateSpreadAndStack_CoverObservedSixSecondWindow_AndClearOnResolve()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Anchor relative epoch at 0s.
            Step(module, tracker, sink, 40_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            // Immediate Dark Fire III icon 76 on Ally1 (observed delta 5.87s before 15939).
            Step(module, tracker, sink, 42_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconDarkFire, 42_000L, 0, seq++, TargetObjectId: Ally1Id)
            ]);

            // At +5.80s (would have expired under old 5.0s duration!), spread hazard must still be active with delayed snapshot.
            var nowSpread = Step(module, tracker, sink, 47_800L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidDarkFireResolve, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - nowSpread <= 0.5f);

            // Resolve 15939 clears spread immediately.
            Step(module, tracker, sink, 47_960L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDarkFireResolve, 47_960L, 0, seq++, TargetObjectId: Ally1Id)
            ]);
            Assert.Equal(0, sink.Hazards.Length);

            // Immediate Unholy Darkness icon 62 on Ally1 (observed delta 5.86s before 15936).
            Step(module, tracker, sink, 50_240L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconUnholyDarkness, 50_240L, 0, seq++, TargetObjectId: Ally1Id)
            ]);

            Step(module, tracker, sink, 56_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(106f, 100f), sink.Goal.TargetPosition);
            Assert.True(sink.Goal.IsPartyStack);

            // Resolve 15936 clears stack goal.
            Step(module, tracker, sink, 56_100L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidUnholyDarknessResolve, 56_100L, 0, seq++, TargetObjectId: Ally1Id)
            ]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void EmptyHate_KnockbackBoundTo15942_StaysActivePastShell_AndClearsOnFinish()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var handPos = new Vector2(100f, 100f);
            var facingWest = -MathF.PI * 0.5f;

            Step(module, tracker, sink, 140_000L, ref frameIdx, new Vector2(110f, 100f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 147_870L, ref frameIdx, new Vector2(110f, 100f),
                [MakeBoss(), MakeHand(handPos, facingWest, true, AidEmptyHateKnockback, 6_000L)],
                Array.Empty<StatusSnapshot>(),
                [
                    new CombatEvent(CombatEventKind.Tether, BossEntityId, TetherHandOfErebos, 147_780L, 0, seq++, TargetObjectId: HandEntityId),
                    new CombatEvent(CombatEventKind.CastStarted, HandEntityId, AidEmptyHateKnockback, 147_870L, 0, seq++, TargetObjectId: HandEntityId)
                ]);

            // At 153.40s, the old 5.5s shell (15941) already ended, but real knockback 15942 is still active until 153.86s.
            Step(module, tracker, sink, 153_400L, ref frameIdx, new Vector2(110f, 100f),
                [MakeBoss(), MakeHand(handPos, facingWest, true, AidEmptyHateKnockback, 460L)],
                Array.Empty<StatusSnapshot>(),
                [
                    new CombatEvent(CombatEventKind.CastFinished, HandEntityId, AidEmptyHateShell, 153_360L, 0, seq++, TargetObjectId: HandEntityId)
                ]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidEmptyHateKnockback, sink.Knockbacks[0].ActionId);
            Assert.Equal(25f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.False(sink.Knockbacks[0].IsRadial);

            // Real CastFinished clears knockback.
            Step(module, tracker, sink, 153_860L, ref frameIdx, new Vector2(110f, 100f),
                [MakeBoss(), MakeHand(handPos, facingWest, false, null, null)],
                Array.Empty<StatusSnapshot>(),
                [
                    new CombatEvent(CombatEventKind.CastFinished, HandEntityId, AidEmptyHateKnockback, 153_860L, 0, seq++, TargetObjectId: HandEntityId)
                ]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Shadoweye_ImmediateAndDelayedGaze_ActivateInWindow_AndClearAfterResolve()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            Step(module, tracker, sink, 230_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            // Immediate Shadoweye icon 179 on Ally1 emits gaze immediately.
            Step(module, tracker, sink, 233_830L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconShadoweye, 233_830L, 0, seq++, TargetObjectId: Ally1Id)
            ]);
            Assert.Equal(1, sink.Gazes.Length);
            Assert.Equal(AidShadoweyeResolve, sink.Gazes[0].ActionId);
            Assert.Equal(Ally1Id, sink.Gazes[0].SourceEntityId);
            Assert.Equal(new Vector2(106f, 100f), sink.Gazes[0].OriginXZ);

            // Resolve 16567 and advance past 0.25s post-cast grace.
            Step(module, tracker, sink, 239_690L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidShadoweyeResolve, 239_690L, 0, seq++, TargetObjectId: Ally1Id)
            ]);
            Step(module, tracker, sink, 240_100L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Gazes.Length);

            // Delayed Shadoweye status 1812 (20.96s) on Ally2 must NOT emit gaze early.
            Step(module, tracker, sink, 254_460L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()],
                [new StatusSnapshot(Ally2Id, SidDelayedShadoweye, BossEntityId, 20_960L, 0)],
                [new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, SidDelayedShadoweye, 254_460L, 0, seq++, TargetObjectId: Ally2Id)]);
            Assert.Equal(0, sink.Gazes.Length);

            // Inside final 6.0s countdown window (~5.5s left), gaze must activate on Ally2.
            Step(module, tracker, sink, 270_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()],
                [new StatusSnapshot(Ally2Id, SidDelayedShadoweye, BossEntityId, 5_420L, 0)],
                Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Gazes.Length);
            Assert.Equal(Ally2Id, sink.Gazes[0].SourceEntityId);
            Assert.Equal(new Vector2(94f, 104f), sink.Gazes[0].OriginXZ);

            // Self-targeted immediate Shadoweye icon 179 must not emit a self-gaze constraint.
            Step(module, tracker, sink, 276_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidShadoweyeResolve, 275_530L, 0, seq++, TargetObjectId: Ally2Id),
                new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconShadoweye, 276_000L, 0, seq++, TargetObjectId: SelfPlayerId)
            ]);
            Assert.Equal(0, sink.Gazes.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SpellInWaiting_DelayedStackAndSpread_ActivateInCountdown_AndResetCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            Step(module, tracker, sink, 100_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            // Apply delayed Dark Fire III (1810, 24s) on Ally1 and delayed Unholy Darkness (1809, 10s) on Ally2.
            Step(module, tracker, sink, 111_520L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()],
                [
                    new StatusSnapshot(Ally1Id, SidDelayedDarkFire, BossEntityId, 24_000L, 0),
                    new StatusSnapshot(Ally2Id, SidDelayedUnholyDarkness, BossEntityId, 10_000L, 0)
                ],
                [
                    new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, SidDelayedDarkFire, 111_520L, 0, seq++, TargetObjectId: Ally1Id),
                    new CombatEvent(CombatEventKind.StatusApplied, BossEntityId, SidDelayedUnholyDarkness, 111_520L, 0, seq++, TargetObjectId: Ally2Id)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);

            // At 116.0s (Ally2 stack 5.5s left, Ally1 spread 19.5s left): only stack is active.
            // EncounterMechanicSink requires a 0.2s confirmation window before setting Goal.IsPartyStack = true.
            Step(module, tracker, sink, 116_000L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Assert.Equal(new Vector2(94f, 104f), sink.Goal.TargetPosition);
            Assert.Equal(0, sink.Hazards.Length);

            Step(module, tracker, sink, 116_250L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.IsPartyStack);
            Assert.Equal(new Vector2(94f, 104f), sink.Goal.TargetPosition);
            Assert.Equal(0, sink.Hazards.Length);

            // Resolve Ally2 stack (15936) clears stack without wiping Ally1 future spread.
            Step(module, tracker, sink, 121_550L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidUnholyDarknessResolve, 121_550L, 0, seq++, TargetObjectId: Ally2Id)
            ]);
            Assert.False(sink.HasGoal);

            // At 135.25s (Ally1 spread ~0.27s left): 8y spread circle is active with delayed snapshot.
            var nowSpread = Step(module, tracker, sink, 135_250L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(8f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidDarkFireResolve, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - nowSpread <= 0.5f);

            // ResetRun clears all lingering state.
            module.ResetRun();
            Step(module, tracker, sink, 135_300L, ref frameIdx, new Vector2(100f, 104f), [MakeBoss()], Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Gazes.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
