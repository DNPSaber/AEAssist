using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Paladin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证 <see cref="PendingEffectQuery"/>、<see cref="ChannelGuard"/> 起手防抖与 <see cref="TankMitigationPlanner"/> 无敌落地锁。</summary>
public sealed class PendingEffectQueryTests
{
    private const ulong PlayerId = 1;
    private const ulong TargetId = 10;
    private const ulong AllyA = 20;
    private const ulong AllyB = 21;

    [Fact]
    public void IsTransitionPendingRespectsGraceWindowActiveStateAndFollowUpSequence()
    {
        var enshroud = new ActionCatalogKey("enshroud");
        var bloodStalk = new ActionCatalogKey("blood-stalk");
        var grimSwathe = new ActionCatalogKey("grim-swathe");
        ReadOnlySpan<uint> enshroudFollowUps = [24395u, 24396u];
        ReadOnlySpan<ActionCatalogKey> avatarKeys = [bloodStalk, grimSwathe];

        var activeEntry = HistoryEntry(10, enshroud, 24394u, TargetId, 1_200, ExecutionHistoryState.Submitted);
        var frameWithinGrace = BaseFrame(2_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { activeEntry }),
        };
        Assert.True(PendingEffectQuery.IsTransitionPending(frameWithinGrace, enshroud, 1_500, enshroudFollowUps));
        Assert.True(PendingEffectQuery.IsTransitionPending(frameWithinGrace, enshroud, 1_500));

