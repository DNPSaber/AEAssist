using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class T01RavanaMechanicsTests
{
    private const uint TerritoryId = 432u;
    private const uint OidRavana = 0xEB4u;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidBlindingBlade = 3715u;
    private const uint AidPreludeCircle = 3719u;
    private const uint AidPreludeDonut = 3722u;
    private const uint AidSlaughterCone = 3723u;
    private const uint AidSlaughterSpread = 3726u;
    private const uint AidMoonCalling = 3730u;
    private const uint AidChandrahas = 3731u;
    private const uint AidWarlordShellBurst = 3737u;
    private const uint AidPillarsOfHeaven = 3738u;
    private const uint AidRoseOfHate = 3740u;
    private const uint AidFinalLiberationShell = 3741u;
    private const uint AidFinalLiberationCircle = 4770u;
    private const uint AidSharedLaser = 5052u;
    private const uint AidSharedDonutA = 5059u;
    private const uint AidSharedDonutB = 5066u;

    private const uint IconSlaughterSpread = 57u;
    private const uint TetherOrb = 17u;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private static EncounterScriptLoadResult LoadScript(out string tempDir)
    {
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_t01ravana_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t01ravana", "scripts", "T01ravanaEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, loaded.ErrorSummary);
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

    private static bool ContainsId(ReadOnlySpan<uint> span, uint value)
    {
        for (var i = 0; i < span.Length; i++)
        {
            if (span[i] == value)
                return true;
        }
        return false;
    }

    private static EntitySnapshot MakeBoss(
        ulong id,
        uint dataId,
        Vector2 posXZ,
        ulong targetId = Ally1Id,
        bool isCasting = false,
        uint castActionId = 0u,
        long? castRemainingMs = null,
        Vector2? castLoc = null,
        float facing = 0f) =>
        new(
            ObjectId: id,
            DataId: dataId,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 3.5f,
            FacingRadians: facing,
            IsMoving: false,
            IsCasting: isCasting,
            CastActionId: isCasting ? castActionId : null,
            CastRemainingMs: castRemainingMs,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 500_000u,
            MaxHp: 500_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLoc.HasValue ? new Vector3(castLoc.Value.X, 0f, castLoc.Value.Y) : null
        };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector2 posXZ) =>
        new(
            ObjectId: id,
            DataId: 0u,
            Category: CombatEntityCategory.PartyMember,
            PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: true,
            CurrentHp: 15_000u,
            MaxHp: 15_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            CurrentTargetObjectId: BossEntityId)
        {
            ObjectKind = EntityObjectKind.Player
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPosXZ,
        Vector2 allyPosXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryId, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId, JobId.Paladin, 53,
                new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y),
                0f, 15_000u, 15_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 53, 15_000u, 15_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y) },
                new(1, Ally1Id, JobId.Bard, 53, 12_000u, 12_000u, 10_000u, 10_000u, false)
                { Role = JobRole.RangedDps, PositionYalms = new Vector3(allyPosXZ.X, 0f, allyPosXZ.Y) }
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
    public void OwnershipAndBounds_IncludeMitigation3741_TightenArena_AndExcludeEx2()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidRavana, Vector2.Zero),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(Ally1Id, new Vector2(8f, 0f))
            };
            Step(module, tracker, sink, 1000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());

            uint[] expectedActions = [
                AidBlindingBlade, AidPreludeCircle, AidPreludeDonut, AidSlaughterCone,
                AidSlaughterSpread, AidMoonCalling, AidChandrahas, AidWarlordShellBurst,
                AidPillarsOfHeaven, AidRoseOfHate, AidFinalLiberationShell, AidFinalLiberationCircle,
                AidSharedLaser, AidSharedDonutA, AidSharedDonutB,
                3712u, 3713u, 3714u, 3716u, 3717u, 3718u, 3720u, 3724u, 3727u, 3728u, 3729u, 3735u, 3736u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing ActionId {expectedActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconSlaughterSpread));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherOrb));

            // Strictly absent ex2ravana-only action IDs and stack headmarker 32u
            uint[] forbiddenIds = [3743u, 3751u, 3756u, 3758u, 3759u, 3763u, 3767u, 3768u, 3769u, 3771u, 3772u, 3776u];
            for (var i = 0; i < forbiddenIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenIds[i]), $"Ex2 ID leaked: {forbiddenIds[i]}");
            Assert.False(ContainsId(sink.EngineOwnedHeadmarkerIds, 32u));

            // Verified circular bounds from planmap.lgb LVD_gimmick_01/02 r=19.2
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.0f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(19.8f, 0f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_Prelude15s_Slaughter16s_DonutAndRose3s()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidRavana, Vector2.Zero, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 10f)),
                MakePlayerEntity(Ally1Id, new Vector2(8f, 0f))
            };

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, BossEntityId, AidPreludeCircle, 2000L, 0, 1UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, BossEntityId, AidSlaughterCone, 2000L, 1, 2UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, BossEntityId, AidPreludeDonut, 2000L, 2, 3UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastStarted, BossEntityId, AidRoseOfHate, 2000L, 3, 4UL, null, ErrorCode.None, 0u)
            };
            var nowSec = Step(module, tracker, sink, 2000L, ref frameIdx, new Vector2(0f, 10f), new Vector2(8f, 0f), entities, startEvents);

            var foundPrelude = false;
            var foundSlaughter = false;
            var foundDonut = false;
            var foundRose = false;
            var foundCleave = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidPreludeCircle)
                {
                    foundPrelude = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 14.85f, 15.15f);
                }
                else if (aid == AidSlaughterCone)
                {
                    foundSlaughter = true;
                    Assert.Equal(HazardKind.Cone, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 15.85f, 16.15f);
                }
                else if (aid == AidPreludeDonut)
                {
                    foundDonut = true;
                    Assert.Equal(HazardKind.Donut, h.Kind);
                    Assert.Equal(20f, h.Param1, 1);
                    Assert.Equal(6f, h.Param2, 1);
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
                else if (aid == AidRoseOfHate)
                {
                    foundRose = true;
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
                else if (aid == AidBlindingBlade)
                {
                    foundCleave = true;
                }
            }
            Assert.True(foundPrelude);
            Assert.True(foundSlaughter);
            Assert.True(foundDonut);
            Assert.True(foundRose);
            Assert.True(foundCleave);

            var finishEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastFinished, BossEntityId, AidPreludeCircle, 17000L, 0, 10UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BossEntityId, AidSlaughterCone, 17000L, 1, 11UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BossEntityId, AidPreludeDonut, 17000L, 2, 12UL, null, ErrorCode.None, 0u),
                new(CombatEventKind.CastFinished, BossEntityId, AidRoseOfHate, 17000L, 3, 13UL, null, ErrorCode.None, 0u)
            };
            Step(module, tracker, sink, 17000L, ref frameIdx, new Vector2(0f, 10f), new Vector2(8f, 0f), entities, finishEvents);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                Assert.NotEqual(AidPreludeCircle, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidSlaughterCone, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidPreludeDonut, sink.HazardMeta[i].ActionId);
                Assert.NotEqual(AidRoseOfHate, sink.HazardMeta[i].ActionId);
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void PillarsOfHeaven_EmitsKnockback_AndClearsOnCastFinished()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var castingEntities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidRavana, Vector2.Zero, targetId: Ally1Id, isCasting: true, castActionId: AidPillarsOfHeaven, castRemainingMs: 2700L),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(Ally1Id, new Vector2(8f, 0f))
            };
            Step(module, tracker, sink, 3000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), castingEntities,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidPillarsOfHeaven, 3000L, 0, 1UL, null, ErrorCode.None, 0u)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidPillarsOfHeaven, sink.Knockbacks[0].ActionId);
            Assert.Equal(20f, sink.Knockbacks[0].DistanceYalms, 1);

            var idleEntities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidRavana, Vector2.Zero, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(Ally1Id, new Vector2(8f, 0f))
            };
            Step(module, tracker, sink, 6000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), idleEntities,
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidPillarsOfHeaven, 6000L, 0, 2UL, null, ErrorCode.None, 0u)]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void SlaughterSpreadIcon57_Emits12yCircleOnAlly_AndClearsOn3726()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var allyPos = new Vector2(10f, 4f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BossEntityId, OidRavana, Vector2.Zero, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(Ally1Id, allyPos)
            };
            Step(module, tracker, sink, 10000L, ref frameIdx, new Vector2(0f, 8f), allyPos, entities,
                [new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconSlaughterSpread, 10000L, 0, 1UL, Ally1Id, ErrorCode.None, 0u)]);

            var foundSpread = false;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.Hazards[i].Kind == HazardKind.Circle && MathF.Abs(sink.Hazards[i].Param1 - 12f) < 0.1f)
                {
                    foundSpread = true;
                    Assert.Equal(allyPos, sink.Hazards[i].Origin);
                }
            }
            Assert.True(foundSpread);

            Step(module, tracker, sink, 17300L, ref frameIdx, new Vector2(0f, 8f), allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidSlaughterSpread, 17300L, 0, 2UL, Ally1Id, ErrorCode.None, 0u)]);
            for (var i = 0; i < sink.Hazards.Length; i++)
                Assert.False(sink.Hazards[i].Kind == HazardKind.Circle && MathF.Abs(sink.Hazards[i].Param1 - 12f) < 0.1f);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
