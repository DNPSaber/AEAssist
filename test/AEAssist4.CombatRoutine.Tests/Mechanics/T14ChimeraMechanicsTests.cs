using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Behavior tests for A Relic Reborn: The Chimera (t14chimera, Territory 368).
/// Covers arena bounds (Circle (535.5, -744.3) r=24 inside r1f1 LVD_MapRange_02),
/// three-bucket ownership (strictly excluding unrelated/duplicate Chimera IDs such as
/// 1101, 1107-1110, 1442, 1343-1344), explicit Lumina durations and SourceActor origins
/// on all 8 AoEs, boss-scoped Lion's Breath cleave (1342), and Ram's Voice wide raidwide (1285).
/// </summary>
public sealed class T14ChimeraMechanicsTests
{
    private const uint TerritoryT14C = 368u;
    private const uint OidBoss = 0x6A3u;
    private const uint OidOtherOrb = 0x6A4u;

    private const uint AidRamsBreath = 1102u;
    private const uint AidDragonsBreath = 1103u;
    private const uint AidRamsVoice = 1104u;
    private const uint AidDragonsVoice = 1105u;
    private const uint AidRamsKeeper = 1106u;
    private const uint AidScorpionsSting = 1282u;
    private const uint AidRamsVoiceWide = 1285u;
    private const uint AidDragonsVoiceFast = 1338u;
    private const uint AidRamsKeeperFast = 1339u;
    private const uint AidLionsBreath = 1342u;

    private const ulong SelfPlayerId = 0x10000001UL;
    private const ulong TankAllyId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong OrbEntityId = 0x40000200UL;

    private static readonly Vector2 ArenaCenter = new(535.5f, -744.3f);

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

