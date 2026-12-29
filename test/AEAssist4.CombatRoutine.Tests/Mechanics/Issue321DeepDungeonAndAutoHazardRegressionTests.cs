using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #321 回归测试（部分副本遗漏机制）：
/// 1) <see cref="AutoHazardSensor"/> 放行常规半径 <c>OmenId=181</c>（<c>er_general_1f</c>）圆形 AoE，同时继续抑制 ≥30y 超大圆与 27/487；
/// 2) 无界场地开启远距施法者裁剪，避免百米外 FATE 小怪污染 <c>hazards</c> 与自动凝视弧；
/// 3) <see cref="MemApiCombatFrameSnapshotSource.ResolveBossBattle"/> 对深层迷宫（<c>ContentType=21</c>）与 <c>contentId=0</c> 野外绑定事件要求已交战首领证据；
/// 4) <see cref="EncounterHost"/> 在深层迷宫已加载首领脚本时仍同步发射非首领层小怪规则（含月环归属注册）与实时已显露陷阱 <c>EventObj</c>；
/// 5) <see cref="EncounterPerceptionPipeline"/> 在深层迷宫小怪层校验门控后的无界场地，消除对远端首领房的 <c>trust.arena_mismatch</c> 误报；
/// 6) <see cref="MechanicsUnplannedHitTracker"/> 响应 <see cref="CombatEventKind.CastCancelled"/> 并淘汰超时陈旧读条，同时保留临近结算短宽限窗。
/// </summary>
public sealed class Issue321DeepDungeonAndAutoHazardRegressionTests : IDisposable
{
    private const ulong PlayerId = 0x1000_0001UL;
    private const ulong MobAId = 0x4000_1001UL;
    private const ulong MobBId = 0x4000_1002UL;
    private const ulong MobCId = 0x4000_1003UL;
    private const ulong BossId = 0x4000_9001UL;

    private readonly string _tempRoot;
    private readonly string _scriptCacheDir;

