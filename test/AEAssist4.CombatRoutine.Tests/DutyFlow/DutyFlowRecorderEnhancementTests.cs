using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>
/// DutyFlow 录制增强（被控屏蔽与恢复衔接、战斗中移动排除、方向转折点优先采集与高程保护）的回归测试。
/// </summary>
public sealed class DutyFlowRecorderEnhancementTests
{
    private const uint TerritoryA = 1314u;
    private const uint TerritoryB = 1315u;
    private const ulong PlayerId = 0x1000_0001UL;

    // ── 1. DutyFlowWorldSensor：主角被控 / 过场 / 过图识别与 BoundByDuty 区分 ──

    [Theory]
    [InlineData(ConditionFlag.BoundByDuty)]
    [InlineData(ConditionFlag.BoundByDuty56)]
    [InlineData(ConditionFlag.BoundByDuty95)]
    [InlineData(ConditionFlag.InDeepDungeon)]
    [InlineData(ConditionFlag.NormalConditions)]
    [InlineData(ConditionFlag.Jumping)]
    [InlineData(ConditionFlag.Swimming)]
    [InlineData(ConditionFlag.Diving)]
    [InlineData(ConditionFlag.Mounted)]
    [InlineData(ConditionFlag.Casting)]
    public void WorldSensorDoesNotTreatNormalDungeonOrMovementConditionsAsControlSuspended(ConditionFlag flag)
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var condition = new StubCondition(flag);
        var sensor = new DutyFlowWorldSensor(config, recorder: null, auras: null, dutyControl: null, condition: condition);

        sensor.OnCombatFrame(CreateFrame(new Vector3(10f, 1f, 0f)), isCombatPaused: false, isCombatStopped: false);

