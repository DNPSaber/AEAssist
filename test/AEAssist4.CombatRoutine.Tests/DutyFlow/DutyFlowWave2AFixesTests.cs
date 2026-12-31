using System.Numerics;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>Wave 2A 纯库 DutyFlow 缺陷修复回归测试（D-P0-1/2/4、D-P1-1~5、D-P2-1）。</summary>
public sealed class DutyFlowWave2AFixesTests
{
    private sealed class RecordingPort : IDutyFlowPort
    {
        public List<(ulong ObjectId, uint DataId, DutyInteractableKind Kind)> InteractCalls { get; } = [];
        public List<(bool Active, bool SuspendAutoTarget)> CombatStates { get; } = [];
        public int ReturnCalls { get; private set; }
        public Func<ulong, uint, DutyInteractableKind, DutyFlowPortResult>? OnInteract { get; set; }
        public Func<bool, DutyFlowPortResult>? OnYesNo { get; set; }
        public Func<DutyFlowPortResult>? OnReturn { get; set; }
        public DutyFlowCapabilities Capabilities { get; set; } = DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractCalls.Add((gameObjectId, dataId, kind));
            return OnInteract?.Invoke(gameObjectId, dataId, kind) ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) =>
            OnYesNo?.Invoke(accept) ?? DutyFlowPortResult.Succeeded;

