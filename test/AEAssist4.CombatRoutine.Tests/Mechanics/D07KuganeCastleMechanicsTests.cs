using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d07kuganecastle (Kugane Castle, Territory 662 / CFC 262):
/// all 3 bosses bounded and matching planmap.lgb, explicit Lumina durations (incl. 10s 7830u/9465u,
/// 3.5s 7849u charge), SourceActor origins, newly added no-Omen 7838u (42x5y) rect,
/// FFLogs-verified HM 62u/95u ownership, 7850u left to AutoHazardSensor, and zero t05yojimbo leaks.
/// </summary>
public sealed class D07KuganeCastleMechanicsTests
{
    private const uint TerritoryKugane = 662u;

    private const uint OidZuikoMaru = 0x1A74u;
    private const uint OidDojunMaru = 0x1A76u;
    private const uint OidYojimboDungeon = 0x1A78u;

    private const uint AidZuikoSweep = 7826u;
    private const uint AidZuikoRelease = 7827u;
    private const uint AidZuikoHelmStack = 7828u;
    private const uint AidZuikoHarakiri1 = 7830u;
    private const uint AidZuikoHarakiri2 = 9465u;
    private const uint AidDojunShuriken1 = 7832u;
    private const uint AidDojunLightningClear = 7836u;
    private const uint AidDojunFloorFlip = 7838u;
    private const uint AidDojunHarakiri = 7839u;
    private const uint AidDojunShuriken2 = 7840u;
    private const uint AidYojimboIai = 7842u;
    private const uint AidYojimboMultiIai = 7843u;
    private const uint AidYojimboZanmato = 7844u;
    private const uint AidYojimboCharge1 = 7847u;
    private const uint AidYojimboCharge2 = 7849u;
    private const uint AidYojimboLifeIsShortAuto = 7850u;
    private const uint AidYojimboDragonFire = 7851u;

    private const uint IconZuikoStack = 62u;
    private const uint IconDojunLightning = 95u;

    // Kugane Ohashi trial (t05yojimbo, Territory 806) IDs that must never leak.
    private static readonly uint[] TrialActionIds = [14376u, 14382u, 14386u, 14397u, 14400u, 14403u, 14404u];

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private static ulong _eventSeq = 1UL;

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

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_kugane_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d07kuganecastle", "scripts", "D07kuganecastleEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Kugane Castle script compile failed: {loaded.ErrorSummary}");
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

    private static CombatEvent MakeEvent(CombatEventKind kind, long nowMs, ulong actorId, ulong targetId, uint actionId, ushort ordinal, Vector3? effectPos = null) =>
        new(kind, actorId, actionId, nowMs, ordinal, _eventSeq++, targetId) { EffectPositionYalms = effectPos };

