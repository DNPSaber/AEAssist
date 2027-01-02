using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.TargetSelector;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>
/// 目标选择器系统性回归测试：覆盖 Issue #218 0089 黑魔 P2 死斗配对与时间轴 focus 抢目标、
/// 机制多槽同优先级并列保活、以及无决斗状态时手动点选不被被动时间轴 focus 抢回。
/// </summary>
public sealed class TargetSelectorSystemicRegressionTests
{
    private const uint Ex75TerritoryId = 1362;
    private const ulong PlayerId = 268566687;
    private const ulong BossId = 1073743623;
    private const uint BossDataId = 19911;
    private const uint BossNameId = 14752;
    private const ulong Wave2AddId = 1073743615;
    private const ulong OtherAddId = 1073743616;
    private const uint AddDataId = 19913;
    private const uint AddNameId = 14756;

    [Fact]
    public void Ex75_0089_BlmP2_AutoTargetPicksDuelAddAndManualClickHoldsPastManualGrace()
    {
        var gate = new StatusDamageGate(CreateDuelStatusData());
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: [],
            statusDamageGate: gate);

        // 复现 0089 P2 基线时间轴：19911 仍在 focus 窗口 [175704..235507]，19913 Wave 1 窗口 [186564..208040] 已过期。
        selector.SetTimelineSchedule(new TimelineSchedule(
            lengthMs: 600_000,
            segments: [],
            dotBlacklist: [],
            targets:
            [
                new TimelineTarget("looming_shadow", BossDataId, TimelineTargetRole.Focus, 175_704, 235_507, [], bnpcNameId: BossNameId),
                new TimelineTarget("aggressive_shadow", AddDataId, TimelineTargetRole.Focus, 186_564, 208_040, [], bnpcNameId: AddNameId),
            ],
            burstWindows: []));

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100f, 0f, 100f), hitbox: 12.5f, maxHp: 9_863_154);
        var myAdd = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(123.1f, 0f, 109.56f), hitbox: 5f, maxHp: 318_227);
        var otherAdd = Hostile(OtherAddId, AddDataId, AddNameId, new Vector3(109.57f, 0f, 123.1f), hitbox: 5f, maxHp: 318_227);
        var playerPos = new Vector3(121.13f, 0f, 106.82f);
        StatusSnapshot[] duelStatuses =
        [
            new(PlayerId, 5364, null, 0, null),
            new(Wave2AddId, 5372, null, 0, null),
            new(OtherAddId, 5371, null, 0, null),
        ];

        // 1) 自动选敌：虽然 19911 有 +100 TimelineFocus，但 1073743615 (5372) 获得 +200 StatusMatched 且 1073743616 (5371) 被屏蔽。
        var initial = BuildFrame(
            sampledAtMs: 220_000,
            combatElapsedMs: 220_000,
            playerPos: playerPos,
            currentTargetId: BossId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.True(selector.TrySelectTarget(in initial, out var autoSelected));
        Assert.Equal(Wave2AddId, autoSelected);

        // 2) 客户端回写目标到 19913 后，超过 ManualSelectionHoldMs (+5000ms) 仍稳定留在 19913。
        var heldAfterAuto = BuildFrame(
            sampledAtMs: 225_500,
            combatElapsedMs: 225_500,
            playerPos: playerPos,
            currentTargetId: Wave2AddId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.False(selector.TrySelectTarget(in heldAfterAuto, out _));

        // 3) 玩家先点回 19911 再手动点选 19913，超过 ManualSelectionHoldMs (+5000ms) 仍不得弹回 19911。
        var clickBoss = BuildFrame(
            sampledAtMs: 226_000,
            combatElapsedMs: 226_000,
            playerPos: playerPos,
            currentTargetId: BossId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        _ = selector.TrySelectTarget(in clickBoss, out _);

        var clickAdd = BuildFrame(
            sampledAtMs: 226_300,
            combatElapsedMs: 226_300,
            playerPos: playerPos,
            currentTargetId: Wave2AddId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.False(selector.TrySelectTarget(in clickAdd, out _));

        var holdAddLong = BuildFrame(
            sampledAtMs: 231_500,
            combatElapsedMs: 231_500,
            playerPos: playerPos,
            currentTargetId: Wave2AddId,
            entities: [boss, myAdd, otherAdd],
            statuses: duelStatuses);
        Assert.False(selector.TrySelectTarget(in holdAddLong, out _));
        Assert.Single(selectedIds);
        Assert.Equal(Wave2AddId, selectedIds[0]);
    }

    [Fact]
    public void EqualPriorityMechanicTargets_PreserveCurrentTargetPastManualHold()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = BossId,
            DataId = BossDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 10,
            ReasonCode = "big_mob",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = Wave2AddId,
            DataId = AddDataId,
            Kind = PriorityTargetKind.FocusAdd,
            Priority = 10,
            ReasonCode = "small_add",
        });

        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: [],
            priorityTargetSource: sink);

        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(100f, 0f, 100f), hitbox: 12.5f, maxHp: 9_863_154);
        var add = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(110f, 0f, 100f), hitbox: 5f, maxHp: 318_227);
        var playerPos = new Vector3(108f, 0f, 100f);

        // 首帧目标在 bigMob（index 0），同优先级下允许保留当前目标。
        var startBoss = BuildFrame(10_000, 10_000, playerPos, BossId, [boss, add], []);
        Assert.False(selector.TrySelectTarget(in startBoss, out _));

        // 玩家手动点击 smallAdd（index 1），超过 ManualSelectionHoldMs (+5000ms) 后仍保留 smallAdd，不弹回 specs[0]。
        var clickSmallAdd = BuildFrame(10_300, 10_300, playerPos, Wave2AddId, [boss, add], []);
        Assert.False(selector.TrySelectTarget(in clickSmallAdd, out _));

        var afterHold = BuildFrame(16_000, 16_000, playerPos, Wave2AddId, [boss, add], []);
        Assert.False(selector.TrySelectTarget(in afterHold, out _));
        Assert.Empty(selectedIds);
    }

    [Fact]
    public void EqualPriorityMechanicTargets_PickNearestWhenCurrentNotInGroup_AndRespectHigherPriority()
    {
        var sink = new EncounterMechanicSink();
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: [],
            priorityTargetSource: sink);

        const ulong farAddId = 1073779618;
        const ulong nearAddId = 1073779616;
        const uint orbDataId = 18370;

        var playerPos = new Vector3(109f, 0f, 106f);
        var farAdd = Hostile(farAddId, orbDataId, AddNameId, new Vector3(91.161f, 0f, 108.839f), hitbox: 1f, maxHp: 1_562_890);
        var nearAdd = Hostile(nearAddId, orbDataId, AddNameId, new Vector3(108.839f, 0f, 108.839f), hitbox: 1f, maxHp: 1_562_890);

        // 1) 同优先级且无当前目标：farAdd 排在槽 0，但 nearAdd 更近，应选中 nearAdd。
        sink.BeginFrame(10f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = farAddId, DataId = orbDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_add",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = nearAddId, DataId = orbDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_add",
        });

        var noTarget = BuildFrame(10_000, 10_000, playerPos, currentTargetId: null, [farAdd, nearAdd], []);
        Assert.True(selector.TrySelectTarget(in noTarget, out var pickedNearest));
        Assert.Equal(nearAddId, pickedNearest);

        // 2) 同优先级且当前已选中 farAdd：保活当前目标，不强切回 nearAdd。
        var holdFar = BuildFrame(10_200, 10_200, playerPos, currentTargetId: farAddId, [farAdd, nearAdd], []);
        Assert.False(selector.TrySelectTarget(in holdFar, out _));

        // 3) 更高优先级（Priority=20）放在后面且距离更远（12y > 5y），仍必须压过低优先级近目标。
        var otherSidePos = new Vector3(96f, 0f, 108f);
        var midNearAdd = Hostile(farAddId, orbDataId, AddNameId, new Vector3(91.161f, 0f, 108.839f), hitbox: 1f, maxHp: 1_562_890);
        var assignedFarAdd = Hostile(nearAddId, orbDataId, AddNameId, new Vector3(108.839f, 0f, 108.839f), hitbox: 1f, maxHp: 1_562_890);

        sink.BeginFrame(11f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = farAddId, DataId = orbDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 10, ReasonCode = "focus_add",
        });
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = nearAddId, DataId = orbDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 20, ReasonCode = "focus_side_add",
        });

        var higherWins = BuildFrame(12_000, 12_000, otherSidePos, currentTargetId: farAddId, [midNearAdd, assignedFarAdd], []);
        Assert.True(selector.TrySelectTarget(in higherWins, out var pickedHigher));
        Assert.Equal(nearAddId, pickedHigher);
    }

    [Fact]
    public void ManualClick_IsNotOverriddenByPassiveTimelineFocus_WhileAutoAcquisitionStillUsesFocus()
    {
        var selectedIds = new List<ulong>();
        var selector = new TargetSelectorService(
            EnabledConfiguration(),
            CreateRecordingTargetApi(selectedIds),
            dutyRules: []);
        selector.SetTimelineSchedule(new TimelineSchedule(
            lengthMs: 600_000,
            segments: [],
            dotBlacklist: [],
            targets:
            [
                new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, 300_000, [], bnpcNameId: BossNameId),
            ],
            burstWindows: []));

        // Boss 更远（20y 中心距），Add 更近（3y 中心距），均无决斗状态。
        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(120f, 0f, 100f), hitbox: 5f, maxHp: 5_000_000);
        var closerAdd = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(103f, 0f, 100f), hitbox: 1f, maxHp: 300_000);
        var playerPos = new Vector3(100f, 0f, 100f);

        // 1) 无目标时自动选敌：被动 TimelineFocus 正常生效，优先选中更远的 Boss。
        var noTarget = BuildFrame(10_000, 10_000, playerPos, currentTargetId: null, [boss, closerAdd], []);
        Assert.True(selector.TrySelectTarget(in noTarget, out var initialAuto));
        Assert.Equal(BossId, initialAuto);

        // 客户端回写到 Boss。
        var bossConfirmed = BuildFrame(10_100, 10_100, playerPos, BossId, [boss, closerAdd], []);
        Assert.False(selector.TrySelectTarget(in bossConfirmed, out _));

        // 2) 玩家手动点击更近的有效小怪，超过 ManualSelectionHoldMs (+5000ms) 后仍不得被被动 focus 抢回 Boss。
        var manualClickAdd = BuildFrame(11_000, 11_000, playerPos, Wave2AddId, [boss, closerAdd], []);
        Assert.False(selector.TrySelectTarget(in manualClickAdd, out _));

        var afterManualHold = BuildFrame(16_500, 16_500, playerPos, Wave2AddId, [boss, closerAdd], []);
        Assert.False(selector.TrySelectTarget(in afterManualHold, out _));
        Assert.Single(selectedIds);
        Assert.Equal(BossId, selectedIds[0]);

        // 3) 若小怪死亡，清除手动保留语义并恢复自动选中 Boss。
        var deadAdd = closerAdd with { IsDead = true, CurrentHp = 0, IsTargetable = false };
        var addDied = BuildFrame(17_000, 17_000, playerPos, Wave2AddId, [boss, deadAdd], []);
        Assert.True(selector.TrySelectTarget(in addDied, out var fallbackBoss));
        Assert.Equal(BossId, fallbackBoss);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HighEnd_OnlyActiveFocusCanAuthorizePassiveAcquisition(bool explicitMode)
    {
        var config = EnabledConfiguration();
        config.TargetSelector.PrioritizeAttackMarkers = true;
        var selected = new List<ulong>();
        var selector = new TargetSelectorService(config, CreateRecordingTargetApi(selected), []);
        var frame = HighEndFrame(null) with
        {
            Encounter = HighEndFrame(null).Encounter with
            {
                IsHighEndDuty = !explicitMode,
                DutyMode = explicitMode ? CombatDutyMode.HighEnd : CombatDutyMode.Auto,
            },
        };
        Assert.False(selector.TrySelectTarget(frame, out _));
        selector.SetTimelineSchedule(new TimelineSchedule(100_000, [], [],
        [
            new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 20_000, 30_000, [], bnpcNameId: BossNameId),
            new TimelineTarget("splash", AddDataId, TimelineTargetRole.Aoe, 0, 100_000, []),
        ], []));
        Assert.False(selector.TrySelectTarget(frame, out _));
        Assert.True(selector.TrySelectTarget(HighEndFrame(null, 25_000), out var picked));
        Assert.Equal(BossId, picked);
        Assert.False(selector.TrySelectTarget(HighEndFrame(BossId, 40_000), out _));
        Assert.False(selector.TrySelectTarget(HighEndFrame(null, 40_500), out _));
        Assert.Equal([BossId], selected);
    }

    [Theory]
    [InlineData(TimelineTargetPriority.Default)]
    [InlineData(TimelineTargetPriority.LowestCurrentHp)]
    public void HighEnd_EqualFocusTargetsKeepCurrentDespiteMarksAndDistance_ExplicitCasualRestoresRanking(
        TimelineTargetPriority priority)
    {
        var config = EnabledConfiguration();
        config.TargetSelector.PrioritizeAttackMarkers = true;
        var selected = new List<ulong>();
        var selector = new TargetSelectorService(config, CreateRecordingTargetApi(selected), []);
        selector.SetTimelineSchedule(new TimelineSchedule(100_000, [], [],
        [
            new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, null, []),
            new TimelineTarget("add", AddDataId, TimelineTargetRole.Focus, 0, null, []),
        ], []));
        selector.SetTimelinePriorityOverride(priority, phaseBound: true);
        var frame = HighEndFrame(BossId);
        Assert.False(selector.TrySelectTarget(frame, out _));
        Assert.Empty(selected);
        var casual = frame with { Encounter = frame.Encounter with { DutyMode = CombatDutyMode.Casual } };
        Assert.True(selector.TrySelectTarget(casual, out var picked));
        Assert.Equal(Wave2AddId, picked);
    }

    [Fact]
    public void HighEnd_ManualClickRemainsAuthoritativeUntilNewFocusOrMechanic()
    {
        var selected = new List<ulong>();
        var sink = new EncounterMechanicSink();
        var selector = new TargetSelectorService(EnabledConfiguration(), CreateRecordingTargetApi(selected), [], priorityTargetSource: sink);
        selector.SetTimelineSchedule(new TimelineSchedule(100_000, [], [],
        [
            new TimelineTarget("boss", BossDataId, TimelineTargetRole.Focus, 0, null, []),
        ], []));
        Assert.True(selector.TrySelectTarget(HighEndFrame(null), out _));
        Assert.False(selector.TrySelectTarget(HighEndFrame(BossId, 10_100), out _));
        Assert.False(selector.TrySelectTarget(HighEndFrame(Wave2AddId, 11_000), out _));
        Assert.False(selector.TrySelectTarget(HighEndFrame(Wave2AddId, 18_000), out _));
        sink.BeginFrame(18f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = BossId, DataId = BossDataId, Kind = PriorityTargetKind.FocusAdd, Priority = 1000,
        });
        Assert.True(selector.TrySelectTarget(HighEndFrame(Wave2AddId, 18_001), out var forced));
        Assert.Equal(BossId, forced);
        Assert.Equal([BossId, BossId], selected);
    }

    [Fact]
    public void HighEnd_DeferredRequestRechecksEligibilityAndClearsOnExpiryPhaseDeathOrTerritoryChange()
    {
        var selector = new TargetSelectorService(EnabledConfiguration(), CreateRecordingTargetApi([]), []);
        var frame = HighEndFrame(BossId);
        var casting = frame with { Player = frame.Player with { IsCasting = true } };
        selector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd);
        selector.SetTimelineRequestedTarget(Wave2AddId, 12_000);
        Assert.False(selector.TrySelectTarget(casting, out _));
        Assert.Equal(Wave2AddId, selector.PendingForcedTargetId);
        var blocked = casting with { BlockedTargets = new BlockedTarget[] { new(Wave2AddId, 11_000) } };
        Assert.False(selector.TrySelectTarget(blocked, out _));
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        Assert.False(selector.TrySelectTarget(HighEndFrame(BossId, 12_000), out _));
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        selector.SetTimelineRequestedTarget(Wave2AddId, 20_000);
        Assert.False(selector.TrySelectTarget(casting, out _));
        Assert.Equal(Wave2AddId, selector.PendingForcedTargetId);
        selector.ClearTimelinePhaseBoundOverrides();
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        selector.SetTimelineRequestedTarget(Wave2AddId, 20_000);
        Assert.True(selector.TrySelectTarget(frame, out var picked));
        Assert.Equal(Wave2AddId, picked);
        Assert.False(selector.TrySelectTarget(HighEndFrame(Wave2AddId, 13_000), out _));
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        var nextTerritory = frame with { Header = new CombatFrameHeader(13_500, 1238, 2) };
        Assert.False(selector.TrySelectTarget(nextTerritory, out _));
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        selector.SetTimelineRequestedTarget(Wave2AddId, 20_000);
        Assert.False(selector.TrySelectTarget(nextTerritory with { Player = frame.Player with { IsDead = true } }, out _));
        Assert.False(selector.TrySelectTarget(nextTerritory, out _));
        Assert.Equal(0UL, selector.PendingForcedTargetId);
    }

    [Fact]
    public void LockedTargetCastKeepsTheCurrentPriorityHintUntilTheMechanicEnds()
    {
        var config = EnabledConfiguration();
        config.TargetSelector.KeepCurrentTarget = true;
        var sink = new EncounterMechanicSink();
        var selected = new List<ulong>();
        var selector = new TargetSelectorService(config, CreateRecordingTargetApi(selected), [], priorityTargetSource: sink);
        sink.BeginFrame(10f);
        sink.SubmitPriorityTarget(new PriorityTargetSpec
        {
            EntityId = Wave2AddId, DataId = AddDataId, Kind = PriorityTargetKind.FocusAdd,
            Priority = 1000, ReasonCode = "focus_add"
        });
        var frame = HighEndFrame(BossId);
        frame = frame with { Player = frame.Player with { IsCasting = true } };
        Assert.False(selector.TrySelectTarget(in frame, out _));
        Assert.Equal(Wave2AddId, selector.PendingForcedTargetId);
        sink.BeginFrame(10.1f);
        Assert.False(selector.TrySelectTarget(in frame, out _));
        Assert.Equal(0UL, selector.PendingForcedTargetId);
        Assert.Empty(selected);
    }

    private sealed class CountingAoe : AEAssist4.Framework.Modules.IAoeTargetingProvider
    {
        public int Calls { get; private set; }

        public AoeTargetingDecision SelectAoeTarget(in CombatFrame frame, AoeTargetingContext targets, long epoch)
        {
            Calls++;
            return default;
        }
    }

    [Fact]
    public void StableScriptRulesReuseAoeEvaluationUntilEligibilityChanges()
    {
        var source = new StageSource();
        var selected = new List<ulong>();
        var selector = new TargetSelectorService(EnabledConfiguration(), CreateRecordingTargetApi(selected), [], priorityTargetSource: source);
        source.Active = new DutyEcsBlueprint
        {
            TerritoryId = Ex75TerritoryId,
            ContentId = 1116,
            TargetRuleSpecs =
            [
                new DutyTargetRuleSpec
                {
                    DataIdRules = [new DataIdTargetRule { DataId = AddDataId, Priority = 0, RequirePlayerStatusId = 42 }],
                },
            ],
        };
        var aoe = new CountingAoe();
        CombatFrame Active(long now)
        {
            var frame = HighEndFrame(BossId, now);
            return frame with { Statuses = new StatusSnapshot[] { new(PlayerId, 42, null, 8_000, null) } };
        }

        selector.TrySelectTarget(Active(10_000), aoe, 1L, out _, out _);
        Assert.Equal(1, aoe.Calls);
        selector.TrySelectTarget(Active(10_016), aoe, 1L, out _, out _);
        Assert.Equal(1, aoe.Calls);
        selector.TrySelectTarget(HighEndFrame(BossId, 10_032), aoe, 1L, out _, out _);
        selector.TrySelectTarget(Active(10_048), aoe, 1L, out _, out _);
        Assert.Equal(2, aoe.Calls);
    }

    [Fact]
    public void LegacyHighEnd_MatchesOnlyActiveScriptAndRetiresRulesOnPhaseChange()
    {
        var source = new StageSource();
        var selected = new List<ulong>();
        var selector = new TargetSelectorService(EnabledConfiguration(), CreateRecordingTargetApi(selected), [], priorityTargetSource: source);
        var frame = HighEndFrame(BossId);
        frame = frame with { Encounter = frame.Encounter with { IsHighEndDuty = false } };
        Assert.False(selector.TrySelectTarget(frame, out _));
        source.Active = new DutyEcsBlueprint
        {
            TerritoryId = Ex75TerritoryId,
            ContentId = 1116,
            TargetRuleSpecs =
            [
                new DutyTargetRuleSpec
                {
                    DataIdRules = [new DataIdTargetRule { DataId = AddDataId, Priority = 40, RequirePlayerStatusId = 42 }],
                },
            ],
        };
        Assert.False(selector.TrySelectTarget(frame, out _));
        Assert.True(selector.IsDamageExcluded(frame, frame.Entities.Span[1]));
        var active = frame with { Statuses = new StatusSnapshot[] { new(PlayerId, 42, null, 8_000, null) } };
        Assert.True(selector.TrySelectTarget(active, out var add));
        Assert.Equal(Wave2AddId, add);
        source.Active = new DutyEcsBlueprint { TerritoryId = 1238, Oids = [new(BossDataId, 1, PriorityHint: 5)] };
        var newPhase = HighEndFrame(Wave2AddId, 10_005);
        Assert.False(selector.TrySelectTarget(newPhase, out _));
        Assert.False(selector.IsDamageExcluded(newPhase, newPhase.Entities.Span[1]));
        source.Active = new DutyEcsBlueprint { TerritoryId = Ex75TerritoryId, Oids = [new(BossDataId, 1, PriorityHint: 5)] };
        Assert.True(selector.TrySelectTarget(newPhase, out var boss));
        Assert.Equal(BossId, boss);
        Assert.Equal([Wave2AddId, BossId], selected);
    }

    [Fact]
    public void ScriptBossCanReacquireWhenEmpty_ButCannotReplaceManualTargetOrOverrideAnAxisGap()
    {
        var source = new StageSource
        {
            Active = new DutyEcsBlueprint { Oids = [new(BossDataId, 1, IsBoss: true)] },
        };
        var selected = new List<ulong>();
        var selector = new TargetSelectorService(EnabledConfiguration(), CreateRecordingTargetApi(selected), [], priorityTargetSource: source);
        Assert.True(selector.TrySelectTarget(HighEndFrame(null), out var boss));
        Assert.Equal(BossId, boss);
        Assert.False(selector.TrySelectTarget(HighEndFrame(Wave2AddId, 12_000), out _));
        Assert.False(selector.TrySelectTarget(HighEndFrame(Wave2AddId, 15_000), out _));
        selector.SetTimelineSchedule(new TimelineSchedule(100_000, [], [],
            [new TimelineTarget("later", BossDataId, TimelineTargetRole.Focus, 25_000, null, [])], []));
        Assert.False(selector.TrySelectTarget(HighEndFrame(null, 18_000), out _));
        Assert.Equal([BossId], selected);
    }

    private sealed class StageSource : IMechanicPriorityTargetSource
    {
        public DutyEcsBlueprint? Active { get; set; }
        public bool IsHighEndDuty(uint territoryId, uint? contentId) => territoryId == Ex75TerritoryId;
        public DutyEcsBlueprint? GetTargetBlueprint(uint territoryId) => Active;
        public int PriorityTargetCount => 0;
        public ReadOnlySpan<PriorityTargetSpec> PriorityTargets => [];
        public PriorityTargetSpec GetPriorityTarget(int index) => throw new ArgumentOutOfRangeException(nameof(index));
        public ulong PriorityTargetsFingerprint => 0;
        public ulong PriorityTargetsGeneration => 0;
    }

    private static CombatFrame HighEndFrame(ulong? current, long now = 10_000)
    {
        var boss = Hostile(BossId, BossDataId, BossNameId, new Vector3(120, 0, 100), 5, 5_000_000);
        var marked = Hostile(Wave2AddId, AddDataId, AddNameId, new Vector3(103, 0, 100), 1, 300_000)
            with { AttackMarkerNumber = 1 };
        var frame = BuildFrame(now, now, new Vector3(100, 0, 100), current, [boss, marked], []);
        return frame with { Encounter = frame.Encounter with { IsHighEndDuty = true } };
    }

    private static Configuration EnabledConfiguration() =>
        new()
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                KeepCurrentTarget = false,
                Priority = TargetSelectorPriority.Nearest,
            }
        };

    private static IMemApiData CreateDuelStatusData()
    {
        var texts = new List<StatusTextInfo>();
        for (uint i = 0; i < 8; i++)
        {
            texts.Add(new StatusTextInfo(5357 + i, "强制死斗", "被强制参与死斗，只能对死斗目标造成伤害", 214399));
            texts.Add(new StatusTextInfo(5365 + i, "死斗", "强制目标与自己死斗，未被赋予强制死斗状态的对象无法对自身造成伤害", 214400));
        }
        var array = texts.ToArray();
        return DispatchProxyStub.Create<IMemApiData>((method, _) => method.Name switch
        {
            nameof(IMemApiData.GetStatusTexts) => array,
            nameof(IMemApiData.GetBnpcName) => null,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
    }

    private static IMemApiTarget CreateRecordingTargetApi(List<ulong> selectedIds) =>
        DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                Record(selectedIds, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static bool Record(List<ulong> selectedIds, ulong objectId)
    {
        selectedIds.Add(objectId);
        return true;
    }

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        long combatElapsedMs,
        Vector3 playerPos,
        ulong? currentTargetId,
        EntitySnapshot[] entities,
        StatusSnapshot[] statuses)
    {
        var enemyList = new EnemyListEntry[entities.Length];
        for (var i = 0; i < entities.Length; i++)
            enemyList[i] = new EnemyListEntry(entities[i].ObjectId, 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, Ex75TerritoryId, 1),
            Player = new PlayerSnapshot(
                PlayerId, JobId.BlackMage, 100, playerPos, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, combatElapsedMs, null, Ex75TerritoryId, 1116, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyList),
            Entities = entities,
            Statuses = statuses,
        };
    }

    private static EntitySnapshot Hostile(ulong objectId, uint dataId, uint nameId, Vector3 pos, float hitbox, uint maxHp) =>
        new(
            objectId, dataId, CombatEntityCategory.Hostile, pos, hitbox, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            maxHp, maxHp, 0, 0, null)
        {
            BattleNpcNameId = nameId,
        };
}
