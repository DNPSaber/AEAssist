using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

using Xunit;
using C = AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Tests;

// 帧查询索引的差分测试：索引路径必须与手工构造帧的线扫路径结果完全一致。
public sealed class FrameIndexDifferentialTests
{
    [Fact]
    public void ActionLookupAgreesWithLinearScan()
    {
        var states = new[] { State("alpha", 10), State("beta", 20), State("gamma", 30) };
        var indexed = FrameWith(states: states);
        var plain = default(C.CombatFrame) with { ActionStates = states };

        foreach (var key in new[] { "alpha", "beta", "gamma", "missing" })
        {
            var expected = FrameQuery.Action(plain, new ActionCatalogKey(key));
            var actual = FrameQuery.Action(indexed, new ActionCatalogKey(key));
            Assert.Equal(expected?.CanonicalId, actual?.CanonicalId);
        }
    }

    [Fact]
    public void EmptyIndexFallsBackInsteadOfReportingNotFound()
    {
        // default 帧的索引为空。这时候必须退回线扫——把"没有索引"当成"查不到"，
        // 会让所有手工造帧的测试与任何还没装载 catalog 的帧全线误报动作不可用。
        var states = new[] { State("alpha", 10) };
        var frame = default(C.CombatFrame) with { ActionStates = states };
        Assert.True(frame.ActionIndex.IsEmpty);
        Assert.Equal(10u, FrameQuery.Action(frame, new ActionCatalogKey("alpha"))?.CanonicalId);
        Assert.Null(FrameQuery.Action(frame, new ActionCatalogKey("missing")));
    }

    [Fact]
    public void TargetResolutionFreezesTheFirstMatchingEntityWithAndWithoutAnIndex()
    {
        C.EntitySnapshot[] entities =
        [
            new() { ObjectId = 8, DataId = 101, IsTargetable = true, IsDead = false },
            new() { ObjectId = 8, DataId = 102, IsTargetable = false, IsDead = false },
            new() { ObjectId = 9, DataId = 103, IsTargetable = true, IsDead = true }
        ];
        var index = C.EntityIndex.Build(new int[C.EntityIndex.TableSize(entities.Length)], entities);
        var plain = new C.CombatFrame { Entities = entities };
        var indexed = plain with { EntityIndex = index };

        foreach (var frame in new[] { plain, indexed })
        {
            Assert.True(FrameQuery.TryFindEntity(in frame, 8, out var match));
            Assert.Equal(101u, match.DataId);
            var resolved = ActionTargetResolver.Resolve(in frame, C.ActionTarget.ForObjectId(8));
            Assert.Equal(101u, resolved.Target!.Value.FrozenDataId);
            Assert.Equal(C.ErrorCode.TargetUnavailable, ActionTargetResolver.Resolve(in frame, C.ActionTarget.ForObjectId(9)).ErrorCode);
            Assert.Equal(C.ErrorCode.TargetMissing, ActionTargetResolver.Resolve(in frame, C.ActionTarget.ForObjectId(10)).ErrorCode);
        }
    }

    [Fact]
    public void PopulatedIndexesDoNotFallBackToUnindexedEntriesOnMiss()
    {
        var indexed = State("alpha", 10);
        var frame = FrameWith(states: [indexed]) with
        {
            ActionStates = new[] { indexed, State("beta", 11) },
            Entities = new C.EntitySnapshot[] { new() { ObjectId = 8, DataId = 101, IsTargetable = true, IsDead = false } },
            EntityIndex = new C.EntityIndex(new int[4], 3)
        };

        Assert.Equal(indexed, FrameQuery.Action(in frame, new ActionCatalogKey("alpha")));
        Assert.Null(FrameQuery.Action(in frame, new ActionCatalogKey("beta")));
        Assert.False(FrameQuery.TryFindEntity(in frame, 8, out _));
        Assert.Equal(C.ErrorCode.TargetMissing, ActionTargetResolver.Resolve(in frame, C.ActionTarget.ForObjectId(8)).ErrorCode);
    }