        var expiredFrame = BaseFrame(3_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { activeEntry }),
        };
        Assert.False(PendingEffectQuery.IsTransitionPending(expiredFrame, enshroud, 1_500, enshroudFollowUps));

        // 同键最新记录被拒绝时，即使更早序号曾确认过，也不应视为待落地。
        var rejectedLatest = HistoryEntry(11, enshroud, 24394u, TargetId, 1_900, ExecutionHistoryState.Rejected);
        var rejectedFrame = BaseFrame(2_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { activeEntry, rejectedLatest }),
        };
        Assert.False(PendingEffectQuery.IsTransitionPending(rejectedFrame, enshroud, 1_500, enshroudFollowUps));

        // 早于触发序号的后续动作不得解除当前待落地；只有严格晚于触发序号且仍活跃的后续动作才解除。
        var earlierFollowUp = HistoryEntry(9, new("void-reaping"), 24395u, TargetId, 1_000, ExecutionHistoryState.Confirmed);
        var rejectedFollowUp = HistoryEntry(12, new("void-reaping"), 24395u, TargetId, 1_500, ExecutionHistoryState.Rejected);
        var stillPendingFrame = BaseFrame(2_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { earlierFollowUp, activeEntry, rejectedFollowUp }),
        };
        Assert.True(PendingEffectQuery.IsTransitionPending(stillPendingFrame, enshroud, 1_500, enshroudFollowUps));

        var confirmedFollowUp = HistoryEntry(13, new("void-reaping"), 24395u, TargetId, 1_700, ExecutionHistoryState.Confirmed);
        var consumedFrame = BaseFrame(2_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { activeEntry, confirmedFollowUp }),
        };
        Assert.False(PendingEffectQuery.IsTransitionPending(consumedFrame, enshroud, 1_500, enshroudFollowUps));

        // 多触发键重载：取窗口内序号最大的活跃触发记录，并检查其后的消费动作。
        var oldBloodStalk = HistoryEntry(20, bloodStalk, 24389u, TargetId, 1_100, ExecutionHistoryState.Confirmed);
        var oldGibbet = HistoryEntry(21, new("gibbet"), 24382u, TargetId, 1_300, ExecutionHistoryState.Confirmed);
        var newGrimSwathe = HistoryEntry(22, grimSwathe, 24392u, TargetId, 1_800, ExecutionHistoryState.Submitted);
        var multiTriggerFrame = BaseFrame(2_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { oldBloodStalk, oldGibbet, newGrimSwathe }),
        };
        Assert.True(PendingEffectQuery.IsTransitionPending(multiTriggerFrame, avatarKeys, 1_500, [24382u, 24384u]));
    }

    [Fact]
    public void IsSingleChargeCooldownRecentlyStartedEnforcesChargesResolvedIdAndNonNegativeElapsed()
    {
        var key = new ActionCatalogKey("test-single");
        var baseState = new ActionStateSnapshot(
            key, Availability.Available, 100u, 100u, true, true, 5_000, 4_400, 0, 1, 0, 0, 600, 1, 5f,
            ActionTargetCompatibility.Self);

        // 1) 单充能且经过时间在宽限窗内 -> true。
        var recentFrame = BaseFrame(2_000) with { ActionStates = new[] { baseState } };
        Assert.True(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(recentFrame, key, 1_500, [100u]));
        Assert.True(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(recentFrame, key, 1_500));

        // 2) 经过时间超出宽限窗 -> false。
        var staleFrame = BaseFrame(2_000) with
        {
            ActionStates = new[] { baseState with { CooldownRemainingMs = 3_000 } },
        };
        Assert.False(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(staleFrame, key, 1_500, [100u]));

        // 3) 负差值（剩余冷却大于总时长）必须夹断为 false。
        var negativeDiffFrame = BaseFrame(2_000) with
        {
            ActionStates = new[] { baseState with { CooldownRemainingMs = 5_200 } },
        };
        Assert.False(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(negativeDiffFrame, key, 1_500, [100u]));

        // 4) 多充能（MaximumCharges > 1）显式拒绝，避免把第 2 层冷却当刚释放。
        var multiChargeFrame = BaseFrame(2_000) with
        {
            ActionStates = new[] { baseState with { MaximumCharges = 2 } },
        };
        Assert.False(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(multiChargeFrame, key, 1_500, [100u]));

        // 5) ResolvedId 不匹配或缺失时返回 false。
        Assert.False(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(recentFrame, key, 1_500, [999u]));
        var nullResolvedFrame = BaseFrame(2_000) with
        {
            ActionStates = new[] { baseState with { ResolvedId = null } },
        };
        Assert.False(PendingEffectQuery.IsSingleChargeCooldownRecentlyStarted(nullResolvedFrame, key, 1_500, [100u]));
    }

    [Fact]
    public void IsActionOnDebounceRespectsWindowAndOptionalTargetObjectId()
    {
        var key = new ActionCatalogKey("ally-mit");
        var entryA = HistoryEntry(1, key, 7382u, AllyA, 1_500, ExecutionHistoryState.Submitted);
        var frame = BaseFrame(2_000) with
        {
            ExecutionHistory = new ExecutionHistory(new[] { entryA }),
        };

        Assert.True(PendingEffectQuery.IsActionOnDebounce(frame, key, 1_000));
        Assert.True(PendingEffectQuery.IsActionOnDebounce(frame, key, 1_000, AllyA));
        Assert.False(PendingEffectQuery.IsActionOnDebounce(frame, key, 1_000, AllyB));
        Assert.False(PendingEffectQuery.IsActionOnDebounce(frame, key, 400, AllyA));
    }

    [Fact]
    public void ChannelGuardHoldIfChannelingOrStartingProtectsPreStatusWindow()
    {
        var passageKey = PaladinActions.PassageOfArms.Key;
        var statusId = ChannelGuard.PaladinPassageOfArmsStatus;

        var idleFrame = BaseFrame(2_000);
        Assert.False(ChannelGuard.IsChannelingOrStarting(idleFrame, statusId, passageKey));
        Assert.Null(ChannelGuard.HoldIfChannelingOrStarting(idleFrame, statusId, passageKey));

        // 提交武装戍卫但状态尚未落地 -> 阻止后续打断。
        var startingFrame = idleFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(1, passageKey, PaladinActions.PassageOfArms.CanonicalId, PlayerId, 1_300, ExecutionHistoryState.Submitted),
            }),
        };
        Assert.True(ChannelGuard.IsChannelingOrStarting(startingFrame, statusId, passageKey));
        Assert.Equal(ResolverOutcome.StopLane, ChannelGuard.HoldIfChannelingOrStarting(startingFrame, statusId, passageKey)?.Outcome);

        // 超出起手宽限期且仍无状态（或被服务器拒绝）-> 解除阻止。
        var expiredStartFrame = startingFrame with { Header = new(3_000, 2, 1) };
        Assert.False(ChannelGuard.IsChannelingOrStarting(expiredStartFrame, statusId, passageKey));
        Assert.Null(ChannelGuard.HoldIfChannelingOrStarting(expiredStartFrame, statusId, passageKey));

        // 即使起手宽限期已过，只要引导状态在线仍继续阻止。
        var activeChannelFrame = expiredStartFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, statusId, PlayerId, 12_000, 1) },
        };
        Assert.True(ChannelGuard.IsChannelingOrStarting(activeChannelFrame, statusId, passageKey));
        Assert.Equal(ResolverOutcome.StopLane, ChannelGuard.HoldIfChannelingOrStarting(activeChannelFrame, statusId, passageKey)?.Outcome);
    }

    [Fact]
    public void TankMitigationPlannerLocksTrashAndSelfMitigationWhileInvulnIsPending()
    {
        var invulnStatuses = new[] { PaladinJobFacts.HallowedGroundStatus };
        var majorStatuses = new[] { PaladinJobFacts.SentinelStatus, PaladinJobFacts.GuardianStatus };
        var trashSet = new TankTrashMitigationSet
        {
            RampartAction = PaladinActions.Rampart,
            RampartStatus = PaladinJobFacts.RampartStatus,
            MajorAction = PaladinActions.Sentinel,
            MajorStatuses = majorStatuses,
            SecondaryAction = PaladinActions.Bulwark,
            SecondaryStatus = PaladinJobFacts.BulwarkStatus,
            ArmsLengthAction = PaladinActions.ArmsLength,
            ArmsLengthStatus = PaladinJobFacts.ArmsLengthStatus,
            ReprisalAction = PaladinActions.Reprisal,
            ReprisalStatus = PaladinJobFacts.ReprisalStatus,
            InvulnAction = PaladinActions.HallowedGround,
            InvulnStatuses = invulnStatuses,
        };

        var trashPack = new[]
        {
            HostileEntity(11, new(1, 0, 2)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
            HostileEntity(12, new(-1, 0, 2)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
            HostileEntity(13, new(2, 0, -1)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
            HostileEntity(14, new(-2, 0, -1)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
        };

        ActionStateSnapshot[] readyActions =
        [
            ReadyState(PaladinActions.Sentinel, PaladinActions.GuardianId),
            ReadyState(PaladinActions.Rampart, PaladinActions.Rampart.CanonicalId),
            ReadyState(PaladinActions.Sheltron, PaladinActions.HolySheltronId),
            ReadyState(PaladinActions.Reprisal, PaladinActions.Reprisal.CanonicalId),
        ];

        var invulnPendingTrashFrame = BaseFrame(2_000) with
        {
            Player = BasePlayer(JobId.Paladin, 100),
            Encounter = BaseEncounter() with { IsHighEndDuty = false, IsDungeon = true, InBossBattle = false },
            Entities = trashPack,
            ActionStates = readyActions,
            AutoMitigationEnabled = true,
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(1, PaladinActions.HallowedGround.Key, PaladinActions.HallowedGround.CanonicalId,
                    PlayerId, 1_200, ExecutionHistoryState.Submitted),
            }),
        };

        Assert.Null(TankMitigationPlanner.TrashMitigation(invulnPendingTrashFrame, in trashSet, isSettled: true));

        // 超过 1500ms 无敌延迟窗且无无敌状态时恢复正常轮转。
        var invulnExpiredTrashFrame = invulnPendingTrashFrame with { Header = new(4_000, 2, 1) };
        Assert.Equal(
            PaladinActions.Sentinel.Key,
            TankMitigationPlanner.TrashMitigation(invulnExpiredTrashFrame, in trashSet, isSettled: true)?.Intent.ActionKey);

        // 单体死刑规划：神圣领域刚提交但状态未落地时也不得再叠铁壁/短减。
        var selfSet = new TankSelfMitigationSet
        {
            ShortAction = PaladinActions.Sheltron,
            ShortStatuses = [PaladinJobFacts.SheltronStatus, PaladinJobFacts.HolySheltronStatus],
            RampartAction = PaladinActions.Rampart,
            RampartStatus = PaladinJobFacts.RampartStatus,
            MajorAction = PaladinActions.Sentinel,
            MajorStatuses = majorStatuses,
            SecondaryAction = PaladinActions.Bulwark,
            SecondaryStatus = PaladinJobFacts.BulwarkStatus,
            InvulnAction = PaladinActions.HallowedGround,
            InvulnStatuses = invulnStatuses,
        };
        var busterRequest = new MitigationRequest(99, 100, 3_500)
        {
            MarkerKind = DamageMarkerKind.TankBuster,
            MarkerTargetObjectId = PlayerId,
        };
        var invulnPendingSelfFrame = invulnPendingTrashFrame with
        {
            Encounter = BaseEncounter(),
            Entities = new[] { HostileEntity(99, new(0, 0, 3)) with { IsBoss = true } },
        };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(invulnPendingSelfFrame, in busterRequest, in selfSet));
    }

    [Fact]
    public void SelectSelfTankBusterRespectsLandingDebounceForLongAndSelfShortCooldowns()
    {
        var tbn = DarkKnightActions.TheBlackestNight;
        var rampart = DarkKnightActions.Rampart;
        var shadowWall = DarkKnightActions.ShadowWall;
        var darkMind = DarkKnightActions.DarkMind;
        var oblation = DarkKnightActions.Oblation;
        var livingDead = DarkKnightActions.LivingDead;
        uint[] shortStatuses = [DarkKnightJobFacts.TheBlackestNightStatus];
        uint[] majorStatuses = [DarkKnightJobFacts.ShadowWallStatus, DarkKnightJobFacts.ShadowedVigilStatus];
        uint[] invulnStatuses = [DarkKnightJobFacts.LivingDeadStatus, DarkKnightJobFacts.WalkingDeadStatus, DarkKnightJobFacts.UndeadRebirthStatus];

        var selfSet = new TankSelfMitigationSet
        {
            ShortAction = tbn,
            ShortStatuses = shortStatuses,
            RampartAction = rampart,
            RampartStatus = DarkKnightJobFacts.RampartStatus,
            MajorAction = shadowWall,
            MajorStatuses = majorStatuses,
            SecondaryAction = darkMind,
            SecondaryStatus = DarkKnightJobFacts.DarkMindStatus,
            SecondaryPrefersMagic = true,
            TertiaryAction = oblation,
            TertiaryStatus = DarkKnightJobFacts.OblationStatus,
            InvulnAction = livingDead,
            InvulnStatuses = invulnStatuses,
        };

        var boss = HostileEntity(99, new(0, 0, 3)) with { IsBoss = true };

        ActionStateSnapshot[] States(bool rampartReady, bool tbnReady, bool darkMindReady = true) =>
        [
            ReadyState(tbn, tbn.CanonicalId) with
            {
                IsUsable = tbnReady,
                IsOffCooldown = tbnReady,
                CooldownRemainingMs = tbnReady ? 0 : 12_000,
            },
            ReadyState(rampart, rampart.CanonicalId) with
            {
                IsUsable = rampartReady,
                IsOffCooldown = rampartReady,
                CooldownRemainingMs = rampartReady ? 0 : 89_000,
            },
            ReadyState(shadowWall, shadowWall.CanonicalId),
            ReadyState(darkMind, darkMind.CanonicalId) with
            {
                IsUsable = darkMindReady,
                IsOffCooldown = darkMindReady,
                CooldownRemainingMs = darkMindReady ? 0 : 59_000,
            },
            ReadyState(oblation, oblation.CanonicalId),
            ReadyState(livingDead, livingDead.CanonicalId),
        ];

        // 1. 高难本 3_700ms：铁壁刚提交但 Buff 尚未落地且已进 CD，不得紧接着顺延再开暗影墙。
        var highEndBuster = new MitigationRequest(99, 100, 5_200)
        {
            MarkerKind = DamageMarkerKind.TankBuster,
            MarkerTargetObjectId = PlayerId,
        };
        var rampartLandingFrame = BaseFrame(1_500) with
        {
            Player = BasePlayer(JobId.DarkKnight, 100),
            Encounter = BaseEncounter(),
            Entities = new[] { boss },
            ActionStates = States(rampartReady: false, tbnReady: true),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(1, rampart.Key, rampart.CanonicalId, PlayerId, 1_100, ExecutionHistoryState.Confirmed),
            }),
        };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(rampartLandingFrame, in highEndBuster, in selfSet));

        // 2. 弃明投暗刚提交未落地：面对魔法死刑视为已有长减覆盖（跳过），面对纯物理死刑仍正常开铁壁。
        var darkMindLandingFrame = BaseFrame(1_500) with
        {
            Player = BasePlayer(JobId.DarkKnight, 100),
            Encounter = BaseEncounter(),
            Entities = new[] { boss },
            ActionStates = States(rampartReady: true, tbnReady: true, darkMindReady: false),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(2, darkMind.Key, darkMind.CanonicalId, PlayerId, 1_100, ExecutionHistoryState.Submitted),
            }),
        };
        var magicalBuster = highEndBuster with { DamageType = TimelineDamageType.Magical };
        var physicalBuster = highEndBuster with { DamageType = TimelineDamageType.Physical };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(darkMindLandingFrame, in magicalBuster, in selfSet));
        Assert.Equal(
            rampart.Key,
            TankMitigationPlanner.SelectSelfTankBuster(darkMindLandingFrame, in physicalBuster, in selfSet)?.ActionKey);

        // 3. 至黑之夜刚对队友提交时不得误判自身已有短减；刚对自身提交未落地时普通本跳过、高难本顺延补铁壁。
        var shortWindowBuster = new MitigationRequest(99, 100, 3_500)
        {
            MarkerKind = DamageMarkerKind.TankBuster,
            MarkerTargetObjectId = PlayerId,
        };
        var allyTbnFrame = BaseFrame(1_500) with
        {
            Player = BasePlayer(JobId.DarkKnight, 100),
            Encounter = BaseEncounter() with { IsHighEndDuty = false },
            Entities = new[] { boss },
            ActionStates = States(rampartReady: true, tbnReady: true),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(3, tbn.Key, tbn.CanonicalId, AllyA, 1_100, ExecutionHistoryState.Submitted),
            }),
        };
        Assert.Equal(
            tbn.Key,
            TankMitigationPlanner.SelectSelfTankBuster(allyTbnFrame, in shortWindowBuster, in selfSet)?.ActionKey);

        var selfTbnCasualLandingFrame = allyTbnFrame with
        {
            ActionStates = States(rampartReady: true, tbnReady: false),
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(4, tbn.Key, tbn.CanonicalId, PlayerId, 1_100, ExecutionHistoryState.Submitted),
            }),
        };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(selfTbnCasualLandingFrame, in shortWindowBuster, in selfSet));

        var selfTbnHighEndLandingFrame = selfTbnCasualLandingFrame with
        {
            Encounter = BaseEncounter() with { IsHighEndDuty = true },
        };
        Assert.Equal(
            rampart.Key,
            TankMitigationPlanner.SelectSelfTankBuster(selfTbnHighEndLandingFrame, in shortWindowBuster, in selfSet)?.ActionKey);
    }

    [Fact]
    public void TankBusterPlannerOnlyUsesEmergencyInvulnWhenAllowInvulnIsEnabled()
    {
        var majorStatuses = new[] { PaladinJobFacts.SentinelStatus, PaladinJobFacts.GuardianStatus };
        var invulnStatuses = new[] { PaladinJobFacts.HallowedGroundStatus };
        var set = new TankSelfMitigationSet
        {
            ShortAction = PaladinActions.Sheltron,
            ShortStatuses = [PaladinJobFacts.SheltronStatus, PaladinJobFacts.HolySheltronStatus],
            RampartAction = PaladinActions.Rampart,
            RampartStatus = PaladinJobFacts.RampartStatus,
            MajorAction = PaladinActions.Sentinel,
            MajorStatuses = majorStatuses,
            InvulnAction = PaladinActions.HallowedGround,
            InvulnStatuses = invulnStatuses,
        };
        var frame = BaseFrame(2_000) with
        {
            Player = BasePlayer(JobId.Paladin, 100) with { CurrentHp = 30, MaxHp = 100 },
            Entities = new[] { HostileEntity(99, new(0, 0, 3)) with { IsBoss = true } },
            ActionStates = new[] { ReadyState(PaladinActions.HallowedGround, PaladinActions.HallowedGround.CanonicalId) },
        };
        var request = new MitigationRequest(99, 100, 3_500);

        // 关闭：低血量且无其他减伤可用时不自动交无敌，也不误报为可执行。
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(frame, in request, in set));

        // 开启：恢复无敌兜底。
        var allowed = set with { AllowInvuln = true };
        Assert.Equal(PaladinActions.HallowedGround.Key,
            TankMitigationPlanner.SelectSelfTankBuster(frame, in request, in allowed)?.ActionKey);
    }

    [Fact]
    public void TankHpToOneTrackerSuppressesAutoInvulnAtOneHpAndAfterKnownHpToOneActions()
    {
        var tracker = new TankHpToOneTracker();
        var frame = BaseFrame(1_000) with
        {
            Player = BasePlayer(JobId.Paladin, 100) with { CurrentHp = 1, MaxHp = 100 },
        };

        // HP 恰为 1：无论是否识别到具体技能，都暂缓自动无敌。
        Assert.True(tracker.IsSuppressed(frame));

        // 1 血后小幅回血仍在抑制窗内。
        var smallHeal = frame with
        {
            Header = new(1_500, 1, 1),
            Player = frame.Player with { CurrentHp = 10 },
        };
        Assert.True(tracker.IsSuppressed(smallHeal));

        // 血量回到 12% 以上自动解除，后续正常低血量不再被抑制。
        var recovered = frame with
        {
            Header = new(2_000, 1, 1),
            Player = frame.Player with { CurrentHp = 50 },
        };
        Assert.False(tracker.IsSuppressed(recovered));
        var laterLow = recovered with
        {
            Header = new(2_500, 1, 1),
            Player = recovered.Player with { CurrentHp = 10 },
        };
        Assert.False(tracker.IsSuppressed(laterLow));

        // 普通 10% 低血量且无机制记录：不抑制，仍可走无敌兜底。
        var lowHp = frame with
        {
            Header = new(3_000, 1, 1),
            Player = frame.Player with { CurrentHp = 10 },
        };
        Assert.False(new TankHpToOneTracker().IsSuppressed(lowHp));

        // 已知强制 1 血技能（佐迪亚克「悲痛」27687）结算后，在抑制窗内继续暂缓。
        var kokytos = new CombatEventBatch(1_900, 2_000, new EventLoss(EventLossKind.Complete, null),
            new[] { new CombatEvent(CombatEventKind.ActionEffect, 99, 27687u, 2_000, 0, 1, PlayerId) });
        var hit = lowHp with { Header = new(2_000, 1, 1), Events = kokytos };
        var eventTracker = new TankHpToOneTracker();
        Assert.True(eventTracker.IsSuppressed(hit));

        var shortlyAfter = hit with { Header = new(3_000, 1, 1), Events = default };
        Assert.True(eventTracker.IsSuppressed(shortlyAfter));

        // 血量回到 12% 以上自动解除，后续真正的低血量不再被抑制。
        var eventRecovered = shortlyAfter with { Player = shortlyAfter.Player with { CurrentHp = 50 } };
        Assert.False(eventTracker.IsSuppressed(eventRecovered));
        var eventLaterLow = eventRecovered with
        {
            Header = new(3_500, 1, 1),
            Player = eventRecovered.Player with { CurrentHp = 10 }
        };
        Assert.False(eventTracker.IsSuppressed(eventLaterLow));

        eventTracker.Reset();
        Assert.False(eventTracker.IsSuppressed(lowHp with { Header = new(4_000, 1, 1) }));

        // 命中名单的当帧血量仍高于阈值时不清窗，下一帧血量落地后仍能抑制。
        var delayedTracker = new TankHpToOneTracker();
        var highHpHit = hit with { Player = hit.Player with { CurrentHp = 50 } };
        Assert.False(delayedTracker.IsSuppressed(highHpHit));
        var delayedDrop = highHpHit with
        {
            Header = new(2_500, 1, 1),
            Events = default,
            Player = highHpHit.Player with { CurrentHp = 10 }
        };
        Assert.True(delayedTracker.IsSuppressed(delayedDrop));

        // 绝枪阈值 15%：14% 仍抑制，16% 且无事件时解除；默认 12% 阈值同帧不抑制 14%。
        var hitAt14 = hit with { Player = hit.Player with { CurrentHp = 14 } };
        Assert.False(new TankHpToOneTracker().IsSuppressed(hitAt14));
        var gunbreakerTracker = new TankHpToOneTracker(15);
        Assert.True(gunbreakerTracker.IsSuppressed(hitAt14));
        var gunbreakerRecovered = hitAt14 with
        {
            Header = new(2_100, 1, 1),
            Events = default,
            Player = hitAt14.Player with { CurrentHp = 16 }
        };
        Assert.False(gunbreakerTracker.IsSuppressed(gunbreakerRecovered));

        // DMU 隐藏保留行（Earthquake 47866 / 50545 / 50546）也必须命中名单。
        foreach (var id in new uint[] { 47866, 50545, 50546 })
        {
            var dmuEvents = new CombatEventBatch(4_900, 5_000, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, 99, id, 5_000, 0, 1, PlayerId) });
            Assert.True(new TankHpToOneTracker().IsSuppressed(
                lowHp with { Header = new(5_000, 1, 1), Events = dmuEvents }));
        }
    }

    [Fact]
    public void TankHpToOneTrackerWaitsForDelayedHpDropAndIgnoresOtherTargets()
    {
        var tracker = new TankHpToOneTracker();
        var fullHp = BasePlayer(JobId.Paladin, 100) with { CurrentHp = 100, MaxHp = 100 };
        var castFinished = new CombatEventBatch(1_900, 2_000, new EventLoss(EventLossKind.Complete, null),
            new[] { new CombatEvent(CombatEventKind.CastFinished, 99, 27687u, 2_000, 0, 1) });
        var castFrame = BaseFrame(2_000) with { Player = fullHp, Events = castFinished };
        Assert.False(tracker.IsSuppressed(castFrame));

        // CastFinished 后血量可能多帧后才落地；中间的高血量空事件帧不能提前清窗。
        for (var t = 2_016L; t <= 2_400L; t += 16)
            Assert.False(tracker.IsSuppressed(castFrame with { Header = new(t, 1, 1), Events = default }));

        var delayedDrop = castFrame with
        {
            Header = new(2_500, 1, 1),
            Events = default,
            Player = fullHp with { CurrentHp = 10 }
        };
        Assert.True(tracker.IsSuppressed(delayedDrop));

        var recovered = delayedDrop with
        {
            Header = new(2_600, 1, 1),
            Player = fullHp with { CurrentHp = 50 }
        };
        Assert.False(tracker.IsSuppressed(recovered));
        Assert.False(tracker.IsSuppressed(recovered with
        {
            Header = new(2_700, 1, 1),
            Player = fullHp with { CurrentHp = 10 }
        }));

        // 初始/Reset 后的 0 毫秒时间戳不应与旧的 0 值抑制窗误匹配。
        Assert.False(new TankHpToOneTracker().IsSuppressed(
            BaseFrame(0) with { Player = fullHp with { CurrentHp = 10 } }));
        var zeroTracker = new TankHpToOneTracker();
        Assert.True(zeroTracker.IsSuppressed(BaseFrame(0) with { Player = fullHp with { CurrentHp = 1 } }));
        zeroTracker.Reset();
        Assert.False(zeroTracker.IsSuppressed(BaseFrame(0) with { Player = fullHp with { CurrentHp = 10 } }));

        // ActionEffect 明确命中其他玩家时，不应给无关坦克开启抑制窗。
        var otherTarget = new CombatEventBatch(3_400, 3_500, new EventLoss(EventLossKind.Complete, null),
            new[] { new CombatEvent(CombatEventKind.ActionEffect, 99, 27687u, 3_500, 0, 1, TargetId) });
        Assert.False(new TankHpToOneTracker().IsSuppressed(
            BaseFrame(3_500) with { Player = fullHp with { CurrentHp = 10 }, Events = otherTarget }));

        // 多目标 ActionEffect 的首个命中目标是队友、但完整命中列表包含自己：仍应开启抑制窗。
        var multiTarget = new CombatEventBatch(3_600, 3_700, new EventLoss(EventLossKind.Complete, null),
            new[]
            {
                new CombatEvent(CombatEventKind.ActionEffect, 99, 27687u, 3_700, 0, 1, TargetId)
                {
                    TargetsLocalPlayer = true
                }
            });
        Assert.True(new TankHpToOneTracker().IsSuppressed(
            BaseFrame(3_700) with { Player = fullHp with { CurrentHp = 10 }, Events = multiTarget }));

        // CastFinished 的读条目标明确是其他玩家时，不应给无关坦克开启抑制窗。
        var otherCast = new CombatEventBatch(3_800, 3_900, new EventLoss(EventLossKind.Complete, null),
            new[] { new CombatEvent(CombatEventKind.CastFinished, 99, 27687u, 3_900, 0, 1, TargetId) });
        Assert.False(new TankHpToOneTracker().IsSuppressed(
            BaseFrame(3_900) with { Player = fullHp with { CurrentHp = 10 }, Events = otherCast }));
    }

    [Fact]
    public void TankMitigationPlannerUsesLethalForecastForInvulnerabilityAndStacking()
    {
        var invulnStatuses = new[] { PaladinJobFacts.HallowedGroundStatus };
        var majorStatuses = new[] { PaladinJobFacts.SentinelStatus, PaladinJobFacts.GuardianStatus };
        var selfSet = new TankSelfMitigationSet
        {
            ShortAction = PaladinActions.Sheltron,
            ShortStatuses = [PaladinJobFacts.SheltronStatus, PaladinJobFacts.HolySheltronStatus],
            RampartAction = PaladinActions.Rampart,
            RampartStatus = PaladinJobFacts.RampartStatus,
            MajorAction = PaladinActions.Sentinel,
            MajorStatuses = majorStatuses,
            SecondaryAction = PaladinActions.Bulwark,
            SecondaryStatus = PaladinJobFacts.BulwarkStatus,
            InvulnAction = PaladinActions.HallowedGround,
            InvulnStatuses = invulnStatuses,
            AllowInvuln = true
        };
        var frame = BaseFrame(2_000) with
        {
            Player = BasePlayer(JobId.Paladin, 100),
            Encounter = BaseEncounter(),
            Entities = new[] { HostileEntity(99, new(0, 0, 3)) with { IsBoss = true } },
            ActionStates = new[] { ReadyState(PaladinActions.HallowedGround, PaladinActions.HallowedGround.CanonicalId) },
            AutoMitigationEnabled = true
        };
        var request = new MitigationRequest(99, 100, 3_500)
        {
            MarkerKind = DamageMarkerKind.TankBuster,
            MarkerTargetObjectId = PlayerId
        };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(frame, in request, in selfSet));

        var lethal = request with { Forecast = new IncomingDamageForecast(120_000, 120_000, 100_000, 1) };
        Assert.Equal(PaladinActions.HallowedGround.Key, TankMitigationPlanner.SelectSelfTankBuster(frame, in lethal, in selfSet)?.ActionKey);
        Assert.True(TankMitigationQuery.ShouldStackTankBuster(frame, in lethal));
        Assert.True(TankMitigationQuery.ShouldStackPartyMitigation(in lethal));

        // 圣盾阵已覆盖但预测仍致死、长减不可用时，同样交无敌。
        var sheltronOnFrame = frame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.SheltronStatus, PlayerId, 20_000, 1) },
        };
        Assert.Equal(PaladinActions.HallowedGround.Key,
            TankMitigationPlanner.SelectSelfTankBuster(sheltronOnFrame, in lethal, in selfSet)?.ActionKey);

        // 已有长减（铁壁）、短减不可用且预测仍致死：同样交无敌，不能提前 return null。
        var rampartOnFrame = frame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.RampartStatus, PlayerId, 20_000, 1) },
        };
        Assert.Equal(PaladinActions.HallowedGround.Key,
            TankMitigationPlanner.SelectSelfTankBuster(rampartOnFrame, in lethal, in selfSet)?.ActionKey);

        // 距命中 1600ms 尚未进入最后兜底窗口：不交无敌。
        var earlyLethal = lethal with { ImpactAtMs = 3_600 };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(frame, in earlyLethal, in selfSet));

        // 有在途短减（已提交待落地）时，预测未含该减伤，不据 Forecast 交无敌。
        var pendingFrame = frame with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                HistoryEntry(1, PaladinActions.Sheltron.Key, PaladinActions.Sheltron.CanonicalId, PlayerId, 1_900,
                    ExecutionHistoryState.Submitted)
            })
        };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(pendingFrame, in lethal, in selfSet));

        // 已有长短双减且血量 50%：没有预测或预测存活时都不交无敌（低血量兜底只留给无减伤且无基线的场合）。
        var lowHpFrame = frame with
        {
            Player = BasePlayer(JobId.Paladin, 100) with { CurrentHp = 50_000, MaxHp = 100_000 }
        };
        var coveredLowFrame = lowHpFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(PlayerId, PaladinJobFacts.RampartStatus, PlayerId, 20_000, 1),
                new StatusSnapshot(PlayerId, PaladinJobFacts.SheltronStatus, PlayerId, 20_000, 1),
            }
        };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(coveredLowFrame, in request, in selfSet));
        var safe = request with { Forecast = new IncomingDamageForecast(120_000, 40_000, 100_000, 1) };
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(coveredLowFrame, in safe, in selfSet));

        // 无减伤也无基线：沿用低血量兜底；有基线且预测存活则不交无敌。
        Assert.Equal(PaladinActions.HallowedGround.Key,
            TankMitigationPlanner.SelectSelfTankBuster(lowHpFrame, in request, in selfSet)?.ActionKey);
        Assert.Null(TankMitigationPlanner.SelectSelfTankBuster(lowHpFrame, in safe, in selfSet));
    }

    private static ExecutionHistoryEntry HistoryEntry(
        long sequence,
        ActionCatalogKey key,
        uint actualId,
        ulong targetObjectId,
        long occurredAtMs,
        ExecutionHistoryState state) => new(
        sequence,
        new(1, sequence),
        null,
        key,
        actualId,
        PlayerId,
        targetObjectId,
        null,
        occurredAtMs,
        state,
        ExecutionEvidenceKind.ActionEffect);

    private static CombatFrame BaseFrame(long sampledAtMs) => new(
        new CombatFrameHeader(sampledAtMs, 1, 1),
        BasePlayer(JobId.Reaper, 100),
        new CurrentTargetSnapshot(TargetId),
        ReadOnlyMemory<PartyMemberSnapshot>.Empty,
        ReadOnlyMemory<EntitySnapshot>.Empty,
        ReadOnlyMemory<StatusSnapshot>.Empty,
        null,
        ReadOnlyMemory<ActionStateSnapshot>.Empty,
        BaseEncounter(),
        default,
        default,
        default,
        default,
        default);

    private static PlayerSnapshot BasePlayer(JobId job, byte level) => new(
        PlayerId, job, level, Vector3.Zero, 0, 100_000, 100_000, 10_000, 10_000,
        IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
        IsDead: false, InCombat: true, CurrentTargetObjectId: TargetId)
    {
        HitboxRadiusYalms = 0.5f,
    };

    private static EncounterSnapshot BaseEncounter() => new(
        InCombat: true,
        CombatElapsedMs: 10_000,
        CountdownRemainingMs: null,
        TerritoryId: 1,
        ContentId: 1,
        DutyState.InProgress,
        WeatherId: 1,
        IsPvp: false,
        IsHighEndDuty: true,
        IsLevelSynced: false,
        SyncedLevel: null);

    private static EntitySnapshot HostileEntity(ulong objectId, Vector3 position) => new(
        objectId, 1, CombatEntityCategory.Hostile, position, 1f, 0,
        null, false, null, null,
        IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
        CurrentHp: 1_000_000, MaxHp: 1_000_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: PlayerId);

    private static ActionStateSnapshot ReadyState(ActionCatalogEntry entry, uint resolvedId) => new(
        entry.Key, Availability.Available, entry.CanonicalId, resolvedId, true, true, 0, 0, 1, 1, 0, 0, 600, 0, 25f,
        entry.TargetCompatibility, true, true);
}