        public DutyFlowPortResult TryUseReturn()
        {
            ReturnCalls++;
            return OnReturn?.Invoke() ?? DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) => CombatStates.Add((active, suspendAutoTarget));
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubPrepPort : IDutyPrepPort
    {
        public DutyDurabilitySnapshot Durability { get; set; } = new(12, 10, 4, true);
        public bool RepairConfirmedFlag { get; set; }
        public int AdvanceRepairCalls { get; private set; }

        public DutyDurabilitySnapshot ReadDurability(int thresholdPercent) => Durability;
        public DutyFlowPortResult EquipRecommendedGear() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult RequestSelfRepair() => DutyFlowPortResult.Failed("SelfRepairDisabled");
        public DutyFlowPortResult AdvanceNpcRepair(ulong npcGameObjectId)
        {
            AdvanceRepairCalls++;
            return DutyFlowPortResult.Waiting("Pending");
        }
        public DutyFlowPortResult CloseNpcRepair() => DutyFlowPortResult.Succeeded;
        public bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after) => RepairConfirmedFlag;
        public bool HasExtractableMateria() => false;
        public DutyFlowPortResult RequestExtractMateria() => DutyFlowPortResult.Failed("None");
        public bool IsMateriaExtractionConfirmed() => false;
        public DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId) => DutyFlowPortResult.Succeeded;
    }

    private sealed class StubCyclePort : IDutyCyclePort
    {
        public bool IsLevelingDungeon(uint contentFinderConditionId) => contentFinderConditionId == 6;
        public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult QueueDuty(DutyEntryMode entryMode, uint contentFinderConditionId, ReadOnlySpan<byte> trustMemberIds, in DutyQueueOptions options) => DutyFlowPortResult.Succeeded;
        public DutyQueueState GetQueueState() => DutyQueueState.Idle;
        public void CancelQueue() { }
        public DutyFlowPortResult ConfirmDutyEntry() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult LeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
        public int CopyPendingLoot(Span<DutyPendingLootItem> destination) => 0;
        public DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action) => DutyFlowPortResult.Succeeded;
    }

    private static DutyFlowEngine StartEngine(
        IDutyFlowPort port,
        Vector3 initialPos,
        DutyFlowRoleCategory role = DutyFlowRoleCategory.Caster,
        params DutyFlowNode[] nodes)
    {
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1208u,
            DutyKey = "wave2a_test",
            Nodes = [.. nodes]
        };
        var res = engine.Start(doc, role, initialPos, nowSec: 0f);
        Assert.True(res.IsValid, string.Join("; ", res.Issues.Select(i => i.Message)));
        return engine;
    }

    [Fact]
    public void WatchdogFreezesOnExternalPreemptionWithoutResettingStageOr180sAbort()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var pos = new Vector3(0f, 1f, 0f);
        var toTarget = new Vector3(60f, 0f, 0f);

        Assert.Equal(StuckRecoveryStage.Normal, watchdog.Evaluate(pos, toTarget, isSupposedToMove: true, nowSec: 0f).Stage);

        // 连续 5s 卡死进入 MicroDeflect。
        var at5s = watchdog.Evaluate(pos, toTarget, isSupposedToMove: true, nowSec: 5f);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, at5s.Stage);
        var savedDeflectSign = watchdog.GetSnapshot(5f).DeflectSign;

        // t=5..15s 外部抢占（如避险/手动/读条保护）：必须冻结而非 Reset，保留阶段、偏转符号与累计时长。
        for (var t = 6f; t <= 15f; t += 1f)
        {
            var frozen = watchdog.Evaluate(pos, toTarget, isSupposedToMove: false, nowSec: t, isExternallyPaused: true);
            Assert.Equal(StuckRecoveryStage.Normal, frozen.Stage);
            Assert.False(frozen.ShouldDeflect);
            Assert.False(frozen.ShouldReplan);
            Assert.False(frozen.ShouldAbortDuty);
            Assert.Equal(StuckRecoveryStage.MicroDeflect, watchdog.Stage);
            Assert.Equal(savedDeflectSign, watchdog.GetSnapshot(t).DeflectSign);
        }

        // t=17.1s（累计活跃卡死 5.0 + 2.1 = 7.1s）：立即衔接进入 NavexReplan，而非重新等 7s。
        var replan = watchdog.Evaluate(pos, toTarget, isSupposedToMove: true, nowSec: 17.1f);
        Assert.Equal(StuckRecoveryStage.NavexReplan, replan.Stage);
        Assert.True(replan.ShouldReplan);
        Assert.True(replan.ShouldDeflect);

        // 在 1.2s Replan 脉冲中插入 4s 外部冻结（17.5..21.5s），恢复后 21.8s 脉冲仍未丢失。
        watchdog.Evaluate(pos, toTarget, isSupposedToMove: false, nowSec: 17.5f, isExternallyPaused: true);
        watchdog.Evaluate(pos, toTarget, isSupposedToMove: false, nowSec: 21.5f, isExternallyPaused: true);
        var resumedBurst = watchdog.Evaluate(pos, toTarget, isSupposedToMove: true, nowSec: 21.8f);
        Assert.Equal(StuckRecoveryStage.NavexReplan, resumedBurst.Stage);
        Assert.True(resumedBurst.ShouldDeflect);

        // 累计 180s 非暂停卡死（含中间 14s 冻结 => t=194.5s）必须如期触发优雅中止。
        var abort = watchdog.Evaluate(pos, toTarget, isSupposedToMove: true, nowSec: 194.5f);
        Assert.Equal(StuckRecoveryStage.AbortAndRequeue, abort.Stage);
        Assert.True(abort.ShouldAbortDuty);
    }

    [Fact]
    public void WatchdogContinuesEscalatingAcrossNavexPlanningFailedAndPartialArrived()
    {
        var port = new RecordingPort();
        var engine = StartEngine(
            port,
            new Vector3(0f, 1f, 0f),
            DutyFlowRoleCategory.Caster,
            new DutyFlowNode { Id = "far", Position = new DutyFlowVector3(60f, 1f, 0f) });

        var sawDeflect = false;
        var sawReplan = false;
        var sawAbort = false;

        // 复现 Navex 每 1s 重试进入 Planning -> Failed / PartialArrived 的典型死锁：
        // 即使旧布尔 IsMovementBlockedExternally 误置，新 MacroBlockKind 仍驱动看门狗完整走完 3s -> 7s -> 180s。
        for (var i = 0; i <= 185; i++)
        {
            var blockKind = (i % 3) switch
            {
                0 => MacroNavigationBlockKind.NavexPlanning,
                1 => MacroNavigationBlockKind.NavexFailed,
                _ => MacroNavigationBlockKind.NavexPartialArrived
            };

            var step = engine.Tick(new DutyFlowContext
            {
                NowSec = i,
                TerritoryId = 1208u,
                InDuty = true,
                IsDutyStarted = true,
                PlayerPosition = new Vector3(0f, 1f, 0f),
                IsMovementBlockedExternally = blockKind == MacroNavigationBlockKind.NavexPlanning,
                MacroBlockKind = blockKind,
                IsMacroNavArrivedShort = blockKind == MacroNavigationBlockKind.NavexPartialArrived,
                MacroNavConsecutiveFailures = blockKind == MacroNavigationBlockKind.NavexFailed ? 3 : 0
            });

            if (step.StuckDecision.Stage == StuckRecoveryStage.MicroDeflect)
                sawDeflect = true;
            if (step.StuckDecision.Stage == StuckRecoveryStage.NavexReplan && step.MoveRequest.ShouldReplan)
                sawReplan = true;
            if (step.ShouldAbortDuty)
            {
                sawAbort = true;
                Assert.Equal(DutyFlowState.Failed, step.State);
                Assert.Equal(DutyFlowFailureReason.StuckAbort, step.FailureReason);
                break;
            }
        }

        Assert.True(sawDeflect);
        Assert.True(sawReplan);
        Assert.True(sawAbort);
    }

    [Fact]
    public void MicroDeflectEscapeEmitsOneShotReplanAndRejectsReturningIntoOldPocketAsProgress()
    {
        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default);
        var origin = new Vector3(0f, 1f, 0f);
        var target = new Vector3(50f, 1f, 0f);

        Assert.Equal(StuckRecoveryStage.Normal, watchdog.Evaluate(origin, target - origin, true, nowSec: 0f).Stage);

        // 3.1s 进入 MicroDeflect。
        var deflect = watchdog.Evaluate(origin, target - origin, true, nowSec: 3.1f);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, deflect.Stage);
        Assert.True(deflect.ShouldDeflect);

        // 侧向脱离 1.6y（>= 1.5y 气泡半径）恢复 Normal 时，必须同步发出一次性 ShouldReplan 避免旧路点拉回死胡同。
        var escapedPos = new Vector3(0f, 1f, 1.6f);
        var escaped = watchdog.Evaluate(escapedPos, target - escapedPos, true, nowSec: 3.6f);
        Assert.Equal(StuckRecoveryStage.Normal, escaped.Stage);
        Assert.True(escaped.ShouldReplan);
        Assert.False(escaped.ShouldDeflect);

        // 随后若被拉回旧死胡同内（距 origin 仅 0.3y，未缩短目标距离），不得被判为有效进展清零计时。
        var backInPocket = new Vector3(0f, 1f, 0.3f);
        var backStep = watchdog.Evaluate(backInPocket, target - backInPocket, true, nowSec: 5.0f);
        Assert.Equal(StuckRecoveryStage.Normal, backStep.Stage);
        Assert.True(backStep.StuckDurationSec >= 1.3f);

        // 距 3.6s 满 3s（t=6.7s）必须再次进入 MicroDeflect，而不是在 5.0s 被重置为 0。
        var reStuck = watchdog.Evaluate(backInPocket, target - backInPocket, true, nowSec: 6.7f);
        Assert.Equal(StuckRecoveryStage.MicroDeflect, reStuck.Stage);
    }

    [Fact]
    public void IssueMoveWithWatchdogFreezesDuringShortPlayerBusyAndAbortsAfterBusyCap()
    {
        var port = new RecordingPort();
        var engine = StartEngine(
            port,
            new Vector3(0f, 1f, 0f),
            DutyFlowRoleCategory.Caster,
            new DutyFlowNode { Id = "far", Position = new DutyFlowVector3(60f, 1f, 0f) });

        // 正常起步后处于占用状态 10s（< 15s 上限）：暂停发移动且冻结看门狗。
        var moving = engine.Tick(new DutyFlowContext
        {
            NowSec = 0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.True(moving.MoveRequest.IsActive);

        for (var t = 1f; t <= 10f; t += 1f)
        {
            var busy = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
                IsPlayerBusy = true,
                PlayerPosition = new Vector3(0f, 1f, 0f)
            });
            Assert.False(busy.MoveRequest.IsActive);
            Assert.Equal(StuckRecoveryStage.Normal, busy.StuckDecision.Stage);
        }

        // 超过 15s 占用上限后不再无限冻结，最终在 180s 后触发 StuckAbort 防止永久挂死。
        DutyFlowStepResult finalStep = default;
        var abortTime = -1f;
        for (var t = 11f; t <= 205f; t += 1f)
        {
            finalStep = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
                IsPlayerBusy = true,
                PlayerPosition = new Vector3(0f, 1f, 0f)
            });
            if (finalStep.ShouldAbortDuty)
            {
                abortTime = t;
                break;
            }
        }

        Assert.True(finalStep.ShouldAbortDuty);
        Assert.Equal(DutyFlowFailureReason.StuckAbort, finalStep.FailureReason);
        Assert.InRange(abortTime, 180f, 200f);
    }

    [Fact]
    public void PrepPlannerUses2DDistanceWith3YHeightCapAndToleratesTransientMissingNpc()
    {
        var port = new StubPrepPort { Durability = new DutyDurabilitySnapshot(12, 10, 4, true) };
        var planner = new PrepAndRecoveryPlanner(port);
        var opts = new DutyPrepOptions
        {
            RepairMode = DutyRepairMode.NpcRepair,
            RepairNpcSearchRangeYalms = 25f,
            RepairNpcInteractDistanceYalms = 3.5f
        };

        planner.BeginPrep(opts);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, planner.Tick(new DutyFlowContext { NowSec = 0f, PlayerPosition = Vector3.Zero }, opts, default).State);

        // 1) 高度差 4.0y（> 3.0y）的跨层/高台 NPC 必须忽略。
        var tooHighNpc = new DutyFlowActor
        {
            GameObjectId = 10UL, Kind = DutyFlowActorKind.Npc, IsRepairNpc = true, IsInteractable = true,
            Position = new Vector3(2f, 4.0f, 0f)
        };
        var highStep = planner.Tick(new DutyFlowContext { NowSec = 1f, PlayerPosition = Vector3.Zero, NearbyActors = new[] { tooHighNpc } }, opts, default);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, highStep.State);
        Assert.Equal(0UL, highStep.TargetRepairNpcGameObjectId);

        // 2) 柜台/台阶后方高度差 2.5y（<= 3.0y）的修理 NPC：
        //    走到水平 2.7y 处（3D 距离 3.68y > 3.5y，但 2D 距离 2.7y <= 3.5y 且 |ΔY|=2.5 <= 3.0y）必须判定到达！
        var counterNpc = new DutyFlowActor
        {
            GameObjectId = 11UL, Kind = DutyFlowActorKind.Npc, IsRepairNpc = true, IsInteractable = true,
            Position = new Vector3(10f, 2.5f, 0f)
        };
        var walkStep = planner.Tick(new DutyFlowContext { NowSec = 2f, PlayerPosition = new Vector3(0f, 0f, 0f), NearbyActors = new[] { counterNpc } }, opts, default);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, walkStep.State);
        Assert.True(walkStep.MoveRequest.IsActive);
        Assert.Equal(11UL, walkStep.TargetRepairNpcGameObjectId);

        // 超过初始 3.5s 刷出宽限后（t=5.0s）NPC 单帧漏扫：已锁定目标享有 2s 丢失宽限，不立刻报错。
        var transientMiss = planner.Tick(new DutyFlowContext { NowSec = 5.0f, PlayerPosition = new Vector3(5f, 0f, 0f) }, opts, default);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, transientMiss.State);
        var stillWithinGrace = planner.Tick(new DutyFlowContext { NowSec = 6.2f, PlayerPosition = new Vector3(5f, 0f, 0f) }, opts, default);
        Assert.Equal(DutyPrepState.ApproachingRepairNpc, stillWithinGrace.State);

        // NPC 恢复出现且角色走到水平 2.7y（x=7.3, y=0）：成功转入 RepairingAtNpc，消除 3D/2D 死锁。
        var arrived = planner.Tick(new DutyFlowContext { NowSec = 6.5f, PlayerPosition = new Vector3(7.3f, 0f, 0f), NearbyActors = new[] { counterNpc } }, opts, default);
        Assert.Equal(DutyPrepState.RepairingAtNpc, arrived.State);
        Assert.False(arrived.MoveRequest.IsActive);
    }

    [Fact]
    public void ValidatorRejectsToleranceBelowMinimumArbiterDeadband()
    {
        var tooTight = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "tight_tol",
            Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f), ToleranceYalms = 0.30f }]
        };
        var tightRes = DutyFlowValidator.Validate(tooTight);
        Assert.False(tightRes.IsValid);
        Assert.Contains(tightRes.Issues, i => i.Code == "DF_INVALID_TOLERANCE" && i.NodeId == "n1");

        var validDoc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "min_tol_ok",
            Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(0f, 1f, 0f), ToleranceYalms = DutyFlowValidator.MinNodeToleranceYalms }]
        };
        Assert.True(DutyFlowValidator.Validate(validDoc).IsValid);
    }

    [Fact]
    public void PollInteractCompletionTimesOutWhenPlayerStaysBusyWithoutYesNo()
    {
        var port = new RecordingPort();
        var door = new DutyFlowNode
        {
            Id = "door", Kind = DutyFlowNodeKind.Interactable, DataId = 5u,
            Position = new DutyFlowVector3(1f, 1f, 0f), InteractTimeoutSec = 10f
        };
        var next = new DutyFlowNode { Id = "next", Position = new DutyFlowVector3(20f, 1f, 0f) };
        var actor = new DutyFlowActor
        {
            GameObjectId = 50UL, DataId = 5u, Kind = DutyFlowActorKind.Interactable,
            Position = new Vector3(1f, 1f, 0f), IsInteractable = true
        };
        var engine = StartEngine(port, new Vector3(1f, 1f, 0f), DutyFlowRoleCategory.Melee, door, next);

        engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(1f, 1f, 0f), NearbyActors = new[] { actor }
        });

        // 模拟交互弹出非 YesNo 对话框或被占用锁死：IsPlayerBusy 恒为 true、IsYesNoOpen 为 false。
        DutyFlowStepResult last = default;
        var failTime = -1f;
        for (var t = 2f; t <= 25f; t += 1f)
        {
            last = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
                IsPlayerBusy = true, IsYesNoOpen = false,
                PlayerPosition = new Vector3(1f, 1f, 0f), NearbyActors = new[] { actor }
            });
            if (last.State == DutyFlowState.Failed)
            {
                failTime = t;
                break;
            }
        }

        Assert.Equal(DutyFlowState.Failed, last.State);
        Assert.Equal(DutyFlowFailureReason.InteractTimeout, last.FailureReason);
        // 连续占用从 t=2s 起算，上限为 max(InteractTimeoutSec=10s, InteractBusyTimeoutMinSec=15s)=15s，于 17s 触发超时。
        Assert.Equal(17f, failTime);
    }

    [Fact]
    public void ShortcutWithYesNoLocksPreInteractOriginAndDetectsEarlyLanding()
    {
        // 1) 无 ExpectedDestination 的 Shortcut + RequiresYesNo：确认弹窗前已完成传送时，
        //    BeginTransitionWait 须使用交互前坐标而非落点坐标，立即判定已传送并推进。
        var allowConfirm = false;
        var port = new RecordingPort
        {
            OnYesNo = _ => allowConfirm ? DutyFlowPortResult.Succeeded : DutyFlowPortResult.Waiting("Closing")
        };
        var shortcut = new DutyFlowNode
        {
            Id = "sc_1", Kind = DutyFlowNodeKind.Shortcut, DataId = 2000700u, RequiresYesNo = true,
            Position = new DutyFlowVector3(0f, 1f, 0f), ExpectedDestination = null,
            TransitionMinDisplacementYalms = 12f, TransitionTimeoutSec = 15f
        };
        var next = new DutyFlowNode { Id = "after_sc", Position = new DutyFlowVector3(10f, 50f, 0f) };
        var scActor = new DutyFlowActor
        {
            GameObjectId = 700UL, DataId = 2000700u, Kind = DutyFlowActorKind.Shortcut,
            Position = new Vector3(0f, 1f, 0f), IsInteractable = true
        };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), DutyFlowRoleCategory.Melee, shortcut, next);

        var interact = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f), NearbyActors = new[] { scActor }
        });
        Assert.Equal(DutyFlowState.Interacting, interact.State);
        Assert.Single(port.InteractCalls);

        // 弹窗关闭瞬间玩家已传送到 (0, 50, 0)，再于 1.4s 轮询到 TryConfirmSelectYesNo == Succeeded。
        allowConfirm = true;
        var confirmedAfterWarp = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.4f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 50f, 0f)
        });
        Assert.Equal("after_sc", confirmedAfterWarp.NodeId);

        // 2) ExecuteShortcut 补齐早落地检测：玩家已在 ExpectedDestination 时直接推进，不反向跨图寻路。
        var port2 = new RecordingPort();
        var shortcutWithDest = new DutyFlowNode
        {
            Id = "sc_2", Kind = DutyFlowNodeKind.Shortcut, DataId = 2000700u, RequiresYesNo = true,
            Position = new DutyFlowVector3(0f, 1f, 0f), ExpectedDestination = new DutyFlowVector3(0f, 50f, 0f),
            TransitionMinDisplacementYalms = 12f
        };
        var engine2 = StartEngine(port2, new Vector3(0f, 50f, 0f), DutyFlowRoleCategory.Melee, shortcutWithDest, next);
        var early = engine2.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 50f, 0f)
        });
        Assert.Equal("after_sc", early.NodeId);
        Assert.Empty(port2.InteractCalls);
    }

    [Fact]
    public void VerticalLiftDoesNotAdvanceMidAirWithin5YalmsOrWhileBusy()
    {
        var port = new RecordingPort();
        var lift = new DutyFlowNode
        {
            Id = "lift_floor1", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Lift,
            DataId = 2000163u, Position = new DutyFlowVector3(-183.97f, 24.006f, -205.712f),
            ExpectedDestination = new DutyFlowVector3(-183.97f, -6.009f, -205.993f),
            TransitionMinDisplacementYalms = 28.5f, TransitionTimeoutSec = 30f
        };
        var next = new DutyFlowNode { Id = "floor2_exit", Position = new DutyFlowVector3(-171.58f, -7.86f, -207.59f) };
        var lever = new DutyFlowActor
        {
            GameObjectId = 163UL, DataId = 2000163u, Kind = DutyFlowActorKind.Interactable,
            Position = new Vector3(-183.97f, 24.006f, -205.712f), IsInteractable = true
        };
        var engine = StartEngine(port, new Vector3(-183.97f, 24.006f, -205.712f), DutyFlowRoleCategory.Melee, lift, next);

        var start = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1038u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-183.97f, 24.006f, -205.712f), NearbyActors = new[] { lever }
        });
        Assert.Equal(DutyFlowState.WaitingTransition, start.State);

        // 下降途中悬空 4.5y（Y=-1.5，曾被旧 5y 高度容差提前判落地）：必须保持等待。
        var midAir = engine.Tick(new DutyFlowContext
        {
            NowSec = 6f, TerritoryId = 1038u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(-183.97f, -1.5f, -205.99f)
        });
        Assert.Equal("lift_floor1", midAir.NodeId);
        Assert.Equal(DutyFlowState.WaitingTransition, midAir.State);

        // 已到底部高度但角色仍处于电梯占用动画中（IsPlayerBusy=true）：继续等待。
        var busyAtBottom = engine.Tick(new DutyFlowContext
        {
            NowSec = 8f, TerritoryId = 1038u, InDuty = true, IsDutyStarted = true,
            IsPlayerBusy = true,
            PlayerPosition = new Vector3(-183.97f, -6.0f, -205.99f)
        });
        Assert.Equal("lift_floor1", busyAtBottom.NodeId);

        // 电梯真正落底且解除占用后立即推进。
        var landed = engine.Tick(new DutyFlowContext
        {
            NowSec = 8.5f, TerritoryId = 1038u, InDuty = true, IsDutyStarted = true,
            IsPlayerBusy = false,
            PlayerPosition = new Vector3(-183.97f, -6.0f, -205.99f)
        });
        Assert.Equal("floor2_exit", landed.NodeId);
    }

    [Fact]
    public void PullAnchorAndTransitionChainWaypointsAndNextMovableNodeInSameTick()
    {
        var port = new RecordingPort();
        var pull1 = new DutyFlowNode
        {
            Id = "pull_1", Kind = DutyFlowNodeKind.PullAnchor,
            Waypoints = [new DutyFlowVector3(10f, 1f, 0f), new DutyFlowVector3(25f, 1f, 0f)],
            Position = new DutyFlowVector3(40f, 1f, 0f)
        };
        var pull2 = new DutyFlowNode
        {
            Id = "pull_2", Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(70f, 1f, 0f)
        };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), DutyFlowRoleCategory.Caster, pull1, pull2);

        // 到达 wp[0] 当帧直接发出 wp[1] 移动请求（不插入 MoveRequest.None 空停帧）。
        var atWp0 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(10f, 1f, 0f)
        });
        Assert.True(atWp0.MoveRequest.IsActive);
        Assert.Equal(new Vector3(25f, 1f, 0f), atWp0.MoveRequest.TargetPosition);

        // 到达 pull_1 终锚点当帧直接推进到 pull_2 并发出 pull_2 移动请求。
        var atPull1 = engine.Tick(new DutyFlowContext
        {
            NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(40f, 1f, 0f)
        });
        Assert.Equal("pull_2", atPull1.NodeId);
        Assert.True(atPull1.MoveRequest.IsActive);
        Assert.Equal(new Vector3(70f, 1f, 0f), atPull1.MoveRequest.TargetPosition);
    }

    [Fact]
    public void WalkThroughNudgeTransitionsSmoothlyWithoutLargeTargetJumps()
    {
        var warp = new DutyFlowNode
        {
            Id = "warp_smooth", Kind = DutyFlowNodeKind.Transition, DataId = 0u,
            Position = new DutyFlowVector3(0f, 1f, 0f),
            ExpectedDestination = new DutyFlowVector3(0f, 50f, 0f),
            TransitionTimeoutSec = 40f
        };
        var next = new DutyFlowNode { Id = "after", Position = new DutyFlowVector3(10f, 50f, 0f) };
        var engine = StartEngine(new RecordingPort(), new Vector3(0f, 1f, 10f), DutyFlowRoleCategory.Caster, warp, next);

        engine.Tick(new DutyFlowContext { NowSec = 0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 5f) });
        engine.Tick(new DutyFlowContext { NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, PlayerPosition = new Vector3(0f, 1f, 0f) });

        Vector3? prevTarget = null;
        for (var t = 4.5f; t <= 26f; t += 3.5f)
        {
            var step = engine.Tick(new DutyFlowContext
            {
                NowSec = t, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
                PlayerPosition = new Vector3(0f, 1f, 0f)
            });
            Assert.True(step.MoveRequest.IsActive);
            if (prevTarget is { } prev)
            {
                var jumpDist = Vector3.Distance(prev, step.MoveRequest.TargetPosition);
                // 相邻轻推相位跳变 <= 1.25y，远小于看门狗 2.0y 目标切换阈值。
                Assert.True(jumpDist < 1.5f, $"Unexpected nudge jump {jumpDist:F2}y from {prev} to {step.MoveRequest.TargetPosition}");
            }
            prevTarget = step.MoveRequest.TargetPosition;
        }
    }

    [Fact]
    public void InteractAddsHitboxRadiusEnforcesSettleAfterMacroMoveAndReturnDetectsEarlyWarp()
    {
        // 1) 大型机关碰撞半径 3.0y：玩家在 5.5y（<= 3.5 + 3.0 = 6.5y）即可停步静置并交互。
        var port = new RecordingPort();
        var bigGate = new DutyFlowNode
        {
            Id = "big_gate", Kind = DutyFlowNodeKind.Interactable, DataId = 2001000u,
            Position = new DutyFlowVector3(20f, 1f, 0f), MaxInteractDistanceYalms = 3.5f
        };
        var next = new DutyFlowNode { Id = "after", Position = new DutyFlowVector3(40f, 1f, 0f) };
        var gateActor = new DutyFlowActor
        {
            GameObjectId = 1000UL, DataId = 2001000u, Kind = DutyFlowActorKind.Interactable,
            Position = new Vector3(20f, 1f, 0f), HitboxRadiusYalms = 3.0f, IsInteractable = true
        };
        var engine = StartEngine(port, new Vector3(14.5f, 1f, 0f), DutyFlowRoleCategory.Melee, bigGate, next);

        // 首帧已在 5.5y 内，但上一帧仍在宏观移动（WasMacroMovingLastFrame=true）：强制 0.25s 静置后再提交交互。
        var settle = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            WasMacroMovingLastFrame = true,
            PlayerPosition = new Vector3(14.5f, 1f, 0f), NearbyActors = new[] { gateActor }
        });
        Assert.Equal(DutyFlowState.Interacting, settle.State);
        Assert.False(settle.MoveRequest.IsActive);
        Assert.Empty(port.InteractCalls);

        var submitted = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            WasMacroMovingLastFrame = false,
            PlayerPosition = new Vector3(14.5f, 1f, 0f), NearbyActors = new[] { gateActor }
        });
        Assert.Equal(DutyFlowState.Interacting, submitted.State);
        Assert.Single(port.InteractCalls);

        // 2) ExecuteReturn 在 WasMacroMovingLastFrame=true 时同样静置 0.25s，且无 ExpectedDestination 时可感知早传送。
        var retPort = new RecordingPort { OnReturn = () => DutyFlowPortResult.Waiting("Casting") };
        var retNode = new DutyFlowNode
        {
            Id = "ret", Kind = DutyFlowNodeKind.Transition, UseReturnSpell = true,
            Position = new DutyFlowVector3(30f, 1f, 0f), ExpectedDestination = null, TransitionMinDisplacementYalms = 12f
        };
        var retEngine = StartEngine(retPort, new Vector3(30f, 1f, 0f), DutyFlowRoleCategory.Melee, retNode, next);

        retEngine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            WasMacroMovingLastFrame = true,
            PlayerPosition = new Vector3(30f, 1f, 0f)
        });
        Assert.Equal(0, retPort.ReturnCalls);

        retEngine.Tick(new DutyFlowContext
        {
            NowSec = 1.3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(30f, 1f, 0f)
        });
        Assert.Equal(1, retPort.ReturnCalls);

        // 即使 TryUseReturn 一直返回 Waiting（未走弹窗），玩家瞬移回起点 (0,1,0) 仍立即推进。
        var warped = retEngine.Tick(new DutyFlowContext
        {
            NowSec = 2.0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal("after", warped.NodeId);
    }

    [Fact]
    public void HealerWaitUsesHysteresisAndSuspendsAutoTargetAlongWithBossWaitForParty()
    {
        var port = new RecordingPort();
        var pull = new DutyFlowNode { Id = "pull", Position = new DutyFlowVector3(50f, 1f, 0f) };
        var boss = new DutyFlowNode
        {
            Id = "boss", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16773u,
            Position = new DutyFlowVector3(50f, 1f, 0f), WaitForParty = true, PartyGatherDistanceYalms = 18f
        };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), DutyFlowRoleCategory.Melee, pull, boss);

        static DutyFlowActor HealerAt(float x) => new()
        {
            GameObjectId = 200UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(x, 1f, 0f), MpRatio = 1f
        };

        // 治疗距玩家 26y（> 25y）：进入等待并挂起自动选敌。
        var wait1 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerGameObjectId = 100UL, PlayerPosition = new Vector3(0f, 1f, 0f),
            PartyActors = new[] { HealerAt(-26f) }
        });
        Assert.False(wait1.MoveRequest.IsActive);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);

        // 治疗靠近到 22y（< 25y 但仍 > 18y 迟滞退出阈值）：保持等待，不发生边沿急停起步抖动。
        var wait2 = engine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerGameObjectId = 100UL, PlayerPosition = new Vector3(0f, 1f, 0f),
            PartyActors = new[] { HealerAt(-22f) }
        });
        Assert.False(wait2.MoveRequest.IsActive);

        // 治疗靠近到 17.5y（<= 18y）：退出等待恢复推进并恢复自动选敌。
        var resumed = engine.Tick(new DutyFlowContext
        {
            NowSec = 3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerGameObjectId = 100UL, PlayerPosition = new Vector3(0f, 1f, 0f),
            PartyActors = new[] { HealerAt(-17.5f) }
        });
        Assert.True(resumed.MoveRequest.IsActive);
        Assert.False(port.CombatStates[^1].SuspendAutoTarget);

        // BossArena WaitForParty 等待队友集合时同样必须挂起自动选敌。
        Assert.True(engine.JumpToNode(1, new Vector3(50f, 1f, 0f), 4f));
        var bossWait = engine.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerGameObjectId = 100UL, PlayerPosition = new Vector3(50f, 1f, 0f),
            PartyActors = new[] { HealerAt(20f) }
        });
        Assert.Equal(DutyFlowState.WaitingTransition, bossWait.State);
        Assert.True(port.CombatStates[^1].SuspendAutoTarget);
    }

    [Fact]
    public void PullCombatHoldDebouncesTransientDropWallToWallPushesAndBossArenaInsetsEntry()
    {
        // 1) NpcTankLead CombatHold 退出 0.6s 短防抖。
        var port = new RecordingPort();
        var pull = new DutyFlowNode
        {
            Id = "pull", Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(40f, 1f, 0f), PullPolicy = DutyPullPolicy.NpcTankLead
        };
        var engine = StartEngine(port, new Vector3(0f, 1f, 0f), DutyFlowRoleCategory.Caster, pull);

        var held = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal(DutyFlowState.CombatHold, held.State);

        // 脱战 0.3s（< 0.6s 防抖窗）：保持 CombatHold 不来回切 RunningNode。
        var debounce1 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.3f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal(DutyFlowState.CombatHold, debounce1.State);

        var debounce2 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.6f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal(DutyFlowState.CombatHold, debounce2.State);

        // 持续脱战满 0.6s（t=1.95s，距 1.3s 已 0.65s）：退出 CombatHold 恢复推进。
        var exited = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.95f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = false,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });
        Assert.Equal(DutyFlowState.RunningNode, exited.State);
        Assert.True(exited.MoveRequest.IsActive);

        // 2) WallToWall 坦克未到终锚点且安全时继续往前拉怪，到达终锚点后再停步清怪。
        var w2wPull = new DutyFlowNode
        {
            Id = "w2w", Kind = DutyFlowNodeKind.PullAnchor,
            Position = new DutyFlowVector3(40f, 1f, 0f), PullPolicy = DutyPullPolicy.WallToWall
        };
        var tankEngine = StartEngine(new RecordingPort(), new Vector3(0f, 1f, 0f), DutyFlowRoleCategory.Tank, w2wPull);
        var healerNear = new DutyFlowActor
        {
            GameObjectId = 201UL, Kind = DutyFlowActorKind.PartyMember, Role = DutyFlowRoleCategory.Healer,
            Position = new Vector3(5f, 1f, 0f), HpRatio = 1f, MpRatio = 1f
        };
        var pushing = tankEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerGameObjectId = 100UL, PlayerRole = DutyFlowRoleCategory.Tank,
            PlayerPosition = new Vector3(10f, 1f, 0f), PartyActors = new[] { healerNear }
        });
        Assert.Equal(DutyFlowState.RunningNode, pushing.State);
        Assert.True(pushing.MoveRequest.IsActive);
        Assert.Equal(new Vector3(40f, 1f, 0f), pushing.MoveRequest.TargetPosition);

        var arrivedWall = tankEngine.Tick(new DutyFlowContext
        {
            NowSec = 5f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerGameObjectId = 100UL, PlayerRole = DutyFlowRoleCategory.Tank,
            PlayerPosition = new Vector3(40f, 1f, 0f), PartyActors = new[] { healerNear with { Position = new Vector3(36f, 1f, 0f) } }
        });
        Assert.Equal(DutyFlowState.CombatHold, arrivedWall.State);
        Assert.False(arrivedWall.MoveRequest.IsActive);

        // 3) BossArena 进场内缩 2.5y 安全边距：踩在紫线边缘（r=19y < 20y 但 > 17.5y）仍继续走入，不提前停步。
        var bossNode = new DutyFlowNode
        {
            Id = "boss", Kind = DutyFlowNodeKind.BossArena, PrimaryBossDataId = 16773u,
            Position = new DutyFlowVector3(0f, 1f, 0f), WaitForParty = false,
            ArenaBounds = new DutyFlowArenaBounds { Shape = DutyArenaShape.Circle, Center = new DutyFlowVector3(0f, 1f, 0f), Radius = 20f }
        };
        var bossEngine = StartEngine(new RecordingPort(), new Vector3(25f, 1f, 0f), DutyFlowRoleCategory.Caster, bossNode);
        var atRim = bossEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerPosition = new Vector3(19.0f, 1f, 0f)
        });
        Assert.True(atRim.MoveRequest.IsActive);
        Assert.False(atRim.CombatAnchor.IsInsideBossArena);

        var safelyInside = bossEngine.Tick(new DutyFlowContext
        {
            NowSec = 2f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true, InCombat = true,
            PlayerPosition = new Vector3(16.5f, 1f, 0f)
        });
        Assert.False(safelyInside.MoveRequest.IsActive);
        Assert.Equal(DutyFlowState.CombatHold, safelyInside.State);
        Assert.True(safelyInside.CombatAnchor.IsInsideBossArena);
    }

    [Fact]
    public void OrchestratorClearsPrepMoveOnCutsceneResetsPrepOnEnterDutyAndShiftsPrepTimersOnPause()
    {
        var tempDir = Directory.CreateTempSubdirectory("ae4-df-w2a-orch-").FullName;
        try
        {
            var doc = new DutyFlowDocument
            {
                TerritoryId = 1040u, ContentFinderConditionId = 6u, DutyKey = "prep_test", MinLevel = 1,
                Nodes = [new DutyFlowNode { Id = "n1", Position = new DutyFlowVector3(20f, 1f, 0f) }]
            };
            File.WriteAllText(
                Path.Combine(tempDir, "1040.flow.json"),
                System.Text.Json.JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument));

            var catalog = new DutyFlowCatalog();
            Assert.Equal(1, catalog.LoadFromDirectory(tempDir));

            var prepPort = new StubPrepPort { Durability = new DutyDurabilitySnapshot(12, 10, 4, true) };
            var prepPlanner = new PrepAndRecoveryPlanner(prepPort);
            var flowEngine = new DutyFlowEngine(new RecordingPort());
            var orch = new DutyCycleOrchestrator(catalog, new StubCyclePort(), prepPlanner, flowEngine);

            var plan = new DutyCyclePlan
            {
                EntryMode = DutyEntryMode.DutySupport,
                PrepOptions = new DutyPrepOptions
                {
                    RepairMode = DutyRepairMode.NpcRepair,
                    RepairNpcApproachTimeoutSec = 10f
                }
            };
            var mender = new DutyFlowActor
            {
                GameObjectId = 77UL, Kind = DutyFlowActorKind.Npc, IsRepairNpc = true, IsInteractable = true,
                Position = new Vector3(20f, 1f, 0f)
            };

            orch.Start(plan, nowSec: 0f);
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 0.5f, PlayerPosition = Vector3.Zero } }); // Selecting -> Preparing
            orch.Tick(new DutyCycleContext { PlayerLevel = 90, IsDutyPanelOpen = true, FlowContext = new DutyFlowContext { NowSec = 1.0f, PlayerPosition = Vector3.Zero } }); // Checking -> Approaching

            var walking = orch.Tick(new DutyCycleContext
            {
                PlayerLevel = 90, IsDutyPanelOpen = true,
                FlowContext = new DutyFlowContext { NowSec = 2.0f, PlayerPosition = Vector3.Zero, NearbyActors = new[] { mender } }
            });
            Assert.Equal(DutyCycleState.Preparing, walking.State);
            Assert.True(walking.MoveRequest.IsActive);

            // 过场动画与切图期间不得泄漏脏主城修理移动请求。
            var inCutscene = orch.Tick(new DutyCycleContext
            {
                PlayerLevel = 90, IsDutyPanelOpen = true,
                FlowContext = new DutyFlowContext { NowSec = 2.5f, IsCutscene = true, PlayerPosition = Vector3.Zero, NearbyActors = new[] { mender } }
            });
            Assert.False(inCutscene.MoveRequest.IsActive);

            // 战备阶段暂停 30s（远超 10s 接近超时）再恢复：必须平移战备时间戳，不立即超时失败。
            orch.Pause(3.0f);
            var paused = orch.Tick(new DutyCycleContext
            {
                PlayerLevel = 90, IsDutyPanelOpen = true,
                FlowContext = new DutyFlowContext { NowSec = 33.0f, PlayerPosition = Vector3.Zero, NearbyActors = new[] { mender } }
            });
            Assert.False(paused.MoveRequest.IsActive);

            orch.Resume(new DutyFlowContext { NowSec = 33.0f, PlayerPosition = Vector3.Zero });
            var resumed = orch.Tick(new DutyCycleContext
            {
                PlayerLevel = 90, IsDutyPanelOpen = true,
                FlowContext = new DutyFlowContext { NowSec = 33.5f, PlayerPosition = Vector3.Zero, NearbyActors = new[] { mender } }
            });
            Assert.Equal(DutyCycleState.Preparing, resumed.State);
            Assert.True(resumed.MoveRequest.IsActive);

            // 战备中途进入副本：必须重置 _prepPlanner 避免脏态残留。
            var entered = orch.Tick(new DutyCycleContext
            {
                PlayerLevel = 90, IsDutyPanelOpen = true,
                FlowContext = new DutyFlowContext { NowSec = 34.0f, TerritoryId = 1040u, InDuty = true, IsDutyStarted = true, PlayerPosition = Vector3.Zero }
            });
            Assert.Equal(DutyCycleState.RunningDuty, entered.State);
            Assert.Equal(DutyPrepState.Idle, prepPlanner.State);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SkipPassedWaypointsGuardsAgainstThinWallHairpinAndDistantCorner()
    {
        // 1) 发卡弯/平行走廊隔薄墙：wp=(0,1,0) -> next=(10,1,0)，玩家在平行走廊 (4,1,5) 不可越墙跳过 wp。
        var hairpinNode = new DutyFlowNode
        {
            Id = "hairpin", Kind = DutyFlowNodeKind.PullAnchor,
            Waypoints = [new DutyFlowVector3(0f, 1f, 0f)],
            Position = new DutyFlowVector3(10f, 1f, 0f)
        };
        var hairpinEngine = StartEngine(new RecordingPort(), new Vector3(4f, 1f, 5f), DutyFlowRoleCategory.Caster, hairpinNode);
        var hairpinStep = hairpinEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(4f, 1f, 5f)
        });
        Assert.Equal(new Vector3(0f, 1f, 0f), hairpinStep.MoveRequest.TargetPosition);

        // 2) 远距折返拐角：wp=(0,1,0) -> next=(60,1,0)，玩家在 (35,1,2)（距 wp 35y > 25y 上限）不可跳过 wp。
        var farNode = new DutyFlowNode
        {
            Id = "far_corner", Kind = DutyFlowNodeKind.PullAnchor,
            Waypoints = [new DutyFlowVector3(0f, 1f, 0f)],
            Position = new DutyFlowVector3(60f, 1f, 0f)
        };
        var farEngine = StartEngine(new RecordingPort(), new Vector3(35f, 1f, 2f), DutyFlowRoleCategory.Caster, farNode);
        var farStep = farEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(35f, 1f, 2f)
        });
        Assert.Equal(new Vector3(0f, 1f, 0f), farStep.MoveRequest.TargetPosition);

        // 3) 真正沿走廊越过路点：wp=(0,1,0) -> next=(30,1,0)，玩家在 (12,1,2)（距 wp 12.2y <= 25y 且横向偏离 2y <= 6y）正常跳过 wp。
        var corridorNode = new DutyFlowNode
        {
            Id = "corridor", Kind = DutyFlowNodeKind.PullAnchor,
            Waypoints = [new DutyFlowVector3(0f, 1f, 0f)],
            Position = new DutyFlowVector3(30f, 1f, 0f)
        };
        var corridorEngine = StartEngine(new RecordingPort(), new Vector3(12f, 1f, 2f), DutyFlowRoleCategory.Caster, corridorNode);
        var corridorStep = corridorEngine.Tick(new DutyFlowContext
        {
            NowSec = 1f, TerritoryId = 1208u, InDuty = true, IsDutyStarted = true,
            PlayerPosition = new Vector3(12f, 1f, 2f)
        });
        Assert.Equal(new Vector3(30f, 1f, 0f), corridorStep.MoveRequest.TargetPosition);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PullAnchorWithCoincidentTransition_AdvancesWhenPlayerAlreadyLandedOnDestinationFloor(bool onSlope)
    {
        var port = new RecordingPort();
        var topPos = new DutyFlowVector3(0.132f, 631.666f, -10.891f);
        var lowerLanding = new DutyFlowVector3(0.918f, -700.022f, 45.484f);
        var downstreamPos = new DutyFlowVector3(2.101f, -700f, 26.014f);
        var engine = StartEngine(
            port,
            topPos.ToVector3(),
            DutyFlowRoleCategory.Ranged,
            new DutyFlowNode
            {
                Id = "wp_17",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = topPos,
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = 14f
            },
            new DutyFlowNode
            {
                Id = "trans_18",
                Kind = DutyFlowNodeKind.Transition,
                Position = topPos,
                ToleranceYalms = 2.5f,
                ExpectedDestination = lowerLanding,
                TransitionMinDisplacementYalms = 12f,
                TransitionTimeoutSec = 20f
            },
            new DutyFlowNode
            {
                Id = "pull_19",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = downstreamPos,
                ToleranceYalms = 2.5f
            });

        // A displacement beyond the destination floor tolerance cannot complete the transition.
        var step = engine.Tick(new DutyFlowContext
        {
            NowSec = 1f,
            TerritoryId = 1208u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = new Vector3(0.79f, -716f, 64.58f)
        });
        Assert.Equal("wp_17", engine.CurrentNodeId);
        Assert.Equal(topPos.ToVector3(), step.MoveRequest.TargetPosition);

        var landing = onSlope ? new Vector3(0.79f, -709.57f, 64.58f) : lowerLanding.ToVector3();
        var advanceStep = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.1f,
            TerritoryId = 1208u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = landing
        });
        Assert.Equal("trans_18", engine.CurrentNodeId);
        Assert.False(advanceStep.MoveRequest.IsActive);

        var completedTransStep = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.2f,
            TerritoryId = 1208u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = landing
        });
        Assert.Equal("pull_19", engine.CurrentNodeId);
        Assert.False(completedTransStep.MoveRequest.IsActive);

        var moveDownstreamStep = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.3f,
            TerritoryId = 1208u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = landing
        });
        Assert.Equal("pull_19", engine.CurrentNodeId);
        Assert.Equal(downstreamPos.ToVector3(), moveDownstreamStep.MoveRequest.TargetPosition);
    }
}
