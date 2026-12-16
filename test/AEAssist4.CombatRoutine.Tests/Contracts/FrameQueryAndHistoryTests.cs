using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 帧执行历史与终态覆盖查询（<see cref="RecentActionUse"/> 与 <see cref="FrameQuery"/>）的语义及零分配回归测试。
/// </summary>
public sealed class FrameQueryAndHistoryTests
{
    [Fact]
    public void RecentlyUsedActionAndRecentActionUseFindRespectTerminalStateOverride()
    {
        var key = new ActionCatalogKey("test.fire");

        // Submitted (seq 1) 被后续 Rejected (seq 2) 覆盖：Submitted 清除，RecentlyUsedAction 返回 false。
        var rejectedHistory = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
                Entry(2, key, 100, occurredAtMs: 120, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted)
            },
            CutoffMs: 0);
        var rejectedUse = RecentActionUse.Find(rejectedHistory, key, sinceMs: 50);
        Assert.Null(rejectedUse.Submitted);
        Assert.Null(rejectedUse.Confirmed);
        var rejectedFrame = default(CombatFrame) with
        {
            Header = new(150, 1, 1),
            ExecutionHistory = rejectedHistory
        };
        Assert.False(FrameQuery.RecentlyUsedAction(in rejectedFrame, key, windowMs: 100));

        // Confirmed (seq 2) 被后续 TimedOut (seq 3) / Cancelled (seq 4) 覆盖：RecentlyUsedAction 不得视为活跃命中。
        var timedOutHistory = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
                Entry(2, key, 100, occurredAtMs: 110, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect),
                Entry(3, key, 100, occurredAtMs: 130, ExecutionHistoryState.TimedOut, ExecutionEvidenceKind.HostTimeout)
            },
            CutoffMs: 0);
        var timedOutFrame = default(CombatFrame) with
        {
            Header = new(150, 1, 1),
            ExecutionHistory = timedOutHistory
        };
        Assert.False(FrameQuery.RecentlyUsedAction(in timedOutFrame, key, windowMs: 100));

        var cancelledHistory = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect),
                Entry(2, key, 100, occurredAtMs: 140, ExecutionHistoryState.Cancelled, ExecutionEvidenceKind.HostCancellation)
            },
            CutoffMs: 0);
        var cancelledFrame = default(CombatFrame) with
        {
            Header = new(150, 1, 1),
            ExecutionHistory = cancelledHistory
        };
        Assert.False(FrameQuery.RecentlyUsedAction(in cancelledFrame, key, windowMs: 100));

        // 较早被拒 (seq 1)，之后重新提交/确认 (seq 2)：新记录仍为活跃命中。
        var retriedHistory = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted),
                Entry(2, key, 100, occurredAtMs: 140, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
            },
            CutoffMs: 0);
        var found = RecentActionUse.Find(retriedHistory, key, sinceMs: 50);
        Assert.NotNull(found.Confirmed);
        Assert.Equal(2L, found.Confirmed!.Value.Sequence);
        var retriedFrame = default(CombatFrame) with
        {
            Header = new(150, 1, 1),
            ExecutionHistory = retriedHistory
        };
        Assert.True(FrameQuery.RecentlyUsedAction(in retriedFrame, key, windowMs: 100));
    }

    [Fact]
    public void HasRecentActiveActionFiltersByTargetWindowAndTerminalState()
    {
        var key = new ActionCatalogKey("test.regen");
        var history = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 16532, occurredAtMs: 1_000, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect, targetId: 10UL),
                Entry(2, key, 16532, occurredAtMs: 1_100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, targetId: 20UL),
                Entry(3, key, 16532, occurredAtMs: 1_120, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted, targetId: 20UL)
            },
            CutoffMs: 0);
        var frame = default(CombatFrame) with
        {
            Header = new(1_200, 1, 1),
            ExecutionHistory = history
        };

        Assert.True(FrameQuery.HasRecentActiveAction(in frame, key, windowMs: 300, targetObjectId: 10UL));
        Assert.False(FrameQuery.HasRecentActiveAction(in frame, key, windowMs: 300, targetObjectId: 20UL));
        Assert.False(FrameQuery.HasRecentActiveAction(in frame, key, windowMs: 100, targetObjectId: 10UL));
    }

    [Fact]
    public void TryFindLatestActiveActionPicksHighestActiveSequenceAcrossKeysIgnoringSuperseded()
    {
        var keyA = new ActionCatalogKey("test.a");
        var keyB = new ActionCatalogKey("test.b");
        var keyC = new ActionCatalogKey("test.c");
        var history = new ExecutionHistory(
            new[]
            {
                Entry(1, keyA, 101, occurredAtMs: 900, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
                Entry(2, keyB, 102, occurredAtMs: 950, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect),
                Entry(3, keyA, 101, occurredAtMs: 980, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted)
            },
            CutoffMs: 0);
        var frame = default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            ExecutionHistory = history
        };

        ReadOnlySpan<ActionCatalogKey> keys = [keyA, keyB, keyC];
        Assert.True(FrameQuery.TryFindLatestActiveAction(in frame, keys, windowMs: 500, out var latest));
        Assert.Equal(2L, latest.Sequence);
        Assert.Equal(keyB, latest.ActionKey);

        // 若各键最终全部为终态失败，则返回 false 且 out 为 default。
        var allFailedFrame = frame with
        {
            ExecutionHistory = new ExecutionHistory(
                history.Entries.ToArray().Append(Entry(4, keyB, 102, occurredAtMs: 990, ExecutionHistoryState.Cancelled, ExecutionEvidenceKind.HostCancellation)).ToArray(),
                CutoffMs: 0)
        };
        Assert.False(FrameQuery.TryFindLatestActiveAction(in allFailedFrame, keys, windowMs: 500, out var none));
        Assert.Equal(default, none);
    }

    [Fact]
    public void HasActiveActionSinceChecksActualIdsAfterSequenceAndTerminalState()
    {
        var key = new ActionCatalogKey("test.combo");
        var history = new ExecutionHistory(
            new[]
            {
                Entry(4, key, 2001, occurredAtMs: 900, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect),
                Entry(5, key, 2002, occurredAtMs: 950, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
                Entry(6, key, 2002, occurredAtMs: 960, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted),
                Entry(7, key, 2003, occurredAtMs: 980, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
            },
            CutoffMs: 0);
        var frame = default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            ExecutionHistory = history
        };

        ReadOnlySpan<uint> oldId = [2001u];
        ReadOnlySpan<uint> rejectedId = [2002u];
        ReadOnlySpan<uint> activeId = [2003u];
        Assert.False(FrameQuery.HasActiveActionSince(in frame, afterSequence: 4, oldId));
        Assert.True(FrameQuery.HasActiveActionSince(in frame, afterSequence: 3, oldId));
        Assert.False(FrameQuery.HasActiveActionSince(in frame, afterSequence: 4, rejectedId));
        Assert.True(FrameQuery.HasActiveActionSince(in frame, afterSequence: 4, activeId));
    }

    [Fact]
    public void FrameQueryActiveHelpersAreZeroAllocation()
    {
        var keyA = new ActionCatalogKey("test.a");
        var keyB = new ActionCatalogKey("test.b");
        var entries = new ExecutionHistoryEntry[16];
        for (var i = 0; i < entries.Length; i++)
        {
            entries[i] = Entry(
                sequence: i + 1,
                key: (i & 1) == 0 ? keyA : keyB,
                actualId: (uint)(100 + (i & 1)),
                occurredAtMs: 900 + i,
                state: i == 14 ? ExecutionHistoryState.Rejected : ExecutionHistoryState.Confirmed,
                evidence: i == 14 ? ExecutionEvidenceKind.RequestAccepted : ExecutionEvidenceKind.ActionEffect,
                targetId: 7UL);
        }
        var frame = default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            ExecutionHistory = new ExecutionHistory(entries, 0)
        };

        // 预热 JIT 与静态只读字段，随后断言热路径零堆分配。
        _ = FrameQuery.RecentlyUsedAction(in frame, keyA, 500);
        _ = FrameQuery.HasRecentActiveAction(in frame, keyB, 500, 7UL);
        ReadOnlySpan<ActionCatalogKey> keys = [keyA, keyB];
        _ = FrameQuery.TryFindLatestActiveAction(in frame, keys, 500, out _);
        ReadOnlySpan<uint> ids = [100u, 101u];
        _ = FrameQuery.HasActiveActionSince(in frame, 10, ids);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var r1 = FrameQuery.RecentlyUsedAction(in frame, keyA, 500);
        var r2 = FrameQuery.HasRecentActiveAction(in frame, keyB, 500, 7UL);
        var r3 = FrameQuery.TryFindLatestActiveAction(in frame, keys, 500, out _);
        var r4 = FrameQuery.HasActiveActionSince(in frame, 10, ids);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.False(r1);
        Assert.True(r2);
        Assert.True(r3);
        Assert.True(r4);
        Assert.Equal(0L, allocated);
    }

    private static ExecutionHistoryEntry Entry(
        long sequence,
        ActionCatalogKey key,
        uint actualId,
        long occurredAtMs,
        ExecutionHistoryState state,
        ExecutionEvidenceKind evidence = ExecutionEvidenceKind.RequestAccepted,
        ulong? targetId = 7UL) => new(
            Sequence: sequence,
            AttemptId: new AttemptId(1, sequence),
            RequestId: null,
            ActionKey: key,
            ActualId: actualId,
            ActorObjectId: 1UL,
            TargetObjectId: targetId,
            TargetLocationYalms: null,
            OccurredAtMs: occurredAtMs,
            State: state,
            Evidence: evidence);
}