    private static CombatFrame BuildFrame(long nowMs, ref ulong frameIdx, Vector2 playerXZ, EntitySnapshot[] entities, CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(1, SelfPlayerId, JobId.Paladin, 70, 40_000u, 40_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f }
        };
        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 70,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            40_000u, 40_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryKugane, frameIdx++),
            player,
            new CurrentTargetSnapshot(BossEntityId),
            party,
            entities,
            Array.Empty<StatusSnapshot>(),
            null,
            Array.Empty<ActionStateSnapshot>(),
            default,
            default,
            batch,
            default,
            default,
            default);
    }

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        out EncounterModule activeModule)
    {
        var frame = BuildFrame(nowMs, ref frameIdx, playerXZ, entities, events);
        activeModule = script.SyncActiveBoss(in frame)!;
        Assert.NotNull(activeModule);
        var world = tracker.ProcessFrame(in frame, activeModule);
        sink.BeginFrame(world.NowSec);
        activeModule.Update(in world);
        activeModule.Emit(in world, sink);
        return world.NowSec;
    }

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, Vector2 xz, uint castActionId = 0u, long castRemainingMs = 0L, Vector3? castLocation = null) =>
        new(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 2f, 0f,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            true, true, false, true, 100_000u, 100_000u, 10_000u, 10_000u, BossEntityId)
        {
            CastLocation = castLocation
        };

    [Fact]
    public void AllThreeBosses_HaveBoundedArenas_AndNoTrialLeaks()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(3, multi.BossStageCount);
            Assert.Equal(TerritoryKugane, multi.TerritoryId);

            (uint oid, Vector2 center, ArenaShape shape)[] bosses =
            [
                (OidZuikoMaru, new Vector2(-130f, 0f), ArenaShape.Circle),
                (OidDojunMaru, new Vector2(280f, 50f), ArenaShape.Rect),
                (OidYojimboDungeon, new Vector2(280f, 359.3f), ArenaShape.ComplexPolygon),
            ];

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var nowMs = 1_000L;
            foreach (var b in bosses)
            {
                multi.ResetRun();
                tracker.Reset();
                Step(multi, tracker, sink, nowMs, ref frameIdx, b.center, [MakeEnemy(BossEntityId, b.oid, b.center)], Array.Empty<CombatEvent>(), out var active);
                Assert.Equal(b.shape, active.DefaultBounds.Shape);
                Assert.True(active.CurrentBounds.ToArenaBounds().ContainsRawPoint(b.center));
                foreach (var bad in TrialActionIds)
                    Assert.False(ContainsId(sink.EngineOwnedActionIds, bad), $"t05yojimbo action {bad} must not leak into d07kuganecastle");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Zuiko_Dojun_And_Yojimbo_DurationsOriginsHeadmarkersAndBlindSpot()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Boss 1: Zuiko-maru 7830u (10.0s SourceActor), HM 62u suppressed for 7828u.
            var b1Pos = new Vector2(-130f, 0f);
            var zuiko = MakeEnemy(BossEntityId, OidZuikoMaru, b1Pos);
            var evHara = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidZuikoHarakiri1, 0, new Vector3(-118f, 0f, 12f));
            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, b1Pos, [zuiko], [evHara], out var b1Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuikoSweep));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuikoRelease));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuikoHelmStack));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuikoHarakiri1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidZuikoHarakiri2));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconZuikoStack));

            var foundHara = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidZuikoHarakiri1)
                {
                    foundHara = true;
                    Assert.Equal(20f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(b1Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b1Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 9.5f, 10.5f);
                }
            }
            Assert.True(foundHara, "7830u must emit from SourceActor with 10.0s duration");
            b1Mod.ResetRun();

            // Boss 2: Dojun-maru new no-Omen 7838u (42x5y rect, 3.0s SourceActor) + HM 95u.
            multi.ResetRun();
            tracker.Reset();
            var b2Pos = new Vector2(280f, 50f);
            var dojun = MakeEnemy(BossEntityId, OidDojunMaru, b2Pos);
            var evFlip = MakeEvent(CombatEventKind.CastStarted, 3_000L, BossEntityId, BossEntityId, AidDojunFloorFlip, 0, new Vector3(290f, 0f, 60f));
            nowSec = Step(multi, tracker, sink, 3_000L, ref frameIdx, b2Pos, [dojun], [evFlip], out var b2Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDojunShuriken1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDojunShuriken2));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDojunLightningClear));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDojunFloorFlip));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidDojunHarakiri));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDojunLightning));

            var foundFlip = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidDojunFloorFlip)
                {
                    foundFlip = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.Equal(42f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(5f, sink.Hazards[i].Param2, 2);
                    Assert.Equal(b2Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b2Pos.Y, sink.Hazards[i].Origin.Y, 1);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 2.5f, 3.3f);
                }
            }
            Assert.True(foundFlip, "7838u no-Omen rect must emit 42x5y from SourceActor with 3.0s duration");
            b2Mod.ResetRun();

            // Boss 3: Yojimbo 7849u charge (3.5s), 7850u left unowned on AutoHazardSensor, ResetRun clears.
            multi.ResetRun();
            tracker.Reset();
            var b3Pos = new Vector2(280f, 359.3f);
            var yojimbo = MakeEnemy(BossEntityId, OidYojimboDungeon, b3Pos);
            var evCharge = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidYojimboCharge2, 0, new Vector3(280f, 0f, 370f));
            nowSec = Step(multi, tracker, sink, 5_000L, ref frameIdx, b3Pos, [yojimbo], [evCharge], out var b3Mod);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidYojimboIai));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidYojimboMultiIai));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidYojimboZanmato));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidYojimboCharge1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidYojimboCharge2));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidYojimboDragonFire));
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidYojimboLifeIsShortAuto), "7850u (Omen 1) must stay on AutoHazardSensor");

            var foundCharge = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidYojimboCharge2)
                {
                    foundCharge = true;
                    Assert.Equal(HazardKind.Rect, sink.Hazards[i].Kind);
                    Assert.InRange(sink.Hazards[i].EndSec - nowSec, 3.0f, 3.8f);
                }
            }
            Assert.True(foundCharge, "7849u charge rect must emit with 3.5s duration");

            b3Mod.ResetRun();
            Step(multi, tracker, sink, 6_000L, ref frameIdx, b3Pos, [yojimbo], Array.Empty<CombatEvent>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
