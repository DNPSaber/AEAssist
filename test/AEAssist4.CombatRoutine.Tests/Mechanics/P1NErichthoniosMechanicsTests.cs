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

            var sw = new Vector3(89.5f, 0f, 110.5f); // Hot (27845)
            var se = new Vector3(110.5f, 0f, 110.5f); // Hot (27845)
            var ne = new Vector3(110.5f, 0f, 89.5f); // Cold (27846)
            var nw = new Vector3(89.5f, 0f, 89.5f); // Cold (27846)

            EntitySnapshot[] helpers =
            [
                MakeNpc(BossEntityId, BossDataId, new Vector3(100f, 0f, 100f)),
                MakeNpc(Helper1Id, BossDataId, sw, isTargetable: false, isCasting: true, castActionId: AidHotSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: sw),
                MakeNpc(Helper2Id, BossDataId, se, isTargetable: false, isCasting: true, castActionId: AidHotSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: se),
                MakeNpc(Helper3Id, BossDataId, ne, isTargetable: false, isCasting: true, castActionId: AidColdSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: ne),
                MakeNpc(Helper4Id, BossDataId, nw, isTargetable: false, isCasting: true, castActionId: AidColdSpell, castRemainingMs: 4000L, castTotalMs: 4000L, castLocation: nw)
            ];
            var party = new PartyMemberSnapshot[] { MakeMember(0, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector3(100f, 0f, 105f)) };
            var coldStatus = new StatusSnapshot[] { new(DpsId, SidColdSpell, BossEntityId, 12_000L, 1) };

            Step(module, tracker, sink, 10_000L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), helpers, party, coldStatus,
            [
                new CombatEvent(CombatEventKind.CastStarted, Helper1Id, AidHotSpell, 10_000L, 3, 1UL, TargetObjectId: Helper1Id) { EffectPositionYalms = sw },
                new CombatEvent(CombatEventKind.CastStarted, Helper2Id, AidHotSpell, 10_000L, 3, 2UL, TargetObjectId: Helper2Id) { EffectPositionYalms = se },
                new CombatEvent(CombatEventKind.CastStarted, Helper3Id, AidColdSpell, 10_000L, 3, 3UL, TargetObjectId: Helper3Id) { EffectPositionYalms = ne },
                new CombatEvent(CombatEventKind.CastStarted, Helper4Id, AidColdSpell, 10_000L, 3, 4UL, TargetObjectId: Helper4Id) { EffectPositionYalms = nw }
            ]);

            // Cold player sees 2 Cold tiles + 1 center cross seam = 3 hazards; Hot SW/SE are safe!
            Assert.Equal(3, sink.Hazards.Length);
            var metas = sink.HazardMeta.ToArray();
            Assert.Equal(2, metas.Count(m => m.ActionId == AidColdSpell));
            Assert.Equal(1, metas.Count(m => m.ActionId == AidPainfulFlux));

            var hazards = sink.Hazards.ToArray();
            Assert.Contains(hazards, h => h.SignedDistance(new Vector2(nw.X, nw.Z)) < 0f);
            Assert.Contains(hazards, h => h.SignedDistance(new Vector2(ne.X, ne.Z)) < 0f);
            Assert.Contains(hazards, h => h.SignedDistance(new Vector2(100f, 100f)) < 0f);
            Assert.DoesNotContain(hazards, h => h.SignedDistance(new Vector2(sw.X, sw.Z)) < 0f);
            Assert.DoesNotContain(hazards, h => h.SignedDistance(new Vector2(se.X, se.Z)) < 0f);
            Assert.All(hazards, h => Assert.True(h.StartSec >= h.EndSec - 0.5f));

            // Flip player debuff to Hot -> now Hot SW/SE are dangerous and Cold NW/NE are safe!
            var hotStatus = new StatusSnapshot[] { new(DpsId, SidHotSpell, BossEntityId, 12_000L, 1) };
            Step(module, tracker, sink, 10_500L, ref frameIdx, DpsId, JobId.Samurai, JobRole.MeleeDps, new Vector2(100f, 105f), helpers, party, hotStatus, Array.Empty<CombatEvent>());
            var metasHot = sink.HazardMeta.ToArray();
            Assert.Equal(2, metasHot.Count(m => m.ActionId == AidHotSpell));
            var hazardsHot = sink.Hazards.ToArray();
            Assert.Contains(hazardsHot, h => h.SignedDistance(new Vector2(sw.X, sw.Z)) < 0f);
            Assert.DoesNotContain(hazardsHot, h => h.SignedDistance(new Vector2(nw.X, nw.Z)) < 0f);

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
            Assert.Equal(AidGaolersFlailA, sink.HazardMeta[0].ActionId);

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
            Assert.Equal(AidPitilessFlail, sink.HazardMeta[0].ActionId);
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
}
