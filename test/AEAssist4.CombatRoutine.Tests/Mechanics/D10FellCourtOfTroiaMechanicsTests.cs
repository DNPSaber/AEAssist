using System;
using System.IO;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression tests for d10fell_court_of_troia (The Fell Court of Troia, Territory 1070 / CFC 869):
/// bounded non-overlapping arenas across all 7 stages (4 trash + 3 bosses),
/// Boss 1 Evil Dreamers (HM 311, 29622 18y enlarged AoE, UniteMare3 delayed snapshot &amp; dead-actor gate),
/// Boss 2 Beatrice (HM 317/139/218 ownership, 29822 SourceActor cone, 31207 donut, 31208 stack, 3364 cleanse),
/// Boss 3 Scarmiglione (HM 353/343/161 ownership, MapEffect wall removal + VacuumWave knockback safe walls,
/// RottenRampage wall protection attribution, CorruptorsPitch 8.1s raidwide hint, and ResetRun cleanup).
/// </summary>
public sealed class D10FellCourtOfTroiaMechanicsTests
{
    private const uint TerritoryTroia = 1070u;

    private const uint OidScavanger = 0x397Du;
    private const uint OidEvilDreamer1 = 0x3988u;
    private const uint OidEvilDreamer3 = 0x3968u;
    private const uint OidFootman = 0x399Eu;
    private const uint OidBishop = 0x3983u;
    private const uint OidBeatrice = 0x396Du;
    private const uint OidButler = 0x3986u;
    private const uint OidScarmiglione = 0x39C5u;
    private const uint OidSafewallHitbox = 0x39C8u;

    private const uint AidUniteMare1 = 29621u;
    private const uint AidUniteMare2 = 29622u;
    private const uint AidVoidGravityB1 = 29626u;
    private const uint AidUniteMare3 = 29628u;
    private const uint AidVoidShake = 29822u;
    private const uint AidVoidNail = 29823u;
    private const uint AidSilentSlash = 29824u;
    private const uint AidVoidRing = 31207u;
    private const uint AidVoidPressure = 31208u;
    private const uint AidRottenRampageSpread = 30233u;
    private const uint AidVacuumWave = 30236u;
    private const uint AidVoidVortex1 = 30243u;
    private const uint AidCorruptorsPitchVisual = 30245u;
    private const uint AidCorruptorsPitchResolve = 30249u;
    private const uint AidVoidVortex2 = 30254u;
    private const uint AidBlightedSweep = 30261u;
    private const uint AidNox = 30263u;

    private const uint IconVoidNail = 139u;
    private const uint IconVoidVortex = 161u;
    private const uint IconSilentSlash = 218u;
    private const uint IconVoidGravityB1 = 311u;
    private const uint IconVoidPressure = 317u;
    private const uint IconNox = 343u;
    private const uint IconRottenRampage = 353u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
    private const ulong BossEntityId = 0x4000_0100UL;
    private const ulong HelperEntityId = 0x4000_0200UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_troia_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(),
            "data", "packs", "_official", "duties", "d10fell_court_of_troia", "scripts", "D10fellCourtOfTroiaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"Troia script compile failed: {loaded.ErrorSummary}");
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

    private static CombatEvent MakeEvent(
        CombatEventKind kind,
        long nowMs,
        ulong actorId,
        ulong targetId,
        uint actionId,
        ushort ordinal,
        Vector3? effectPos = null)
    {
        return new CombatEvent(kind, actorId, actionId, nowMs, ordinal, _eventSeq++, targetId)
        {
            EffectPositionYalms = effectPos
        };
    }

