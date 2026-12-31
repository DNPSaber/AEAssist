using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>d05aitiascope</c> (The Aitiascope, Territory 978, CFC 786):
/// covers all 3 bosses (Livia, Rhitahtyn, Amon) via <see cref="MultiBossEncounterScript.SyncActiveBoss(in CombatFrame)"/>,
/// verifying bounded arenas matching flow.json, all 14 SimpleAoeComponent instances (including 25680u 11s,
/// 25692u 11s, 27756u 14.7s, 25695u 8s, 25668u/25696u/25697u 7s) with explicit CN Lumina durations and
/// SourceActor origins for all ta=false/range=0 casts, three-bucket ownership, and CastFinished cleanup.
/// </summary>
public sealed class D05AitiascopeMechanicsTests
{
    private const uint TerritoryAitiascope = 978u;
    private const uint OidLivia = 0x3469u;
    private const uint OidRhitahtyn = 0x346Bu;
    private const uint OidAmon = 0x346Eu;

    private static readonly Vector2 LiviaCenter = new(-6f, 471f);
    private static readonly Vector2 RhitahtynCenter = new(11f, 144f);
    private static readonly Vector2 AmonCenter = new(11f, -490f);

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong AllyPlayerId = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_d05aitiascope_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "d05aitiascope", "scripts", "D05aitiascopeEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"d05aitiascope script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeEntity(
        ulong objectId,
        uint dataId,
        Vector2 posXZ,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isTargetable = true,
        bool isHostile = true,
        ulong? currentTargetObjectId = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: category,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: category == CombatEntityCategory.PartyMember ? 0.5f : 3f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: false,
        CastActionId: null,
        CastRemainingMs: null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: true,
        CurrentHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        MaxHp: category == CombatEntityCategory.PartyMember ? 100_000u : 2_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: currentTargetObjectId)
    {
        ObjectKind = category == CombatEntityCategory.PartyMember ? EntityObjectKind.Player : EntityObjectKind.BattleNpc
    };

