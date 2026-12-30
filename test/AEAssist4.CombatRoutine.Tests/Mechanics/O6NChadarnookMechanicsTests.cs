using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Unit regression tests for <c>o6nchadarnook</c> (Sigmascape V2.0 / O6N, Territory 749, CFC 287):
/// verifies Rect(0,0,23,15) arena bounds, three-bucket ownership (manual Mitigation 10987, TH 1/57/75,
/// zero O6S ID contamination), Featherlance 10984 left unowned for AutoHazardSensor,
/// explicit 3.0s duration on Demonic Spout 10293/10295, Flash Gale HM 62 stack with 0.2s confirmation,
/// Demonic Stone HM 1 chasing AoE, Demonic Howl raidwide hint, and ResetRun cleanup.
/// </summary>
public sealed class O6NChadarnookMechanicsTests
{
    private const uint TerritoryO6N = 749u;
    private const uint OidBoss = 0x21D1u;

    private const uint AidDemonicShear = 10282u;
    private const uint AidDemonicHowl = 10284u;
    private const uint AidDemonicSpoutA = 10293u;
    private const uint AidDemonicSpoutB = 10295u;
    private const uint AidFlashGaleHit = 10306u;
    private const uint AidDemonicStoneFirst = 10311u;
    private const uint AidDemonicStoneRest = 10312u;
    private const uint AidFeatherlanceAuto = 10984u;
    private const uint AidDemonicPain = 10987u;

    private const uint IconDemonicStone = 1u;
    private const uint IconFlashGale = 62u;
    private const uint TetherPainBreak = 1u;
    private const uint TetherPainStart = 57u;
    private const uint TetherPossession = 75u;