    [Fact]
    public void StatusLookupAgreesWithLinearScanAcrossManyShapes()
    {
        // 随机形状的差分：条数、键的分布、重复键的排布都随机，两个路径逐对比较。
        // 固定种子——失败要能复现。
        var random = new Random(20260926);
        for (var round = 0; round < 200; round++)
        {
            var count = random.Next(0, 40);
            var statuses = new C.StatusSnapshot[count];
            for (var index = 0; index < count; index++)
            {
                statuses[index] = new C.StatusSnapshot(
                    (ulong)random.Next(1, 5),
                    (uint)random.Next(1, 4),
                    (ulong)random.Next(1, 5),
                    random.Next(0, 9_999),
                    1);
            }

            var indexed = FrameWith(statuses: statuses);
            // 参照帧必须带同样的 Player——OwnedStatusRemaining 比的是施加者，Player 没设的话
            // 线扫这边永远匹配不上，差分就变成在比"两个不同的输入"。
            var plain = default(C.CombatFrame) with { Player = Player, Statuses = statuses };

            for (ulong target = 1; target <= 5; target++)
            {
                for (uint statusId = 1; statusId <= 4; statusId++)
                {
                    var expected = FrameQuery.Status(plain, target, statusId);
                    var actual = FrameQuery.Status(indexed, target, statusId);
                    Assert.Equal(expected?.SourceObjectId, actual?.SourceObjectId);
                    Assert.Equal(expected?.RemainingMs, actual?.RemainingMs);
                    Assert.Equal(
                        FrameQuery.OwnedStatusRemaining(plain, target, statusId),
                        FrameQuery.OwnedStatusRemaining(indexed, target, statusId));
                }
            }
        }
    }

    [Fact]
    public void OwnedStatusIsFoundEvenWhenSomeoneElseAppliedItFirst()
    {
        // 同一个 (目标, 状态) 允许有多条（施加者不同），线扫会先撞到排在前面那条。
        // 施加者条件必须放进扫描里，否则"别人先挂上、自己后补"就会漏判成"我没有这个 buff"。
        var statuses = new[]
        {
            new C.StatusSnapshot(9, 1200, 2, 5_000, 1), // 别人施加的，排在前面
            new C.StatusSnapshot(9, 1200, PlayerObjectId, 4_000, 1) // 玩家自己施加的
        };

        Assert.Equal(4_000, FrameQuery.OwnedStatusRemaining(FrameWith(statuses: statuses), 9, 1200));
        // 线扫那条路同样要修好，两条路给同一个答案。
        var plain = default(C.CombatFrame) with { Player = Player, Statuses = statuses };
        Assert.Equal(4_000, FrameQuery.OwnedStatusRemaining(plain, 9, 1200));
    }

    [Fact]
    public void OwnedStatusReturnsNullWhenOnlyForeignSourceMatches()
    {
        var statuses = new[] { new C.StatusSnapshot(9, 1200, 2, 5_000, 1) };
        Assert.Null(FrameQuery.OwnedStatusRemaining(FrameWith(statuses: statuses), 9, 1200));
    }

    [Fact]
    public void FirstMatchKeepsTheSmallestSlotWhenRepeatedKeysShareABucket()
    {
        // 混入别的键，逼出开放寻址的探测；同键的首条必须仍是槽位最小的那条。
        var statuses = new[]
        {
            new C.StatusSnapshot(3, 7, 1, 111, 1),
            new C.StatusSnapshot(9, 1200, 1, 222, 1),
            new C.StatusSnapshot(3, 7, 2, 333, 1),
            new C.StatusSnapshot(9, 1200, 2, 444, 1)
        };
        var indexed = FrameWith(statuses: statuses);
        var plain = default(C.CombatFrame) with { Statuses = statuses };

        Assert.Equal(222, FrameQuery.Status(indexed, 9, 1200)?.RemainingMs);
        Assert.Equal(111, FrameQuery.Status(indexed, 3, 7)?.RemainingMs);
        Assert.Equal(FrameQuery.Status(plain, 9, 1200)?.RemainingMs, FrameQuery.Status(indexed, 9, 1200)?.RemainingMs);
        Assert.Equal(FrameQuery.Status(plain, 3, 7)?.RemainingMs, FrameQuery.Status(indexed, 3, 7)?.RemainingMs);
    }

