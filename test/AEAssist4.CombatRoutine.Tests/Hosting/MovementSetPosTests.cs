using System.Numerics;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 副本流程 SetPos 坐标传送移动模式的单测与宿主闭环回归测试：
/// 覆盖传送/冷却/到达死区/高度差、抢占优先级、方向直行回退、TransitLockout 防误锁、
/// 提前转场防误跳与交互静置、看门狗失败中止、主城修理禁用、无 Navex 启动与脚本安全策略。
/// </summary>
public sealed class MovementSetPosTests
{
    private sealed class RecordingMovement(MockMemApiMovement inner) : IMemApiMovement
    {
        public MockMemApiMovement Inner { get; } = inner;
        public int MoveTowardsCallCount { get; private set; }
        public int MoveInDirectionCallCount { get; private set; }
        public Vector3? LastMoveInDirectionVector { get; private set; }
        public int JumpCallCount { get; private set; }
        public int SetPositionCallCount { get; private set; }
        public Vector3? LastSetPosition { get; private set; }

        public bool IsOverrideActive => Inner.IsOverrideActive;
        public Vector3? DesiredDirection => Inner.DesiredDirection;
        public Vector3? DesiredDestination => Inner.DesiredDestination;
        public bool IsMovementLocked() => Inner.IsMovementLocked();

        public void MoveInDirection(Vector3 worldDirection)
        {
            MoveInDirectionCallCount++;
            LastMoveInDirectionVector = worldDirection;
            Inner.MoveInDirection(worldDirection);
        }

        public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f)
        {
            MoveTowardsCallCount++;
            Inner.MoveTowards(worldDestination, arrivalToleranceYalms);
        }

        public void SetFacing(float radians) => Inner.SetFacing(radians);
        public void Stop() => Inner.Stop();

        public bool TryJump()
        {
            JumpCallCount++;
            return Inner.TryJump();
        }

        public float? GetMovementSpeed() => Inner.GetMovementSpeed();
        public bool IsManualMovementActive() => Inner.IsManualMovementActive();

