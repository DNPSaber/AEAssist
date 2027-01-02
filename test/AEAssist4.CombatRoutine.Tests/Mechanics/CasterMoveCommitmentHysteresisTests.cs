using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 读条职业移动承诺滞回与 <see cref="CasterMoveCommitment.PlanEpoch"/> 稳定性回归测试：
/// 校验 20 字节顺序布局、220ms 驻留窗抑制高频振荡、瞬发消耗立即穿透、同代次消费稳定、Clear/脱战复位与热路径 0 B 分配。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class CasterMoveCommitmentHysteresisTests
{
    private const CasterMoveCommitmentFlags StopAndSlidecast =
        CasterMoveCommitmentFlags.IsValid
        | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        | CasterMoveCommitmentFlags.RequestSlidecastAdvance;

    private const CasterMoveCommitmentFlags MoveInstant = CasterMoveCommitmentFlags.IsValid;

    [Fact]
    public void CasterMoveCommitment_LayoutIsExactly20BytesWithPlanEpochAtOffset16()
    {
        Assert.Equal(20, Marshal.SizeOf<CasterMoveCommitment>());
        Assert.Equal(20, Unsafe.SizeOf<CasterMoveCommitment>());
        Assert.Equal(16, (int)Marshal.OffsetOf<CasterMoveCommitment>("<PlanEpoch>k__BackingField"));
        Assert.Equal((ushort)(1 << 6), (ushort)CasterMoveCommitmentFlags.HysteresisHeld);

        var held = new CasterMoveCommitment
        {
            Flags = CasterMoveCommitmentFlags.IsValid | CasterMoveCommitmentFlags.HysteresisHeld,
            PlanEpoch = 7,
        };
        Assert.True(held.IsValid);
        Assert.True(held.HysteresisHeld);
        Assert.Equal(7, held.PlanEpoch);
    }

    [Fact]
    public void Channel_Suppresses90HzOscillationDuringDwellAndCommitsAfterExpiry()
    {
        var channel = new CasterMoveCommitmentChannel();
        var stop = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2_000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = StopAndSlidecast,
        };
        var move = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = MoveInstant,
        };

        // 1. 首帧建立代次 1，无滞回维持标志。
        channel.Publish(in stop, sampledAtMs: 1_000L);
        Assert.True(channel.TryGetLatest(1_000L, out var first));
        Assert.Equal(1, first.PlanEpoch);
        Assert.True(first.NeedStopBeforeNextCast);
        Assert.True(first.RequestSlidecastAdvance);
        Assert.Equal(2_000, first.PlannedNextCastMs);
        Assert.False(first.HysteresisHeld);

        // 2. 90Hz（11ms/帧）在 220ms 驻留窗内来回抖动：代次锁定在 1，决策不翻转。
        for (var i = 1; i <= 18; i++)
        {
            var now = 1_000L + (i * 11L);
            var sample = (i & 1) == 1 ? move : stop;
            channel.Publish(in sample, now);
            Assert.True(channel.TryGetLatest(now, out var current));
            Assert.Equal(1, current.PlanEpoch);
            Assert.True(current.NeedStopBeforeNextCast);
            Assert.True(current.RequestSlidecastAdvance);
            Assert.Equal(2_000, current.PlannedNextCastMs);
            Assert.Equal((i & 1) == 1, current.HysteresisHeld);
        }

        // 3. 持续超过 220ms 后允许实质切换，代次递增为 2。
        channel.Publish(in move, sampledAtMs: 1_220L);
        Assert.True(channel.TryGetLatest(1_220L, out var flipped));
        Assert.Equal(2, flipped.PlanEpoch);
        Assert.False(flipped.NeedStopBeforeNextCast);
        Assert.False(flipped.RequestSlidecastAdvance);
        Assert.Equal(0, flipped.PlannedNextCastMs);
        Assert.False(flipped.HysteresisHeld);

        // 4. 相同稳态帧不递增代次。
        channel.Publish(in move, sampledAtMs: 1_250L);
        Assert.True(channel.TryGetLatest(1_250L, out var steady));
        Assert.Equal(2, steady.PlanEpoch);
        Assert.False(steady.HysteresisHeld);
    }

    [Fact]
    public void Channel_InstantDropBypassesDwellAndClearResetsEpochState()
    {
        var channel = new CasterMoveCommitmentChannel();
        var stop = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2_000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = StopAndSlidecast,
        };
        var moveAfterInstantSpend = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = MoveInstant,
        };

        channel.Publish(in stop, sampledAtMs: 2_000L);
        Assert.True(channel.TryGetLatest(2_000L, out var initial));
        Assert.Equal(1, initial.PlanEpoch);

        // 仅 11ms 后瞬发数量减少（3 -> 2），立即穿透滞回窗口并递增代次。
        channel.Publish(in moveAfterInstantSpend, sampledAtMs: 2_011L);
        Assert.True(channel.TryGetLatest(2_011L, out var immediate));
        Assert.Equal(2, immediate.PlanEpoch);
        Assert.False(immediate.NeedStopBeforeNextCast);
        Assert.False(immediate.HysteresisHeld);

        // Clear 清空后重新发布从代次 1 起算，且不会沿用旧驻留窗口。
        channel.Clear();
        Assert.False(channel.TryGetLatest(2_020L, out _));
        channel.Publish(in stop, sampledAtMs: 2_030L);
        Assert.True(channel.TryGetLatest(2_030L, out var fresh));
        Assert.Equal(1, fresh.PlanEpoch);
        Assert.True(fresh.NeedStopBeforeNextCast);
        Assert.False(fresh.HysteresisHeld);

        // 超过过期窗口（> 500ms）后发布新状态也会干净复位。
        channel.Publish(in moveAfterInstantSpend, sampledAtMs: 2_600L);
        Assert.True(channel.TryGetLatest(2_600L, out var afterStale));
        Assert.Equal(1, afterStale.PlanEpoch);
        Assert.False(afterStale.NeedStopBeforeNextCast);
        Assert.False(afterStale.HysteresisHeld);
    }

    [Fact]
    public void ChannelAndObjectiveBuilder_HoldSameEpochAndAcceptNewEpochAndResetOnClear()
    {
        var channel = new CasterMoveCommitmentChannel();
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        var host = new EncounterHost(config, computeClock: new ZeroComputeClock());
        var pipe = new EncounterPerceptionPipeline(config, host, new AutoHazardSensor(new EmptySensorData()));
        var builder = new CombatObjectiveBuilder(config, host, moveCommitment: channel);

        var epoch1Stop = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2_000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = StopAndSlidecast,
            PlanEpoch = 1,
        };
        var epoch1Jitter = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = MoveInstant,
            PlanEpoch = 1,
        };
        var epoch2Move = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 2,
            Flags = MoveInstant,
            PlanEpoch = 2,
        };

        var o1 = BuildObjective(builder, pipe, nowMs: 5_000L, inCombat: true, channel, in epoch1Stop);
        Assert.True(o1.HasCommitment);
        Assert.Equal(1, o1.Commitment.PlanEpoch);
        Assert.True(o1.Commitment.NeedStopBeforeNextCast);
        Assert.True(o1.Commitment.RequestSlidecastAdvance);
        Assert.False(o1.Commitment.HysteresisHeld);

        // 同代次抖动被通道与消费者双层稳住。
        var o2 = BuildObjective(builder, pipe, nowMs: 5_011L, inCombat: true, channel, in epoch1Jitter);
        Assert.True(o2.HasCommitment);
        Assert.Equal(1, o2.Commitment.PlanEpoch);
        Assert.True(o2.Commitment.NeedStopBeforeNextCast);
        Assert.True(o2.Commitment.RequestSlidecastAdvance);
        Assert.True(o2.Commitment.HysteresisHeld);
        Assert.Equal(2_000, o2.Commitment.PlannedNextCastMs);

        // 生产者提交新代次 2 -> 立即生效。
        var o3 = BuildObjective(builder, pipe, nowMs: 5_022L, inCombat: true, channel, in epoch2Move);
        Assert.True(o3.HasCommitment);
        Assert.Equal(2, o3.Commitment.PlanEpoch);
        Assert.False(o3.Commitment.NeedStopBeforeNextCast);
        Assert.False(o3.Commitment.HysteresisHeld);

        // 绕过通道直接使用原始伪通道验证 CombatObjectiveBuilder 自身同代次稳态与 Clear 复位。
        var rawFake = new RawPassThroughChannel();
        var rawBuilder = new CombatObjectiveBuilder(config, host, moveCommitment: rawFake);
        var r1 = BuildObjective(rawBuilder, pipe, nowMs: 6_000L, inCombat: true, rawFake, in epoch1Stop);
        Assert.True(r1.Commitment.NeedStopBeforeNextCast);
        Assert.False(r1.Commitment.HysteresisHeld);

        var r2 = BuildObjective(rawBuilder, pipe, nowMs: 6_011L, inCombat: true, rawFake, in epoch1Jitter);
        Assert.True(r2.Commitment.NeedStopBeforeNextCast);
        Assert.True(r2.Commitment.RequestSlidecastAdvance);
        Assert.True(r2.Commitment.HysteresisHeld);
        Assert.Equal(2_000, r2.Commitment.PlannedNextCastMs);

        // Clear 后重新读取新战斗的 epoch 1 MoveInstant，不被旧状态拖住。
        rawFake.Clear();
        var cleared = BuildObjective(rawBuilder, pipe, nowMs: 6_022L, inCombat: false);
        Assert.False(cleared.HasCommitment);

        var afterReset = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 1,
            Flags = MoveInstant,
            PlanEpoch = 1,
        };
        var r3 = BuildObjective(rawBuilder, pipe, nowMs: 6_033L, inCombat: true, rawFake, in afterReset);
        Assert.True(r3.HasCommitment);
        Assert.Equal(1, r3.Commitment.PlanEpoch);
        Assert.False(r3.Commitment.NeedStopBeforeNextCast);
        Assert.False(r3.Commitment.HysteresisHeld);
    }

    [Fact]
    public void Channel_HysteresisAndSteadyContinuation_AllocateZeroBytes()
    {
        var channel = new CasterMoveCommitmentChannel();
        var stop = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2_000,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = StopAndSlidecast,
        };
        var move = new CasterMoveCommitment
        {
            PlannedNextCastMs = 0,
            StopFlushMarginMs = 60,
            AvailableInstantGcds = 3,
            Flags = MoveInstant,
        };

        // 预热 JIT。
        channel.Publish(in stop, 1_000L);
        Assert.True(channel.TryGetLatest(1_000L, out _));
        channel.Publish(in move, 1_011L);
        Assert.True(channel.TryGetLatest(1_011L, out _));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var heldCount = 0;
        for (var i = 0; i < 1_000; i++)
        {
            var now = 2_000L + i;
            var sample = (i & 1) == 0 ? stop : move;
            channel.Publish(in sample, now);
            if (channel.TryGetLatest(now, out var latest) && latest.HysteresisHeld)
                heldCount++;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(heldCount > 0);
        Assert.Equal(0L, allocated);
    }

    private static CombatObjectiveFrameOutput BuildObjective(
        CombatObjectiveBuilder builder,
        EncounterPerceptionPipeline pipe,
        long nowMs,
        bool inCombat,
        ICasterMoveCommitmentChannel? publishTo = null,
        in CasterMoveCommitment toPublish = default)
    {
        if (publishTo is not null && toPublish.IsValid)
            publishTo.Publish(in toPublish, nowMs);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader { SampledAtMs = nowMs },
            Encounter = new EncounterSnapshot { TerritoryId = 9999u, InCombat = inCombat },
            Player = new PlayerSnapshot(
                ObjectId: 1UL,
                JobId: JobId.BlackMage,
                Level: 100,
                PositionYalms: Vector3.Zero,
                FacingRadians: 0f,
                CurrentHp: 50_000u,
                MaxHp: 50_000u,
                CurrentMp: 10_000u,
                MaxMp: 10_000u,
                IsCasting: false,
                CastActionId: 0u,
                CastRemainingMs: 0L,
                InCombat: inCombat,
                CurrentTargetObjectId: 0UL)
            {
                Role = JobRole.MagicDps,
            },
        };
        var perception = new PerceptionFrameSnapshot
        {
            NowMs = nowMs,
            NowSec = nowMs / 1000f,
            InCombat = inCombat,
            ControlMovement = true,
            PlayerPos3D = Vector3.Zero,
            PlayerXZ = Vector2.Zero,
            Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f),
            Domain = WalkableDomain.FromArena(ArenaBounds.CreateCircle(Vector2.Zero, 20f)),
        };
        return builder.Build(in frame, pipe, in perception, isCombatPaused: false, isCombatStopped: false, combatRoutineEnabled: true, default);
    }

    private sealed class RawPassThroughChannel : ICasterMoveCommitmentChannel
    {
        private CasterMoveCommitment _latest;
        private bool _hasValue;

        public void Publish(in CasterMoveCommitment commitment, long sampledAtMs)
        {
            _latest = commitment;
            _hasValue = commitment.IsValid;
        }

        public bool TryGetLatest(long nowMs, out CasterMoveCommitment commitment)
        {
            commitment = _hasValue ? _latest : default;
            return _hasValue;
        }

        public void Clear()
        {
            _latest = default;
            _hasValue = false;
        }
    }

    private sealed class EmptySensorData : AEAssist4.Framework.MemApi.IMemApiData
    {
        public string? GetActionName(uint actionId) => null;
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<AEAssist4.Framework.MemApi.PotionItemInfo> GetPotionItems() => [];

        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }

        public bool TryGetActionGeometry(uint actionId, out AEAssist4.Framework.MemApi.ActionGeometryInfo info)
        {
            info = default;
            return false;
        }
    }

    private sealed class ZeroComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }
}