    [Fact]
    public void ActionIndexSurvivesBufferRotationAndStatusIndexIsPerFrame()
    {
        // 调度器会跨帧持有 LastFrame 去查（比如热键与 timeline 派发用的是上一帧）。
        // 第二帧翻到另一块缓冲并重建状态索引，第一帧查出来的东西不能被它改掉。
        var source = new Source();
        source.Statuses.Add(new C.StatusSnapshot(9, 1200, 1, 5_000, 1));
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        publisher.ConfigureActions([new(new("alpha"), 10, 0, 0, false), new(new("beta"), 20, 0, 0, false)]);

        C.CombatFrame? first = null;
        Assert.True(publisher.TryPublish(frame => first = frame));

        // 第二帧内容不同：状态表换了、动作表也重采了。
        source.Statuses.Clear();
        source.Statuses.Add(new C.StatusSnapshot(7, 999, 1, 100, 1));
        source.NowMs += 33;
        Assert.True(publisher.TryPublish(_ => { }));

        var held = first!.Value;
        Assert.Equal(10u, FrameQuery.Action(held, new ActionCatalogKey("alpha"))?.CanonicalId);
        Assert.Equal(20u, FrameQuery.Action(held, new ActionCatalogKey("beta"))?.CanonicalId);
        Assert.Equal(5_000, FrameQuery.Status(held, 9, 1200)?.RemainingMs);
        // 第二帧才有的状态不该出现在第一帧里。
        Assert.Null(FrameQuery.Status(held, 7, 999));
    }

    [Fact]
    public void SamplerReturningEntriesOutOfDeclarationOrderSkipsTheFrame()
    {
        // 索引建立在来源按声明顺序回填的不变量上；顺序错位时跳帧并留诊断，避免静默误判。
        var source = new Source { ReverseActionOrder = true };
        var publisher = new CombatFramePublisher(source, new TargetMemory());
        publisher.ConfigureActions([new(new("alpha"), 10, 0, 0, false), new(new("beta"), 20, 0, 0, false)]);

        var invoked = false;
        Assert.False(publisher.TryPublish(_ => invoked = true));
        Assert.False(invoked);
        Assert.Equal(1, publisher.Diagnostics.SkippedActionSamplerFault);
    }

    private const ulong PlayerObjectId = 1;

    private static C.PlayerSnapshot Player => new(PlayerObjectId, null, null, null, null, null, null, null, null);

    private static C.ActionStateSnapshot State(string key, uint id) =>
        new(new(key), C.Availability.Available, id, id, true, true, null, null, null, null, null, null, null, null, null, ActionTargetCompatibility.Any);

    // 建一个带真索引的帧；索引的建法与宿主 publisher 里的完全一致。
    private static C.CombatFrame FrameWith(C.ActionStateSnapshot[]? states = null, C.StatusSnapshot[]? statuses = null)
    {
        states ??= [];
        statuses ??= [];
        var actionIndex = C.ActionStateIndex.Build(
            new int[C.ActionStateIndex.TableSize(states.Length)],
            states.Select(state => state.ActionKey.Value).ToArray());
        var statusIndex = C.StatusIndex.Build(
            new int[C.StatusIndex.TableSize(statuses.Length)],
            new int[statuses.Length],
            statuses);
        return default(C.CombatFrame) with
        {
            Player = Player,
            ActionStates = states,
            Statuses = statuses,
            ActionIndex = actionIndex,
            StatusIndex = statusIndex
        };
    }

    // 最小帧来源：只实现 publisher 真正会调的那几个成员，其余走接口默认实现。
    private sealed class Source : ICombatFrameSnapshotSource
    {
        public readonly List<C.StatusSnapshot> Statuses = [];
        public bool ReverseActionOrder;
        public long NowMs = 100;

        public long MonotonicTimeMs => NowMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        public PlayerSnapshot? ReadPlayer() => Player;

        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
        {
            count = Statuses.Count;
            for (var index = 0; index < Math.Min(count, destination.Length); index++)
                destination[index] = Statuses[index];
            return true;
        }

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new(EventLossKind.Complete, null);
            return 0;
        }

        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
        {
            count = entries.Length;
            for (var index = 0; index < count; index++)
            {
                var entry = ReverseActionOrder ? entries[count - 1 - index] : entries[index];
                destination[index] = new(entry.Key, C.Availability.Available, entry.CanonicalId, entry.CanonicalId, true, true, null, null, null, null, null, null, null, null, null, ActionTargetCompatibility.Any);
            }
            return true;
        }
    }
}
