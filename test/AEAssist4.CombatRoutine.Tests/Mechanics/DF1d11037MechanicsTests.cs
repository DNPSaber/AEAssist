using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d_f1d1_1037</c> (The Tam-Tara Deepcroft, Territory 1037, CFC 2):
/// verifies zero Unbounded bounds, dynamic Seal 1/2/3 Void Soulcounter rooms and Galvanth Circle(18),
/// ownership isolation (excluding d24tamtaradeepcrofthard and single-target actions 911/971/988),
/// explicit Lumina SimpleAoe durations/origins (912u 2.5s SourceActor cone, 987u 5.0s SourceActor circle),
/// delayed snapshot semantics, and clean CastFinished/ResetRun teardown.
/// </summary>
public sealed class DF1d11037MechanicsTests
{
    private const uint TerritoryTamTara = 1037u;
    private const uint OidGalvanth = 0x4Cu;
    private const uint OidVoidSoulcounter = 0x237u;

    private const uint AidCondemnation = 912u;
    private const uint AidMindBlast = 987u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong GalvanthEntityId = 0x4000_0100UL;
    private const ulong SoulcounterEntityId = 0x4000_0200UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_df1d11037_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d_f1d1_1037", "scripts", "DF1d11037EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d_f1d1_1037 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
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
        ulong entityId,
        uint dataId,
        Vector2 posXZ,
        float facingRad = 0f,
        float hitboxRadius = 1.95f,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: entityId,
        DataId: dataId,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: facingRad,
        IsMoving: false,
        IsCasting: castActionId is not null,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 25_000u,
        MaxHp: 25_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static CombatFrame BuildFrame(
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader(nowMs, TerritoryTamTara, frameIdx++),
        Player = new PlayerSnapshot(
            ObjectId: SelfPlayerId,
            JobId: JobId.Paladin,
            Level: 16,
            PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
            FacingRadians: 0f,
            CurrentHp: 900u,
            MaxHp: 900u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsDead: false,
            InCombat: true,
            CurrentTargetObjectId: entities.Length > 0 ? entities[0].ObjectId : null)
        {
            Role = JobRole.Tank
        },
        Entities = entities,
        Party = new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Paladin, 16, 900u, 900u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
            }
        },
        Statuses = Array.Empty<StatusSnapshot>(),
        Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule active)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, entities, events);
        active = Assert.IsAssignableFrom<EncounterModule>(script.SyncActiveBoss(in frame));
        var world = tracker.ProcessFrame(in frame, activeModule: active);
        sink.BeginFrame(world.NowSec);
        active.Update(in world);
        active.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void Galvanth_MindBlast_UsesSourceActor_FiveSecondDuration_AndVerifiedCircleBounds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var seq = 1UL;
            var bossPos = new Vector2(-52.765f, -12.789f);
            var wrongCastLoc = new Vector2(-40.0f, -5.0f);
            var entities = new[] { MakeBoss(GalvanthEntityId, OidGalvanth, bossPos, hitboxRadius: 1.95f) };

            // First frame establishes relative clock epoch (world.NowSec == 0f).
            var t0 = Step(script, tracker, sink, 10_000L, ref frameIdx, bossPos + new Vector2(4f, 0f), entities, [], out var active);
            Assert.Equal(ArenaShape.Circle, active.CurrentBounds.Shape);
            Assert.Equal(18f, active.CurrentBounds.HalfWidthOrRadius, precision: 3);
            Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(new Vector2(-49.046f, -13.284f)));

            // Ownership checks: 987u owned; single-target 971/988 and d24 hard IDs excluded.
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidMindBlast));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 971u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 988u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 2402u));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, 2407u));

            // CastStarted with deliberately offset CastLocation must still anchor at boss SourceActor.
            var startEv = new CombatEvent(CombatEventKind.CastStarted, GalvanthEntityId, AidMindBlast, 11_000L, 0, seq++, TargetObjectId: GalvanthEntityId)
            {
                EffectPositionYalms = new Vector3(wrongCastLoc.X, 0f, wrongCastLoc.Y)
            };
            var t1 = Step(script, tracker, sink, 11_000L, ref frameIdx, bossPos + new Vector2(12f, 0f), entities, [startEv], out active);
            Assert.Equal(1, sink.Hazards.Length);
            var h = sink.Hazards[0];
            Assert.Equal(HazardKind.Circle, h.Kind);
            Assert.Equal(9.95f, h.Param1, precision: 2);
            Assert.Equal(bossPos.X, h.Origin.X, precision: 2);
            Assert.Equal(bossPos.Y, h.Origin.Y, precision: 2);
            Assert.Equal(5.0f, h.EndSec - t1, precision: 2);
            Assert.True(h.StartSec >= h.EndSec - 0.5f);
            Assert.Equal(AidMindBlast, sink.HazardMeta[0].ActionId);
            Assert.True(t1 > t0);

            // CastFinished clears hazard cleanly.
            var endEv = new CombatEvent(CombatEventKind.CastFinished, GalvanthEntityId, AidMindBlast, 16_000L, 0, seq++, TargetObjectId: GalvanthEntityId);
            Step(script, tracker, sink, 16_000L, ref frameIdx, bossPos + new Vector2(12f, 0f), entities, [endEv], out active);
            Assert.Equal(0, sink.Hazards.Length);

            script.ResetRun();
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VoidSoulcounter_AllThreeSealRooms_SnapToPlanmapRects_AndEmitCondemnationCone()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            // Verify all three Seal room centers and flow.json orb/pull coordinates resolve without Unbounded.
            var rooms = new[]
            {
                (Boss: new Vector2(3.875f, -16.711f), Orb: new Vector2(-8.116f, -15.95f), Center: new Vector2(-5.59f, -16.26f), Rot: 0f, HL: 10f),
                (Boss: new Vector2(-15.157f, 29.518f), Orb: new Vector2(-22.784f, 20.482f), Center: new Vector2(-22.18f, 22.93f), Rot: -0.94f, HL: 10f),
                (Boss: new Vector2(-100.7f, 13.661f), Orb: new Vector2(-89.734f, 13.924f), Center: new Vector2(-92.84f, 9.15f), Rot: -1.05f, HL: 12f)
            };

            foreach (var r in rooms)
            {
                script.ResetRun();
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();
                var frameIdx = 1UL;
                var entities = new[] { MakeBoss(SoulcounterEntityId, OidVoidSoulcounter, r.Boss, facingRad: 0.5f, hitboxRadius: 1.0f) };

                Step(script, tracker, sink, 20_000L, ref frameIdx, r.Orb, entities, [], out var active);
                Assert.Equal(ArenaShape.Rect, active.CurrentBounds.Shape);
                Assert.Equal(r.Center.X, active.CurrentBounds.CenterXZ.X, precision: 2);
                Assert.Equal(r.Center.Y, active.CurrentBounds.CenterXZ.Y, precision: 2);
                Assert.Equal(11f, active.CurrentBounds.HalfWidthOrRadius, precision: 2);
                Assert.Equal(r.HL, active.CurrentBounds.HalfLength, precision: 2);
                Assert.Equal(r.Rot, active.CurrentBounds.RotationRad, precision: 2);
                var bounds = active.CurrentBounds.ToArenaBounds();
                Assert.True(bounds.ContainsRawPoint(r.Boss));
                Assert.True(bounds.ContainsRawPoint(r.Orb));
            }

            // Condemnation 912u: 2.5s duration, 7.0y 90-degree cone anchored at SourceActor (ignores wrong CastLocation).
            script.ResetRun();
            var tracker2 = new EncounterWorldTracker();
            var sink2 = new EncounterMechanicSink();
            var frameIdx2 = 1UL;
            var seq2 = 1UL;
            var scPos = new Vector2(-15.157f, 29.518f);
            var scEntities = new[] { MakeBoss(SoulcounterEntityId, OidVoidSoulcounter, scPos, facingRad: 0f, hitboxRadius: 1.0f) };

            Step(script, tracker2, sink2, 30_000L, ref frameIdx2, new Vector2(-22.784f, 20.482f), scEntities, [], out _);
            Assert.True(ContainsId(sink2.EngineOwnedActionIds, AidCondemnation));
            Assert.False(ContainsId(sink2.EngineOwnedActionIds, 911u));
            Assert.False(ContainsId(sink2.EngineOwnedActionIds, 2389u));
            Assert.False(ContainsId(sink2.EngineOwnedActionIds, 2396u));

            var castStart = new CombatEvent(CombatEventKind.CastStarted, SoulcounterEntityId, AidCondemnation, 31_000L, 0, seq2++, TargetObjectId: SoulcounterEntityId)
            {
                EffectPositionYalms = new Vector3(0f, 0f, 0f)
            };
            var tCast = Step(script, tracker2, sink2, 31_000L, ref frameIdx2, new Vector2(-22.784f, 20.482f), scEntities, [castStart], out _);
            Assert.Equal(1, sink2.Hazards.Length);
            var cone = sink2.Hazards[0];
            Assert.Equal(HazardKind.Cone, cone.Kind);
            Assert.Equal(7.0f, cone.Param1, precision: 2);
            Assert.Equal(MathF.PI / 4f, cone.Param2, precision: 3);
            Assert.Equal(scPos.X, cone.Origin.X, precision: 2);
            Assert.Equal(scPos.Y, cone.Origin.Y, precision: 2);
            Assert.Equal(2.5f, cone.EndSec - tCast, precision: 2);
            Assert.True(cone.StartSec >= cone.EndSec - 0.5f);
            Assert.Equal(AidCondemnation, sink2.HazardMeta[0].ActionId);

            // CastCancelled clears cone cleanly.
            var cancelEv = new CombatEvent(CombatEventKind.CastCancelled, SoulcounterEntityId, AidCondemnation, 32_000L, 0, seq2++, TargetObjectId: SoulcounterEntityId);
            Step(script, tracker2, sink2, 32_000L, ref frameIdx2, new Vector2(-22.784f, 20.482f), scEntities, [cancelEv], out _);
            Assert.Equal(0, sink2.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
