using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 宿主非平面执行协调、跳板滞空安全锁、战斗内目标保护交互、纯辅助零入侵门控与 2D 雷达首领判定圈开关的集成测试。
/// </summary>
public sealed class MechanicsActuationAndTransitTests
{
    private const uint LevitateActionId = 99101u;
    private const uint LevitateStatusId = 4401u;
    private const uint SwitchDataId = 2012345u;

    [Fact]
    public void DutyAction200msRttThreeLayerLockPreventsDoubleToggleAndHoldsPostConfirmHysteresis()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockActions = new MockMemApiAction(world)
        {
            SimulatedActionEffectDelayMs = 200
        };

        // 模拟开关型副本特殊技能（浮空）：每次效果落地都会翻转 LevitateStatusId（若连按两次会把自己切回地面）。
        mockActions.SetDutyActionSlot(
            slotIndex: 0,
            snapshot: new DutyActionSlotSnapshot(
                ActionId: LevitateActionId,
                AdjustedActionId: LevitateActionId,
                IsActive: true,
                CurrentCharges: 2,
                MaxCharges: 2,
                CooldownRemainingMs: 0f,
                CastTimeMs: 0f,
                IsGcd: false,
                IsTargetArea: false,
                RangeYalms: 0f),
            recastDurationMs: 1_000f,
            onEffectApplied: static (w, _, _) =>
            {
                if (w.HasPlayerStatus(LevitateStatusId))
                    w.RemovePlayerStatus(LevitateStatusId);
                else
                    w.ApplyPlayerStatus(LevitateStatusId, 20_000);
            });
        _ = mockActions.ReadActionSequence();

