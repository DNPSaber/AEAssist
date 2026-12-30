using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class A8NBruteJusticeMechanicsTests
{
    private const uint TerritoryId = 523u;
    private const uint OidOnslaughter = 0x15D4u;
    private const uint OidBlasterMirage = 0x15D9u;
    private const uint OidVortexer = 0x15DAu;
    private const uint OidSwindler = 0x15DBu;
    private const uint OidBruteJustice = 0x15DDu;
    private const uint OidHelper = 0x15DFu;

    private const ulong OnslaughterId = 0x40000100UL;
    private const ulong VortexerId = 0x40000101UL;
    private const ulong MirageId = 0x40000102UL;
    private const ulong SwindlerId = 0x40000103UL;
    private const ulong BruteJusticeId = 0x40000104UL;
    private const ulong HelperId = 0x40000105UL;
    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong Ally1Id = 0x10000002UL;

    private const uint AidSteamMissile = 5935u;
    private const uint AidPerpetualRay = 5936u;
    private const uint AidSeedOfTheSky = 5937u;
    private const uint AidMegaBeamOnslaughter = 5938u;
    private const uint AidHeightArithmetic = 5952u;
    private const uint AidEarthMissile = 5957u;
    private const uint AidIceMissile = 5958u;
    private const uint AidSuperCyclone = 5959u;
    private const uint AidMirageSystem = 5960u;
    private const uint AidSuperCharge = 5961u;
    private const uint AidDropMines = 5962u;
    private const uint AidFlarethrower = 5965u;
    private const uint AidDoubleRocketPunch = 5966u;
    private const uint AidMegaBeamJustice = 5967u;
    private const uint AidSuperJump = 5968u;
    private const uint AidApocalypticRayCast = 5969u;
    private const uint AidApocalypticRayHit = 5970u;
    private const uint AidBigMissileCast = 5972u;
    private const uint AidBigMissileStack = 5973u;

    private const uint IconMirage = 8u;
    private const uint IconHeight = 37u;
    private const uint IconBigMissile = 62u;
    private const uint IconEarthIce = 67u;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a8n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "a8nbrutejustice", "scripts", "A8nbrutejusticeEncounterScript.cs");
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
        ulong? castTargetId = null,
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
            CastTargetObjectId = castTargetId,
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
            CurrentHp: 20_000u,
            MaxHp: 20_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            CurrentTargetObjectId: BruteJusticeId)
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
                SelfPlayerId, JobId.Paladin, 60,
                new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y),
                0f, 20_000u, 20_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BruteJusticeId)
            { Role = JobRole.Tank },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 60, 20_000u, 20_000u, 10_000u, 10_000u, false)
                { Role = JobRole.Tank, PositionYalms = new Vector3(selfPosXZ.X, 0f, selfPosXZ.Y) },
                new(1, Ally1Id, JobId.Bard, 60, 15_000u, 15_000u, 10_000u, 10_000u, false)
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
    public void OwnershipAndBounds_EncloseAllVerifiedA8nIds_AndExcludeA8sAndTea()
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
                MakeBoss(BruteJusticeId, OidBruteJustice, Vector2.Zero),
                MakePlayerEntity(SelfPlayerId, new Vector2(0f, 8f)),
                MakePlayerEntity(Ally1Id, new Vector2(8f, 0f))
            };
            Step(module, tracker, sink, 1000L, ref frameIdx, new Vector2(0f, 8f), new Vector2(8f, 0f), entities, Array.Empty<CombatEvent>());

            uint[] expectedActions = [
                AidSteamMissile, AidPerpetualRay, AidSeedOfTheSky, AidMegaBeamOnslaughter,
                AidHeightArithmetic, AidEarthMissile, AidIceMissile, AidSuperCyclone,
                AidMirageSystem, AidSuperCharge, AidDropMines, AidFlarethrower,
                AidDoubleRocketPunch, AidMegaBeamJustice, AidSuperJump,
                AidApocalypticRayCast, AidApocalypticRayHit, AidBigMissileCast, AidBigMissileStack,
                5679u, 5682u, 5686u, 5692u, 5712u, 5736u, 5934u, 5942u, 5944u, 5945u,
                5947u, 5948u, 5949u, 5951u, 5953u, 5956u, 5963u, 5971u, 5974u, 5976u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing ActionId {expectedActions[i]}");

            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconMirage));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconHeight));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconBigMissile));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconEarthIce));

            // Strictly absent A8S-only and TEA IDs
            uint[] forbiddenIds = [5925u, 5926u, 5927u, 5928u, 5929u, 5930u, 5931u, 5932u, 5975u, 18480u, 18505u, 18507u, 18516u];
            for (var i = 0; i < forbiddenIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, forbiddenIds[i]), $"Cross-difficulty ID leaked: {forbiddenIds[i]}");

            // Verified bounds Rect((0,0), 23.5f, 23.5f) contain FFLogs edge samples (-23.4, 23.4) and reject outside (-24.5, 0)
            Assert.True(sink.ArenaBounds.ContainsRawPoint(new Vector2(-23.4f, 23.4f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(new Vector2(-24.5f, 0f)));
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitDurations_SuperChargeIs5s_SeedAndEarthAre3s_SuperJumpTracksTarget()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = new Vector2(0f, 10f);
            var allyPos = new Vector2(12f, -6f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BruteJusticeId, OidBruteJustice, Vector2.Zero, targetId: Ally1Id, isCasting: true, castActionId: AidSuperJump, castRemainingMs: 3700L, castTargetId: Ally1Id),
                MakeBoss(MirageId, OidBlasterMirage, new Vector2(-10f, 0f), targetId: Ally1Id),
                MakeBoss(HelperId, OidHelper, Vector2.Zero, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos),
                MakePlayerEntity(Ally1Id, allyPos)
            };

            var startEvents = new CombatEvent[]
            {
                new(CombatEventKind.CastStarted, MirageId, AidSuperCharge, 2000L, 0, 1UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(-10f, 0f, 0f) },
                new(CombatEventKind.CastStarted, HelperId, AidEarthMissile, 2000L, 1, 2UL, null, ErrorCode.None, 0u)
                { EffectPositionYalms = new Vector3(4f, 0f, 4f) },
                new(CombatEventKind.CastStarted, BruteJusticeId, AidSuperJump, 2000L, 2, 3UL, Ally1Id, ErrorCode.None, 0u)
            };
            var nowSec = Step(module, tracker, sink, 2000L, ref frameIdx, selfPos, allyPos, entities, startEvents);

            var foundCharge = false;
            var foundEarth = false;
            var foundJump = false;
            var foundFlare = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                var aid = sink.HazardMeta[i].ActionId;
                var h = sink.Hazards[i];
                if (aid == AidSuperCharge)
                {
                    foundCharge = true;
                    Assert.Equal(HazardKind.Rect, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 4.85f, 5.15f);
                }
                else if (aid == AidEarthMissile)
                {
                    foundEarth = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.InRange(h.EndSec - nowSec, 2.85f, 3.15f);
                }
                else if (aid == AidSuperJump)
                {
                    foundJump = true;
                    Assert.Equal(HazardKind.Circle, h.Kind);
                    Assert.Equal(allyPos, h.Origin);
                    Assert.Equal(10f, h.Param1, 1);
                    Assert.InRange(h.EndSec - nowSec, 3.55f, 3.85f);
                }
                else if (aid == AidFlarethrower)
                {
                    foundFlare = true;
                }
            }
            Assert.True(foundCharge);
            Assert.True(foundEarth);
            Assert.True(foundJump);
            Assert.True(foundFlare);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void VortexerSuperCyclone_EmitsKnockback_AndClearsWithConcurrentBruteJustice()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = new Vector2(0f, 8f);
            var allyPos = new Vector2(8f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(VortexerId, OidVortexer, Vector2.Zero, targetId: Ally1Id, isCasting: true, castActionId: AidSuperCyclone, castRemainingMs: 2700L),
                MakeBoss(BruteJusticeId, OidBruteJustice, new Vector2(0f, -8f), targetId: Ally1Id),
                MakeBoss(OnslaughterId, OidOnslaughter, new Vector2(8f, 0f), targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos),
                MakePlayerEntity(Ally1Id, allyPos)
            };

            Step(module, tracker, sink, 5000L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, VortexerId, AidSuperCyclone, 5000L, 0, 1UL, null, ErrorCode.None, 0u)]);

            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(AidSuperCyclone, sink.Knockbacks[0].ActionId);
            Assert.Equal(20f, sink.Knockbacks[0].DistanceYalms, 1);

            var idleEntities = new EntitySnapshot[]
            {
                MakeBoss(VortexerId, OidVortexer, Vector2.Zero, targetId: Ally1Id),
                MakeBoss(BruteJusticeId, OidBruteJustice, new Vector2(0f, -8f), targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos),
                MakePlayerEntity(Ally1Id, allyPos)
            };
            Step(module, tracker, sink, 8000L, ref frameIdx, selfPos, allyPos, idleEntities,
                [new CombatEvent(CombatEventKind.CastFinished, VortexerId, AidSuperCyclone, 8000L, 0, 2UL, null, ErrorCode.None, 0u)]);
            Assert.Equal(0, sink.Knockbacks.Length);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ApocalypticRay_StaysActiveThroughFourPulses_AndClearsOnFifthPulse()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = new Vector2(0f, 10f);
            var allyPos = new Vector2(6f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BruteJusticeId, OidBruteJustice, Vector2.Zero, targetId: Ally1Id, facing: 0f),
                MakeBoss(HelperId, OidHelper, Vector2.Zero, targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos),
                MakePlayerEntity(Ally1Id, allyPos)
            };

            Step(module, tracker, sink, 10000L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.CastStarted, BruteJusticeId, AidApocalypticRayCast, 10000L, 0, 1UL, null, ErrorCode.None, 0u)]);

            var foundRay = false;
            for (var i = 0; i < sink.HazardMeta.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == AidApocalypticRayHit)
                {
                    foundRay = true;
                    Assert.Equal(HazardKind.Cone, sink.Hazards[i].Kind);
                    Assert.Equal(28.5f, sink.Hazards[i].Param1, 1);
                }
            }
            Assert.True(foundRay);

            // Pulses 1..4 keep cone alive
            for (var p = 1; p <= 4; p++)
            {
                Step(module, tracker, sink, 13000L + (p * 1000L), ref frameIdx, selfPos, allyPos, entities,
                    [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidApocalypticRayHit, 13000L + (p * 1000L), 0, (ulong)(10 + p), null, ErrorCode.None, 0u)]);
                var stillThere = false;
                for (var i = 0; i < sink.HazardMeta.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == AidApocalypticRayHit)
                        stillThere = true;
                }
                Assert.True(stillThere);
            }

            // Pulse 5 clears cone
            Step(module, tracker, sink, 18000L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidApocalypticRayHit, 18000L, 0, 15UL, null, ErrorCode.None, 0u)]);
            for (var i = 0; i < sink.HazardMeta.Length; i++)
                Assert.NotEqual(AidApocalypticRayHit, sink.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void BigMissileStack_GuidesPartyStackWith08Factor_AndClearsOnResolve()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var selfPos = new Vector2(0f, 8f);
            var allyPos = new Vector2(8f, 0f);

            var entities = new EntitySnapshot[]
            {
                MakeBoss(BruteJusticeId, OidBruteJustice, Vector2.Zero, targetId: Ally1Id),
                MakeBoss(HelperId, OidHelper, Vector2.Zero, targetId: Ally1Id),
                MakeBoss(SwindlerId, OidSwindler, new Vector2(-6f, 0f), targetId: Ally1Id),
                MakePlayerEntity(SelfPlayerId, selfPos),
                MakePlayerEntity(Ally1Id, allyPos)
            };

            Step(module, tracker, sink, 20000L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.Headmarker, BruteJusticeId, IconBigMissile, 20000L, 0, 1UL, Ally1Id, ErrorCode.None, 0u)]);

            Assert.True(sink.HasGoal);
            Assert.Equal(allyPos, sink.Goal.TargetPosition);
            Assert.Equal(4.8f, sink.Goal.MaxRangeYalms, 1); // 6.0 * 0.8 = 4.8

            Step(module, tracker, sink, 25500L, ref frameIdx, selfPos, allyPos, entities,
                [new CombatEvent(CombatEventKind.ActionEffect, HelperId, AidBigMissileStack, 25500L, 0, 2UL, Ally1Id, ErrorCode.None, 0u)]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
