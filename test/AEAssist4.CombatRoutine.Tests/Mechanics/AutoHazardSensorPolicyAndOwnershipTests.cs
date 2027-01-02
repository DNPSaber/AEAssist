using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// <see cref="EncounterMechanicSink"/> 自动认领 ActionId 与 <see cref="ScriptSensorPolicy"/> 分级抑制行为回归测试。
/// </summary>
public sealed class AutoHazardSensorPolicyAndOwnershipTests
{
    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong AllyId = 0x1000_0002UL;
    private const ulong BossId = 0x4000_0001UL;
    private const uint OwnedCastActionId = 43330u;
    private const uint UnclaimedCastActionId = 49999u;
    private const uint BlindHeadmarkerId = 777u;
    private const uint StackHeadmarkerId = 62u;
    private const uint BlindTetherId = 57u;

    private static IMemApiData CreateGeometryData(params (uint ActionId, ActionGeometryInfo Info)[] entries)
    {
        var map = new Dictionary<uint, ActionGeometryInfo>(entries.Length);
        foreach (var (id, info) in entries)
            map[id] = info;

        return DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 } && args[0] is uint actionId)
            {
                if (map.TryGetValue(actionId, out var info))
                {
                    args[1] = info;
                    return true;
                }
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        EntitySnapshot[] entities,
        CombatEvent[] events,
        PartyMemberSnapshot[]? party = null) =>
        new()
        {
            Header = new CombatFrameHeader(sampledAtMs, 1314u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, new Vector3(0f, 0f, 8f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
            {
                Role = JobRole.MagicDps
            },
            Entities = entities,
            Party = party ??
            [
                new(0, LocalPlayerId, JobId.BlackMage, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    PositionYalms = new Vector3(0f, 0f, 8f),
                    IsTargetable = true,
                    Role = JobRole.MagicDps
                },
                new(1, AllyId, JobId.Paladin, 100, 100_000u, 100_000u, 10_000u, 10_000u, false)
                {
                    PositionYalms = new Vector3(5f, 0f, 5f),
                    IsTargetable = true,
                    Role = JobRole.Tank
                }
            ],
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
        };

    [Fact]
    public void SubmitHazardAndLineOfSightShelterAutoRegisterEngineOwnedActionIdIdempotently()
    {
        var sink = new EncounterMechanicSink();
        var frame = MakeFrame(10_000L, [], []);
        sink.BeginFrame(10f, in frame);

        // 即使 TargetPartyMask 排除本地玩家（仅面向槽位 1 队友），仍须自动登记 ActionId。
        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 10f, 13f, actionId: 41001u, targetPartyMask: PartyBitMask.FromSlot(1)));
        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 10f, 13f, actionId: 41001u));
        sink.SubmitLineOfSightShelter(new LineOfSightShelterSpec
        {
            Id = 99u,
            ActionId = 41002u,
            Mode = LineOfSightMode.Radial,
            OriginXZ = Vector2.Zero,
            MaxRangeYalms = 30f,
            StartSec = 10f,
            EndSec = 15f
        });
        sink.SubmitTrailingWave(new TrailingWaveSpec
        {
            WaveId = 1u,
            ActionId = 41003u,
            OriginXZ = Vector2.Zero,
            DirectionXZ = Vector2.UnitX,
            RadiusYalms = 3f,
            StepDistanceYalms = 3f,
            FirstHitAtSec = 11f,
            IntervalSec = 1f,
            RemainingSteps = 2
        });

        Assert.True(sink.ContainsOwnedActionId(41001u));
        Assert.True(sink.ContainsOwnedActionId(41002u));
        Assert.True(sink.ContainsOwnedActionId(41003u));
        Assert.Equal(3, sink.EngineOwnedActionIds.Length);
    }

    [Fact]
    public void ScriptedCastsOnlyDisablesBlindHeadmarkerAndTetherCirclesEvenWithOwnedActionIdWhileKeepingCastsAndPartyStacks()
    {
        var data = CreateGeometryData(
            (OwnedCastActionId, new ActionGeometryInfo(CastType: 2, EffectRange: 10, XAxisModifier: 0)),
            (UnclaimedCastActionId, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0)));
        var sensor = new AutoHazardSensor(data);

        var bossOwned = new EntitySnapshot(BossId, 9001u, CombatEntityCategory.Hostile, Vector3.Zero, 3f, 0f,
            false, true, OwnedCastActionId, 4000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null);
        var addUnclaimed = new EntitySnapshot(BossId + 1UL, 9002u, CombatEntityCategory.Hostile, new Vector3(12f, 0f, 0f), 1f, 0f,
            false, true, UnclaimedCastActionId, 3000L, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null);
        var allyEntity = new EntitySnapshot(AllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(5f, 0f, 5f), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null)
        {
            ObjectKind = EntityObjectKind.Player,
            Role = JobRole.Tank
        };

        var frame = MakeFrame(
            10_000L,
            [bossOwned, addUnclaimed, allyEntity],
            [
                new(CombatEventKind.Headmarker, BossId, BlindHeadmarkerId, 10_000L, 1, 1, TargetObjectId: AllyId),
                new(CombatEventKind.Headmarker, BossId, StackHeadmarkerId, 10_000L, 1, 2, TargetObjectId: AllyId),
                new(CombatEventKind.Tether, BossId, BlindTetherId, 10_000L, 1, 3, TargetObjectId: AllyId),
            ]);

        Span<HazardPrimitive> dest = new HazardPrimitive[16];
        ReadOnlySpan<uint> owned = [OwnedCastActionId];

        var count = sensor.SenseHazards(
            in frame,
            dest,
            nowSec: 10f,
            sensorPolicy: ScriptSensorPolicy.ScriptedCastsOnly,
            engineOwnedActionIds: owned);

        // 仅保留未认领敌对读条（49999u），彻底屏蔽盲目头标 777u 与连线 57u。
        Assert.Equal(1, count);
        Assert.Equal(UnclaimedCastActionId, dest[0].ActionId);
        Assert.Equal(HazardSourceKind.AutoCast, dest[0].SourceKind);
        Assert.Equal(0, sensor.TrackedEventHazardCount);

        // 已知通用分摊头标（62u）在 ScriptedCastsOnly 下仍必须保留以生成安全分摊目标。
        Assert.True(sensor.TryBuildAutoStackGoal(in frame, 10f, out var stackGoal));
        Assert.Equal(GoalHintKind.StackOnAlly, stackGoal.Kind);
        Assert.Equal(AllyId, stackGoal.TargetEntityId);
    }

    [Fact]
    public void FullGenericEmitsBlindCirclesAndSuppressAllGenericEventsBlocksAllEventsIncludingPartyStack()
    {
        var data = CreateGeometryData(
            (UnclaimedCastActionId, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0)));
        var addUnclaimed = new EntitySnapshot(BossId + 1UL, 9002u, CombatEntityCategory.Hostile, new Vector3(12f, 0f, 0f), 1f, 0f,
            false, true, UnclaimedCastActionId, 3000L, true, true, false, true, 100_000u, 100_000u, 0u, 0u, null);
        var boss = new EntitySnapshot(BossId, 9001u, CombatEntityCategory.Hostile, Vector3.Zero, 3f, 0f,
            false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null);
        var allyEntity = new EntitySnapshot(AllyId, 0u, CombatEntityCategory.PartyMember, new Vector3(5f, 0f, 5f), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null)
        {
            ObjectKind = EntityObjectKind.Player,
            Role = JobRole.Tank
        };

        var frame = MakeFrame(
            10_000L,
            [boss, addUnclaimed, allyEntity],
            [
                new(CombatEventKind.Headmarker, BossId, BlindHeadmarkerId, 10_000L, 1, 1, TargetObjectId: AllyId),
                new(CombatEventKind.Headmarker, BossId, StackHeadmarkerId, 10_000L, 1, 2, TargetObjectId: AllyId),
                new(CombatEventKind.Tether, BossId, BlindTetherId, 10_000L, 1, 3, TargetObjectId: AllyId),
            ]);

        Span<HazardPrimitive> dest = new HazardPrimitive[16];

        // 1. FullGeneric 产生 1 读条 + 1 盲目头标 + 1 盲目连线 = 3。
        var fullSensor = new AutoHazardSensor(data);
        var fullCount = fullSensor.SenseHazards(in frame, dest, 10f, ScriptSensorPolicy.FullGeneric);
        Assert.Equal(3, fullCount);

        // 切换至 ScriptedCastsOnly 后，之前已摄入的盲圈也必须立即停止输出。
        var fNext = MakeFrame(10_200L, [boss, addUnclaimed, allyEntity], []);
        var switchedCount = fullSensor.SenseHazards(in fNext, dest, 10.2f, ScriptSensorPolicy.ScriptedCastsOnly);
        Assert.Equal(1, switchedCount);
        Assert.Equal(UnclaimedCastActionId, dest[0].ActionId);

        // 2. SuppressAllGenericEvents 屏蔽全部事件（含分摊头标与 MapEffect），仅保留未认领敌对读条。
        var suppressSensor = new AutoHazardSensor(data);
        var suppressCount = suppressSensor.SenseHazards(in frame, dest, 10f, ScriptSensorPolicy.SuppressAllGenericEvents);
        Assert.Equal(1, suppressCount);
        Assert.Equal(UnclaimedCastActionId, dest[0].ActionId);
        Assert.False(suppressSensor.TryBuildAutoStackGoal(in frame, 10f, out _));
    }

    [Fact]
    public void SenseHazards_UsesEffectiveResolveDelayForGeometryAndTrailingWhileKeepingRawCastForGaze()
    {
        var data = CreateGeometryData(
            (UnclaimedCastActionId, new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, IsAutoGaze: true)));
        var sensor = new AutoHazardSensor(data);

        // 裸读条剩 1000ms，NPC 结算尾窗为 1300ms：几何危险应为 EndSec=11.3s，凝视弧应为 EndSec=11.0s。
        var caster = new EntitySnapshot(BossId, 9001u, CombatEntityCategory.Hostile, Vector3.Zero, 2f, 0f,
            false, true, UnclaimedCastActionId, 1_000L, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            EffectiveResolveRemainingMs = 1_300L
        };
        var frame = MakeFrame(10_000L, [caster], []);
        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        var count = sensor.SenseHazards(in frame, dest, nowSec: 10f, sensorPolicy: ScriptSensorPolicy.FullGeneric);
        Assert.Equal(1, count);
        Assert.Equal(11.3f, dest[0].EndSec, precision: 2);
        Assert.Equal(1, sensor.AutoGazeSpecs.Length);
        Assert.Equal(11.0f, sensor.AutoGazeSpecs[0].EndSec, precision: 2);

        // 末帧裸读条归零但 EffectiveResolveRemainingMs=300ms：仍须保持 10.3s 并在下一帧抬入穿尾缓冲。
        var casterTail = caster with { CastRemainingMs = 0L, EffectiveResolveRemainingMs = 300L };
        var frameTail = MakeFrame(11_000L, [casterTail], []);
        var tailCount = sensor.SenseHazards(in frameTail, dest, nowSec: 11f, sensorPolicy: ScriptSensorPolicy.FullGeneric);
        Assert.Equal(1, tailCount);
        Assert.Equal(11.3f, dest[0].EndSec, precision: 2);

        var casterDone = caster with { IsCasting = false, CastActionId = null, CastRemainingMs = null, EffectiveResolveRemainingMs = null };
        var frameDone = MakeFrame(11_050L, [casterDone], []);
        var trailingCount = sensor.SenseHazards(in frameDone, dest, nowSec: 11.05f, sensorPolicy: ScriptSensorPolicy.FullGeneric);
        Assert.Equal(1, trailingCount);
        Assert.True(dest[0].EndSec >= 11.29f);
    }
}
