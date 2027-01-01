using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.TargetSelector;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>
/// P0 极速转火与帧序管线回归测试：验证 16 槽零分配 PriorityTargets、超距/遮挡/无敌/1HP 回退、
/// 0ms 节流与手动锁定语义修正、定向格挡切火，以及 IPreTargetFrameConsumer → ApplyTargetSelection → ICombatFrameConsumer 同帧顺序。
/// </summary>
[Collection(RuntimePerfCollection.Name)]
public sealed class TargetPipelineFastSwitchTests
{
    private const ulong PlayerId = 1;
    private const ulong BossId = 10;
    private const ulong AddEastId = 11;
    private const ulong AddWestId = 12;
    private const ulong AddSouthId = 13;
    private const uint BossDataId = 100;
    private const uint AddDataId = 101;
    private const uint InvincibleStatusId = 325;

    [Fact]
    public void EncounterMechanicSink_MultiSlotPriorityTargets_SortsDeduplicatesCapsAndTracksFingerprint()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1f);

        Assert.Equal(0, sink.PriorityTargetCount);
        Assert.Equal(0UL, sink.PriorityTargetsFingerprint);
        Assert.Null(sink.PriorityTarget);
        Assert.Throws<ArgumentOutOfRangeException>(() => sink.GetPriorityTarget(0));

        // 写入 18 个不同小怪（优先级递增），验证满 16 槽后按优先级降序保留最高 16 个。
        for (var i = 1; i <= 18; i++)
        {
            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = 100UL + (ulong)i,
                DataId = AddDataId,
                Kind = PriorityTargetKind.FocusAdd,
                Priority = i * 10,
                ReasonCode = "add",
            });
        }

        Assert.Equal(EncounterMechanicSink.MaxPriorityTargets, sink.PriorityTargetCount);
        Assert.Equal(16, sink.PriorityTargets.Length);
        Assert.Equal(180, sink.PriorityTarget?.Priority);
        Assert.Equal(118UL, sink.PriorityTarget?.EntityId);
        Assert.Equal(sink.PriorityTarget!.Value, sink.GetPriorityTarget(0));
        Assert.Equal(30, sink.GetPriorityTarget(15).Priority);
        Assert.Equal(103UL, sink.GetPriorityTarget(15).EntityId);
        for (var i = 1; i < sink.PriorityTargetCount; i++)
            Assert.True(sink.GetPriorityTarget(i - 1).Priority >= sink.GetPriorityTarget(i).Priority);

        // 同 ObjectId 写入更低优先级不覆盖也不推进代次。
        var genBeforeDupLow = sink.PriorityTargetsGeneration;
        var fpBeforeDupLow = sink.PriorityTargetsFingerprint;
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = 118UL,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 50,
            ReasonCode = "lower_dup",
        });
        Assert.Equal(180, sink.GetPriorityTarget(0).Priority);
        Assert.Equal(genBeforeDupLow, sink.PriorityTargetsGeneration);
        Assert.Equal(fpBeforeDupLow, sink.PriorityTargetsFingerprint);

        // 同 ObjectId 写入更高优先级则原地升级并重排至槽位 0，指纹同步变化。
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = 103UL,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 500,
            ReasonCode = "upgraded_add",
        });
        Assert.Equal(EncounterMechanicSink.MaxPriorityTargets, sink.PriorityTargetCount);
        Assert.Equal(103UL, sink.GetPriorityTarget(0).EntityId);
        Assert.Equal(500, sink.GetPriorityTarget(0).Priority);
        Assert.Equal(103UL, sink.PriorityTarget?.EntityId);
        Assert.NotEqual(fpBeforeDupLow, sink.PriorityTargetsFingerprint);

        // 跨帧重新提交相同集合（顺序互换）保持指纹与跨帧代次均不变；新增或清空立即推进代次与指纹。
        var genFrame1 = sink.PriorityTargetsGeneration;
        sink.BeginFrame(2f);
        Assert.Equal(0, sink.PriorityTargetCount);
        Assert.Equal(0UL, sink.PriorityTargetsFingerprint);
        Assert.Null(sink.PriorityTarget);
        Assert.True(sink.PriorityTargetsGeneration > genFrame1);

        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "east" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddWestId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "west" });
        var fpTwoAdds = sink.PriorityTargetsFingerprint;
        var genTwoAdds = sink.PriorityTargetsGeneration;
        Assert.NotEqual(0UL, fpTwoAdds);

        sink.BeginFrame(3f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddWestId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "west" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "east" });
        Assert.Equal(fpTwoAdds, sink.PriorityTargetsFingerprint);
        Assert.Equal(genTwoAdds, sink.PriorityTargetsGeneration);

        // 下一帧新增第三只小怪，代次递增 1 且指纹变化。
        sink.BeginFrame(4f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "east" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddWestId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "west" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddSouthId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "south" });
        Assert.Equal(genTwoAdds + 1UL, sink.PriorityTargetsGeneration);
        Assert.NotEqual(fpTwoAdds, sink.PriorityTargetsFingerprint);

        // 兼容原有信号属性。
        sink.SubmitSprintWindow(new SprintWindowSpec { StartSec = 3f, EndSec = 5f, MinDistanceYalms = 10f, ReasonCode = "sprint" });
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.DirectionalParry,
            SourceEntityId = BossId,
            ActionOrStatusId = 680u,
            TriggerAtSec = 6f,
            DirectionRad = MathF.PI,
            ArcHalfAngleRad = MathF.PI * 0.25f,
            Severity = 3,
            HintCode = "directional_parry",
        });
        Assert.True(sink.WantSprint);
        Assert.NotNull(sink.NextDirectionalParryInSec);
        Assert.Equal(1, sink.DirectionalParries.Length);
        Assert.Equal(BossId, sink.DirectionalParries[0].SourceEntityId);
    }

    [Fact]
    public void MultiSlotPriorityTargets_FallsBackToNextReachableAdd_WhenTopSlotOutOfRangeOrBlockedOrInvincibleOrOneHp()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);

        // 槽 0 东侧小怪（priority=30）35y 超距，槽 1 西侧小怪（priority=20）10y 可达，槽 2 南侧小怪（priority=10）12y 可达。
        sink.BeginFrame(1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 30, ReasonCode = "east_far" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddWestId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "west_near" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddSouthId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "south_near" });

        var frame1 = BuildFrame(
            nowMs: 1_000,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(36, 0, 0), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-10, 0, 0), hp: 100_000),
                MakeHostile(AddSouthId, AddDataId, new Vector3(0, 0, -12), hp: 100_000),
            ]);

        Assert.True(selector.TrySelectTarget(in frame1, out var selected1));
        Assert.Equal(AddWestId, selected1);

        // 西侧小怪被地形 LoS 遮挡，自动回退到槽 2 南侧小怪（0ms 绕过 150ms 节流）。
        var frame2 = BuildFrame(
            nowMs: 1_016,
            currentTargetId: AddWestId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(36, 0, 0), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-10, 0, 0), hp: 100_000),
                MakeHostile(AddSouthId, AddDataId, new Vector3(0, 0, -12), hp: 100_000),
            ],
            blockedTargets: [new BlockedTarget(AddWestId, 3_000)]);

        Assert.True(selector.TrySelectTarget(in frame2, out var selected2));
        Assert.Equal(AddSouthId, selected2);

        // 西侧小怪恢复视野但无敌、南侧小怪 1HP 锁血、东侧小怪仍超距：全部优先槽失效时优雅回退常规排序切回 Boss。
        var frame3 = BuildFrame(
            nowMs: 1_032,
            currentTargetId: AddSouthId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(36, 0, 0), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-10, 0, 0), hp: 100_000) with { IsInvincible = true },
                MakeHostile(AddSouthId, AddDataId, new Vector3(0, 0, -12), hp: 1),
            ],
            statuses: [new StatusSnapshot(AddWestId, InvincibleStatusId, null, 10_000, null)]);

        Assert.True(selector.TrySelectTarget(in frame3, out var selected3));
        Assert.Equal(BossId, selected3);
    }

    [Fact]
    public void NewlySpawnedPriority10Add_Breaks150msThrottle_1200msManualHold_AndLazyTurretInZeroMs()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);

        // 第 0 帧（t=1000ms）：自动选中 Boss，开启 150ms 节流。
        sink.BeginFrame(1f);
        var frame0 = BuildFrame(
            nowMs: 1_000,
            currentTargetId: 0UL,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 6), hp: 1_000_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(0, 0, 12), hp: 500_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame0, out var picked0));
        Assert.Equal(BossId, picked0);

        // 第 1 帧（t=1150ms）：玩家手动点选 AddWestId，开启 1200ms 手动锁定（截止 t=2350ms）与新一轮 150ms 节流（截止 t=1300ms）。
        var frame1 = BuildFrame(
            nowMs: 1_150,
            currentTargetId: AddWestId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 6), hp: 1_000_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(0, 0, 12), hp: 500_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame1, out _));

        // 第 2 帧（t=1166ms，距手动锁定仅 16ms < 1200ms、距上次评估仅 16ms < 150ms，且处于 LazyTurret）：
        // AddsPriorityComponent 默认 priority=10 新刷出 AddEastId，必须 0ms 立即转火！
        sink.BeginFrame(1.166f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddEastId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 10,
            ReasonCode = "focus_add",
        });
        var frame2 = BuildFrame(
            nowMs: 1_166,
            currentTargetId: AddWestId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 6), hp: 1_000_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(0, 0, 12), hp: 500_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 8), hp: 150_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame2, out var picked2));
        Assert.Equal(AddEastId, picked2);
    }

    [Fact]
    public void ManualSelectionAfterExistingPriorityAdd_IsBrieflyRespected_ThenBrokenByNewSpawnOrHoldExpiry()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);

        // 第 0 帧：AddEastId（priority=10）已存在，选敌器切到 AddEastId。
        sink.BeginFrame(1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_add" });
        var frame0 = BuildFrame(
            nowMs: 1_000,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame0, out var picked0));
        Assert.Equal(AddEastId, picked0);

        // 第 1 帧（t=1200ms）：在 AddEastId 已存在之后，玩家主动手动切回存活可伤的 Boss（开启 1200ms 手动宽限至 t=2400ms）。
        var frame1 = BuildFrame(
            nowMs: 1_200,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame1, out _));

        // 第 2 帧（t=1500ms < 2400ms）：优先目标集未变化，短暂尊重玩家手动意图。
        var frame2 = BuildFrame(
            nowMs: 1_500,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame2, out _));

        // 第 3 帧（t=1600ms < 2400ms）：新刷出 AddWestId（代次/指纹变化），立即打破手动锁定转火。
        sink.BeginFrame(1.6f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_add" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddWestId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "focus_add_new" });
        var frame3 = BuildFrame(
            nowMs: 1_600,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-5, 0, 6), hp: 100_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame3, out var picked3));
        Assert.Equal(AddWestId, picked3);
    }

    [Fact]
    public void PriorityTargetSetShrinkingToExistingAdd_DoesNotBreakManualHold_WhileNewlySpawnedAddDoes()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);

        // 第 0 帧：双小怪 [AddEastId, AddWestId] 同时存在，选敌器切到 AddEastId。
        sink.BeginFrame(1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "east" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddWestId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "west" });
        var frame0 = BuildFrame(
            nowMs: 1_000,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-5, 0, 6), hp: 100_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame0, out var picked0));
        Assert.Equal(AddEastId, picked0);

        // 第 1 帧（t=1200ms，客户端确认切到 AddEastId 后）：在双小怪并存期间，玩家主动手动点选 Boss（开启 1200ms 手动锁定至 t=2400ms）。
        var frameConfirm = BuildFrame(
            nowMs: 1_050,
            currentTargetId: AddEastId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-5, 0, 6), hp: 100_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frameConfirm, out _));

        var frame1 = BuildFrame(
            nowMs: 1_200,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(-5, 0, 6), hp: 100_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame1, out _));

        // 第 2 帧（t=1400ms < 2400ms）：AddWestId 死亡退表，仅剩原本已在表中的 AddEastId。
        // 集合缩小不得误判为“新刷小怪”，必须继续尊重玩家手动点选的 Boss！
        sink.BeginFrame(1.4f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "east" });
        var frame2 = BuildFrame(
            nowMs: 1_400,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame2, out _));

        // 第 3 帧（t=1500ms < 2400ms）：新刷出 AddSouthId（手动点选时尚未在表中），立刻打破手动锁定转火。
        sink.BeginFrame(1.5f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddEastId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "east" });
        sink.SubmitPriorityTarget(new PriorityTargetSpec { EntityId = AddSouthId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "south_new" });
        var frame3 = BuildFrame(
            nowMs: 1_500,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(5, 0, 6), hp: 100_000),
                MakeHostile(AddSouthId, AddDataId, new Vector3(0, 0, -6), hp: 100_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame3, out var picked3));
        Assert.Equal(AddSouthId, picked3);
    }

    [Theory]
    [InlineData("dead")]
    [InlineData("invincible")]
    [InlineData("one_hp")]
    [InlineData("untargetable")]
    [InlineData("los_blocked")]
    [InlineData("directional_parry")]
    public void CurrentTargetBecomesUndamageableOrParried_BreaksManualHoldThrottleAndLazyTurretInZeroMs(string invalidationMode)
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 25f, phaseBound: true);

        // 第 0 帧：选中 AddEastId。
        sink.BeginFrame(1f);
        var frame0 = BuildFrame(
            nowMs: 1_000,
            currentTargetId: AddEastId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000, facingRad: MathF.PI),
                MakeHostile(AddEastId, AddDataId, new Vector3(0, 0, 8), hp: 200_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame0, out _));

        // 第 1 帧（t=1050ms）：玩家手动点选 Boss（触发 1200ms 手动锁定至 2250ms + 150ms 节流至 1200ms + LazyTurret）。
        var frame1 = BuildFrame(
            nowMs: 1_050,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000, facingRad: MathF.PI),
                MakeHostile(AddEastId, AddDataId, new Vector3(0, 0, 8), hp: 200_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame1, out _));

        // 第 2 帧（t=1066ms，仅 16ms 后）：Boss 立即进入死亡/无敌/1HP/不可选中/LoS 遮挡/正面定向格挡，0ms 切火至 AddEastId。
        var bossEntity = MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000, facingRad: MathF.PI);
        StatusSnapshot[] statuses = [];
        BlockedTarget[] blocked = [];
        switch (invalidationMode)
        {
            case "dead":
                bossEntity = bossEntity with { IsDead = true, CurrentHp = 0 };
                break;
            case "invincible":
                bossEntity = bossEntity with { IsInvincible = true };
                statuses = [new StatusSnapshot(BossId, InvincibleStatusId, null, 10_000, null)];
                break;
            case "one_hp":
                bossEntity = bossEntity with { CurrentHp = 1 };
                break;
            case "untargetable":
                bossEntity = bossEntity with { IsTargetable = false };
                break;
            case "los_blocked":
                blocked = [new BlockedTarget(BossId, 5_000)];
                break;
            case "directional_parry":
                sink.BeginFrame(1.066f);
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.DirectionalParry,
                    SourceEntityId = BossId,
                    ActionOrStatusId = 680u,
                    TriggerAtSec = 6f,
                    DirectionRad = MathF.PI, // Boss 在 (0,0,10) 面向南 (PI)，正对位于原点的玩家。
                    ArcHalfAngleRad = MathF.PI * 0.25f,
                    Severity = 3,
                    HintCode = "directional_parry",
                });
                break;
        }

        var frame2 = BuildFrame(
            nowMs: 1_066,
            currentTargetId: BossId,
            entities:
            [
                bossEntity,
                MakeHostile(AddEastId, AddDataId, new Vector3(0, 0, 8), hp: 200_000),
            ],
            statuses: statuses,
            blockedTargets: blocked);

        Assert.True(selector.TrySelectTarget(in frame2, out var switched));
        Assert.Equal(AddEastId, switched);
    }

    [Fact]
    public void DirectionalParryOnSoloBoss_DoesNotClearOnlyTarget()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var clearedCount = 0;
        var targets = CreateRecordingTargetApi(selectedIds, () => clearedCount++);
        var selector = CreateSelector(targets, sink);

        // 先自动选中唯一 Boss。
        sink.BeginFrame(1f);
        var frame0 = BuildFrame(
            nowMs: 1_000,
            currentTargetId: 0UL,
            entities: [MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000, facingRad: MathF.PI)]);
        Assert.True(selector.TrySelectTarget(in frame0, out var picked));
        Assert.Equal(BossId, picked);
        selectedIds.Clear();

        // 唯一 Boss 开启正面定向格挡：绝不清空硬目标，避免近战无法绕背或丢目标。
        sink.BeginFrame(1.016f);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.DirectionalParry,
            SourceEntityId = BossId,
            ActionOrStatusId = 680u,
            TriggerAtSec = 6f,
            DirectionRad = MathF.PI,
            ArcHalfAngleRad = MathF.PI * 0.25f,
            Severity = 3,
            HintCode = "directional_parry",
        });
        var frame1 = BuildFrame(
            nowMs: 1_016,
            currentTargetId: BossId,
            entities: [MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000, facingRad: MathF.PI)]);
        Assert.False(selector.TrySelectTarget(in frame1, out _));
        Assert.Equal(0, clearedCount);
    }

    [Fact]
    public void CombatRoutineService_RunsPreTargetConsumersBeforeTargetSelection_AndFrameConsumersAfterTargetSelectionInSameFrame()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1238, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Dragoon,
            Role = JobRole.MeleeDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            IsDead = false,
        });
        world.Declare(SimulatedActionSpec.Gcd(DragoonJobFacts.DisembowelId, rangeYalms: 10f) with { ComboDurationMs = 30_000 });
        world.SetEncounter(new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100));
        world.SetEntities([
            new SimEntity(MakeHostile(BossId, BossDataId, new Vector3(0, 0, 4), hp: 1_000_000), "Boss"),
            new SimEntity(MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 4), hp: 200_000), "AddEast"),
        ]);
        world.SetEnemyList([BossId, AddEastId]);
        world.SetCurrentTarget(BossId);
        Assert.True(world.TryUseAction(DragoonJobFacts.DisembowelId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId)).Succeeded);
        world.Advance(2_500);

        var sink = new EncounterMechanicSink();
        var executionOrder = new List<string>();
        ulong? preTargetObservedTarget = null;
        ulong? postTargetObservedTarget = null;
        MeleePositionalSnapshot postTargetObservedPositional = default;
        var positionalChannel = new MeleePositionalSnapshotChannel();

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings
            {
                IsEnabled = true,
                ShowMeleePositionalIndicator = false,
            },
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = false,
                Priority = TargetSelectorPriority.Nearest,
            },
        };

        var targetApi = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                ApplySimulatedSwitch(world, executionOrder, (ulong)args![0]!),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var selector = new TargetSelectorService(config, targetApi, dutyRules: [], priorityTargetSource: sink);

        var preConsumer = new RecordingPreTargetConsumer(frame =>
        {
            executionOrder.Add("pre-target");
            preTargetObservedTarget = frame.CurrentTarget.ObjectId;
            // 在选敌前置阶段同帧写入新刷优先小怪（priority=10）。
            sink.BeginFrame(frame.Header.SampledAtMs / 1000f);
            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = AddEastId,
                DataId = AddDataId,
                Kind = PriorityTargetKind.FocusAdd,
                Priority = 10,
                ReasonCode = "focus_add",
            });
        });

        var postConsumer = new RecordingPostTargetConsumer(frame =>
        {
            executionOrder.Add("post-target");
            postTargetObservedTarget = frame.CurrentTarget.ObjectId;
            postTargetObservedPositional = positionalChannel.Latest;
        });

        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actions, auras),
            targetSelector: selector,
            frameConsumers: [postConsumer],
            preTargetFrameConsumers: [preConsumer],
            positionalChannel: positionalChannel);
        InstallMinimalDragoonRotation(service);

        var ui = new RotationUiService();
        var dispatcher = new BindingDispatcher(service, ui);
        var hotkeys = new CombatRoutineHotkeys(
            ui,
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);

        // 验证同帧严格顺序：IPreTargetFrameConsumer -> ApplyTargetSelection -> ICombatFrameConsumer。
        Assert.Equal(["pre-target", "target-switch", "post-target"], executionOrder);
        Assert.Equal(BossId, preTargetObservedTarget);
        Assert.Equal(AddEastId, postTargetObservedTarget);
        Assert.Equal(AddEastId, world.CurrentTargetObjectId);
        Assert.Equal(AddEastId, service.Snapshot.LastFrame.CurrentTarget.ObjectId);

        // 验证近战身位快照在同帧选敌后即更新且无需开启 UI 指示器即可被下游复用。
        Assert.True(postTargetObservedPositional.IsValid);
        Assert.Equal(MeleePositionalAdvisor.Rear, postTargetObservedPositional.DesiredPositional);
        Assert.Equal(AddEastId, postTargetObservedPositional.TargetObjectId);
        Assert.False(postTargetObservedPositional.HasTrueNorth);
        Assert.Equal(postTargetObservedPositional, service.LatestMeleePositional);

        // 验证帧不可用时同时通知前置/后置消费者并清空身位快照。
        world.SetSourceLoss(true);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(1, preConsumer.UnavailableCalls);
        Assert.Equal(1, postConsumer.UnavailableCalls);
        Assert.Equal(MeleePositionalSnapshot.Empty, service.LatestMeleePositional);
        Assert.Equal(MeleePositionalSnapshot.Empty, positionalChannel.Latest);
    }

    [Fact]
    public void EncounterMechanicSink_MultiSlotPriorityTargets_SteadyStateAllocatesZeroBytes()
    {
        var sink = new EncounterMechanicSink();
        var specs = new PriorityTargetSpec[18];
        for (var i = 0; i < specs.Length; i++)
        {
            specs[i] = new PriorityTargetSpec
            {
                EntityId = 200UL + (ulong)i,
                DataId = AddDataId,
                Kind = PriorityTargetKind.FocusAdd,
                Priority = (i + 1) * 10,
                ReasonCode = "add",
            };
        }

        var parryHint = new CombatHintSpec
        {
            Kind = CombatHintKind.DirectionalParry,
            SourceEntityId = BossId,
            ActionOrStatusId = 680u,
            TriggerAtSec = 10f,
            DirectionRad = MathF.PI,
            ArcHalfAngleRad = MathF.PI * 0.25f,
            Severity = 3,
            HintCode = "directional_parry",
        };

        // 预热 JIT。
        for (var w = 0; w < 10; w++)
        {
            sink.BeginFrame(w * 0.1f);
            for (var i = 0; i < specs.Length; i++)
                sink.SubmitPriorityTarget(in specs[i]);
            sink.SubmitCombatHint(in parryHint);
            _ = sink.PriorityTargets.Length + sink.DirectionalParries.Length + (int)(sink.PriorityTargetsFingerprint & 1UL);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        ulong checksum = 0;
        for (var f = 0; f < 500; f++)
        {
            sink.BeginFrame(f * 0.016f);
            for (var i = 0; i < specs.Length; i++)
                sink.SubmitPriorityTarget(in specs[i]);
            sink.SubmitCombatHint(in parryHint);
            checksum ^= sink.PriorityTargetsFingerprint;
            checksum += (ulong)sink.PriorityTargetCount + (ulong)sink.DirectionalParries.Length;
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
        Assert.NotEqual(0UL, checksum);
    }

    [Fact]
    public void DirectionalParry_DoesNotForceSwitchWhenPlayerStandsBehindEnemy()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);

        // Boss 在 (0,0,10) 面向南 (PI)，正面定向格挡覆盖南向；玩家站位在 Boss 背后 (0,0,14)，不受格挡影响。
        sink.BeginFrame(1f);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.DirectionalParry,
            SourceEntityId = BossId,
            ActionOrStatusId = 680u,
            TriggerAtSec = 6f,
            DirectionRad = MathF.PI,
            ArcHalfAngleRad = MathF.PI * 0.25f,
            Severity = 3,
            HintCode = "directional_parry",
        });

        var frame = BuildFrame(
            nowMs: 1_000,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000, facingRad: MathF.PI),
                MakeHostile(AddEastId, AddDataId, new Vector3(0, 0, 22), hp: 200_000),
            ],
            playerPos: new Vector3(0, 0, 14));

        // Boss 距离玩家 4y（更近）且玩家位于其背面，不触发定向格挡切火，继续留在 Boss。
        Assert.False(selector.TrySelectTarget(in frame, out _));
        Assert.Empty(selectedIds);
    }

    [Fact]
    public void DataIdOnlyPriorityTarget_PicksNearestReachableInstanceWhenCloserInstanceIsBlockedOrOutOfRange()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);

        sink.BeginFrame(1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = 0UL,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 10,
            ReasonCode = "data_id_add",
        });

        var frame = BuildFrame(
            nowMs: 1_000,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 6), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 0), hp: 100_000),
                MakeHostile(AddWestId, AddDataId, new Vector3(38, 0, 0), hp: 100_000),
                MakeHostile(AddSouthId, AddDataId, new Vector3(0, 0, -14), hp: 100_000),
            ],
            blockedTargets: [new BlockedTarget(AddEastId, 3_000)]);

        Assert.True(selector.TrySelectTarget(in frame, out var chosen));
        Assert.Equal(AddSouthId, chosen);
    }

    [Fact]
    public void CombatRoutineService_IsolatesPreTargetConsumerUnavailableExceptions()
    {
        var world = new SimulatedCombatWorld();
        world.SetSourceLoss(true);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
        };
        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();

        var throwingPre = new ThrowingPreTargetConsumer();
        var healthyPost = new RecordingPostTargetConsumer(_ => { });
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actions, auras),
            frameConsumers: [healthyPost],
            preTargetFrameConsumers: [throwingPre]);

        var ui = new RotationUiService();
        var dispatcher = new BindingDispatcher(service, ui);
        var hotkeys = new CombatRoutineHotkeys(
            ui,
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(1, throwingPre.UnavailableCalls);
        Assert.Equal(1, healthyPost.UnavailableCalls);
    }

    [Fact]
    public void CombatRoutineService_WorldHintsSuppressActionsAndForbiddenDirectionsGateTargetSelectionWithoutDuplicatePolling()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1238, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            IsDead = false,
        });
        world.SetEncounter(new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100));
        world.SetEntities([
            new SimEntity(MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000), "Boss"),
            new SimEntity(MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 8), hp: 200_000), "AddEast"),
        ]);
        world.SetEnemyList([BossId, AddEastId]);
        world.SetCurrentTarget(BossId);

        var sink = new EncounterMechanicSink();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
            TargetSelector = new TargetSelectorSettings { Enabled = true, Priority = TargetSelectorPriority.Nearest },
        };

        var targetSwitches = new List<ulong>();
        var targetApi = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                ApplyTrackedWorldSwitch(world, targetSwitches, (ulong)args![0]!),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var selector = new TargetSelectorService(config, targetApi, dutyRules: [], priorityTargetSource: sink);
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: 25f, phaseBound: true);

        var hintsProvider = new CountingWorldHintsProvider();
        var preConsumer = new RecordingPreTargetConsumer(frame =>
        {
            sink.BeginFrame(frame.Header.SampledAtMs / 1000f);
            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = AddEastId,
                DataId = AddDataId,
                Kind = PriorityTargetKind.FocusAdd,
                Priority = 400,
                ReasonCode = "focus_add",
            });
        });

        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actions, auras),
            targetSelector: selector,
            worldHintsProvider: hintsProvider,
            preTargetFrameConsumers: [preConsumer]);

        var ui = new RotationUiService();
        var dispatcher = new BindingDispatcher(service, ui);
        var hotkeys = new CombatRoutineHotkeys(
            ui,
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        // 1. WorldHints.SuppressActions = true（如热病/停手期）：必须阻断切目标，且每帧仅轮询一次 Evaluate。
        hintsProvider.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            SuppressActions: true);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(1, hintsProvider.EvaluateCalls);
        Assert.Empty(targetSwitches);
        Assert.Equal(BossId, world.CurrentTargetObjectId);

        // 2. WorldHints.ForbiddenDirectionsActive = true（凝视禁区 + WaitCastEnd）：推迟切目标，且仍仅轮询一次 Evaluate。
        world.Advance(16);
        hintsProvider.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, ForbiddenDirectionsActive = true, IsPositionSafe = true },
            SuppressActions: false);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(2, hintsProvider.EvaluateCalls);
        Assert.Empty(targetSwitches);
        Assert.Equal(BossId, world.CurrentTargetObjectId);

        // 3. 凝视解除：当帧立即切火至 AddEastId，且总计仅 3 次 Evaluate（3 帧 3 次，零重复轮询）。
        world.Advance(16);
        hintsProvider.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, ForbiddenDirectionsActive = false, IsPositionSafe = true },
            SuppressActions: false);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(3, hintsProvider.EvaluateCalls);
        Assert.Equal([AddEastId], targetSwitches);
        Assert.Equal(AddEastId, world.CurrentTargetObjectId);
    }

    /// <summary>
    /// 固定当前现状（缺口 characterization，不是目标行为）：外部世界提示在选敌前只轮询一次，按旧目标 A 求值后，
    /// 选后目标 B 直接复用同一次输出。目标相关的禁弧提示（对 B 应为 true）在切换当帧保持 A 的 false，
    /// 直到下一帧选前目标已是 B 才被重新求值。目标（design.md §3.1 / combat-routine-combat-snapshot
    /// 「内置来源接管」）：不把旧来源的允许值套用到新目标；本测试只钉住当前单次轮询语义，不实现修复。
    /// </summary>
    [Fact]
    public void B03_TargetSensitiveWorldHintsSinglePollReusesPreSelectionAnswerForNewTarget_Characterization()
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(1238, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            IsDead = false,
        });
        world.SetEncounter(new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100));
        world.SetEntities([
            new SimEntity(MakeHostile(BossId, BossDataId, new Vector3(0, 0, 10), hp: 1_000_000), "Boss"),
            new SimEntity(MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 8), hp: 200_000), "AddEast"),
        ]);
        world.SetEnemyList([BossId, AddEastId]);
        world.SetCurrentTarget(BossId);

        var sink = new EncounterMechanicSink();
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
            TargetSelector = new TargetSelectorSettings { Enabled = true, Priority = TargetSelectorPriority.Nearest },
        };

        var targetSwitches = new List<ulong>();
        var targetApi = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                ApplyTrackedWorldSwitch(world, targetSwitches, (ulong)args![0]!),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var selector = new TargetSelectorService(config, targetApi, dutyRules: [], priorityTargetSource: sink);

        var hintsProvider = new TargetSensitiveWorldHintsProvider { ForbiddenTargetId = AddEastId };
        var preConsumer = new RecordingPreTargetConsumer(frame =>
        {
            sink.BeginFrame(frame.Header.SampledAtMs / 1000f);
            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = AddEastId,
                DataId = AddDataId,
                Kind = PriorityTargetKind.FocusAdd,
                Priority = 400,
                ReasonCode = "focus_add",
            });
        });

        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actions, auras),
            targetSelector: selector,
            worldHintsProvider: hintsProvider,
            preTargetFrameConsumers: [preConsumer]);

        var ui = new RotationUiService();
        var dispatcher = new BindingDispatcher(service, ui);
        var hotkeys = new CombatRoutineHotkeys(
            ui,
            dispatcher,
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        Assert.True(hintsProvider.WouldForbid(AddEastId));
        Assert.False(hintsProvider.WouldForbid(BossId));

        // 第 1 帧：选前目标 A(Boss)，提供方对 A 求值一次并放行；选敌切到 B(AddEast)。
        // 选后/调度器看到的仍是按 A 求值的 false，而不是对 B 重新求值应得的 true。
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(1, hintsProvider.EvaluateCalls);
        Assert.Equal([AddEastId], targetSwitches);
        Assert.Equal(AddEastId, world.CurrentTargetObjectId);
        Assert.Equal(AddEastId, service.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.False(service.Snapshot.LastFrame.WorldHints.ForbiddenDirectionsActive);

        // 第 2 帧：选前目标已是 B，单次轮询才得到 true；证明单次轮询语义成立，缺口只在目标替换当帧的旧来源复用。
        world.Advance(16);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
        Assert.Equal(2, hintsProvider.EvaluateCalls);
        Assert.Equal([AddEastId], targetSwitches);
        Assert.Equal(AddEastId, service.Snapshot.LastFrame.CurrentTarget.ObjectId);
        Assert.True(service.Snapshot.LastFrame.WorldHints.ForbiddenDirectionsActive);
    }

    [Fact]
    public void PreTargetConsumerSinkSuppressActions_BlocksTargetSwitchInSameFrame()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var targets = CreateRecordingTargetApi(selectedIds);
        var selector = CreateSelector(targets, sink);

        sink.BeginFrame(1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddEastId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 1_000,
            ReasonCode = "wipe_add",
        });
        sink.SubmitKinematicsOverride(new KinematicsSpec
        {
            Kind = KinematicsKind.Pyretic,
            StartSec = 1f,
            EndSec = 3f,
        });
        Assert.True(sink.SuppressActions);

        var frame = BuildFrame(
            nowMs: 1_000,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 8), hp: 200_000),
            ]);
        Assert.False(selector.TrySelectTarget(in frame, out _));
        Assert.Empty(selectedIds);

        // 下一帧停手期解除后立即转火。
        sink.BeginFrame(3.1f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = AddEastId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 1_000,
            ReasonCode = "wipe_add",
        });
        Assert.False(sink.SuppressActions);

        var frame2 = BuildFrame(
            nowMs: 3_100,
            currentTargetId: BossId,
            entities:
            [
                MakeHostile(BossId, BossDataId, new Vector3(0, 0, 8), hp: 1_000_000),
                MakeHostile(AddEastId, AddDataId, new Vector3(4, 0, 8), hp: 200_000),
            ]);
        Assert.True(selector.TrySelectTarget(in frame2, out var chosen));
        Assert.Equal(AddEastId, chosen);
    }

    private static bool ApplySimulatedSwitch(SimulatedCombatWorld world, List<string> order, ulong targetId)
    {
        order.Add("target-switch");
        world.SetCurrentTarget(targetId);
        return true;
    }

    private static bool ApplyTrackedWorldSwitch(SimulatedCombatWorld world, List<ulong> switched, ulong targetId)
    {
        switched.Add(targetId);
        world.SetCurrentTarget(targetId);
        return true;
    }

    private static void InstallMinimalDragoonRotation(CombatRoutineService service)
    {
        var sessionKey = PackageSessionKey.Create("drg-pos-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(new ActionCatalogKey("drg.true_thrust"), ContractActionKind.Gcd, 75u, ActionTargetCompatibility.Hostile, false),
        ]);
        ResolverCallback resolve = (_, _) => ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "noop", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("drg.pos.pkg"), new RotationId("drg.pos.rot")),
            "drg-pos-test",
            "test",
            [JobId.Dragoon],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:noop"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(
            new LoadedRotation("drg-pos-test", "drg-pos-test.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private static TargetSelectorService CreateSelector(
        IMemApiTarget targets,
        EncounterMechanicSink sink)
    {
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = false,
                ExcludeTrainingDummies = false,
                ExcludeIgnoreMarkedTargets = false,
                Priority = TargetSelectorPriority.Nearest,
            },
        };
        var selector = new TargetSelectorService(config, targets, dutyRules: [], priorityTargetSource: sink);
        selector.SetTimelineSchedule(new TimelineSchedule(60_000, [], [],
        [
            new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, null, []),
            new TimelineTarget("add", AddDataId, TimelineTargetRole.Focus, 0, null, []),
        ], []));
        return selector;
    }

    private static EntitySnapshot MakeHostile(
        ulong objectId,
        uint dataId,
        Vector3 position,
        uint hp,
        float facingRad = 0f) =>
        new(
            objectId,
            dataId,
            CombatEntityCategory.Hostile,
            position,
            0.5f,
            facingRad,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            hp,
            hp,
            0u,
            0u,
            null);

    private static CombatFrame BuildFrame(
        long nowMs,
        ulong currentTargetId,
        EntitySnapshot[] entities,
        StatusSnapshot[]? statuses = null,
        BlockedTarget[]? blockedTargets = null,
        Vector3? playerPos = null)
    {
        var harness = new HeadlessCombatHarness
        {
            NowMs = nowMs,
            Player = new PlayerSnapshot(
                PlayerId,
                JobId.Machinist,
                100,
                playerPos ?? Vector3.Zero,
                0f,
                100_000,
                100_000,
                10_000,
                10_000,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsDead: false,
                InCombat: true,
                CurrentTargetObjectId: currentTargetId == 0 ? null : currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId == 0 ? null : currentTargetId),
            Encounter = new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
        };

        for (var i = 0; i < entities.Length; i++)
            harness.Entities.Add(entities[i]);

        if (statuses is not null)
        {
            for (var i = 0; i < statuses.Length; i++)
                harness.Statuses.Add(statuses[i]);
        }

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        var enemyEntries = new EnemyListEntry[entities.Length];
        for (var i = 0; i < entities.Length; i++)
            enemyEntries[i] = new EnemyListEntry(entities[i].ObjectId, 100);

        return captured with
        {
            Header = captured.Header with { TerritoryId = 1238 },
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyEntries),
            BlockedTargets = blockedTargets ?? [],
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true },
        };
    }

    private static IMemApiTarget CreateRecordingTargetApi(List<ulong> selectedIds, Action? onClear = null) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                RecordTarget(selectedIds, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => InvokeClear(onClear),
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static bool RecordTarget(List<ulong> selectedIds, ulong objectId)
    {
        selectedIds.Add(objectId);
        return true;
    }

    private static bool InvokeClear(Action? onClear)
    {
        onClear?.Invoke();
        return true;
    }

    private sealed class RecordingPreTargetConsumer(Action<CombatFrame> onFrame) : IPreTargetFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public int UnavailableCalls { get; private set; }

        public void OnPreTargetFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) => onFrame(frame);

        public void OnFrameUnavailable() => UnavailableCalls++;
    }

    private sealed class RecordingPostTargetConsumer(Action<CombatFrame> onFrame) : ICombatFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public int UnavailableCalls { get; private set; }

        public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) => onFrame(frame);

        public void OnFrameUnavailable() => UnavailableCalls++;
    }

    private sealed class ThrowingPreTargetConsumer : IPreTargetFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public int UnavailableCalls { get; private set; }

        public void OnPreTargetFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) { }

        public void OnFrameUnavailable()
        {
            UnavailableCalls++;
            throw new InvalidOperationException("Simulated pre-target consumer unavailable fault.");
        }
    }

    private sealed class CountingWorldHintsProvider : IWorldHintsProvider
    {
        public int Priority => 10;
        public int EvaluateCalls { get; private set; }
        public WorldHintsFrameOutput NextOutput { get; set; }

        public bool IsActiveFor(in CombatFrame frame) => true;

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
        {
            EvaluateCalls++;
            return NextOutput;
        }

        public bool IsPositionSafe(in CombatFrame frame, Vector3 destination) => true;
        public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to) => true;
        public void Reset() { }
    }

    // 目标相关的外部世界提示替身：只对 ForbiddenTargetId 报 ForbiddenDirectionsActive，用于证明单次轮询把
    // 选前目标 A 的求值结果复用到选后目标 B（缺口 characterization）。
    private sealed class TargetSensitiveWorldHintsProvider : IWorldHintsProvider
    {
        public int Priority => 10;
        public int EvaluateCalls { get; private set; }
        public ulong ForbiddenTargetId { get; set; }

        public bool WouldForbid(ulong targetId) => targetId == ForbiddenTargetId;

        public bool IsActiveFor(in CombatFrame frame) => true;

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
        {
            EvaluateCalls++;
            return new WorldHintsFrameOutput(
                WorldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    ForbiddenDirectionsActive = WouldForbid(frame.CurrentTarget.ObjectId ?? 0UL),
                },
                SuppressActions: false);
        }

        public bool IsPositionSafe(in CombatFrame frame, Vector3 destination) => true;
        public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to) => true;
        public void Reset() { }
    }
}
