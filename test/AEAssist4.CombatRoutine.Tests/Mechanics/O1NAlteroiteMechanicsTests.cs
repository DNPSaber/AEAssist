using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>o1nalteroite</c> (Deltascape V1.0 / O1N, Territory 691, CFC 252):
/// verifies Circle(0,0,20f) arena bounds (3/3 FFLogs maxR=19.47..19.49), three-bucket ownership
/// (including Tether 21 and zero O1S ID contamination), Flame 9173 left unowned for AutoHazardSensor,
/// Clamp 9186 corrected to 9x5y Rect/3.0s, HM 108/62 raised to 6.5s with 0.2s stack confirmation,
/// Downburst 7896->7898 radial knockback (~13y), and ResetRun cleanup.
/// </summary>
public sealed class O1NAlteroiteMechanicsTests
{
    private const uint TerritoryO1N = 691u;
    private const uint OidBoss = 0x1A6Fu;

    private const uint AidDownburstCast = 7896u;
    private const uint AidDownburstCenterHit = 7897u;
    private const uint AidDownburstKnockbackHit = 7898u;
    private const uint AidFlameAuto = 9173u;
    private const uint AidTwinBoltCast = 9175u;
    private const uint AidTwinBoltHit = 9176u;
    private const uint AidLevinboltCast = 9177u;
    private const uint AidLevinboltHit = 9178u;
    private const uint AidCharybdis = 9179u;
    private const uint AidRoar = 9180u;
    private const uint AidBlaze = 9185u;
    private const uint AidClamp = 9186u;

    private const uint IconBlaze = 62u;
    private const uint IconLevinbolt = 108u;
    private const uint TetherTwinBolt = 21u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o1nalteroite_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o1nalteroite", "scripts", "O1nalteroiteEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o1nalteroite script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(
        Vector2 posXZ,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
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

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot boss,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO1N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.DarkKnight,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 120_000u,
                MaxHp: 120_000u,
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
            Entities = new EntitySnapshot[] { boss },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.DarkKnight, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnedIds_AndBounds_MatchVerifiedO1N_AndExcludeO1S()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Circle, bounds.Kind);
            Assert.Equal(Vector2.Zero, bounds.Center);
            Assert.Equal(20f, bounds.Param1, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(19.4f, 0f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(15f, 15f))); // Outside circle r=20 (r=21.2)

            uint[] expectedActions =
            [
                AidDownburstCast, AidDownburstCenterHit, AidDownburstKnockbackHit,
                AidTwinBoltCast, AidTwinBoltHit, AidLevinboltCast, AidLevinboltHit,
                AidCharybdis, AidRoar, AidBlaze, AidClamp,
                9174u, 9181u, 9182u, 9183u, 9184u, 9603u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            // Clean Omen=1 Flame 9173 intentionally left to AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidFlameAuto));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconBlaze));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconLevinbolt));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherTwinBolt));

            // Strictly zero O1S Savage ID contamination.
            uint[] o1sIds = [7887u, 7888u, 7891u, 7892u, 7894u, 7895u, 7900u, 7901u, 7902u];
            for (var i = 0; i < o1sIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, o1sIds[i]), $"O1S ID {o1sIds[i]} leaked into O1N script");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Clamp_Emits9x5RectAnd20yKnockback_AndTwinBoltDoesNotEmitFake5yCircle()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Verify blueprint geometry and duration for Clamp 9186.
            var actions = module.Blueprint.Actions;
            var foundClamp = false;
            for (var i = 0; i < actions.Count; i++)
            {
                if (actions[i].ActionId == AidClamp)
                {
                    Assert.Equal(HazardShape.Rect, actions[i].Shape);
                    Assert.Equal(9f, actions[i].Param1, 2);
                    Assert.Equal(5f, actions[i].Param2, 2);
                    Assert.Equal(3.0f, actions[i].DefaultDurationSec, 2);
                    foundClamp = true;
                }
                Assert.NotEqual(AidTwinBoltHit, actions[i].ActionId);
            }
            Assert.True(foundClamp);