    private static float Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot[] entities,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryAitiascope, frameIdx++),
            Player = new PlayerSnapshot(
                SelfPlayerId,
                JobId.Viper,
                89,
                new Vector3(playerXZ.X, 0f, playerXZ.Y),
                0f,
                100_000u,
                100_000u,
                10_000u,
                10_000u,
                false,
                false,
                null,
                null,
                false,
                true,
                BossEntityId)
            {
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Viper, 89, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MeleeDps,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, AllyPlayerId, JobId.Paladin, 89, 140_000u, 140_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
            },
            Statuses = Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };

        var active = script.SyncActiveBoss(in frame);
        var world = tracker.ProcessFrame(in frame, active);
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return world.NowSec;
    }

    private static void VerifyAoeCases(
        MultiBossEncounterScript script,
        uint bossOid,
        Vector2 arenaCenter,
        Vector2 sourcePos,
        Vector3 castLoc,
        (uint Aid, Vector2 ExpectedOrigin, float ExpectedDur)[] cases)
    {
        var tracker = new EncounterWorldTracker();
        var sink = new EncounterMechanicSink();
        ulong frameIdx = 1UL;
        var boss = MakeEntity(BossEntityId, bossOid, sourcePos, currentTargetObjectId: AllyPlayerId);
        var ally = MakeEntity(AllyPlayerId, 0u, arenaCenter, category: CombatEntityCategory.PartyMember, isHostile: false);

        long nowMs = 10_000L;
        ushort seq = 1;
        ulong evId = 1UL;
        foreach (var (aid, expectedOrigin, expectedDur) in cases)
        {
            var t0 = Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, aid, nowMs, seq++, evId++) { EffectPositionYalms = castLoc }]);

            var found = false;
            var hazards = sink.Hazards;
            var meta = sink.HazardMeta;
            for (var i = 0; i < hazards.Length; i++)
            {
                if (meta[i].ActionId != aid)
                    continue;
                found = true;
                Assert.Equal(expectedOrigin, hazards[i].Origin);
                Assert.Equal(t0 + expectedDur, hazards[i].EndSec, precision: 2);
            }
            Assert.True(found, $"Expected hazard for actionId {aid} on boss 0x{bossOid:X}");

            nowMs += (long)(expectedDur * 1000f) + 500L;
            Step(script, tracker, sink, nowMs, ref frameIdx, arenaCenter, arenaCenter,
                [boss, ally],
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, aid, nowMs, seq++, evId++)]);

            var postMeta = sink.HazardMeta;
            for (var i = 0; i < postMeta.Length; i++)
                Assert.NotEqual(aid, postMeta[i].ActionId);
            nowMs += 1_000L;
        }
    }

    [Fact]
    public void Boss1Livia_SimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            Assert.Equal("d05aitiascope", script.DutyKey);
            Assert.Equal(TerritoryAitiascope, script.TerritoryId);

            var src = new Vector2(-10f, 466f);
            var castPos = new Vector3(2f, 0f, 478f);
            VerifyAoeCases(script, OidLivia, LiviaCenter, src, castPos,
            [
                (25676u, new Vector2(castPos.X, castPos.Z), 4f),
                (25674u, new Vector2(castPos.X, castPos.Z), 5f),
                (25668u, new Vector2(castPos.X, castPos.Z), 7f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidLivia, LiviaCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, LiviaCenter, LiviaCenter, [boss], []);
            foreach (var aid in new[] { 25668u, 25670u, 25671u, 25672u, 25673u, 25674u, 25676u, 25677u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B1 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss2Rhitahtyn_SimpleAoesIncludingShieldSkewer11sAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(6f, 139f);
            var castPos = new Vector3(18f, 0f, 152f);
            VerifyAoeCases(script, OidRhitahtyn, RhitahtynCenter, src, castPos,
            [
                (25687u, new Vector2(castPos.X, castPos.Z), 3f),
                (25679u, new Vector2(castPos.X, castPos.Z), 4f),
                (25680u, new Vector2(castPos.X, castPos.Z), 11f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidRhitahtyn, RhitahtynCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, RhitahtynCenter, RhitahtynCenter, [boss], []);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
            foreach (var aid in new[] { 25679u, 25680u, 25684u, 25685u, 25686u, 25687u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B2 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Amon_AllEightSimpleAoesAndOwnershipAreExact()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var src = new Vector2(6f, -495f);
            var castPos = new Vector3(18f, 0f, -482f);
            var castXZ = new Vector2(castPos.X, castPos.Z);
            VerifyAoeCases(script, OidAmon, AmonCenter, src, castPos,
            [
                (25691u, castXZ, 5f),
                (25692u, castXZ, 11f),
                (25690u, castXZ, 5f),
                (25697u, castXZ, 7f),
                (25696u, castXZ, 7f),
                (25704u, castXZ, 4f),
                (25695u, castXZ, 8f),
                (27756u, src, 14.7f)
            ]);

            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var boss = MakeEntity(BossEntityId, OidAmon, AmonCenter, currentTargetObjectId: AllyPlayerId);
            Step(script, tracker, sink, 50_000L, ref frameIdx, AmonCenter, AmonCenter, [boss], []);
            foreach (var aid in new[] { 25690u, 25691u, 25692u, 25695u, 25696u, 25697u, 25700u, 25701u, 25702u, 25704u, 27756u })
                Assert.True(ContainsId(sink.EngineOwnedActionIds, aid), $"Missing B3 owned actionId {aid}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Boss3Amon_CurtainCallIceShelter_SkipsPreMapEffectAndPullsMeleeIntoCoreShadow()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            var bossPos = new Vector2(11f, -510f);
            var icePos = new Vector2(11f, -490f);
            var playerStart = new Vector2(18.178f, -491.192f);

            var boss = MakeEntity(BossEntityId, OidAmon, bossPos, currentTargetObjectId: AllyPlayerId);
            var ice = MakeEntity(0x4000_0200UL, 0x3470u, icePos, category: CombatEntityCategory.Friendly, isTargetable: false, isHostile: false) with
            {
                HitboxRadiusYalms = 6.5f
            };
            var allyXZ = new Vector2(11.032f, -478.721f);
            var ally = MakeEntity(AllyPlayerId, 0u, allyXZ, category: CombatEntityCategory.PartyMember, isHostile: false);

            // 1. 25702 读条开始但 MapEffect(5, 0x00020001) 尚未到达前，不得发射零掩体必死危险。
            Step(script, tracker, sink, 77_355L, ref frameIdx, playerStart, allyXZ,
                [boss, ice, ally],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, 25702u, 77_355L, 1, 1UL) { EffectPositionYalms = new Vector3(10.971f, -236f, -510.002f) }]);
            Assert.Equal(0, sink.Hazards.Length);

            // 2. MapEffect(5, 0x00020001) 到达后，应发射带 6.5y 冰柱与 0.55f 阴影缩放的 LoS 危险并切入 CurtainCallArena。
            var nowSec = Step(script, tracker, sink, 104_123L, ref frameIdx, playerStart, allyXZ,
                [boss, ice, ally],
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 104_123L, 2, 2UL, AuxiliaryValue: 0x05u)]);

            var losIdx = -1;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 25702u)
                {
                    losIdx = i;
                    break;
                }
            }
            Assert.True(losIdx >= 0, "Expected 25702 LoS hazard after MapEffect(5, 0x00020001).");
            var losHazard = sink.Hazards[losIdx];
            Assert.Equal(HazardKind.LineOfSight, losHazard.Kind);
            Assert.Equal(0.55f, losHazard.LoSBlockerShadowRadiusScale, precision: 3);

            // 实测必死外沿 (17.698, -487.644) 与擦边点 (17.113, -485.697) 均须判为不安全。
            Assert.True(losHazard.SignedDistance(new Vector2(17.698f, -487.644f)) < 0f);
            Assert.True(losHazard.SignedDistance(new Vector2(17.113f, -485.697f)) < 0f);

            // 3. 近战在 (18.178, -491.192) 求解躲避时必须稳稳落入冰柱正后方核心阴影区而非外侧擦边。
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var cfg = SolverConfig.Default;
            var player = SolverPlayerState.Standing(playerStart, 6.0f);
            ReadOnlySpan<HazardPrimitive> hazards = [losHazard];
            var result = solver.Solve(ws, in domain, hazards, GoalSpec.None(), in player, nowSec, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, result.Tier);
            Assert.True(losHazard.SignedDistance(result.TargetPoint) >= cfg.SafetyMarginYalms - 0.05f,
                $"Expected safe target in shadow, got {result.TargetPoint} sd={losHazard.SignedDistance(result.TargetPoint):F2}");
            Assert.True(Vector2.Distance(result.TargetPoint, icePos) >= 6.5f);
            Assert.True(MathF.Abs(result.TargetPoint.X - icePos.X) <= 5.0f,
                $"Expected target inside core shadow behind ice pillar, got {result.TargetPoint}");
        }
        finally
        {
            loaded.Dispose();
            TryDeleteTempDir(tempDir);
        }
    }
}
