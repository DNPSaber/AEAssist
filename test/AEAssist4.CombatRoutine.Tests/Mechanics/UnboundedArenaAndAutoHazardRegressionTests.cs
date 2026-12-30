using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.DutyState;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 无界场地防坠崖、自动危险传感覆盖与动态地面采样回归测试：
/// 1) <see cref="AutoHazardSensor"/> 允许长射程方向性/月环读条并兜底缺 <c>DonutInnerRatio</c> 且 <c>XAxisModifier=0</c> 的月环内径，同时维持满圆上限；
/// 2) <see cref="AutoHazardSensor"/> 过滤非规避圆形 Omen（27/181/487）、7.x 分摊头标（318/527/719）及指向分摊宿主的点名圆；
/// 3) <see cref="EncounterPerceptionPipeline"/> 收紧无界全屏自动圆阈值（24y/8y），并在本地玩家阵亡早退前向 <see cref="RuntimeDeathwallLearner"/> 上报死亡边沿；
/// 4) <see cref="DynamicFloorSampler"/> 响应同中心有界场地变形与地形相关 <c>DirectorUpdate</c>（过滤高频非地形心跳），并在无界模式探明外侧对角悬崖格；
/// 5) <see cref="EncounterHost"/> 在 manifest 声明脚本但脚本文件缺失时进入 <see cref="EncounterScriptState.Failed"/> 并保留未知副本 <see cref="EncounterScriptState.None"/>。
/// </summary>
public sealed class UnboundedArenaAndAutoHazardRegressionTests : IDisposable
{
    private const ulong PlayerId = 268637223UL;
    private const ulong AllyId = 268637224UL;
    private const ulong OtherAllyId = 268637225UL;
    private const ulong BossId = 1073748261UL;

    private readonly string _tempRoot;
    private readonly string _scriptCacheDir;

