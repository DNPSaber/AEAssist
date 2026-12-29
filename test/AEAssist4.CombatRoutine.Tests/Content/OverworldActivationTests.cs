using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// Issue #316 M1（Workflow A）野外遭遇激活端到端行为测试：
/// 覆盖 FATE 首领、狩猎（内置模块优先 + 脚本回退）、任务单人战、金碟 GATE（非战斗态有界场地）、
/// 成熟度门控、removed_* 永不激活、总开关、manifest 副本优先级与失败熔断锁存。
/// </summary>
public sealed class OverworldActivationTests
{
    private const uint ArchaeotaniaDataId = 10157u; // fate_archaeotania (Verified)
    private const uint Darkscale1DataId = 5097u; // fate_darkscale1 (WIP)
    private const uint CatsEyeDataId = 17302u; // hunt_cats_eye (Verified, BattleNpcNameId 13436)
    private const uint CatsEyeNameId = 13436u;
    private const uint GwyddrudDataId = 17225u; // quest_gwyddrud (Verified)
    private const uint ArchUltimaDataId = 11397u; // quest_arch_ultima (Contributed)
    private const uint SliceIsRightDataId = 9643u; // goldsaucer_the_slice_is_right (Verified)
    private const uint RemovedUltimaDataId = 14427u; // removed_unreal_un1ultima (Verified, collides with d05origenics)
    private const uint M10sTerritoryId = 1323u;
    private const uint OverworldTerritoryId = 813u; // Kholusia-like unmapped open-world territory
    private const ulong PlayerId = 0x1001UL;
    private const ulong BossId = 0x2001UL;

    private static string OfficialDutiesDir => ContentAuditFixtures.RepoPath("data", "packs", "_official");