    public Issue321DeepDungeonAndAutoHazardRegressionTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "ae4-issue321-" + Guid.NewGuid().ToString("N"));
        _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-issue321-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
        Directory.CreateDirectory(_scriptCacheDir);
    }

    public void Dispose()
    {
        TryDeleteDir(_tempRoot);
        TryDeleteDir(_scriptCacheDir);
    }

    private sealed class StepClock : MechanicsIComputeClock
    {
        public long ElapsedMs { get; set; } = 1_000L;
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }

    private sealed class StubGeometryData(params (uint Id, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map = entries.ToDictionary(e => e.Id, e => e.Info);
        public string? GetActionName(uint actionId) => null;
        public string? GetStatusName(uint statusId) => null;
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) => _map.TryGetValue(actionId, out info);
    }

    [Fact]
    public void AutoHazardSensor_EmitsStandardCircleWithOmen181_WhileSuppressingHugeRadius()
    {
        const uint aidBigBang7y = 40339u;
        const uint aidMediumCircle20y = 40340u;
        const uint aidHugeComet30y = 40341u;
        const uint aidProximity27 = 40342u;
        const uint aidTower487 = 40343u;

        var data = new StubGeometryData(
            (aidBigBang7y, new ActionGeometryInfo(CastType: 2, EffectRange: 7, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 181)),
            (aidMediumCircle20y, new ActionGeometryInfo(CastType: 2, EffectRange: 20, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 181)),
            (aidHugeComet30y, new ActionGeometryInfo(CastType: 2, EffectRange: 30, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 181)),
            (aidProximity27, new ActionGeometryInfo(CastType: 2, EffectRange: 10, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 27)),
            (aidTower487, new ActionGeometryInfo(CastType: 2, EffectRange: 4, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 487)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        var playerPos = new Vector3(-66.64f, 0f, -711.98f);
        var casterPos = new Vector3(-69.50f, 0f, -714.80f);

        // 1. T1192 实战 40339（7y, OmenId=181）与 20y 常规圆均正常发射。
        var frame7y = MakeFrame(1_000L, 1192u, playerPos, [MakeMob(MobAId, casterPos, aidBigBang7y, 2_500L)]);
        Assert.Equal(1, sensor.SenseHazards(in frame7y, hazards, meta, nowSec: 1.0f, cullFarCasters: true));
        Assert.Equal(HazardKind.Circle, hazards[0].Kind);
        Assert.Equal(7f, hazards[0].Param1);
        Assert.Equal(aidBigBang7y, meta[0].ActionId);

        sensor.ResetTransientEvents();
        var frame20y = MakeFrame(2_000L, 1192u, playerPos, [MakeMob(MobAId, casterPos, aidMediumCircle20y, 2_500L)]);
        Assert.Equal(1, sensor.SenseHazards(in frame20y, hazards, meta, nowSec: 2.0f, cullFarCasters: true));
        Assert.Equal(20f, hazards[0].Param1);

        // 2. 30y 超大 OmenId=181 以及 OmenId=27/487 仍保持抑制。
        foreach (var suppressedAid in new[] { aidHugeComet30y, aidProximity27, aidTower487 })
        {
            sensor.ResetTransientEvents();
            var frameSuppressed = MakeFrame(3_000L, 1192u, playerPos, [MakeMob(MobAId, casterPos, suppressedAid, 2_500L)]);
            Assert.Equal(0, sensor.SenseHazards(in frameSuppressed, hazards, meta, nowSec: 3.0f, cullFarCasters: true));
        }
    }

    [Fact]
    public void AutoHazardSensor_CullsDistantUnboundedOverworldCasts_AndPreservesNearbyCasts()
    {
        const uint aidFarRect = 39426u;
        const uint aidFarGaze = 39427u;
        const uint aidNearCircle = 39088u;

        var data = new StubGeometryData(
            (aidFarRect, new ActionGeometryInfo(CastType: 4, EffectRange: 10, XAxisModifier: 6, Range: 0, TargetArea: false, OmenId: 2)),
            (aidFarGaze, new ActionGeometryInfo(CastType: 2, EffectRange: 30, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0, IsAutoGaze: true)),
            (aidNearCircle, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 181)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        var playerPos = new Vector3(-66.64f, 0f, -711.98f);
        var farFateMobPos = new Vector3(-145.64f, 0f, -588.36f); // 距玩家约 146.7y
        var farGazeMobPos = new Vector3(-200.00f, 0f, -550.00f); // 距玩家约 209.8y
        var nearMobPos = new Vector3(-69.50f, 0f, -714.80f);     // 距玩家约 4.1y

        var frame = MakeFrame(
            5_000L,
            1192u,
            playerPos,
            [
                MakeMob(MobAId, farFateMobPos, aidFarRect, 2_000L),
                MakeMob(MobBId, farGazeMobPos, aidFarGaze, 2_000L),
                MakeMob(MobCId, nearMobPos, aidNearCircle, 2_000L)
            ]);

        // 无界模式裁剪 146.7y 远距矩形与 209.8y 远距凝视，仅保留近身 4.1y 圆形读条。
        var countUnbounded = sensor.SenseHazards(in frame, hazards, meta, nowSec: 5.0f, cullFarCasters: true);
        Assert.Equal(1, countUnbounded);
        Assert.Equal(aidNearCircle, meta[0].ActionId);
        Assert.Equal(0, sensor.AutoGazeArcs.Length);

        // 非无界模式（默认 cullFarCasters=false）保留全部几何与凝视输出。
        sensor.ResetTransientEvents();
        var countBounded = sensor.SenseHazards(in frame, hazards, meta, nowSec: 5.0f, cullFarCasters: false);
        Assert.Equal(2, countBounded);
        Assert.Equal(1, sensor.AutoGazeArcs.Length);
    }

    [Fact]
    public void ResolveBossBattle_DeepDungeonAndOverworldBoundByDuty_RequiresEngagedBoss()
    {
        // 1. 深层迷宫（T1099 X1–X9 小怪层）：无已交战首领时必须为 false，交战后保持至脱战/切区。
        var ddBossActive = false;
        Assert.False(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: false, dutyBattle: true, inCombat: true, betweenAreas: false,
            ref ddBossActive, engagedBoss: false, inDeepDungeon: true, contentId: 897u));
        Assert.True(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: false, dutyBattle: true, inCombat: true, betweenAreas: false,
            ref ddBossActive, engagedBoss: true, inDeepDungeon: true, contentId: 897u));
        Assert.True(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: false, dutyBattle: true, inCombat: true, betweenAreas: false,
            ref ddBossActive, engagedBoss: false, inDeepDungeon: true, contentId: 897u));
        Assert.False(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: false, dutyBattle: true, inCombat: false, betweenAreas: false,
            ref ddBossActive, engagedBoss: false, inDeepDungeon: true, contentId: 897u));

        // 2. 野外挖宝 / C0 BoundByDuty（T1192 contentId=0）：无首领实体时为 false，有首领时为 true。
        var overworldBossActive = false;
        Assert.False(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: null, dutyBattle: true, inCombat: true, betweenAreas: false,
            ref overworldBossActive, engagedBoss: false, inDeepDungeon: false, contentId: 0u));
        Assert.True(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: null, dutyBattle: true, inCombat: true, betweenAreas: false,
            ref overworldBossActive, engagedBoss: true, inDeepDungeon: false, contentId: 0u));

        // 3. 普通讨伐/大型任务（contentId > 0 且非迷宫/深宫）：维持原 dutyBattle 判定。
        var raidBossActive = false;
        Assert.True(MemApiCombatFrameSnapshotSource.ResolveBossBattle(
            isDungeon: false, dutyBattle: true, inCombat: true, betweenAreas: false,
            ref raidBossActive, engagedBoss: false, inDeepDungeon: false, contentId: 1072u));
        Assert.False(raidBossActive);
    }

    [Fact]
    public void EncounterHost_DeepDungeonWithLoadedBossScript_StillEmitsFloorTrashAndRevealedTrapMechanics()
    {
        var packDir = CreateDeepDungeonTestPack(includeTrashAndTraps: true);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = packDir;

        var clock = new StepClock();
        using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        var prewarmed = host.PrewarmTerritoryForReplay(1099u, TimeSpan.FromSeconds(15));
        var dbg = host.GetDebugInfo();
        Assert.True(prewarmed, $"Prewarm failed: state={dbg.ScriptState}, duties={host.LoadedDutyCount}, err={dbg.ScriptErrorSummary}");
        Assert.True(host.IsCustomScriptActive);
        Assert.Equal(3, host.DeepDungeonMechanics.MobRuleCount);
        Assert.Equal(2, host.DeepDungeonMechanics.RevealedTrapOidCount);

        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10.0f);

        var frame = MakeFrame(
            10_000L,
            1099u,
            new Vector3(353.87f, 0f, -181.38f),
            [
                MakeMob(MobAId, new Vector3(350f, 0f, -180f), castActionId: 32389u, castRemainingMs: 2_500L),
                MakeMob(MobBId, new Vector3(356f, 0f, -180f), castActionId: 32715u, castRemainingMs: 2_200L),
                MakeMob(MobCId, new Vector3(353f, 0f, -176f), castActionId: 32444u, castRemainingMs: 2_000L),
                MakeEventObj(0x5000_0001UL, dataId: 2013284u, new Vector3(355f, 0f, -183f), eventState: 0),
                MakeEventObj(0x5000_0002UL, dataId: 2013284u, new Vector3(360f, 0f, -185f), eventState: 7)
            ],
            inDeepDungeon: true,
            inBossBattle: false);

        Assert.True(host.EvaluateFrame(in frame, nowSec: 10.0f, runtimeSessionId: 1L, sink));

        // 1. 32715（2.2s）与 32389（2.5s）均能触发打断提示且时间戳未经二次偏移；不注册为 ownedActionId（以免打断 CD 时屏蔽空间自动传感）。
        Assert.NotNull(sink.NextInterruptInSec);
        Assert.InRange(sink.NextInterruptInSec!.Value, 2.15f, 2.25f);
        Assert.DoesNotContain(32389u, sink.EngineOwnedActionIds.ToArray());
        Assert.DoesNotContain(32715u, sink.EngineOwnedActionIds.ToArray());

        // 单独验证 32389 TerrorTouch（2.5s）也能独立触发打断提示。
        var sinkTerrorOnly = new EncounterMechanicSink();
        sinkTerrorOnly.BeginFrame(nowSec: 10.5f);
        var terrorFrame = MakeFrame(
            10_500L,
            1099u,
            new Vector3(353.87f, 0f, -181.38f),
            [MakeMob(MobAId, new Vector3(350f, 0f, -180f), castActionId: 32389u, castRemainingMs: 2_500L)],
            inDeepDungeon: true,
            inBossBattle: false);
        Assert.True(host.EvaluateFrame(in terrorFrame, nowSec: 10.5f, runtimeSessionId: 1L, sinkTerrorOnly));
        Assert.NotNull(sinkTerrorOnly.NextInterruptInSec);
        Assert.InRange(sinkTerrorOnly.NextInterruptInSec!.Value, 2.45f, 2.55f);

        // 2. 32444 月环发射 Donut 危险并注册 ownedActionId 去重。
        var hazards = sink.Hazards.ToArray();
        var metas = sink.HazardMeta.ToArray();
        Assert.Contains(32444u, sink.EngineOwnedActionIds.ToArray());
        Assert.Contains(hazards, h => h.Kind == HazardKind.Donut && MathF.Abs(h.Param1 - 24f) < 0.01f && MathF.Abs(h.Param2 - 6f) < 0.01f);
        Assert.Contains(metas, m => m.ActionId == 32444u);

        // 3. 活跃已显露陷阱（EventState=0）发出 2y 圆；已消失陷阱（EventState=7）不发射。
        Assert.Contains(hazards, h => h.Kind == HazardKind.Circle
            && MathF.Abs(h.Origin.X - 355f) < 0.01f
            && MathF.Abs(h.Origin.Y - (-183f)) < 0.01f
            && MathF.Abs(h.Param1 - 2.0f) < 0.01f);
        Assert.DoesNotContain(hazards, h => h.Kind == HazardKind.Circle
            && MathF.Abs(h.Origin.X - 360f) < 0.01f
            && MathF.Abs(h.Origin.Y - (-185f)) < 0.01f);
    }

    [Fact]
    public void EncounterPerceptionPipeline_DeepDungeonTrashFloor_DoesNotEmitArenaMismatchAgainstBossRoom()
    {
        var packDir = CreateDeepDungeonTestPack(includeTrashAndTraps: false);
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.CustomDutiesDirectory = packDir;

        var clock = new StepClock();
        using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        var prewarmed = host.PrewarmTerritoryForReplay(1099u, TimeSpan.FromSeconds(15));
        var dbg = host.GetDebugInfo();
        Assert.True(prewarmed, $"Prewarm failed: state={dbg.ScriptState}, duties={host.LoadedDutyCount}, err={dbg.ScriptErrorSummary}");

        var collision = new MockMemApiCollision { IsAvailable = true };
        var trashPos = new Vector3(353.87f, 0f, -181.38f);
        var bossRoomCenter = new Vector2(-300f, -300f);
        collision.SetArenaFloor(ArenaBounds.CreateCircle(new Vector2(trashPos.X, trashPos.Z), 30f), floorY: 0f);

        var floorGrid = new DynamicFloorGrid();
        var floorSampler = new DynamicFloorSampler(collision, floorGrid, clock);
        var validator = new ArenaPhysicsValidator();
        var pipeline = new EncounterPerceptionPipeline(
            config,
            host,
            new AutoHazardSensor(new MockMemApiData()),
            dynamicFloorSampler: floorSampler,
            arenaPhysicsValidator: validator);

        // 1. 深宫小怪层（X1–X9）：玩家在 (353.87, -181.38) 远离 X0 首领房 (-300, -300)，持续战斗 > 2s 仍为 Unbounded 且 0 次 arena_mismatch。
        var trashMob = MakeMob(MobAId, new Vector3(350f, 0f, -180f), castActionId: 0u, castRemainingMs: 0L);
        PerceptionFrameSnapshot lastTrashSnap = default;
        for (var i = 0; i < 40; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 100L);
            var f = MakeFrame(clock.ElapsedMs, 1099u, trashPos, [trashMob], inDeepDungeon: true, inBossBattle: false);
            lastTrashSnap = pipeline.EnsurePerceivedForFrame(in f);
            Assert.True(lastTrashSnap.IsFrameExecutable);
            Assert.True(lastTrashSnap.Arena.IsUnbounded);
        }
        Assert.True(floorGrid.HasCompletedInitialScan);
        Assert.Equal(0, validator.MismatchCount);

        // 2. 即使小怪层出现带 IsBoss=true 的巡逻精英（仍在首领房外，LastAllows=false），同样不误报 arena_mismatch。
        var rarePatrolMob = MakeMob(MobBId, new Vector3(351f, 0f, -180f), castActionId: 0u, castRemainingMs: 0L, isBoss: true);
        for (var i = 0; i < 30; i++)
        {
            clock.ElapsedMs += 100L;
            var f = MakeFrame(clock.ElapsedMs, 1099u, trashPos, [rarePatrolMob], inDeepDungeon: true, inBossBattle: true);
            var snap = pipeline.EnsurePerceivedForFrame(in f);
            Assert.True(snap.Arena.IsUnbounded);
        }
        Assert.Equal(0, validator.MismatchCount);

        // 3. 进入 X0 首领房并开怪后，有界 Rect((-300,-300), 19.5, 19.5) 正常生效。
        collision.SetArenaFloor(ArenaBounds.CreateRect(bossRoomCenter, 19.5f, 19.5f), floorY: 0f);
        var bossPos = new Vector3(-300f, 0f, -300f);
        var playerInBossRoom = new Vector3(-300f, 0f, -292f);
        var bossEntity = MakeMob(BossId, bossPos, castActionId: 0u, castRemainingMs: 0L, isBoss: true);
        clock.ElapsedMs += 500L;
        var outOfCombatFrame = MakeFrame(clock.ElapsedMs, 1099u, playerInBossRoom, [bossEntity], inDeepDungeon: true, inBossBattle: false, inCombat: false);
        pipeline.EnsurePerceivedForFrame(in outOfCombatFrame);

        clock.ElapsedMs += 100L;
        var bossFightFrame = MakeFrame(clock.ElapsedMs, 1099u, playerInBossRoom, [bossEntity], inDeepDungeon: true, inBossBattle: true, inCombat: true);
        var bossSnap = pipeline.EnsurePerceivedForFrame(in bossFightFrame);
        Assert.False(bossSnap.Arena.IsUnbounded);
        Assert.Equal(ArenaBoundsKind.Rect, bossSnap.Arena.Kind);
    }

    [Fact]
    public void UnplannedHitTracker_CastCancelled_ClearsEarlyAndStaleCasts_WhileAllowingNearEndGrace()
    {
        const uint aidTerrorTouch = 32389u;
        var tracker = new MechanicsUnplannedHitTracker();
        var playerPos = new Vector3(353.87f, 0f, -181.38f);
        var mobPos = new Vector3(352f, 0f, -181f);
        ulong seq = 1UL;

        // A. 复现 Fight 3：32389 读条 3700ms 结束后取消，7.4s 后的无伤害结算不得继续附着陈旧读条缓存。
        var startFrameA = MakeEventFrame(
            10_395_532L,
            playerPos,
            [MakeMob(MobAId, mobPos, aidTerrorTouch, castRemainingMs: 3_700L, castTotalMs: 3_700L)],
            [new CombatEvent(CombatEventKind.CastStarted, MobAId, aidTerrorTouch, 10_395_532L, 0, seq++, TargetObjectId: PlayerId)]);
        tracker.ObserveFrame(in startFrameA, playerThoughtSafe: true);

        var cancelFrameA = MakeEventFrame(
            10_399_521L,
            playerPos,
            [MakeMob(MobAId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [new CombatEvent(CombatEventKind.CastCancelled, MobAId, aidTerrorTouch, 10_399_521L, 0, seq++)]);
        tracker.ObserveFrame(in cancelFrameA, playerThoughtSafe: true);

        const uint statusTerror = 66u;
        var recentBuf = new UnplannedHitRecord[16];
        int CountCastActionHits()
        {
            var n = tracker.CopyRecent(recentBuf);
            var matched = 0;
            for (var i = 0; i < n; i++)
                if (recentBuf[i].ActionId == aidTerrorTouch)
                    matched++;
            return matched;
        }

        var staleHitFrameA = MakeEventFrame(
            10_406_965L,
            playerPos,
            [MakeMob(MobAId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [
                new CombatEvent(CombatEventKind.ActionEffect, MobAId, aidTerrorTouch, 10_406_965L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true },
                new CombatEvent(CombatEventKind.StatusApplied, MobAId, statusTerror, 10_406_965L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 1u)
            ]);
        tracker.ObserveFrame(in staleHitFrameA, playerThoughtSafe: true);
        Assert.Equal(0, CountCastActionHits());

        // B. 中途被打断（1200ms < 3700 - 250ms）：立即清槽，即便 50ms 后到达也不会命中读条缓存。
        var startFrameB = MakeEventFrame(
            20_000L,
            playerPos,
            [MakeMob(MobBId, mobPos, aidTerrorTouch, castRemainingMs: 3_700L, castTotalMs: 3_700L)],
            [new CombatEvent(CombatEventKind.CastStarted, MobBId, aidTerrorTouch, 20_000L, 0, seq++, TargetObjectId: PlayerId)]);
        tracker.ObserveFrame(in startFrameB, playerThoughtSafe: true);

        var earlyCancelFrameB = MakeEventFrame(
            21_200L,
            playerPos,
            [MakeMob(MobBId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [new CombatEvent(CombatEventKind.CastCancelled, MobBId, aidTerrorTouch, 21_200L, 0, seq++)]);
        tracker.ObserveFrame(in earlyCancelFrameB, playerThoughtSafe: true);

        var afterEarlyCancelB = MakeEventFrame(
            21_250L,
            playerPos,
            [MakeMob(MobBId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [
                new CombatEvent(CombatEventKind.ActionEffect, MobBId, aidTerrorTouch, 21_250L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true },
                new CombatEvent(CombatEventKind.StatusApplied, MobBId, statusTerror, 21_250L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 1u)
            ]);
        tracker.ObserveFrame(in afterEarlyCancelB, playerThoughtSafe: true);
        Assert.Equal(0, CountCastActionHits());

        // C. 复现 Fight 5：读条末尾取消后 100ms（<= 350ms 宽限窗）内到达的结算仍保留读条归属。
        var startFrameC = MakeEventFrame(
            30_000L,
            playerPos,
            [MakeMob(MobCId, mobPos, aidTerrorTouch, castRemainingMs: 3_700L, castTotalMs: 3_700L)],
            [new CombatEvent(CombatEventKind.CastStarted, MobCId, aidTerrorTouch, 30_000L, 0, seq++, TargetObjectId: PlayerId)]);
        tracker.ObserveFrame(in startFrameC, playerThoughtSafe: true);

        var nearEndCancelC = MakeEventFrame(
            33_940L,
            playerPos,
            [MakeMob(MobCId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [new CombatEvent(CombatEventKind.CastCancelled, MobCId, aidTerrorTouch, 33_940L, 0, seq++)]);
        tracker.ObserveFrame(in nearEndCancelC, playerThoughtSafe: true);

        var nearEndHitC = MakeEventFrame(
            34_040L,
            playerPos,
            [MakeMob(MobCId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [
                new CombatEvent(CombatEventKind.ActionEffect, MobCId, aidTerrorTouch, 34_040L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true },
                new CombatEvent(CombatEventKind.StatusApplied, MobCId, statusTerror, 34_040L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 1u)
            ]);
        tracker.ObserveFrame(in nearEndHitC, playerThoughtSafe: true);
        Assert.Equal(1, CountCastActionHits());

        // D. 未收到 CastCancelled 时，超过 CastTotalMs + 3s 的陈旧读条同样自动失效。
        var startFrameD = MakeEventFrame(
            50_000L,
            playerPos,
            [MakeMob(MobAId, mobPos, aidTerrorTouch, castRemainingMs: 3_700L, castTotalMs: 3_700L)],
            [new CombatEvent(CombatEventKind.CastStarted, MobAId, aidTerrorTouch, 50_000L, 0, seq++, TargetObjectId: PlayerId)]);
        tracker.ObserveFrame(in startFrameD, playerThoughtSafe: true);

        var expiredHitD = MakeEventFrame(
            58_000L,
            playerPos,
            [MakeMob(MobAId, mobPos, castActionId: 0u, castRemainingMs: 0L)],
            [
                new CombatEvent(CombatEventKind.ActionEffect, MobAId, aidTerrorTouch, 58_000L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 0u) { TargetsLocalPlayer = true },
                new CombatEvent(CombatEventKind.StatusApplied, MobAId, statusTerror, 58_000L, 0, seq++, TargetObjectId: PlayerId, AuxiliaryValue: 1u)
            ]);
        tracker.ObserveFrame(in expiredHitD, playerThoughtSafe: true);
        Assert.Equal(1, CountCastActionHits());
    }

    private string CreateDeepDungeonTestPack(bool includeTrashAndTraps)
    {
        var packDir = Path.Combine(_tempRoot, "pack-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(packDir, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(packDir, "duties", "eurekaorthos", "scripts"));

        File.WriteAllText(Path.Combine(packDir, "global", "duties", "manifest.json"), """
            {
              "schemaVersion": 1,
              "dutiesFile": "global/duties/metadata.json",
              "entries": [
                {
                  "dutyKey": "eurekaorthos",
                  "territoryId": 1099,
                  "hasCustomScript": true,
                  "scriptDirectory": "duties/eurekaorthos/scripts"
                }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(packDir, "global", "duties", "metadata.json"), """
            {
              "schemaVersion": 1,
              "duties": [
                {
                  "dutyKey": "eurekaorthos",
                  "territoryId": 1099,
                  "contentFinderConditionId": 897,
                  "name": "Eureka Orthos",
                  "contentType": "DeepDungeon"
                }
              ]
            }
            """);
        File.WriteAllText(Path.Combine(packDir, "duties", "eurekaorthos", "scripts", "EurekaorthosEncounterScript.cs"), """
            using System.Numerics;
            using AEAssist4.Mechanics;

            namespace AEAssist4.DutyScripts.TestEo321;

            public sealed class EurekaorthosEncounterScript : EcsEncounterModule
            {
                public EurekaorthosEncounterScript()
                    : base(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f))
                {
                }

                public override string DutyKey => "eurekaorthos";
                public override uint TerritoryId => 1099u;

                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-300f, -300f), 19.5f, 19.5f));
                }
            }
            """);

        if (includeTrashAndTraps)
        {
            Directory.CreateDirectory(Path.Combine(packDir, "global", "deepdungeon"));
            File.WriteAllText(Path.Combine(packDir, "global", "deepdungeon", "trash-casts.json"), """
                {
                  "schemaVersion": 1,
                  "casts": [
                    { "actionId": 32389, "name": "TerrorTouch", "source": "EOFloorModule.cs", "requiresInterrupt": true },
                    { "actionId": 32715, "name": "Berserk", "source": "EOFloorModule.cs", "requiresInterrupt": true },
                    { "actionId": 32444, "name": "TheDragonsVoice", "source": "EOFloorModule.cs", "isDonut": true, "innerRadiusYalms": 6, "outerRadiusYalms": 24 }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(packDir, "global", "deepdungeon", "traps.json"), """
                {
                  "schemaVersion": 1,
                  "revealedTrapOids": [2007182, 2013284]
                }
                """);
        }

        return packDir;
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        uint territoryId,
        Vector3 playerPos,
        EntitySnapshot[] entities,
        bool inDeepDungeon = false,
        bool inBossBattle = false,
        bool inCombat = true) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                DutyState = DutyState.InProgress,
                InCombat = inCombat,
                InBossBattle = inBossBattle,
                InDeepDungeon = inDeepDungeon,
                IsDutyStarted = true,
                IsBetweenAreas = false,
                IsPvp = false
            },
            Player = new PlayerSnapshot(
                PlayerId,
                JobId.Machinist,
                90,
                playerPos,
                0f,
                50_000u,
                50_000u,
                10_000u,
                10_000u,
                IsMoving: false,
                IsCasting: false,
                IsDead: false,
                InCombat: inCombat)
            {
                Role = JobRole.RangedDps,
                HitboxRadiusYalms = 0.5f
            },
            Party = new[] { new PartyMemberSnapshot(0, PlayerId, JobId.Machinist, 90, 50_000u, 50_000u, 10_000u, 10_000u, IsDead: false) { Role = JobRole.RangedDps, PositionYalms = playerPos } },
            CurrentTarget = new CurrentTargetSnapshot(entities.Length > 0 ? entities[0].ObjectId : null),
            Entities = entities,
            Statuses = Array.Empty<StatusSnapshot>(),
            ActionStates = Array.Empty<ActionStateSnapshot>(),
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

    private static CombatFrame MakeEventFrame(
        long sampledAtMs,
        Vector3 playerPos,
        EntitySnapshot[] entities,
        CombatEvent[] events) =>
        MakeFrame(sampledAtMs, 1099u, playerPos, entities, inDeepDungeon: true, inBossBattle: false) with
        {
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
        };

    private static EntitySnapshot MakeMob(
        ulong objectId,
        Vector3 pos,
        uint castActionId,
        long castRemainingMs,
        bool isBoss = false,
        long? castTotalMs = null) =>
        new()
        {
            ObjectId = objectId,
            DataId = 15500u,
            Category = CombatEntityCategory.Hostile,
            ObjectKind = EntityObjectKind.BattleNpc,
            PositionYalms = pos,
            FacingRadians = 0f,
            HitboxRadiusYalms = 1.5f,
            CurrentHp = 100_000u,
            MaxHp = 100_000u,
            IsDead = false,
            IsHostile = true,
            IsTargetable = true,
            IsBoss = isBoss,
            InCombat = true,
            IsCasting = castActionId != 0u,
            CastActionId = castActionId == 0u ? null : castActionId,
            CastRemainingMs = castActionId == 0u ? null : castRemainingMs,
            CastTotalMs = castActionId == 0u ? null : (castTotalMs ?? castRemainingMs)
        };

    private static EntitySnapshot MakeEventObj(ulong objectId, uint dataId, Vector3 pos, byte eventState) =>
        new()
        {
            ObjectId = objectId,
            DataId = dataId,
            Category = CombatEntityCategory.Friendly,
            ObjectKind = EntityObjectKind.EventObj,
            PositionYalms = pos,
            FacingRadians = 0f,
            HitboxRadiusYalms = 0.5f,
            IsDead = false,
            IsHostile = false,
            IsTargetable = false,
            InCombat = false,
            EventState = eventState
        };

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
