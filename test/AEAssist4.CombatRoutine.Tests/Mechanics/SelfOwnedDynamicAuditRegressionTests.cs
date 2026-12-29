using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 全仓 SelfOwnedDynamic 审计修复回归测试：覆盖全部 14 个修复副本（16 份脚本、20 处错误标为 SelfOwnedDynamic
/// 导致 CooperativeHazardResolver 静默丢弃的规避/拉线/追击/墙体与队友保护危险区），验证发射确定性层级为
/// DeterministicStatic 且经 CooperativeHazardResolver 解析后不会被过滤。
/// </summary>
public sealed class SelfOwnedDynamicAuditRegressionTests
{
    private const ulong PlayerId = 1001UL;
    private const ulong AllyId = 1002UL;
    private const ulong BossId = 2001UL;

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

    private static EncounterScriptLoadResult LoadDutyScript(string dutyKey, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_so_audit_{dutyKey}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptsDir = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", dutyKey, "scripts");
        var files = Directory.GetFiles(scriptsDir, "*.cs", SearchOption.TopDirectoryOnly);
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles(files, tempCacheDir);
        Assert.True(loaded.Succeeded, $"Duty script '{dutyKey}' compile failed: {loaded.ErrorSummary}");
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

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        uint territoryId,
        Vector3 playerPos,
        JobId playerJob = JobId.Samurai,
        JobRole playerRole = JobRole.MeleeDps,
        EntitySnapshot[]? entities = null,
        PartyMemberSnapshot[]? party = null,
        CombatEvent[]? events = null) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Player = new PlayerSnapshot(PlayerId, playerJob, 100, playerPos, 0f,
                160_000u, 160_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            {
                Role = playerRole
            },
            Entities = entities ?? [],
            Party = party ?? [],
            Events = new CombatEventBatch(Math.Max(0L, sampledAtMs - 20L), sampledAtMs, new EventLoss(EventLossKind.Complete, null), events ?? [])
        };

    private static EntitySnapshot MakeBoss(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float facing = 0f,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        Vector3? castLocation = null,
        float? castRotation = null,
        ulong castTargetId = 0UL,
        ulong currentTargetId = 0UL,
        float hitboxRadius = 4f) =>
        new(objectId, dataId, CombatEntityCategory.Hostile, pos, hitboxRadius, facing,
            IsMoving: false, IsCasting: castActionId != 0u, CastActionId: castActionId, CastRemainingMs: castRemainingMs,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 10_000_000u, MaxHp: 10_000_000u, CurrentMp: 0u, MaxMp: 0u, CurrentTargetObjectId: currentTargetId != 0UL ? currentTargetId : castTargetId)
        {
            IsBoss = true,
            CastLocation = castLocation,
            CastRotation = castRotation ?? facing,
            CastTargetObjectId = castTargetId
        };

    private static EntitySnapshot MakeActor(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        CombatEntityCategory category = CombatEntityCategory.Hostile,
        bool isHostile = true,
        bool isTargetable = true,
        float facing = 0f,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        ulong castTargetId = 0UL,
        ulong currentTargetId = 0UL,
        byte eventState = 0) =>
        new(objectId, dataId, category, pos, 1f, facing,
            IsMoving: false, IsCasting: castActionId != 0u, CastActionId: castActionId, CastRemainingMs: castRemainingMs,
            IsTargetable: isTargetable, IsHostile: isHostile, IsDead: false, InCombat: true,
            CurrentHp: 100_000u, MaxHp: 100_000u, CurrentMp: 0u, MaxMp: 0u, CurrentTargetObjectId: currentTargetId != 0UL ? currentTargetId : castTargetId)
        {
            CastRotation = facing,
            CastTargetObjectId = castTargetId,
            EventState = eventState
        };

    private static PartyMemberSnapshot MakeAlly(ulong objectId, byte slot, Vector3 pos, JobId job = JobId.WhiteMage) =>
        new(slot, objectId, job, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true
        };

    private static EncounterMechanicSink StepScript(
        IEncounterScript script,
        EncounterWorldTracker tracker,
        in CombatFrame frame,
        out float nowSec)
    {
        EncounterModule? active;
        if (script is MultiBossEncounterScript multi)
        {
            active = multi.SyncActiveBoss(in frame);
            Assert.NotNull(active);
        }
        else
        {
            active = Assert.IsAssignableFrom<EncounterModule>(script);
        }

        var world = tracker.ProcessFrame(in frame, active);
        nowSec = world.NowSec;
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return sink;
    }

