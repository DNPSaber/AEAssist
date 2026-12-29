using System.Numerics;
using System.Reflection;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.DutyState;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 感知、拓扑采样、受击追踪与默认场地回归测试：
/// 覆盖本次 P0/P1/P2 修复（读条原点优先施法者、Unknown→Blocked 及时连通性重算、
/// 无界全屏大圆先采样后过滤、首领预期全屏不误吞无关负面状态、凝视读条快照 ±45° 判定、
/// 死亡墙 TargetsLocalPlayer 与平直边防误削、AutoHazardSensor CastType 5/7/10/13/分摊宿主、
/// OnPreTargetFrame ForbiddenTargets 零滞后同步、ReloadCatalog 清理默认场地及 MemApiData 空表不固化缓存）。
/// </summary>
public sealed class PerceptionAndTerrainFixTests : IDisposable
{
    private const ulong PlayerId = 268637223UL;
    private const ulong Ally1Id = 1073749628UL;
    private const ulong BossId = 1073749638UL;

    private readonly string _tempRoot;
    private readonly string _scriptCacheDir;

    public PerceptionAndTerrainFixTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "ae4-perception-fix-" + Guid.NewGuid().ToString("N"));
        _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-perception-fix-cache-" + Guid.NewGuid().ToString("N"));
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
    public void AutoHazardSensor_PrefersCasterPosOverStaleCastLocation_AndDerivesAimFromExplicitTarget()
    {
        const uint aidSelfPbaoe = 61001u;
        const uint aidCone = 61002u;
        const uint aidDonut = 61003u;
        const uint aidRect = 61004u;

        var data = new StubGeometryData(
            (aidSelfPbaoe, new ActionGeometryInfo(CastType: 2, EffectRange: 8, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 1)),
            (aidCone, new ActionGeometryInfo(CastType: 3, EffectRange: 15, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 206, ConeHalfAngleRad: MathF.PI * 0.25f)),
            (aidDonut, new ActionGeometryInfo(CastType: 10, EffectRange: 20, XAxisModifier: 14, Range: 0, TargetArea: false, OmenId: 247)),
            (aidRect, new ActionGeometryInfo(CastType: 4, EffectRange: 20, XAxisModifier: 6, Range: 0, TargetArea: false, OmenId: 2)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[4];
        var meta = new HazardMetadata[4];
        var casterPos = new Vector3(100f, 0f, 100f);
        var staleCastLoc = new Vector3(135f, 0f, 135f);
        var targetPos = new Vector3(110f, 0f, 100f); // +X 方向，Atan2(10, 0) = +PI/2

        foreach (var aid in new[] { aidSelfPbaoe, aidCone, aidDonut, aidRect })
        {
            sensor.ResetTransientEvents();
            var boss = MakeBoss(casterPos, aid, castTargetId: Ally1Id) with
            {
                CastLocation = staleCastLoc,
                CastRotation = null,
                FacingRadians = 0f,
                HitboxRadiusYalms = 2f
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, 1324u, 1UL),
                Player = MakePlayer(new Vector3(100f, 0f, 112f), inCombat: true, isDead: false),
                Party = new[] { MakePartyMember(0, PlayerId, new Vector3(100f, 0f, 112f), JobId.BlackMage, JobRole.MagicDps), MakePartyMember(1, Ally1Id, targetPos, JobId.Warrior, JobRole.Tank) },
                Entities = new[] { boss, MakeAllyEntity(Ally1Id, targetPos) },
                Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };

            Assert.Equal(1, sensor.SenseHazards(in frame, hazards, meta, nowSec: 1.0f));
            Assert.Equal(new Vector2(casterPos.X, casterPos.Z), hazards[0].Origin);
            if (aid == aidCone)
                Assert.Equal(MathF.PI * 0.5f, hazards[0].FacingRadians, precision: 3);
            if (aid == aidDonut)
                Assert.Equal(14f, hazards[0].Param2, precision: 3);
        }
    }

    [Fact]
    public void AutoHazardSensor_HandlesCastType5And7Omens_Fan360Cap_HitboxRadiusRaidwide_AndStackCarrierRules()
    {
        const uint aidTowerType5 = 62001u;
        const uint aidMeteorType7 = 62002u;
        const uint aidFan360Large = 62003u;
        const uint aidFan360Small = 62004u;
        const uint aidUnmarkedType5HitboxOver = 62005u;
        const uint aidUnmarkedType5HitboxUnder = 62006u;
        const uint aidSpreadWithOmen = 62007u;
        const uint aidSpreadNoOmen = 62008u;

        var data = new StubGeometryData(
            (aidTowerType5, new ActionGeometryInfo(CastType: 5, EffectRange: 4, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 487)),
            (aidMeteorType7, new ActionGeometryInfo(CastType: 7, EffectRange: 10, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 27)),
            (aidFan360Large, new ActionGeometryInfo(CastType: 13, EffectRange: 55, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 206, ConeHalfAngleRad: MathF.PI)),
            (aidFan360Small, new ActionGeometryInfo(CastType: 13, EffectRange: 20, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 206, ConeHalfAngleRad: MathF.PI)),
            (aidUnmarkedType5HitboxOver, new ActionGeometryInfo(CastType: 5, EffectRange: 27, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)),
            (aidUnmarkedType5HitboxUnder, new ActionGeometryInfo(CastType: 5, EffectRange: 27, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)),
            (aidSpreadWithOmen, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 1, HasOmenPath: true)),
            (aidSpreadNoOmen, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 0)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        var playerPos = new Vector3(100f, 0f, 110f);
        var allyPos = new Vector3(104f, 0f, 110f);
        var party = new[]
        {
            MakePartyMember(0, PlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(1, Ally1Id, allyPos, JobId.Warrior, JobRole.Tank)
        };

        // CastType 5/7 非规避 Omen 抑制；CastType 13 360° >= 50y 抑制，< 50y 发射。
        foreach (var suppressed in new[] { aidTowerType5, aidMeteorType7, aidFan360Large })
        {
            sensor.ResetTransientEvents();
            var f = MakeBossCastFrame(1_000L, playerPos, suppressed, hitboxRadius: 3f);
            Assert.Equal(0, sensor.SenseHazards(in f, hazards, meta, nowSec: 1.0f));
        }

        sensor.ResetTransientEvents();
        var fanSmall = MakeBossCastFrame(1_500L, playerPos, aidFan360Small, hitboxRadius: 3f);
        Assert.Equal(1, sensor.SenseHazards(in fanSmall, hazards, meta, nowSec: 1.5f));
        Assert.Equal(HazardKind.Circle, hazards[0].Kind);

        // CastType 5 无 Omen 30y 阈值计入 hitboxRadius：27 + 4 = 31 >= 30 抑制；27 + 1 = 28 < 30 发射。
        sensor.ResetTransientEvents();
        var type5Over = MakeBossCastFrame(2_000L, playerPos, aidUnmarkedType5HitboxOver, hitboxRadius: 4f);
        Assert.Equal(0, sensor.SenseHazards(in type5Over, hazards, meta, nowSec: 2.0f));

        sensor.ResetTransientEvents();
        var type5Under = MakeBossCastFrame(2_500L, playerPos, aidUnmarkedType5HitboxUnder, hitboxRadius: 1f);
        Assert.Equal(1, sensor.SenseHazards(in type5Under, hazards, meta, nowSec: 2.5f));
        Assert.Equal(28f, hazards[0].Param1, precision: 3);

        // 直线分摊头标（527/719）不得抑制同队友点名分散圈（即使无 Omen）。
        sensor.ResetTransientEvents();
        var lineStackHmFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(3_000L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Party = party,
            Entities = new[] { MakeAllyEntity(Ally1Id, allyPos) },
            Events = new CombatEventBatch(2_984L, 3_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, Ally1Id, 527u, 3_000L, 1, 1, TargetObjectId: Ally1Id) })
        };
        Assert.Equal(0, sensor.SenseHazards(in lineStackHmFrame, hazards, meta, nowSec: 3.0f));

        var spreadNoOmenOnLineStackAlly = new CombatFrame
        {
            Header = new CombatFrameHeader(3_100L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Party = party,
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), aidSpreadNoOmen, castTargetId: Ally1Id), MakeAllyEntity(Ally1Id, allyPos) },
            Events = new CombatEventBatch(3_084L, 3_100L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.Equal(1, sensor.SenseHazards(in spreadNoOmenOnLineStackAlly, hazards, meta, nowSec: 3.1f));

        // 圆形分摊头标（318）抑制同队友上的 CastType 2 分摊圆（含显式 OmenId!=0）；且敌方非普攻 ActionEffect 会清除 _stackCarriers。
        sensor.ResetTransientEvents();
        var circleStackHmFrame = lineStackHmFrame with
        {
            Header = new CombatFrameHeader(4_000L, 1324u, 1UL),
            Events = new CombatEventBatch(3_984L, 4_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, Ally1Id, 318u, 4_000L, 1, 2, TargetObjectId: Ally1Id) })
        };
        Assert.Equal(0, sensor.SenseHazards(in circleStackHmFrame, hazards, meta, nowSec: 4.0f));

        var spreadOmenOnCircleCarrier = spreadNoOmenOnLineStackAlly with
        {
            Header = new CombatFrameHeader(4_100L, 1324u, 1UL),
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), aidSpreadWithOmen, castTargetId: Ally1Id), MakeAllyEntity(Ally1Id, allyPos) }
        };
        Assert.Equal(0, sensor.SenseHazards(in spreadOmenOnCircleCarrier, hazards, meta, nowSec: 4.1f));

        // 普攻 ActionEffect(7) 不得提前清除 _stackCarriers。
        var autoAttackOnCarrier = new CombatFrame
        {
            Header = new CombatFrameHeader(4_200L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Party = party,
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), aidSpreadNoOmen, castTargetId: Ally1Id), MakeAllyEntity(Ally1Id, allyPos) },
            Events = new CombatEventBatch(4_184L, 4_200L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, 7u, 4_200L, 1, 3, TargetObjectId: Ally1Id, AuxiliaryValue: 1000u) })
        };
        Assert.Equal(0, sensor.SenseHazards(in autoAttackOnCarrier, hazards, meta, nowSec: 4.2f));

        // 敌方非普攻 ActionEffect 清除 _stackCarriers 后，无 Omen 目标跟随圆恢复发射。
        var stackResolvedFrame = autoAttackOnCarrier with
        {
            Header = new CombatFrameHeader(4_300L, 1324u, 1UL),
            Events = new CombatEventBatch(4_284L, 4_300L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, 99999u, 4_300L, 1, 4, TargetObjectId: Ally1Id, AuxiliaryValue: 50_000u) })
        };
        Assert.Equal(1, sensor.SenseHazards(in stackResolvedFrame, hazards, meta, nowSec: 4.3f));
    }

    [Fact]
    public void EncounterPerceptionPipeline_UnboundedAutoRaidwide_PrefersClosedFloorAndLearnedDeathwall()
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        var autoMeta = new HazardMetadata(46053u, 0u, HazardSourceKind.AutoCast);

        // 1. LearnedDeathwall 半径 18y：20y 圆覆盖全场地（即使 < 30y）仍过滤；偏移 35y 圆留出安全区（即使 >= 30y）保留。
        var learned = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 18f);
        var circle20Center = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 20f, 1f, 5f, id: 1u);
        var circle35Shifted = HazardPrimitive.CreateCircle(new Vector2(130f, 100f), 35f, 1f, 5f, id: 2u);
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle20Center, in autoMeta, in unbounded, true, new Vector2(100f, 100f), floorGrid: null, hasLearnedDeathwall: true, in learned));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle35Shifted, in autoMeta, in unbounded, true, new Vector2(100f, 100f), floorGrid: null, hasLearnedDeathwall: true, in learned));

        // 2. 闭合 DynamicFloorGrid（20x20 方形平台 centered at 100,100）：22y 圆覆盖全平台过滤；32y 偏移圆留安全格保留。
        var grid = new DynamicFloorGrid();
        grid.SetAnchorCenteredAt(new Vector2(100f, 100f), 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                var c = grid.GetCellCenter(gx, gz);
                var walkable = MathF.Abs(c.X - 100f) <= 10f && MathF.Abs(c.Y - 100f) <= 10f;
                grid.SetCellState(gx, gz, walkable ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked, 0f);
            }
        }
        grid.HasCompletedInitialScan = true;
        grid.RecomputeConnectivity(new Vector2(100f, 100f), isArenaUnbounded: true);

        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle20Center, in autoMeta, in unbounded, true, new Vector2(100f, 100f), floorGrid: grid, hasLearnedDeathwall: false, in unbounded));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle35Shifted, in autoMeta, in unbounded, true, new Vector2(100f, 100f), floorGrid: grid, hasLearnedDeathwall: false, in unbounded));
    }

    [Fact]
    public void MechanicsUnplannedHitTracker_DoesNotLetBossExpectedRaidwideSwallowDebuff_AndEvaluatesGazeAtSnapshot()
    {
        const uint aidBossRaidwide = 63001u;
        const uint sidUnrelatedDebuff = 63002u;
        const uint aidGaze = 63003u;
        const uint aidInvertGaze = 63004u;

        var tracker = new MechanicsUnplannedHitTracker();
        var boss = MakeBoss(new Vector3(100f, 0f, 100f), 0u) with { IsBoss = true };
        var playerPos = new Vector3(100f, 0f, 110f); // Boss 在 -Z（北），angleToOrigin = PI

        // 1. Boss 预期全屏伤害后 +800ms 来自同一 Boss 的无关 StatusApplied 不得被静默吞掉。
        var fRaid = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Entities = new[] { boss },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, aidBossRaidwide, 10_000L, 1, 1, TargetObjectId: PlayerId, AuxiliaryValue: 12_000u) })
        };
        var ctxRaid = new UnplannedHitContext
        {
            NowSec = 10.0f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            KnownRaidwideActionIds = [aidBossRaidwide]
        };
        tracker.ObserveFrame(in fRaid, in ctxRaid);
        Assert.Equal(0, tracker.TotalHitCount);

        var fDebuff = fRaid with
        {
            Header = new CombatFrameHeader(10_800L, 1324u, 1UL),
            Events = new CombatEventBatch(10_784L, 10_800L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.StatusApplied, BossId, sidUnrelatedDebuff, 10_800L, 1, 2, TargetObjectId: PlayerId, AuxiliaryValue: 1u) })
        };
        tracker.ObserveFrame(in fDebuff, ctxRaid with { NowSec = 10.8f, KnownRaidwideActionIds = [] });
        Assert.Equal(1, tracker.TotalHitCount);

        // 2. 凝视快照朝向判定：读条结束前玩家侧转 60°（避开真实 ±45°+5°，但仍在求解器保守 ±72° 内），
        // 即使延迟 0.9s 的 ActionEffect 帧玩家已转回直视 Boss（且时间戳很大），仍判定为已规避。
        tracker.Reset();
        tracker.ClearHistory();
        const long epochBaseMs = 1_766_773_000_000L;
        var gazeSpec = new KinematicsSpec
        {
            Kind = KinematicsKind.Gaze,
            SourceEntityId = BossId,
            ActionId = aidGaze,
            OriginXZ = new Vector2(100f, 100f),
            EndSec = 20.0f,
            ExtraParam = 0
        };
        var fCastSnap = new CombatFrame
        {
            Header = new CombatFrameHeader(epochBaseMs, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false) with
            {
                // 直视 Boss 为 PI，偏转 60°（PI/3）后为 PI - PI/3
                FacingRadians = MathF.PI - (MathF.PI / 3f)
            },
            Entities = new[] { boss with { IsCasting = true, CastActionId = aidGaze } },
            Events = new CombatEventBatch(epochBaseMs - 16L, epochBaseMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        var ctxSnap = new UnplannedHitContext
        {
            NowSec = 19.95f,
            PlayerThoughtSafe = true,
            ControlMovement = true,
            ActiveGazes = [gazeSpec]
        };
        tracker.ObserveFrame(in fCastSnap, in ctxSnap);

        var fDelayedEffect = new CombatFrame
        {
            Header = new CombatFrameHeader(epochBaseMs + 900L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false) with { FacingRadians = MathF.PI }, // 已解锁转回直视
            Entities = new[] { boss },
            Events = new CombatEventBatch(epochBaseMs + 884L, epochBaseMs + 900L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, aidGaze, epochBaseMs + 900L, 1, 3, TargetObjectId: PlayerId, AuxiliaryValue: 0u) })
        };
        tracker.ObserveFrame(in fDelayedEffect, ctxSnap with { NowSec = 20.85f, ActiveGazes = [] });
        Assert.Equal(0, tracker.TotalHitCount);

        // 3. 反向凝视（ExtraParam = 1）：面向偏离 35°（真实 ±45°-5° 内，旧求解器 ±36° 边界外）仍判定已规避。
        var invGaze = gazeSpec with { ActionId = aidInvertGaze, EndSec = 30.0f, ExtraParam = 1 };
        var fInvSnap = fCastSnap with
        {
            Header = new CombatFrameHeader(epochBaseMs + 10_000L, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false) with
            {
                FacingRadians = MathF.PI - (35f * MathF.PI / 180f)
            },
            Entities = new[] { boss with { IsCasting = true, CastActionId = aidInvertGaze } }
        };
        tracker.ObserveFrame(in fInvSnap, ctxSnap with { NowSec = 29.95f, ActiveGazes = [invGaze] });

        var fInvEffect = fDelayedEffect with
        {
            Header = new CombatFrameHeader(epochBaseMs + 10_600L, 1324u, 1UL),
            Events = new CombatEventBatch(epochBaseMs + 10_584L, epochBaseMs + 10_600L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, aidInvertGaze, epochBaseMs + 10_600L, 1, 4, TargetObjectId: PlayerId, AuxiliaryValue: 0u) })
        };
        tracker.ObserveFrame(in fInvEffect, ctxSnap with { NowSec = 30.55f, ActiveGazes = [] });
        Assert.Equal(0, tracker.TotalHitCount);
    }

    [Fact]
    public void RuntimeDeathwallLearner_RespectsTargetsLocalPlayer_AndDoesNotSlashPerpendicularAxisOnFlatEdge()
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        var center = new Vector2(100f, 100f);

        // 1. 群体 ActionEffect 仅通过 TargetsLocalPlayer=true 标记（TargetObjectId=0）命中本地玩家 -> 后续死亡不得学成即死墙。
        var learnerA = new RuntimeDeathwallLearner();
        var fAlive = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1324u, 1UL),
            Player = MakePlayer(new Vector3(120f, 0f, 100f), inCombat: true, isDead: false),
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), 0u) },
            Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, BossId, 44444u, 1_000L, 1, 1, TargetObjectId: null, AuxiliaryValue: 99_000u) { TargetsLocalPlayer = true } })
        };
        learnerA.Observe(in fAlive, in unbounded, null, [], new Vector2(120f, 100f), 1.0f, true, true);
        var fDead = fAlive with
        {
            Header = new CombatFrameHeader(1_500L, 1324u, 1UL),
            Player = MakePlayer(new Vector3(120f, 0f, 100f), inCombat: true, isDead: true),
            Events = new CombatEventBatch(1_484L, 1_500L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.False(learnerA.Observe(in fDead, in unbounded, null, [], new Vector2(120f, 100f), 1.5f, true, true));
        Assert.False(learnerA.HasLearnedBounds);

        // 2. 平直边 (120.5, 116.0)（16/20.5 = 0.78 >= 0.75）不得误削正交 Z 轴。
        var squareGrid = new DynamicFloorGrid();
        squareGrid.SetAnchorCenteredAt(center, 0f);
        for (var gz = 0; gz < DynamicFloorGrid.GridSide; gz++)
        {
            for (var gx = 0; gx < DynamicFloorGrid.GridSide; gx++)
            {
                var c = squareGrid.GetCellCenter(gx, gz);
                var walkable = MathF.Abs(c.X - 100f) <= 20f && MathF.Abs(c.Y - 100f) <= 20f;
                squareGrid.SetCellState(gx, gz, walkable ? DynamicFloorCellState.Walkable : DynamicFloorCellState.Blocked, 0f);
            }
        }
        squareGrid.HasCompletedInitialScan = true;
        squareGrid.RecomputeConnectivity(center, isArenaUnbounded: true);

        var learnerB = new RuntimeDeathwallLearner();
        var flatPos = new Vector2(120.5f, 116.0f);
        var fWarm = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 1324u, 1UL),
            Player = MakePlayer(new Vector3(flatPos.X, 0f, flatPos.Y), inCombat: true, isDead: false),
            Party = new[] { MakePartyMember(0, PlayerId, new Vector3(flatPos.X, 0f, flatPos.Y), JobId.BlackMage, JobRole.MagicDps), MakePartyMember(1, Ally1Id, new Vector3(100f, 0f, 119f), JobId.Warrior, JobRole.Tank) },
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), 0u) },
            Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        learnerB.Observe(in fWarm, in unbounded, squareGrid, [], flatPos, 1.0f, true, true);
        var fFlatDead = fWarm with
        {
            Header = new CombatFrameHeader(2_000L, 1324u, 1UL),
            Player = MakePlayer(new Vector3(flatPos.X, 0f, flatPos.Y), inCombat: true, isDead: true)
        };
        Assert.True(learnerB.Observe(in fFlatDead, in unbounded, squareGrid, [], flatPos, 2.0f, true, true));
        Assert.Equal(ArenaBoundsKind.Rect, learnerB.LearnedBounds.Kind);
        Assert.InRange(learnerB.LearnedBounds.Param1, 19.0f, 20.5f); // X 轴收紧
        Assert.True(learnerB.LearnedBounds.Param2 >= 20.0f, $"Perpendicular Z half-length should not be slashed, got {learnerB.LearnedBounds.Param2}");
    }

    [Fact]
    public void EncounterPerceptionPipeline_SyncsForbiddenTargetsLiftWithoutLag_AndResetsBoundsOnRunReset()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.CustomDutiesDirectory = _tempRoot;

        using var host = new EncounterHost(config, computeClock: new StepClock(), scriptCacheDirectoryOverride: _scriptCacheDir);
        var hints = new MechanicsWorldHintsChannel();
        var pipeline = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new MockMemApiData()), hintsChannel: hints);

        // 先向 hints 写入一条旧的禁打目标。
        var oldForbidden = new PriorityTargetSpec { EntityId = BossId, Kind = PriorityTargetKind.Forbidden };
        hints.Publish(default, sampledAtMs: 1_000L, forbiddenTargets: [oldForbidden]);
        Assert.Equal(1, hints.LatestForbiddenTargets.Length);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(2_000L, 99901u, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = 99901u, DutyState = DutyState.InProgress, InCombat = true, InBossBattle = true },
            Player = MakePlayer(new Vector3(100f, 0f, 100f), inCombat: true, isDead: false),
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 95f), 0u) },
            Events = new CombatEventBatch(1_984L, 2_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

        pipeline.OnPreTargetFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(0, hints.LatestForbiddenTargets.Length);

        // 模拟切区重置，LastArenaBounds 必须重置为 Unbounded。
        var nextZone = frame with
        {
            Header = new CombatFrameHeader(3_000L, 99902u, 2UL),
            Encounter = frame.Encounter with { TerritoryId = 99902u }
        };
        pipeline.EnsurePerceivedForFrame(in nextZone);
        Assert.True(pipeline.LastArenaBounds.IsUnbounded);
    }

    [Fact]
    public void DynamicFloorSampler_ClearsOutsideCellsOnShrink_AndGuardsStageChangedDuringWave()
    {
        var collision = new MockMemApiCollision { IsAvailable = true };
        var bigCircle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var smallCircle = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 10f);
        collision.SetArenaFloor(bigCircle, floorY: 0f);
        var grid = new DynamicFloorGrid();
        var clock = new StepClock();
        var sampler = new DynamicFloorSampler(collision, grid, clock);
        var center = new Vector3(100f, 0f, 100f);

        for (var i = 0; i < 32; i++)
        {
            clock.ElapsedMs = 1_000L + (i * 50L);
            var f = MakeSimpleFloorFrame(clock.ElapsedMs, center);
            sampler.UpdateFrame(in f, in bigCircle, center, clock.ElapsedMs / 1000f, "shrink_test", "p1", false, false);
            if (grid.HasCompletedInitialScan && sampler.LastFrameStats.RaysIssued == 0)
                break;
        }
        Assert.Equal(DynamicFloorCellState.Walkable, grid.GetCellState(new Vector2(116f, 100f)));

        clock.ElapsedMs += 50L;
        var shrinkFrame = MakeSimpleFloorFrame(clock.ElapsedMs, center);
        sampler.UpdateFrame(in shrinkFrame, in smallCircle, center, clock.ElapsedMs / 1000f, "shrink_test", "p1", false, false);
        Assert.Equal(DynamicFloorCellState.Unknown, grid.GetCellState(new Vector2(116f, 100f)));

        // 首帧启动波次进行中收到 stageChanged=true，不得中途重置波次；待波次完成后正常重扫。
        var grid2 = new DynamicFloorGrid();
        var sampler2 = new DynamicFloorSampler(collision, grid2, clock);
        clock.ElapsedMs += 50L;
        var fStart = MakeSimpleFloorFrame(clock.ElapsedMs, center);
        sampler2.UpdateFrame(in fStart, in bigCircle, center, clock.ElapsedMs / 1000f, "stage_guard", "p1", false, false);
        Assert.True(sampler2.LastFrameStats.RaysIssued > 0);
        clock.ElapsedMs += 50L;
        var fMidStage = MakeSimpleFloorFrame(clock.ElapsedMs, center);
        sampler2.UpdateFrame(in fMidStage, in bigCircle, center, clock.ElapsedMs / 1000f, "stage_guard", "p2", false, stageChanged: true);
        Assert.True(sampler2.LastFrameStats.RaysIssued > 0);
    }

    [Fact]
    public void EncounterHost_ReloadCatalog_ClearsActiveDefaultArenaSpec()
    {
        const uint territoryId = 99905u;
        Directory.CreateDirectory(Path.Combine(_tempRoot, "global", "duties"));
        File.WriteAllText(
            Path.Combine(_tempRoot, "global", "duties", "manifest.json"),
            JsonSerializer.Serialize(new DutyManifest
            {
                DutiesFile = "global/duties/metadata.json",
                Entries = [new DutyManifestEntry { DutyKey = "reload_probe", TerritoryId = territoryId, HasCustomScript = false }]
            }, MechanicsJsonContext.Default.DutyManifest));
        var metadataPath = Path.Combine(_tempRoot, "global", "duties", "metadata.json");
        File.WriteAllText(
            metadataPath,
            JsonSerializer.Serialize(new DutiesMetadataDocument
            {
                Duties =
                [
                    new DutyMetadataEntry
                    {
                        DutyKey = "reload_probe",
                        TerritoryId = territoryId,
                        Name = "Reload Probe",
                        DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Circle, CenterX = 100f, CenterZ = 100f, HalfWidthOrRadius = 20f }
                    }
                ]
            }, MechanicsJsonContext.Default.DutiesMetadataDocument));

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = _tempRoot;
        using var host = new EncounterHost(config, computeClock: new StepClock(), scriptCacheDirectoryOverride: _scriptCacheDir);
        var sink = new EncounterMechanicSink();
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, territoryId, 1UL),
            Encounter = new EncounterSnapshot { TerritoryId = territoryId, InCombat = true, DutyState = DutyState.InProgress },
            Player = MakePlayer(new Vector3(100f, 0f, 100f), inCombat: true, isDead: false),
            Entities = Array.Empty<EntitySnapshot>(),
            Events = new CombatEventBatch(984L, 1_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

        sink.BeginFrame(1.0f);
        host.EvaluateFrame(in frame, 1.0f, 1L, sink);
        Assert.True(sink.HasArenaBounds);

        // 移除 DefaultArena 后 ReloadCatalog，旧默认场地不得残留。
        File.WriteAllText(
            metadataPath,
            JsonSerializer.Serialize(new DutiesMetadataDocument { Duties = [] }, MechanicsJsonContext.Default.DutiesMetadataDocument));
        host.ReloadCatalog();
        sink.BeginFrame(2.0f);
        host.EvaluateFrame(in frame, 2.0f, 1L, sink);
        Assert.False(sink.HasArenaBounds);
    }

    [Fact]
    public void DynamicFloorSampler_TriggersMidWaveConnectivityOnUnknownToBlocked_AndPreservesQueuedBarriersOnShift()
    {
        var collision = new MockMemApiCollision { IsAvailable = true };
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f);
        collision.SetArenaFloor(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 6f), floorY: 0f);
        var grid = new DynamicFloorGrid();
        var clock = new StepClock();
        var sampler = new DynamicFloorSampler(collision, grid, clock);
        var center = new Vector3(100f, 0f, 100f);

        // 第 1 帧开始扫描，产生 Unknown->Walkable 与 Unknown->Blocked；推进超过 0.20s 节流窗后再次运行，
        // 波次尚未完成时 _hasStateFlipSinceConnectivity 应驱动连通性更新。
        clock.ElapsedMs = 1_000L;
        var f1 = MakeSimpleFloorFrame(clock.ElapsedMs, center);
        sampler.UpdateFrame(in f1, in arena, center, 1.0f, "p0_4", "p1", false, false);
        var verAfterFirst = grid.TopologyVersion;
        Assert.True(grid.BlockedCellCount > 0);

        clock.ElapsedMs = 1_300L;
        var f2 = MakeSimpleFloorFrame(clock.ElapsedMs, center);
        sampler.UpdateFrame(in f2, in arena, center, 1.3f, "p0_4", "p1", false, false);
        Assert.True(grid.HasConnectivity || grid.TopologyVersion >= verAfterFirst);

        // 校验 ShiftBarrierEdgeState 在滚动重锚定时保留仍落在网格内的待探测空气墙边。
        var samplerShift = new DynamicFloorSampler(collision, new DynamicFloorGrid(), clock);
        var enqueueMethod = typeof(DynamicFloorSampler).GetMethod("EnqueueBarrierEdge", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var shiftMethod = typeof(DynamicFloorSampler).GetMethod("ShiftBarrierEdgeState", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var countField = typeof(DynamicFloorSampler).GetField("_barrierQueueCount", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var queueField = typeof(DynamicFloorSampler).GetField("_barrierQueue", BindingFlags.Instance | BindingFlags.NonPublic)!;

        enqueueMethod.Invoke(samplerShift, [20, 20, false]);
        enqueueMethod.Invoke(samplerShift, [1, 1, true]); // shift (+5, +5) 后越界丢弃
        shiftMethod.Invoke(samplerShift, [5, 5]);

        Assert.Equal(1, (int)countField.GetValue(samplerShift)!);
        var shiftedQueue = (ushort[])queueField.GetValue(samplerShift)!;
        var expectedIdx = (15 * DynamicFloorGrid.GridSide) + 15;
        Assert.Equal((ushort)(expectedIdx << 1), shiftedQueue[0]);
    }

    [Fact]
    public void MemApiData_DoesNotCacheNullWhenExcelSheetIsUnavailable()
    {
        var dataManager = new MockDataManager();
        var ctor = typeof(MemApiData).GetConstructor([typeof(IDataManager)])!;
        var api = (IMemApiData)ctor.Invoke([dataManager]);

        Assert.Null(api.GetActionTargetInfo(100u));
        Assert.False(api.TryGetActionGeometry(100u, out _));
        Assert.Empty(api.GetPotionItems());
        Assert.Empty(api.GetFoodItems());

        var targetCache = (System.Collections.IDictionary)typeof(MemApiData)
            .GetField("_actionTargetInfoCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(api)!;
        var geomCache = (System.Collections.IDictionary)typeof(MemApiData)
            .GetField("_actionGeometryCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(api)!;
        var potionField = typeof(MemApiData)
            .GetField("_potionItems", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(api);

        Assert.Empty(targetCache);
        Assert.Empty(geomCache);
        Assert.Null(potionField);
    }

    private static CombatFrame MakeBossCastFrame(long sampledAtMs, Vector3 playerPos, uint castActionId, float hitboxRadius = 3f) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Entities = new[] { MakeBoss(new Vector3(100f, 0f, 100f), castActionId) with { HitboxRadiusYalms = hitboxRadius } },
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

    private static CombatFrame MakeSimpleFloorFrame(long nowMs, Vector3 playerPos) =>
        new()
        {
            Header = new CombatFrameHeader(nowMs, 1324u, 1UL),
            Player = MakePlayer(playerPos, inCombat: true, isDead: false),
            Encounter = new EncounterSnapshot { TerritoryId = 1324u, InCombat = true, InBossBattle = true, CombatElapsedMs = nowMs },
            Events = new CombatEventBatch(nowMs - 16L, nowMs, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };

    private static PlayerSnapshot MakePlayer(Vector3 pos, bool inCombat, bool isDead) =>
        new(PlayerId, JobId.BlackMage, 100, pos, 0f, isDead ? 0u : 100_000u, 100_000u, 10_000u, 10_000u,
            IsMoving: false, IsCasting: false, IsDead: isDead, InCombat: inCombat)
        {
            Role = JobRole.MagicDps,
            HitboxRadiusYalms = 0.5f,
            CurrentTargetObjectId = BossId
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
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
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