    public UnboundedArenaAndAutoHazardRegressionTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "ae4-mech-unbounded-auto-" + Guid.NewGuid().ToString("N"));
        _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-mech-unbounded-auto-cache-" + Guid.NewGuid().ToString("N"));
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
    public void AutoHazardSensor_AllowsLongRangeDirectionalAndDonutCasts_AndUsesSafeDonutInnerFallback()
    {
        const uint aidLine60Bi = 51001u;
        const uint aidLine100 = 51002u;
        const uint aidLineTooWide = 51003u;
        const uint aidCone60 = 51004u;
        const uint aidDonutZeroInner = 51005u;
        const uint aidDonutExplicitInner = 51006u;
        const uint aidDonutOmenRatio = 51007u;
        const uint aidCircle60Unmarked = 51008u;
        const uint aidCircle60Marked = 51009u;

        var data = new StubGeometryData(
            (aidLine60Bi, new ActionGeometryInfo(CastType: 12, EffectRange: 60, XAxisModifier: 10, Range: 0, TargetArea: false, OmenId: 2, IsBidirectionalRect: true, HasOmenPath: true)),
            (aidLine100, new ActionGeometryInfo(CastType: 12, EffectRange: 100, XAxisModifier: 4, Range: 0, TargetArea: false, OmenId: 2)),
            (aidLineTooWide, new ActionGeometryInfo(CastType: 12, EffectRange: 60, XAxisModifier: 90, Range: 0, TargetArea: false, OmenId: 2)),
            (aidCone60, new ActionGeometryInfo(CastType: 13, EffectRange: 60, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 206)),
            (aidDonutZeroInner, new ActionGeometryInfo(CastType: 10, EffectRange: 60, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 247)),
            (aidDonutExplicitInner, new ActionGeometryInfo(CastType: 10, EffectRange: 20, XAxisModifier: 8, Range: 0, TargetArea: false, OmenId: 247)),
            (aidDonutOmenRatio, new ActionGeometryInfo(CastType: 10, EffectRange: 30, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 247, DonutInnerRatio: 20f / 30f, HasOmenPath: true)),
            (aidCircle60Unmarked, new ActionGeometryInfo(CastType: 2, EffectRange: 60, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)),
            (aidCircle60Marked, new ActionGeometryInfo(CastType: 2, EffectRange: 60, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 1)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        var playerPos = new Vector3(100f, 0f, 110f);

        // 1. CastType=12 带 Omen 60y/100y 窄直线均正常发射；宽度超限仍拦截。
        var line60Frame = MakeBossCastFrame(1_000L, playerPos, aidLine60Bi);
        Assert.Equal(1, sensor.SenseHazards(in line60Frame, hazards, meta, nowSec: 1.0f));
        Assert.Equal(HazardKind.Rect, hazards[0].Kind);
        Assert.Equal(60f, hazards[0].Param1);
        Assert.Equal(5f, hazards[0].Param2);
        Assert.Equal(60f, hazards[0].Param3);

        sensor.ResetTransientEvents();
        var line100Frame = MakeBossCastFrame(2_000L, playerPos, aidLine100);
        Assert.Equal(1, sensor.SenseHazards(in line100Frame, hazards, meta, nowSec: 2.0f));
        Assert.Equal(HazardKind.Rect, hazards[0].Kind);
        Assert.Equal(100f, hazards[0].Param1);
        Assert.Equal(2f, hazards[0].Param2);
        Assert.Equal(0f, hazards[0].Param3);

        sensor.ResetTransientEvents();
        var wideFrame = MakeBossCastFrame(3_000L, playerPos, aidLineTooWide);
        Assert.Equal(0, sensor.SenseHazards(in wideFrame, hazards, meta, nowSec: 3.0f));

        // 2. CastType=13 60y 扇形正常发射。
        sensor.ResetTransientEvents();
        var cone60Frame = MakeBossCastFrame(4_000L, playerPos, aidCone60);
        Assert.Equal(1, sensor.SenseHazards(in cone60Frame, hazards, meta, nowSec: 4.0f));
        Assert.Equal(HazardKind.Cone, hazards[0].Kind);
        Assert.Equal(60f, hazards[0].Param1);

        // 3. CastType=10 月环：缺 DonutInnerRatio 且 XAxisModifier==0 采用保守 5y 内径兜底；显式 XAxisModifier 与 Omen DonutInnerRatio 优先保留。
        sensor.ResetTransientEvents();
        var donutZeroFrame = MakeBossCastFrame(5_000L, playerPos, aidDonutZeroInner);
        Assert.Equal(1, sensor.SenseHazards(in donutZeroFrame, hazards, meta, nowSec: 5.0f));
        Assert.Equal(HazardKind.Donut, hazards[0].Kind);
        Assert.Equal(60f, hazards[0].Param1);
        Assert.Equal(5.0f, hazards[0].Param2);

        sensor.ResetTransientEvents();
        var donutExplicitFrame = MakeBossCastFrame(6_000L, playerPos, aidDonutExplicitInner);
        Assert.Equal(1, sensor.SenseHazards(in donutExplicitFrame, hazards, meta, nowSec: 6.0f));
        Assert.Equal(HazardKind.Donut, hazards[0].Kind);
        Assert.Equal(20f, hazards[0].Param1);
        Assert.Equal(8.0f, hazards[0].Param2);

        sensor.ResetTransientEvents();
        var donutOmenRatioFrame = MakeBossCastFrame(6_500L, playerPos, aidDonutOmenRatio);
        Assert.Equal(1, sensor.SenseHazards(in donutOmenRatioFrame, hazards, meta, nowSec: 6.5f));
        Assert.Equal(HazardKind.Donut, hazards[0].Kind);
        Assert.Equal(30f, hazards[0].Param1);
        Assert.Equal(20.0f, hazards[0].Param2, precision: 3);

        // 4. CastType=2 60y 全圆（无论是否有 Omen）仍受满圆上限拦截。
        sensor.ResetTransientEvents();
        var circleUnmarked = MakeBossCastFrame(7_000L, playerPos, aidCircle60Unmarked);
        Assert.Equal(0, sensor.SenseHazards(in circleUnmarked, hazards, meta, nowSec: 7.0f));

        sensor.ResetTransientEvents();
        var circleMarked = MakeBossCastFrame(8_000L, playerPos, aidCircle60Marked);
        Assert.Equal(0, sensor.SenseHazards(in circleMarked, hazards, meta, nowSec: 8.0f));
    }

    [Fact]
    public void AutoHazardSensor_SuppressesNonAvoidableOmens_Universal7xStackHeadmarkers_AndStackCarrierCasts()
    {
        const uint aidProximityOmen27 = 52001u;
        const uint aidLosCometOmen181 = 52002u;
        const uint aidTowerOmen487 = 52003u;
        const uint aidShareTowerOmen558 = 52007u;
        const uint aidTowerOmen638 = 52008u;
        const uint aidNormalCircle = 52004u;
        const uint aidStandardCircleOmen181 = 52006u;
        const uint aidTargetStackCast = 52005u;

        var data = new StubGeometryData(
            (aidProximityOmen27, new ActionGeometryInfo(CastType: 2, EffectRange: 30, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 27)),
            (aidLosCometOmen181, new ActionGeometryInfo(CastType: 2, EffectRange: 30, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 181)),
            (aidTowerOmen487, new ActionGeometryInfo(CastType: 2, EffectRange: 4, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 487)),
            (aidShareTowerOmen558, new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 558)),
            (aidTowerOmen638, new ActionGeometryInfo(CastType: 2, EffectRange: 3, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 638)),
            (aidNormalCircle, new ActionGeometryInfo(CastType: 2, EffectRange: 12, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 1)),
            (aidStandardCircleOmen181, new ActionGeometryInfo(CastType: 2, EffectRange: 7, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 181)),
            (aidTargetStackCast, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 0)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[16];
        var meta = new HazardMetadata[16];
        var playerPos = new Vector3(100f, 0f, 108f);
        var allyPos = new Vector3(104f, 0f, 108f);
        var otherAllyPos = new Vector3(92f, 0f, 108f);

        // 1. OmenId 27 / 487 / 558（多人分摊踩塔）/ 638 及超大半径（>= 30y）OmenId=181 抑制；常规 OmenId=1 与常规半径 OmenId=181（er_general_1f）正常发射。
        foreach (var suppressedAction in new[] { aidProximityOmen27, aidLosCometOmen181, aidTowerOmen487, aidShareTowerOmen558, aidTowerOmen638 })
        {
            sensor.ResetTransientEvents();
            var f = MakeBossCastFrame(10_000L, playerPos, suppressedAction);
            Assert.Equal(0, sensor.SenseHazards(in f, hazards, meta, nowSec: 10.0f));
        }

        sensor.ResetTransientEvents();
        var normalFrame = MakeBossCastFrame(11_000L, playerPos, aidNormalCircle);
        Assert.Equal(1, sensor.SenseHazards(in normalFrame, hazards, meta, nowSec: 11.0f));
        Assert.Equal(aidNormalCircle, meta[0].ActionId);

        sensor.ResetTransientEvents();
        var omen181SmallFrame = MakeBossCastFrame(11_500L, playerPos, aidStandardCircleOmen181);
        Assert.Equal(1, sensor.SenseHazards(in omen181SmallFrame, hazards, meta, nowSec: 11.5f));
        Assert.Equal(aidStandardCircleOmen181, meta[0].ActionId);
        Assert.Equal(7f, hazards[0].Param1);

        // 2. 7.x 通用分摊头标 318 / 527 / 719 不发射躲避圆，且记录 AllyId 为活跃分摊宿主。
        sensor.ResetTransientEvents();
        var party = new[]
        {
            MakePartyMember(0, PlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(1, AllyId, allyPos, JobId.Warrior, JobRole.Tank),
            MakePartyMember(2, OtherAllyId, otherAllyPos, JobId.WhiteMage, JobRole.Healer)
        };
        var hmFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(12_000L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Party = party,
            Entities = new[] { MakeAllyEntity(AllyId, allyPos), MakeAllyEntity(OtherAllyId, otherAllyPos) },
            Events = new CombatEventBatch(11_984L, 12_000L, new EventLoss(EventLossKind.Complete, null),
                new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, 318u, 12_000L, 1, 1, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, 527u, 12_000L, 1, 2, TargetObjectId: AllyId),
                    new CombatEvent(CombatEventKind.Headmarker, AllyId, 719u, 12_000L, 1, 3, TargetObjectId: AllyId)
                })
        };
        Assert.Equal(0, sensor.SenseHazards(in hmFrame, hazards, meta, nowSec: 12.0f));

        // 3. Boss 对携带 HM 318 的 AllyId 读条点名圆（CastType=2, Range=30, EffectRange=6）时抑制，避免跑离分摊队友。
        var stackCastOnCarrier = new CombatFrame
        {
            Header = new CombatFrameHeader(13_000L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Party = party,
            Entities = new[]
            {
                MakeBoss(new Vector3(100f, 0f, 100f), aidTargetStackCast, castTargetId: AllyId),
                MakeAllyEntity(AllyId, allyPos),
                MakeAllyEntity(OtherAllyId, otherAllyPos)
            },
            Events = new CombatEventBatch(12_984L, 13_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.Equal(0, sensor.SenseHazards(in stackCastOnCarrier, hazards, meta, nowSec: 13.0f));

        // 4. 同一技能瞄准未持分摊头标的 OtherAllyId 时，仍正常发射 AllyOwnedDynamic 躲避圆。
        var castOnUnmarkedAlly = new CombatFrame
        {
            Header = new CombatFrameHeader(14_000L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Party = party,
            Entities = new[]
            {
                MakeBoss(new Vector3(100f, 0f, 100f), aidTargetStackCast, castTargetId: OtherAllyId),
                MakeAllyEntity(AllyId, allyPos),
                MakeAllyEntity(OtherAllyId, otherAllyPos)
            },
            Events = new CombatEventBatch(13_984L, 14_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.Equal(1, sensor.SenseHazards(in castOnUnmarkedAlly, hazards, meta, nowSec: 14.0f));
        Assert.Equal(HazardKind.Circle, hazards[0].Kind);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, hazards[0].Certainty);
        Assert.Equal(OtherAllyId, hazards[0].OwnerEntityId);
        Assert.Equal(new Vector2(otherAllyPos.X, otherAllyPos.Z), hazards[0].Origin);
    }

    [Fact]
    public void EncounterPerceptionPipeline_UnboundedRaidwideFilterBlocks30yCircle_AndFeedsLocalPlayerDeathToDeathwallLearner()
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        var circle30 = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 30f, 1f, 5f, id: 1u);
        var circle12 = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 12f, 1f, 5f, id: 2u);
        var autoMeta = new HazardMetadata(46053u, 0u, HazardSourceKind.AutoCast);
        var scriptMeta = new HazardMetadata(46053u, 0u, HazardSourceKind.Script);

        // 1. 30y 无界自动圆在中心与 (112.3,113.0)（distToEdge=12.1y > 8y）均被过滤；真正在边缘 5y 内时保留。
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(112.3f, 113.0f)));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(125f, 100f)));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle12, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in scriptMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f), hasPlayerPos: true, new Vector2(100f, 100f)));

        // 2. 端到端验证本地玩家在首领战中踩边死亡时，早退前仍向 RuntimeDeathwallLearner 上报死亡边沿。
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.CustomDutiesDirectory = _tempRoot;

        var clock = new StepClock();
        using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        var sensor = new AutoHazardSensor(new MockMemApiData());
        var learner = new RuntimeDeathwallLearner();
        var pipeline = new EncounterPerceptionPipeline(
            config,
            host,
            sensor,
            deathwallLearner: learner);

        var boss = MakeBoss(new Vector3(100f, 0f, 100f), castActionId: 0u);
        for (var i = 0; i < 10; i++)
        {
            var angle = i * 0.6f;
            var pos = new Vector3(100f + MathF.Cos(angle) * 10f, 0f, 100f + MathF.Sin(angle) * 10f);
            var aliveFrame = MakeCombatPipelineFrame(1_000L + (i * 100L), territoryId: 99881u, pos, isDead: false, boss);
            var aliveSnap = pipeline.EnsurePerceivedForFrame(in aliveFrame);
            Assert.True(aliveSnap.IsFrameExecutable);
        }

        Assert.False(learner.HasLearnedBounds);

        // 本地玩家在坠崖死亡瞬间（dead=true, betweenAreas=true, occupied=true）于外缘 (120, 100) 阵亡，早退帧仍须完成学习。
        var deadFrame = MakeCombatPipelineFrame(
            2_500L,
            territoryId: 99881u,
            new Vector3(120f, 0f, 100f),
            isDead: true,
            boss,
            isBetweenAreas: true,
            isOccupied: true);
        var deadSnap = pipeline.EnsurePerceivedForFrame(in deadFrame);

        Assert.False(deadSnap.IsFrameExecutable);
        Assert.True(learner.HasLearnedBounds);
        Assert.Equal(1, learner.WallHitCount);
        Assert.False(deadSnap.LearnedDeathwall.IsUnbounded);
        Assert.InRange(deadSnap.LearnedDeathwall.Param1, 18.5f, 19.6f);

        // 3. 坠崖死亡瞬间若同时伴随 PositionYalms == null + betweenAreas=true + occupied=true，仍须回退 LastAlivePosXZ 完成学习。
        var learnerNullPos = new RuntimeDeathwallLearner();
        using var hostNullPos = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
        var pipelineNullPos = new EncounterPerceptionPipeline(
            config,
            hostNullPos,
            new AutoHazardSensor(new MockMemApiData()),
            deathwallLearner: learnerNullPos);
        for (var i = 0; i < 9; i++)
        {
            var angle = i * 0.6f;
            var pos = new Vector3(100f + MathF.Cos(angle) * 10f, 0f, 100f + MathF.Sin(angle) * 10f);
            var alive = MakeCombatPipelineFrame(10_000L + (i * 100L), territoryId: 99882u, pos, isDead: false, boss);
            pipelineNullPos.EnsurePerceivedForFrame(in alive);
        }
        var lastAliveOnLip = MakeCombatPipelineFrame(10_950L, territoryId: 99882u, new Vector3(120f, 0f, 100f), isDead: false, boss);
        pipelineNullPos.EnsurePerceivedForFrame(in lastAliveOnLip);

        var deadNullPosFrame = MakeCombatPipelineFrame(
            11_000L,
            territoryId: 99882u,
            playerPos: null,
            isDead: true,
            boss,
            isBetweenAreas: true,
            isOccupied: true);
        var deadNullPosSnap = pipelineNullPos.EnsurePerceivedForFrame(in deadNullPosFrame);
        Assert.False(deadNullPosSnap.IsFrameExecutable);
        Assert.True(learnerNullPos.HasLearnedBounds);
        Assert.Equal(1, learnerNullPos.WallHitCount);
        Assert.False(deadNullPosSnap.LearnedDeathwall.IsUnbounded);
        Assert.InRange(deadNullPosSnap.LearnedDeathwall.Param1, 18.5f, 19.6f);
    }

    [Fact]
    public void DynamicFloorSampler_RescansOnSameCenterArenaMutation_TerrainDirectorUpdate_AndProbesUnboundedCorners()
    {
        // A. 同中心有界场地变形（矩形 -> 同中心带洞组合场地；小圆 -> 同中心大圆）即时触发重扫。
        var collisionA = new MockMemApiCollision { IsAvailable = true };
        var outerRect = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f);
        collisionA.SetArenaFloor(outerRect, floorY: 0f);
        var gridA = new DynamicFloorGrid();
        var clockA = new StepClock();
        var samplerA = new DynamicFloorSampler(collisionA, gridA, clockA);
        var playerA = new Vector3(110f, 0f, 100f);

        for (var i = 0; i < 32; i++)
        {
            clockA.ElapsedMs = 1_000L + (i * 50L);
            var f = MakeSimpleFloorFrame(clockA.ElapsedMs, playerA);
            samplerA.UpdateFrame(in f, in outerRect, playerA, clockA.ElapsedMs / 1000f, "mut_test", "p1", false, false);
            if (gridA.HasCompletedInitialScan && samplerA.LastFrameStats.RaysIssued == 0)
                break;
        }
        Assert.Equal(DynamicFloorCellState.Walkable, gridA.GetCellState(new Vector2(100f, 100f)));

        collisionA.AddHoleRect(new Vector2(100f, 100f), halfW: 4f, halfH: 4f);
        var centerHole = ArenaBounds.CreateRect(new Vector2(100f, 100f), 4f, 4f);
        var compositeRect = ArenaBounds.CreateComposite(outerRect, new[] { centerHole });
        var sawMutationRays = false;
        for (var i = 0; i < 32; i++)
        {
            clockA.ElapsedMs += 50L;
            var f = MakeSimpleFloorFrame(clockA.ElapsedMs, playerA);
            samplerA.UpdateFrame(in f, in compositeRect, playerA, clockA.ElapsedMs / 1000f, "mut_test", "p1", false, false);
            if (samplerA.LastFrameStats.RaysIssued > 0)
                sawMutationRays = true;
            if (i > 4 && gridA.HasCompletedInitialScan && samplerA.LastFrameStats.RaysIssued == 0)
                break;
        }
        Assert.True(sawMutationRays);
        Assert.Equal(DynamicFloorCellState.Blocked, gridA.GetCellState(new Vector2(100f, 100f)));

        // 同中心半径扩容：Circle(10) -> Circle(20) 必须扫描新暴露外环 (116, 100)。
        var collisionExpand = new MockMemApiCollision { IsAvailable = true };
        var smallCircle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 10f);
        var largeCircle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        collisionExpand.SetArenaFloor(largeCircle, floorY: 0f);
        var gridExpand = new DynamicFloorGrid();
        var clockExpand = new StepClock();
        var samplerExpand = new DynamicFloorSampler(collisionExpand, gridExpand, clockExpand);
        var playerCenter = new Vector3(100f, 0f, 100f);

        for (var i = 0; i < 24; i++)
        {
            clockExpand.ElapsedMs = 1_000L + (i * 50L);
            var f = MakeSimpleFloorFrame(clockExpand.ElapsedMs, playerCenter);
            samplerExpand.UpdateFrame(in f, in smallCircle, playerCenter, clockExpand.ElapsedMs / 1000f, "expand_test", "p1", false, false);
            if (gridExpand.HasCompletedInitialScan && samplerExpand.LastFrameStats.RaysIssued == 0)
                break;
        }
        Assert.Equal(DynamicFloorCellState.Unknown, gridExpand.GetCellState(new Vector2(116f, 100f)));

        for (var i = 0; i < 32; i++)
        {
            clockExpand.ElapsedMs += 50L;
            var f = MakeSimpleFloorFrame(clockExpand.ElapsedMs, playerCenter);
            samplerExpand.UpdateFrame(in f, in largeCircle, playerCenter, clockExpand.ElapsedMs / 1000f, "expand_test", "p1", false, false);
            if (i > 4 && gridExpand.HasCompletedInitialScan && samplerExpand.LastFrameStats.RaysIssued == 0)
                break;
        }
        Assert.Equal(DynamicFloorCellState.Walkable, gridExpand.GetCellState(new Vector2(116f, 100f)));

        // B. 仅监听地形相关 DirectorUpdate（0x8000000D），过滤高频量谱心跳（0x8000000C）与音效指令（0x80000027）。
        var collisionB = new MockMemApiCollision { IsAvailable = true };
        collisionB.SetArenaFloor(outerRect, floorY: 0f);
        var gridB = new DynamicFloorGrid();
        var clockB = new StepClock();
        var samplerB = new DynamicFloorSampler(collisionB, gridB, clockB);

        for (var i = 0; i < 32; i++)
        {
            clockB.ElapsedMs = 1_000L + (i * 50L);
            var f = MakeSimpleFloorFrame(clockB.ElapsedMs, playerA);
            samplerB.UpdateFrame(in f, in outerRect, playerA, clockB.ElapsedMs / 1000f, "dir_test", "p1", false, false);
            if (gridB.HasCompletedInitialScan && samplerB.LastFrameStats.RaysIssued == 0)
                break;
        }

        collisionB.AddHoleRect(new Vector2(100f, 100f), halfW: 3f, halfH: 21f);
        clockB.ElapsedMs += 50L;
        var noiseEvents = new[]
        {
            new CombatEvent(CombatEventKind.DirectorUpdate, 0UL, 0x8000000Cu, clockB.ElapsedMs, 1, 1, AuxiliaryValue: 1u),
            new CombatEvent(CombatEventKind.DirectorUpdate, 0UL, 0x80000027u, clockB.ElapsedMs, 1, 2, AuxiliaryValue: 2u)
        };
        var noiseFrame = MakeSimpleFloorFrame(clockB.ElapsedMs, playerA, noiseEvents);
        samplerB.UpdateFrame(in noiseFrame, in outerRect, playerA, clockB.ElapsedMs / 1000f, "dir_test", "p1", false, false);
        Assert.Equal(0, samplerB.LastFrameStats.RaysIssued);
        Assert.Equal(DynamicFloorCellState.Walkable, gridB.GetCellState(new Vector2(100f, 100f)));

        var sawDirectorRescan = false;
        for (var i = 0; i < 40; i++)
        {
            clockB.ElapsedMs += 50L;
            var evs = i == 0
                ? new[] { new CombatEvent(CombatEventKind.DirectorUpdate, 0UL, 0x8000000Du, clockB.ElapsedMs, 1, 3, AuxiliaryValue: 0x20u) }
                : null;
            var f = MakeSimpleFloorFrame(clockB.ElapsedMs, playerA, evs);
            samplerB.UpdateFrame(in f, in outerRect, playerA, clockB.ElapsedMs / 1000f, "dir_test", "p1", false, false);
            if (samplerB.LastFrameStats.RaysIssued > 0)
                sawDirectorRescan = true;
            if (i > 8 && gridB.HasCompletedInitialScan && samplerB.LastFrameStats.RaysIssued == 0)
                break;
        }
        Assert.True(sawDirectorRescan);
        Assert.Equal(DynamicFloorCellState.Blocked, gridB.GetCellState(new Vector2(100f, 100f)));

        // C. 无界模式 8-邻域探测必须覆盖矩形平台四角外侧对角格，不得残留 Unknown。
        var collisionC = new MockMemApiCollision { IsAvailable = true };
        collisionC.SetArenaFloor(outerRect, floorY: 0f);
        var gridC = new DynamicFloorGrid();
        var clockC = new StepClock();
        var samplerC = new DynamicFloorSampler(collisionC, gridC, clockC);
        var unbounded = ArenaBounds.CreateUnbounded();

        for (var i = 0; i < 40; i++)
        {
            clockC.ElapsedMs = 1_000L + (i * 50L);
            var f = MakeSimpleFloorFrame(clockC.ElapsedMs, playerCenter);
            samplerC.UpdateFrame(in f, in unbounded, playerCenter, clockC.ElapsedMs / 1000f, null, null, false, false);
            if (gridC.HasCompletedInitialScan && samplerC.LastFrameStats.RaysIssued == 0)
                break;
        }

        Assert.True(gridC.HasCompletedInitialScan);
        Assert.Equal(DynamicFloorCellState.Walkable, gridC.GetCellState(new Vector2(119.375f, 119.375f)));
        Assert.Equal(DynamicFloorCellState.Blocked, gridC.GetCellState(new Vector2(120.625f, 120.625f)));
        Assert.Equal(DynamicFloorCellState.Blocked, gridC.GetCellState(new Vector2(79.375f, 120.625f)));
        Assert.Equal(DynamicFloorCellState.Blocked, gridC.GetCellState(new Vector2(120.625f, 79.375f)));
        Assert.Equal(DynamicFloorCellState.Blocked, gridC.GetCellState(new Vector2(79.375f, 79.375f)));
    }

    [Fact]
    public void EncounterHost_MarksFailedStateWhenManifestDeclaresCustomScriptButFilesAreMissing()
    {
        const uint missingScriptTerritoryId = 9952u;
        const uint unknownTerritoryId = 99998u;
        const string dutyKey = "missing_script_probe";

        Directory.CreateDirectory(Path.Combine(_tempRoot, "global", "duties"));
        File.WriteAllText(
            Path.Combine(_tempRoot, "global", "duties", "manifest.json"),
            JsonSerializer.Serialize(new DutyManifest
            {
                DutiesFile = "global/duties/metadata.json",
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = dutyKey,
                        TerritoryId = missingScriptTerritoryId,
                        HasCustomScript = true,
                        ScriptDirectory = $"scripts/{dutyKey}"
                    }
                ]
            }));
        File.WriteAllText(
            Path.Combine(_tempRoot, "global", "duties", "metadata.json"),
            JsonSerializer.Serialize(new DutiesMetadataDocument
            {
                Duties =
                [
                    new DutyMetadataEntry
                    {
                        DutyKey = dutyKey,
                        TerritoryId = missingScriptTerritoryId,
                        Name = "Missing Script Probe",
                        DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Circle, CenterX = 100f, CenterZ = 100f, HalfWidthOrRadius = 20f }
                    }
                ]
            }));

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = _tempRoot;

        using var host = new EncounterHost(config, computeClock: new StepClock(), scriptCacheDirectoryOverride: _scriptCacheDir);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1.0f);

        var missingFrame = MakeCombatPipelineFrame(
            1_000L,
            missingScriptTerritoryId,
            new Vector3(100f, 0f, 100f),
            isDead: false,
            MakeBoss(new Vector3(100f, 0f, 100f), castActionId: 0u));
        host.EvaluateFrame(in missingFrame, 1.0f, runtimeSessionId: 1L, sink);
        Assert.True(
            SpinWait.SpinUntil(() => host.GetDebugInfo().ScriptState != EncounterScriptState.Prewarming, millisecondsTimeout: 5_000),
            "Background encounter script resolution did not finish in time.");

        var failedInfo = host.GetDebugInfo();
        Assert.False(failedInfo.HasScript);
        Assert.Equal(EncounterScriptState.Failed, failedInfo.ScriptState);
        Assert.Contains(dutyKey, failedInfo.ScriptErrorSummary, StringComparison.Ordinal);

        // 切至未收录副本后恢复为 None 且清空错误摘要。
        sink.BeginFrame(2.0f);
        var unknownFrame = MakeCombatPipelineFrame(
            2_000L,
            unknownTerritoryId,
            new Vector3(100f, 0f, 100f),
            isDead: false,
            MakeBoss(new Vector3(100f, 0f, 100f), castActionId: 0u));
        Assert.False(host.EvaluateFrame(in unknownFrame, 2.0f, runtimeSessionId: 2L, sink));

        var unknownInfo = host.GetDebugInfo();
        Assert.False(unknownInfo.HasScript);
        Assert.Equal(EncounterScriptState.None, unknownInfo.ScriptState);
        Assert.Equal(string.Empty, unknownInfo.ScriptErrorSummary);
    }

    private static CombatFrame MakeBossCastFrame(long sampledAtMs, Vector3 playerPos, uint castActionId) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), castActionId) },
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

    private static CombatFrame MakeCombatPipelineFrame(
        long sampledAtMs,
        uint territoryId,
        Vector3? playerPos,
        bool isDead,
        EntitySnapshot boss,
        bool isBetweenAreas = false,
        bool isOccupied = false) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                DutyState = DutyState.InProgress,
                InCombat = true,
                InBossBattle = true,
                IsDutyStarted = true,
                IsBetweenAreas = isBetweenAreas,
                IsPvp = false
            },
            Player = MakePlayer(playerPos, inCombat: true, isDead: isDead),
            Party = new[] { MakePartyMember(0, PlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps, isDead) },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            Statuses = isOccupied
                ? new[] { new StatusSnapshot(PlayerId, 2408u, BossId, RemainingMs: 5_000L, Stacks: null) }
                : Array.Empty<StatusSnapshot>(),
            ActionStates = Array.Empty<ActionStateSnapshot>(),
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

    private static CombatFrame MakeSimpleFloorFrame(long nowMs, Vector3 playerPos, CombatEvent[]? events = null) =>
        new()
        {
            Header = new CombatFrameHeader(nowMs, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 1324u,
                InCombat = true,
                InBossBattle = true,
                CombatElapsedMs = nowMs
            },
            Events = new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null), events ?? Array.Empty<CombatEvent>())
        };

    private static PlayerSnapshot MakePlayer(Vector3? pos, bool inCombat, bool isDead) =>
        new(
            PlayerId,
            JobId.BlackMage,
            100,
            pos,
            0f,
            isDead ? 0u : 100_000u,
            100_000u,
            10_000u,
            10_000u,
            IsMoving: false,
            IsCasting: false,
            IsDead: isDead,
            InCombat: inCombat)
        {
            Role = JobRole.MagicDps,
            HitboxRadiusYalms = 0.5f,
            CurrentTargetObjectId = BossId
        };

    private static PartyMemberSnapshot MakePartyMember(
        byte slot,
        ulong objectId,
        Vector3? pos,
        JobId jobId,
        JobRole role,
        bool isDead = false) =>
        new(
            Slot: slot,
            ObjectId: objectId,
            JobId: jobId,
            Level: 100,
            CurrentHp: isDead ? 0u : 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: isDead)
        {
            Role = role,
            PositionYalms = pos,
            FacingRadians = 0f
        };

    private static EntitySnapshot MakeBoss(Vector3 pos, uint castActionId, ulong castTargetId = 0UL) =>
        new()
        {
            ObjectId = BossId,
            DataId = 19001u,
            Category = CombatEntityCategory.Hostile,
            ObjectKind = EntityObjectKind.BattleNpc,
            PositionYalms = pos,
            FacingRadians = 0f,
            HitboxRadiusYalms = 3.0f,
            CurrentHp = 1_000_000u,
            MaxHp = 1_000_000u,
            IsDead = false,
            IsHostile = true,
            IsTargetable = true,
            IsBoss = true,
            InCombat = true,
            IsCasting = castActionId != 0u,
            CastActionId = castActionId == 0u ? null : castActionId,
            CastRemainingMs = castActionId == 0u ? null : 3_000L,
            CastTargetObjectId = castTargetId == 0UL ? null : castTargetId
        };

    private static EntitySnapshot MakeAllyEntity(ulong objectId, Vector3 pos) =>
        new()
        {
            ObjectId = objectId,
            DataId = 0u,
            Category = CombatEntityCategory.PartyMember,
            ObjectKind = EntityObjectKind.Player,
            PositionYalms = pos,
            FacingRadians = 0f,
            HitboxRadiusYalms = 0.5f,
            CurrentHp = 100_000u,
            MaxHp = 100_000u,
            IsDead = false,
            IsHostile = false,
            IsTargetable = true,
            IsPlayerCharacter = true,
            InCombat = true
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