        public bool TrySetPosition(Vector3 worldPosition)
        {
            SetPositionCallCount++;
            LastSetPosition = worldPosition;
            return Inner.TrySetPosition(worldPosition);
        }
    }

    private sealed class RecordingFlowPort : IDutyFlowPort
    {
        public List<(ulong ObjectId, uint DataId, DutyInteractableKind Kind)> InteractCalls { get; } = [];
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.ConfirmYesNo | DutyFlowCapabilities.UseReturn;

        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            InteractCalls.Add((gameObjectId, dataId, kind));
            return DutyFlowPortResult.Succeeded;
        }

        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Succeeded;
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Succeeded;
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Succeeded;
    }

    [Fact]
    public void SettingsNormalizeClampsCooldownAndRejectsInvalidMovementMode()
    {
        var settings = new DutyFlowSettings
        {
            MovementMode = (DutyFlowMovementMode)99,
            SetPosCooldownSec = 0.01f
        };
        settings.Normalize();
        Assert.Equal(DutyFlowMovementMode.Navex, settings.MovementMode);
        Assert.Equal(DutyFlowSettings.MinSetPosCooldownSec, settings.SetPosCooldownSec);

        settings.MovementMode = DutyFlowMovementMode.SetPos;
        settings.SetPosCooldownSec = 99f;
        settings.Normalize();
        Assert.Equal(DutyFlowMovementMode.SetPos, settings.MovementMode);
        Assert.Equal(DutyFlowSettings.MaxSetPosCooldownSec, settings.SetPosCooldownSec);

        settings.SetPosCooldownSec = float.NaN;
        settings.Normalize();
        Assert.Equal(DutyFlowSettings.DefaultSetPosCooldownSec, settings.SetPosCooldownSec);
        Assert.True(settings.SetPosPullNpc);

        settings.SetPosPullNpc = false;
        settings.Normalize();
        Assert.False(settings.SetPosPullNpc);
    }

    [Fact]
    public void MacroSetPosTeleportsRespectsCooldownDeadbandAndHeightDeltaWithoutCallingNavex()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockMovement = new MockMemApiMovement(world);
        var movement = new RecordingMovement(mockMovement);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);

        var dest1 = new Vector3(20f, 1f, 0f);
        var macro1 = new MacroMovementRequest(
            IsActive: true,
            Destination3D: dest1,
            StopDistanceYalms: 0.5f,
            SetPosCooldownSec: 0.30f,
            TravelMode: MacroTravelMode.SetPosTeleport);

        // 1. 首次传送成功，零 Navex 规划调用，并标记 MacroSetPos 与 WasMacroTeleportedLastFrame。
        var d1 = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro1, nowSec: 1.00f);
        Assert.Equal(MovementOwner.MacroNavex, d1.Owner);
        Assert.Equal(MovementLockReason.MacroSetPos, arbiter.LastLockReason);
        Assert.True(d1.TeleportApplied);
        Assert.False(d1.LocalMovementActive);
        Assert.True(arbiter.WasMacroDrivingMovement);
        Assert.True(arbiter.WasMacroTeleportedLastFrame);
        Assert.Equal(dest1, arbiter.LastTeleportDestination3D);
        Assert.Equal(dest1, world.Player.PositionYalms);
        Assert.Equal(1, movement.SetPositionCallCount);
        Assert.Equal(0, navigation.PlanCreateCount);
        Assert.False(MovementService.IsMacroMovementBlockedBy(arbiter, null));
        Assert.Equal(MovementMacroBlockKind.None, arbiter.MacroBlockKind);

        // 2. 同水平且同层已在到达死区内：不再触发传送，返回 WithinArrivalDeadband=true。
        var dArrived = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro1, nowSec: 1.50f);
        Assert.Equal(MovementLockReason.MacroSetPos, arbiter.LastLockReason);
        Assert.True(dArrived.WithinArrivalDeadband);
        Assert.False(dArrived.TeleportApplied);
        Assert.False(arbiter.WasMacroTeleportedLastFrame);
        Assert.Equal(1, movement.SetPositionCallCount);

        // 3. 水平重合但高度差 > 5y（不同楼层）：不视为已到达，须执行传送。
        var upperFloor = new Vector3(20f, 10f, 0f);
        var macroUpper = macro1 with { Destination3D = upperFloor };
        var dUpper = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macroUpper, nowSec: 1.60f);
        Assert.True(dUpper.TeleportApplied);
        Assert.Equal(upperFloor, world.Player.PositionYalms);
        Assert.Equal(2, movement.SetPositionCallCount);

        // 4. 冷却窗内（+0.10s < 0.30s）节流不传送；满冷却（+0.35s >= 0.30s）再次传送。
        var dest3 = new Vector3(45f, 10f, 0f);
        var macro3 = macro1 with { Destination3D = dest3 };
        var dCooldown = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro3, nowSec: 1.70f);
        Assert.False(dCooldown.TeleportApplied);
        Assert.Equal(MovementLockReason.MacroSetPos, arbiter.LastLockReason);
        Assert.False(MovementService.IsMacroMovementBlockedBy(arbiter, null));
        Assert.Equal(2, movement.SetPositionCallCount);

        var dAfterCooldown = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in macro3, nowSec: 1.95f);
        Assert.True(dAfterCooldown.TeleportApplied);
        Assert.Equal(dest3, world.Player.PositionYalms);
        Assert.Equal(3, movement.SetPositionCallCount);
        Assert.Equal(0, navigation.PlanCreateCount);
    }

    [Fact]
    public void HigherPriorityOwnersAndCastHoldStrictlyPreemptMacroSetPos()
    {
        var macroSetPos = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(25f, 0f, 0f),
            StopDistanceYalms: 0.5f,
            TravelMode: MacroTravelMode.SetPosTeleport);

        // 1. UserManualOverride
        var manualWorld = new SimulatedCombatWorld();
        var manualMock = new MockMemApiMovement(manualWorld) { SimulatedUserManualOverride = true };
        var manualRec = new RecordingMovement(manualMock);
        var manualArbiter = new MovementArbiter(manualRec, new MockMemApiNavigation(manualWorld));
        var dManual = manualArbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macroSetPos, nowSec: 1.0f);
        Assert.Equal(MovementOwner.UserManualOverride, dManual.Owner);
        Assert.Equal(0, manualRec.SetPositionCallCount);

        // 2. TransitLockout (airborne/transit)
        var transitWorld = new SimulatedCombatWorld();
        var transitRec = new RecordingMovement(new MockMemApiMovement(transitWorld));
        var transitArbiter = new MovementArbiter(transitRec, new MockMemApiNavigation(transitWorld));
        var dTransit = transitArbiter.Update(
            Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macroSetPos,
            nowSec: 1.0f, isAirborneOrTransit: true, transitLockRemainingSec: 0.4f);
        Assert.Equal(MovementOwner.TransitLockout, dTransit.Owner);
        Assert.Equal(MovementLockReason.AirborneOrTransit, transitArbiter.LastLockReason);
        Assert.Equal(0, transitRec.SetPositionCallCount);

        // 3. GameControl (IsMovementLocked)
        var lockWorld = new SimulatedCombatWorld();
        var lockMock = new MockMemApiMovement(lockWorld) { SimulatedMovementLock = true };
        var lockRec = new RecordingMovement(lockMock);
        var lockArbiter = new MovementArbiter(lockRec, new MockMemApiNavigation(lockWorld));
        var dLock = lockArbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macroSetPos, nowSec: 1.0f);
        Assert.Equal(MovementOwner.TransitLockout, dLock.Owner);
        Assert.Equal(MovementLockReason.GameControl, lockArbiter.LastLockReason);
        Assert.Equal(0, lockRec.SetPositionCallCount);

        // 4. MicroSolver
        var microWorld = new SimulatedCombatWorld();
        var microRec = new RecordingMovement(new MockMemApiMovement(microWorld));
        var microArbiter = new MovementArbiter(microRec, new MockMemApiNavigation(microWorld));
        var microReq = new MicroMovementRequest(true, true, new Vector3(5f, 0f, 0f));
        var dMicro = microArbiter.Update(Vector3.Zero, in microReq, in macroSetPos, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MicroSolver, dMicro.Owner);
        Assert.Equal(0, microRec.SetPositionCallCount);

        // 5. ExternalFacing
        var faceWorld = new SimulatedCombatWorld();
        var faceRec = new RecordingMovement(new MockMemApiMovement(faceWorld));
        var faceArbiter = new MovementArbiter(faceRec, new MockMemApiNavigation(faceWorld));
        var extFace = new ExternalFacingRequest(IsActive: true, FacingRadians: 1.2f, SuppressMovementWhileLocked: true);
        var dFace = faceArbiter.Update(
            Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macroSetPos,
            nowSec: 1.0f, externalFacing: in extFace);
        Assert.Equal(MovementLockReason.ExternalFacing, faceArbiter.LastLockReason);
        Assert.Equal(0, faceRec.SetPositionCallCount);

        // 6. CombatPositioning
        var cpWorld = new SimulatedCombatWorld();
        var cpRec = new RecordingMovement(new MockMemApiMovement(cpWorld));
        var cpArbiter = new MovementArbiter(cpRec, new MockMemApiNavigation(cpWorld));
        var cpReq = new CombatPositioningRequest(true, new Vector3(8f, 0f, 0f), 0.5f, PreferNavex: false, RequireCastProtection: false, Reason: "melee_engage");
        var dCp = cpArbiter.Update(Vector3.Zero, MicroMovementRequest.None, in cpReq, in macroSetPos, nowSec: 1.0f);
        Assert.Equal(MovementOwner.CombatPositioning, dCp.Owner);
        Assert.Equal(0, cpRec.SetPositionCallCount);

        // 7. MacroCastHold (casting outside slidecast & channel freeze)
        var castWorld = new SimulatedCombatWorld();
        var castRec = new RecordingMovement(new MockMemApiMovement(castWorld));
        var castArbiter = new MovementArbiter(castRec, new MockMemApiNavigation(castWorld));
        var dCast = castArbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macroSetPos, nowSec: 1.0f, isCastingOutsideSlidecast: true);
        Assert.Equal(MovementLockReason.MacroCastHold, castArbiter.LastLockReason);
        Assert.Equal(0, castRec.SetPositionCallCount);

        var dChannel = castArbiter.Update(
            Vector3.Zero, MicroMovementRequest.None, CombatPositioningRequest.None, in macroSetPos,
            nowSec: 1.5f, isChannelFreezeActive: true);
        Assert.Equal(MovementLockReason.MacroCastHold, castArbiter.LastLockReason);
        Assert.Equal(0, castRec.SetPositionCallCount);
    }

    [Fact]
    public void MacroSetPosWithDirectMoveDirectionNeverTeleportsAndFallsBackToMoveInDirection()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var rec = new RecordingMovement(new MockMemApiMovement(world));
        var nav = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(rec, nav);

        var heading = Vector3.UnitX;
        var macro = new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(100f, 0f, 0f),
            StopDistanceYalms: 0.35f,
            DirectMoveDirection3D: heading,
            TravelMode: MacroTravelMode.SetPosTeleport);

        var decision = arbiter.Update(Vector3.Zero, MicroMovementRequest.None, in macro, nowSec: 1.0f);
        Assert.Equal(MovementOwner.MacroNavex, decision.Owner);
        Assert.Equal(MovementLockReason.MacroDirect, arbiter.LastLockReason);
        Assert.False(decision.TeleportApplied);
        Assert.True(decision.LocalMovementActive);
        Assert.Equal(0, rec.SetPositionCallCount);
        Assert.Equal(0, nav.PlanCreateCount);
        Assert.Equal(1, rec.MoveInDirectionCallCount);
        Assert.Equal(heading, rec.LastMoveInDirectionVector);
    }

    [Fact]
    public void MovementServiceDoesNotFalseTriggerTransitLockoutOnSelfSetPosWhileRealJumping61StillLocks()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 0f, 0f) });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;

        var mockMovement = new MockMemApiMovement(world);
        var mockNav = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(mockMovement, mockNav);
        var macroSource = new MutableMacroSource();
        var microSource = new StaticMicroSource();
        var patchSampler = new RollingPatchSampler(mockNav, new RollingWalkablePatch());
        var aura = new StubAura();
        using var service = new MovementService(
            config,
            arbiter,
            patchSampler,
            microSource,
            macroSource,
            new MockMemApiDuty(world),
            arbiter.MacroNavexController,
            host.ObjectTable,
            world.Clock,
            condition: host.Condition,
            auras: aura);

        // Frame 1: SetPos 从 (0, 0, 0) 跳 25y 水平 + 8y 垂直（同时超过 12y 水平与 4y 垂直阈）。
        var target = new Vector3(25f, 8f, 0f);
        macroSource.Current = new MacroMovementRequest(true, target, StopDistanceYalms: 0.5f, TravelMode: MacroTravelMode.SetPosTeleport);
        service.OnFrameworkUpdate();
        Assert.Equal(target, world.Player.PositionYalms);
        Assert.False(service.IsInTransitLockout);
        Assert.Equal(MovementLockReason.MacroSetPos, service.LastLockReason);

        // Frame 2: 下一帧在落地坐标上采样，绝不能误触发 TransitLockout！
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.NotEqual(MovementOwner.TransitLockout, service.CurrentOwner);

        // Frame 3: 真实跳板 Jumping61 仍必须立即进入 TransitLockout。
        host.MockCondition.IsJumping61 = true;
        aura.Flags = PlayerLocomotionFlags.IsSpecialJumping;
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.True(service.IsInTransitLockout);
        Assert.Equal(MovementOwner.TransitLockout, service.CurrentOwner);
        Assert.Equal(MovementLockReason.AirborneOrTransit, service.LastLockReason);
    }

    [Fact]
    public void DutyFlowEngineDoesNotFalseSkipShortcutOnLargeSetPosApproachAndStillSettlesBeforeInteract()
    {
        var port = new RecordingFlowPort();
        var shortcutPos = new DutyFlowVector3(25f, 0f, 0f);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "setpos_shortcut_test",
            AllowZeroElevation = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "shortcut_1",
                    Kind = DutyFlowNodeKind.Shortcut,
                    Position = shortcutPos,
                    DataId = 2000700u,
                    SearchRadiusYalms = 15f,
                    MaxInteractDistanceYalms = 3.5f,
                    TransitionMinDisplacementYalms = 12f
                },
                new DutyFlowNode
                {
                    Id = "after_shortcut",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(80f, 0f, 0f)
                }
            ]
        };

        var engine = new DutyFlowEngine(port);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 0f, 0f), nowSec: 0f).IsValid);

        var shortcutActor = new DutyFlowActor
        {
            GameObjectId = 7001UL,
            DataId = 2000700u,
            Kind = DutyFlowActorKind.Shortcut,
            Position = shortcutPos.ToVector3(),
            IsInteractable = true
        };

        // Frame 1: 距离捷径 25y，引擎请求移动接近。
        var s1 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.0f,
            TerritoryId = 1040u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = Vector3.Zero,
            NearbyActors = new[] { shortcutActor }
        });
        Assert.Equal(0, s1.NodeIndex);
        Assert.True(s1.MoveRequest.IsActive);
        Assert.Equal(shortcutPos.ToVector3(), s1.MoveRequest.TargetPosition);

        // Frame 2: SetPos 单帧传送 25y 抵达捷径（WasMacroTeleportedLastFrame=true）：
        // 绝不得误触 HasEarlyTransitionCompleted.singleTickJump 跳过捷径，且首帧进入 0.25s 静置不立即交互。
        var s2 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.05f,
            TerritoryId = 1040u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = shortcutPos.ToVector3(),
            WasMacroMovingLastFrame = true,
            WasMacroTeleportedLastFrame = true,
            NearbyActors = new[] { shortcutActor }
        });
        Assert.Equal(0, s2.NodeIndex);
        Assert.Equal(DutyFlowState.Interacting, s2.State);
        Assert.Empty(port.InteractCalls);

        // Frame 3: 0.25s 静置尚未满（+0.15s），仍不提交交互。
        var s3 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.20f,
            TerritoryId = 1040u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = shortcutPos.ToVector3(),
            NearbyActors = new[] { shortcutActor }
        });
        Assert.Equal(0, s3.NodeIndex);
        Assert.Empty(port.InteractCalls);

        // Frame 4: 0.25s 静置期满（+0.30s），正常提交捷径交互。
        var s4 = engine.Tick(new DutyFlowContext
        {
            NowSec = 1.35f,
            TerritoryId = 1040u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = shortcutPos.ToVector3(),
            NearbyActors = new[] { shortcutActor }
        });
        Assert.Equal(0, s4.NodeIndex);
        Assert.Single(port.InteractCalls);
        Assert.Equal(7001UL, port.InteractCalls[0].ObjectId);
    }

    [Fact]
    public void StuckWatchdogAbortsWhenSetPosFailsAndArbiterIgnoresDeflectAndJump()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockMovement = new MockMemApiMovement(world) { SimulatedSetPositionFailure = true };
        var rec = new RecordingMovement(mockMovement);
        var arbiter = new MovementArbiter(rec, new MockMemApiNavigation(world));

        var watchdog = new StuckWatchdog(StuckWatchdogConfig.Default with { AbortAfterSec = 15f });
        var port = new RecordingFlowPort();
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            DutyKey = "setpos_stuck_test",
            AllowZeroElevation = true,
            Nodes =
            [
                new DutyFlowNode
                {
                    Id = "pull_1",
                    Kind = DutyFlowNodeKind.PullAnchor,
                    Position = new DutyFlowVector3(30f, 0f, 0f)
                }
            ]
        };
        var engine = new DutyFlowEngine(port, watchdog);
        Assert.True(engine.Start(doc, DutyFlowRoleCategory.Melee, Vector3.Zero, nowSec: 0f).IsValid);

        DutyFlowStepResult lastStep = default;
        for (var sec = 0.5f; sec <= 20f; sec += 0.5f)
        {
            var fb = arbiter.GetMacroFeedback();
            var blockKind = fb.BlockKind switch
            {
                MovementMacroBlockKind.ExternalPreemption => MacroNavigationBlockKind.ExternalPreemption,
                MovementMacroBlockKind.NavexPlanning => MacroNavigationBlockKind.NavexPlanning,
                MovementMacroBlockKind.NavexFailed => MacroNavigationBlockKind.NavexFailed,
                MovementMacroBlockKind.NavexPartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
                _ => MacroNavigationBlockKind.None
            };

            lastStep = engine.Tick(new DutyFlowContext
            {
                NowSec = sec,
                TerritoryId = 1040u,
                InDuty = true,
                IsDutyStarted = true,
                PlayerPosition = world.Player.PositionYalms,
                MacroBlockKind = blockKind,
                IsMovementBlockedExternally = blockKind == MacroNavigationBlockKind.ExternalPreemption,
                WasMacroMovingLastFrame = fb.WasMacroDrivingMovement,
                WasMacroTeleportedLastFrame = fb.WasMacroTeleported
            });

            if (lastStep.ShouldAbortDuty)
                break;

            var req = new MacroMovementRequest(
                IsActive: lastStep.MoveRequest.IsActive,
                Destination3D: lastStep.MoveRequest.TargetPosition,
                StopDistanceYalms: lastStep.MoveRequest.StopDistanceYalms,
                ForceReplan: lastStep.MoveRequest.ShouldReplan,
                ShouldJump: lastStep.MoveRequest.ShouldJump,
                DeflectDirection3D: new Vector3(lastStep.MoveRequest.DeflectDirectionXZ.X, 0f, lastStep.MoveRequest.DeflectDirectionXZ.Y),
                TravelMode: MacroTravelMode.SetPosTeleport);
            arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in req, nowSec: sec);
        }

        Assert.Equal(DutyFlowState.Failed, lastStep.State);
        Assert.Equal(DutyFlowFailureReason.StuckAbort, lastStep.FailureReason);
        Assert.True(lastStep.ShouldAbortDuty);
        Assert.True(rec.SetPositionCallCount > 0);
        // SetPos 模式严禁因看门狗微偏或跳跃而侧偏/起跳。
        Assert.Equal(0, rec.JumpCallCount);
        Assert.Equal(0, rec.MoveInDirectionCallCount);
    }

    [Fact]
    public void DutyFlowServiceRestrictsSetPosToInDutyAndKeepsCityRepairWalking()
    {
        var flowsDir = Directory.CreateTempSubdirectory("ae4-setpos-host-").FullName;
        try
        {
            const uint dutyTerritory = 1040u;
            const uint cityTerritory = 132u;
            File.WriteAllText(
                Path.Combine(flowsDir, $"{dutyTerritory}.flow.json"),
                $$"""
                {
                  "schemaVersion": 1,
                  "territoryId": {{dutyTerritory}},
                  "contentFinderConditionId": 6,
                  "dutyKey": "setpos_test_duty",
                  "displayName": "SetPos Test Duty",
                  "minLevel": 1,
                  "partySize": 4,
                  "supportsDutySupport": true,
                  "supportsTrust": false,
                  "supportsDutyFinder": true,
                  "allowZeroElevation": true,
                  "nodes": [
                    { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 0, "z": 0 } }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir;
            config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
            config.DutyFlow.SetPosCooldownSec = 0.25f;
            var plan = config.DutyFlow.GetActiveRunPlan();
            plan.SelectionMode = DutySelectionMode.SpecificDuty;
            plan.TargetTerritoryId = dutyTerritory;
            plan.TargetConditionId = 6u;
            plan.TargetDutyKey = "setpos_test_duty";
            plan.RepairMode = DutyRepairMode.NpcRepair;
            plan.RepairThresholdPercent = 50;
            services.AddSingleton(config);

            using var provider = services.BuildServiceProvider();
            var routine = provider.GetRequiredService<CombatRoutineService>();
            var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
            var timeline = provider.GetRequiredService<TimelineInterpreter>();
            var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var movementService = provider.GetRequiredService<MovementService>();
            var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
            var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
            var mockControl = Assert.IsType<MockMemApiDutyControl>(provider.GetRequiredService<IMemApiDutyControl>());
            var mockRepair = Assert.IsType<MockMemApiNpcRepair>(provider.GetRequiredService<IMemApiNpcRepair>());
            mockNav.IsAvailable = false;

            void StepFrame(long dtMs = 100)
            {
                world.Advance(dtMs);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
                ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
            }

            // 1. 副本外主城修理 NPC 步行：绝不使用 SetPos！
            mockControl.Durability = new EquipmentDurabilitySummary(12, 10, 4, false);
            mockRepair.RepairNpcDataIds.Add(1000215u);
            world.SetHeader(cityTerritory, 1);
            world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, Level = 90 });
            world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.None, IsDutyStarted = null });
            world.AddInteractable(8801UL, 1000215u, SimObjectKind.EventNpc, new Vector3(20f, 0f, 0f), "Mender");

            dutyService.StartCycle();
            var sawCityRepairMove = false;
            for (var i = 0; i < 8; i++)
            {
                StepFrame();
                if (dutyService.LatestMacroRequest.IsActive)
                {
                    sawCityRepairMove = true;
                    Assert.False(dutyService.LatestMacroRequest.UsesSetPos);
                }
            }

            Assert.True(sawCityRepairMove);
            Assert.Equal(0, mockMovement.SetPositionCallCount);

            // 2. 进入副本后：启用 SetPos 直接传送至路点，不触发冲刺，且无 Navex 仍可正常推进。
            dutyService.AbortCycle();
            mockControl.Durability = new EquipmentDurabilitySummary(12, 100, 0, false);
            world.SetHeader(dutyTerritory, 2);
            world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, Level = 90 });
            world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

            dutyService.StartCycle();
            var sawDutySetPos = false;
            for (var i = 0; i < 6; i++)
            {
                world.Advance(100);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
                if (dutyService.LatestMacroRequest.IsActive)
                {
                    Assert.True(dutyService.LatestMacroRequest.UsesSetPos);
                    Assert.False(dutyService.LatestRequestSprint);
                    sawDutySetPos = true;
                }
                ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
            }

            Assert.True(sawDutySetPos);
            Assert.True(mockMovement.SetPositionCallCount >= 1);
            Assert.Equal(new Vector3(30f, 0f, 0f), world.Player.PositionYalms);
            Assert.False(movementService.IsInTransitLockout);

            // 3. Debug RPC 暴露 movement.mode = "SetPos"、setPosPullNpc 与 document.requiresDirectTeleport。
            var debugProvider = Assert.Single(provider.GetServices<IDebugStateProvider>().OfType<DutyFlowDebugStateProvider>());
            var json = new JsonObject();
            Assert.True(debugProvider.Project(DutyFlowDebugStateProvider.SectionName, json, DebugProjectionLimits.Default));
            Assert.Equal("SetPos", json["movement"]?["mode"]?.GetValue<string>());
            Assert.True(json["movement"]?["setPosPullNpc"]?.GetValue<bool>());
            Assert.False(json["document"]?["requiresDirectTeleport"]?.GetValue<bool>());
        }
        finally
        {
            if (Directory.Exists(flowsDir))
                Directory.Delete(flowsDir, recursive: true);
        }
    }

    [Fact]
    public void DutyFlowModuleAllowsStartWithoutNavexInSetPosModeAndScriptSafetyStillBlocksSetPos()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        services.AddSingleton(config);

        using var provider = services.BuildServiceProvider();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        var module = new DutyFlowModule(
            config,
            host.PluginInterface,
            provider.GetRequiredService<DutyFlowService>(),
            provider.GetRequiredService<MovementArbiter>(),
            provider.GetRequiredService<IMemApiData>(),
            provider.GetRequiredService<IMemApiAction>(),
            provider.GetRequiredService<IMemApiIcon>(),
            provider.GetRequiredService<IMemApiTextures>(),
            world.Clock,
            provider.GetRequiredService<MacroNavexController>(),
            navigation: mockNav);

        // 默认 Navex 模式下无 Navex 不允许启动；切到 SetPos 模式后无 Navex 允许启动。
        Assert.Equal(DutyFlowMovementMode.Navex, config.DutyFlow.MovementMode);
        Assert.False(module.CanMoveInCurrentMode());

        config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        Assert.True(module.CanMoveInCurrentMode());

        // 真实 MemApiMovement 在离线/零地址或非法坐标下零异常返回 false。
        using var prodMovement = new MemApiMovement(host.GameInteropProvider, host.ObjectTable, host.GameConfig, host.Framework, host.DataManager, host.Condition);
        Assert.False(prodMovement.TrySetPosition(new Vector3(1f, 2f, 3f)));
        Assert.False(prodMovement.TrySetPosition(new Vector3(float.NaN, 0f, 0f)));

        // Roslyn 脚本安全策略继续严格禁用 SetPos / SetPosition。
        var dutyFlowPolicy = ScriptSafetyPolicy.CreateDutyFlowPolicy();
        Assert.Contains("SetPos", (IReadOnlySet<string>)dutyFlowPolicy.ForbiddenMemberNames);
        Assert.Contains("SetPosition", (IReadOnlySet<string>)dutyFlowPolicy.ForbiddenMemberNames);
        var trustPolicy = ScriptSafetyPolicy.CreateTrustPolicy();
        Assert.Contains("SetPos", (IReadOnlySet<string>)trustPolicy.ForbiddenMemberNames);
        Assert.Contains("SetPosition", (IReadOnlySet<string>)trustPolicy.ForbiddenMemberNames);
    }

    [Fact]
    public void WalkThroughTransitionNudgeUnderSetPosModeRoutesViaDirectWalkInsteadOfTeleport()
    {
        var flowsDir = Directory.CreateTempSubdirectory("ae4-setpos-portal-").FullName;
        try
        {
            const uint dutyTerritory = 1040u;
            File.WriteAllText(
                Path.Combine(flowsDir, $"{dutyTerritory}.flow.json"),
                $$"""
                {
                  "schemaVersion": 1,
                  "territoryId": {{dutyTerritory}},
                  "contentFinderConditionId": 6,
                  "dutyKey": "setpos_portal_duty",
                  "displayName": "SetPos Portal Duty",
                  "minLevel": 1,
                  "partySize": 4,
                  "supportsDutySupport": true,
                  "supportsTrust": false,
                  "supportsDutyFinder": true,
                  "allowZeroElevation": true,
                  "nodes": [
                    {
                      "id": "portal_1",
                      "kind": "Transition",
                      "position": { "x": 20, "y": 0, "z": 0 },
                      "toleranceYalms": 2.0,
                      "dataId": 0,
                      "transitionTimeoutSec": 20
                    },
                    {
                      "id": "after_portal",
                      "kind": "PullAnchor",
                      "position": { "x": 80, "y": 0, "z": 0 }
                    }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir;
            config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
            var plan = config.DutyFlow.GetActiveRunPlan();
            plan.SelectionMode = DutySelectionMode.SpecificDuty;
            plan.TargetTerritoryId = dutyTerritory;
            plan.TargetConditionId = 6u;
            plan.TargetDutyKey = "setpos_portal_duty";
            services.AddSingleton(config);

            using var provider = services.BuildServiceProvider();
            var routine = provider.GetRequiredService<CombatRoutineService>();
            var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
            var timeline = provider.GetRequiredService<TimelineInterpreter>();
            var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var movementService = provider.GetRequiredService<MovementService>();
            var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
            var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
            mockNav.IsAvailable = false;

            world.SetHeader(dutyTerritory, 1);
            world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, Level = 90 });
            world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.InProgress, IsDutyStarted = true });

            dutyService.StartCycle();

            // 1. 先 SetPos 传送到步行踩点转场中心 (20, 0, 0)。
            for (var i = 0; i < 4; i++)
            {
                world.Advance(100);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
                ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
            }

            Assert.Equal(1, mockMovement.SetPositionCallCount);
            Assert.Equal(new Vector3(20f, 0f, 0f), world.Player.PositionYalms);

            // 2. 等待超过 3s 触发 WalkThroughTransitionNudge：必须以 DirectMoveDirection3D 走 MacroDirect 轻推，绝不再次 SetPos。
            var sawDirectNudge = false;
            for (var i = 0; i < 40; i++)
            {
                world.Advance(100);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
                ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
                if (dutyService.LatestMacroRequest.IsActive && dutyService.LatestMacroRequest.DirectMoveDirection3D.LengthSquared() > 1e-6f)
                {
                    Assert.False(dutyService.LatestMacroRequest.UsesSetPos);
                    Assert.True(dutyService.LatestMacroRequest.BypassesNavmesh);
                    Assert.Equal(MovementLockReason.MacroDirect, movementService.LastLockReason);
                    sawDirectNudge = true;
                    break;
                }
            }

            Assert.True(sawDirectNudge);
            Assert.Equal(1, mockMovement.SetPositionCallCount);
        }
        finally
        {
            if (Directory.Exists(flowsDir))
                Directory.Delete(flowsDir, recursive: true);
        }
    }

    [Fact]
    public void MovementServiceSuppressesTransitLockoutOnOneFrameLagAndServerSnapBackWithoutFreezingWatchdog()
    {
        var world = new SimulatedCombatWorld();
        var origin = new Vector3(0f, 0f, 0f);
        var target = new Vector3(25f, 8f, 0f);
        world.SetPlayer(world.Player with { PositionYalms = origin });
        using var host = new MockDalamudHost(world);

        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;

        var delayedMovement = new DelayedSetPosMovement(new MockMemApiMovement(world));
        var mockNav = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(delayedMovement, mockNav);
        var macroSource = new MutableMacroSource
        {
            Current = new MacroMovementRequest(true, target, StopDistanceYalms: 0.5f, SetPosCooldownSec: 0.30f, TravelMode: MacroTravelMode.SetPosTeleport)
        };
        var patchSampler = new RollingPatchSampler(mockNav, new RollingWalkablePatch());
        var aura = new StubAura();
        using var service = new MovementService(
            config,
            arbiter,
            patchSampler,
            new StaticMicroSource(),
            macroSource,
            new MockMemApiDuty(world),
            arbiter.MacroNavexController,
            host.ObjectTable,
            world.Clock,
            condition: host.Condition,
            auras: aura);

        // Frame 1: 触发 SetPos，但模拟客户端位置滞后一帧（仍位于 origin）。
        service.OnFrameworkUpdate();
        Assert.Equal(1, delayedMovement.SetPositionCallCount);
        Assert.Equal(origin, world.Player.PositionYalms);
        Assert.False(service.IsInTransitLockout);

        // Frame 2: 客户端本帧仍上报 origin（1 帧延迟）——不得误触发 TransitLockout！
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.NotEqual(MovementOwner.TransitLockout, service.CurrentOwner);
        Assert.False(service.IsMacroMovementBlocked);

        // Frame 3: 客户端延迟到达 target —— 匹配自传送目标并消费 arrivalPending，不得触发 TransitLockout！
        world.SetPlayer(world.Player with { PositionYalms = target });
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.NotEqual(MovementOwner.TransitLockout, service.CurrentOwner);
        Assert.False(service.IsMacroMovementBlocked);

        // Frame 4: 服务端将角色回弹至 origin —— 匹配 snapBackArmed 并消费，不得触发 TransitLockout，也不得冻结看门狗！
        world.SetPlayer(world.Player with { PositionYalms = origin });
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.NotEqual(MovementOwner.TransitLockout, service.CurrentOwner);
        Assert.Equal(MovementMacroBlockKind.None, service.MacroBlockKind);
        Assert.False(service.IsMacroMovementBlocked);

        // Frame 5: 抑制窗口已消费完毕，此时发生非自发异常跳变（如外部传送至全新坐标）仍须立即进入 TransitLockout。
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(80f, 15f, 0f) });
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.True(service.IsInTransitLockout);
        Assert.Equal(MovementOwner.TransitLockout, service.CurrentOwner);
        Assert.Equal(MovementLockReason.AirborneOrTransit, service.LastLockReason);
    }

    [Fact]
    public void DutyFlowServicePreservesMacroTeleportFlagAcrossMissedCombatFrameOnShortcutApproach()
    {
        var flowsDir = Directory.CreateTempSubdirectory("ae4-setpos-missedframe-").FullName;
        try
        {
            const uint dutyTerritory = 1040u;
            const uint shortcutDataId = 2000700u;
            const ulong shortcutObjectId = 7123UL;
            File.WriteAllText(
                Path.Combine(flowsDir, $"{dutyTerritory}.flow.json"),
                $$"""
                {
                  "schemaVersion": 1,
                  "territoryId": {{dutyTerritory}},
                  "contentFinderConditionId": 6,
                  "dutyKey": "setpos_missed_frame_shortcut",
                  "displayName": "SetPos Missed Frame Shortcut",
                  "minLevel": 1,
                  "partySize": 4,
                  "supportsDutySupport": true,
                  "supportsTrust": false,
                  "supportsDutyFinder": true,
                  "allowZeroElevation": true,
                  "nodes": [
                    {
                      "id": "shortcut_1",
                      "kind": "Shortcut",
                      "position": { "x": 25, "y": 0, "z": 0 },
                      "dataId": {{shortcutDataId}},
                      "searchRadiusYalms": 15,
                      "maxInteractDistanceYalms": 3.5,
                      "transitionMinDisplacementYalms": 12
                    },
                    {
                      "id": "after_shortcut",
                      "kind": "PullAnchor",
                      "position": { "x": 80, "y": 0, "z": 0 }
                    }
                  ]
                }
                """);

            var world = new SimulatedCombatWorld();
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            config.DutyFlow.CustomFlowsDirectory = flowsDir;
            config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
            var plan = config.DutyFlow.GetActiveRunPlan();
            plan.SelectionMode = DutySelectionMode.SpecificDuty;
            plan.TargetTerritoryId = dutyTerritory;
            plan.TargetConditionId = 6u;
            plan.TargetDutyKey = "setpos_missed_frame_shortcut";
            services.AddSingleton(config);

            using var provider = services.BuildServiceProvider();
            var routine = provider.GetRequiredService<CombatRoutineService>();
            var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
            var timeline = provider.GetRequiredService<TimelineInterpreter>();
            var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var movementService = provider.GetRequiredService<MovementService>();
            var arbiter = provider.GetRequiredService<MovementArbiter>();
            var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
            var mockInteraction = Assert.IsType<MockMemApiWorldInteraction>(provider.GetRequiredService<IMemApiWorldInteraction>());
            var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
            mockNav.IsAvailable = false;

            world.SetHeader(dutyTerritory, 1);
            world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, Level = 90 });
            world.SetEncounter(world.Encounter with { InCombat = false, DutyState = DutyState.InProgress, IsDutyStarted = true });
            world.AddEventObject(shortcutObjectId, shortcutDataId, new Vector3(25f, 0f, 0f), "Shortcut");

            dutyService.StartCycle();

            // 1. 启动并推进至 SetPos 单帧跳 25y 抵达捷径。
            var teleported = false;
            for (var i = 0; i < 6 && !teleported; i++)
            {
                world.Advance(100);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
                ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
                teleported = arbiter.WasMacroTeleportedLastFrame;
            }

            Assert.True(teleported);
            Assert.Equal(1, mockMovement.SetPositionCallCount);
            Assert.Equal(new Vector3(25f, 0f, 0f), world.Player.PositionYalms);

            // 2. 模拟丢弃一帧 CombatFrame（跳过 routine.ProcessFrame，使 DutyFlowWorldSensor.TryTakeFrame 返回 false），
            //    期间 P11 仲裁器运行并清除 WasMacroTeleportedLastFrame，但 DutyFlowService 必须锁存该标记。
            world.Advance(50);
            ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
            ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
            Assert.False(arbiter.WasMacroTeleportedLastFrame);

            // 3. 下一帧恢复 CombatFrame：严禁因 singleTickJump 误跳过捷径节点，且 0.25s 静置后正常提交交互。
            world.Advance(50);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
            ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
            ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
            Assert.Equal(0, dutyService.CurrentNodeIndex);
            Assert.Empty(mockInteraction.InteractedEntityIds);

            for (var i = 0; i < 6; i++)
            {
                world.Advance(100);
                routine.ProcessFrame(hotkeys, timeline, dispatcher);
                ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();
                ((IFrameworkUpdate)movementService).OnFrameworkUpdate();
            }

            Assert.Equal(0, dutyService.CurrentNodeIndex);
            Assert.Contains(shortcutObjectId, mockInteraction.InteractedEntityIds);
        }
        finally
        {
            if (Directory.Exists(flowsDir))
                Directory.Delete(flowsDir, recursive: true);
        }
    }

    [Fact]
    public void MacroSetPosHoldPositionPinsTightlyAgainstGravityAndLandsImmediatelyWithoutCooldownDelay()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 10f, 0f) });
        var rec = new RecordingMovement(new MockMemApiMovement(world));
        var arbiter = new MovementArbiter(rec, new MockMemApiNavigation(world));

        var hoverPos = new Vector3(40f, 70f, 0f);
        var groundPos = new Vector3(40f, 10f, 0f);
        var holdReq = new MacroMovementRequest(
            IsActive: true,
            Destination3D: hoverPos,
            StopDistanceYalms: 1.5f,
            SetPosCooldownSec: 2.0f,
            TravelMode: MacroTravelMode.SetPosHover);

        // 1. 升空到高空悬停点。
        var dLift = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in holdReq, nowSec: 1.00f);
        Assert.True(dLift.TeleportApplied);
        Assert.Equal(hoverPos, world.Player.PositionYalms);
        Assert.Equal(1, rec.SetPositionCallCount);

        // 2. 重力下坠仅 0.3y（<= 0.5y 死区）：保持到位，不刷传送。
        world.SetPlayer(world.Player with { PositionYalms = hoverPos - new Vector3(0f, 0.3f, 0f) });
        var dSmallDrop = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in holdReq, nowSec: 1.06f);
        Assert.False(dSmallDrop.TeleportApplied);
        Assert.True(dSmallDrop.WithinArrivalDeadband);
        Assert.Equal(1, rec.SetPositionCallCount);

        // 3. 重力下坠 0.8y（> 0.5y 且远小于 5y 普通死区与 4y 滞空断层阈）：即便用户配置 SetPosCooldownSec=2.0s，
        //    高空重钉也必须迅速生效，防止下坠脱离集合判定高度或触发滞空锁。
        world.SetPlayer(world.Player with { PositionYalms = hoverPos - new Vector3(0f, 0.8f, 0f) });
        var dRepin = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in holdReq, nowSec: 1.06f);
        Assert.True(dRepin.TeleportApplied);
        Assert.Equal(hoverPos, world.Player.PositionYalms);
        Assert.Equal(2, rec.SetPositionCallCount);

        // 4. 仅 0.02s 后悬停结束并切回地面目标（HoldPosition=false）：必须立即落地，不受 2.0s SetPosCooldownSec 阻塞！
        var landReq = new MacroMovementRequest(
            IsActive: true,
            Destination3D: groundPos,
            StopDistanceYalms: 1.5f,
            SetPosCooldownSec: 2.0f,
            TravelMode: MacroTravelMode.SetPosTeleport);
        var dLand = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in landReq, nowSec: 1.08f);
        Assert.True(dLand.TeleportApplied);
        Assert.Equal(groundPos, world.Player.PositionYalms);
        Assert.Equal(3, rec.SetPositionCallCount);

        // 5. 落地后的下一次常规地面传送继续遵守完整的 2.0s 冷却。
        var nextGroundReq = landReq with { Destination3D = new Vector3(70f, 10f, 0f) };
        var dThrottled = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in nextGroundReq, nowSec: 1.50f);
        Assert.False(dThrottled.TeleportApplied);
        Assert.Equal(3, rec.SetPositionCallCount);

        var dAllowed = arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in nextGroundReq, nowSec: 3.10f);
        Assert.True(dAllowed.TeleportApplied);
        Assert.Equal(4, rec.SetPositionCallCount);
    }

    [Fact]
    public void MovementServiceDoesNotFalseTriggerTransitLockoutDuringMidAirHoverGravityDrop()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 10f, 0f) });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;

        var mockMovement = new MockMemApiMovement(world);
        var mockNav = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(mockMovement, mockNav);
        var macroSource = new MutableMacroSource();
        var microSource = new StaticMicroSource();
        var patchSampler = new RollingPatchSampler(mockNav, new RollingWalkablePatch());
        var aura = new StubAura();
        using var service = new MovementService(
            config,
            arbiter,
            patchSampler,
            microSource,
            macroSource,
            new MockMemApiDuty(world),
            arbiter.MacroNavexController,
            host.ObjectTable,
            world.Clock,
            condition: host.Condition,
            auras: aura);

        var hoverPos = new Vector3(40f, 70f, 0f);
        var groundPos = new Vector3(40f, 10f, 0f);
        macroSource.Current = new MacroMovementRequest(
            IsActive: true,
            Destination3D: hoverPos,
            StopDistanceYalms: 1.5f,
            SetPosCooldownSec: 2.0f,
            TravelMode: MacroTravelMode.SetPosHover);

        // Frame 1: 升空至 Y=70。
        service.OnFrameworkUpdate();
        Assert.Equal(hoverPos, world.Player.PositionYalms);
        Assert.False(service.IsInTransitLockout);

        // Frame 2: 模拟升空后客户端受重力已下坠 2.5y（> 2y 自传送半径）到达 (40, 67.5, 0)：
        //          绝不能误触发 TransitLockout，且应立刻重钉回 Y=70。
        world.SetPlayer(world.Player with { PositionYalms = hoverPos - new Vector3(0f, 2.5f, 0f) });
        world.Advance(60);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.Equal(hoverPos, world.Player.PositionYalms);

        // Frame 3: 模拟掉帧卡顿导致悬停柱内单帧下坠 6.0y（> 4y 垂直断层阈）：
        //          仍不得误触发 TransitLockout，且立即重钉回 Y=70。
        world.SetPlayer(world.Player with { PositionYalms = hoverPos - new Vector3(0f, 6.0f, 0f) });
        world.Advance(150);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.Equal(hoverPos, world.Player.PositionYalms);

        // Frame 3b: 先在 hoverPos 稳态采样一帧消费 _selfTeleportArrivalPending（不触发重钉）。
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);

        // Frame 4: 就在 HoldPosition 从 true 切为 false 准备落地的同一帧出现掉帧卡顿、悬停柱内下坠 5.5y（> 4y 阈值）：
        //          仍不得误触发 TransitLockout，且落地传送立刻生效！
        world.SetPlayer(world.Player with { PositionYalms = hoverPos - new Vector3(0f, 5.5f, 0f) });
        macroSource.Current = new MacroMovementRequest(
            IsActive: true,
            Destination3D: groundPos,
            StopDistanceYalms: 1.5f,
            SetPosCooldownSec: 2.0f,
            TravelMode: MacroTravelMode.SetPosTeleport);
        world.Advance(100);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);
        Assert.Equal(groundPos, world.Player.PositionYalms);

        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.False(service.IsInTransitLockout);

        // Frame 5: 真实跳板 Jumping61 依然必须立即触发 TransitLockout。
        host.MockCondition.IsJumping61 = true;
        aura.Flags = PlayerLocomotionFlags.IsSpecialJumping;
        world.Advance(50);
        service.OnFrameworkUpdate();
        Assert.True(service.IsInTransitLockout);
        Assert.Equal(MovementOwner.TransitLockout, service.CurrentOwner);
    }

    [Fact]
    public void MovementServiceAllowsSetPosLandingFromMidAirHoverEvenWhenInCombatWithVerifiedPathFloorConflict()
    {
        var world = new SimulatedCombatWorld();
        var groundPos = new Vector3(322.1f, -78.9f, 49.1f);
        var hoverPos = new Vector3(groundPos.X, groundPos.Y + 60f, groundPos.Z);
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(301.1f, -78.5f, 83.3f) });
        using var host = new MockDalamudHost(world);
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        config.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;

        var mockMovement = new MockMemApiMovement(world);
        var mockNav = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(mockMovement, mockNav);
        var macroSource = new MutableMacroSource();
        var microSource = new MutableMicroSource();
        var patchSampler = new RollingPatchSampler(mockNav, new RollingWalkablePatch());
        var aura = new StubAura();
        using var service = new MovementService(
            config,
            arbiter,
            patchSampler,
            microSource,
            macroSource,
            new MockMemApiDuty(world),
            arbiter.MacroNavexController,
            host.ObjectTable,
            world.Clock,
            condition: host.Condition,
            auras: aura);

        // 1. 高空拉取 NPC：升空至 Y = -18.9 并 SetPosHover。
        macroSource.Current = new MacroMovementRequest(
            IsActive: true,
            Destination3D: hoverPos,
            StopDistanceYalms: 1.5f,
            SetPosCooldownSec: 2.0f,
            TravelMode: MacroTravelMode.SetPosHover);
        service.OnFrameworkUpdate();
        Assert.Equal(hoverPos, world.Player.PositionYalms);

        // 2. 0.5s 后高空进战：脚下无 Navex 网格导致微观层报 CombatNavexOnly，
        //    但宏观层输出纯 3D SetPos 落地请求（SetPosTeleport）：绝不能被转为 Micro HoldPosition 锁死在天上，必须立即落地！
        aura.InCombatFlag = true;
        microSource.Current = MicroMovementRequest.None with
        {
            FloorConstraint = MicroFloorConstraint.CombatNavexOnly,
            TargetPoint3D = hoverPos
        };
        macroSource.Current = new MacroMovementRequest(
            IsActive: true,
            Destination3D: groundPos,
            StopDistanceYalms: 1.5f,
            SetPosCooldownSec: 2.0f,
            TravelMode: MacroTravelMode.SetPosTeleport);
        world.Advance(500);
        service.OnFrameworkUpdate();
        Assert.Equal(groundPos, world.Player.PositionYalms);
        Assert.Equal(MovementOwner.MacroNavex, service.CurrentOwner);

        // 3. 对照：若处于战斗态且宏观仅是常规非 SetPos 步行（或显式方向直走），CombatNavexOnly 仍须拦截为 Micro HoldPosition。
        macroSource.Current = new MacroMovementRequest(
            IsActive: true,
            Destination3D: groundPos + new Vector3(10f, 0f, 0f),
            StopDistanceYalms: 1.5f,
            TravelMode: MacroTravelMode.DirectWalkExplicit);
        world.Advance(100);
        service.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, service.CurrentOwner);
        Assert.Equal(groundPos, world.Player.PositionYalms);
    }

    private sealed class MutableMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest Current { get; set; } = MacroMovementRequest.None;
        public MacroMovementRequest LatestMacroRequest => Current;
    }

    private sealed class StaticMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest => MicroMovementRequest.None;
    }

    private sealed class MutableMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest Current { get; set; } = MicroMovementRequest.None;
        public MicroMovementRequest LatestMicroRequest => Current;
    }

    private sealed class StubAura : IMemApiAura
    {
        public PlayerLocomotionFlags Flags { get; set; } = PlayerLocomotionFlags.None;
        public bool InCombatFlag { get; set; }
        public bool IsInCombat() => InCombatFlag;
        public bool IsBetweenAreas() => (Flags & PlayerLocomotionFlags.IsBetweenAreas) != 0;
        public bool IsPlayerOccupied() => (Flags & PlayerLocomotionFlags.IsOccupied) != 0;
        public PlayerLocomotionFlags ReadLocomotionFlags() => Flags;
    }

    /// <summary>模拟客户端坐标延迟一帧生效的 SetPos 移动实现（TrySetPosition 返回 true 但由测试显式回写位置）。</summary>
    private sealed class DelayedSetPosMovement(MockMemApiMovement inner) : IMemApiMovement
    {
        public int SetPositionCallCount { get; private set; }
        public Vector3? LastRequestedPosition { get; private set; }

        public bool IsOverrideActive => inner.IsOverrideActive;
        public Vector3? DesiredDirection => inner.DesiredDirection;
        public Vector3? DesiredDestination => inner.DesiredDestination;
        public bool IsMovementLocked() => inner.IsMovementLocked();
        public void MoveInDirection(Vector3 worldDirection) => inner.MoveInDirection(worldDirection);
        public void MoveTowards(Vector3 worldDestination, float arrivalToleranceYalms = 0.3f) => inner.MoveTowards(worldDestination, arrivalToleranceYalms);
        public void SetFacing(float radians) => inner.SetFacing(radians);
        public void Stop() => inner.Stop();
        public bool TryJump() => inner.TryJump();
        public float? GetMovementSpeed() => inner.GetMovementSpeed();
        public bool IsManualMovementActive() => inner.IsManualMovementActive();

        public bool TrySetPosition(Vector3 worldPosition)
        {
            SetPositionCallCount++;
            LastRequestedPosition = worldPosition;
            inner.Stop();
            return true;
        }
    }
}