            Step(module, tracker, sink, 80_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 84_750L, ref frameIdx, new Vector2(0f, 6f), new Vector2(8f, 0f),
                MakeBoss(Vector2.Zero, isCasting: true, castActionId: AidClamp, castRemainingMs: 3_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidClamp, 84_750L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(9f, sink.Hazards[0].Param1, 2);
            Assert.Equal(5f, sink.Hazards[0].Param2, 2);
            Assert.Equal(AidClamp, sink.HazardMeta[0].ActionId);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(20f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.False(sink.Knockbacks[0].IsRadial);
            Assert.True(sink.Knockbacks[0].StopAtWall);

            Step(module, tracker, sink, 87_750L, ref frameIdx, new Vector2(0f, 6f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidClamp, 87_750L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LevinboltAndBlaze_CoverSixSecondWindows_WithConfirmationHysteresis()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            Step(module, tracker, sink, 100_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());

            // HM 108 Levinbolt delta = 6.23s (old 5.0s expired early!).
            Step(module, tracker, sink, 107_080L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconLevinbolt, 107_080L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            var nowSpread = Step(module, tracker, sink, 113_250L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(6f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidLevinboltHit, sink.HazardMeta[0].ActionId);
            Assert.True(sink.Hazards[0].EndSec - nowSpread <= 0.5f);

            Step(module, tracker, sink, 113_310L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidLevinboltHit, 113_310L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.Equal(0, sink.Hazards.Length);

            // HM 62 Blaze stack stays active through 6.28s damage window with 0.2s confirmation hysteresis.
            Step(module, tracker, sink, 114_200L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconBlaze, 114_200L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);

            Step(module, tracker, sink, 120_400L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.IsPartyStack);
            Assert.Equal(new Vector2(10f, 0f), sink.Goal.TargetPosition);

            Step(module, tracker, sink, 120_500L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidBlaze, 120_500L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Downburst_Emits13yRadialKnockbackUntil7898_AndResetClears()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            Step(module, tracker, sink, 150_000L, ref frameIdx, new Vector2(-6f, -1f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 151_220L, ref frameIdx, new Vector2(-6f, -1f), new Vector2(8f, 0f),
                MakeBoss(Vector2.Zero, isCasting: true, castActionId: AidDownburstCast, castRemainingMs: 5_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDownburstCast, 151_220L, 0, seq++, TargetObjectId: BossEntityId)
                ]);

            // At 156.5s (past 5.0s cast 7896 finish, before 7898 resolves at 157.39s), knockback must remain active.
            Step(module, tracker, sink, 156_500L, ref frameIdx, new Vector2(-6f, -1f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidDownburstCast, 156_190L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidDownburstKnockbackHit, sink.Knockbacks[0].ActionId);
            Assert.Equal(Vector2.Zero, sink.Knockbacks[0].OriginXZ);
            Assert.Equal(13f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.True(sink.Knockbacks[0].IsRadial);
            Assert.True(sink.Knockbacks[0].StopAtWall);

            Step(module, tracker, sink, 157_390L, ref frameIdx, new Vector2(-6f, -1f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidDownburstKnockbackHit, 157_390L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(0, sink.Knockbacks.Length);

            // Re-trigger and verify ResetRun clears cleanly.
            Step(module, tracker, sink, 160_000L, ref frameIdx, new Vector2(-6f, -1f), new Vector2(8f, 0f),
                MakeBoss(Vector2.Zero, isCasting: true, castActionId: AidDownburstCast, castRemainingMs: 5_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDownburstCast, 160_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.Equal(1, sink.Knockbacks.Length);

            module.ResetRun();
            Step(module, tracker, sink, 160_100L, ref frameIdx, new Vector2(-6f, -1f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Knockbacks.Length);
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
