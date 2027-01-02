using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Regression and behavior tests for Asphodelos: The First Circle Normal (p1nerichthonios, Territory 1002).
/// Covers three-bucket ownership, zero P1S ID contamination, Gaoler's Flail 8.7s cones (28066/28067),
/// Pitiless Flail line bait + headmarker 1 (26085), True Holy stack + headmarker 62 (26087),
/// Heavy Hand tankbuster + headmarker 218 (26099), Intemperance debuff-aware quadrants (2739/2740),
/// and reset hygiene.
/// </summary>
public sealed class P1NErichthoniosMechanicsTests
{
    private const uint TerritoryP1N = 1002u;
    private const uint BossDataId = 0x3521u;

    private const uint AidFlailShellLeft = 26073u;
    private const uint AidFlailShellRight = 26074u;
    private const uint AidAetherflailShellA = 26079u;
    private const uint AidAetherflailShellB = 26080u;
    private const uint AidPitilessFlail = 26085u;
    private const uint AidTrueHolyShell = 26086u;
    private const uint AidTrueHoly = 26087u;
    private const uint AidShiningCells = 26089u;
    private const uint AidSlamShut = 26090u;
    private const uint AidAetherchain = 26091u;
    private const uint AidPyreticCell = 26092u;
    private const uint AidShiningCell = 26093u;
    private const uint AidIntemperance = 26094u;
    private const uint AidIntemperateTorment = 26095u;
    private const uint AidHotSpellFast = 26096u;
    private const uint AidColdSpellFast = 26097u;
    private const uint AidPainfulFlux = 26098u;
    private const uint AidHeavyHand = 26099u;
    private const uint AidWardersWrath = 26100u;
    private const uint AidHotSpell = 27845u;
    private const uint AidColdSpell = 27846u;
    private const uint AidPitilessFlailLock = 27925u;
    private const uint AidGaolersFlailA = 28066u;
    private const uint AidGaolersFlailB = 28067u;

    private const uint IconPitilessFlail = 1u;
    private const uint IconTrueHoly = 62u;
    private const uint IconHeavyHand = 218u;

    private const uint SidColdSpell = 2739u;
    private const uint SidHotSpell = 2740u;
    private const uint SidAetherchainElement = 2195u;
    private const ushort AetherchainParamFire = 332;
    private const ushort AetherchainParamLight = 333;