    private const ulong SelfPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_o6nchadarnook_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(
            FindRepoRoot(), "data", "packs", "_official", "duties", "o6nchadarnook", "scripts", "O6nchadarnookEncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"o6nchadarnook script compile failed: {loaded.ErrorSummary}");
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

    private static EntitySnapshot MakeBoss(
        Vector2 posXZ,
        bool isCasting = false,
        uint? castActionId = null,
        long? castRemainingMs = null) => new(
        ObjectId: BossEntityId,
        DataId: OidBoss,
        Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(posXZ.X, 0f, posXZ.Y),
        HitboxRadiusYalms: 4f,
        FacingRadians: 0f,
        IsMoving: false,
        IsCasting: isCasting,
        CastActionId: castActionId,
        CastRemainingMs: castRemainingMs,
        IsTargetable: true,
        IsHostile: true,
        IsDead: false,
        InCombat: true,
        CurrentHp: 6_000_000u,
        MaxHp: 6_000_000u,
        CurrentMp: 0u,
        MaxMp: 0u,
        CurrentTargetObjectId: SelfPlayerId)
    {
        ObjectKind = EntityObjectKind.BattleNpc
    };

    private static float Step(
        EncounterModule module,
        EncounterWorldTracker tracker,
        EncounterMechanicSink sink,
        long nowMs,
        ref ulong frameIdx,
        Vector2 playerXZ,
        Vector2 allyXZ,
        EntitySnapshot boss,
        CombatEvent[] events)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryO6N, frameIdx++),
            Player = new PlayerSnapshot(
                ObjectId: SelfPlayerId,
                JobId: JobId.Paladin,
                Level: 100,
                PositionYalms: new Vector3(playerXZ.X, 0f, playerXZ.Y),
                FacingRadians: 0f,
                CurrentHp: 120_000u,
                MaxHp: 120_000u,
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
                Role = JobRole.Tank
            },
            Entities = new EntitySnapshot[] { boss },
            Party = new PartyMemberSnapshot[]
            {
                new(0, SelfPlayerId, JobId.Paladin, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Tank,
                    PositionYalms = new Vector3(playerXZ.X, 0f, playerXZ.Y)
                },
                new(1, Ally1Id, JobId.WhiteMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.Healer,
                    PositionYalms = new Vector3(allyXZ.X, 0f, allyXZ.Y)
                }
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
    public void OwnedIds_IncludeManualMitigationAndTethers_ExcludeO6SAndFeatherlance()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(8f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());

            var bounds = sink.ArenaBounds;
            Assert.Equal(ArenaBoundsKind.Rect, bounds.Kind);
            Assert.Equal(Vector2.Zero, bounds.Center);
            Assert.Equal(23f, bounds.Param1, 2);
            Assert.Equal(15f, bounds.Param2, 2);
            Assert.True(bounds.ContainsRawPoint(new Vector2(21f, 14f)));
            Assert.False(bounds.ContainsRawPoint(new Vector2(24f, 0f)));

            uint[] expectedActions =
            [
                AidDemonicShear, AidDemonicHowl, AidDemonicSpoutA, AidDemonicSpoutB,
                AidFlashGaleHit, AidDemonicStoneFirst, AidDemonicStoneRest, AidDemonicPain,
                10243u, 10251u, 10257u, 10285u, 10287u, 10289u, 10305u, 10310u, 10982u, 10983u
            ];
            for (var i = 0; i < expectedActions.Length; i++)
                Assert.True(ContainsId(sink.EngineOwnedActionIds, expectedActions[i]), $"Missing owned ActionId {expectedActions[i]}");

            // Clean Omen=1 Featherlance 10984 intentionally left to AutoHazardSensor.
            Assert.False(ContainsId(sink.EngineOwnedActionIds, AidFeatherlanceAuto));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconDemonicStone));
            Assert.True(ContainsId(sink.EngineOwnedHeadmarkerIds, IconFlashGale));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherPainBreak));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherPainStart));
            Assert.True(ContainsId(sink.EngineOwnedTetherIds, TetherPossession));

            // Strictly zero O6S Savage ID contamination.
            uint[] o6sIds = [10275u, 10278u, 10280u, 10281u, 10283u, 10286u, 10288u, 10292u, 10294u, 10302u, 10304u, 10307u, 10313u, 10317u, 10985u, 10988u];
            for (var i = 0; i < o6sIds.Length; i++)
                Assert.False(ContainsId(sink.EngineOwnedActionIds, o6sIds[i]), $"O6S ID {o6sIds[i]} leaked into O6N script");
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void FlashGaleStack_AndDemonicHowlHint_AndSpoutDurations_WorkCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            // Verify explicit 3.0s duration on both Demonic Spout actions.
            var actions = module.Blueprint.Actions;
            for (var i = 0; i < actions.Count; i++)
            {
                if (actions[i].ActionId is AidDemonicSpoutA or AidDemonicSpoutB)
                {
                    Assert.Equal(4f, actions[i].Param1, 2);
                    Assert.Equal(3.0f, actions[i].DefaultDurationSec, 2);
                }
            }

            Step(module, tracker, sink, 1_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());

            Step(module, tracker, sink, 2_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f),
                MakeBoss(Vector2.Zero, isCasting: true, castActionId: AidDemonicHowl, castRemainingMs: 3_000L),
                [
                    new CombatEvent(CombatEventKind.CastStarted, BossEntityId, AidDemonicHowl, 2_000L, 0, seq++, TargetObjectId: BossEntityId)
                ]);
            Assert.NotNull(sink.NextRaidwideInSec);
            Assert.True(float.IsFinite(sink.NextRaidwideInSec.Value));
            Assert.Contains(AidDemonicHowl, sink.KnownRaidwideActionIds.ToArray());

            // HM 62 Flash Gale stack stays active through 6.11s window with 0.2s confirmation hysteresis.
            Step(module, tracker, sink, 241_450L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconFlashGale, 241_450L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.HasGoal);
            Assert.True(sink.HasPartyStackSubmission);

            Step(module, tracker, sink, 247_500L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());
            Assert.True(sink.HasGoal);
            Assert.True(sink.Goal.IsPartyStack);
            Assert.Equal(new Vector2(10f, 0f), sink.Goal.TargetPosition);

            Step(module, tracker, sink, 247_600L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.ActionEffect, BossEntityId, AidFlashGaleHit, 247_600L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }

    [Fact]
    public void DemonicStone_ChasingAoe_ActivatesAndResetsCleanly()
    {
        var loaded = LoadScript(out var tempDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            ulong frameIdx = 1UL;
            ulong seq = 1UL;

            Step(module, tracker, sink, 90_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());
            Step(module, tracker, sink, 93_000L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero),
                [
                    new CombatEvent(CombatEventKind.Headmarker, BossEntityId, IconDemonicStone, 93_000L, 0, seq++, TargetObjectId: Ally1Id)
                ]);
            Assert.True(sink.Hazards.Length >= 1);
            Assert.Equal(HazardKind.Circle, sink.Hazards[0].Kind);
            Assert.Equal(3f, sink.Hazards[0].Param1, 2);

            module.ResetRun();
            Step(module, tracker, sink, 93_100L, ref frameIdx, new Vector2(0f, 6f), new Vector2(10f, 0f), MakeBoss(Vector2.Zero), Array.Empty<CombatEvent>());
            Assert.Equal(0, sink.Hazards.Length);
            Assert.False(sink.HasGoal);
        }
        finally
        {
            TryDeleteTempDir(tempDir);
        }
    }
}
