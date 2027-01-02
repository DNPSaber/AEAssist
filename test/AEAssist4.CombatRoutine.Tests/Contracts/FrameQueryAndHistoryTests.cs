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

        // Submitted (seq 1) 被后续 Rejected (seq 2) 覆盖：同一 AttemptId 下 Submitted 清除，RecentlyUsedAction 返回 false。
        var rejectedHistory = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 1),
                Entry(2, key, 100, occurredAtMs: 120, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 1)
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

        // Confirmed (seq 2) 被后续 TimedOut (seq 3) / Cancelled (seq 4) 覆盖：同一 AttemptId 下 RecentlyUsedAction 不得视为活跃命中。
        var timedOutHistory = new ExecutionHistory(
            new[]
            {
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 2),
                Entry(2, key, 100, occurredAtMs: 110, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect, attemptSeq: 2),
                Entry(3, key, 100, occurredAtMs: 130, ExecutionHistoryState.TimedOut, ExecutionEvidenceKind.HostTimeout, attemptSeq: 2)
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
                Entry(1, key, 100, occurredAtMs: 100, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect, attemptSeq: 3),
                Entry(2, key, 100, occurredAtMs: 140, ExecutionHistoryState.Cancelled, ExecutionEvidenceKind.HostCancellation, attemptSeq: 3)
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
                Entry(2, key, 16532, occurredAtMs: 1_100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, targetId: 20UL, attemptSeq: 2),
                Entry(3, key, 16532, occurredAtMs: 1_120, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted, targetId: 20UL, attemptSeq: 2)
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
                Entry(1, keyA, 101, occurredAtMs: 900, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 1),
                Entry(2, keyB, 102, occurredAtMs: 950, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect, attemptSeq: 2),
                Entry(3, keyA, 101, occurredAtMs: 980, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 1)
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
                history.Entries.ToArray().Append(Entry(4, keyB, 102, occurredAtMs: 990, ExecutionHistoryState.Cancelled, ExecutionEvidenceKind.HostCancellation, attemptSeq: 2)).ToArray(),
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
                Entry(4, key, 2001, occurredAtMs: 900, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect, attemptSeq: 4),
                Entry(5, key, 2002, occurredAtMs: 950, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 5),
                Entry(6, key, 2002, occurredAtMs: 960, ExecutionHistoryState.Rejected, ExecutionEvidenceKind.RequestAccepted, attemptSeq: 5),
                Entry(7, key, 2003, occurredAtMs: 980, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect, attemptSeq: 7)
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
                targetId: 7UL,
                // 所有 keyA 记录共享同一 attemptSeq，使末尾 Rejected 记录按 CON-011 语义覆盖先前的 keyA 确认项。
                attemptSeq: (i & 1) == 0 ? 13 : i + 1);
        }
        var frame = default(CombatFrame) with
        {
            Header = new(1_000, 1, 1),
            ExecutionHistory = new ExecutionHistory(entries, 0)
        };

        // 预热 JIT 与静态只读字段，随后取多轮最小值验证热路径零堆分配。
        _ = FrameQuery.RecentlyUsedAction(in frame, keyA, 500);
        _ = FrameQuery.HasRecentActiveAction(in frame, keyB, 500, 7UL);
        ReadOnlySpan<ActionCatalogKey> keys = [keyA, keyB];
        _ = FrameQuery.TryFindLatestActiveAction(in frame, keys, 500, out _);
        ReadOnlySpan<uint> ids = [100u, 101u];
        _ = FrameQuery.HasActiveActionSince(in frame, 10, ids);

        var minAllocated = long.MaxValue;
        bool r1 = false, r2 = false, r3 = false, r4 = false;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            r1 = FrameQuery.RecentlyUsedAction(in frame, keyA, 500);
            r2 = FrameQuery.HasRecentActiveAction(in frame, keyB, 500, 7UL);
            r3 = FrameQuery.TryFindLatestActiveAction(in frame, keys, 500, out _);
            r4 = FrameQuery.HasActiveActionSince(in frame, 10, ids);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.False(r1);
        Assert.True(r2);
        Assert.True(r3);
        Assert.True(r4);
        Assert.Equal(0L, minAllocated);
    }

    [Fact]
    public void IsStatusActiveAndHasStatusHonorPermanentAndZeroRemainingAndChainScanning()
    {
        Assert.True(FrameQuery.IsStatusActive(new StatusSnapshot(7, 100, 7, null, 1)));
        Assert.True(FrameQuery.IsStatusActive(new StatusSnapshot(7, 100, 7, 0, 1) { IsPermanent = true }));
        Assert.False(FrameQuery.IsStatusActive(new StatusSnapshot(7, 100, 7, 0, 1)));
        Assert.True(FrameQuery.IsStatusActive(new StatusSnapshot(7, 100, 7, 1_500, 1)));
        Assert.False(FrameQuery.IsStatusActive(new StatusSnapshot(7, 100, 7, -1, 1)));

        // 同键前一条为过期占位（RemainingMs < 0），后一条为实机常驻状态（IsPermanent = true）：索引与线扫均须命中。
        StatusSnapshot[] statuses =
        [
            new(7, 100, 99, -1, 1),
            new(7, 100, 7, 0, 1) { IsPermanent = true },
            new(8, 200, 8, -5, 1),
            new(9, 201, 9, 0, 1)
        ];
        var player = default(PlayerSnapshot) with { ObjectId = 7 };
        var plain = default(CombatFrame) with { Player = player, Statuses = statuses };
        var indexed = plain with
        {
            StatusIndex = StatusIndex.Build(new int[StatusIndex.TableSize(statuses.Length)], new int[statuses.Length], statuses)
        };

        Assert.True(FrameQuery.HasStatus(in indexed, 7, 100));
        Assert.True(FrameQuery.HasStatus(in plain, 7, 100));
        Assert.True(FrameQuery.HasPlayerStatus(in indexed, 100));
        Assert.True(FrameQuery.HasPlayerStatus(in plain, 100));
        Assert.False(FrameQuery.HasStatus(in indexed, 8, 200));
        Assert.False(FrameQuery.HasStatus(in plain, 8, 200));
        Assert.False(FrameQuery.HasStatus(in indexed, 9, 201));
        Assert.False(FrameQuery.HasStatus(in plain, 9, 201));
        Assert.False(FrameQuery.HasPlayerStatus(in indexed, 200));
        Assert.False(FrameQuery.HasStatus(in indexed, 0, 100));
        Assert.False(FrameQuery.HasStatus(in indexed, 7, 0));
    }

    [Fact]
    public void HasOwnedPlayerStatusMatchesPlayerAndSentinelsWithoutShadowingWhileOwnedStatusRemainingRemainsStrict()
    {
        const ulong playerId = 7UL;
        const ulong otherSourceId = 99UL;
        var player = default(PlayerSnapshot) with { ObjectId = playerId };

        foreach (var ownedSource in new ulong?[] { playerId, null, 0UL, 0xE0000000UL })
        {
            // 他人施加与已过期条目排在链前时，不得遮蔽后续本人/哨兵有效条目。
            StatusSnapshot[] statuses =
            [
                new(playerId, 300, otherSourceId, 5_000, 1),
                new(playerId, 300, ownedSource, -1, 1),
                new(playerId, 300, ownedSource, 0, 1) { IsPermanent = true }
            ];
            var plain = default(CombatFrame) with { Player = player, Statuses = statuses };
            var indexed = plain with
            {
                StatusIndex = StatusIndex.Build(new int[StatusIndex.TableSize(statuses.Length)], new int[statuses.Length], statuses)
            };

            Assert.True(FrameQuery.HasOwnedPlayerStatus(in indexed, 300));
            Assert.True(FrameQuery.HasOwnedPlayerStatus(in plain, 300));
            if (ownedSource == playerId)
            {
                Assert.Equal(long.MaxValue, FrameQuery.OwnedStatusRemaining(in indexed, playerId, 300));
                Assert.Equal(long.MaxValue, FrameQuery.OwnedStatusRemaining(in plain, playerId, 300));
            }
            else
            {
                // 敌人 DoT 所用的 OwnedStatusRemaining 仍保持严格匹配 SourceObjectId == player。
                Assert.Null(FrameQuery.OwnedStatusRemaining(in indexed, playerId, 300));
                Assert.Null(FrameQuery.OwnedStatusRemaining(in plain, playerId, 300));
            }
        }

        // 仅有他人来源时，HasPlayerStatus 为真而 HasOwnedPlayerStatus 为假。
        StatusSnapshot[] foreignOnly = [new(playerId, 301, otherSourceId, 5_000, 1)];
        var foreignPlain = default(CombatFrame) with { Player = player, Statuses = foreignOnly };
        var foreignIndexed = foreignPlain with
        {
            StatusIndex = StatusIndex.Build(new int[StatusIndex.TableSize(foreignOnly.Length)], new int[foreignOnly.Length], foreignOnly)
        };
        Assert.True(FrameQuery.HasPlayerStatus(in foreignIndexed, 301));
        Assert.False(FrameQuery.HasOwnedPlayerStatus(in foreignIndexed, 301));
        Assert.False(FrameQuery.HasOwnedPlayerStatus(in foreignPlain, 301));

        // 哨兵来源单独存在时，OwnedStatusRemainingCore 仍严格返回 null。
        StatusSnapshot[] sentinelOnly = [new(playerId, 302, 0xE0000000UL, 3_000, 1)];
        var sentinelFrame = default(CombatFrame) with
        {
            Player = player,
            Statuses = sentinelOnly,
            StatusIndex = StatusIndex.Build(new int[StatusIndex.TableSize(sentinelOnly.Length)], new int[sentinelOnly.Length], sentinelOnly)
        };
        Assert.True(FrameQuery.HasOwnedPlayerStatus(in sentinelFrame, 302));
        Assert.Null(FrameQuery.OwnedStatusRemaining(in sentinelFrame, playerId, 302));
    }

    [Fact]
    public void FrameQueryStatusHelpersAreZeroAllocation()
    {
        StatusSnapshot[] statuses =
        [
            new(7, 400, 99, 5_000, 1),
            new(7, 400, 0xE0000000UL, 0, 1) { IsPermanent = true },
            new(8, 401, 7, 2_000, 1)
        ];
        var plain = default(CombatFrame) with
        {
            Player = default(PlayerSnapshot) with { ObjectId = 7 },
            Statuses = statuses
        };
        var indexed = plain with
        {
            StatusIndex = StatusIndex.Build(new int[StatusIndex.TableSize(statuses.Length)], new int[statuses.Length], statuses)
        };

        _ = FrameQuery.IsStatusActive(in statuses[1]);
        _ = FrameQuery.HasStatus(in indexed, 8, 401);
        _ = FrameQuery.HasPlayerStatus(in indexed, 400);
        _ = FrameQuery.HasOwnedPlayerStatus(in indexed, 400);
        _ = FrameQuery.HasOwnedPlayerStatus(in plain, 400);

        var minAllocated = long.MaxValue;
        bool a = false, b = false, c = false, d = false, e = false;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            a = FrameQuery.IsStatusActive(in statuses[1]);
            b = FrameQuery.HasStatus(in indexed, 8, 401);
            c = FrameQuery.HasPlayerStatus(in indexed, 400);
            d = FrameQuery.HasOwnedPlayerStatus(in indexed, 400);
            e = FrameQuery.HasOwnedPlayerStatus(in plain, 400);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.True(a);
        Assert.True(b);
        Assert.True(c);
        Assert.True(d);
        Assert.True(e);
        Assert.Equal(0L, minAllocated);
    }

    [Theory]
    [InlineData(ExecutionOrigin.HostManual, "host.manual.")]
    [InlineData(ExecutionOrigin.HostCustomHotkey, "host.custom-hotkey.")]
    public void ManualActionHistoryMatchesCatalogKeyByCanonicalOrResolvedId(ExecutionOrigin origin, string prefix)
    {
        var meikyoKey = new ActionCatalogKey("meikyo-shisui");
        var iaijutsuKey = new ActionCatalogKey("iaijutsu");
        var manualMeikyoKey = new ActionCatalogKey(prefix + "7499");
        var manualTendoKey = new ActionCatalogKey(prefix + "36966");
        var unrelatedOtherKey = new ActionCatalogKey("other.action");

        ActionStateSnapshot[] actionStates =
        [
            new(meikyoKey, Availability.Available, 7499, 7499, true, true, 0, 55_000, 1, 2, 20_000, 0, 600, null, null, ActionTargetCompatibility.Self, true, true),
            new(iaijutsuKey, Availability.Available, 7867, 36966, true, true, 0, 2_500, 1, 1, 0, 1_300, 600, null, null, ActionTargetCompatibility.Hostile, true, true)
        ];
        ExecutionHistoryEntry[] entries =
        [
            Entry(1, manualMeikyoKey, actualId: 7499, occurredAtMs: 9_800, ExecutionHistoryState.Submitted, targetId: 1UL) with { Origin = origin },
            Entry(2, manualTendoKey, actualId: 36966, occurredAtMs: 9_900, ExecutionHistoryState.Confirmed, targetId: 7UL) with { Origin = origin },
            Entry(3, unrelatedOtherKey, actualId: 7499, occurredAtMs: 9_950, ExecutionHistoryState.Submitted, targetId: 1UL)
        ];

        var frame = default(CombatFrame) with
        {
            Header = new CombatFrameHeader(10_000, 1, 1),
            ActionStates = actionStates,
            ExecutionHistory = new ExecutionHistory(entries)
        };

        Assert.True(FrameQuery.MatchesHistoryActionKey(in frame, meikyoKey, in entries[0]));
        Assert.True(FrameQuery.MatchesHistoryActionKey(in frame, iaijutsuKey, in entries[1]));
        Assert.False(FrameQuery.MatchesHistoryActionKey(in frame, meikyoKey, in entries[2]));

        // 前缀匹配不再替代结构化 Origin：带 "host.manual." 键但 Origin=Routine 的条目不得命中。
        var spoofedOrigin = entries[0] with { Origin = ExecutionOrigin.Routine };
        Assert.False(FrameQuery.MatchesHistoryActionKey(in frame, meikyoKey, in spoofedOrigin));

        Assert.True(FrameQuery.RecentlyUsedAction(in frame, meikyoKey, 500));
        Assert.True(FrameQuery.HasRecentActiveAction(in frame, meikyoKey, 500, targetObjectId: 1UL));
        Assert.False(FrameQuery.HasRecentActiveAction(in frame, meikyoKey, 500, targetObjectId: 9UL));
        Assert.True(FrameQuery.HasRecentActiveAction(in frame, iaijutsuKey, 500, targetObjectId: 7UL));

        ReadOnlySpan<ActionCatalogKey> keys = [meikyoKey, iaijutsuKey];
        Assert.True(FrameQuery.TryFindLatestActiveAction(in frame, keys, 500, out var latest));
        Assert.Equal(2L, latest.Sequence);
        Assert.Equal(36966u, latest.ActualId);

        // 同一手动 AttemptId 后续被拒绝后，活跃判定应归假。
        ExecutionHistoryEntry[] rejectedEntries =
        [
            Entry(1, manualMeikyoKey, actualId: 7499, occurredAtMs: 9_800, ExecutionHistoryState.Submitted, targetId: 1UL, attemptSeq: 10) with { Origin = origin },
            Entry(2, manualMeikyoKey, actualId: 7499, occurredAtMs: 9_850, ExecutionHistoryState.Rejected, targetId: 1UL, attemptSeq: 10) with { Origin = origin }
        ];
        var rejectedFrame = frame with { ExecutionHistory = new ExecutionHistory(rejectedEntries) };
        Assert.False(FrameQuery.RecentlyUsedAction(in rejectedFrame, meikyoKey, 500));
    }

    private static ExecutionHistoryEntry Entry(
        long sequence,
        ActionCatalogKey key,
        uint actualId,
        long occurredAtMs,
        ExecutionHistoryState state,
        ExecutionEvidenceKind evidence = ExecutionEvidenceKind.RequestAccepted,
        ulong? targetId = 7UL,
        long? attemptSeq = null) => new(
            Sequence: sequence,
            AttemptId: new AttemptId(1, attemptSeq ?? sequence),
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
