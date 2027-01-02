using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #492 回归测试：第三巡行（a30shantoto, Territory 1368）全部 4 个首领核心机制与跨副本多施法者同心环修复。
/// </summary>
public sealed class A30ShantotoEncounterScriptTests
{
    private const uint TerritoryT1368 = 1368u;
    private const ulong PlayerId = 1001UL;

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
        tempDir = Path.Combine(Path.GetTempPath(), $"ae4_a30_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "a30shantoto", "scripts", "A30shantotoEncounterScript.cs");
        var loaded = new EncounterScriptCompiler().CompileFromFiles([path], tempDir);
        Assert.True(loaded.Succeeded, $"A30shantoto compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDelete(string path)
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

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector3 pos, float facing = 0f,
        uint castActionId = 0u, long castRemainingMs = 0L, Vector3? castLocation = null, float? castRotation = null) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 5f, facing,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = true,
            CastLocation = castLocation,
            CastRotation = castRotation
        };

    private static EntitySnapshot MakeHelper(ulong id, uint dataId, Vector3 pos, float facing = 0f,
        uint castActionId = 0u, long castRemainingMs = 0L, Vector3? castLocation = null, float? castRotation = null) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 0.5f, facing,
            false, castActionId != 0u, castActionId != 0u ? castActionId : null, castActionId != 0u ? castRemainingMs : null,
            false, false, false, true, 1u, 1u, 0u, 0u, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            CastLocation = castLocation,
            CastRotation = castRotation
        };

    private static EntitySnapshot MakePlayerEntity(ulong id, Vector3 pos) =>
        new(id, 0u, CombatEntityCategory.PartyMember, pos, 0.5f, 0f,
            false, false, null, null, true, false, false, true, 170_000u, 170_000u, 10_000u, 10_000u, null)
        {
            ObjectKind = EntityObjectKind.Player
        };

    private static EncounterMechanicSink Step(
        MultiBossEncounterScript script,
        EncounterWorldTracker tracker,
        long nowMs,
        Vector3 playerPos,
        EntitySnapshot[] entities,
        CombatEvent[]? events = null,
        StatusSnapshot[]? statuses = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(nowMs, TerritoryT1368, 1UL),
            Player = new PlayerSnapshot(PlayerId, JobId.Summoner, 100, playerPos, 0f,
                170_000u, 170_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
            {
                Role = JobRole.MagicDps
            },
            Entities = entities,
            Party = new PartyMemberSnapshot[]
            {
                new(0, PlayerId, JobId.Summoner, 100, 170_000u, 170_000u, 10_000u, 10_000u, false)
                {
                    Role = JobRole.MagicDps,
                    PositionYalms = playerPos
                }
            },
            Statuses = statuses ?? Array.Empty<StatusSnapshot>(),
            Events = new CombatEventBatch(Math.Max(0L, nowMs - 20L), nowMs, new EventLoss(EventLossKind.Complete, null), events ?? [])
        };
        var active = script.SyncActiveBoss(in frame);
        Assert.NotNull(active);
        var world = tracker.ProcessFrame(in frame, active);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(world.NowSec);
        script.Update(in world);
        script.Emit(in world, sink);
        return sink;
    }

    [Fact]
    public void Boss1_Shantoto_DiagrammaticDoorwayTethers_AndAeroDynamicsWindKb_Work()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong bossId = 2001UL;
            const ulong n1 = 2101UL;
            const ulong n2 = 2102UL;
            const ulong n3 = 2103UL;
            const ulong pillarId = 2201UL;
            var boss = MakeBoss(bossId, 0x4D9Fu, new Vector3(0f, 30f, -720f));
            var h1 = MakeHelper(n1, 0x4DDDu, new Vector3(-12f, 30f, -720f));
            var h2 = MakeHelper(n2, 0x4DDDu, new Vector3(12f, 30f, -720f));
            var h3 = MakeHelper(n3, 0x4DDDu, new Vector3(0f, 30f, -708f));

            // 1. 紫线 384/383 提前预测 50201/50202：第 1 跳活跃、第 2 跳为 FutureHazard。
            var sinkTether = Step(script, tracker, 10_000L, new Vector3(0f, 30f, -720f),
                [MakePlayerEntity(PlayerId, new Vector3(0f, 30f, -720f)), boss, h1, h2, h3],
                events:
                [
                    new CombatEvent(CombatEventKind.Tether, n1, 384u, 10_000L, 1, 1UL, TargetObjectId: n2),
                    new CombatEvent(CombatEventKind.Tether, n2, 383u, 10_000L, 1, 2UL, TargetObjectId: n3)
                ]);

            Assert.Equal(1, sinkTether.Hazards.Length);
            Assert.Equal(HazardKind.Donut, sinkTether.Hazards[0].Kind);
            Assert.Equal(6f, sinkTether.Hazards[0].Param2, 1);
            Assert.InRange(sinkTether.Hazards[0].Origin.X, -12.1f, -11.9f);
            Assert.Equal(1, sinkTether.FutureHazards.Length);
            Assert.Equal(HazardKind.Donut, sinkTether.FutureHazards[0].Kind);
            Assert.InRange(sinkTether.FutureHazards[0].Origin.X, 11.9f, 12.1f);

            // 第 1 跳结算弹出后，第 2 跳立刻晋升为活跃危险。
            var sinkPop = Step(script, tracker, 20_100L, new Vector3(0f, 30f, -720f),
                [MakePlayerEntity(PlayerId, new Vector3(0f, 30f, -720f)), boss, h2, h3],
                events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, 50201u, 20_100L, 2, 3UL)]);
            Assert.Equal(1, sinkPop.Hazards.Length);
            Assert.InRange(sinkPop.Hazards[0].Origin.X, 11.9f, 12.1f);

            // 2. 50194 石柱安全墙 + SID 5398 东风魔印 -> 40m 向西定向击退并携带 2 条安全墙。
            var pillar = MakeHelper(pillarId, 9020u, new Vector3(0f, 30f, -740f), facing: 0f,
                castActionId: 50194u, castRemainingMs: 4_800L, castLocation: new Vector3(0f, 30f, -740f), castRotation: 0f);
            var sinkWind = Step(script, tracker, 30_000L, new Vector3(0f, 30f, -720f),
                [MakePlayerEntity(PlayerId, new Vector3(0f, 30f, -720f)), boss, pillar],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, pillarId, 50194u, 30_000L, 3, 4UL),
                    new CombatEvent(CombatEventKind.StatusApplied, 0UL, 5398u, 30_000L, 3, 5UL, TargetObjectId: PlayerId)
                ],
                statuses: [new StatusSnapshot(PlayerId, 5398u, 0UL, RemainingMs: 8_000L, Stacks: null)]);

            var kb = Assert.Single(sinkWind.Knockbacks.ToArray());
            Assert.Equal(50199u, kb.ActionId);
            Assert.Equal(40f, kb.DistanceYalms, 1);
            Assert.False(kb.IsRadial);
            Assert.True(kb.ImmuneCanNegate);
            Assert.Equal(2, kb.SafeWallCount);
            Assert.InRange(kb.DirectionRad, -MathF.PI * 0.5f - 0.01f, -MathF.PI * 0.5f + 0.01f);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Boss2_Alexander_RotatingCone_RadiantSacrament_Waves_AndMegaHoly_Work()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong bossId = 3001UL;
            const ulong h1 = 3101UL;
            const ulong h2 = 3102UL;
            const ulong h3 = 3103UL;
            var boss = MakeBoss(bossId, 0x4D5Cu, new Vector3(0f, -450f, 360f));
            var playerPos = new Vector3(0f, -450f, 370f);

            // 1. 电网边界缩进 1.5m。
            var sinkInit = Step(script, tracker, 10_000L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss]);
            Assert.Equal(ArenaBoundsKind.Rect, sinkInit.ArenaBounds.Kind);
            Assert.Equal(1.5f, sinkInit.ArenaBounds.PlayerEdgeInsetYalms, 2);

            // 2. Icon 692 触发 360° 旋转扇形，50478 瞬发推进旋转角。
            var sinkCone0 = Step(script, tracker, 16_800L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.Headmarker, bossId, 692u, 16_800L, 1, 1UL, TargetObjectId: bossId)]);
            Assert.Single(sinkCone0.Hazards.ToArray());
            Assert.Equal(HazardKind.Cone, sinkCone0.Hazards[0].Kind);
            Assert.Equal(0f, sinkCone0.Hazards[0].FacingRadians, 2);
            Assert.Equal(2, sinkCone0.FutureHazards.Length);

            var sinkCone1 = Step(script, tracker, 30_800L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, 50478u, 30_800L, 2, 2UL)]);
            Assert.Single(sinkCone1.Hazards.ToArray());
            Assert.InRange(sinkCone1.Hazards[0].FacingRadians, -(20f * MathF.PI / 180f) - 0.02f, -(20f * MathF.PI / 180f) + 0.02f);

            // 3. MapEffect 0x14 (row=0, col=0 -> center -20, 340) 触发拜火圣礼格子，0x00080004 清除。
            var sinkGrid = Step(script, tracker, 80_000L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 80_000L, 3, 3UL, AuxiliaryValue: 0x14u)]);
            var foundGrid = false;
            for (var i = 0; i < sinkGrid.HazardMeta.Length; i++)
            {
                if (sinkGrid.HazardMeta[i].ActionId == 50141u)
                {
                    foundGrid = true;
                    Assert.Equal(HazardKind.Rect, sinkGrid.Hazards[i].Kind);
                    Assert.InRange(sinkGrid.Hazards[i].Origin.X, -20.1f, -19.9f);
                    Assert.InRange(sinkGrid.Hazards[i].Origin.Y, 339.9f, 340.1f);
                }
            }
            Assert.True(foundGrid);

            var sinkGridClear = Step(script, tracker, 85_000L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 85_000L, 4, 4UL, AuxiliaryValue: 0x14u)]);
            Assert.DoesNotContain(sinkGridClear.HazardMeta.ToArray(), m => m.ActionId == 50141u);

            // 4. 50134/50135/50136 三环按 EndSec 分波（当前 1 环活跃，次环 FutureHazard）。
            var cFar = MakeHelper(h1, 9020u, new Vector3(0f, -450f, 360f), castActionId: 50136u, castRemainingMs: 9_500L);
            var cMid = MakeHelper(h2, 9020u, new Vector3(0f, -450f, 360f), castActionId: 50135u, castRemainingMs: 11_500L);
            var cClose = MakeHelper(h3, 9020u, new Vector3(0f, -450f, 360f), castActionId: 50134u, castRemainingMs: 13_500L);
            var sinkRings = Step(script, tracker, 90_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, cFar, cMid, cClose],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, h1, 50136u, 90_000L, 5, 5UL),
                    new CombatEvent(CombatEventKind.CastStarted, h2, 50135u, 90_000L, 5, 6UL),
                    new CombatEvent(CombatEventKind.CastStarted, h3, 50134u, 90_000L, 5, 7UL)
                ]);
            var activeRings = 0;
            for (var i = 0; i < sinkRings.HazardMeta.Length; i++)
            {
                if (sinkRings.HazardMeta[i].ActionId is 50134u or 50135u or 50136u)
                    activeRings++;
            }
            Assert.Equal(1, activeRings);
            Assert.True(sinkRings.FutureHazards.Length >= 1);

            // 5. Icon 590 MegaHoly 3 连分摊。
            var sinkMh = Step(script, tracker, 100_000L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.Headmarker, bossId, 590u, 100_000L, 6, 8UL, TargetObjectId: PlayerId)]);
            Assert.True(sinkMh.HasGoal);
            Assert.Equal(GoalHintKind.StackOnAlly, sinkMh.LastGoalHintKind);
            Step(script, tracker, 107_000L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, 50158u, 107_000L, 7, 9UL)]);
            var sinkMh2 = Step(script, tracker, 108_500L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, 50159u, 108_500L, 8, 10UL)]);
            Assert.True(sinkMh2.HasGoal);
            var sinkMhEnd = Step(script, tracker, 110_000L, playerPos, [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.ActionEffect, bossId, 50159u, 110_000L, 9, 11UL)]);
            Assert.False(sinkMhEnd.HasGoal);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Trash_Promathia_FalseGenesisPlatforms_AndEmptySeedSafeWalls_Work()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong bossId = 4001UL;
            const ulong seedId = 4101UL;
            var boss = MakeBoss(bossId, 0x4DEEu, new Vector3(-820f, -900f, -820f));
            var centerPos = new Vector3(-820f, -900f, -820f);

            // 1. 50343 虚无世界读条期引导玩家进最近平台 (-820, -807)。
            var southApproach = new Vector3(-820f, -900f, -818f);
            var sinkPrep = Step(script, tracker, 111_050L, southApproach,
                [MakePlayerEntity(PlayerId, southApproach), boss],
                events: [new CombatEvent(CombatEventKind.CastStarted, bossId, 50343u, 111_050L, 1, 1UL)]);
            Assert.True(sinkPrep.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkPrep.LastGoalHintKind);
            Assert.True(sinkPrep.GoalIsMandatory);
            Assert.InRange(sinkPrep.Goal.TargetPosition.Y, -807.1f, -806.9f);

            // 2. ActionEffect + CastCancelled + MapEffect 0x0C (0x00020001) 切换为 3 块旋转正方形小平台。
            var sinkPlat = Step(script, tracker, 121_500L, new Vector3(-820f, -900f, -807f),
                [MakePlayerEntity(PlayerId, new Vector3(-820f, -900f, -807f)), boss],
                events:
                [
                    new CombatEvent(CombatEventKind.ActionEffect, bossId, 50343u, 120_439L, 2, 2UL),
                    new CombatEvent(CombatEventKind.CastCancelled, bossId, 50343u, 120_461L, 2, 3UL),
                    new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 121_483L, 2, 4UL, AuxiliaryValue: 0x0Cu)
                ]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sinkPlat.ArenaBounds.Kind);
            Assert.True(sinkPlat.ArenaBounds.ContainsRawPoint(new Vector2(-820f, -807f)));
            Assert.True(sinkPlat.ArenaBounds.ContainsRawPoint(new Vector2(-808.724f, -826.5f)));
            Assert.True(sinkPlat.ArenaBounds.ContainsRawPoint(new Vector2(-831.258f, -826.5f)));
            Assert.False(sinkPlat.ArenaBounds.ContainsRawPoint(new Vector2(-820f, -820f)));

            // 3. 50349 空虚之种在小平台上发射带 8 条安全墙的击退与靠角 KnockbackDependent 锚点。
            var seed = MakeHelper(seedId, 0x4DF0u, new Vector3(-820f, -900f, -807f),
                castActionId: 50349u, castRemainingMs: 5_000L, castLocation: new Vector3(-820f, -900f, -807f));
            var sinkSeed = Step(script, tracker, 142_000L, new Vector3(-820f, -900f, -807f),
                [MakePlayerEntity(PlayerId, new Vector3(-820f, -900f, -807f)), boss, seed],
                events: [new CombatEvent(CombatEventKind.CastStarted, seedId, 50349u, 142_000L, 3, 5UL)]);
            var kb = Assert.Single(sinkSeed.Knockbacks.ToArray());
            Assert.Equal(50349u, kb.ActionId);
            Assert.Equal(8, kb.SafeWallCount);
            Assert.True(sinkSeed.HasGoal);
            Assert.True(sinkSeed.GoalIsMandatory);
            Assert.True(sinkSeed.GoalIsKnockbackDependent);

            // 4. MapEffect 0x0C (0x00080004) 恢复 Circle(25)。
            var sinkRestore = Step(script, tracker, 174_700L, centerPos,
                [MakePlayerEntity(PlayerId, centerPos), boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00080004u, 174_683L, 4, 6UL, AuxiliaryValue: 0x0Cu)]);
            Assert.Equal(ArenaBoundsKind.Circle, sinkRestore.ArenaBounds.Kind);
            Assert.True(sinkRestore.ArenaBounds.ContainsRawPoint(new Vector2(-820f, -820f)));
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Boss3_Shinryu_Floors_Towers_GazeStayMove_AndMultiHelperBurst_Work()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong bossId = 5001UL;
            const ulong h1 = 5101UL;
            const ulong h2 = 5102UL;
            const ulong h3 = 5103UL;
            const ulong h4 = 5104UL;
            var boss = MakeBoss(bossId, 0x4D92u, new Vector3(820f, -879f, -845f));
            var topPos = new Vector3(820f, -879f, -810f);
            var botPos = new Vector3(820f, -900f, -810f);

            // 1. P1 上层玩家遇 49107 宇宙吐息：引导前往洞口 (820, -826)；下层玩家避让洞口。
            var hBreath = MakeHelper(h1, 9020u, new Vector3(820f, -879f, -820f), castActionId: 49107u, castRemainingMs: 7_000L);
            var sinkTop = Step(script, tracker, 10_000L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss, hBreath],
                events: [new CombatEvent(CombatEventKind.CastStarted, h1, 49107u, 10_000L, 1, 1UL)]);
            Assert.True(sinkTop.HasGoal);
            Assert.Equal(GoalHintKind.PointAnchor, sinkTop.LastGoalHintKind);
            Assert.InRange(sinkTop.Goal.TargetPosition.Y, -826.1f, -825.9f);

            var sinkBot = Step(script, tracker, 10_100L, botPos,
                [MakePlayerEntity(PlayerId, botPos), boss, hBreath]);
            Assert.False(sinkBot.HasGoal);
            Assert.Single(sinkBot.Hazards.ToArray());
            Assert.Equal(HazardKind.Circle, sinkBot.Hazards[0].Kind);
            Assert.InRange(sinkBot.Hazards[0].Origin.Y, -826.1f, -825.9f);

            // 2. 49113 黄昏星云 + SID 5353 暗 -> 上层玩家引导下跳。
            var sinkTwilight = Step(script, tracker, 43_800L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss],
                events:
                [
                    new CombatEvent(CombatEventKind.CastFinished, h1, 49107u, 43_000L, 2, 2UL),
                    new CombatEvent(CombatEventKind.StatusApplied, 0UL, 5353u, 43_700L, 2, 3UL, TargetObjectId: PlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, bossId, 49113u, 43_752L, 2, 4UL)
                ],
                statuses: [new StatusSnapshot(PlayerId, 5353u, 0UL, RemainingMs: 25_000L, Stacks: null)]);
            Assert.True(sinkTwilight.HasGoal);
            Assert.InRange(sinkTwilight.Goal.TargetPosition.Y, -826.1f, -825.9f);

            // 3. Icon 681 (面对) + Icon 682 (静止) 分别发射 Gaze(ExtraParam=1) 与 Acceleration。
            var sinkGaze = Step(script, tracker, 75_000L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss],
                events:
                [
                    new CombatEvent(CombatEventKind.CastFinished, bossId, 49113u, 74_000L, 3, 5UL),
                    new CombatEvent(CombatEventKind.Headmarker, PlayerId, 681u, 74_643L, 3, 6UL, TargetObjectId: PlayerId),
                    new CombatEvent(CombatEventKind.Headmarker, PlayerId, 682u, 74_643L, 3, 7UL, TargetObjectId: PlayerId)
                ]);
            Assert.Single(sinkGaze.Gazes.ToArray());
            Assert.Equal(1, sinkGaze.Gazes[0].ExtraParam);
            Assert.True(sinkGaze.StillnessWindow.IsActive);

            // 4. P2 转场后停止洞口避让。
            var sinkP2 = Step(script, tracker, 180_000L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x02000100u, 179_930L, 4, 8UL, AuxiliaryValue: 0x00u)]);
            Assert.False(sinkP2.HasGoal);
            Assert.Equal(0, sinkP2.Hazards.Length);

            // 5. 49140 踩塔在玩家持有 SID 2852 (治疗效果降低) 时不再分配玩家踩塔。
            var tower = MakeHelper(h2, 9020u, new Vector3(806f, -879f, -830f), castActionId: 49140u, castRemainingMs: 8_000L);
            var sinkTowerForbidden = Step(script, tracker, 237_000L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss, tower],
                events: [new CombatEvent(CombatEventKind.CastStarted, h2, 49140u, 237_000L, 5, 9UL)],
                statuses: [new StatusSnapshot(PlayerId, 2852u, 0UL, RemainingMs: 20_000L, Stacks: null)]);
            Assert.False(sinkTowerForbidden.HasGoal);

            // 6. 并发 2 组多 Helper 49171/49172/49173 磁暴正确推进全部 3 环。
            var bA1 = MakeHelper(h1, 9020u, new Vector3(805f, -879f, -820f), castActionId: 49171u, castRemainingMs: 5_000L);
            var bB1 = MakeHelper(h2, 9020u, new Vector3(835f, -879f, -820f), castActionId: 49171u, castRemainingMs: 5_000L);
            var bA2 = MakeHelper(h3, 9020u, new Vector3(805f, -879f, -820f));
            var bB2 = MakeHelper(h4, 9020u, new Vector3(835f, -879f, -820f));
            var sinkBurst1 = Step(script, tracker, 337_655L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss, bA1, bB1, bA2, bB2],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, h1, 49171u, 337_655L, 6, 10UL),
                    new CombatEvent(CombatEventKind.CastStarted, h2, 49171u, 337_655L, 6, 11UL)
                ]);
            Assert.Equal(2, sinkBurst1.Hazards.Length);
            Assert.All(sinkBurst1.Hazards.ToArray(), h => Assert.Equal(HazardKind.Circle, h.Kind));

            // 用不同 Helper (h3, h4) 结算第 1 环 49171，应按圆心距离成功推进到第 2 环 49172 (Donut 10..20)。
            var sinkBurst2 = Step(script, tracker, 342_670L, topPos,
                [MakePlayerEntity(PlayerId, topPos), boss, bA2, bB2],
                events:
                [
                    new CombatEvent(CombatEventKind.ActionEffect, h3, 49171u, 342_670L, 7, 12UL),
                    new CombatEvent(CombatEventKind.ActionEffect, h4, 49171u, 342_670L, 7, 13UL)
                ]);
            Assert.Equal(2, sinkBurst2.Hazards.Length);
            Assert.All(sinkBurst2.Hazards.ToArray(), h =>
            {
                Assert.Equal(HazardKind.Donut, h.Kind);
                Assert.Equal(10f, h.Param2, 1);
                Assert.Equal(20f, h.Param1, 1);
            });
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Promathia_WheelAndBastion_ExplosionCancelAndTimeout_DoNotDeadlock()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 4001UL;
            const ulong expA = 4201UL;
            const ulong expB = 4202UL;
            var boss = MakeBoss(bossId, 0x4DEEu, new Vector3(-820f, -900f, -820f));
            var playerPos = new Vector3(-820f, -900f, -815f);
            var hExpA = MakeHelper(expA, 0x4DF0u, playerPos, castActionId: 50320u, castRemainingMs: 2_000L);
            var hExpB = MakeHelper(expB, 0x4DF0u, playerPos, castActionId: 50320u, castRemainingMs: 2_000L);

            // Bastion (688) while two 50320 explosions are pending -> FutureHazard (AutoHazardSensor may emit 50320 AoEs).
            var sinkPending = Step(script, tracker, 10_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, hExpA, hExpB],
                events:
                [
                    new CombatEvent(CombatEventKind.Headmarker, bossId, 688u, 10_000L, 1, 1UL, TargetObjectId: bossId),
                    new CombatEvent(CombatEventKind.CastStarted, expA, 50320u, 10_000L, 1, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, expB, 50320u, 10_000L, 1, 3UL)
                ]);
            Assert.DoesNotContain(sinkPending.Hazards.ToArray(), h => h.Id == 50324u);
            Assert.Contains(sinkPending.FutureHazards.ToArray(), h => h.Id == 50324u);

            // Cancel expA, still one pending (expB).
            var sinkOneLeft = Step(script, tracker, 10_500L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, hExpB],
                events: [new CombatEvent(CombatEventKind.CastCancelled, expA, 50320u, 10_500L, 2, 4UL)]);
            Assert.DoesNotContain(sinkOneLeft.Hazards.ToArray(), h => h.Id == 50324u);
            Assert.Contains(sinkOneLeft.FutureHazards.ToArray(), h => h.Id == 50324u);

            // Timeout expB (> EndSec + 1.5s) -> Bastion promotes to active Hazard without deadlock.
            var sinkTimeout = Step(script, tracker, 14_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss]);
            Assert.Contains(sinkTimeout.Hazards.ToArray(), h => h.Id == 50324u);
            Assert.DoesNotContain(sinkTimeout.FutureHazards.ToArray(), h => h.Id == 50324u);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Promathia_EmptySeed_MultiPlatformSelectsNearestAndCancelsIndependently()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 4001UL;
            const ulong seedSouthId = 4101UL;
            const ulong seedEastId = 4102UL;
            var boss = MakeBoss(bossId, 0x4DEEu, new Vector3(-820f, -900f, -820f));
            var southOrigin = new Vector3(-820f, -900f, -807f);
            var eastOrigin = new Vector3(-808.724f, -900f, -826.5f);

            // Switch to 3-platform arena.
            Step(script, tracker, 10_000L, southOrigin,
                [MakePlayerEntity(PlayerId, southOrigin), boss],
                events: [new CombatEvent(CombatEventKind.MapEffect, 0UL, 0x00020001u, 10_000L, 1, 1UL, AuxiliaryValue: 0x0Cu)]);

            var seedS = MakeHelper(seedSouthId, 0x4DF0u, southOrigin, castActionId: 50349u, castRemainingMs: 5_000L, castLocation: southOrigin);
            var seedE = MakeHelper(seedEastId, 0x4DF0u, eastOrigin, castActionId: 50349u, castRemainingMs: 5_000L, castLocation: eastOrigin);
            var sinkEast = Step(script, tracker, 11_000L, eastOrigin,
                [MakePlayerEntity(PlayerId, eastOrigin), boss, seedS, seedE],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, seedSouthId, 50349u, 11_000L, 2, 2UL),
                    new CombatEvent(CombatEventKind.CastStarted, seedEastId, 50349u, 11_000L, 2, 3UL)
                ]);
            var kbEast = Assert.Single(sinkEast.Knockbacks.ToArray());
            Assert.True(Vector2.Distance(kbEast.OriginXZ, new Vector2(eastOrigin.X, eastOrigin.Z)) < 0.2f);
            Assert.True(sinkEast.HasGoal && sinkEast.GoalIsKnockbackDependent);

            // Cancelling south seed does NOT clear east seed.
            var sinkAfterCancel = Step(script, tracker, 11_500L, eastOrigin,
                [MakePlayerEntity(PlayerId, eastOrigin), boss, seedE],
                events: [new CombatEvent(CombatEventKind.CastCancelled, seedSouthId, 50349u, 11_500L, 3, 4UL)]);
            var kbStill = Assert.Single(sinkAfterCancel.Knockbacks.ToArray());
            Assert.True(Vector2.Distance(kbStill.OriginXZ, new Vector2(eastOrigin.X, eastOrigin.Z)) < 0.2f);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Promathia_DeadlyRebirth_CastCancelled_ResetsKnockback()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 4001UL;
            var boss = MakeBoss(bossId, 0x4DEEu, new Vector3(-820f, -900f, -820f), castActionId: 50694u, castRemainingMs: 8_000L);
            var playerPos = new Vector3(-820f, -900f, -815f);

            var sinkActive = Step(script, tracker, 10_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.CastStarted, bossId, 50694u, 10_000L, 1, 1UL)]);
            Assert.Single(sinkActive.Knockbacks.ToArray());

            var sinkCancelled = Step(script, tracker, 11_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), MakeBoss(bossId, 0x4DEEu, new Vector3(-820f, -900f, -820f))],
                events: [new CombatEvent(CombatEventKind.CastCancelled, bossId, 50694u, 11_000L, 2, 2UL)]);
            Assert.Empty(sinkCancelled.Knockbacks.ToArray());
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Shantoto_DiagrammaticDoorway_MatchesCasterAndPreservesStableIds()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 2001UL;
            const ulong n1 = 2101UL;
            const ulong n2 = 2102UL;
            var boss = MakeBoss(bossId, 0x4D9Fu, new Vector3(0f, 30f, -720f));
            var h1 = MakeHelper(n1, 0x4DDDu, new Vector3(-12f, 30f, -720f));
            var h2 = MakeHelper(n2, 0x4DDDu, new Vector3(12f, 30f, -720f));
            var playerPos = new Vector3(0f, 30f, -720f);

            var sinkTether = Step(script, tracker, 10_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, h1, h2],
                events: [new CombatEvent(CombatEventKind.Tether, n1, 384u, 10_000L, 1, 1UL, TargetObjectId: n2)]);
            var firstId = sinkTether.Hazards[0].Id;
            var secondId = sinkTether.FutureHazards[0].Id;
            Assert.NotEqual(firstId, secondId);

            // Second node starts casting 50202 at moved location (14, -718): must NOT overwrite queue[0].
            var h2Cast = MakeHelper(n2, 0x4DDDu, new Vector3(14f, 30f, -718f),
                castActionId: 50202u, castRemainingMs: 1_000L, castLocation: new Vector3(14f, 30f, -718f));
            var sinkSecondUpdate = Step(script, tracker, 11_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, h1, h2Cast],
                events: [new CombatEvent(CombatEventKind.CastStarted, n2, 50202u, 11_000L, 2, 2UL)]);
            Assert.Equal(firstId, sinkSecondUpdate.Hazards[0].Id);
            Assert.InRange(sinkSecondUpdate.Hazards[0].Origin.X, -12.1f, -11.9f);
            Assert.Equal(secondId, sinkSecondUpdate.FutureHazards[0].Id);
            Assert.InRange(sinkSecondUpdate.FutureHazards[0].Origin.X, 13.9f, 14.1f);

            // After queue[0] pops, queue[1] promotes keeping its own HazardId.
            var sinkPromoted = Step(script, tracker, 11_500L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, h2Cast],
                events: [new CombatEvent(CombatEventKind.ActionEffect, n1, 50201u, 11_500L, 3, 3UL)]);
            Assert.Equal(secondId, sinkPromoted.Hazards[0].Id);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Shantoto_SuperiorStoneII_DeduplicatesAndClearsOnCancel()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 2001UL;
            const ulong pillarId = 2201UL;
            var boss = MakeBoss(bossId, 0x4D9Fu, new Vector3(0f, 30f, -720f));
            var pillar = MakeHelper(pillarId, 9020u, new Vector3(0f, 30f, -740f),
                castActionId: 50194u, castRemainingMs: 4_800L, castLocation: new Vector3(0f, 30f, -740f), castRotation: 0f);
            var playerPos = new Vector3(0f, 30f, -720f);

            Step(script, tracker, 10_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, pillar],
                events:
                [
                    new CombatEvent(CombatEventKind.CastStarted, pillarId, 50194u, 10_000L, 1, 1UL),
                    new CombatEvent(CombatEventKind.CastStarted, pillarId, 50194u, 10_000L, 1, 2UL)
                ]);
            var sinkCut = Step(script, tracker, 12_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.CastFinished, bossId, 50193u, 12_000L, 2, 3UL)]);
            Assert.Equal(ArenaBoundsKind.ComplexPolygon, sinkCut.ArenaBounds.Kind);
            Assert.False(sinkCut.ArenaBounds.ContainsRawPoint(new Vector2(0f, -730f)));

            // Cancelling the sole pillar restores outer rect.
            var sinkRestored = Step(script, tracker, 13_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss],
                events: [new CombatEvent(CombatEventKind.CastCancelled, pillarId, 50194u, 13_000L, 3, 4UL)]);
            Assert.Equal(ArenaBoundsKind.Rect, sinkRestored.ArenaBounds.Kind);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Shinryu_VortexGaze_UsesBladeActionIdAndBuffersFirstFrameIcons()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 5001UL;
            var boss = MakeBoss(bossId, 0x4D92u, new Vector3(820f, -879f, -845f), castActionId: 49161u, castRemainingMs: 7_000L);
            var topPos = new Vector3(820f, -879f, -810f);

            var initFrame = new CombatFrame
            {
                Header = new CombatFrameHeader(10_000L, TerritoryT1368, 1UL),
                Player = new PlayerSnapshot(PlayerId, JobId.Summoner, 100, topPos, 0f,
                    170_000u, 170_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.MagicDps
                },
                Entities = new EntitySnapshot[] { MakePlayerEntity(PlayerId, topPos), boss },
                Party = new PartyMemberSnapshot[]
                {
                    new(0, PlayerId, JobId.Summoner, 100, 170_000u, 170_000u, 10_000u, 10_000u, false)
                    {
                        Role = JobRole.MagicDps,
                        PositionYalms = topPos
                    }
                },
                Statuses = Array.Empty<StatusSnapshot>(),
                Events = new CombatEventBatch(9_980L, 10_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };
            var active = script.SyncActiveBoss(in initFrame);
            Assert.NotNull(active);

            // Dispatch before Update caches _selfEntityId, with IsLocalPlayer=false.
            var bossActor = new EncounterActor { EntityId = bossId, DataId = 0x4D92u, IsHostile = true, PositionYalms = new Vector3(820f, -879f, -845f) };
            var playerStub = new EncounterActor { EntityId = PlayerId, IsLocalPlayer = false, PositionYalms = topPos };
            active!.DispatchCastStarted(in bossActor, new ActorCastInfo { ActionId = 49161u, StartSec = 10f, EndSec = 17f }, 10f);
            active.DispatchEventIcon(in playerStub, 681u, PlayerId, 10f);
            active.DispatchEventIcon(in playerStub, 682u, PlayerId, 10f);

            var sink = Step(script, tracker, 10_100L, topPos, [MakePlayerEntity(PlayerId, topPos), boss]);
            var gaze = Assert.Single(sink.Gazes.ToArray());
            Assert.Equal(49161u, gaze.ActionId);
            Assert.Equal(1, gaze.ExtraParam);
            Assert.True(sink.StillnessWindow.IsActive);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }

    [Fact]
    public void Alexander_ElectrifyTether_RefreshSortsSoonestFirst()
    {
        using var loaded = LoadScript(out var tempDir);
        try
        {
            var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            const ulong bossId = 3001UL;
            const ulong s1 = 3301UL;
            const ulong s2 = 3302UL;
            const ulong s3 = 3303UL;
            var boss = MakeBoss(bossId, 0x4D5Cu, new Vector3(0f, -450f, 360f));
            var a1 = MakeHelper(s1, 9020u, new Vector3(-10f, -450f, 360f));
            var a2 = MakeHelper(s2, 9020u, new Vector3(0f, -450f, 360f));
            var a3 = MakeHelper(s3, 9020u, new Vector3(10f, -450f, 360f));
            var playerPos = new Vector3(0f, -450f, 370f);

            Step(script, tracker, 10_000L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, a1, a2, a3],
                events:
                [
                    new CombatEvent(CombatEventKind.Tether, s1, 428u, 10_000L, 1, 1UL, TargetObjectId: PlayerId),
                    new CombatEvent(CombatEventKind.Tether, s2, 428u, 10_500L, 1, 2UL, TargetObjectId: PlayerId),
                    new CombatEvent(CombatEventKind.Tether, s3, 428u, 11_000L, 1, 3UL, TargetObjectId: PlayerId)
                ]);

            // Refresh s3 with a 1s cast so its EndSec is much earlier than s1/s2; must be in top 2 emitted.
            var a3Cast = MakeHelper(s3, 9020u, new Vector3(10f, -450f, 360f), castActionId: 50156u, castRemainingMs: 1_000L);
            var sink = Step(script, tracker, 11_500L, playerPos,
                [MakePlayerEntity(PlayerId, playerPos), boss, a1, a2, a3Cast],
                events: [new CombatEvent(CombatEventKind.CastStarted, s3, 50156u, 11_500L, 2, 4UL)]);
            Assert.Equal(2, sink.Hazards.Length);
            Assert.Contains(sink.Hazards.ToArray(), h => MathF.Abs(h.Origin.X - 10f) < 0.2f);
        }
        finally
        {
            TryDelete(tempDir);
        }
    }
}
