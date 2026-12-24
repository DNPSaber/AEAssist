using System.Numerics;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>DutyFlow 步骤可读自动命名器与录制导入/录制器集成行为测试。</summary>
public sealed class DutyFlowNodeLabelerTests
{
    private sealed class ManualClock : IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1000;
    }

    [Fact]
    public void GenerateLabelsSegmentsByBossPhasesAndSemanticTagsForZhAndEn()
    {
        var nodes = new List<DutyFlowNode>
        {
            new() { Id = "wp_1", Kind = DutyFlowNodeKind.PullAnchor, ClearRadiusYalms = 0f },
            new() { Id = "pull_2", Kind = DutyFlowNodeKind.PullAnchor, ClearRadiusYalms = 18f },
            new() { Id = "portal_3", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Portal },
            new() { Id = "boss_1", Kind = DutyFlowNodeKind.BossArena },
            new() { Id = "door_4", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Door },
            new() { Id = "lift_5", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Lift },
            new() { Id = "lever_6", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Lever },
            new() { Id = "chest_7", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Chest },
            new() { Id = "npc_8", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Npc },
            new() { Id = "sc_int_9", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Shortcut },
            new() { Id = "gen_10", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Generic },
            new() { Id = "boss_2_d011chopper", Kind = DutyFlowNodeKind.BossArena, Label = "Chopper" },
            new() { Id = "trans_11", Kind = DutyFlowNodeKind.Transition, UseReturnSpell = false },
            new() { Id = "ret_12", Kind = DutyFlowNodeKind.Transition, UseReturnSpell = true },
            new() { Id = "sc_13", Kind = DutyFlowNodeKind.Shortcut },
            new() { Id = "w_gather", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.PartyGathered },
            new() { Id = "w_ooc", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.OutOfCombat },
            new() { Id = "w_area", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.AreaChanged },
            new() { Id = "w_mp", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.HealerMp },
            new() { Id = "w_none", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.None }
        };

        var zh = DutyFlowNodeLabeler.GenerateLabels(nodes, DutyFlowLabelLanguage.Zh);
        Assert.Equal(
            [
                "Boss1前·路径点1",
                "Boss1前·路径点2 (清怪)",
                "Boss1前·路径点3 (传送)",
                "Boss1",
                "Boss2前·路径点1 (开门)",
                "Boss2前·路径点2 (升降梯)",
                "Boss2前·路径点3 (机关)",
                "Boss2前·路径点4 (宝箱)",
                "Boss2前·路径点5 (对话)",
                "Boss2前·路径点6 (捷径)",
                "Boss2前·路径点7 (交互)",
                "Chopper",
                "Boss2后·路径点1 (传送)",
                "Boss2后·路径点2 (返回)",
                "Boss2后·路径点3 (捷径传送)",
                "Boss2后·路径点4 (集合)",
                "Boss2后·路径点5 (脱战)",
                "Boss2后·路径点6 (过图)",
                "Boss2后·路径点7 (等蓝)",
                "Boss2后·路径点8 (等待)"
            ],
            zh);

        var en = DutyFlowNodeLabeler.GenerateLabels(nodes, DutyFlowLabelLanguage.En);
        Assert.Equal(
            [
                "Pre-Boss 1 · Waypoint 1",
                "Pre-Boss 1 · Waypoint 2 (Clear)",
                "Pre-Boss 1 · Waypoint 3 (Portal)",
                "Boss 1",
                "Pre-Boss 2 · Waypoint 1 (Door)",
                "Pre-Boss 2 · Waypoint 2 (Lift)",
                "Pre-Boss 2 · Waypoint 3 (Lever)",
                "Pre-Boss 2 · Waypoint 4 (Chest)",
                "Pre-Boss 2 · Waypoint 5 (NPC)",
                "Pre-Boss 2 · Waypoint 6 (Shortcut)",
                "Pre-Boss 2 · Waypoint 7 (Interact)",
                "Chopper",
                "Post-Boss 2 · Waypoint 1 (Teleport)",
                "Post-Boss 2 · Waypoint 2 (Return)",
                "Post-Boss 2 · Waypoint 3 (Shortcut)",
                "Post-Boss 2 · Waypoint 4 (Gather)",
                "Post-Boss 2 · Waypoint 5 (Out of Combat)",
                "Post-Boss 2 · Waypoint 6 (Area Change)",
                "Post-Boss 2 · Waypoint 7 (Healer MP)",
                "Post-Boss 2 · Waypoint 8 (Wait)"
            ],
            en);
    }

    [Fact]
    public void GenerateLabelsWithoutBossArenaOmitsBossPrefix()
    {
        var nodes = new List<DutyFlowNode>
        {
            new() { Id = "wp_1", Kind = DutyFlowNodeKind.PullAnchor, ClearRadiusYalms = 0f },
            new() { Id = "pull_2", Kind = DutyFlowNodeKind.PullAnchor, ClearRadiusYalms = 18f },
            new() { Id = "wait_3", Kind = DutyFlowNodeKind.Wait, WaitCondition = DutyFlowWaitCondition.PartyGathered }
        };

        Assert.Equal(
            ["路径点1", "路径点2 (清怪)", "路径点3 (集合)"],
            DutyFlowNodeLabeler.GenerateLabels(nodes, DutyFlowLabelLanguage.Zh));
        Assert.Equal(
            ["Waypoint 1", "Waypoint 2 (Clear)", "Waypoint 3 (Gather)"],
            DutyFlowNodeLabeler.GenerateLabels(nodes, DutyFlowLabelLanguage.En));
    }

    [Theory]
    [InlineData(null, "pull_1", true)]
    [InlineData("", "pull_1", true)]
    [InlineData("   ", "pull_1", true)]
    [InlineData("pull_1", "pull_1", true)]
    [InlineData("route-1", "other", true)]
    [InlineData("record-event-3", "other", true)]
    [InlineData("record-route-1", "other", true)]
    [InlineData("record-jump-2", "other", true)]
    [InlineData("node_1", "other", true)]
    [InlineData("interact_2", "other", true)]
    [InlineData("boss_1", "other", true)]
    [InlineData("boss-1", "other", true)]
    [InlineData("Boss1", "boss_1", true)]
    [InlineData("Boss 1", "boss_1", true)]
    [InlineData("warp_1", "other", true)]
    [InlineData("wp_11", "other", true)]
    [InlineData("f1_east_hall", "other", true)]
    [InlineData("b1_landing", "other", true)]
    [InlineData("lgb_wp_29", "other", true)]
    [InlineData("boss_1_d061manor_claviger", "other", true)]
    [InlineData("start", "pull_01", true)]
    [InlineData("landing", "pull_02", true)]
    [InlineData("teleport", "shortcut_01", true)]
    [InlineData("area-warp", "transition_01", true)]
    [InlineData("small_key_1", "small_key_1", true)]
    [InlineData("cutscene_transition", "warp_1", false)]
    [InlineData("Door", "record-event-1", false)]
    [InlineData("Pause", "record-event-2", false)]
    [InlineData("Red Coral", "coral_red_7", false)]
    [InlineData("Chopper", "boss_1_d011chopper", false)]
    [InlineData("Tiny Key 1", "small_key_1", false)]
    [InlineData("Boss1前·路径点1 (清怪)", "pull_1", false)]
    [InlineData("Pre-Boss 1 · Waypoint 1 (Clear)", "pull_1", false)]
    public void IsMechanicalLabelDistinguishesMechanicalAndCustomLabels(string? label, string? nodeId, bool expected)
    {
        Assert.Equal(expected, DutyFlowNodeLabeler.IsMechanicalLabel(label, nodeId));
    }

    [Fact]
    public void ApplyAutoLabelsPreservesCustomLabelsSentinelAndStableIds()
    {
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040,
            DutyKey = "test",
            Nodes =
            [
                new() { Id = "pull_1", Kind = DutyFlowNodeKind.PullAnchor, ClearRadiusYalms = 18f, Label = "pull_1" },
                new() { Id = "coral_red_7", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Generic, Label = "Red Coral" },
                new() { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Label = "cutscene_transition" },
                new() { Id = "boss_1", Kind = DutyFlowNodeKind.BossArena, Label = "boss-1" },
                new() { Id = "boss_2", Kind = DutyFlowNodeKind.BossArena, Label = "Lady Amandine" },
                new() { Id = "chest_1", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Chest, Label = null }
            ]
        };

        var updatedFirst = DutyFlowNodeLabeler.ApplyAutoLabels(doc, overwriteExisting: false, DutyFlowLabelLanguage.Zh);
        Assert.Equal(3, updatedFirst);
        Assert.Equal("pull_1", doc.Nodes[0].Id);
        Assert.Equal("Boss1前·路径点1 (清怪)", doc.Nodes[0].Label);
        Assert.Equal("Red Coral", doc.Nodes[1].Label);
        Assert.Equal("cutscene_transition", doc.Nodes[2].Label);
        Assert.Equal("Boss1", doc.Nodes[3].Label);
        Assert.Equal("Lady Amandine", doc.Nodes[4].Label);
        Assert.Equal("Boss2后·路径点1 (宝箱)", doc.Nodes[5].Label);

        // 幂等性：重复调用不应再变更任何节点。
        Assert.Equal(0, DutyFlowNodeLabeler.ApplyAutoLabels(doc, overwriteExisting: false, DutyFlowLabelLanguage.Zh));

        // 覆写模式可刷新英文名称与普通手工标签，同时仍保留校验哨兵与自定义首领名。
        var updatedOverwrite = DutyFlowNodeLabeler.ApplyAutoLabels(doc, overwriteExisting: true, DutyFlowLabelLanguage.En);
        Assert.Equal(4, updatedOverwrite);
        Assert.Equal("Pre-Boss 1 · Waypoint 1 (Clear)", doc.Nodes[0].Label);
        Assert.Equal("Pre-Boss 1 · Waypoint 2 (Interact)", doc.Nodes[1].Label);
        Assert.Equal("cutscene_transition", doc.Nodes[2].Label);
        Assert.Equal("Boss 1", doc.Nodes[3].Label);
        Assert.Equal("Lady Amandine", doc.Nodes[4].Label);
        Assert.Equal("Post-Boss 2 · Waypoint 1 (Chest)", doc.Nodes[5].Label);
    }

    [Fact]
    public void ResolveDisplayLabelsReturnsReadableTextWithoutMutatingNodes()
    {
        var nodes = new List<DutyFlowNode>
        {
            new() { Id = "pull_1", Kind = DutyFlowNodeKind.PullAnchor, ClearRadiusYalms = 18f, Label = null },
            new() { Id = "door_1", Kind = DutyFlowNodeKind.Interactable, InteractableKind = DutyInteractableKind.Door, Label = "Main Gate" },
            new() { Id = "warp_1", Kind = DutyFlowNodeKind.Transition, Label = "cutscene_transition" },
            new() { Id = "boss_1", Kind = DutyFlowNodeKind.BossArena, Label = "boss_1" }
        };

        var display = DutyFlowNodeLabeler.ResolveDisplayLabels(nodes, DutyFlowLabelLanguage.Zh);
        Assert.Equal(
            [
                "Boss1前·路径点1 (清怪)",
                "Main Gate",
                "Boss1前·路径点3 (传送)",
                "Boss1"
            ],
            display);

        // 原节点标签保持不变。
        Assert.Null(nodes[0].Label);
        Assert.Equal("cutscene_transition", nodes[2].Label);
        Assert.Equal("boss_1", nodes[3].Label);
    }

    [Fact]
    public void RecordingImporterAssignsReadableLabelsAndPreservesCustomEventLabels()
    {
        var recording = new DutyFlowRecordingDocument
        {
            TerritoryId = 1040,
            ContentFinderConditionId = 6,
            DutyKey = "d06haukke",
            DisplayName = "Haukke Manor",
            Samples =
            [
                new() { ElapsedMs = 0, TerritoryId = 1040, Position = new(0f, 1f, 0f) },
                new() { ElapsedMs = 200, TerritoryId = 1040, Position = new(10f, 1f, 0f) },
                new() { ElapsedMs = 400, TerritoryId = 1040, Position = new(20f, 1f, 0f) },
                new() { ElapsedMs = 600, TerritoryId = 1040, Position = new(30f, 1f, 0f) },
                new() { ElapsedMs = 800, TerritoryId = 1040, Position = new(40f, 1f, 0f) },
                new() { ElapsedMs = 1000, TerritoryId = 1040, Position = new(50f, 1f, 0f) }
            ],
            Events =
            [
                new()
                {
                    ElapsedMs = 250,
                    Kind = DutyFlowRecordingEventKind.InteractObject,
                    InteractableKind = DutyInteractableKind.Door,
                    DataId = 2001u,
                    Label = "Front Door",
                    Position = new(12f, 1f, 0f)
                },
                new()
                {
                    ElapsedMs = 450,
                    Kind = DutyFlowRecordingEventKind.InteractObject,
                    InteractableKind = DutyInteractableKind.Portal,
                    DataId = 2002u,
                    Label = "interact_2",
                    Position = new(22f, 1f, 0f)
                },
                new()
                {
                    ElapsedMs = 650,
                    Kind = DutyFlowRecordingEventKind.ManualMark,
                    NodeKind = DutyFlowNodeKind.BossArena,
                    DataId = 3001u,
                    Position = new(32f, 1f, 0f)
                }
            ]
        };

        var zhResult = new DutyFlowRecordingImporter().Import(recording);
        Assert.True(zhResult.Report.Validation.IsValid);
        Assert.Equal(
            [
                "Boss1前·路径点1 (清怪)",
                "Front Door",
                "Boss1前·路径点3 (清怪)",
                "Boss1前·路径点4 (传送)",
                "Boss1前·路径点5 (清怪)",
                "Boss1",
                "Boss1后·路径点1 (清怪)"
            ],
            zhResult.Document.Nodes.Select(n => n.Label ?? string.Empty).ToArray());

        // 稳定机读 Id 不受命名影响。
        Assert.StartsWith("record-route-", zhResult.Document.Nodes[0].Id, StringComparison.Ordinal);
        Assert.StartsWith("record-event-", zhResult.Document.Nodes[1].Id, StringComparison.Ordinal);

        var enResult = new DutyFlowRecordingImporter().Import(recording, new() { LabelLanguage = DutyFlowLabelLanguage.En });
        Assert.Equal("Pre-Boss 1 · Waypoint 1 (Clear)", enResult.Document.Nodes[0].Label);
        Assert.Equal("Front Door", enResult.Document.Nodes[1].Label);
        Assert.Equal("Pre-Boss 1 · Waypoint 4 (Portal)", enResult.Document.Nodes[3].Label);
        Assert.Equal("Boss 1", enResult.Document.Nodes[5].Label);
        Assert.Equal("Post-Boss 1 · Waypoint 1 (Clear)", enResult.Document.Nodes[6].Label);
    }

    [Fact]
    public void RecorderBuildDocumentGeneratesReadableLabelsWithoutMutatingLiveNodes()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(1040u, 6u, "d06haukke", "Haukke Manor", 28, new Vector3(0f, 1f, 0f));

        clock.ElapsedMs += 500;
        recorder.MarkManualNode(DutyFlowNodeKind.Interactable, new Vector3(10f, 1f, 0f), dataId: 100u, label: "Secret Key");

        var boss = new DutyFlowActor
        {
            GameObjectId = 99UL,
            DataId = 5001u,
            Kind = DutyFlowActorKind.Enemy,
            IsBoss = true,
            InCombat = true,
            Position = new Vector3(20f, 1f, 0f)
        };
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(
            new DutyFlowWorldState(1040u, true, true, false, true, false, false, 1UL, 28, DutyFlowRoleCategory.Melee, new Vector3(20f, 1f, 0f), null),
            [boss],
            isYesNoOpen: false);
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(
            new DutyFlowWorldState(1040u, true, true, false, false, false, false, 1UL, 28, DutyFlowRoleCategory.Melee, new Vector3(20f, 1f, 0f), null),
            [boss with { IsDead = true, InCombat = false }],
            isYesNoOpen: false);

        var doc = recorder.BuildDocument(DutyEntryMode.DutySupport);
        Assert.Equal("Boss1前·路径点1 (清怪)", doc.Nodes[0].Label);
        Assert.Equal("Secret Key", doc.Nodes[1].Label);
        Assert.Equal("Boss1", doc.Nodes[^1].Label);

        // 实时录制节点保持原始标记，避免录制中途固化阶段前缀。
        Assert.Equal("start", recorder.Nodes[0].Label);
        Assert.Equal("boss-1", recorder.Nodes[^1].Label);
    }
}