    private static CombatFrame BuildFrame(
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var party = new PartyMemberSnapshot[]
        {
            new(1, SelfPlayerId, JobId.Paladin, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Tank, PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
            new(2, AllyPlayerId, JobId.WhiteMage, 90, 80_000u, 80_000u, 10_000u, 10_000u, false)
            { Role = JobRole.Healer, PositionYalms = new Vector3(playerXZ.X + 4f, 0f, playerXZ.Y), HitboxRadiusYalms = 0.5f },
        };

        var player = new PlayerSnapshot(
            SelfPlayerId, JobId.Paladin, 90,
            new Vector3(playerXZ.X, 0f, playerXZ.Y), 0f,
            100_000u, 100_000u, 10_000u, 10_000u,
            false, false, null, null, false, true, BossEntityId)
        { Role = JobRole.Tank, HitboxRadiusYalms = 0.5f };

        var batch = new CombatEventBatch(
            Math.Max(0L, nowMs - 16L), nowMs,
            new EventLoss(EventLossKind.Complete, null), events);

        return new CombatFrame(
            new CombatFrameHeader(nowMs, TerritoryTroia, frameIdx++),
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

    private static EntitySnapshot MakeEnemy(
        ulong id,
        uint dataId,
        Vector2 xz,
        float facing = 0f,
        bool isDead = false,
        uint castActionId = 0u,
        ulong castTargetId = 0UL,
        long castRemainingMs = 0L,
        Vector3? castLocation = null)
    {
        return new EntitySnapshot(
            id, dataId, CombatEntityCategory.Hostile,
            new Vector3(xz.X, 0f, xz.Y), 1.5f, facing,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            true, true, isDead, true,
            isDead ? 0u : 100_000u, 100_000u, 10_000u, 10_000u,
            castTargetId != 0UL ? castTargetId : null)
        {
            CastLocation = castLocation
        };
    }

    private static EntitySnapshot MakeAlly(ulong id, Vector2 xz) =>
        new(id, 0u, CombatEntityCategory.PartyMember, new Vector3(xz.X, 0f, xz.Y), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 80_000u, 80_000u, 10_000u, 10_000u, null);

    [Fact]
    public void AllSevenStages_HaveBoundedArenas_AndDisjointBossTriggerPositions()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal(7, multi.BossStageCount);
            Assert.Equal(TerritoryTroia, multi.TerritoryId);

            (Vector2 pos, uint hostileOid, string stageLabel, Vector2 mustContain)[] probes =
            [
                (new Vector2(120f, 160f), OidScavanger, "trash_scavanger", new Vector2(70.5f, 129.1f)),
                (new Vector2(168f, 90f), OidEvilDreamer1, "boss1_evil_dreamers", new Vector2(168f, 90f)),
                (new Vector2(-165f, 20f), OidFootman, "trash_footman", new Vector2(-167.4f, 14.1f)),
                (new Vector2(5f, -82f), OidBishop, "trash_bishop", new Vector2(8.7f, -84.1f)),
                (new Vector2(0f, -148f), OidBeatrice, "boss2_beatrice", new Vector2(0f, -148f)),
                (new Vector2(-60f, -150f), OidButler, "trash_butler", new Vector2(-80.4f, -186.2f)),
                (new Vector2(-35f, -298f), OidScarmiglione, "boss3_scarmiglione", new Vector2(-35f, -298f)),
            ];

            ulong frameIdx = 1UL;
            var nowMs = 1_000L;
            foreach (var p in probes)
            {
                multi.ResetRun();
                var emptyFrame = BuildFrame(nowMs, ref frameIdx, p.pos, Array.Empty<EntitySnapshot>(), Array.Empty<CombatEvent>());
                var activeByPos = multi.SyncActiveBoss(in emptyFrame);
                Assert.NotNull(activeByPos);
                Assert.False(activeByPos.DefaultBounds.Shape == ArenaShape.Unbounded, $"{p.stageLabel} must not be Unbounded");
                Assert.True(activeByPos.CurrentBounds.ToArenaBounds().ContainsRawPoint(p.mustContain), $"{p.stageLabel} must contain {p.mustContain}");

                if (p.hostileOid is OidEvilDreamer1 or OidBeatrice or OidScarmiglione)
                {
                    Assert.Equal(ArenaShape.CustomDiff, activeByPos.DefaultBounds.Shape);
                }
                else
                {
                    Assert.Equal(ArenaShape.Rect, activeByPos.DefaultBounds.Shape);
                }

                multi.ResetRun();
                var oidFrame = BuildFrame(nowMs + 100L, ref frameIdx, new Vector2(0f, 0f), [MakeEnemy(BossEntityId, p.hostileOid, p.pos)], Array.Empty<CombatEvent>());
                var activeByOid = multi.SyncActiveBoss(in oidFrame);
                Assert.NotNull(activeByOid);
                Assert.False(activeByOid.DefaultBounds.Shape == ArenaShape.Unbounded, $"{p.stageLabel} OID match must not be Unbounded");
                nowMs += 500L;
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss1EvilDreamers_OwnsHeadmarker311_Keeps18y29622_AndUniteMare3DelayedSnapshot()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var pos = new Vector2(168f, 90f);

            var bossCast = MakeEnemy(BossEntityId, OidEvilDreamer1, pos, castActionId: AidUniteMare2, castTargetId: BossEntityId, castRemainingMs: 11_000L, castLocation: new Vector3(150f, 0f, 75f));
            var startEvt = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidUniteMare2, 0, new Vector3(150f, 0f, 75f));
            var um3Start = MakeEvent(CombatEventKind.CastStarted, 1_000L, HelperEntityId, HelperEntityId, AidUniteMare3, 1);
            var livingHelper = MakeEnemy(HelperEntityId, OidEvilDreamer3, new Vector2(174f, 92f), isDead: false, castActionId: AidUniteMare3, castRemainingMs: 10_000L);

            var nowSec = Step(multi, tracker, sink, 1_000L, ref frameIdx, pos, [bossCast, livingHelper], [startEvt, um3Start], out var active);
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidGravityB1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidUniteMare1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidUniteMare2));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidUniteMare3));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconVoidGravityB1));

            var found29622 = false;
            var foundUm3 = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidUniteMare2)
                {
                    found29622 = true;
                    Assert.Equal(HazardKind.Circle, sink.Hazards[i].Kind);
                    Assert.Equal(18f, sink.Hazards[i].Param1, 2);
                    Assert.Equal(pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(pos.Y, sink.Hazards[i].Origin.Y, 1);
                }
                else if (sink.HazardMeta[i].ActionId == AidUniteMare3)
                {
                    foundUm3 = true;
                }
            }
            Assert.True(found29622, "29622u 18y circle hazard must be emitted");
            Assert.False(foundUm3, "UniteMare3 must remain gated while no EvilDreamer3 is dead");

            var deadHelper = MakeEnemy(HelperEntityId, OidEvilDreamer3, new Vector2(174f, 92f), isDead: true);
            nowSec = Step(multi, tracker, sink, 2_000L, ref frameIdx, pos, [bossCast, deadHelper], Array.Empty<CombatEvent>(), out _);
            var um3Idx = -1;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidUniteMare3)
                {
                    um3Idx = i;
                    break;
                }
            }
            Assert.True(um3Idx >= 0, "UniteMare3 must emit once an EvilDreamer3 is dead");
            Assert.Equal(12f, sink.Hazards[um3Idx].Param1, 2);
            Assert.True(sink.Hazards[um3Idx].StartSec >= sink.Hazards[um3Idx].EndSec - 0.5f, "UniteMare3 must use delayed StartSec snapshot");
            Assert.True(sink.Hazards[um3Idx].EndSec - nowSec > 5f);

            active.ResetRun();
            Step(multi, tracker, sink, 3_000L, ref frameIdx, pos, [MakeEnemy(BossEntityId, OidEvilDreamer1, pos)], Array.Empty<CombatEvent>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Beatrice_And_Boss3Scarmiglione_OwnershipSourceActorAndVacuumWave()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // --- Boss 2: Beatrice ---
            var b2Pos = new Vector2(0f, -148f);
            var beatrice = MakeEnemy(BossEntityId, OidBeatrice, b2Pos, facing: 0f, castActionId: AidVoidShake, castTargetId: BossEntityId, castRemainingMs: 5_000L, castLocation: new Vector3(12f, 0f, -135f));
            var b2Cast = MakeEvent(CombatEventKind.CastStarted, 1_000L, BossEntityId, BossEntityId, AidVoidShake, 0, new Vector3(12f, 0f, -135f));
            Step(multi, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, -140f), [beatrice], [b2Cast], out _);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidNail));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidSilentSlash));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidRing));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidPressure));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconVoidNail));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSilentSlash));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconVoidPressure));

            var coneFound = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidVoidShake)
                {
                    coneFound = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(b2Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b2Pos.Y, sink.Hazards[i].Origin.Y, 1);
                }
            }
            Assert.True(coneFound, "Beatrice 29822u cone must emit from SourceActor");

            // --- Boss 3: Scarmiglione ---
            multi.ResetRun();
            tracker.Reset();
            var b3Pos = new Vector2(-35f, -298f);
            var playerPos = new Vector2(-35f, -288f);
            var boss3 = MakeEnemy(BossEntityId, OidScarmiglione, b3Pos, castActionId: AidBlightedSweep, castTargetId: BossEntityId, castRemainingMs: 7_000L, castLocation: new Vector3(-20f, 0f, -280f));
            var wallActor = MakeEnemy(HelperEntityId, OidSafewallHitbox, new Vector2(-35f, -279f));
            var ally = MakeAlly(AllyPlayerId, new Vector2(-30f, -290f));
            var evSweep = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidBlightedSweep, 0);
            var evVacuum = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, BossEntityId, AidVacuumWave, 1);
            var evRampage = MakeEvent(CombatEventKind.CastStarted, 5_000L, BossEntityId, SelfPlayerId, AidRottenRampageSpread, 2);
            var evPitch = MakeEvent(CombatEventKind.ActionEffect, 5_000L, BossEntityId, BossEntityId, AidCorruptorsPitchVisual, 3);

            Step(multi, tracker, sink, 5_000L, ref frameIdx, playerPos, [boss3, wallActor, ally], [evSweep, evVacuum, evRampage, evPitch], out var b3Module);

            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVacuumWave));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidRottenRampageSpread));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidVortex1));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidVoidVortex2));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCorruptorsPitchVisual));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidCorruptorsPitchResolve));
            Assert.True(ContainsId(sink.EngineOwnedActionIds, AidNox));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconRottenRampage));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconNox));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconVoidVortex));

            var foundSweep = false;
            var foundWallProtect = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidBlightedSweep)
                {
                    foundSweep = true;
                    Assert.Equal(b3Pos.X, sink.Hazards[i].Origin.X, 1);
                    Assert.Equal(b3Pos.Y, sink.Hazards[i].Origin.Y, 1);
                }
                else if (sink.HazardMeta[i].ActionId == AidRottenRampageSpread && MathF.Abs(sink.Hazards[i].Param1 - 7f) < 0.05f)
                {
                    foundWallProtect = true;
                }
            }
            Assert.True(foundSweep, "30261u Blighted Sweep must anchor at SourceActor");
            Assert.True(foundWallProtect, "RottenRampage safewall protection circle must carry ActionId 30233u");

            Assert.True(sink.Knockbacks.Length > 0);
            Assert.Equal(KinematicsKind.Knockback, sink.Knockbacks[0].Kind);
            Assert.Equal(30f, sink.Knockbacks[0].DistanceYalms, 2);
            Assert.True(sink.Knockbacks[0].SafeWallCount > 0);

            Assert.True(ContainsId(sink.KnownRaidwideActionIds, AidCorruptorsPitchResolve));
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.InRange(sink.NextRaidwideInSec.Value, 7.5f, 8.5f);

            b3Module.ResetRun();
            Step(multi, tracker, sink, 6_000L, ref frameIdx, playerPos, [MakeEnemy(BossEntityId, OidScarmiglione, b3Pos)], Array.Empty<CombatEvent>(), out _);
            Assert.Empty(sink.Hazards.ToArray());
            Assert.Empty(sink.Knockbacks.ToArray());
            Assert.Null(sink.NextRaidwideInSec);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