    private static EncounterScriptLoadResult LoadT14cScript(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t14c_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "t14chimera", "scripts", "T14chimeraEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"t14chimera script compile failed: {loaded.ErrorSummary}");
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

    private static PlayerSnapshot MakePlayer(Vector2 posXZ) => new(
        ObjectId: SelfPlayerId,
        JobId: JobId.Monk,
        Level: 50,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        FacingRadians: 0f,
        CurrentHp: 8_000u,
        MaxHp: 8_000u,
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
        Role = JobRole.MeleeDps
    };

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category,
        bool isTargetable,
        bool isHostile,
        float hitboxRadius = 0.5f,
        bool isCasting = false,
        uint? castActionId = null,
        int? castRemainingMs = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: pos,
        HitboxRadiusYalms: hitboxRadius,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 300_000u,
        MaxHp: 300_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: isHostile ? TankAllyId : null)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static PartyMemberSnapshot[] MakeParty(Vector2 selfPos, Vector2 tankPos) =>
        new PartyMemberSnapshot[]
        {
            new(0, SelfPlayerId, JobId.Monk, 50, 8_000u, 8_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.MeleeDps,
                PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y)
            },
            new(1, TankAllyId, JobId.Paladin, 50, 12_000u, 12_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(tankPos.X, 0f, tankPos.Y)
            }
        };

    private static EntitySnapshot[] MakeActors(
        Vector2 bossPos,
        Vector2 tankPos,
        bool bossCasting = false,
        uint? bossCastActionId = null,
        int? bossCastRemainingMs = null,
        bool includeOtherOrb = false)
    {
        var list = new List<EntitySnapshot>(3)
        {
            MakeEntity(BossEntityId, OidBoss, new Vector3(bossPos.X, 0f, bossPos.Y),
                CombatEntityCategory.Hostile, isTargetable: true, isHostile: true,
                hitboxRadius: 3.7f, isCasting: bossCasting, castActionId: bossCastActionId, castRemainingMs: bossCastRemainingMs),
            MakeEntity(TankAllyId, 0u, new Vector3(tankPos.X, 0f, tankPos.Y),
                CombatEntityCategory.PartyMember, isTargetable: true, isHostile: false)
        };
        if (includeOtherOrb)
        {
            list.Add(MakeEntity(OrbEntityId, OidOtherOrb, new Vector3(bossPos.X + 10f, 0f, bossPos.Y),
                CombatEntityCategory.Hostile, isTargetable: true, isHostile: true, hitboxRadius: 1f));
        }
        return list.ToArray();
    }

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 selfPos,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT14C, frameIdx++),
            Player = MakePlayer(selfPos),
            Entities = entities,
            Party = party,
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
    public void ArenaBounds_AndThreeBucketOwnership_ExcludeUnrelatedAndDuplicateChimeraIds()
    {
        using var loaded = LoadT14cScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var selfPos = ArenaCenter + new Vector2(0f, 8f);
            var tankPos = ArenaCenter + new Vector2(0f, -8f);

            Step(module, tracker, sink, 1_000L, ref frameIdx, selfPos,
                MakeActors(ArenaCenter, tankPos), MakeParty(selfPos, tankPos), []);

            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(ArenaCenter, sink.ArenaBounds.Center);
            Assert.Equal(24f, sink.ArenaBounds.Param1);
            Assert.True(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(23.5f, 0f)));
            Assert.False(sink.ArenaBounds.ContainsRawPoint(ArenaCenter + new Vector2(24.5f, 0f)));

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            uint[] expectedActions =
            [
                AidRamsBreath, AidDragonsBreath, AidRamsVoice, AidDragonsVoice, AidRamsKeeper,
                AidScorpionsSting, AidRamsVoiceWide, AidDragonsVoiceFast, AidRamsKeeperFast, AidLionsBreath
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.Contains(expectedActions[i], ownedActions);

            Assert.Empty(sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());

            // Unrelated Cutter's Cry, overworld, and duplicate Chimera rows must stay unowned.
            uint[] excludedIds = [1101u, 1107u, 1108u, 1109u, 1110u, 1280u, 1281u, 1336u, 1337u, 1340u, 1343u, 1344u, 1442u];
            for (var i = 0; i < excludedIds.Length; i++)
                Assert.DoesNotContain(excludedIds[i], ownedActions);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ExplicitLuminaDurations_AndSourceActorOrigins_MatchAllEightCasts()
    {
        using var loaded = LoadT14cScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = ArenaCenter + new Vector2(2f, -3f);
            var groundPos = ArenaCenter + new Vector2(-5f, 6f);
            var selfPos = ArenaCenter + new Vector2(0f, 8f);
            var tankPos = ArenaCenter + new Vector2(0f, -8f);
            var party = MakeParty(selfPos, tankPos);

            (uint Aid, HazardKind Kind, float P1, float P2, float Dur, Vector2 ExpectedOrigin)[] cases =
            [
                (AidRamsKeeper, HazardKind.Circle, 6f, 0f, 3.0f, groundPos),
                (AidRamsKeeperFast, HazardKind.Circle, 6f, 0f, 2.5f, groundPos),
                (AidDragonsVoiceFast, HazardKind.Donut, 30f, 8f, 2.0f, bossPos),
                (AidDragonsVoice, HazardKind.Donut, 30f, 8f, 4.5f, bossPos),
                (AidRamsVoice, HazardKind.Circle, 9.7f, 0f, 3.0f, bossPos),
                (AidScorpionsSting, HazardKind.Cone, 9.7f, 0.785f, 2.0f, bossPos),
                (AidRamsBreath, HazardKind.Cone, 9.7f, 1.047f, 2.0f, bossPos),
                (AidDragonsBreath, HazardKind.Cone, 9.7f, 1.047f, 2.0f, bossPos)
            ];

            for (var c = 0; c < cases.Length; c++)
            {
                var tc = cases[c];
                module.ResetRun();
                tracker.Reset();
                sink.BeginFrame(0f);

                var nowMs = (c + 1) * 10_000L;
                var tStart = Step(module, tracker, sink, nowMs, ref frameIdx, selfPos,
                    MakeActors(bossPos, tankPos, bossCasting: true, bossCastActionId: tc.Aid, bossCastRemainingMs: (int)(tc.Dur * 1000f)),
                    party,
                    [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, tc.Aid, nowMs, (ushort)(c * 2 + 1), (ulong)(c * 2 + 1)) { EffectPositionYalms = new Vector3(groundPos.X, 0f, groundPos.Y) }]);

                var found = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == tc.Aid)
                    {
                        found = true;
                        Assert.Equal(tc.Kind, sink.Hazards[i].Kind);
                        Assert.Equal(tc.P1, sink.Hazards[i].Param1, 2);
                        if (tc.P2 > 0f)
                            Assert.Equal(tc.P2, sink.Hazards[i].Param2, 2);
                        Assert.Equal(tc.Dur, sink.Hazards[i].EndSec - tStart, 1);
                        Assert.True(Vector2.Distance(sink.Hazards[i].Origin, tc.ExpectedOrigin) < 0.05f,
                            $"Action {tc.Aid} origin mismatch: expected {tc.ExpectedOrigin}, actual {sink.Hazards[i].Origin}.");
                    }
                }
                Assert.True(found, $"Expected hazard for action {tc.Aid}.");

                Step(module, tracker, sink, nowMs + (long)(tc.Dur * 1000f), ref frameIdx, selfPos,
                    MakeActors(bossPos, tankPos, bossCasting: true, bossCastActionId: AidRamsVoiceWide),
                    party,
                    [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, tc.Aid, nowMs + (long)(tc.Dur * 1000f), (ushort)(c * 2 + 2), (ulong)(c * 2 + 2))]);
                var stillPresent = false;
                for (var i = 0; i < sink.Hazards.Length; i++)
                {
                    if (sink.HazardMeta[i].ActionId == tc.Aid)
                        stillPresent = true;
                }
                Assert.False(stillPresent, $"Expected action {tc.Aid} to clear on CastFinished.");
            }
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void LionsBreathCleave_ScopedToBoss_AndRamsVoiceWideHintResets()
    {
        using var loaded = LoadT14cScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var frameIdx = 1UL;
            var bossPos = ArenaCenter;
            var selfPos = ArenaCenter + new Vector2(0f, 8f);
            var tankPos = ArenaCenter + new Vector2(0f, -8f);
            var party = MakeParty(selfPos, tankPos);

            // Boss + non-boss orb both alive -> only 1 frontal cone (from boss 0x6A3u).
            Step(module, tracker, sink, 10_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, includeOtherOrb: true), party, []);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(9.7f, sink.Hazards[0].Param1, 2);
            Assert.Equal(AidLionsBreath, sink.HazardMeta[0].ActionId);

            // Raidwide 1285 cast -> KnownRaidwideActionIds contains 1285u.
            Step(module, tracker, sink, 20_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, bossCasting: true, bossCastActionId: AidRamsVoiceWide, bossCastRemainingMs: 2_500),
                party,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidRamsVoiceWide, 20_000L, 1, 1UL)]);
            Assert.Contains(AidRamsVoiceWide, sink.KnownRaidwideActionIds.ToArray());

            module.ResetRun();
            tracker.Reset();
            sink.BeginFrame(0f);
            Step(module, tracker, sink, 25_000L, ref frameIdx, selfPos,
                MakeActors(bossPos, tankPos, bossCasting: true, bossCastActionId: AidRamsVoiceWide), party, []);
            Assert.Empty(sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
