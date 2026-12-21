using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using ContractGeometry = AEAssist4.CombatRoutine.Contracts.Geometry;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ContractEntity = AEAssist4.CombatRoutine.Contracts.EntitySnapshot;
using Contracts = AEAssist4.CombatRoutine.Contracts;
using Xunit;
// 逐类型别名：不引入整个 MemApi 命名空间，否则其 ActionKind 会与契约侧同名枚举打架。
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

// 契约的值面与事件面：只读、闭合联合、源故障整帧丢弃、事件批的排序与缺口标记。
public sealed class CombatContractsTests
{
    [Fact]
    public void SourceFaultSkipsTheWholeFrameInsteadOfPublishingTornPartitions()
    {
        var source = new Source { FailEntities = true };
        var publisher = new CombatFramePublisher(source, new TargetMemory(), 8, 8, 8, 8);
        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedFrames);
        Assert.Equal(1, publisher.Diagnostics.SkippedSourceFault);
    }

    [Fact]
    public void EventBatchIsContinuousSortedAndDeduplicatesOnlySourceIdentity()
    {
        var source = new Source();
        source.Events.AddRange([
            new(Contracts.CombatEventKind.CastStarted, 7, 1, 20, 1, 2),
            new(Contracts.CombatEventKind.ActionEffect, 7, 1, 10, 1, 1),
            new(Contracts.CombatEventKind.ActionEffect, 7, 1, 10, 1, 1),
            new(Contracts.CombatEventKind.ActionEffect, 7, 1, 10, 1, 3)]);
        var publisher = new CombatFramePublisher(source, new TargetMemory(), eventCapacity: 8);
        long previousEnd = -1;
        publisher.TryPublish(frame =>
        {
            var batch = frame.Events;
            Assert.Equal(3, batch.Events.Length);
            Assert.Equal([1ul, 3ul, 2ul], batch.Events.Span.ToArray().Select(e => e.SourceSequence));
            Assert.Equal([Contracts.CombatEventKind.ActionEffect, Contracts.CombatEventKind.ActionEffect, Contracts.CombatEventKind.CastStarted], batch.Events.Span.ToArray().Select(e => e.Kind));
            previousEnd = batch.WindowEndMs;
        });
        source.NowMs++;
        source.Events.Clear();
        publisher.TryPublish(frame => { Assert.Equal(previousEnd, frame.Events.WindowStartMs); Assert.Equal(0, frame.Events.Events.Length); });
    }

    [Fact]
    public void EventLossPreservesPartialAndUnavailableStates()
    {
        var source = new Source { Loss = new(EventLossKind.Partial, "SequenceGap") };
        new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => Assert.Equal(EventLossKind.Partial, frame.Events.Loss.Kind));
        source.Loss = new(EventLossKind.Unavailable, "Disconnected");
        new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => Assert.Equal(EventLossKind.Unavailable, frame.Events.Loss.Kind));
    }

    [Fact]
    public void EventSequenceGapMarksTheUniqueBatchPartial()
    {
        var source = new Source();
        source.Events.AddRange([
            new(Contracts.CombatEventKind.ActionEffect, 7, 10, 10, 1, 1),
            new(Contracts.CombatEventKind.ActionEffect, 7, 10, 11, 1, 3)]);
        new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame =>
        {
            Assert.Equal(EventLossKind.Partial, frame.Events.Loss.Kind);
            Assert.Equal("SequenceGap", frame.Events.Loss.Reason);
        });
    }

    [Fact]
    public void MemoryUsesObjectIdentityRecoversAndNeverSubstitutesByDataId()
    {
        var memory = new TargetMemory();
        var selected = Entity(10, 99, Contracts.CombatEntityCategory.Hostile);
        memory.ObserveSelection(selected, 4, 1, 1);
        var source = new Source { Memory = memory };
        source.Entities.Add(Entity(11, 99, Contracts.CombatEntityCategory.Hostile));
        Publish(source, memory, frame => Assert.Equal(ContractErrorCode.TargetMissing, ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.LastSelectedHostile).ErrorCode));
        source.Entities.Clear(); source.Entities.Add(selected);
        Publish(source, memory, frame => Assert.Equal(10ul, ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.LastSelectedHostile).Target!.Value.ObjectId));
        Assert.Equal(10ul, memory.Snapshot.Hostile!.Value.ObjectId);
    }

    [Fact]
    public void PartySelectionUpdatesPartyAndFriendlyAndSessionChangeInvalidatesAll()
    {
        var memory = new TargetMemory(); memory.ObserveSelection(Entity(5, 5, Contracts.CombatEntityCategory.PartyMember), 1, 2, 3);
        Assert.Equal(5ul, memory.Snapshot.PartyMember!.Value.ObjectId); Assert.Equal(5ul, memory.Snapshot.Friendly!.Value.ObjectId);
        memory.EnsureSession(2, 4); Assert.Equal(default, memory.Snapshot);
    }

    [Fact]
    public void PartyMemoryRequiresCurrentPartyMembership()
    {
        var memory = new TargetMemory();
        memory.ObserveSelection(Entity(5, 5, Contracts.CombatEntityCategory.PartyMember), 1, 1, 1);
        var source = new Source();
        source.Entities.Add(Entity(5, 5, Contracts.CombatEntityCategory.PartyMember));

        Publish(source, memory, frame =>
            Assert.Equal(ContractErrorCode.TargetUnavailable, ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.LastSelectedPartyMember).ErrorCode));

        source.Party.Add(new Contracts.PartyMemberSnapshot(1, 5, null, null, null, null, null, null, null));
        Publish(source, memory, frame =>
            Assert.Equal(5ul, ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.LastSelectedPartyMember).Target!.Value.ObjectId));
    }

    [Fact]
    public void PartySlotResolutionFreezesOccupantAndLiveValidationDoesNotReselect()
    {
        var source = new Source(); source.Entities.Add(Entity(20, 1, Contracts.CombatEntityCategory.PartyMember)); source.Party.Add(new(2, 20, null, null, null, null, null, null, null));
        ResolvedActionTarget frozen = default;
        Publish(source, new TargetMemory(), frame => frozen = ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.ForPartySlot(2)).Target!.Value);
        source.Entities.Clear(); source.Entities.Add(Entity(21, 1, Contracts.CombatEntityCategory.PartyMember)); source.Party[0] = new(2, 21, null, null, null, null, null, null, null);
        Assert.Equal(20ul, frozen.ObjectId);
        Assert.DoesNotContain(source.Entities, e => e.ObjectId == frozen.ObjectId && e.IsTargetable == true);
    }

    [Fact]
    public void CurrentTargetResolvesOnceAndDistinguishesMissingFromUnavailable()
    {
        var source = new Source { CurrentTargetReadable = true, CurrentTargetObjectId = 20 };
        source.Entities.Add(Entity(20, 1, Contracts.CombatEntityCategory.Hostile));
        ResolvedActionTarget frozen = default;
        Publish(source, new TargetMemory(), frame => frozen = ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.CurrentTarget).Target!.Value);
        source.CurrentTargetObjectId = 21;
        source.Entities.Clear();
        source.Entities.Add(Entity(21, 1, Contracts.CombatEntityCategory.Hostile));
        Assert.Equal(20ul, frozen.ObjectId);

        // 无当前目标（ObjectId null）与目标不在实体表中都以 TargetMissing 表达；不再有"来源不可用"分支。
        source.CurrentTargetObjectId = null;
        Publish(source, new TargetMemory(), frame => Assert.Equal(ContractErrorCode.TargetMissing, ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.CurrentTarget).ErrorCode));
        source.CurrentTargetReadable = false;
        Publish(source, new TargetMemory(), frame => Assert.Equal(ContractErrorCode.TargetMissing, ActionTargetResolver.Resolve(frame, Contracts.ActionTarget.CurrentTarget).ErrorCode));
    }

    [Fact]
    public void ContractsGeometryCoversInvalidValuesAndStableOrdering()
    {
        Assert.True(ContractGeometry.IsFinite(new Vector3(1, 2, 3)));
        Assert.False(ContractGeometry.IsFinite(new Vector3(float.NaN, 0, 0)));
        Assert.False(ContractGeometry.TryNormalizeRadians(float.NaN, out _));
        Assert.True(ContractGeometry.TryNormalizeRadians(MathF.PI, out var angle));
        Assert.Equal(-MathF.PI, angle);
        Assert.Throws<ArgumentOutOfRangeException>(() => AEAssist4.CombatRoutine.Contracts.ActionTarget.ForObjectId(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AEAssist4.CombatRoutine.Contracts.ActionTarget.ForLocation(new(float.NaN, 0, 0)));

        ContractEntity[] entities = [ContractEntity(9), ContractEntity(2), ContractEntity(5)];
        Assert.Equal([2ul, 5ul, 9ul], ContractGeometry.StableHits(entities, static _ => true).Select(entity => entity.ObjectId));
    }

    [Fact]
    public void GeometryAngleHelpersUseGameConvention()
    {
        // Direction 与朝向一一对应：0 是 +Z，π/2 是 +X。
        // 按分量比而不是整向量相等——cos(π/2) 在浮点下是 -4.4e-8 而不是精确的 0。
        AssertVector(new(0, 0, 1), ContractGeometry.Direction(0));
        AssertVector(new(1, 0, 0), ContractGeometry.Direction(MathF.PI / 2));

        // TryBearing 是 Direction 的逆：它算出来的角喂回 Direction 应当指回原点->目标的方向。
        Assert.True(ContractGeometry.TryBearing(Vector3.Zero, new(0, 0, 5), out var ahead));
        Assert.Equal(0, ahead, 4);
        Assert.True(ContractGeometry.TryBearing(Vector3.Zero, new(5, 0, 0), out var right));
        Assert.Equal(MathF.PI / 2, right, 4);

        // 两点重合时方位没有意义——报 false，不假装是 0。
        Assert.False(ContractGeometry.TryBearing(new(3, 0, 3), new(3, 9, 3), out _));
        Assert.False(ContractGeometry.TryBearing(Vector3.Zero, new(float.NaN, 0, 0), out _));
    }

    [Fact]
    public void GeometryShortestTurnTakesTheShortWayAround()
    {
        Assert.True(ContractGeometry.TryShortestTurn(0, MathF.PI / 2, out var quarter));
        Assert.Equal(MathF.PI / 2, quarter, 4);

        // 3π/2 换算成最短的一边是 -π/2，不是 +3π/2。
        Assert.True(ContractGeometry.TryShortestTurn(0, MathF.PI * 1.5f, out var threeQuarter));
        Assert.Equal(-MathF.PI / 2, threeQuarter, 4);

        // 转过去再转回来应当抵消。
        Assert.True(ContractGeometry.TryShortestTurn(MathF.PI / 4, 0, out var back));
        Assert.Equal(-MathF.PI / 4, back, 4);

        Assert.False(ContractGeometry.TryShortestTurn(float.NaN, 0, out _));
    }

    [Fact]
    public void GeometryRangeDistanceIsSignedAndWrapsAcrossPi()
    {
        // 区间内（含两端）距离为 0。
        Assert.True(ContractGeometry.TryDistanceToRange(MathF.PI / 4, 0, MathF.PI / 2, out var inside));
        Assert.Equal(0, inside, 4);
        Assert.True(ContractGeometry.TryDistanceToRange(MathF.PI / 2, 0, MathF.PI / 2, out var onEdge));
        Assert.Equal(0, onEdge, 4);

        // 越过 max 记负，停在 min 之前记正——都取更近的那一侧。
        Assert.True(ContractGeometry.TryDistanceToRange((MathF.PI / 2) + 0.1f, 0, MathF.PI / 2, out var pastMax));
        Assert.Equal(-0.1f, pastMax, 4);
        Assert.True(ContractGeometry.TryDistanceToRange(-0.1f, 0, MathF.PI / 2, out var beforeMin));
        Assert.Equal(0.1f, beforeMin, 4);

        // 跨 ±π 的区间同样成立：从 3π/4 增角扫 π/2 会绕到 -3π/4，π 落在里面。
        Assert.True(ContractGeometry.TryDistanceToRange(MathF.PI, MathF.PI * 0.75f, -MathF.PI * 0.75f, out var wrapped));
        Assert.Equal(0, wrapped, 4);

        // 最近合法角度：区间内原样返回，区间外贴到较近的那一端。
        Assert.True(ContractGeometry.TryClosestInRange(MathF.PI / 4, 0, MathF.PI / 2, out var nearestInside));
        Assert.Equal(MathF.PI / 4, nearestInside, 4);
        Assert.True(ContractGeometry.TryClosestInRange((MathF.PI / 2) + 0.1f, 0, MathF.PI / 2, out var nearestMax));
        Assert.Equal(MathF.PI / 2, nearestMax, 4);
        Assert.True(ContractGeometry.TryClosestInRange(-0.1f, 0, MathF.PI / 2, out var nearestMin));
        Assert.Equal(0, nearestMin, 4);
    }

    private static void AssertVector(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(expected.X, actual.X, 4);
        Assert.Equal(expected.Y, actual.Y, 4);
        Assert.Equal(expected.Z, actual.Z, 4);
    }

    private static ContractEntity ContractEntity(ulong objectId) => new(objectId, 0, AEAssist4.CombatRoutine.Contracts.CombatEntityCategory.Hostile, Vector3.Zero, 0, 0, false, false, null, null, true, true, false, true, 1, 1, 0, 0, null);

    [Fact]
    public void StablePublisherAndReaderAllocateZeroBytes()
    {
        var source=new Source(); source.Entities.Add(Entity(1,1,Contracts.CombatEntityCategory.Hostile)); var publisher=new CombatFramePublisher(source,new TargetMemory(),8,8,8,8);
        static void Read(CombatFrame frame) { _ = frame.Header.SampledAtMs; _ = frame.Entities.Span[0].ObjectId; }
        for(var i=0;i<20;i++) publisher.TryPublish(Read);

        // `GC.GetAllocatedBytesForCurrentThread()` 受并行测试与分层 JIT 噪声影响，取多轮最小值验证热路径零分配。
        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) publisher.TryPublish(Read);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, minAllocated);
    }

    [Fact]
    public void CapacityOverflowSkipsTheWholeFrameAndCountsDiagnostic()
    {
        var source = new Source();
        source.Entities.AddRange([Entity(1, 1, Contracts.CombatEntityCategory.Hostile), Entity(2, 2, Contracts.CombatEntityCategory.Hostile), Entity(3, 3, Contracts.CombatEntityCategory.Hostile)]);
        source.ReportTotalCounts = true;
        var publisher = new CombatFramePublisher(source, new TargetMemory(), entityCapacity: 2);
        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedCapacityOverflow);
    }

    [Fact]
    public void UserTargetObservationIsTheOnlyPublisherMemoryOrigin()
    {
        var source = new Source();
        var memory = new TargetMemory();
        var publisher = new CombatFramePublisher(source, memory);
        source.Observation = new(TargetObservationOrigin.Programmatic, 10, Contracts.CombatEntityCategory.Hostile, 1);
        publisher.TryPublish(frame => Assert.Null(frame.TargetMemory.Hostile));
        source.Observation = new(TargetObservationOrigin.User, 10, Contracts.CombatEntityCategory.Hostile, 2);
        publisher.TryPublish(frame => Assert.Equal(10ul, frame.TargetMemory.Hostile?.ObjectId));
        source.Observation = new(TargetObservationOrigin.Clear, 0, null, 3);
        publisher.TryPublish(frame => Assert.Equal(10ul, frame.TargetMemory.Hostile?.ObjectId));
        source.RuntimeSessionId++;
        source.Observation = null;
        publisher.TryPublish(frame => Assert.Null(frame.TargetMemory.Hostile));
    }

    [Fact]
    public void ActionStateSamplingReceivesOnlySortedUniqueDeclarations()
    {
        var source = new Source();
        new CombatFramePublisher(source, new TargetMemory(), declaredActions: [new(new("30"), 30, 0, 0, false), new(new("10"), 10, 0, 0, false), new(new("30"), 30, 0, 0, false)]).TryPublish(frame =>
        {
            Assert.Equal([10u, 30u], source.LastDeclaredActionIds);
            Assert.Equal([10u, 30u], frame.ActionStates.Span.ToArray().Select(state => state.CanonicalId));
        });
    }

    [Fact]
    public void SamplerConfigurationIsGenerationConsistentOnFirstFrame()
    {
        var source = new Source();
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        var generation = publisher.ConfigureActions([new(new("new"), 20, 0, 1, true)]);

        publisher.TryPublish(frame =>
        {
            Assert.Equal(generation, frame.Header.SamplerGeneration);
            var action = Assert.Single(frame.ActionStates.ToArray());
            Assert.Equal("new", action.ActionKey.Value);
            Assert.Equal(120u, action.ResolvedId);
        });
    }

    [Fact]
    public void FailedActionSamplerSkipsTheFrame()
    {
        var source = new Source { FailActions = true };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        publisher.ConfigureActions([new(new("action"), 20, 0, 1, false)]);
        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedActionSamplerFault);
    }

    [Fact]
    public void ReadableNoCurrentTargetAndEmptyCollectionsArePublishedAsEmpty()
    {
        var source = new Source { CurrentTargetReadable = true };
        new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame =>
        {
            Assert.Null(frame.CurrentTarget.ObjectId);
            Assert.Empty(frame.Entities.ToArray());
        });
        // 来源故障仍然跳帧：可读的"空"与故障不是一回事，但后者现在表现为整帧缺失。
        source.FailEntities = true;
        var invoked = false;
        Assert.False(new CombatFramePublisher(source, new TargetMemory()).TryPublish(_ => invoked = true));
        Assert.False(invoked);
    }

    // ── 量谱分区：取值异常只报不拦，结构非法只丢量谱分区 ──
    // 官方 Job Guide 记 Army's Paeon 诗心上限为 4（曾因误判 <=3 导致诗心到 4 时整帧跳过）。
    // 因此数值超界只做异常计数并照原样发布，结构不合法仅丢弃量谱分区而不丢整帧。
    [Theory]
    [InlineData(4, 0)]        // Army's Paeon 的合法满层——事故现场那个值
    [InlineData(255, 0)]      // 来源结构变了时的垃圾读数
    [InlineData(0, 101)]
    [InlineData(255, 255)]
    public void BardGaugeFieldValuesArePublishedExactlyAsRead(byte repertoire, byte soulVoice)
    {
        var gauge = new Contracts.BardGauge(Contracts.BardSong.ArmysPaeon, 20_000, repertoire, soulVoice,
            Contracts.BardCoda.Army, Contracts.BardCoda.None, Contracts.BardCoda.None);
        var source = new Source { Gauge = new(Contracts.JobGaugeKind.Bard, 1, gauge) };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        CombatFrame published = default;

        Assert.True(publisher.TryPublish(frame => published = frame));
        Assert.Equal(gauge, published.JobGauge?.Bard);
        Assert.Equal(0L, publisher.Diagnostics.SkippedFrames);
        Assert.Equal(0L, publisher.Diagnostics.DroppedInvalidGauge);
    }

    // 诗人量谱超过内置上界时只做诊断，不拦截帧。
    [Fact]
    public void GaugeReadingsBeyondKnownContentBoundsAreReportedWithoutGating()
    {
        var source = new Source
        {
            Gauge = new(Contracts.JobGaugeKind.Bard, 1, new(Contracts.BardSong.ArmysPaeon, 20_000, 5, 101,
                Contracts.BardCoda.Army, Contracts.BardCoda.None, Contracts.BardCoda.None))
        };
        var publisher = new CombatFramePublisher(source, new TargetMemory());

        Assert.True(publisher.TryPublish(_ => { }));
        Assert.Equal(2L, publisher.Diagnostics.GaugeAnomalies);                             // 两个字段各算一次
        Assert.Equal("SoulVoice", publisher.Diagnostics.GaugeAnomaly);                      // 同时离谱时记最后看过的那个
        Assert.Equal(101, publisher.Diagnostics.GaugeAnomalyValue);
        Assert.Equal(0L, publisher.Diagnostics.SkippedFrames);
    }

    [Fact]
    public void GaugeReadingsAtTheBardBoundsAreAccepted()
    {
        var source = new Source
        {
            Gauge = new(Contracts.JobGaugeKind.Bard, 1, new(Contracts.BardSong.ArmysPaeon, 20_000, 4, 100,
                Contracts.BardCoda.Army, Contracts.BardCoda.None, Contracts.BardCoda.None))
        };
        var publisher = new CombatFramePublisher(source, new TargetMemory());

        Assert.True(publisher.TryPublish(_ => { }));
        Assert.Equal(0L, publisher.Diagnostics.GaugeAnomalies);
        Assert.Null(publisher.Diagnostics.GaugeAnomaly);
    }

    // 结构不合法（版本 / 种类 / 槽位）只丢量谱分区：帧照发、载荷缺失、不计跳帧。
    // "这一项事实不可用"与"整帧不可信"是两件事——spec 对"量谱读不到"本来就是这么定的。
    [Fact]
    public void AnUnknownGaugeSchemaVersionDropsOnlyThePartition() => AssertGaugePartitionDropped(
        new(Contracts.JobGaugeKind.Bard, 2, new(Contracts.BardSong.None, 0, 0, 0, Contracts.BardCoda.None, Contracts.BardCoda.None, Contracts.BardCoda.None)),
        GaugeDropReason.SchemaVersion);

    [Fact]
    public void AnUndefinedGaugeKindDropsOnlyThePartition() => AssertGaugePartitionDropped(
        new((Contracts.JobGaugeKind)200, 1, null),
        GaugeDropReason.UndefinedKind);

    // 载荷的种类必须与它填了内容的那个槽位一致。拿别的职业的数据充数是来源拼错了，丢这一项。
    [Fact]
    public void AGaugeKindThatDoesNotMatchItsFilledSlotDropsOnlyThePartition() => AssertGaugePartitionDropped(
        new(Contracts.JobGaugeKind.Dancer, 1, BardGaugeAllZero),
        GaugeDropReason.SlotMismatch);

    // 每份载荷只能有一个槽位且与种类一致；两个槽位须均赋非空真值（`= default` 为 null）。
    [Fact]
    public void AGaugeWithMoreThanOneFilledSlotDropsOnlyThePartition() => AssertGaugePartitionDropped(
        new(Contracts.JobGaugeKind.Dancer, 1, BardGaugeAllZero) { Dancer = new Contracts.DancerGauge(50, 4, 1, true, 15_999) },
        GaugeDropReason.MultipleSlots);

    // 联合体载荷同时填两个槽位后若只清空后写入的槽位，旧活跃槽位指针失效，发布器须按 SlotMismatch 丢弃；
    // 若清空先写入的槽位，则后写入的活跃槽位保持有效并正常发布。
    [Fact]
    public void AGaugeWithTwoSlotsClearedOnSecondSlotDropsAsSlotMismatchWhileClearingFirstPublishes()
    {
        var warriorGauge = new Contracts.WarriorGauge(70);
        var multi = new Contracts.JobGaugePayload(Contracts.JobGaugeKind.Warrior, 1, BardGaugeAllZero)
        {
            Warrior = warriorGauge
        };

        var clearedSecond = multi with { Warrior = null };
        Assert.Null(clearedSecond.Warrior);
        Assert.Null(clearedSecond.Bard);
        AssertGaugePartitionDropped(clearedSecond, GaugeDropReason.SlotMismatch);

        var clearedFirst = multi with { Bard = null };
        Assert.Equal(warriorGauge, clearedFirst.Warrior);
        Assert.Null(clearedFirst.Bard);
        var source = new Source { Gauge = clearedFirst };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        CombatFrame published = default;
        Assert.True(publisher.TryPublish(frame => published = frame));
        Assert.Equal(Contracts.JobGaugeKind.Warrior, published.JobGauge?.Kind);
        Assert.Equal(warriorGauge, published.JobGauge?.Warrior);
    }

    // 青魔在游戏侧根本没有量谱分区，所以这个种类永远不该出现在载荷里——它的槽位无从填起。
    [Fact]
    public void TheBlueMageGaugeKindDropsOnlyThePartition() => AssertGaugePartitionDropped(
        new(Contracts.JobGaugeKind.BlueMage, 1, null),
        GaugeDropReason.SlotMismatch);

    // "另一个职业的那份数据"：拿它去填一个与载荷种类对不上的槽位。
    private static Contracts.BardGauge BardGaugeAllZero =>
        new(Contracts.BardSong.None, 0, 0, 0, Contracts.BardCoda.None, Contracts.BardCoda.None, Contracts.BardCoda.None);

    private static void AssertGaugePartitionDropped(Contracts.JobGaugePayload payload, GaugeDropReason reason)    {
        var source = new Source { Gauge = payload };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        CombatFrame published = default;

        Assert.True(publisher.TryPublish(frame => published = frame));
        Assert.Null(published.JobGauge);
        Assert.Equal(1L, publisher.Diagnostics.DroppedInvalidGauge);
        Assert.Equal(reason, publisher.Diagnostics.GaugeDrop);
        Assert.Equal(0L, publisher.Diagnostics.SkippedFrames);
    }

    [Fact]
    public void UnsupportedJobGaugePublishesNullPayloadInsteadOfSkipping()
    {
        var source = new Source { GaugeReadable = false };
        new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => Assert.False(frame.JobGauge.HasValue));
    }

    // 非诗人量谱走的是同一条发布路径：装得上，帧上读得到。
    [Fact]
    public void AnotherJobsGaugePublishesAndIsReadableOnTheFrame()
    {
        var gauge = new Contracts.DancerGauge(50, 4, 1, true, 15_999);
        var source = new Source { Gauge = new(Contracts.JobGaugeKind.Dancer, 1, null) { Dancer = gauge } };
        CombatFrame published = default;
        Assert.True(new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame => published = frame));
        Assert.Equal(Contracts.JobGaugeKind.Dancer, published.JobGauge?.Kind);
        Assert.Equal(gauge, published.JobGauge?.Dancer);
    }

    [Fact]
    public void MissingPlayerSkipsTheWholeFrame()
    {
        var source = new Source { Player = null };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedNoPlayer);
    }

    [Fact]
    public void StatusCopiesWithSameIdentityRemainSourceDistinct()
    {
        var source = new Source();
        source.Statuses.AddRange([new(9, 1200, 1, 5000, 1), new(9, 1200, 2, 4000, 1)]);
        new CombatFramePublisher(source, new TargetMemory()).TryPublish(frame =>
            Assert.Equal([1ul, 2ul], frame.Statuses.Span.ToArray().Select(status => status.SourceObjectId!.Value)));
    }

    [Fact]
    public void TornGenerationSkipsTheWholeFrame()
    {
        var source = new Source { TearDuringActions = true };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        publisher.ConfigureActions([new(new("action"), 20, 0, 1, false)]);
        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedGenerationSkew);
    }

    [Fact]
    public void BorrowedFrameBufferIsOverwrittenOnlyAfterCallbackLifetime()
    {
        var source = new Source();
        source.Entities.Add(Entity(1, 1, Contracts.CombatEntityCategory.Hostile));
        var publisher = new CombatFramePublisher(source, new TargetMemory(), entityCapacity: 1);
        ReadOnlyMemory<EntitySnapshot> borrowed = default;
        publisher.TryPublish(frame => { borrowed = frame.Entities; Assert.Equal(1ul, borrowed.Span[0].ObjectId); });
        source.Entities[0] = Entity(2, 2, Contracts.CombatEntityCategory.Hostile);
        publisher.TryPublish(frame => Assert.Equal(2ul, frame.Entities.Span[0].ObjectId));
        source.Entities[0] = Entity(3, 3, Contracts.CombatEntityCategory.Hostile);
        publisher.TryPublish(_ => { });
        Assert.Equal(3ul, borrowed.Span[0].ObjectId);
    }

    // 敌对列表分区：来源不支持时报 Unavailable（读不到 ≠ 空），来源故障时整帧跳过，绝不发"0 个敌人"。
    [Fact]
    public void EnemyListPartitionReportsAvailabilityAndSkipsTheFrameWhenItFaults()
    {
        var source = new Source();
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        Assert.True(publisher.TryPublish(frame => Assert.False(frame.EnemyList.IsAvailable)));

        source.EnemyListReported = true;
        source.EnemyList.Add(new(9, 10));
        source.EnemyList.Add(new(7, 20));
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(frame.EnemyList.IsAvailable);
            Assert.Equal(2, frame.EnemyList.Entries.Length);
            Assert.True(frame.EnemyList.Contains(9));
            Assert.False(frame.EnemyList.Contains(8));
        }));

        source.FailEnemyList = true;
        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedEnemyListFault);
    }

    // 视线拒绝记忆随帧发布，并在 TTL 到期后自然消失。
    [Fact]
    public void BlockedTargetsArePublishedUntilTheyExpire()
    {
        var source = new Source();
        var rejections = new TargetRejectionMemory();
        var publisher = new CombatFramePublisher(source, new TargetMemory(), rejections: rejections);
        rejections.Observe(9, source.NowMs);
        Assert.True(publisher.TryPublish(frame => Assert.Equal(9ul, Assert.Single(frame.BlockedTargets.ToArray()).ObjectId)));

        source.NowMs += TargetRejectionMemory.TtlMs + 1;
        Assert.True(publisher.TryPublish(frame => Assert.Empty(frame.BlockedTargets.ToArray())));
    }

    private static ContractEntity Entity(ulong id,uint dataId,Contracts.CombatEntityCategory category,float x=0)=>new(id,dataId,category,new(x,0,0),0,0,null,null,null,null,true,null,false,null,null,null,null,null,null);
    private static void Publish(Source source,TargetMemory memory,Action<CombatFrame> callback)=>Assert.True(new CombatFramePublisher(source,memory,8,8,8,8).TryPublish(callback));

    private sealed class Source : ICombatFrameSnapshotSource
    {
        public long NowMs=100; public long Generation; public bool FailEntities; public bool FailActions; public bool CurrentTargetReadable; public ulong? CurrentTargetObjectId; public bool TearDuringActions; public bool ReportTotalCounts; public ulong RuntimeSessionId=1; public EventLoss Loss=new(EventLossKind.Complete,null); public TargetMemory? Memory; public UserTargetObservation? Observation; public uint[] LastDeclaredActionIds=[]; public bool GaugeReadable=true; public Contracts.JobGaugePayload? Gauge= new(Contracts.JobGaugeKind.Bard, 1, new(Contracts.BardSong.None, 0, 0, 1, Contracts.BardCoda.None, Contracts.BardCoda.None, Contracts.BardCoda.None)); public Contracts.PlayerSnapshot? Player = new(1, null, null, Vector3.Zero, 0, 100, 100, null, null);
        public readonly List<EntitySnapshot> Entities=[]; public readonly List<PartyMemberSnapshot> Party=[]; public readonly List<StatusSnapshot> Statuses=[]; public readonly List<CombatEvent> Events=[];
        public long MonotonicTimeMs=>NowMs;
        public long SnapshotGeneration=>Generation;
        public CombatFrameHeader ReadHeader(long sampledAtMs)=>new(sampledAtMs,1,RuntimeSessionId);
        public PlayerSnapshot? ReadPlayer()=>Player;
        public bool TryCopyEntities(Span<EntitySnapshot> d,out int count){count=Entities.Count;if(FailEntities)return false;for(var i=0;i<Math.Min(count,d.Length);i++)d[i]=Entities[i];return true;}
        public bool TryCopyParty(Span<PartyMemberSnapshot> d,out int count){count=Party.Count;for(var i=0;i<Math.Min(count,d.Length);i++)d[i]=Party[i];return true;}
        public bool TryCopyStatuses(Span<StatusSnapshot> d,out int count){count=Statuses.Count;for(var i=0;i<Math.Min(count,d.Length);i++)d[i]=Statuses[i];return true;}
        public int CopyEvents(long start,long end,Span<CombatEvent>d,out EventLoss loss){loss=Loss;for(var i=0;i<Math.Min(Events.Count,d.Length);i++)d[i]=Events[i];return Events.Count;}
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target){target=new(CurrentTargetObjectId);return CurrentTargetReadable;}
        public bool TryReadGauge(out JobGaugePayload gauge){if(!GaugeReadable||Gauge is not { } value){gauge=default;return false;}gauge=value;return true;}
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries,Span<ActionStateSnapshot>d,out int count){if(TearDuringActions)Generation++;if(FailActions){count=0;return false;}LastDeclaredActionIds=entries.ToArray().Select(x=>x.CanonicalId).ToArray();count=entries.Length;for(var i=0;i<count;i++)d[i]=new(entries[i].Key,Availability.Available,entries[i].CanonicalId,entries[i].RequiresReplacementResolution?entries[i].CanonicalId+100:entries[i].CanonicalId,true,true,1000,0,1,1,0,0,0,0,25,(Contracts.ActionTargetCompatibility)entries[i].TargetCompatibility);return true;}
        public bool TryReadUserTargetObservation(out UserTargetObservation observation){if(Observation is not { } value){observation=default;return false;}observation=value;Observation=null;return true;}
        public bool EnemyListReported; public bool FailEnemyList; public readonly List<EnemyListEntry> EnemyList=[];
        public bool SupportsEnemyList=>EnemyListReported;
        public bool TryCopyEnemyList(Span<EnemyListEntry> d,out int count){count=EnemyList.Count;if(FailEnemyList)return false;for(var i=0;i<Math.Min(count,d.Length);i++)d[i]=EnemyList[i];return true;}
    }
}