        Assert.True(sensor.TryTakeFrame(out var state));
        Assert.False(state.IsPlayerControlSuspended);
        Assert.False(state.IsBetweenAreas);
    }

    [Theory]
    [InlineData(ConditionFlag.BeingMoved, false)]
    [InlineData(ConditionFlag.Jumping61, false)]
    [InlineData(ConditionFlag.BetweenAreas, true)]
    [InlineData(ConditionFlag.BetweenAreas51, true)]
    [InlineData(ConditionFlag.UsingChocoboTaxi, false)]
    [InlineData(ConditionFlag.RidingPillion, false)]
    [InlineData(ConditionFlag.MountImmobile, false)]
    [InlineData(ConditionFlag.Mounting, false)]
    [InlineData(ConditionFlag.WatchingCutscene, false)]
    [InlineData(ConditionFlag.WatchingCutscene78, false)]
    [InlineData(ConditionFlag.OccupiedInCutSceneEvent, false)]
    [InlineData(ConditionFlag.OccupiedInQuestEvent, false)]
    [InlineData(ConditionFlag.OccupiedInEvent, false)]
    [InlineData(ConditionFlag.Occupied, false)]
    [InlineData(ConditionFlag.Occupied30, false)]
    [InlineData(ConditionFlag.Occupied33, false)]
    [InlineData(ConditionFlag.Occupied38, false)]
    [InlineData(ConditionFlag.Occupied39, false)]
    [InlineData(ConditionFlag.Unconscious, false)]
    [InlineData(ConditionFlag.SufferingStatusAffliction, false)]
    [InlineData(ConditionFlag.SufferingStatusAffliction2, false)]
    [InlineData(ConditionFlag.SufferingStatusAffliction63, false)]
    [InlineData(ConditionFlag.SufferingStatusAffliction72, false)]
    [InlineData(ConditionFlag.SufferingStatusAffliction73, false)]
    public void WorldSensorDetectsExternalControlConditions(ConditionFlag flag, bool expectBetweenAreas)
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        // 即使同时带有正常副本位 BoundByDuty，也应正确识别外部控制态。
        var condition = new StubCondition(ConditionFlag.BoundByDuty, flag);
        var sensor = new DutyFlowWorldSensor(config, recorder: null, auras: null, dutyControl: null, condition: condition);

        sensor.OnCombatFrame(CreateFrame(new Vector3(10f, 1f, 0f)), isCombatPaused: false, isCombatStopped: false);

        Assert.True(sensor.TryTakeFrame(out var state));
        Assert.True(state.IsPlayerControlSuspended);
        Assert.Equal(expectBetweenAreas, state.IsBetweenAreas);
    }

    [Theory]
    [InlineData(2u)]     // Stun
    [InlineData(3u)]     // Sleep
    [InlineData(13u)]    // Bind
    [InlineData(66u)]    // Terror
    [InlineData(292u)]   // Fetters
    [InlineData(296u)]   // Hysteria
    [InlineData(484u)]   // Knockback
    [InlineData(610u)]   // Petrification
    [InlineData(783u)]   // Down for the Count
    [InlineData(911u)]   // Thin Ice
    [InlineData(1257u)]  // Forced March
    [InlineData(1422u)]  // Temporary Misdirection
    [InlineData(1731u)]  // Deep Freeze
    [InlineData(3629u)]  // Forced March (Backward)
    [InlineData(4150u)]  // Deep Freeze (variant)
    public void WorldSensorDetectsExternalControlStatusesOnPlayerOnly(uint statusId)
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var sensor = new DutyFlowWorldSensor(config);

        // 状态挂在主角身上且处于激活态 -> 置位 IsPlayerControlSuspended。
        sensor.OnCombatFrame(
            CreateFrame(new Vector3(5f, 1f, 0f), statuses: [new StatusSnapshot(PlayerId, statusId, 0x2000UL, 5000, 1)]),
            isCombatPaused: false,
            isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var playerControlled));
        Assert.True(playerControlled.IsPlayerControlSuspended);

        // 相同状态挂在敌人身上 -> 不误判主角被控。
        sensor.OnCombatFrame(
            CreateFrame(new Vector3(5f, 1f, 0f), statuses: [new StatusSnapshot(0x4000_0001UL, statusId, PlayerId, 5000, 1)]),
            isCombatPaused: false,
            isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var enemyControlled));
        Assert.False(enemyControlled.IsPlayerControlSuspended);

        // 已过期的状态（RemainingMs < 0）-> 不误判主角被控。
        sensor.OnCombatFrame(
            CreateFrame(new Vector3(5f, 1f, 0f), statuses: [new StatusSnapshot(PlayerId, statusId, 0x2000UL, -100, 1)]),
            isCombatPaused: false,
            isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var expired));
        Assert.False(expired.IsPlayerControlSuspended);
    }

    [Fact]
    public void WorldSensorIgnoresNormalBeneficialBuffsAndDetectsDeadOrCutsceneOrSpecialJump()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var auras = new StubMemApiAura();
        var dutyControl = new StubDutyControl();
        var sensor = new DutyFlowWorldSensor(config, recorder: null, auras: auras, dutyControl: dutyControl);

        // 常规食物/冲刺增益与普通跳跃均不视为被控。
        auras.Flags = PlayerLocomotionFlags.IsNormalJumping | PlayerLocomotionFlags.IsJumping;
        sensor.OnCombatFrame(
            CreateFrame(new Vector3(5f, 1f, 0f), statuses:
            [
                new StatusSnapshot(PlayerId, 48u, PlayerId, 1800_000, 0),
                new StatusSnapshot(PlayerId, 50u, PlayerId, 10_000, 0)
            ]),
            isCombatPaused: false,
            isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var normal));
        Assert.False(normal.IsPlayerControlSuspended);

        // 跳板强制腾空（Jumping61）置位被控。
        auras.Flags = PlayerLocomotionFlags.IsSpecialJumping;
        sensor.OnCombatFrame(CreateFrame(new Vector3(5f, 1f, 0f)), isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var jumpPad));
        Assert.True(jumpPad.IsPlayerControlSuspended);

        // 过场动画置位被控。
        auras.Flags = PlayerLocomotionFlags.None;
        dutyControl.InCutscene = true;
        sensor.OnCombatFrame(CreateFrame(new Vector3(5f, 1f, 0f)), isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var cutscene));
        Assert.True(cutscene.IsPlayerControlSuspended);

        // 死亡置位被控。
        dutyControl.InCutscene = false;
        sensor.OnCombatFrame(CreateFrame(new Vector3(5f, 1f, 0f), isDead: true), isCombatPaused: false, isCombatStopped: false);
        Assert.True(sensor.TryTakeFrame(out var dead));
        Assert.True(dead.IsPlayerControlSuspended);
    }

    // ── 2. DutyFlowRecorder：被控屏蔽与恢复衔接 ──

    [Fact]
    public void RecorderPausesDuringControlSuspensionAndResumesCleanlyWithoutFalseJumpOrControlledPoints()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(TerritoryA, 10u, "d_ctrl", "Control Test", 100, new Vector3(0f, 1f, 0f));

        // 正常脱战前进至 x=10。
        for (var x = 2f; x <= 10f; x += 2f)
        {
            clock.ElapsedMs += 250;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, 1f, 0f)), [], isYesNoOpen: false);
        }

        // 进入被控态（例如击退/滑冰/强制移动/过场），被外部拖动 18y 到 x=28（超过 12y 瞬移阈值）。
        foreach (var x in new[] { 15f, 22f, 28f })
        {
            clock.ElapsedMs += 250;
            recorder.UpdateFrame(
                World(TerritoryA, new Vector3(x, 1f, 0f), isControlSuspended: true),
                [],
                isYesNoOpen: false);
        }

        // 在 x=28 恢复控制并继续正常步行至 x=38。
        for (var x = 28f; x <= 38f; x += 2f)
        {
            clock.ElapsedMs += 250;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, 1f, 0f)), [], isYesNoOpen: false);
        }
        recorder.Stop();

        // 实时节点不得出现假 Shortcut/Transition，且不得包含被控中间点 (15/22)。
        Assert.DoesNotContain(recorder.Nodes, n => n.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut);
        Assert.DoesNotContain(recorder.Nodes, n => MathF.Abs(n.Position.X - 15f) < 0.01f || MathF.Abs(n.Position.X - 22f) < 0.01f);
        Assert.Contains(recorder.Nodes, n => MathF.Abs(n.Position.X - 10f) < 0.01f);
        Assert.Contains(recorder.Nodes, n => MathF.Abs(n.Position.X - 28f) < 0.01f);

        // 原始录制应含 IsControlSuspended 断点且不含被控期间中间点；经导入器生成合法分段流程。
        var recording = recorder.BuildRecording(DutyEntryMode.DutySupport);
        Assert.Contains(recording.Samples, s => s.IsControlSuspended);
        Assert.DoesNotContain(recording.Samples, s => MathF.Abs(s.Position.X - 15f) < 0.01f || MathF.Abs(s.Position.X - 22f) < 0.01f);

        var imported = new DutyFlowRecordingImporter().Import(recording);
        Assert.True(imported.Report.Validation.IsValid,
            string.Join("; ", imported.Report.Validation.Issues.Select(i => $"{i.Code} {i.NodeId}: {i.Message}")));
        Assert.DoesNotContain(imported.Document.Nodes, n => n.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut);
        var routes = imported.Document.Nodes.Where(n => n.Kind == DutyFlowNodeKind.PullAnchor).ToArray();
        Assert.Equal(2, routes.Length);
        Assert.Equal(10f, routes[0].Position.X);
        Assert.Equal(38f, routes[1].Position.X);
    }

    [Fact]
    public void RecorderStillEmitsGenuineAreaTransitionAfterBetweenAreasSuspension()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(TerritoryA, 10u, "d_warp", "Warp Test", 100, new Vector3(0f, 1f, 0f));

        clock.ElapsedMs += 500;
        recorder.UpdateFrame(World(TerritoryA, new Vector3(8f, 1f, 0f)), [], isYesNoOpen: false);

        // 过图读条期间暂停采样。
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(
            World(TerritoryA, new Vector3(8f, 1f, 0f), isControlSuspended: true, isBetweenAreas: true),
            [],
            isYesNoOpen: false);

        // 读图结束落在目标区新坐标，应自动识别为真实 area-warp 转场。
        clock.ElapsedMs += 1000;
        recorder.UpdateFrame(World(TerritoryB, new Vector3(80f, 5f, 0f)), [], isYesNoOpen: false);
        recorder.Stop();

        var transition = Assert.Single(recorder.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
        Assert.Equal(new DutyFlowVector3(8f, 1f, 0f), transition.Position);
        Assert.Equal(new DutyFlowVector3(80f, 5f, 0f), transition.ExpectedDestination);
    }

    [Fact]
    public void RecorderWaitsUntilControlResumesBeforeLockingShortcutLandingDestination()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(TerritoryA, 10u, "d_shortcut", "Shortcut Test", 100, new Vector3(0f, 1f, 0f));
        recorder.RecordInteraction(500UL, 2000700u, DutyInteractableKind.Shortcut, new Vector3(4f, 1f, 0f), requiresYesNo: false);

        // 跳板飞行/黑屏传送中（IsControlSuspended=true）路过空中点 (35,15,0)，不应提前定格落点。
        clock.ElapsedMs += 300;
        recorder.UpdateFrame(
            World(TerritoryA, new Vector3(35f, 15f, 0f), isControlSuspended: true),
            [],
            isYesNoOpen: false);

        // 落地恢复控制于 (70,4,0)，正确回填最终落点。
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(World(TerritoryA, new Vector3(70f, 4f, 0f)), [], isYesNoOpen: false);
        recorder.Stop();

        var shortcut = Assert.Single(recorder.Nodes, n => n.Kind == DutyFlowNodeKind.Shortcut);
        Assert.Equal(new DutyFlowVector3(70f, 4f, 0f), shortcut.ExpectedDestination);
    }

    // ── 3. DutyFlowRecorder：战斗中移动彻底排除与脱战衔接 ──

    [Fact]
    public void RecorderExcludesInCombatMovementAndAvoidsFalseTeleportOnCombatExit()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(TerritoryA, 10u, "d_combat", "Combat Test", 100, new Vector3(0f, 1f, 0f));

        // 进战前正常走向 x=10。
        for (var x = 2f; x <= 10f; x += 2f)
        {
            clock.ElapsedMs += 250;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, 1f, 0f)), [], isYesNoOpen: false);
        }

        // 进战后大幅位移（突进 20y、跑位 55y、高差 5y），全部必须屏蔽。
        foreach (var combatPos in new[]
        {
            new Vector3(12f, 1f, 0f),
            new Vector3(32f, 1f, 8f),
            new Vector3(65f, 6f, -12f),
            new Vector3(30f, 1f, 0f)
        })
        {
            clock.ElapsedMs += 250;
            recorder.UpdateFrame(World(TerritoryA, combatPos, inCombat: true), [], isYesNoOpen: false);
        }

        // 脱战于 x=30（距进战前 x=10 达 20y），不得误判为传送，接着步行至 x=42。
        for (var x = 30f; x <= 42f; x += 2f)
        {
            clock.ElapsedMs += 250;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, 1f, 0f)), [], isYesNoOpen: false);
        }
        recorder.Stop();

        // 实时节点不含任何战中点，且无假跳点。
        Assert.DoesNotContain(recorder.Nodes, n => n.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut);
        Assert.DoesNotContain(recorder.Nodes, n => MathF.Abs(n.Position.X - 32f) < 0.01f || MathF.Abs(n.Position.X - 65f) < 0.01f);
        Assert.Contains(recorder.Nodes, n => MathF.Abs(n.Position.X - 10f) < 0.01f);
        Assert.Contains(recorder.Nodes, n => MathF.Abs(n.Position.X - 30f) < 0.01f);

        // 原始样本仅有一条进战边界，不含战中跑位点；离线导入生成两段合法路线。
        var recording = recorder.BuildRecording(DutyEntryMode.DutySupport);
        Assert.Single(recording.Samples, s => s.InCombat);
        Assert.DoesNotContain(recording.Samples, s => MathF.Abs(s.Position.X - 32f) < 0.01f || MathF.Abs(s.Position.X - 65f) < 0.01f);

        var imported = new DutyFlowRecordingImporter().Import(recording);
        Assert.True(imported.Report.Validation.IsValid,
            string.Join("; ", imported.Report.Validation.Issues.Select(i => $"{i.Code} {i.NodeId}: {i.Message}")));
        Assert.DoesNotContain(imported.Document.Nodes, n => n.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut);
        var routes = imported.Document.Nodes.Where(n => n.Kind == DutyFlowNodeKind.PullAnchor).ToArray();
        Assert.Equal(2, routes.Length);
        Assert.Equal(10f, routes[0].Position.X);
        Assert.Equal(42f, routes[1].Position.X);
    }

    // ── 4. 方向变化小降频（直行稀疏 vs 转折点精准采集 & 坡度/高度保护） ──

    [Fact]
    public void RecorderIsSparseOnStraightCorridorAndCapturesTurningCornersAccurately()
    {
        // A. 60y 平直走廊（每帧 1y 步进）：直行段大幅降频。
        var straightClock = new ManualClock();
        var straightRecorder = new DutyFlowRecorder(straightClock);
        straightRecorder.Start(TerritoryA, 10u, "d_straight", "Straight", 100, new Vector3(0f, 1f, 0f));
        for (var x = 1f; x <= 60f; x += 1f)
        {
            straightClock.ElapsedMs += 200;
            straightRecorder.UpdateFrame(World(TerritoryA, new Vector3(x, 1f, 0f)), [], isYesNoOpen: false);
        }
        straightRecorder.Stop();

        var straightRecording = straightRecorder.BuildRecording(DutyEntryMode.DutySupport);
        // 实时节点仅起点 + 42y 兜底点（<= 2 个）；原始样本每 ~10y 一条（<= 8 条，远少于旧版 31 条）。
        Assert.InRange(straightRecorder.Nodes.Count, 2, 3);
        Assert.True(straightRecording.Samples.Count <= 8, $"Expected <= 8 straight samples, got {straightRecording.Samples.Count}");

        var straightImported = new DutyFlowRecordingImporter().Import(straightRecording);
        var straightAnchor = Assert.Single(straightImported.Document.Nodes);
        Assert.True(straightAnchor.Waypoints.Count <= 2, $"Expected sparse straight waypoints, got {straightAnchor.Waypoints.Count}");

        // B. 48y 折线走廊（3 个 90 度拐角）：实时节点与离线导入均精准保留 3 个拐角顶点。
        var cornerClock = new ManualClock();
        var cornerRecorder = new DutyFlowRecorder(cornerClock);
        cornerRecorder.Start(TerritoryA, 10u, "d_corners", "Corners", 100, new Vector3(0f, 1f, 0f));
        foreach (var pt in BuildZigZagPath())
        {
            cornerClock.ElapsedMs += 200;
            cornerRecorder.UpdateFrame(World(TerritoryA, pt), [], isYesNoOpen: false);
        }
        cornerRecorder.Stop();

        // 实时节点精准采到三个拐点 (12,1,0)、(12,1,12)、(24,1,12)。
        Assert.Contains(cornerRecorder.Nodes, n => DistanceXZ(n.Position, 12f, 0f) <= 1.1f);
        Assert.Contains(cornerRecorder.Nodes, n => DistanceXZ(n.Position, 12f, 12f) <= 1.1f);
        Assert.Contains(cornerRecorder.Nodes, n => DistanceXZ(n.Position, 24f, 12f) <= 1.1f);

        // 拐角路径实时节点数显著多于同长度直行段，且离线导入精确保留全部拐点。
        Assert.True(cornerRecorder.Nodes.Count > straightRecorder.Nodes.Count);
        var cornerImported = new DutyFlowRecordingImporter().Import(cornerRecorder.BuildRecording(DutyEntryMode.DutySupport));
        Assert.True(cornerImported.Report.Validation.IsValid);
        var cornerAnchor = Assert.Single(cornerImported.Document.Nodes);
        Assert.Contains(cornerAnchor.Waypoints, p => DistanceXZ(p, 12f, 0f) <= 1.1f);
        Assert.Contains(cornerAnchor.Waypoints, p => DistanceXZ(p, 12f, 12f) <= 1.1f);
        Assert.Contains(cornerAnchor.Waypoints, p => DistanceXZ(p, 24f, 12f) <= 1.1f);
    }

    [Fact]
    public void RecorderIgnoresSmallLateralWobbleWhileWalkingStraight()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(TerritoryA, 10u, "d_wobble", "Wobble", 100, new Vector3(0f, 1f, 0f));

        for (var i = 1; i <= 30; i++)
        {
            clock.ElapsedMs += 200;
            var zWobble = (i % 2 == 0) ? 0.25f : -0.25f;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(i, 1f, zWobble)), [], isYesNoOpen: false);
        }
        recorder.Stop();

        // 30y 内仅 ±0.25y 微幅摆动，不误触发拐角采样（实时节点仅起点 1 个）。
        Assert.Single(recorder.Nodes);
    }

    [Fact]
    public void RecorderAndImporterPreserveElevationOnStraightRampAndStaircase()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(TerritoryA, 10u, "d_ramp", "Ramp", 100, new Vector3(0f, 0f, 0f));

        // 水平方向完全笔直（Z 恒为 0）：平地 0..10 -> 上坡 10..22（高度 0 -> 6）-> 平地 22..32。
        for (var x = 1; x <= 10; x++)
        {
            clock.ElapsedMs += 200;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, 0f, 0f)), [], isYesNoOpen: false);
        }
        for (var x = 11; x <= 22; x++)
        {
            clock.ElapsedMs += 200;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, (x - 10) * 0.5f, 0f)), [], isYesNoOpen: false);
        }
        for (var x = 23; x <= 32; x++)
        {
            clock.ElapsedMs += 200;
            recorder.UpdateFrame(World(TerritoryA, new Vector3(x, 6f, 0f)), [], isYesNoOpen: false);
        }
        recorder.Stop();

        // 即使无水平拐弯，实时节点也保留了斜坡高度变化节点（高度跨度覆盖低处、中段与高处）。
        Assert.True(recorder.Nodes.Count >= 3, $"Expected elevation nodes on ramp, got {recorder.Nodes.Count}");
        Assert.Contains(recorder.Nodes, n => n.Position.Y is >= 2.5f and <= 4.0f);
        Assert.Contains(recorder.Nodes, n => n.Position.Y >= 5.5f);

        // 端到端离线导入保留坡脚、坡中与坡顶高程点。
        var rec = recorder.BuildRecording(DutyEntryMode.DutySupport);
        var imported = new DutyFlowRecordingImporter().Import(rec);
        Assert.True(imported.Report.Validation.IsValid);
        var anchor = Assert.Single(imported.Document.Nodes);
        var diag = $"Samples=[{string.Join(", ", rec.Samples.Select(s => $"({s.Position.X:0.#},{s.Position.Y:0.#})"))}] Waypoints=[{string.Join(", ", anchor.Waypoints.Select(p => $"({p.X:0.#},{p.Y:0.#})"))}]";
        Assert.True(anchor.Waypoints.Any(p => MathF.Abs(p.X - 10f) <= 1.1f && MathF.Abs(p.Y) <= 0.6f), diag);
        Assert.True(anchor.Waypoints.Any(p => p.X > 10f && p.X < 22f && p.Y is >= 2.0f and <= 5.5f), diag);
        Assert.True(anchor.Waypoints.Any(p => MathF.Abs(p.X - 22f) <= 1.1f && p.Y >= 5.4f), diag);
        Assert.Equal(6f, anchor.Position.Y);
    }

    // ── 测试辅助 ──

    private static IEnumerable<Vector3> BuildZigZagPath()
    {
        for (var x = 1; x <= 12; x++)
            yield return new Vector3(x, 1f, 0f);
        for (var z = 1; z <= 12; z++)
            yield return new Vector3(12f, 1f, z);
        for (var x = 13; x <= 24; x++)
            yield return new Vector3(x, 1f, 12f);
        for (var z = 13; z <= 24; z++)
            yield return new Vector3(24f, 1f, z);
    }

    private static float DistanceXZ(DutyFlowVector3 p, float x, float z)
    {
        var dx = p.X - x;
        var dz = p.Z - z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }

    private static DutyFlowWorldState World(
        uint territoryId,
        Vector3 position,
        bool inCombat = false,
        bool isControlSuspended = false,
        bool isBetweenAreas = false,
        bool isDead = false) =>
        new(
            TerritoryId: territoryId,
            InDuty: true,
            IsDutyStarted: true,
            IsDutyOver: false,
            InCombat: inCombat,
            IsDead: isDead,
            IsCasting: false,
            PlayerId: PlayerId,
            PlayerLevel: 100,
            PlayerRole: DutyFlowRoleCategory.Melee,
            PlayerPosition: position,
            FoodRemainingSec: null,
            EncounterInBossBattle: false,
            CurrentTargetObjectId: 0UL,
            IsPlayerControlSuspended: isControlSuspended,
            IsBetweenAreas: isBetweenAreas);

    private static CombatFrame CreateFrame(
        Vector3 playerPos,
        bool isDead = false,
        bool isBetweenAreas = false,
        StatusSnapshot[]? statuses = null)
    {
        var player = new PlayerSnapshot(
            ObjectId: PlayerId,
            JobId: JobId.Warrior,
            Level: 100,
            PositionYalms: playerPos,
            FacingRadians: 0f,
            CurrentHp: isDead ? 0u : 100_000u,
            MaxHp: 100_000u,
            CurrentMp: 10_000u,
            MaxMp: 10_000u,
            IsDead: isDead,
            InCombat: false);
        var encounter = new EncounterSnapshot(
            false,
            null,
            null,
            TerritoryA,
            10u,
            DutyState.InProgress,
            null,
            false,
            false,
            false,
            null)
        {
            IsDutyStarted = true,
            IsBetweenAreas = isBetweenAreas
        };
        return new CombatFrame(
            Header: new CombatFrameHeader(1000L, TerritoryA, 1UL),
            Player: player,
            CurrentTarget: new CurrentTargetSnapshot(null),
            Party: ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            Entities: ReadOnlyMemory<EntitySnapshot>.Empty,
            Statuses: statuses ?? Array.Empty<StatusSnapshot>(),
            JobGauge: null,
            ActionStates: ReadOnlyMemory<ActionStateSnapshot>.Empty,
            Encounter: encounter,
            ExecutionWindow: default,
            Events: default,
            ExecutionHistory: default,
            PriorityRequestHistory: default,
            TargetMemory: default);
    }

    private sealed class ManualClock : IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1000;
    }

    private sealed class StubCondition(params ConditionFlag[] activeFlags) : ICondition
    {
        private readonly HashSet<ConditionFlag> _flags = [.. activeFlags];

        public int MaxEntries => 0;
        public nint Address => nint.Zero;
        public bool this[int flag] => _flags.Contains((ConditionFlag)flag);
        public bool this[ConditionFlag flag] => _flags.Contains(flag);
        public IReadOnlySet<ConditionFlag> AsReadOnlySet() => _flags;
        public bool Any() => _flags.Count > 0;
        public bool Any(params ConditionFlag[] flags) => flags.Any(_flags.Contains);
        public bool AnyExcept(params ConditionFlag[] except) => _flags.Any(f => !except.Contains(f));
        public bool OnlyAny(params ConditionFlag[] other) => _flags.All(other.Contains);
        public bool EqualTo(params ConditionFlag[] other) => _flags.SetEquals(other);
        public event ICondition.ConditionChangeDelegate? ConditionChange { add { } remove { } }
    }

    private sealed class StubMemApiAura : IMemApiAura
    {
        public PlayerLocomotionFlags Flags { get; set; }
        public bool IsInCombat() => false;
        public bool IsBetweenAreas() => (Flags & PlayerLocomotionFlags.IsBetweenAreas) != 0;
        public bool IsPlayerOccupied() => (Flags & PlayerLocomotionFlags.IsOccupied) != 0;
        public PlayerLocomotionFlags ReadLocomotionFlags() => Flags;
    }

    private sealed class StubDutyControl : IMemApiDutyControl
    {
        public bool InCutscene { get; set; }
        public bool TryQueueTrustDuty(uint contentFinderConditionId, ReadOnlySpan<byte> preferredMemberIds = default) => false;
        public bool TryQueueDutySupport(uint contentFinderConditionId) => false;
        public bool TryQueueRegularDuty(uint contentFinderConditionId, in AEAssist4.Framework.MemApi.DutyQueueOptions options = default) => false;
        public void RestoreQueueOptions() { }
        public bool TryCancelDutyQueue() => false;
        public AEAssist4.Framework.MemApi.DutyQueueState GetQueueState() => AEAssist4.Framework.MemApi.DutyQueueState.Idle;
        public bool IsDutyConfirmOpen() => false;
        public bool TryConfirmDuty() => false;
        public bool TryLeaveDuty(bool forced = false) => false;
        public bool IsRevivePromptOpen() => false;
        public bool TryConfirmRevive() => false;
        public bool IsInCutscene() => InCutscene;
        public bool TrySkipCutscene() => false;
        public int CopyPendingLoot(Span<PendingLootItem> destination) => 0;
        public bool TryRollLoot(int lootIndex, LootRollAction action) => false;
        public EquipmentDurabilitySummary ReadEquippedDurability(int thresholdPercent = 20) => default;
        public bool TrySelfRepairEquipped() => false;
        public bool TryEquipRecommendedGear() => false;
    }
}