    private const ulong TankId = 0x10000001UL;
    private const ulong DpsId = 0x10000002UL;
    private const ulong BossEntityId = 0x40000100UL;
    private const ulong Helper1Id = 0x40000101UL;
    private const ulong Helper2Id = 0x40000102UL;
    private const ulong Helper3Id = 0x40000103UL;
    private const ulong Helper4Id = 0x40000104UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_p1n_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "p1nerichthonios", "scripts", "P1nerichthoniosEncounterScript.cs");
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

    private static EntitySnapshot MakeNpc(
        ulong objectId,
        uint dataId,
        Vector3 pos,
        float facing = 0f,
        bool isTargetable = true,
        bool isHostile = true,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
        ObjectId: objectId,
        DataId: dataId,
        Category: isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
        PositionYalms: pos,
        HitboxRadiusYalms: 1.0f,
        FacingRadians: facing,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: isCasting ? castActionId : null,
        CastRemainingMs: isCasting ? castRemainingMs : null,
        IsTargetable: isTargetable,
        IsHostile: isHostile,
        IsDead: false,
        InCombat: isHostile,
        CurrentHp: 1_000_000u,
        MaxHp: 1_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: null)
    {
        ObjectKind = EntityObjectKind.BattleNpc,
        CastLocation = castLocation,
        CastTotalMs = isCasting ? castTotalMs : null
    };

    private static PartyMemberSnapshot MakeMember(byte slot, ulong id, JobId job, JobRole role, Vector3 pos) =>
        new(slot, id, job, 90, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            Role = role,
            PositionYalms = pos
        };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        ulong selfId,
        JobId selfJob,
        JobRole selfRole,
        Vector2 selfXZ,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party,
        StatusSnapshot[] statuses,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryP1N, frameIdx++),
            Player = new PlayerSnapshot(
                selfId, selfJob, 90, new Vector3(selfXZ.X, 0f, selfXZ.Y), 0f,
                100_000u, 100_000u, 10_000u, 10_000u,
                false, false, null, null, false, true, BossEntityId)
            { Role = selfRole },
            Entities = entities,
            Party = party,
            Statuses = statuses,
            Events = new CombatEventBatch(
                Math.Max(0L, nowMs - 16L), nowMs, new EventLoss(EventLossKind.Complete, null), events)
        };
        var world = tracker.ProcessFrame(in frame, activeModule: module);
        sink.BeginFrame(world.NowSec);
        module.Update(in world);
        module.Emit(in world, sink);
        return world.NowSec;
    }

    [Fact]
    public void OwnershipBucketsAreCompleteAndFreeOfP1sContamination()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var boss = MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f));
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());

            var ownedActions = sink.EngineOwnedActionIds.ToArray();
            var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();

            uint[] requiredActions =
            [
                AidFlailShellLeft, AidFlailShellRight, AidAetherflailShellA, AidAetherflailShellB,
                AidPitilessFlail, AidTrueHolyShell, AidTrueHoly, AidShiningCells, AidSlamShut,
                AidAetherchain, AidPyreticCell, AidShiningCell,
                AidIntemperance, AidIntemperateTorment, AidHotSpellFast, AidColdSpellFast, AidPainfulFlux,
                AidHeavyHand, AidWardersWrath, AidHotSpell, AidColdSpell, AidPitilessFlailLock,
                AidGaolersFlailA, AidGaolersFlailB
            ];
            foreach (var aid in requiredActions)
                Assert.Contains(aid, ownedActions);

            uint[] p1sForbiddenActions =
            [
                26075u, 26076u, 26077u, 26078u, 26081u, 26082u, 26083u, 26084u,
                26088u, 26102u, 26103u, 26104u, 26105u
            ];
            foreach (var aid in p1sForbiddenActions)
                Assert.DoesNotContain(aid, ownedActions);

            Assert.Contains(IconPitilessFlail, ownedIcons);
            Assert.Contains(IconTrueHoly, ownedIcons);
            Assert.Contains(IconHeavyHand, ownedIcons);
            Assert.Empty(sink.EngineOwnedTetherIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void IntemperanceMarksSameElementAndCenterSeamDangerousAndLeavesOppositeSafe()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            // Actor positions are quadrant centers; CastLocation in game (CastType=12, ER=19, XA=19, rot=0)
            // is the north-edge midpoint of each quadrant.
            var swCenter = new Vector3(89.5f, 0f, 110.5f); // Hot (27845)
            var seCenter = new Vector3(110.5f, 0f, 110.5f); // Hot (27845)
            var neCenter = new Vector3(110.5f, 0f, 89.5f); // Cold (27846)
            var nwCenter = new Vector3(89.5f, 0f, 89.5f); // Cold (27846)

            var swCast = new Vector3(89.494f, 0f, 101f);
            var seCast = new Vector3(110.491f, 0f, 101f);
            var neCast = new Vector3(110.491f, 0f, 79.973f);
            var nwCast = new Vector3(89.494f, 0f, 79.973f);

            EntitySnapshot[] helpers =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f)),
                MakeNpc(Helper1Id, BossDataId, swCenter, isTargetable: false, isCasting: true, castActionId: AidHotSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: swCast),
                MakeNpc(Helper2Id, BossDataId, seCenter, isTargetable: false, isCasting: true, castActionId: AidHotSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: seCast),
                MakeNpc(Helper3Id, BossDataId, neCenter, isTargetable: false, isCasting: true, castActionId: AidColdSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: neCast),
                MakeNpc(Helper4Id, BossDataId, nwCenter, isTargetable: false, isCasting: true, castActionId: AidColdSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: nwCast)
            ];
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            var coldStatus = new StatusSnapshot[] { new(DpsId, SidColdSpell, BossEntityId, 12_000L, 1) };

            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), helpers, party, coldStatus,
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidHotSpell, 10_000L, 3, 1UL, TargetObjectId: Helper1Id) { EffectPositionYalms = swCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper2Id, AidHotSpell, 10_000L, 3, 2UL, TargetObjectId: Helper2Id) { EffectPositionYalms = seCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper3Id, AidColdSpell, 10_000L, 3, 3UL, TargetObjectId: Helper3Id) { EffectPositionYalms = neCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper4Id, AidColdSpell, 10_000L, 3, 4UL, TargetObjectId: Helper4Id) { EffectPositionYalms = nwCast }
            ]);

            // Cold player sees 2 Cold tiles + 1 center cross seam = 3 hazards; Hot SW/SE are safe!
            Assert.Equal(3, sink.Hazards.Length);
            var metas = sink.Hazards.ToArray();
            Assert.Equal(2, metas.Count(m => m.ActionId == AidColdSpell));
            Assert.Equal(1, metas.Count(m => m.ActionId == AidPainfulFlux));

            var hazards = sink.Hazards.ToArray();
            Assert.Contains(hazards, h => h.SignedDistance(new Vector2(nwCenter.X, nwCenter.Z)) < 0f);
            Assert.Contains(hazards, h => h.SignedDistance(new Vector2(neCenter.X, neCenter.Z)) < 0f);
            Assert.Contains(hazards, h => h.SignedDistance(new Vector2(100f, 100f)) < 0f);
            Assert.DoesNotContain(hazards, h => h.SignedDistance(new Vector2(swCenter.X, swCenter.Z)) < 0f);
            Assert.DoesNotContain(hazards, h => h.SignedDistance(new Vector2(seCenter.X, seCenter.Z)) < 0f);
            Assert.DoesNotContain(hazards, h => h.SignedDistance(new Vector2(97.536f, 111.617f)) < 0f);
            Assert.All(hazards, h => Assert.True(h.StartSec >= h.EndSec - 0.5f));

            // Flip player debuff to Hot -> now Hot SW/SE (including the live hit point 97.536, 111.617) are dangerous and Cold NW/NE are safe!
            var hotStatus = new StatusSnapshot[] { new(DpsId, SidHotSpell, BossEntityId, 12_000L, 1) };
            var tHot = Step(module, tracker, sink, 10_500L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(97.536f, 111.617f), helpers, party, hotStatus, Array.Empty<CombatEvent>());
            var metasHot = sink.Hazards.ToArray();
            Assert.Equal(2, metasHot.Count(m => m.ActionId == AidHotSpell));
            var hazardsHot = sink.Hazards.ToArray();
            Assert.Contains(hazardsHot, h => h.SignedDistance(new Vector2(swCenter.X, swCenter.Z)) < 0f);
            Assert.Contains(hazardsHot, h => h.SignedDistance(new Vector2(97.536f, 111.617f)) < 0f);
            Assert.DoesNotContain(hazardsHot, h => h.SignedDistance(new Vector2(nwCenter.X, nwCenter.Z)) < 0f);

            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var playerHot = SolverPlayerState.Standing(new Vector2(97.536f, 111.617f), 6f);
            var solveHot = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in playerHot, tHot, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solveHot.TargetPoint.Y < 99f, $"Expected north cold safe quadrant (<99), got {solveHot.TargetPoint}");

            // ResetRun clears all tiles cleanly.
            module.ResetRun();
            tracker.Reset();
            Step(module, tracker, sink, 15_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), Array.Empty<EntitySnapshot>(), party, Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void GaolersFlailAndHeavyHandAndPitilessFlailAndTrueHolyBehaveCorrectly()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            var bossPos = new Vector3(100f, 0f, 100f);
            var boss = MakeNpc(BossEntityId, BossDataId, bossPos);
            var helper = MakeNpc(Helper1Id, BossDataId, bossPos, facing: 0f, isTargetable: false, isCasting: true, castActionId: AidGaolersFlailA, castRemainingMs: 8700L, castTotalMs: 8700L, castLocation: bossPos);
            var party = new PartyMemberSnapshot[]
            {
                MakeMember(0, TankId, JobId.Paladin, JobRole.Tank, new Vector3(100f, 0f, 92f)),
                MakeMember(1, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 108f))
            };

            // Gaoler's Flail (28066) stays active past 4.0s (8.7s cast duration) and clears on CastFinished.
            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 108f), new EntitySnapshot[] { boss, helper }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidGaolersFlailA, 10_000L, 3, 1UL, TargetObjectId: Helper1Id) { EffectPositionYalms = bossPos },
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidFlailShellLeft, 10_000L, 3, 2UL, TargetObjectId: BossEntityId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Cone, sink.Hazards[0].Kind);
            Assert.Equal(AidGaolersFlailA, sink.Hazards[0].ActionId);

            Step(module, tracker, sink, 18_500L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 108f), new EntitySnapshot[] { boss, helper }, party, Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.Equal(1, sink.Hazards.Length);

            Step(module, tracker, sink, 18_800L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 108f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.CastFinished, Helper1Id, AidGaolersFlailA, 18_700L, 3, 3UL, TargetObjectId: Helper1Id),
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidFlailShellLeft, 18_700L, 3, 4UL, TargetObjectId: BossEntityId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);

            // Heavy Hand (26099 + Icon 218): registers tankbuster without self-dodge circle.
            Step(module, tracker, sink, 25_000L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.Headmarker, TankId, IconHeavyHand, 25_000L, 4, 5UL, TargetObjectId: TankId),
                new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidHeavyHand, 25_000L, 3, 6UL, TargetObjectId: TankId)
            ]);
            Assert.Contains(TankId, sink.ActiveTankBusterTargetIds.ToArray());
            Assert.Contains(TankId, sink.LiveTankBusterTargetIds.ToArray());
            Assert.True(sink.Hazards.IsEmpty);

            Step(module, tracker, sink, 30_200L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidHeavyHand, 30_100L, 3, 7UL, TargetObjectId: TankId)
            ]);
            // EncounterMechanicSink intentionally keeps ActiveTankBusterTargetIds through its grace window;
            // LiveTankBusterTargetIds resets every frame and verifies HeavyHandTankbusterComponent stopped emitting.
            Assert.DoesNotContain(TankId, sink.LiveTankBusterTargetIds.ToArray());

            // True Holy (Icon 62 + 26087) stays active past 5.1s (5.4s duration) and clears on ActionEffect.
            Step(module, tracker, sink, 40_000L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.Headmarker, DpsId, IconTrueHoly, 40_000L, 4, 8UL, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 45_200L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Step(module, tracker, sink, 45_300L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, Helper1Id, AidTrueHoly, 45_250L, 3, 9UL, TargetObjectId: DpsId)
            ]);
            Assert.False(sink.HasGoal);

            // Pitiless Flail (Icon 1 + 26085): clears cleanly on ActionEffect.
            Step(module, tracker, sink, 50_000L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.Headmarker, DpsId, IconPitilessFlail, 50_000L, 4, 10UL, TargetObjectId: DpsId)
            ]);
            Assert.Equal(1, sink.Hazards.Length);
            Assert.Equal(HazardKind.Rect, sink.Hazards[0].Kind);
            Assert.Equal(AidPitilessFlail, sink.Hazards[0].ActionId);
            Step(module, tracker, sink, 55_300L, ref frameIdx, TankId, JobId.Paladin, JobRole.Tank, new Vector2(100f, 92f), new EntitySnapshot[] { boss }, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidPitilessFlail, 55_250L, 3, 11UL, TargetObjectId: DpsId)
            ]);
            Assert.True(sink.Hazards.IsEmpty);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void Intemperance_MapEffectThreeWavesAndFutureFlip_GuidesSolverAcrossAllThreeWaves()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector3(100f, 0f, 100f);
            EntitySnapshot[] idle = [MakeNpc(BossEntityId, BossDataId, bossPos)];
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Astrologian, JobRole.Healer, new Vector3(98.88f, 0f, 106.31f)) };
            var coldStatus = new StatusSnapshot[] { new(DpsId, SidColdSpell, BossEntityId, 14_000L, 1) };
            var hotStatus = new StatusSnapshot[] { new(DpsId, SidHotSpell, BossEntityId, 14_000L, 1) };

            // Fight 1 MapEffect idx=0..11:
            // Wave 0 (idx 0,3,6,9): NW=Cold, NE=Cold, SE=Hot, SW=Hot
            // Wave 1 (idx 1,4,7,10): NW=Cold, NE=Cold, SE=Hot, SW=Hot
            // Wave 2 (idx 2,5,8,11): NW=Hot,  NE=Hot,  SE=Hot, SW=Cold
            const uint hot = 0x00020001u;
            const uint cold = 0x00200010u;
            uint[] gridStates = [cold, cold, hot, cold, cold, hot, hot, hot, hot, hot, hot, cold];
            var mapEvents = new CombatEvent[12];
            for (byte i = 0; i < 12; i++)
                mapEvents[i] = new CombatEvent(CombatEventKind.MapEffect, 0UL, gridStates[i], 95_608L, 0, seq++, AuxiliaryValue: i);
            Step(module, tracker, sink, 95_608L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(98.88f, 106.31f), idle, party, coldStatus, mapEvents);
            Assert.True(sink.Hazards.IsEmpty);

            // Intemperate Torment (26095) cast start previews Wave 0 immediately and emits Wave 1 flipped-element future hazards.
            var bossCasting = new[] { MakeNpc(BossEntityId, BossDataId, bossPos, isCasting: true, castActionId: AidIntemperateTorment, castRemainingMs: 5_700L, castTotalMs: 5_700L) };
            var t0 = Step(module, tracker, sink, 98_808L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(98.88f, 106.31f), bossCasting, party, coldStatus,
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidIntemperateTorment, 98_808L, 3, seq++)]);
            Assert.Equal(3, sink.Hazards.Length); // NW cold + NE cold + center cross
            Assert.Equal(2, sink.FutureHazards.Length); // Wave 1 flipped player is Hot -> SE hot + SW hot are future hazards

            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var p0 = SolverPlayerState.Standing(new Vector2(98.88f, 106.31f), 6f);
            var solve0 = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in p0, t0, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solve0.TargetPoint.Y > 101f, $"Expected player to stay in south hot quadrant (>101), got {solve0.TargetPoint}");

            // Wave 0 fast casts finish at 107_358ms -> delay suppresses Wave 1 while debuff is still stale Cold.
            var swCenter = new Vector3(89.5f, 0f, 110.5f);
            var seCenter = new Vector3(110.5f, 0f, 110.5f);
            var neCenter = new Vector3(110.5f, 0f, 89.5f);
            var nwCenter = new Vector3(89.5f, 0f, 89.5f);
            var swCast = new Vector3(89.494f, 0f, 101f);
            var seCast = new Vector3(110.491f, 0f, 101f);
            var neCast = new Vector3(110.491f, 0f, 79.973f);
            var nwCast = new Vector3(89.494f, 0f, 79.973f);
            EntitySnapshot[] wave0Helpers =
            [
                MakeNpc(BossEntityId, BossDataId, bossPos),
                MakeNpc(Helper1Id, BossDataId, swCenter, isTargetable: false, isCasting: true, castActionId: AidHotSpellFast, castRemainingMs: 1_200L, castTotalMs: 1_200L, castLocation: swCast),
                MakeNpc(Helper2Id, BossDataId, seCenter, isTargetable: false, isCasting: true, castActionId: AidHotSpellFast, castRemainingMs: 1_200L, castTotalMs: 1_200L, castLocation: seCast),
                MakeNpc(Helper3Id, BossDataId, neCenter, isTargetable: false, isCasting: true, castActionId: AidColdSpellFast, castRemainingMs: 1_200L, castTotalMs: 1_200L, castLocation: neCast),
                MakeNpc(Helper4Id, BossDataId, nwCenter, isTargetable: false, isCasting: true, castActionId: AidColdSpellFast, castRemainingMs: 1_200L, castTotalMs: 1_200L, castLocation: nwCast)
            ];
            Step(module, tracker, sink, 105_892L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(101.98f, 106.23f), wave0Helpers, party, coldStatus,
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidHotSpellFast, 105_892L, 3, seq++) { EffectPositionYalms = swCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper2Id, AidHotSpellFast, 105_892L, 3, seq++) { EffectPositionYalms = seCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper3Id, AidColdSpellFast, 105_892L, 3, seq++) { EffectPositionYalms = neCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper4Id, AidColdSpellFast, 105_892L, 3, seq++) { EffectPositionYalms = nwCast }
            ]);
            Assert.Equal(3, sink.Hazards.Length);

            Step(module, tracker, sink, 107_358L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(101.98f, 106.23f), idle, party, coldStatus,
            [
                new CombatEvent(CombatEventKind.CastFinished, Helper1Id, AidHotSpellFast, 107_358L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper2Id, AidHotSpellFast, 107_358L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper3Id, AidColdSpellFast, 107_358L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper4Id, AidColdSpellFast, 107_358L, 3, seq++)
            ]);
            // Within post-resolve delay while debuff is still stale Cold: do not emit stale Wave 1 hazards.
            Assert.True(sink.Hazards.IsEmpty);

            // Once debuff flips to Hot (~0.65s later), Wave 1 immediately activates (SE/SW hot dangerous).
            // At 108_008ms, detonation is ~8.3s away (> L0HorizonSafeSec=6.0s), so verify hazards are ready;
            // at 112_441ms when the 3.7s cast starts, the solver moves the player into the north cold quadrant.
            Step(module, tracker, sink, 108_008L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(101.98f, 106.23f), idle, party, hotStatus, Array.Empty<CombatEvent>());
            Assert.Equal(3, sink.Hazards.Length);

            // Complete Wave 1 -> Wave 2 (NW/NE/SE Hot, SW Cold) with flipped Cold debuff: SW is dangerous, NW/NE/SE safe.
            var t1Cast = Step(module, tracker, sink, 112_441L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(101.98f, 106.23f), idle, party, hotStatus,
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidHotSpell, 112_441L, 3, seq++) { EffectPositionYalms = swCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper2Id, AidHotSpell, 112_441L, 3, seq++) { EffectPositionYalms = seCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper3Id, AidColdSpell, 112_441L, 3, seq++) { EffectPositionYalms = neCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper4Id, AidColdSpell, 112_441L, 3, seq++) { EffectPositionYalms = nwCast }
            ]);
            var p1 = SolverPlayerState.Standing(new Vector2(101.98f, 106.23f), 6f);
            var solve1 = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in p1, t1Cast, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solve1.TargetPoint.Y < 99f, $"Expected Wave 1 north cold safe quadrant (<99), got {solve1.TargetPoint}");
            Step(module, tracker, sink, 116_341L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(97.54f, 94.0f), idle, party, hotStatus,
            [
                new CombatEvent(CombatEventKind.CastFinished, Helper1Id, AidHotSpell, 116_341L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper2Id, AidHotSpell, 116_341L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper3Id, AidColdSpell, 116_341L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper4Id, AidColdSpell, 116_341L, 3, seq++)
            ]);
            Step(module, tracker, sink, 117_000L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(97.54f, 105.0f), idle, party, coldStatus, Array.Empty<CombatEvent>());
            // SW is Cold (dangerous) + center cross = 2 hazards; NW/NE/SE are Hot (safe).
            Assert.Equal(2, sink.Hazards.Length);
            Assert.Contains(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(swCenter.X, swCenter.Z)) < 0f);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(nwCenter.X, nwCenter.Z)) < 0f);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(neCenter.X, neCenter.Z)) < 0f);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(seCenter.X, seCenter.Z)) < 0f);

            // At 121_408ms when the 3.7s Wave 2 cast starts (< L0HorizonSafeSec=6.0s), solver moves out of SW cold into a hot quadrant.
            var t2Cast = Step(module, tracker, sink, 121_408L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(97.54f, 105.0f), idle, party, coldStatus,
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidColdSpell, 121_408L, 3, seq++) { EffectPositionYalms = swCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper2Id, AidHotSpell, 121_408L, 3, seq++) { EffectPositionYalms = seCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper3Id, AidHotSpell, 121_408L, 3, seq++) { EffectPositionYalms = neCast },
                new CombatEvent(CombatEventKind.CastStarted, Helper4Id, AidHotSpell, 121_408L, 3, seq++) { EffectPositionYalms = nwCast }
            ]);
            var p2 = SolverPlayerState.Standing(new Vector2(97.54f, 105.0f), 6f);
            var solve2 = solver.Solve(
                workspace, in domain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in p2, t2Cast, SolverConfig.Default, sink.FutureHazards);
            foreach (var h in sink.Hazards)
                Assert.True(h.SignedDistance(solve2.TargetPoint) >= 0f, $"Wave 2 target {solve2.TargetPoint} inside hazard {h.ActionId}");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void ShiningCells_AetherchainAndAetherflail_SwitchesArenaToCircleAndGuidesSolverToSafeTile()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var module = (EncounterModule)loaded.Script!;
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            var bossPos = new Vector3(100f, 0f, 100f);
            EntitySnapshot[] idle = [MakeNpc(BossEntityId, BossDataId, bossPos)];
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Astrologian, JobRole.Healer, new Vector3(99.3f, 0f, 106.8f)) };

            // MapEffect idx=15 state=0x00020001 switches arena to Circle(100, 100, 20f).
            Step(module, tracker, sink, 163_941L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.3f, 106.8f), idle, party, Array.Empty<StatusSnapshot>(),
                [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 163_941L, 0, seq++, AuxiliaryValue: 15u)]);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(20f, sink.ArenaBounds.Param1);

            // Light Aetherchain (Status 2195 ExtraParam=333 + Cast 26091).
            Step(module, tracker, sink, 169_571L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.3f, 106.8f), idle, party,
                [new StatusSnapshot(BossEntityId, SidAetherchainElement, 0UL, 29_952L, 255) { ExtraParam = AetherchainParamLight }],
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidAetherchainElement, 169_571L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)]);
            Step(module, tracker, sink, 169_658L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.3f, 106.8f), idle, party,
                [new StatusSnapshot(BossEntityId, SidAetherchainElement, 0UL, 29_865L, 255) { ExtraParam = AetherchainParamLight }],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAetherchain, 169_658L, 3, seq++)]);

            Assert.Equal(8, sink.Hazards.Length);
            // Live safe Fire inner tiles: (99.3, 106.8) and (100.8, 92.7). Outer ring at same angle (99.3, 115) is Light (unsafe).
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(99.3f, 106.8f)) < 0f);
            Assert.DoesNotContain(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(100.8f, 92.7f)) < 0f);
            Assert.Contains(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(99.3f, 115f)) < 0f);

            // CastFinished 26091 must NOT clear the floor hazard (~0.9s before actual 26093 blast).
            Step(module, tracker, sink, 174_575L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.3f, 106.8f), idle, party, Array.Empty<StatusSnapshot>(),
                [new CombatEvent(CombatEventKind.CastFinished, BossEntityId, AidAetherchain, 174_575L, 3, seq++)]);
            Assert.Equal(8, sink.Hazards.Length);

            // ActionEffect 26093 clears it.
            Step(module, tracker, sink, 175_524L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.3f, 106.8f), idle, party, Array.Empty<StatusSnapshot>(),
                [new CombatEvent(CombatEventKind.ActionEffect, Helper1Id, AidShiningCell, 175_524L, 3, seq++)]);
            Assert.True(sink.Hazards.IsEmpty);

            // Fire Aetherchain (Status 2195 ExtraParam=332 + Cast 26091): live hit point (99.718, 106.81) is unsafe Fire; solver moves to Light tile.
            Step(module, tracker, sink, 177_692L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.718f, 106.81f), idle, party,
                [new StatusSnapshot(BossEntityId, SidAetherchainElement, 0UL, 29_966L, 255) { ExtraParam = AetherchainParamFire }],
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidAetherchainElement, 177_692L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)]);
            var tFire = Step(module, tracker, sink, 177_775L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.718f, 106.81f), idle, party,
                [new StatusSnapshot(BossEntityId, SidAetherchainElement, 0UL, 29_883L, 255) { ExtraParam = AetherchainParamFire }],
                [new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAetherchain, 177_775L, 3, seq++)]);
            Assert.Contains(sink.Hazards.ToArray(), h => h.SignedDistance(new Vector2(99.718f, 106.81f)) < 0f);
            var circleDomain = WalkableDomain.FromArena(sink.ArenaBounds);
            var pFire = SolverPlayerState.Standing(new Vector2(99.718f, 106.81f), 6f);
            var solveFire = solver.Solve(
                workspace, in circleDomain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in pFire, tFire, SolverConfig.Default, sink.FutureHazards);
            foreach (var h in sink.Hazards)
                Assert.True(h.SignedDistance(solveFire.TargetPoint) >= 0f, $"Fire target {solveFire.TargetPoint} inside hazard {h.ActionId}");

            Step(module, tracker, sink, 183_608L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.718f, 106.81f), idle, party, Array.Empty<StatusSnapshot>(),
                [new CombatEvent(CombatEventKind.ActionEffect, Helper1Id, AidPyreticCell, 183_608L, 3, seq++)]);
            Assert.True(sink.Hazards.IsEmpty);

            // Aetherflail combo: Light (2195=333) + east half-room cleave (28066, rot=+pi/2) + shell 26079.
            var cleaveHelper = MakeNpc(Helper1Id, BossDataId, bossPos, facing: MathF.PI * 0.5f, isTargetable: false, isCasting: true, castActionId: AidGaolersFlailA, castRemainingMs: 8_400L, castTotalMs: 8_400L, castLocation: bossPos);
            Step(module, tracker, sink, 189_575L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(99.3f, 106.8f), [idle[0], cleaveHelper], party,
                [new StatusSnapshot(BossEntityId, SidAetherchainElement, 0UL, 29_966L, 255) { ExtraParam = AetherchainParamLight }],
                [new CombatEvent(CombatEventKind.StatusApplied, 0UL, SidAetherchainElement, 189_575L, 0, seq++, TargetObjectId: BossEntityId, AuxiliaryValue: 255u)]);
            var tFlail = Step(module, tracker, sink, 189_658L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(101.0f, 106.8f), [idle[0], cleaveHelper], party,
                [new StatusSnapshot(BossEntityId, SidAetherchainElement, 0UL, 29_883L, 255) { ExtraParam = AetherchainParamLight }],
                [
                    new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidGaolersFlailA, 189_658L, 3, seq++) { EffectPositionYalms = bossPos },
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidAetherflailShellA, 189_658L, 3, seq++)
                ]);
            Assert.Equal(9, sink.Hazards.Length);
            var pFlail = SolverPlayerState.Standing(new Vector2(101.0f, 106.8f), 6f);
            var solveFlail = solver.Solve(
                workspace, in circleDomain, sink.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in pFlail, tFlail, SolverConfig.Default, sink.FutureHazards);
            Assert.True(solveFlail.TargetPoint.X < 100f, $"Expected west safe half (<100), got {solveFlail.TargetPoint}");
            foreach (var h in sink.Hazards)
                Assert.True(h.SignedDistance(solveFlail.TargetPoint) >= 0f, $"Aetherflail target {solveFlail.TargetPoint} inside hazard {h.ActionId}");

            // ActionEffect + CastCancelled of shell 26079 must NOT clear the floor detonation prematurely.
            Step(module, tracker, sink, 197_625L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(98.6f, 106.8f), idle, party, Array.Empty<StatusSnapshot>(),
            [
                new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidAetherflailShellA, 197_608L, 3, seq++),
                new CombatEvent(CombatEventKind.CastCancelled, BossEntityId, AidAetherflailShellA, 197_625L, 3, seq++),
                new CombatEvent(CombatEventKind.CastFinished, Helper1Id, AidGaolersFlailA, 197_625L, 3, seq++)
            ]);
            Assert.Equal(8, sink.Hazards.Length);

            // Actual blast clears hazards; Slam Shut restores Rect arena.
            Step(module, tracker, sink, 198_375L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(98.6f, 106.8f), idle, party, Array.Empty<StatusSnapshot>(),
                [new CombatEvent(CombatEventKind.ActionEffect, Helper1Id, AidShiningCell, 198_375L, 3, seq++)]);
            Assert.True(sink.Hazards.IsEmpty);
            Step(module, tracker, sink, 200_000L, ref frameIdx, DpsId, JobId.Astrologian, JobRole.Healer, new Vector2(98.6f, 106.8f), idle, party, Array.Empty<StatusSnapshot>(),
                [new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidSlamShut, 200_000L, 3, seq++)]);
            Assert.Equal(ArenaBoundsKind.Rect, sink.ArenaBounds.Kind);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