    private static CooperativeResolveOutput ResolveThroughCooperative(
        EncounterMechanicSink sink,
        Vector2 selfPos,
        float nowSec,
        out HazardPrimitive[] resolvedHazards)
    {
        var resolver = new CooperativeHazardResolver();
        var kinematics = new AllyKinematicsTracker();
        Span<HazardPrimitive> resolved = new HazardPrimitive[Math.Max(16, sink.Hazards.Length)];
        Span<CooperativeHazardVisual> visuals = stackalloc CooperativeHazardVisual[Math.Max(16, sink.Hazards.Length)];
        var summary = resolver.Resolve(
            sink.Hazards,
            kinematics,
            SrdResolverOptions.Default,
            selfPos,
            6f,
            nowSec,
            0.25f,
            resolved,
            visuals);
        resolvedHazards = resolved[..summary.ResolvedHazardCount].ToArray();
        return summary;
    }

    [Fact]
    public void A11cetus_MucusBombTether_EmitsDeterministicPartnerRepulsionAndResolves()
    {
        using var loaded = LoadDutyScript("a11cetus", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x13F1u, new Vector3(0f, 0f, 0f));
            var allyPos = new Vector3(4f, 0f, 0f);
            var ally = MakeAlly(AllyId, 1, allyPos);
            var frame = BuildFrame(10_000L, 508u, new Vector3(2f, 0f, 0f),
                entities: [boss],
                party: [ally],
                events: [new CombatEvent(CombatEventKind.Tether, PlayerId, 44u, 10_000L, 1, 1, TargetObjectId: AllyId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 12f) < 0.01f
                && Vector2.Distance(h.Origin, new Vector2(allyPos.X, allyPos.Z)) < 0.01f);

            var summary = ResolveThroughCooperative(sink, new Vector2(2f, 0f), nowSec, out var resolved);
            Assert.True(summary.ResolvedHazardCount >= 1);
            Assert.Contains(resolved, h => h.Kind == HazardKind.Circle && MathF.Abs(h.Param1 - 12f) < 0.01f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ba1art_BA1ArtGloryUnearthed_SelfChaserEmitsDeterministicAndResolves()
    {
        using var loaded = LoadDutyScript("ba1art", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x265Au, new Vector3(-280f, 0f, -150f));
            var playerPos = new Vector3(-275f, 0f, -150f);
            var frame = BuildFrame(10_000L, 827u, playerPos,
                entities: [boss],
                events:
                [
                    new CombatEvent(CombatEventKind.Headmarker, PlayerId, 92u, 10_000L, 1, 1, TargetObjectId: PlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, BossId, 14636u, 10_000L, 1, 2, TargetObjectId: PlayerId)
                    {
                        EffectPositionYalms = playerPos
                    }
                ]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.NotEmpty(sink.Hazards.ToArray());
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.Certainty == HazardCertainty.SelfOwnedDynamic);
            Assert.Contains(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && h.Certainty == HazardCertainty.DeterministicStatic);

            var summary = ResolveThroughCooperative(sink, new Vector2(playerPos.X, playerPos.Z), nowSec, out _);
            Assert.True(summary.ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ba1art_HydatosOvniIonStorm_SelfTargetEmitsDeterministicBossRepulsionAndResolves()
    {
        using var loaded = LoadDutyScript("ba1art", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var bossPos = new Vector3(100f, 0f, 100f);
            var boss = MakeBoss(BossId, 0x2685u, bossPos);
            var playerPos = new Vector3(105f, 0f, 100f);
            var frame = BuildFrame(10_000L, 827u, playerPos,
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.Headmarker, PlayerId, 111u, 10_000L, 1, 1, TargetObjectId: PlayerId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 40f) < 0.01f
                && Vector2.Distance(h.Origin, new Vector2(bossPos.X, bossPos.Z)) < 0.01f);

            var summary = ResolveThroughCooperative(sink, new Vector2(playerPos.X, playerPos.Z), nowSec, out var resolved);
            Assert.True(summary.ResolvedHazardCount >= 1);
            Assert.Contains(resolved, h => MathF.Abs(h.Param1 - 40f) < 0.01f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Cll1brionac_DuelsGabrielAndLyon_EdgeBaitsEmitDeterministicAndResolve()
    {
        using var loaded = LoadDutyScript("cll1brionac4thlegionhelldiver", out var cacheDir);
        try
        {
            // 1. Duel 1 Gabriel: Magitek Cannon Chase (Icon 197) + Infrared Homing Missile (Status 1253)
            var tracker = new EncounterWorldTracker();
            var gabrielCenter = new Vector3(631f, 0f, 687f);
            var gabriel = MakeBoss(BossId, 0x2DB7u, gabrielCenter);
            var fCannon = BuildFrame(10_000L, 920u, gabrielCenter,
                entities: [gabriel],
                events: [new CombatEvent(CombatEventKind.Headmarker, PlayerId, 197u, 10_000L, 1, 1, TargetObjectId: PlayerId)]);
            var sinkCannon = StepScript(loaded.Script!, tracker, in fCannon, out var nowCannon);
            Assert.Contains(sinkCannon.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 13.5f) < 0.01f);
            Assert.True(ResolveThroughCooperative(sinkCannon, new Vector2(631f, 687f), nowCannon, out _).ResolvedHazardCount >= 1);

            loaded.Script!.ResetRun();
            tracker.Reset();
            var fPrey = BuildFrame(20_000L, 920u, gabrielCenter,
                entities: [gabriel],
                events: [new CombatEvent(CombatEventKind.StatusApplied, BossId, 1253u, 20_000L, 2, 1, TargetObjectId: PlayerId)]);
            var sinkPrey = StepScript(loaded.Script!, tracker, in fPrey, out var nowPrey);
            Assert.Contains(sinkPrey.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 13.5f) < 0.01f);
            Assert.True(ResolveThroughCooperative(sinkPrey, new Vector2(631f, 687f), nowPrey, out _).ResolvedHazardCount >= 1);

            // 2. Duel 2 Lyon: Dynastic Flame (Tether 5)
            loaded.Script!.ResetRun();
            tracker.Reset();
            var lyonCenter = new Vector3(211f, 0f, 380f);
            var lyon = MakeBoss(BossId + 1UL, 0x2E8Du, lyonCenter);
            var fOrbs = BuildFrame(30_000L, 920u, lyonCenter,
                entities: [lyon],
                events: [new CombatEvent(CombatEventKind.Tether, BossId + 1UL, 5u, 30_000L, 3, 1, TargetObjectId: PlayerId)]);
            var sinkOrbs = StepScript(loaded.Script!, tracker, in fOrbs, out var nowOrbs);
            Assert.Contains(sinkOrbs.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 18f) < 0.01f);
            Assert.True(ResolveThroughCooperative(sinkOrbs, new Vector2(211f, 380f), nowOrbs, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Criticalengagement_CE64EscortAndDuel5Chaser_EmitDeterministicAndResolve()
    {
        using var loaded = LoadDutyScript("criticalengagement", out var cacheDir);
        try
        {
            // 1. CE64 Feeling the Burn: Escort ally-protection cones
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x31A0u, new Vector3(0f, 0f, 0f));
            var escortId = 3001UL;
            var escort = MakeActor(escortId, 0x31A1u, new Vector3(0f, 0f, -10f), currentTargetId: PlayerId);
            var ally = MakeAlly(AllyId, 1, new Vector3(0f, 0f, 5f));
            var fCe64 = BuildFrame(10_000L, 975u, new Vector3(0f, 0f, 10f),
                entities: [boss, escort],
                party: [ally],
                events: [new CombatEvent(CombatEventKind.StatusApplied, escortId, 2056u, 10_000L, 1, 1, TargetObjectId: escortId)]);
            var sinkCe64 = StepScript(loaded.Script!, tracker, in fCe64, out var nowCe64);
            Assert.Contains(sinkCe64.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Cone
                && h.Certainty == HazardCertainty.DeterministicStatic
                && h.OwnerEntityId == AllyId);
            Assert.True(ResolveThroughCooperative(sinkCe64, new Vector2(0f, 10f), nowCe64, out _).ResolvedHazardCount >= 1);

            // 2. Duel 5 Menenius: Proactive Munition stepping chaser
            loaded.Script!.ResetRun();
            tracker.Reset();
            var menenius = MakeBoss(BossId + 1UL, 0x31C4u, new Vector3(100f, 0f, 100f));
            var playerPos = new Vector3(105f, 0f, 100f);
            var fDuel5 = BuildFrame(20_000L, 975u, playerPos,
                entities: [menenius],
                events: [new CombatEvent(CombatEventKind.Headmarker, PlayerId, 197u, 20_000L, 2, 1, TargetObjectId: PlayerId)]);
            var sinkDuel5 = StepScript(loaded.Script!, tracker, in fDuel5, out var nowDuel5);
            Assert.NotEmpty(sinkDuel5.Hazards.ToArray());
            Assert.DoesNotContain(sinkDuel5.Hazards.ToArray(), h => h.Certainty == HazardCertainty.SelfOwnedDynamic);
            Assert.Contains(sinkDuel5.Hazards.ToArray(), h => h.Kind == HazardKind.Circle && h.Certainty == HazardCertainty.DeterministicStatic);
            Assert.True(ResolveThroughCooperative(sinkDuel5, new Vector2(playerPos.X, playerPos.Z), nowDuel5, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void D13sohrKhai_BurningBrightWallProtectionCones_EmitDeterministicAndResolve()
    {
        using var loaded = LoadDutyScript("d13sohr_khai", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x155Cu, new Vector3(400f, 0f, 100f),
                castActionId: 6011u, castRemainingMs: 3_000L, castTargetId: PlayerId);
            var wall1 = MakeActor(3001UL, 0x155Eu, new Vector3(410f, 0f, 100f), isHostile: false);
            var wall2 = MakeActor(3002UL, 0x155Eu, new Vector3(400f, 0f, 110f), isHostile: false);
            var frame = BuildFrame(10_000L, 555u, new Vector3(415f, 0f, 100f),
                entities: [boss, wall1, wall2],
                events: [new CombatEvent(CombatEventKind.CastStarted, BossId, 6011u, 10_000L, 1, 1, TargetObjectId: PlayerId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Cone
                && h.Certainty == HazardCertainty.DeterministicStatic
                && h.OwnerEntityId == 3001UL);
            Assert.True(ResolveThroughCooperative(sink, new Vector2(415f, 100f), nowSec, out _).ResolvedHazardCount >= 2);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void D14saintMociannesArboretumHard_QuagmireCleanPlatforms_EmitDeterministicAndResolve()
    {
        using var loaded = LoadDutyScript("d14saint_mociannes_arboretum_hard", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x242Bu, new Vector3(352.63f, 0f, -350.73f));
            var playerPos = new Vector3(352.63f, 0f, -362.04f);
            var frame = BuildFrame(10_000L, 788u, playerPos,
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.Headmarker, PlayerId, 139u, 10_000L, 1, 1, TargetObjectId: PlayerId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            var platformHazards = sink.Hazards.ToArray();
            Assert.Equal(4, platformHazards.Length);
            Assert.All(platformHazards, h => Assert.Equal(HazardCertainty.DeterministicStatic, h.Certainty));
            Assert.Equal(4, ResolveThroughCooperative(sink, new Vector2(playerPos.X, playerPos.Z), nowSec, out _).ResolvedHazardCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void D16greatGubalLibraryHard_SloshBait_EmitsDeterministicBossRepulsionAndResolves()
    {
        using var loaded = LoadDutyScript("d16great_gubal_library_hard", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var bossPos = new Vector3(0f, 0f, 0f);
            var boss = MakeBoss(BossId, 0x176Bu, bossPos, castActionId: 6471u, castRemainingMs: 5_000L, castTargetId: PlayerId);
            var frame = BuildFrame(10_000L, 578u, new Vector3(5f, 0f, 0f),
                entities: [boss],
                events: [new CombatEvent(CombatEventKind.CastStarted, BossId, 6471u, 10_000L, 1, 1, TargetObjectId: PlayerId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 18f) < 0.01f);
            Assert.True(ResolveThroughCooperative(sink, new Vector2(5f, 0f), nowSec, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Theory]
    [InlineData("deepdungeon_593", 593u, 7089u)]
    [InlineData("deepdungeon_603", 603u, 7156u)]
    public void DeepdungeonValfodr_ShadowCones_EmitDeterministicAndResolve(string dutyKey, uint territoryId, uint valfodrActionId)
    {
        using var loaded = LoadDutyScript(dutyKey, out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x1800u, new Vector3(-300f, 0f, -300f),
                castActionId: valfodrActionId, castRemainingMs: 4_000L, castTargetId: PlayerId);
            var voidzone = MakeActor(3001UL, 2000270u, new Vector3(-285f, 0f, -300f), isHostile: false, isTargetable: false);
            var frame = BuildFrame(10_000L, territoryId, new Vector3(-295f, 0f, -300f),
                entities: [boss, voidzone],
                events: [new CombatEvent(CombatEventKind.CastStarted, BossId, valfodrActionId, 10_000L, 1, 1, TargetObjectId: PlayerId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Cone
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 100f) < 0.01f);
            Assert.True(ResolveThroughCooperative(sink, new Vector2(-295f, -300f), nowSec, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Theory]
    [InlineData("deepdungeon_594", 594u)]
    [InlineData("deepdungeon_604", 604u)]
    public void DeepdungeonBossInPuddle_KeepoutCircle_EmitsDeterministicAndResolves(string dutyKey, uint territoryId)
    {
        using var loaded = LoadDutyScript(dutyKey, out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x1801u, new Vector3(-300f, 0f, -300f), currentTargetId: PlayerId);
            var puddle = MakeActor(3001UL, 2005400u, new Vector3(-300f, 0f, -300f), isHostile: false, isTargetable: false);
            var frame = BuildFrame(10_000L, territoryId, new Vector3(-298f, 0f, -300f),
                entities: [boss, puddle]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && h.Param1 > 10f);
            Assert.True(ResolveThroughCooperative(sink, new Vector2(-298f, -300f), nowSec, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Deepdungeon602_FanaticZombieAvoidance_EmitsDeterministicAndResolves()
    {
        using var loaded = LoadDutyScript("deepdungeon_602", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x181Cu, new Vector3(-300f, 0f, -300f));
            var zombie = MakeActor(3001UL, 0x18EDu, new Vector3(-296f, 0f, -300f));
            var frame = BuildFrame(10_000L, 602u, new Vector3(-295f, 0f, -300f),
                playerJob: JobId.Bard,
                playerRole: JobRole.RangedDps,
                entities: [boss, zombie]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            var hazards = sink.Hazards.ToArray();
            Assert.Equal(2, hazards.Length);
            Assert.All(hazards, h => Assert.Equal(HazardCertainty.DeterministicStatic, h.Certainty));
            Assert.Equal(2, ResolveThroughCooperative(sink, new Vector2(-295f, -300f), nowSec, out _).ResolvedHazardCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Theory]
    [InlineData(1236u)]
    [InlineData(1237u)]
    public void T04gauntlet_ClockworkRookGravityThrustAndPox_EmitDeterministicAndResolve(uint actionId)
    {
        using var loaded = LoadDutyScript("t04gauntlet", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var rook = MakeActor(3001UL, 0x7E3u, new Vector3(0f, 0f, 0f),
                facing: 0f, castActionId: actionId, castRemainingMs: 3_000L, castTargetId: PlayerId);
            var frame = BuildFrame(10_000L, 244u, new Vector3(0f, 0f, 5f),
                entities: [rook]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Rect
                && h.Certainty == HazardCertainty.DeterministicStatic
                && h.OwnerEntityId == 3001UL);
            Assert.True(ResolveThroughCooperative(sink, new Vector2(0f, 5f), nowSec, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T05twintania_LiquidHellAllyKeepout_EmitsDeterministicAndResolves()
    {
        using var loaded = LoadDutyScript("t05twintania", out var cacheDir);
        try
        {
            var tracker = new EncounterWorldTracker();
            var boss = MakeBoss(BossId, 0x7E5u, new Vector3(0f, 0f, 0f));
            var allyPos = new Vector3(8f, 0f, 0f);
            var ally = MakeAlly(AllyId, 1, allyPos);
            var frame = BuildFrame(10_000L, 245u, new Vector3(6f, 0f, 0f),
                entities: [boss],
                party: [ally],
                events: [new CombatEvent(CombatEventKind.ActionEffect, BossId, 1457u, 10_000L, 1, 1, TargetObjectId: PlayerId)]);

            var sink = StepScript(loaded.Script!, tracker, in frame, out var nowSec);
            Assert.Contains(sink.Hazards.ToArray(), h =>
                h.Kind == HazardKind.Circle
                && h.Certainty == HazardCertainty.DeterministicStatic
                && MathF.Abs(h.Param1 - 6f) < 0.01f
                && Vector2.Distance(h.Origin, new Vector2(allyPos.X, allyPos.Z)) < 0.01f);
            Assert.True(ResolveThroughCooperative(sink, new Vector2(6f, 0f), nowSec, out _).ResolvedHazardCount >= 1);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
