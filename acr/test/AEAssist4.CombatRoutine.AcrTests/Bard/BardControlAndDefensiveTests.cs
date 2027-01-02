using System.Numerics;
using System.Text.Json;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.BardAI.Core;
using AEAssist.ACR.BardAI.Rules;
using AEAssist.ACR.BardAI.Ui;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;
using AEAssist4.Simulation;
using Xunit;
using ContractsActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 诗人控制面、防御命令、自动减伤选择与死亡恢复爆发锁行为测试。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BardControlAndDefensiveTests
{
    private static readonly ulong PlayerId = SimulatedPlayer.Default.ObjectId;
    private const ulong TargetId = 10;

    [Fact]
    public void BurstDisabledSuppressesBurstHeadAndPotionWhileKeepingSongAndFillers()
    {
        var (world, publisher) = CreateCombatWorld();
        world.Declare(BardActionTable.BardPotion);
        world.SetPotionItemId(BardActionTable.BardPotionItemId);
        // 即使双团辅在身且猛者就绪，关闭爆发也应阻止爆发头与爆发药。
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 18_000, 1),
        ]);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        control.ApplySettings(burstDisabled: true, dotDisabled: false, bannedMask: 0);

        var (gcd, ogcd) = Evaluate(world, publisher, entry, control, frameBurstDisabled: true);
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcd.Intent.ActionKey);
        Assert.Equal(BardActions.Of(BardAction.WanderersMinuet).Key, ogcd.Intent.ActionKey);

        // 有歌之后也不允许开猛者、纷乱或药水，但应继续正常能力技。
        world.Advance(1_000);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 40_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        var (_, ogcdWithSong) = Evaluate(world, publisher, entry, control, frameBurstDisabled: true);
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcdWithSong.Intent.ActionKey);
        Assert.NotEqual(BardActions.Of(BardAction.Barrage).Key, ogcdWithSong.Intent.ActionKey);
        Assert.NotEqual(BardActions.PotionKey, ogcdWithSong.Intent.ActionKey);
        Assert.Equal(BardActions.Of(BardAction.EmpyrealArrow).Key, ogcdWithSong.Intent.ActionKey);
    }

    [Fact]
    public void DotDisabledAndSuppressDotPreventDotApplicationThenResumeAfterExpiry()
    {
        var (world, publisher) = CreateCombatWorld();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        // 设置禁用 DoT：目标无 DoT 时改打爆发射击。
        control.ApplySettings(burstDisabled: false, dotDisabled: true, bannedMask: 0);
        var (gcdOff, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcdOff.Intent.ActionKey);

        // 恢复 DoT 开关但通过命令限时抑制 10 秒：期内不补 DoT，到期后立即上风毒。
        control.ApplySettings(burstDisabled: false, dotDisabled: false, bannedMask: 0);
        var commands = new BardAiCommands(control, host: null);
        Assert.True(publisher.TryPublish(frame =>
        {
            var result = commands.SuppressDot(frame, CommandContext(10f));
            Assert.Equal(NamedCommandResult.Completed, result);
        }));

        world.Advance(5_000);
        var (gcdSuppressed, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcdSuppressed.Intent.ActionKey);

        world.Advance(6_000);
        var (gcdResumed, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.Stormbite).Key, gcdResumed.Intent.ActionKey);
    }

    [Fact]
    public void SuppressBurstCommandBlocksBurstForLockDurationAndRejectsZeroSession()
    {
        var (world, publisher) = CreateCombatWorld();
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 40_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // RuntimeSessionId == 0 时拒绝触发临时停爆发命令。
        Assert.True(publisher.TryPublish(frame =>
        {
            var zeroSession = frame with { Header = frame.Header with { RuntimeSessionId = 0 } };
            Assert.Equal(NamedCommandResult.Rejected, commands.SuppressBurst(zeroSession, CommandContext(15f)));
        }));

        // 有效会话触发 15 秒停爆发：期间不出猛者，15 秒后恢复。
        Assert.True(publisher.TryPublish(frame =>
        {
            var res = commands.SuppressBurst(frame, CommandContext(15f));
            Assert.Equal(NamedCommandResult.SuppressBurstFor(15_000), res);
        }));

        var entry = new BardAiRotationEntry();
        world.Advance(5_000);
        var (_, ogcdSuppressed) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcdSuppressed.Intent.ActionKey);

        world.Advance(11_000);
        var (_, ogcdResumed) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcdResumed.Intent.ActionKey);
    }

    [Fact]
    public void BannedActionsBlocksSelectedSkillsWhileBurstShotRemainsUnbannable()
    {
        var (world, publisher) = CreateCombatWorld();
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.HawksEye, PlayerId, 20_000, 1),
        ]);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var mask = BardControl.ParseBannedActions(["burst-shot", "refulgent-arrow", "wanderers-minuet"]);
        control.ApplySettings(burstDisabled: false, dotDisabled: false, bannedMask: mask);

        var (gcd, ogcd) = Evaluate(world, publisher, entry, control);
        // 辉煌箭与放浪神被屏蔽，但爆发射击不可禁用。
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcd.Intent.ActionKey);
        Assert.Equal(BardActions.Of(BardAction.MagesBallad).Key, ogcd.Intent.ActionKey);
    }

    [Fact]
    public void LowLevelReplacementFormsResolveAdjustedIdsAndHeavyShotRemainsUnbannable()
    {
        BardAction[] replacementForms =
        [
            BardAction.HeavyShot,
            BardAction.StraightShot,
            BardAction.VenomousBite,
            BardAction.Windbite,
            BardAction.QuickNock,
            BardAction.WideVolley,
            BardAction.Bloodletter,
        ];
        foreach (var action in replacementForms)
            Assert.True(BardActions.EntryOf(action).RequiresReplacementResolution);

        Assert.False(BardActions.EntryOf(BardAction.BurstShot).RequiresReplacementResolution);
        Assert.False(BardActions.EntryOf(BardAction.RefulgentArrow).RequiresReplacementResolution);

        var mask = BardControl.ParseBannedActions(["heavy-shot", "burst-shot"]);
        Assert.Equal(0UL, mask);
        Assert.False(BardControl.IsBlockedBy(BardAction.HeavyShot, false, false, 1UL << (int)BardAction.HeavyShot));
    }

    [Fact]
    public void DisablingRagingStrikesAtLevelSyncDoesNotBlockBattleVoice()
    {
        var (world, publisher) = CreateCombatWorld();
        world.SetEncounter(world.Encounter with { IsLevelSynced = true, SyncedLevel = 70 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 0, 0,
                BardCoda.None, BardCoda.None, BardCoda.None)));
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        control.ApplySettings(burstDisabled: false, dotDisabled: false,
            bannedMask: BardControl.ParseBannedActions(["raging-strikes"]));

        var (_, ogcd) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.BattleVoice).Key, ogcd.Intent.ActionKey);
    }

    [Fact]
    public void QuickNockCachedAoeTargetUsesConeRange()
    {
        var (world, publisher) = CreateCombatWorld();
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 20), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Boss"),
        ]);

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.True(FrameQuery.TryFindEntity(frame, TargetId, out var candidate));
            Assert.False(BardTargeting.CanAim(frame, in candidate, BardActions.EntryOf(BardAction.QuickNock).Key));
        }));
    }

    [Fact]
    public void DefensiveCommandsAndSelectMitigationHonorReadinessAndCoverage()
    {
        var (world, publisher) = CreateCombatWorld();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);
        var entry = new BardAiRotationEntry();

        // 下发吟游诗人防御/职能辅助命令后，直接返回对应技能的执行意图。
        Assert.True(publisher.TryPublish(frame =>
        {
            var troubadour = commands.Troubadour(frame, CommandContext(0f));
            Assert.Equal(NamedCommandOutcome.Execute, troubadour.Outcome);
            Assert.Equal(BardActions.Of(BardAction.Troubadour).Key, troubadour.Intent.ActionKey);
        }));

        world.Advance(500);
        Assert.True(publisher.TryPublish(frame =>
        {
            var minne = commands.NaturesMinne(frame, CommandContext(0f));
            Assert.Equal(NamedCommandOutcome.Execute, minne.Outcome);
            Assert.Equal(BardActions.Of(BardAction.NaturesMinne).Key, minne.Intent.ActionKey);
        }));

        // 自动团减选技：无人覆盖时返回行吟；队友已开策动覆盖到落点时返回 null。
        Assert.True(publisher.TryPublish(frame =>
        {
            var req = new MitigationRequest(CasterObjectId: TargetId, EnemyActionId: 1001, ImpactAtMs: frame.Header.SampledAtMs + 2_500);
            var selected = BardDefensiveRules.SelectMitigation(frame with { AutoMitigationEnabled = true }, CommandContext(0f), req);
            Assert.NotNull(selected);
            Assert.Equal(BardActions.Of(BardAction.Troubadour).Key, selected!.Value.ActionKey);
        }));

        world.SetStatuses([new StatusSnapshot(PlayerId, 1951, PlayerId, 5_000, 1)]); // Tactician
        Assert.True(publisher.TryPublish(frame =>
        {
            var req = new MitigationRequest(CasterObjectId: TargetId, EnemyActionId: 1001, ImpactAtMs: frame.Header.SampledAtMs + 2_500);
            var covered = BardDefensiveRules.SelectMitigation(frame with { AutoMitigationEnabled = true }, CommandContext(0f), req);
            Assert.Null(covered);
        }));
    }

    [Theory]
    [InlineData(35)]
    [InlineData(100)]
    public void AutoWardensPaeanTargetsDispellableAllyAcrossLevelSync(int level)
    {
        const ulong allyId = 201UL;
        var (world, publisher) = CreateCombatWorld();
        world.SetPlayer(world.Player with { Level = checked((byte)level) });
        world.SetParty([
            new PartyMemberSnapshot(2, allyId, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(0, 0, 10),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
        ]);
        world.SetStatuses([
            new StatusSnapshot(allyId, 999, TargetId, 15_000, 1) { CanDispel = true },
        ]);
        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd = entry.ResolveOgcd(
                frame with { ExecutionWindow = OpenWindow(), AutoMitigationEnabled = true }, null, control);
        }));

        Assert.Equal(ResolverOutcome.Execute, ogcd.Outcome);
        Assert.Equal(BardActions.Of(BardAction.WardensPaean).Key, ogcd.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(allyId), ogcd.Intent.Target);
    }

    [Fact]
    public void AutoWardensPaeanRejectsEmptyTargetsHostDisableAndCooldown()
    {
        const ulong allyId = 201UL;
        var (world, publisher) = CreateCombatWorld();
        world.SetParty([
            new PartyMemberSnapshot(2, allyId, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(0, 0, 40),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            },
        ]);
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var enabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.AutoCleanse] = SettingValue.FromBool(true),
        });
        var disabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.AutoCleanse] = SettingValue.FromBool(false),
        });

        // 队友虽带可驱散减益但超出 30m，不得回退自身空放。
        world.SetStatuses([
            new StatusSnapshot(allyId, 999, TargetId, 15_000, 1) { CanDispel = true },
        ]);
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, enabledCtx, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.WardensPaean).Key, ogcd.Intent.ActionKey);

        // 自身存在可驱散减益时，关闭诗人自动驱散开关仍不得自动使用光阴神。
        world.Advance(100);
        world.SetStatuses([
            new StatusSnapshot(PlayerId, 999, TargetId, 15_000, 1) { CanDispel = true },
        ]);
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, disabledCtx, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.WardensPaean).Key, ogcd.Intent.ActionKey);

        // 34 级尚未解锁光阴神，即使开关开启且存在可驱散减益也不得施放。
        world.Advance(100);
        world.SetPlayer(world.Player with { Level = 34 });
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, enabledCtx, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.WardensPaean).Key, ogcd.Intent.ActionKey);

        // 开启后优先驱散自身；技能进入冷却后不再重复提交。
        world.Advance(100);
        world.SetPlayer(world.Player with { Level = 100 });
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, enabledCtx, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.WardensPaean).Key, ogcd.Intent.ActionKey);
        Assert.Equal(ActionTarget.Self, ogcd.Intent.Target);

        world.Advance(100);
        world.PutOnRecast(BardActionIds.WardensPaean, 0);
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, enabledCtx, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.WardensPaean).Key, ogcd.Intent.ActionKey);
    }

    [Fact]
    public void DeathAndRaiseRecoveryLocksBurstWhenBurstHeadWasMissedAndUnlocksLater()
    {
        var (world, publisher) = CreateCombatWorld();
        world.SetStatuses([
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 15_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 38_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        // 第 1 帧记录存活爆发。
        Evaluate(world, publisher, entry, control);
        Assert.Equal(0, entry.Runtime.DeathCount);

        // 死亡边沿（清空爆发状态并模拟刚刚断档死亡）。
        world.Advance(1_000);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps, IsDead = true });
        world.SetStatuses([]);
        Evaluate(world, publisher, entry, control);
        Assert.Equal(1, entry.Runtime.DeathCount);

        // 复活边沿：爆发头已错失，应进入复活爆发锁。
        world.Advance(5_000);
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps, IsDead = false });
        Evaluate(world, publisher, entry, control);
        Assert.Equal(1, entry.Runtime.ResurrectionCount);
        Assert.True(entry.Runtime.IsBurstLockedForRecovery(world.MonotonicTimeMs));

        // 锁窗内即使猛者就绪也不开爆发；锁期满后解锁。
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        var (_, ogcdLocked) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcdLocked.Intent.ActionKey);

        world.Advance(115_000);
        Assert.True(publisher.TryPublish(frame =>
        {
            entry.ResolveGcd(frame with { ExecutionWindow = OpenWindow() }, null, control);
            Assert.False(entry.Runtime.IsBurstLockedForRecovery(frame.Header.SampledAtMs));
        }));
    }

    private static (SimulatedCombatWorld World, CombatFramePublisher Publisher) CreateCombatWorld()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(TargetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, TargetId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Boss"),
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
        world.DeclareRange(BardActionTable.BardDefaults);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        return (world, publisher);
    }

    private static (ResolverResult Gcd, ResolverResult Ogcd) Evaluate(
        SimulatedCombatWorld world,
        CombatFramePublisher publisher,
        BardAiRotationEntry entry,
        BardControl control,
        bool frameBurstDisabled = false)
    {
        ResolverResult gcd = ResolverResult.NoDecision;
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with
            {
                BurstDisabled = frameBurstDisabled,
                ExecutionWindow = OpenWindow(),
            };
            gcd = entry.ResolveGcd(openFrame, null, control);
            ogcd = entry.ResolveOgcd(openFrame, null, control);
        }));
        return (gcd, ogcd);
    }

    private static ExecutionWindow OpenWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    [Fact]
    public void AutoPotionAutoMitigationAndHoldApexTogglesControlRules()
    {
        var (world, publisher) = CreateCombatWorld();
        world.Declare(BardActionTable.BardPotion);
        world.SetPotionItemId(BardActionTable.BardPotionItemId);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 18_000, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 0, 100,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 1. 宿主 AutoPotionEnabled=false / AutoMitigationEnabled=false 阻止自动喝药与团减；hold_apex=true 即使满 100 灵魂之声也留绝峰箭。
        var settingsCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.DotEnabled] = SettingValue.FromBool(true),
            [BardAiSettings.HoldApex] = SettingValue.FromBool(true),
        });

        ResolverResult gcd = ResolverResult.NoDecision;
        ResolverResult ogcd = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = false, AutoMitigationEnabled = false };
            gcd = entry.ResolveGcd(openFrame, settingsCtx, control);
            ogcd = entry.ResolveOgcd(openFrame, settingsCtx, control);

            // AutoMitigationEnabled=false 时自动团减返回 null。
            var req = new MitigationRequest(TargetId, 1001, frame.Header.SampledAtMs + 2_500);
            Assert.Null(BardDefensiveRules.SelectMitigation(openFrame, settingsCtx, req));
        }));

        Assert.NotEqual(BardActions.Of(BardAction.ApexArrow).Key, gcd.Intent.ActionKey);
        Assert.NotEqual(BardActions.PotionKey, ogcd.Intent.ActionKey);

        // 2. 手动触发 bard.potion 命令即使 AutoPotionEnabled=false 也应在下一帧使用爆发药。
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.Potion(frame, CommandContext(60f)));
        }));

        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = false };
            ogcd = entry.ResolveOgcd(openFrame, settingsCtx, control);
        }));
        Assert.Equal(BardActions.PotionKey, ogcd.Intent.ActionKey);

        // 3. 放开 hold_apex 与宿主 AutoMitigationEnabled/AutoPotionEnabled 后恢复正常行为。
        var enabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.DotEnabled] = SettingValue.FromBool(true),
            [BardAiSettings.HoldApex] = SettingValue.FromBool(false),
        });

        world.Advance(2_500);
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = true, AutoMitigationEnabled = true };
            gcd = entry.ResolveGcd(openFrame, enabledCtx, control);
            var req = new MitigationRequest(TargetId, 1001, frame.Header.SampledAtMs + 2_500);
            Assert.NotNull(BardDefensiveRules.SelectMitigation(openFrame, enabledCtx, req));
        }));
        Assert.Equal(BardActions.Of(BardAction.ApexArrow).Key, gcd.Intent.ActionKey);
    }

    [Fact]
    public void EmergencyCeasefireRestoreDefaultsCutSongAndDotModeCommandsWorkEndToEnd()
    {
        const ulong SecondaryId = 11;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(TargetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, TargetId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Primary"),
            new(new EntitySnapshot(SecondaryId, 2, CombatEntityCategory.Hostile, new Vector3(0, 0, 18), 1f, 0,
                false, false, null, null, true, true, false, null, 100, 100, 0, 0, null, IsDummy: true), "Secondary"),
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 8_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 2, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        world.DeclareRange(BardActionTable.BardDefaults);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 1. 强切下首歌：在放浪神有 2 层诗心时先泄完美音调，诗心清零后切至贤者的叙事谣。
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.CutSong(frame, CommandContext(60f)));
        }));
        var (_, ogcdFlush) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.PitchPerfect).Key, ogcdFlush.Intent.ActionKey);

        world.Advance(700);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 29_300, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));
        var (_, ogcdCut) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.MagesBallad).Key, ogcdCut.Intent.ActionKey);
        control.ClearSongCutRequest();

        // 2. set_dot_mode("single")：主目标正常上毒，主目标已挂满双毒时不再给第二目标上毒。
        world.Advance(100);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        Assert.True(publisher.TryPublish(frame =>
        {
            var singleCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["mode"] = TimelineValue.FromUtf8String("single"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetDotMode(frame, singleCtx));
        }));
        var (gcdSingle, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.BurstShot).Key, gcdSingle.Intent.ActionKey);

        // 切回 normal 模式后，第二目标重新获得狂风蚀箭。
        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            var normalCtx = CommandContext(60f, new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["mode"] = TimelineValue.FromUtf8String("normal"),
            });
            Assert.Equal(NamedCommandResult.Completed, commands.SetDotMode(frame, normalCtx));
        }));
        var (gcdNormal, _) = Evaluate(world, publisher, entry, control);
        Assert.Equal(BardActions.Of(BardAction.Stormbite).Key, gcdNormal.Intent.ActionKey);
        Assert.Equal(SecondaryId, gcdNormal.Intent.Target.Value);

        // 3. 紧急停火同时压制爆发与 DoT；restore_defaults 恢复 DoT 并清空抑制与禁用。
        world.SetStatuses([]);
        control.ApplySettings(burstDisabled: false, dotDisabled: false, bannedMask: 1UL << (int)BardAction.EmpyrealArrow);
        Assert.True(publisher.TryPublish(frame =>
        {
            var res = commands.EmergencyCeasefire(frame, CommandContext(20f));
            Assert.Equal(NamedCommandOutcome.SuppressBurst, res.Outcome);
        }));
        Assert.True(control.BurstBlocked);
        Assert.True(control.DotBlocked);

        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandResult.Completed, commands.RestoreDefaults(frame, CommandContext(20f)));
        }));
        Assert.False(control.BurstBlocked);
        Assert.False(control.DotBlocked);
        Assert.Equal(0UL, control.BannedActions);
        Assert.Equal(BardDotMode.Normal, control.EffectiveDotMode);
    }

    [Fact]
    public void BardDebugPanelSnapshotAndThreePopupUiMetadataAndLocAreConsistent()
    {
        var (world, publisher) = CreateCombatWorld();
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 18_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 19_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RagingStrikes, PlayerId, 12_500, 1),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 28_000, 2, 85,
                BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)));

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        Evaluate(world, publisher, entry, control);

        var panel = new BardDebugPanel(entry.Runtime, control);
        Assert.Equal("bard.debug", panel.PanelKey);
        Assert.Equal("ai.bard.debug.title", panel.TitleKey);
        Assert.True(panel.DefaultOpen);
        Assert.False(panel.DefaultPoppedOut);

        var snapshot = new PriorityDebugSnapshot(24);
        panel.BuildSnapshotForTest(new EchoPanelContext(), snapshot);

        Assert.Equal(2, snapshot.Bars.Count);
        Assert.Contains("28.0s", snapshot.Bars[0].OverlayText);
        Assert.Equal("85/100", snapshot.Bars[1].OverlayText);
        Assert.True(snapshot.Metrics.Count >= 5);
        Assert.True(snapshot.Metrics[0].Highlight); // Burst Active
        Assert.True(snapshot.TraceCount >= 1);

        var traceSwitch = Assert.Single(snapshot.Switches);
        Assert.True(traceSwitch.IsOn);
        traceSwitch.OnToggle(false);
        Assert.True(entry.Runtime.TraceCapturePaused);

        // 核实 Popup 1 / Popup 2 / Popup 3 UI 元数据完整性。
        var ui = BardAiSettings.Ui;
        var controlsPane = Assert.Single(ui.Panes, p => p.Key == BardAiSettings.OverlayPaneControls);
        var hotkeysPane = Assert.Single(ui.Panes, p => p.Key == BardAiSettings.OverlayPaneHotkeys);
        Assert.Equal(
            [
                BardAiSettings.DotEnabled,
                BardAiSettings.HoldApex,
            ],
            controlsPane.ItemKeys);
        Assert.Equal(8, hotkeysPane.ItemKeys.Count);
        Assert.All(controlsPane.ItemKeys, key =>
        {
            var ctrl = Assert.Single(ui.Controls, c => c.Key == key);
            Assert.False(string.IsNullOrWhiteSpace(ctrl.ShortLabelKey));
        });
        Assert.NotEmpty(ui.Changelog);
        Assert.All(ui.Controls.Concat(ui.Settings), item =>
        {
            Assert.False(string.IsNullOrWhiteSpace(item.SectionKey));
            Assert.False(string.IsNullOrWhiteSpace(item.DescriptionKey));
        });

        // 核实 zh-CN.json 与 en.json 100% 键对齐。
        var assembly = typeof(BardAiSettings).Assembly;
        using var zhStream = assembly.GetManifestResourceStream("BardAI.loc.zh-CN.json")!;
        using var enStream = assembly.GetManifestResourceStream("BardAI.loc.en.json")!;
        var zh = JsonSerializer.Deserialize<Dictionary<string, string>>(zhStream)!;
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(enStream)!;
        Assert.Equal(zh.Keys.OrderBy(static k => k, StringComparer.Ordinal), en.Keys.OrderBy(static k => k, StringComparer.Ordinal));
        Assert.DoesNotContain("ai.bard.short.auto_mitigation", zh.Keys);
        Assert.DoesNotContain("ai.bard.short.auto_potion", zh.Keys);
        Assert.DoesNotContain(ui.Settings, s => string.Equals(s.Key, BardAiSettings.BurstStartGcd, StringComparison.Ordinal));
    }

    [Fact]
    public void OpenerSettingUpdatesOpenerRagingDelayMsEvenWithDefaultSettings()
    {
        var (world, publisher) = CreateCombatWorld();
        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        // 模拟会话下发包含全部已声明设置默认值的上下文，此时切换 Opener 必须生效。
        var ctx2g = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.Opener] = SettingValue.FromOptionKey("2g100"),
            [BardAiSettings.IronJawsSafety] = SettingValue.FromFiniteDouble(2.0),
        });

        // 在 t=1000ms (< 2500ms) 且选择 2g100 时，OpenerRagingDelayMs=0ms 应允许直接开猛者。
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 1_000 });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 40_000, 0, 0,
                BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

        // 先测 4g100（OpenerRagingDelayMs=5000ms），在 t=1000ms 不应提前开猛者。
        var ctx4g = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.Opener] = SettingValue.FromOptionKey("4g100"),
        });
        ResolverResult ogcd4g = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd4g = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, ctx4g, control);
        }));
        Assert.NotEqual(BardActions.Of(BardAction.RagingStrikes).Key, ogcd4g.Intent.ActionKey);

        // 再测 2g100（OpenerRagingDelayMs=0ms），同一时间立刻开猛者。
        ResolverResult ogcd2g = ResolverResult.NoDecision;
        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            ogcd2g = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow() }, ctx2g, control);
        }));
        Assert.Equal(BardActions.Of(BardAction.RagingStrikes).Key, ogcd2g.Intent.ActionKey);
    }

    [Fact]
    public void UtilInterruptCommandFiresHeadGrazeOnInterruptibleTargetAndRejectsNonInterruptible()
    {
        var (world, publisher) = CreateCombatWorld();
        var castingEnemy = new EntitySnapshot(
            TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 15), 1f, 0,
            false, true, 1000, 2_000, true, true, false, true, 100_000, 100_000, 0, 0, null, IsDummy: false)
        {
            IsCastInterruptible = true,
        };
        world.SetEntities(new[]
        {
            new SimEntity(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new SimEntity(castingEnemy, "Caster"),
        });

        var entry = new BardAiRotationEntry();
        var frozen = entry.Create().Freeze();
        var interruptCmd = Assert.Single(frozen.Commands, c => c.Name == BardAiCommands.CommandInterrupt);
        Assert.NotNull(interruptCmd.Spec);
        Assert.Equal("utility", interruptCmd.Spec!.Category);

        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);

        // 自动打断统一归宿主共通技能管理，ACR 自身 oGCD 不再重复发出伤头；但 util.interrupt 命令仍可手动打断。
        var (_, ogcdDefault) = Evaluate(world, publisher, entry, control);
        Assert.NotEqual(BardActions.Of(BardAction.HeadGraze).Key, ogcdDefault.Intent.ActionKey);

        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            var cmdRes = commands.Interrupt(frame, CommandContext(0f));
            Assert.Equal(NamedCommandOutcome.Execute, cmdRes.Outcome);
            Assert.Equal(BardActions.Of(BardAction.HeadGraze).Key, cmdRes.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(TargetId), cmdRes.Intent.Target);
        }));

        // 光阴神命令默认选择可达可驱散队友或自身，并返回带 AllowIdleOgcd 的执行意图。
        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            var wardensRes = commands.WardensPaean(frame, CommandContext(0f));
            Assert.Equal(NamedCommandOutcome.Execute, wardensRes.Outcome);
            Assert.Equal(BardActions.Of(BardAction.WardensPaean).Key, wardensRes.Intent.ActionKey);
            Assert.True(wardensRes.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle);
        }));

        // 4. 不可打断或超出 25m 射程时 util.interrupt 拒绝执行。
        world.SetEntities(new[]
        {
            new SimEntity(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new SimEntity(castingEnemy with { IsCastInterruptible = false }, "Caster"),
        });
        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandOutcome.Rejected, commands.Interrupt(frame, CommandContext(0f)).Outcome);
        }));

        world.SetEntities(new[]
        {
            new SimEntity(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer"),
            new SimEntity(castingEnemy with { PositionYalms = new Vector3(0, 0, 30) }, "OutOfRangeCaster"),
        });
        world.Advance(100);
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.Equal(NamedCommandOutcome.Rejected, commands.Interrupt(frame, CommandContext(0f)).Outcome);
        }));
    }

    [Fact]
    public void DualPresetsAndRestorePresetAreDeclaredWithExpectedMutations()
    {
        var ui = BardAiSettings.Ui;

        var restore = Assert.Single(ui.Presets, p => p.Key == BardAiSettings.PresetRestore);
        Assert.Equal([BardAiSettings.MutDotOn, BardAiSettings.MutClearBan], restore.MutationKeys);

        var highEnd = Assert.Single(ui.Presets, p => p.Key == BardAiSettings.PresetHighEnd);
        var highEndValues = ApplyPresetMutations(ui, highEnd);
        Assert.True(highEndValues[BardAiSettings.DotEnabled].Bool);
        Assert.False(highEndValues[BardAiSettings.HoldApex].Bool);

        var dungeon = Assert.Single(ui.Presets, p => p.Key == BardAiSettings.PresetDungeon);
        var dungeonValues = ApplyPresetMutations(ui, dungeon);
        Assert.True(dungeonValues[BardAiSettings.DotEnabled].Bool);
        Assert.False(dungeonValues[BardAiSettings.HoldApex].Bool);
    }

    [Fact]
    public void BurstPotionRequiresSufficientWeaveRoomAndFiresWhenRoomOpens()
    {
        var (world, publisher) = CreateCombatWorld();
        world.Declare(BardActionTable.BardPotion);
        world.SetPotionItemId(BardActionTable.BardPotionItemId);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 18_000, 1),
        ]);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var commands = new BardAiCommands(control, host: null);
        var enabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.DotEnabled] = SettingValue.FromBool(true),
        });

        ResolverResult tightAuto = ResolverResult.NoDecision;
        ResolverResult tightManual = ResolverResult.NoDecision;
        ResolverResult openAuto = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var tightWindow = OpenWindow() with { GcdRemainingMs = 600 };
            tightAuto = entry.ResolveOgcd(frame with { ExecutionWindow = tightWindow, AutoPotionEnabled = true }, enabledCtx, control);

            Assert.Equal(NamedCommandResult.Completed, commands.Potion(frame, CommandContext(60f)));
            tightManual = entry.ResolveOgcd(frame with { ExecutionWindow = tightWindow, AutoPotionEnabled = true }, enabledCtx, control);

            var roomWindow = OpenWindow() with { GcdRemainingMs = 950 };
            openAuto = entry.ResolveOgcd(frame with { ExecutionWindow = roomWindow, AutoPotionEnabled = true }, enabledCtx, control);
        }));

        Assert.NotEqual(BardActions.PotionKey, tightAuto.Intent.ActionKey);
        Assert.NotEqual(BardActions.PotionKey, tightManual.Intent.ActionKey);
        Assert.Equal(ResolverOutcome.Execute, openAuto.Outcome);
        Assert.Equal(BardActions.PotionKey, openAuto.Intent.ActionKey);
    }

    [Fact]
    public void BurstPotionSkipsDungeonTrashAndShortRemainingOrDowntimeWindows()
    {
        var (world, publisher) = CreateCombatWorld();
        world.Declare(BardActionTable.BardPotion);
        world.SetPotionItemId(BardActionTable.BardPotionItemId);
        world.SetStatuses([
            new StatusSnapshot(TargetId, BardJobStatusIds.CausticBite, PlayerId, 30_000, 1),
            new StatusSnapshot(TargetId, BardJobStatusIds.Stormbite, PlayerId, 30_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.BattleVoice, PlayerId, 18_000, 1),
            new StatusSnapshot(PlayerId, BardJobStatusIds.RadiantFinale, PlayerId, 18_000, 1),
        ]);

        var enabledCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.DotEnabled] = SettingValue.FromBool(true),
        });

        static SimEntity PlayerEntity() => new(new EntitySnapshot(
            PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
            false, false, null, null, true, false, false, null, 100, 100, 10_000, 10_000, null), "SimPlayer");

        static SimEntity EnemyEntity(bool? isBoss, bool isDummy) => new(new EntitySnapshot(
            TargetId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 3), 1f, 0,
            false, false, null, null, true, true, false, true, 100, 100, 0, 0, null,
            IsDummy: isDummy)
        {
            IsBoss = isBoss,
        }, "Target");

        // 1. 普通四人本小怪（即使关闭 DungeonSaveBurst 且满血健康）禁止自动喝爆发药；同一副本切换为 Boss 后允许。
        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            CombatElapsedMs = 8_000,
            IsDungeon = true,
            InBossBattle = false,
            IsHighEndDuty = false,
        });
        world.SetEntities([PlayerEntity(), EnemyEntity(isBoss: false, isDummy: false)]);
        var trashResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
            trashResult = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = true }, enabledCtx, control)));
        Assert.NotEqual(BardActions.PotionKey, trashResult.Intent.ActionKey);

        world.Advance(100);
        world.SetEntities([PlayerEntity(), EnemyEntity(isBoss: null, isDummy: false)]);
        var nullBossTrashResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
            nullBossTrashResult = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = true }, enabledCtx, control)));
        Assert.NotEqual(BardActions.PotionKey, nullBossTrashResult.Intent.ActionKey);

        world.Advance(100);
        world.SetEncounter(world.Encounter with { InBossBattle = true });
        world.SetEntities([PlayerEntity(), EnemyEntity(isBoss: true, isDummy: false)]);
        var bossResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
            bossResult = entry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = true }, enabledCtx, control)));
        Assert.Equal(ResolverOutcome.Execute, bossResult.Outcome);
        Assert.Equal(BardActions.PotionKey, bossResult.Intent.ActionKey);

        // 2. 战斗剩余时间 <= 15s 或距离停手 <= 15s（时间轴 / WorldHints）时禁止自动喝爆发药。
        world.Advance(100);
        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            CombatElapsedMs = 8_000,
            IsDungeon = false,
            InBossBattle = false,
            IsHighEndDuty = true,
        });
        world.SetEntities([PlayerEntity(), EnemyEntity(isBoss: false, isDummy: true)]);

        var shortFightEntry = new BardAiRotationEntry();
        shortFightEntry.Timeline.Refresh(new StaticTimeline(new TimelineSchedule(
            lengthMs: 20_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [])));
        var shortFightResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
            shortFightResult = shortFightEntry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = true }, enabledCtx, new BardControl())));
        Assert.NotEqual(BardActions.PotionKey, shortFightResult.Intent.ActionKey);

        world.Advance(100);
        var shortDowntimeEntry = new BardAiRotationEntry();
        shortDowntimeEntry.Timeline.Refresh(new StaticTimeline(new TimelineSchedule(
            lengthMs: 120_000,
            segments: [new TimelineSegment(20_000, 30_000, TimelineWindowFlags.Untargetable)],
            dotBlacklist: [],
            targets: [],
            burstWindows: [])));
        var shortDowntimeResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
            shortDowntimeResult = shortDowntimeEntry.ResolveOgcd(frame with { ExecutionWindow = OpenWindow(), AutoPotionEnabled = true }, enabledCtx, new BardControl())));
        Assert.NotEqual(BardActions.PotionKey, shortDowntimeResult.Intent.ActionKey);

        world.Advance(100);
        var hintEntry = new BardAiRotationEntry();
        var hintShortResult = ResolverResult.NoDecision;
        var hintOpenResult = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            hintShortResult = hintEntry.ResolveOgcd(
                frame with
                {
                    ExecutionWindow = OpenWindow(),
                    AutoPotionEnabled = true,
                    WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 12_000 },
                },
                enabledCtx,
                new BardControl());
            hintOpenResult = hintEntry.ResolveOgcd(
                frame with
                {
                    ExecutionWindow = OpenWindow(),
                    AutoPotionEnabled = true,
                    WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 30_000 },
                },
                enabledCtx,
                new BardControl());
        }));
        Assert.NotEqual(BardActions.PotionKey, hintShortResult.Intent.ActionKey);
        Assert.Equal(ResolverOutcome.Execute, hintOpenResult.Outcome);
        Assert.Equal(BardActions.PotionKey, hintOpenResult.Intent.ActionKey);
    }

    private sealed class StaticTimeline(TimelineSchedule schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    private static Dictionary<string, SettingValue> ApplyPresetMutations(RotationUi ui, NamedSettingPreset preset)
    {
        var result = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        foreach (var mutKey in preset.MutationKeys)
        {
            var mut = Assert.Single(ui.Mutations, m => m.Key == mutKey);
            result[mut.SettingKey] = mut.Value;
        }

        return result;
    }

    private static NamedCommandContext CommandContext(float lockSeconds, IReadOnlyDictionary<string, TimelineValue>? arguments = null) =>
        new(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            [BardAiSettings.LockSeconds] = SettingValue.FromFiniteDouble(lockSeconds),
        },
        arguments: arguments);

    private sealed class EchoPanelContext : IAcrPanelContext
    {
        public bool IsPoppedOut => false;
        public string Resolve(string textId) => textId;
        public string Resolve(string textId, params object?[] args) => string.Format(textId, args);
    }
}