    private static (EncounterHost Host, string CacheDir) CreateHost(Action<MechanicsSettings>? configure = null, string? dutiesDir = null)
    {
        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-ow-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cacheDir);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = dutiesDir ?? OfficialDutiesDir;
        configure?.Invoke(config.Mechanics);
        var host = new EncounterHost(config, scriptCacheDirectoryOverride: cacheDir);
        host.EnsureCatalogLoaded();
        return (host, cacheDir);
    }

    private static void CleanupDir(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static EntitySnapshot MakeActor(
        ulong objectId,
        uint dataId,
        Vector3 position,
        bool inCombat = true,
        bool isBoss = false,
        bool isHostile = true,
        ushort? fateId = null,
        uint? battleNpcNameId = null,
        bool? isHuntMark = null,
        ulong? targetObjectId = null,
        bool isCasting = false,
        uint castActionId = 0u,
        long castRemainingMs = 0L,
        long castTotalMs = 0L,
        Vector3? castLocation = null) => new(
            objectId,
            dataId,
            isHostile ? CombatEntityCategory.Hostile : CombatEntityCategory.Friendly,
            position,
            4f,
            0f,
            isCasting,
            false,
            isCasting ? castActionId : null,
            isCasting ? castRemainingMs : null,
            true,
            true,
            false,
            isHostile,
            1000u,
            1000u,
            0u,
            0u,
            targetObjectId)
        {
            InCombat = inCombat,
            IsBoss = isBoss,
            FateId = fateId,
            BattleNpcNameId = battleNpcNameId,
            IsHuntMark = isHuntMark,
            CastLocation = isCasting ? castLocation : null
        };

    private static CombatFrame MakeFrame(
        uint territoryId,
        long sampledAtMs,
        Vector3 playerPos,
        bool playerInCombat = true,
        bool inMission = false,
        ushort? activeFateId = null,
        uint? contentId = null,
        ulong? currentTargetId = null,
        CombatEvent[]? events = null,
        params EntitySnapshot[] entities) => new()
    {
        Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
        Player = new PlayerSnapshot(
            PlayerId,
            JobId.Samurai,
            100,
            playerPos,
            0f,
            100_000u,
            100_000u,
            10_000u,
            10_000u,
            InCombat: playerInCombat)
        {
            CurrentTargetObjectId = currentTargetId
        },
        CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
        Encounter = new EncounterSnapshot(
            InCombat: playerInCombat,
            CombatElapsedMs: playerInCombat ? sampledAtMs : null,
            CountdownRemainingMs: null,
            TerritoryId: territoryId,
            ContentId: contentId,
            DutyState: null,
            WeatherId: null,
            IsPvp: null,
            IsHighEndDuty: null,
            IsLevelSynced: null,
            SyncedLevel: null)
        {
            InMission = inMission,
            ActiveFateId = activeFateId
        },
        Entities = entities,
        Events = events is null
            ? default
            : new CombatEventBatch(
                sampledAtMs - 1,
                sampledAtMs,
                new EventLoss(EventLossKind.Complete, null),
                events)
    };

    private static void WaitForPrewarm(EncounterHost host, string entryKey)
    {
        Assert.True(host.PrewarmOverworldForReplay(entryKey, TimeSpan.FromSeconds(30)), $"Expected overworld script '{entryKey}' to compile.");
    }

    [Fact]
    public void FateArchaeotania_ActivatesEmitsDonutAndDisposesOnLeave()
    {
        var (host, cacheDir) = CreateHost();
        try
        {
            using (host)
            {
                var bossPos = new Vector3(279f, 0f, 249f);
                var boss = MakeActor(BossId, ArchaeotaniaDataId, bossPos, inCombat: true, fateId: 1432, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                // 首帧触发预热，随后同步等待编译完成（模拟后台预热完成）。
                var f1 = MakeFrame(OverworldTerritoryId, 1000L, bossPos, activeFateId: 1432, currentTargetId: BossId, entities: [boss]);
                sink.BeginFrame(1f);
                host.EvaluateFrame(in f1, 1f, 1L, sink);
                Assert.Equal("fate_archaeotania", host.ActiveDutyKey);
                WaitForPrewarm(host, "fate_archaeotania");

                // 释放 16448u (Donut 15-30y) → 应输出 HazardKind.Donut。
                var castingBoss = MakeActor(
                    BossId,
                    ArchaeotaniaDataId,
                    bossPos,
                    inCombat: true,
                    fateId: 1432,
                    targetObjectId: PlayerId,
                    isCasting: true,
                    castActionId: 16448u,
                    castRemainingMs: 3000L,
                    castTotalMs: 3500L,
                    castLocation: bossPos);
                var cast = new CombatEvent(CombatEventKind.CastStarted, BossId, 16448u, 2000L, 0, 1UL, PlayerId)
                {
                    EffectPositionYalms = bossPos
                };
                var f2 = MakeFrame(OverworldTerritoryId, 2000L, bossPos, activeFateId: 1432, currentTargetId: BossId, events: [cast], entities: [castingBoss]);
                sink.BeginFrame(2f);
                Assert.True(host.EvaluateFrame(in f2, 2f, 1L, sink));
                Assert.True(host.IsOverworldScriptActive);
                Assert.Contains(sink.Hazards.ToArray(), h => h.Kind == HazardKind.Donut);

                // 离开当前 FATE → 立即卸载 ALC。
                var f3 = MakeFrame(OverworldTerritoryId, 3000L, bossPos, playerInCombat: false, activeFateId: 0);
                sink.BeginFrame(3f);
                Assert.False(host.EvaluateFrame(in f3, 3f, 1L, sink));
                Assert.Null(host.ActiveDutyKey);
                Assert.False(host.IsCustomScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void HuntCatsEye_DefaultPrefersBuiltInModuleWithoutDoubleTrigger()
    {
        var (host, cacheDir) = CreateHost(m => m.PreferBuiltInHunts = true);
        try
        {
            using (host)
            {
                var pos = new Vector3(100f, 0f, 100f);
                var mark = MakeActor(BossId, CatsEyeDataId, pos, inCombat: true, battleNpcNameId: CatsEyeNameId, isHuntMark: true, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                var f1 = MakeFrame(OverworldTerritoryId, 1000L, pos, currentTargetId: BossId, entities: [mark]);
                sink.BeginFrame(1f);
                Assert.True(host.EvaluateFrame(in f1, 1f, 1L, sink));
                // 默认优先使用内置 HuntEncounterModule，不加载 C# overworldScript，避免双触发。
                Assert.Equal($"hunt_{CatsEyeDataId}", host.ActiveDutyKey);
                Assert.False(host.IsCustomScriptActive);
                Assert.False(host.IsOverworldScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void HuntCatsEye_WhenBuiltInDisabled_UsesScriptEmitsGazeAndRaidwideThenDisposes()
    {
        var (host, cacheDir) = CreateHost(m => m.PreferBuiltInHunts = false);
        try
        {
            using (host)
            {
                var pos = new Vector3(100f, 0f, 100f);
                var mark = MakeActor(BossId, CatsEyeDataId, pos, inCombat: true, battleNpcNameId: CatsEyeNameId, isHuntMark: true, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                var f1 = MakeFrame(OverworldTerritoryId, 1000L, pos, currentTargetId: BossId, entities: [mark]);
                sink.BeginFrame(1f);
                host.EvaluateFrame(in f1, 1f, 1L, sink);
                Assert.Equal("hunt_cats_eye", host.ActiveDutyKey);
                WaitForPrewarm(host, "hunt_cats_eye");

                var gazeCast = new CombatEvent(CombatEventKind.CastStarted, BossId, 38510u, 2000L, 0, 1UL, PlayerId)
                {
                    EffectPositionYalms = pos
                };
                var raidwideCast = new CombatEvent(CombatEventKind.CastStarted, BossId, 39887u, 2000L, 1, 2UL, PlayerId)
                {
                    EffectPositionYalms = pos
                };
                var castingMark = MakeActor(
                    BossId,
                    CatsEyeDataId,
                    pos,
                    inCombat: true,
                    battleNpcNameId: CatsEyeNameId,
                    isHuntMark: true,
                    targetObjectId: PlayerId,
                    isCasting: true,
                    castActionId: 38510u,
                    castRemainingMs: 3000L,
                    castTotalMs: 3500L,
                    castLocation: pos);
                var f2 = MakeFrame(OverworldTerritoryId, 2000L, pos, currentTargetId: BossId, events: [gazeCast, raidwideCast], entities: [castingMark]);
                sink.BeginFrame(2f);
                Assert.True(host.EvaluateFrame(in f2, 2f, 1L, sink));
                Assert.True(host.IsCustomScriptActive);
                Assert.NotNull(sink.NextRaidwideInSec);
                Assert.True(sink.Gazes.Length > 0 || sink.ForbiddenFacingArcs.Length > 0 || sink.ForbiddenDirectionsActive);

                // 目标消失未满 5 秒保持活跃，满 5 秒后卸载 ALC。
                var fMiss1 = MakeFrame(OverworldTerritoryId, 3000L, pos, playerInCombat: false);
                sink.BeginFrame(3f);
                host.EvaluateFrame(in fMiss1, 3f, 1L, sink);
                Assert.True(host.IsCustomScriptActive);

                var fMiss2 = MakeFrame(OverworldTerritoryId, 8500L, pos, playerInCombat: false);
                sink.BeginFrame(8.5f);
                Assert.False(host.EvaluateFrame(in fMiss2, 8.5f, 1L, sink));
                Assert.Null(host.ActiveDutyKey);
                Assert.False(host.IsCustomScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void QuestGwyddrud_ActivatesInMissionEmitsCircleAndTankBusterThenDisposes()
    {
        var (host, cacheDir) = CreateHost();
        try
        {
            using (host)
            {
                var pos = new Vector3(349f, 0f, -14f);
                var boss = MakeActor(BossId, GwyddrudDataId, pos, inCombat: true, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                var f1 = MakeFrame(OverworldTerritoryId, 1000L, pos, inMission: true, currentTargetId: BossId, entities: [boss]);
                sink.BeginFrame(1f);
                host.EvaluateFrame(in f1, 1f, 1L, sink);
                Assert.Equal("quest_gwyddrud", host.ActiveDutyKey);
                WaitForPrewarm(host, "quest_gwyddrud");

                var circleCast = new CombatEvent(CombatEventKind.CastStarted, BossId, 38231u, 2000L, 0, 1UL, PlayerId)
                {
                    EffectPositionYalms = pos
                };
                var tbCast = new CombatEvent(CombatEventKind.CastStarted, BossId, 38222u, 2000L, 1, 2UL, PlayerId)
                {
                    EffectPositionYalms = pos
                };
                var castingBoss = MakeActor(
                    BossId,
                    GwyddrudDataId,
                    pos,
                    inCombat: true,
                    targetObjectId: PlayerId,
                    isCasting: true,
                    castActionId: 38231u,
                    castRemainingMs: 3000L,
                    castTotalMs: 3500L,
                    castLocation: pos);
                var f2 = MakeFrame(OverworldTerritoryId, 2000L, pos, inMission: true, currentTargetId: BossId, events: [circleCast, tbCast], entities: [castingBoss]);
                sink.BeginFrame(2f);
                Assert.True(host.EvaluateFrame(in f2, 2f, 1L, sink));

                var foundCircle = false;
                var hazards = sink.Hazards;
                var meta = sink.HazardMeta;
                for (var i = 0; i < hazards.Length; i++)
                {
                    if (hazards[i].Kind == HazardKind.Circle && meta[i].ActionId == 38231u)
                        foundCircle = true;
                }
                Assert.True(foundCircle, "Expected HazardKind.Circle for action 38231u.");
                Assert.NotNull(sink.NextTankBusterInSec);

                // 切图立即卸载 ALC。
                var fZone = MakeFrame(OverworldTerritoryId + 1u, 2500L, pos, playerInCombat: false);
                sink.BeginFrame(2.5f);
                Assert.False(host.EvaluateFrame(in fZone, 2.5f, 1L, sink));
                Assert.Null(host.ActiveDutyKey);
                Assert.False(host.IsCustomScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void GoldSaucerSliceIsRight_PreservesBoundedArenaOutOfCombat()
    {
        var (host, cacheDir) = CreateHost();
        try
        {
            using (host)
            {
                var arenaCenter = new Vector3(70.564f, 0f, -35.954f);
                var yojimbo = MakeActor(BossId, SliceIsRightDataId, arenaCenter, inCombat: false, isBoss: false, isHostile: false);
                var sink = new EncounterMechanicSink();

                var f1 = MakeFrame(OverworldTerritoryId, 1000L, arenaCenter, playerInCombat: false, entities: [yojimbo]);
                sink.BeginFrame(1f);
                host.EvaluateFrame(in f1, 1f, 1L, sink);
                Assert.Equal("goldsaucer_the_slice_is_right", host.ActiveDutyKey);
                WaitForPrewarm(host, "goldsaucer_the_slice_is_right");

                sink.BeginFrame(2f);
                Assert.True(host.EvaluateFrame(in f1, 2f, 1L, sink));
                Assert.True(host.IsOverworldScriptActive);
                Assert.True(sink.HasArenaBounds);
                var arena = sink.ArenaBounds;
                Assert.False(arena.IsUnbounded);

                var gate = new BossArenaGate();
                var playerOutOfCombat = MakeFrame(OverworldTerritoryId, 2000L, arenaCenter, playerInCombat: false, entities: [yojimbo]);
                gate.Observe(in playerOutOfCombat);
                Assert.False(gate.IsBossEngaged);
                Assert.False(gate.Allows(in arena, new Vector2(arenaCenter.X, arenaCenter.Z), allowOverworldUnengaged: false));
                Assert.True(gate.Allows(in arena, new Vector2(arenaCenter.X, arenaCenter.Z), allowOverworldUnengaged: true));
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void MaturityPolicy_BlocksWipAndContributedByDefaultAndAllowsWhenConfigured()
    {
        var pos = new Vector3(100f, 0f, 100f);
        var darkscale = MakeActor(BossId, Darkscale1DataId, pos, inCombat: true, fateId: 100, targetObjectId: PlayerId);
        var archUltima = MakeActor(BossId + 1UL, ArchUltimaDataId, pos, inCombat: true, targetObjectId: PlayerId);
        var sink = new EncounterMechanicSink();

        // 默认 VerifiedOnly：WIP 与 Contributed 均被拦截。
        var (verifiedHost, cache1) = CreateHost(m => m.OverworldMaturity = OverworldMaturityPolicy.VerifiedOnly);
        try
        {
            using (verifiedHost)
            {
                var fWip = MakeFrame(OverworldTerritoryId, 1000L, pos, activeFateId: 100, currentTargetId: BossId, entities: [darkscale]);
                sink.BeginFrame(1f);
                Assert.False(verifiedHost.EvaluateFrame(in fWip, 1f, 1L, sink));
                Assert.Null(verifiedHost.ActiveDutyKey);

                var fContrib = MakeFrame(OverworldTerritoryId, 2000L, pos, inMission: true, currentTargetId: BossId + 1UL, entities: [archUltima]);
                sink.BeginFrame(2f);
                Assert.False(verifiedHost.EvaluateFrame(in fContrib, 2f, 1L, sink));
                Assert.Null(verifiedHost.ActiveDutyKey);
            }
        }
        finally
        {
            CleanupDir(cache1);
        }

        // IncludeContributed：允许 Contributed，仍拦截 WIP。
        var (contribHost, cache2) = CreateHost(m => m.OverworldMaturity = OverworldMaturityPolicy.IncludeContributed);
        try
        {
            using (contribHost)
            {
                var fWip = MakeFrame(OverworldTerritoryId, 1000L, pos, activeFateId: 100, currentTargetId: BossId, entities: [darkscale]);
                sink.BeginFrame(1f);
                Assert.False(contribHost.EvaluateFrame(in fWip, 1f, 1L, sink));
                Assert.Null(contribHost.ActiveDutyKey);

                var fContrib = MakeFrame(OverworldTerritoryId, 2000L, pos, inMission: true, currentTargetId: BossId + 1UL, entities: [archUltima]);
                sink.BeginFrame(2f);
                contribHost.EvaluateFrame(in fContrib, 2f, 1L, sink);
                Assert.Equal("quest_arch_ultima", contribHost.ActiveDutyKey);
            }
        }
        finally
        {
            CleanupDir(cache2);
        }

        // IncludeAllWip：允许 WIP。
        var (wipHost, cache3) = CreateHost(m => m.OverworldMaturity = OverworldMaturityPolicy.IncludeAllWip);
        try
        {
            using (wipHost)
            {
                var fWip = MakeFrame(OverworldTerritoryId, 1000L, pos, activeFateId: 100, currentTargetId: BossId, entities: [darkscale]);
                sink.BeginFrame(1f);
                wipHost.EvaluateFrame(in fWip, 1f, 1L, sink);
                Assert.Equal("fate_darkscale1", wipHost.ActiveDutyKey);
            }
        }
        finally
        {
            CleanupDir(cache3);
        }
    }

    [Fact]
    public void RemovedUnreal_NeverActivatesEvenUnderIncludeAllWip_AndManifestWins()
    {
        var (host, cacheDir) = CreateHost(m => m.OverworldMaturity = OverworldMaturityPolicy.IncludeAllWip);
        try
        {
            using (host)
            {
                var pos = new Vector3(100f, 0f, 100f);
                var removed = MakeActor(BossId, RemovedUltimaDataId, pos, inCombat: true, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                var fRemoved = MakeFrame(OverworldTerritoryId, 1000L, pos, inMission: true, currentTargetId: BossId, entities: [removed]);
                sink.BeginFrame(1f);
                Assert.False(host.EvaluateFrame(in fRemoved, 1f, 1L, sink));
                Assert.Null(host.ActiveDutyKey);
                Assert.False(host.PrewarmOverworldForReplay("removed_unreal_un1ultima", TimeSpan.FromSeconds(5)));

                // manifest 副本 M10S (1323) 必须压过同时出现的野外 DataId。
                var archaeotania = MakeActor(BossId + 1UL, ArchaeotaniaDataId, pos, inCombat: true, fateId: 1432, targetObjectId: PlayerId);
                var fManifest = MakeFrame(M10sTerritoryId, 2000L, pos, activeFateId: 1432, currentTargetId: BossId + 1UL, entities: [archaeotania]);
                sink.BeginFrame(2f);
                host.EvaluateFrame(in fManifest, 2f, 1L, sink);
                Assert.Equal("m10s", host.ActiveDutyKey);
                Assert.False(host.IsOverworldScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void MasterSwitchOff_BlocksAllOverworldScripts()
    {
        var (host, cacheDir) = CreateHost(m =>
        {
            m.EnableOverworldEncounters = false;
            m.OverworldMaturity = OverworldMaturityPolicy.IncludeAllWip;
        });
        try
        {
            using (host)
            {
                var pos = new Vector3(279f, 0f, 249f);
                var boss = MakeActor(BossId, ArchaeotaniaDataId, pos, inCombat: true, fateId: 1432, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                var f1 = MakeFrame(OverworldTerritoryId, 1000L, pos, activeFateId: 1432, currentTargetId: BossId, entities: [boss]);
                sink.BeginFrame(1f);
                Assert.False(host.EvaluateFrame(in f1, 1f, 1L, sink));
                Assert.Null(host.ActiveDutyKey);
                Assert.False(host.IsOverworldScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
        }
    }

    [Fact]
    public void BrokenOverworldScript_LatchesFailureWithoutRecompileLoop()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ae4-ow-broken-" + Guid.NewGuid().ToString("N"));
        var scriptDir = Path.Combine(tempRoot, "global", "overworld", "scripts", "fate_broken");
        Directory.CreateDirectory(scriptDir);
        Directory.CreateDirectory(Path.Combine(tempRoot, "global", "duties"));
        File.WriteAllText(Path.Combine(tempRoot, "global", "duties", "manifest.json"), "{\"schemaVersion\":1,\"dataVersion\":\"1\",\"dutiesFile\":\"global/duties/metadata.json\",\"entries\":[]}");
        File.WriteAllText(Path.Combine(tempRoot, "global", "duties", "metadata.json"), "{\"schemaVersion\":1,\"duties\":[]}");
        File.WriteAllText(
            Path.Combine(tempRoot, "global", "overworld", "overworld.json"),
            "{\"schemaVersion\":1,\"entries\":[{\"entryKey\":\"fate_broken\",\"dataId\":999991,\"name\":\"Broken\",\"territoryId\":0,\"maturity\":\"Verified\",\"hasCustomScript\":true}]}");
        File.WriteAllText(Path.Combine(scriptDir, "BrokenScript.cs"), "public class Broken { SYNTAX ERROR HERE }");

        var (host, cacheDir) = CreateHost(dutiesDir: tempRoot);
        try
        {
            using (host)
            {
                var pos = new Vector3(100f, 0f, 100f);
                var broken = MakeActor(BossId, 999991u, pos, inCombat: true, fateId: 1, targetObjectId: PlayerId);
                var sink = new EncounterMechanicSink();

                var f1 = MakeFrame(OverworldTerritoryId, 1000L, pos, activeFateId: 1, currentTargetId: BossId, entities: [broken]);
                sink.BeginFrame(1f);
                host.EvaluateFrame(in f1, 1f, 1L, sink);
                Assert.False(host.PrewarmOverworldForReplay("fate_broken", TimeSpan.FromSeconds(10)));
                var stateAfterFail = host.GetDebugInfo().ScriptState;
                Assert.True(stateAfterFail is EncounterScriptState.Failed or EncounterScriptState.NegativeCached);

                // 后续帧不得再次触发预热编译。
                var f2 = MakeFrame(OverworldTerritoryId, 2000L, pos, activeFateId: 1, currentTargetId: BossId, entities: [broken]);
                sink.BeginFrame(2f);
                Assert.False(host.EvaluateFrame(in f2, 2f, 1L, sink));
                Assert.NotEqual(EncounterScriptState.Prewarming, host.GetDebugInfo().ScriptState);
                Assert.False(host.IsCustomScriptActive);
            }
        }
        finally
        {
            CleanupDir(cacheDir);
            CleanupDir(tempRoot);
        }
    }
}