        var actuator = new MechanicsActuationCoordinator(actions: mockActions);
        var dutySeg = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = Vector2.Zero,
            MoveMode = TrajectoryMoveMode.DutyAction,
            DeadlineSec = 5.0f,
            ActionMeta = new TrajectoryActionMeta
            {
                Tag = TraversalActionTag.EnterLevitate,
                AffordanceId = 701u,
                DutyActionSlot = 0,
                DutyActionId = LevitateActionId,
                StateOp = AffordanceStateOp.Toggle,
                ExpectedStateAfter = TraversalStateMask.Levitating,
                EarliestTriggerSec = 0f
            }
        };

        // 1. t=0ms：产出待调度请求，模拟战斗调度器提交并立即锁入第 1 层在途防双切锁。
        var state0 = BuildDutyTraversalState(world, mockActions);
        var out0 = actuator.Update(MakeActuationInput(
            nowMs: 0L,
            estimatedRttMs: 200f,
            playerObjectId: world.Player.ObjectId,
            autoDutyActions: true,
            seg: dutySeg,
            traversal: state0));
        Assert.True(out0.HasPendingDutyAction);
        Assert.Equal(LevitateActionId, out0.DutyActionRequest.ActionId);

        var useRes = mockActions.TryUseAction(
            out0.DutyActionRequest.ActionId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(world.Player.ObjectId));
        Assert.True(useRes.Succeeded);
        actuator.ConfirmDutyActionSubmitted(out0.DutyActionRequest.ActionId, nowMs: 0L);

        Assert.True(actuator.IsInFlightLockActive);
        Assert.Equal(MechanicsActuationState.InFlightPending, actuator.State);
        Assert.InRange(actuator.InFlightLockUntilMs, 650L, 660L); // clamp(2*200+250, 450, 900) = 650ms
        Assert.Single(mockActions.DutyActionUseHistory);

        // 2. t=50ms, 100ms, 150ms（200ms RTT 内，游戏仍报告冷却就绪且状态未落地）：绝不得再次触发！
        for (var step = 1; step <= 3; step++)
        {
            world.Advance(50);
            Assert.True(mockActions.IsActionOffCooldown(LevitateActionId));
            Assert.False(world.HasPlayerStatus(LevitateStatusId));

            var midState = BuildDutyTraversalState(world, mockActions);
            var midOut = actuator.Update(MakeActuationInput(
                nowMs: step * 50L,
                estimatedRttMs: 200f,
                playerObjectId: world.Player.ObjectId,
                autoDutyActions: true,
                seg: dutySeg,
                traversal: midState));

            Assert.False(midOut.HasPendingDutyAction);
            Assert.Null(actuator.PendingDutyActionRequest);
            Assert.Equal(MechanicsActuationState.InFlightPending, midOut.State);
            Assert.Single(mockActions.DutyActionUseHistory);
        }

        // 3. t=200ms：服务器效果落地，玩家获得 Levitating 状态 -> 第 2 层语义提前释放并转入第 3 层 >=500ms 冷却滞回。
        world.Advance(50);
        mockActions.FlushDueEffects();
        Assert.True(world.HasPlayerStatus(LevitateStatusId));

        var confirmedState = BuildDutyTraversalState(world, mockActions);
        var confirmedOut = actuator.Update(MakeActuationInput(
            nowMs: 200L,
            estimatedRttMs: 200f,
            playerObjectId: world.Player.ObjectId,
            autoDutyActions: true,
            seg: dutySeg,
            traversal: confirmedState));

        Assert.False(actuator.IsInFlightLockActive);
        Assert.Equal(MechanicsActuationState.CooldownSuppress, confirmedOut.State);
        Assert.False(confirmedOut.HasPendingDutyAction);

        // 4. t=400ms（仍在 >=500ms 滞回期内）：即便旧求解纪元又递交了同一个 Toggle 段（哪怕模拟状态错读），也严格抑制不双切！
        var staleToggleSeg = dutySeg with
        {
            ActionMeta = dutySeg.ActionMeta with { ExpectedStateAfter = TraversalStateMask.None }
        };
        var staleOut = actuator.Update(MakeActuationInput(
            nowMs: 400L,
            estimatedRttMs: 200f,
            playerObjectId: world.Player.ObjectId,
            autoDutyActions: true,
            seg: staleToggleSeg,
            traversal: confirmedState));

        Assert.Equal(MechanicsActuationState.CooldownSuppress, staleOut.State);
        Assert.False(staleOut.HasPendingDutyAction);
        Assert.Single(mockActions.DutyActionUseHistory);
        Assert.True(world.HasPlayerStatus(LevitateStatusId));
    }

    [Fact]
    public void CombatInteractSnapshotsAndSilentlyRestoresTargetAndEnforcesBoundedSuspendTtl()
    {
        const ulong bossId = 0x4000_0001UL;
        const uint bossDataId = 15001u;
        const ulong bubbleId = 0x4000_0000_0000_0302UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });

        var boss = new SimEntity(
            new EntitySnapshot(
                ObjectId: bossId,
                DataId: bossDataId,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(8f, 0f, 0f),
                HitboxRadiusYalms: 3.0f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 500_000,
                MaxHp: 500_000,
                CurrentMp: null,
                MaxMp: null,
                CurrentTargetObjectId: null)
            {
                IsBoss = true
            },
            "Boss")
        {
            ObjectKind = SimObjectKind.BattleNpc
        };

        var bubble = new SimEntity(
            new EntitySnapshot(
                ObjectId: bubbleId,
                DataId: SwitchDataId,
                Category: CombatEntityCategory.Friendly,
                PositionYalms: new Vector3(1.5f, 0f, 0f),
                HitboxRadiusYalms: 0.8f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: false,
                IsDead: false,
                InCombat: false,
                CurrentHp: 1,
                MaxHp: 1,
                CurrentMp: null,
                MaxMp: null,
                CurrentTargetObjectId: null),
            "Aether Switch")
        {
            ObjectKind = SimObjectKind.BattleNpc,
            IsInteractable = true
        };

        world.SetEntities([boss, bubble]);
        world.SetCurrentTarget(bossId);

        using var dalamud = new MockDalamudHost(world);
        var combat = new MockMemApiCombat(world);
        var targetFacts = new MockTargetFacts(world);
        var memTarget = new MemApiTarget(dalamud.TargetManager, dalamud.ObjectTable, targetFacts, combat);
        var interaction = new MockMemApiWorldInteraction(world)
        {
            SimulateTargetSwitchOnInteract = true,
            OnInteractEffect = static (w, snap) =>
            {
                if (snap.EntityId == bubbleId)
                    w.ApplyPlayerStatus(LevitateStatusId, 15_000);
            }
        };

        var targetSelectorSpy = new SpyTargetSelector();
        var snapshotSourceSpy = new SpySnapshotSource();
        var actuator = new MechanicsActuationCoordinator(
            worldInteraction: interaction,
            targets: memTarget,
            targetSelector: targetSelectorSpy,
            snapshotSource: snapshotSourceSpy);

        var interactSeg = new TrajectorySegment
        {
            StartXZ = new Vector2(1.5f, 0f),
            EndXZ = new Vector2(1.5f, 0f),
            MoveMode = TrajectoryMoveMode.Interact,
            ActionMeta = new TrajectoryActionMeta
            {
                Tag = TraversalActionTag.Interact,
                AffordanceId = 801u,
                TargetDataId = SwitchDataId,
                TriggerRadiusYalms = 3.5f,
                StateOp = AffordanceStateOp.Set,
                ExpectedStateAfter = TraversalStateMask.Levitating
            }
        };

        // 1. Frame 1 (t=1000ms)：触发战斗内 BattleNpc 交互，自动暂缓自动选敌，目标被客户端交互切向 bubbleId。
        var out1 = actuator.Update(new MechanicsActuationFrameInput
        {
            NowMs = 1_000L,
            NowSec = 1.0f,
            EstimatedRttMs = 80f,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = world.Player.ObjectId,
            CurrentTargetObjectId = world.CurrentTargetObjectId,
            CurrentTargetDataId = bossDataId,
            AutoInteractInCombat = true,
            HasActiveTransition = true,
            ActiveTransitionSegment = interactSeg,
            TraversalState = TraversalStateSnapshot.Default
        });

        Assert.True(out1.DidInteractThisFrame);
        Assert.Equal(MechanicsActuationState.InFlightPending, out1.State);
        Assert.True(targetSelectorSpy.IsExternalAutoTargetSuspended);
        Assert.Equal(bubbleId, world.CurrentTargetObjectId);

        // 2. Frame 2 (t=1050ms)：观测到目标切到交互物，静默还原回原 Boss 目标、通知 OnProgrammaticTargetSelected 并解除暂缓。
        var out2 = actuator.Update(new MechanicsActuationFrameInput
        {
            NowMs = 1_050L,
            NowSec = 1.05f,
            EstimatedRttMs = 80f,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = world.Player.ObjectId,
            CurrentTargetObjectId = world.CurrentTargetObjectId,
            CurrentTargetDataId = SwitchDataId,
            AutoInteractInCombat = true,
            HasActiveTransition = true,
            ActiveTransitionSegment = interactSeg,
            TraversalState = new TraversalStateSnapshot { ActiveMask = TraversalStateMask.Levitating }
        });

        Assert.True(out2.DidRestoreTargetThisFrame);
        Assert.Equal(bossId, world.CurrentTargetObjectId);
        Assert.Equal(bossId, snapshotSourceSpy.LastProgrammaticTargetId);
        Assert.False(targetSelectorSpy.IsExternalAutoTargetSuspended);
        Assert.Equal(MechanicsActuationState.CooldownSuppress, out2.State);

        // 3. 验证有界 TTL (<= 450ms)：若目标始终未切换且交互体仍在，超过 450ms 后自动选敌暂缓必然强制释放。
        var actuatorTtl = new MechanicsActuationCoordinator(
            worldInteraction: new MockMemApiWorldInteraction(world) { SimulateTargetSwitchOnInteract = false },
            targets: memTarget,
            targetSelector: targetSelectorSpy,
            snapshotSource: snapshotSourceSpy);

        var outTtl1 = actuatorTtl.Update(new MechanicsActuationFrameInput
        {
            NowMs = 5_000L,
            NowSec = 5.0f,
            EstimatedRttMs = 80f,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = world.Player.ObjectId,
            CurrentTargetObjectId = bossId,
            CurrentTargetDataId = bossDataId,
            AutoInteractInCombat = true,
            HasActiveTransition = true,
            ActiveTransitionSegment = interactSeg,
            TraversalState = TraversalStateSnapshot.Default
        });
        Assert.True(outTtl1.DidInteractThisFrame);
        Assert.True(targetSelectorSpy.IsExternalAutoTargetSuspended);

        _ = actuatorTtl.Update(new MechanicsActuationFrameInput
        {
            NowMs = 5_000L + MechanicsActuationCoordinator.MaxAutoTargetSuspendTtlMs,
            NowSec = 5.45f,
            EstimatedRttMs = 80f,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = world.Player.ObjectId,
            CurrentTargetObjectId = bossId,
            CurrentTargetDataId = bossDataId,
            AutoInteractInCombat = true,
            HasActiveTransition = true,
            ActiveTransitionSegment = interactSeg,
            TraversalState = TraversalStateSnapshot.Default
        });
        Assert.False(targetSelectorSpy.IsExternalAutoTargetSuspended);
    }

    [Fact]
    public void MidFlightTransitLockoutSuppressesRmiWalkAndResumesAfterLandingSettle()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        using var dalamud = new MockDalamudHost(world);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.DutyFlow.Enabled = false;

        var movement = new MockMemApiMovement(world);
        movement.AttachCondition(dalamud.MockCondition);
        var navigation = new MockMemApiNavigation(world);
        var macroCtrl = new MacroNavexController(navigation);
        var arbiter = new MovementArbiter(movement, navigation, macroCtrl);
        var patch = new RollingWalkablePatch();
        var sampler = new RollingPatchSampler(navigation, patch);
        var auras = new MemApiAura(dalamud.Condition);
        var duty = new MockMemApiDuty(world);

        var microSource = new StubMicroSource
        {
            LatestMicroRequest = new MicroMovementRequest(
                IsActive: true,
                HasActiveHazard: true,
                TargetPoint3D: new Vector3(12f, 0f, 0f))
        };
        var macroSource = new StubMacroSource();

        using var moveService = new MovementService(
            config,
            arbiter,
            sampler,
            microSource,
            macroSource,
            duty,
            macroCtrl,
            dalamud.ObjectTable,
            world.Clock,
            auras: auras);

        // 1. 起跳前：MicroSolver 正常控制移动。
        moveService.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, moveService.CurrentOwner);
        Assert.False(moveService.IsInTransitLockout);
        Assert.True(movement.IsOverrideActive);

        // 2. 启动 0.6s 抛物线跳板飞行至 (20, 8, 0)：起跳首帧即进入 TransitLockout 并关闭 RMIWalk，全航程零覆盖！
        movement.SimulateJumpPadFlight(new Vector3(20f, 8f, 0f), durationSec: 0.6f, arcHeightYalms: 6f);
        moveService.OnFrameworkUpdate();
        Assert.True(moveService.IsInTransitLockout);
        Assert.Equal(MovementOwner.TransitLockout, moveService.CurrentOwner);
        Assert.False(movement.IsOverrideActive);

        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            moveService.OnFrameworkUpdate();
            Assert.True(movement.IsJumpPadFlightActive);
            Assert.True(moveService.IsInTransitLockout);
            Assert.Equal(MovementOwner.TransitLockout, moveService.CurrentOwner);
            Assert.Equal(MovementLockReason.AirborneOrTransit, moveService.LastLockReason);
            Assert.False(movement.IsOverrideActive);
        }
        Assert.Equal(0, movement.MidFlightOverrideAttemptCount);

        // 3. 落地（600ms）：经过 3 帧 |ΔY| < 0.05y 落地稳定判定 + 400ms 迟滞期，期间继续锁定不回弹。
        world.Advance(100);
        Assert.False(movement.IsJumpPadFlightActive);
        for (var settle = 0; settle < 4; settle++)
        {
            world.Advance(50);
            moveService.OnFrameworkUpdate();
            Assert.True(moveService.IsInTransitLockout);
            Assert.Equal(MovementOwner.TransitLockout, moveService.CurrentOwner);
        }

        // 4. 跨过 400ms 落地迟滞期后：自动解锁、记录 LastTransitLandedAtMs，并无缝恢复 MicroSolver 移动控制。
        world.Advance(450);
        microSource.LatestMicroRequest = new MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: true,
            TargetPoint3D: new Vector3(25f, 8f, 0f));
        moveService.OnFrameworkUpdate();

        Assert.False(moveService.IsInTransitLockout);
        Assert.True(moveService.LastTransitLandedAtMs > 0L);
        Assert.Equal(moveService.LastTransitLandedAtMs, arbiter.LastTransitLandedAtMs);
        Assert.Equal(MovementOwner.MicroSolver, moveService.CurrentOwner);
        Assert.True(movement.IsOverrideActive);
    }

    [Fact]
    public void AssistOnlyModeEmitsZeroActuationWhilePublishingActiveTransitionSnapshot()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockActions = new MockMemApiAction(world);
        mockActions.SetDutyActionSlot(
            slotIndex: 0,
            snapshot: new DutyActionSlotSnapshot(
                ActionId: LevitateActionId,
                AdjustedActionId: LevitateActionId,
                IsActive: true,
                CurrentCharges: 2,
                MaxCharges: 2,
                CooldownRemainingMs: 0f,
                CastTimeMs: 0f,
                IsGcd: false,
                IsTargetArea: false,
                RangeYalms: 0f),
            recastDurationMs: 5_000f);

        var interaction = new MockMemApiWorldInteraction(world);
        var tempDutyDir = Directory.CreateTempSubdirectory("ae4-assist-only-").FullName;
        try
        {
            var scriptDir = Path.Combine(tempDutyDir, "duties", "assist_only_test", "scripts");
            Directory.CreateDirectory(scriptDir);
            const uint testTerritoryId = 9955u;
            const uint quakeActionId = 61099u;
            const ulong bossId = 500UL;

            var manifest = new DutyManifest
            {
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = "assist_only_test",
                        TerritoryId = testTerritoryId,
                        HasCustomScript = true
                    }
                ]
            };
            var manifestDir = Path.Combine(tempDutyDir, "global", "duties");
            Directory.CreateDirectory(manifestDir);
            File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));

            File.WriteAllText(Path.Combine(scriptDir, "AssistOnlyScript.cs"), $$"""
                using AEAssist4.Mechanics;

                namespace TestAssistOnlyScripts;

                public sealed class AssistOnlyScript : EncounterModule, IEncounterScript
                {
                    public string DutyKey => "assist_only_test";
                    public uint TerritoryId => {{testTerritoryId}}u;

                    public AssistOnlyScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 15f))
                    {
                        RegisterComponents();
                    }

                    protected override void OnInitializeComponents() => RegisterComponents();

                    private void RegisterComponents()
                    {
                        ActivatePersistentComponent(new AssistOnlyComponent(this));
                    }

                    protected override EncounterStateMachine BuildStateMachine()
                    {
                        var b = new EncounterStateMachineBuilder();
                        b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                        return b.Build();
                    }

                    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

                    private sealed class AssistOnlyComponent(EncounterModule module) : EncounterComponent(module)
                    {
                        private bool _active;
                        private float _startSec;
                        private float _endSec;

                        public override void Reset() => _active = false;

                        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                        {
                            if (cast.ActionId != {{quakeActionId}}u) return;
                            _active = true;
                            _startSec = nowSec;
                            _endSec = nowSec + 2.5f;
                        }

                        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                        {
                            sink.SubmitPlatformIsland(new PlatformIslandSpec
                            {
                                IslandId = 0,
                                Bounds = ArenaBoundsSpec.Circle(Vector2.Zero, 15f),
                                ElevationY = 0f,
                                IsWalkableNow = true
                            });
                            sink.SubmitAffordance(new AffordanceSpec
                            {
                                Id = 501u,
                                TriggerKind = AffordanceTriggerKind.DutyAction,
                                StateOp = AffordanceStateOp.Set,
                                LaunchMode = AffordanceLaunchMode.None,
                                FromIslandId = 0,
                                ToIslandId = 0,
                                TriggerXZ = Vector2.Zero,
                                TriggerRadiusYalms = 20f,
                                DutyActionSlot = 0,
                                DutyActionId = {{LevitateActionId}}u,
                                StateDeltaMask = TraversalStateMask.Levitating,
                                GrantedStateDurationSec = 15f,
                                ActionLockoutSec = 0.2f
                            });
                            if (_active && world.NowSec <= _endSec)
                            {
                                sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 20f, _startSec, _endSec, id: {{quakeActionId}}u) with
                                {
                                    StateCondition = new HazardStateCondition
                                    {
                                        ImmuneWhenAny = TraversalStateMask.Levitating,
                                        IslandId = 0
                                    }
                                });
                            }
                        }
                    }
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.ControlMovement = false;
            config.Mechanics.AutoInteractInCombat = false;
            config.Mechanics.AutoUseMechanicDutyActions = false;
            config.Mechanics.AsyncSolverEnabled = false;
            config.Mechanics.CustomDutiesDirectory = tempDutyDir;
            config.Mechanics.Radar.Enabled = true;
            config.Mechanics.Radar.ShowWorld3DOverlay = true;

            var clock = new FixedComputeClock();
            using var encounterHost = new EncounterHost(config, computeClock: clock);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            var hintsChannel = new MechanicsWorldHintsChannel();
            var actuator = new MechanicsActuationCoordinator(
                worldInteraction: interaction,
                actions: mockActions);
            using var coordinator = new MechanicsCoordinator(
                config,
                encounterHost,
                new AutoHazardSensor(data: new MockMemApiData()),
                dispatcher,
                hintsChannel,
                new MechanicsUnplannedHitTracker(),
                actions: mockActions,
                actuationCoordinator: actuator);

            // Seed hintsChannel active first so Deactivate() in pure visual-assist mode is genuinely tested.
            hintsChannel.Publish(new WorldHintsFrameOutput(default, IsExclusive: true), sampledAtMs: 500L);
            Assert.True(hintsChannel.IsMechanicsSolverActive);
            Assert.True(encounterHost.PrewarmTerritoryForReplay(testTerritoryId, TimeSpan.FromSeconds(30)));

            var boss = new EntitySnapshot(
                ObjectId: bossId,
                DataId: 9001u,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: Vector3.Zero,
                HitboxRadiusYalms: 2.0f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: true,
                CastActionId: quakeActionId,
                CastRemainingMs: 2_500L,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 100_000u,
                MaxHp: 100_000u,
                CurrentMp: 0u,
                MaxMp: 0u,
                CurrentTargetObjectId: 1UL)
            {
                IsBoss = true
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, testTerritoryId, 1UL),
                Encounter = new EncounterSnapshot { TerritoryId = testTerritoryId, InCombat = true },
                Player = new PlayerSnapshot(
                    ObjectId: 1UL,
                    JobId: JobId.WhiteMage,
                    Level: 100,
                    PositionYalms: Vector3.Zero,
                    FacingRadians: 0f,
                    CurrentHp: 50_000u,
                    MaxHp: 50_000u,
                    CurrentMp: 10_000u,
                    MaxMp: 10_000u,
                    IsDead: false,
                    InCombat: true,
                    CurrentTargetObjectId: bossId),
                Entities = new[] { boss },
                Events = new CombatEventBatch(
                    984L,
                    1_000L,
                    new EventLoss(EventLossKind.Complete, null),
                    new[] { new CombatEvent(CombatEventKind.CastStarted, bossId, quakeActionId, 1_000L, 1, 1) })
            };

            // 通过真实 MechanicsCoordinator 驱动求解、执行协调与雷达快照发布。
            coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            Assert.False(coordinator.LastTakeoverActive);
            Assert.Equal(MicroMovementRequest.None, coordinator.LatestMicroRequest);
            Assert.Null(actuator.PendingDutyActionRequest);
            Assert.Empty(mockActions.DutyActionUseHistory);
            Assert.False(hintsChannel.IsMechanicsSolverActive);

            Assert.True(coordinator.TryGetSnapshot(out var snap));
            Assert.True(snap.HasActiveTransitionAction);
            Assert.Equal(TrajectoryMoveMode.DutyAction, snap.ActiveTransitionSegment.MoveMode);
            Assert.Equal(1, snap.IslandCount);
        }
        finally
        {
            if (Directory.Exists(tempDutyDir))
                Directory.Delete(tempDutyDir, recursive: true);
        }
    }

    [Fact]
    public void RadarBossHitboxRingAndActuationSettingsDefaultsAndTogglePersistThroughNormalize()
    {
        var settings = new MechanicsSettings();
        Assert.True(settings.Radar.ShowBossHitboxRings);
        Assert.True(settings.Radar.ShowTraversalGuides);
        Assert.False(settings.ControlMovement);
        Assert.False(settings.AutoInteractInCombat);
        Assert.False(settings.AutoUseMechanicDutyActions);

        settings.Radar.ShowBossHitboxRings = false;
        settings.Radar.ShowTraversalGuides = false;
        settings.AutoInteractInCombat = true;
        settings.AutoUseMechanicDutyActions = true;
        settings.Normalize();

        Assert.False(settings.Radar.ShowBossHitboxRings);
        Assert.False(settings.Radar.ShowTraversalGuides);
        Assert.True(settings.AutoInteractInCombat);
        Assert.True(settings.AutoUseMechanicDutyActions);
    }

    [Fact]
    public void EncounterMechanicSinkPropagatesNonPlanarGoalConstraintsToGoalSpec()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10.0f);
        sink.SubmitGoal(new GoalHintSpec
        {
            Kind = GoalHintKind.PointAnchor,
            TargetXZ = new Vector2(5f, -3f),
            DeadbandYalms = 1.0f,
            Weight = 6f,
            StartSec = 10.0f,
            EndSec = 15.0f,
            IsMandatory = true,
            RequiredIslandId = 2,
            RequiredStateMask = TraversalStateMask.Levitating,
            ForbiddenStateMask = TraversalStateMask.Submerged
        });

        Assert.True(sink.HasGoal);
        Assert.True(sink.Goal.HasIslandOrStateRequirement);
        Assert.Equal((byte)2, sink.Goal.RequiredIslandId);
        Assert.Equal(TraversalStateMask.Levitating, sink.Goal.RequiredStateMask);
        Assert.Equal(TraversalStateMask.Submerged, sink.Goal.ForbiddenStateMask);
        Assert.Equal(15.0f, sink.Goal.DeadlineSec, precision: 3);
    }

    [Fact]
    public void ExpiringBuffRefreshIsNotSuppressedAndConfirmsViaExpiryOrPureActionQueueWithoutStealingSequence()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        world.ApplyPlayerStatus(LevitateStatusId, 1_000); // 将在 nowSec + 1.0s 过期，早于 4.0s 的地震死线！

        var mockActions = new MockMemApiAction(world)
        {
            SimulatedActionEffectDelayMs = 100
        };
        mockActions.SetDutyActionSlot(
            slotIndex: 0,
            snapshot: new DutyActionSlotSnapshot(
                ActionId: LevitateActionId,
                AdjustedActionId: LevitateActionId,
                IsActive: true,
                CurrentCharges: 2,
                MaxCharges: 2,
                CooldownRemainingMs: 0f,
                CastTimeMs: 0f,
                IsGcd: false,
                IsTargetArea: false,
                RangeYalms: 0f),
            recastDurationMs: 5_000f,
            onEffectApplied: static (w, _, _) => w.ApplyPlayerStatus(LevitateStatusId, 20_000));

        // 模拟主帧管线先播种 ReadActionSequence 基线，验证执行器绝不窃取 ReadActionSequence 的推进边沿。
        var baselineSeq = mockActions.ReadActionSequence();
        Assert.True(baselineSeq.Available);
        Assert.False(baselineSeq.Advanced);

        var actuator = new MechanicsActuationCoordinator(actions: mockActions);
        var refreshSeg = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = Vector2.Zero,
            MoveMode = TrajectoryMoveMode.DutyAction,
            DeadlineSec = 104.0f,
            ActionMeta = new TrajectoryActionMeta
            {
                Tag = TraversalActionTag.EnterLevitate,
                AffordanceId = 710u,
                DutyActionSlot = 0,
                DutyActionId = LevitateActionId,
                StateOp = AffordanceStateOp.Set,
                ExpectedStateAfter = TraversalStateMask.Levitating,
                EarliestTriggerSec = 100.0f
            }
        };

        // 1. 当前浮空将在 101.0s 过期 (< 104.0s 死线)：绝不可误判为已满足而抑制续期！
        var expiringState = BuildDutyTraversalState(world, mockActions);
        expiringState.SetStateExpirySec(0, 101.0f);
        var out1 = actuator.Update(new MechanicsActuationFrameInput
        {
            NowMs = 100_000L,
            NowSec = 100.0f,
            EstimatedRttMs = 100f,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = world.Player.ObjectId,
            AutoUseMechanicDutyActions = true,
            HasActiveTransition = true,
            ActiveTransitionSegment = refreshSeg,
            TraversalState = expiringState
        });

        Assert.True(out1.HasPendingDutyAction);
        Assert.Equal(MechanicsActuationState.WaitingWindow, out1.State);
        // 校验相对毫秒换算在较大运行时间下依然精确无 float*1000 漂移。
        Assert.Equal(100_000L, out1.DutyActionRequest.EarliestMs);
        Assert.Equal(104_000L, out1.DutyActionRequest.DeadlineMs);

        Assert.True(mockActions.TryUseAction(LevitateActionId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        actuator.ConfirmDutyActionSubmitted(LevitateActionId, nowMs: 100_000L);
        Assert.True(actuator.IsInFlightLockActive);

        // 2. 跨过 100ms RTT：Buff 续期到 120.1s -> 第 2 层立即凭过期时间延后/纯队列序号推进确认释放，进入冷却抑制。
        world.Advance(100);
        mockActions.FlushDueEffects();
        var refreshedState = BuildDutyTraversalState(world, mockActions);
        refreshedState.SetStateExpirySec(0, 120.1f);
        var out2 = actuator.Update(new MechanicsActuationFrameInput
        {
            NowMs = 100_100L,
            NowSec = 100.1f,
            EstimatedRttMs = 100f,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = world.Player.ObjectId,
            AutoUseMechanicDutyActions = true,
            HasActiveTransition = true,
            ActiveTransitionSegment = refreshSeg,
            TraversalState = refreshedState
        });

        Assert.False(actuator.IsInFlightLockActive);
        Assert.Equal(MechanicsActuationState.CooldownSuppress, out2.State);

        // 3. 验证主帧管线仍能从 ReadActionSequence 完整观测到本次动作推进事件（未被执行器偷走）。
        var pipelineSeq = mockActions.ReadActionSequence();
        Assert.True(pipelineSeq.Available);
        Assert.True(pipelineSeq.Advanced);
        Assert.Equal(LevitateActionId, pipelineSeq.ActionId);
    }

    [Fact]
    public void NonToggleDutyActionConfirmsViaPureReadActionQueueAndChargeDecrement()
    {
        const uint shieldActionId = 99202u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        var mockActions = new MockMemApiAction(world)
        {
            SimulatedActionEffectDelayMs = 150
        };
        mockActions.SetDutyActionSlot(
            slotIndex: 0,
            snapshot: new DutyActionSlotSnapshot(
                ActionId: shieldActionId,
                AdjustedActionId: shieldActionId,
                IsActive: true,
                CurrentCharges: 2,
                MaxCharges: 2,
                CooldownRemainingMs: 0f,
                CastTimeMs: 0f,
                IsGcd: false,
                IsTargetArea: false,
                RangeYalms: 0f),
            recastDurationMs: 10_000f);
        _ = mockActions.ReadActionSequence();

        var actuator = new MechanicsActuationCoordinator(actions: mockActions);
        var seg = new TrajectorySegment
        {
            StartXZ = Vector2.Zero,
            EndXZ = Vector2.Zero,
            MoveMode = TrajectoryMoveMode.DutyAction,
            DeadlineSec = 4.0f,
            ActionMeta = new TrajectoryActionMeta
            {
                Tag = TraversalActionTag.DutyAction,
                AffordanceId = 720u,
                DutyActionSlot = 0,
                DutyActionId = shieldActionId,
                StateOp = AffordanceStateOp.None,
                EarliestTriggerSec = 0f
            }
        };

        var state0 = BuildDutyTraversalState(world, mockActions);
        var out0 = actuator.Update(MakeActuationInput(0L, 150f, world.Player.ObjectId, true, seg, state0));
        Assert.True(out0.HasPendingDutyAction);
        Assert.True(mockActions.TryUseAction(shieldActionId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        actuator.ConfirmDutyActionSubmitted(shieldActionId, 0L);

        // RTT 中途：序号与充能均未变化，保持在途锁。
        world.Advance(80);
        var midState = BuildDutyTraversalState(world, mockActions);
        var midOut = actuator.Update(MakeActuationInput(80L, 150f, world.Player.ObjectId, true, seg, midState));
        Assert.True(actuator.IsInFlightLockActive);
        Assert.Equal(MechanicsActuationState.InFlightPending, midOut.State);

        // RTT 落地：ReadActionQueue.Sequence 推进 + 充能从 2 降到 1 -> 立即提前确认释放。
        world.Advance(80);
        mockActions.FlushDueEffects();
        var doneState = BuildDutyTraversalState(world, mockActions);
        var doneOut = actuator.Update(MakeActuationInput(160L, 150f, world.Player.ObjectId, true, seg, doneState));
        Assert.False(actuator.IsInFlightLockActive);
        Assert.Equal(MechanicsActuationState.CooldownSuppress, doneOut.State);
    }

    private static TraversalStateSnapshot BuildDutyTraversalState(SimulatedCombatWorld world, MockMemApiAction actions)
    {
        Span<DutyActionSlotSnapshot> slots = stackalloc DutyActionSlotSnapshot[2];
        var count = actions.ReadDutyActions(slots);
        var state = new TraversalStateSnapshot
        {
            ActiveMask = world.HasPlayerStatus(LevitateStatusId) ? TraversalStateMask.Levitating : TraversalStateMask.None,
            CurrentIslandId = 0,
            ElevationY = 0f
        };
        if (count > 0)
        {
            state.DutyAction0 = new DutyActionSlotState
            {
                ActionId = slots[0].ActionId,
                AdjustedActionId = slots[0].AdjustedActionId,
                IsActive = slots[0].IsActive,
                CurrentCharges = slots[0].CurrentCharges,
                MaxCharges = slots[0].MaxCharges,
                CooldownRemainingSec = slots[0].CooldownRemainingMs / 1000f,
                CastTimeSec = slots[0].CastTimeMs / 1000f,
                IsGcd = slots[0].IsGcd,
                IsTargetArea = slots[0].IsTargetArea,
                RangeYalms = slots[0].RangeYalms
            };
        }
        return state;
    }

    private static MechanicsActuationFrameInput MakeActuationInput(
        long nowMs,
        float estimatedRttMs,
        ulong playerObjectId,
        bool autoDutyActions,
        in TrajectorySegment seg,
        in TraversalStateSnapshot traversal) => new()
        {
            NowMs = nowMs,
            NowSec = nowMs / 1000f,
            EstimatedRttMs = estimatedRttMs,
            PlayerPos3D = Vector3.Zero,
            PlayerObjectId = playerObjectId,
            AutoUseMechanicDutyActions = autoDutyActions,
            HasActiveTransition = true,
            ActiveTransitionSegment = seg,
            TraversalState = traversal
        };

    private sealed class FixedComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest { get; set; } = MicroMovementRequest.None;
    }

    private sealed class StubMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest { get; set; } = MacroMovementRequest.None;
    }

    private sealed class SpyTargetSelector : ICombatFrameTargetSelector
    {
        public bool IsExternalAutoTargetSuspended { get; private set; }
        public void SetExternalSuspendAutoTarget(bool suspended) => IsExternalAutoTargetSuspended = suspended;
        public bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId)
        {
            selectedObjectId = 0UL;
            return false;
        }
    }

    private sealed class SpySnapshotSource : ICombatFrameSnapshotSource
    {
        public ulong LastProgrammaticTargetId { get; private set; }
        public long MonotonicTimeMs => 0L;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new() { SampledAtMs = sampledAtMs };
        public PlayerSnapshot? ReadPlayer() => null;
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = default;
            return 0;
        }
        public void OnProgrammaticTargetSelected(ulong objectId) => LastProgrammaticTargetId = objectId;
    }
}
