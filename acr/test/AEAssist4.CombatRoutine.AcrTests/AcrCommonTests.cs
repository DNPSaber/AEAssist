using AEAssist4.Jobs;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Bard;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.BlueMage;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.RedMage;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.Viper;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证公共查询原语 <c>AEAssist4.ACR.Common</c> 与规则评估行为。</summary>
public sealed class AcrCommonTests
{
    private const ulong PlayerId = 1;
    private const ulong TargetId = 10;

    [Theory]
    [InlineData(JobId.Machinist, false, false, false, 90, null, true, 90)]
    [InlineData(JobId.Machinist, null, null, false, 100, null, true, 100)]
    [InlineData(JobId.Machinist, false, false, true, 100, (byte)70, true, 70)]
    [InlineData(JobId.Bard, false, false, false, 100, null, false, 100)]
    [InlineData(JobId.Machinist, true, false, false, 100, null, false, 100)]
    [InlineData(JobId.Machinist, false, true, false, 100, null, false, 100)]
    [InlineData(JobId.Machinist, false, false, false, 0, null, false, 0)]
    public void RoutineGuardValidatesJobAlivePvpAndSyncedLevel(
        JobId job,
        bool? isDead,
        bool? isPvp,
        bool isSynced,
        byte playerLevel,
        byte? syncedLevel,
        bool expectedActive,
        byte expectedLevel)
    {
        var frame = BaseFrame() with
        {
            Player = BasePlayer(job, playerLevel, isDead),
            Encounter = BaseEncounter(isPvp, isSynced, syncedLevel),
        };

        var active = RoutineGuard.TryActiveLevel(frame, JobId.Machinist, 1, 100, out var level);

        Assert.Equal(expectedActive, active);
        Assert.Equal(expectedLevel, level);
    }

    [Fact]
    public void ActionReadyQueryEnforcesAoeDisabledReplacementAndNativeTarget()
    {
        var aoeEntry = new ActionCatalogEntry(new("aoe"), ActionKind.Gcd, 100, ActionTargetCompatibility.Hostile, RequiresReplacementResolution: false)
        {
            IsOffensiveAoe = true,
        };
        var state = new ActionStateSnapshot(
            aoeEntry.Key, Availability.Available, 100, 100, true, true, 2_500, 0, 1, 1, 0, 0, 600, 0, 25, ActionTargetCompatibility.Hostile)
        {
            NativeAcceptedTargetObjectId = TargetId,
        };

        var enabledFrame = BaseFrame() with { ActionStates = new[] { state }, AoeDisabled = false };
        var disabledFrame = enabledFrame with { AoeDisabled = true };

        Assert.True(ActionReadyQuery.IsReady(enabledFrame, aoeEntry));
        Assert.False(ActionReadyQuery.IsReady(disabledFrame, aoeEntry));
        Assert.True(ActionReadyQuery.TryReadyResolved(state, aoeEntry, aoeDisabled: false, out var resolvedId));
        Assert.Equal(100u, resolvedId);
        Assert.True(ActionReadyQuery.AcceptsNativeTarget(state, TargetId));
        Assert.False(ActionReadyQuery.AcceptsNativeTarget(state, TargetId + 1));
    }

    [Fact]
    public void ExactActionIdGuardPreservesNormalAndReplacementReadiness()
    {
        const uint canonical = 100;
        const uint adjusted = 200;
        var normal = new ActionCatalogEntry(new("hit"), ActionKind.Gcd, canonical, ActionTargetCompatibility.Hostile, false);
        var exact = normal with { RequiresExactActionId = true };
        var replaceable = normal with { RequiresReplacementResolution = true };
        var state = new ActionStateSnapshot(
            normal.Key, Availability.Available, canonical, adjusted, true, true, 2_500, 0, 1, 1, 0, 0, 600, 0, 25,
            ActionTargetCompatibility.Hostile) { IsOffCooldown = true, IsResourceSufficient = true };
        var frame = BaseFrame() with { ActionStates = new[] { state } };
        var queuedFrame = frame with { ActionStates = new[] { state with { IsUsable = false } } };

        Assert.False(ActionReadyQuery.TryReadyResolved(state, exact, false, out _));
        Assert.False(ActionReadyQuery.TryReadyByResolved(state, exact, 0, false, out _));
        Assert.False(ActionReadyQuery.IsReady(frame, exact));
        Assert.False(ActionReadyQuery.IsOffCooldownForCommand(queuedFrame, exact));

        Assert.True(ActionReadyQuery.TryReadyResolved(state, normal, false, out var normalId));
        Assert.Equal(adjusted, normalId);
        Assert.True(ActionReadyQuery.TryReadyByResolved(state, normal, 0, false, out _));
        Assert.False(ActionReadyQuery.IsReady(frame, normal));
        Assert.False(ActionReadyQuery.IsOffCooldownForCommand(queuedFrame, normal));

        Assert.True(ActionReadyQuery.IsReady(frame, replaceable));
        Assert.True(ActionReadyQuery.IsOffCooldownForCommand(queuedFrame, replaceable));

        var canonicalState = state with { ResolvedId = canonical };
        Assert.True(ActionReadyQuery.TryReadyByResolved(canonicalState, exact, 0, false, out var exactId));
        Assert.Equal(canonical, exactId);
        Assert.True(ActionReadyQuery.IsReady(frame with { ActionStates = new[] { canonicalState } }, exact));
        Assert.True(ActionReadyQuery.IsOffCooldownForCommand(
            queuedFrame with { ActionStates = new[] { canonicalState with { IsUsable = false } } }, exact));
    }

    [Fact]
    public void DamageDashRangeGuardHonorsHostLimit()
    {
        var unlimited = default(CombatFrame);
        Assert.True(DamageDashRangeGuard.Allows(unlimited, 20f));

        var limited = unlimited with { DamageDashMaxRangeYalms = 3f };
        Assert.True(DamageDashRangeGuard.Allows(limited, 2.5f));
        Assert.False(DamageDashRangeGuard.Allows(limited, 3.1f));
        Assert.True(DamageDashRangeGuard.Allows(limited, null));

        var zero = unlimited with { DamageDashMaxRangeYalms = 0f };
        Assert.True(DamageDashRangeGuard.Allows(zero, 20f));
    }

    [Fact]
    public void TargetQueryFallsBackToNativeAcceptedFriendlyTarget()
    {
        var friendlyTarget = HostileEntity(TargetId, new(0, 0, 5)) with
        {
            Category = CombatEntityCategory.Friendly,
            IsHostile = false,
        };
        var actionKey = new ActionCatalogKey("test-attack");
        var acceptedAction = new ActionStateSnapshot(
            actionKey, Availability.Available, 1, 1, true, true, 2_500, 0, 1, 1, 0, 0, 600, 0, 25, ActionTargetCompatibility.Hostile)
        {
            NativeAcceptedTargetObjectId = TargetId,
        };

        var withoutNative = BaseFrame() with
        {
            CurrentTarget = new(TargetId),
            Entities = new[] { friendlyTarget },
            ActionStates = Array.Empty<ActionStateSnapshot>(),
        };
        Assert.False(TargetQuery.TryAttackTarget(withoutNative, out _, out _, 25f));

        var withNative = withoutNative with { ActionStates = new[] { acceptedAction } };
        Assert.True(TargetQuery.TryAttackTarget(withNative, out var resolvedTarget, out var nativeId, 25f));
        Assert.Equal(TargetId, resolvedTarget.ObjectId);
        Assert.Equal(TargetId, nativeId);
    }

    [Fact]
    public void InvincibleCasterRemainsAvailableForInterruptsAndMitigation()
    {
        var caster = HostileEntity(TargetId, new(0, 0, 2)) with
        {
            IsInvincible = true,
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9001,
            CastRemainingMs = 2_000,
        };
        var interject = PaladinActions.Interject;
        var tank = BaseFrame() with
        {
            Player = BasePlayer(JobId.Paladin, 100, isDead: false),
            CurrentTarget = new(TargetId),
            Entities = new[] { caster },
            ActionStates = new[] { ReadyState(interject, interject.CanonicalId) },
        };
        var target = ActionTarget.ForObjectId(TargetId);
        Assert.False(TargetQuery.TryAttackTarget(tank, out _, out _));
        Assert.True(TankMitigationQuery.CanReprisalHit(tank, casterObjectId: 0));
        Assert.True(TankMitigationQuery.HasEnemyInReach(tank));
        var interrupt = InterruptQuery.TryInterrupt(tank, interject, maxRangeYalms: 3f);
        Assert.Equal(target, interrupt?.Intent.Target);
        Assert.True(interrupt?.Intent.AllowInvincibleTarget);

        var feint = ReaperActions.Feint;
        var melee = tank with
        {
            Player = BasePlayer(JobId.Reaper, 100, isDead: false),
            ActionStates = new[] { ReadyState(feint, feint.CanonicalId) },
        };
        var request = new MitigationRequest(TargetId, 9001, 3_000);
        Assert.True(MeleeMitigationQuery.TrySelectFeint(melee, request, feint,
            ReaperJobFacts.FeintRange, ReaperJobFacts.FeintStatus, out var mitigation));
        Assert.Equal(target, mitigation.Target);
        var command = MeleeMitigationQuery.TryExecuteFeintCommand(melee, feint, ReaperJobFacts.FeintRange);
        Assert.Equal(NamedCommandOutcome.Execute, command.Outcome);
        Assert.Equal(target, command.Intent.Target);
    }

    [Fact]
    public void CircleCountsEnemiesWithoutUsingDirectTargetAdmission()
    {
        var admittedEnemy = HostileEntity(20, new(0, 0, 3));
        var blockedEnemy = HostileEntity(21, new(0, 0, 4));
        var unlistedEnemy = HostileEntity(22, new(0, 0, 4));
        var farEnemy = HostileEntity(23, new(0, 0, 20));
        var circleFrame = BaseFrame() with
        {
            Header = new(1_000, 1, 1),
            CurrentTarget = new(20),
            Entities = new[] { admittedEnemy, blockedEnemy, unlistedEnemy, farEnemy,
                HostileEntity(24, Vector3.Zero) with { IsDead = true },
                HostileEntity(25, Vector3.Zero) with { IsTargetable = false },
                HostileEntity(26, Vector3.Zero) with { IsInvincible = true } },
            EnemyList = new EnemyListSnapshot(Availability.Available, new[]
            {
                new EnemyListEntry(20, 100),
                new EnemyListEntry(21, 90),
                new EnemyListEntry(23, 80),
            }),
            BlockedTargets = new[] { new BlockedTarget(21, 5_000) },
        };

        Assert.Equal(TargetAdmission.Blocked, TargetSelection.Admit(circleFrame, blockedEnemy.ObjectId));
        Assert.Equal(TargetAdmission.NotListed, TargetSelection.Admit(circleFrame, unlistedEnemy.ObjectId));
        Assert.Equal(3, TargetQuery.CountHostileInCircle(circleFrame.Entities.Span, Vector3.Zero, 8f));
    }

    [Fact]
    public void PartyQueryRejectsBlockedAlliesUntilBlockExpires()
    {
        var ally = new PartyMemberSnapshot(2, 20, JobId.Paladin, 100, 50_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(10, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        };

        var blockedFrame = BaseFrame() with
        {
            Header = new(1_000, 1, 1),
            BlockedTargets = new[] { new BlockedTarget(20, 2_000) },
        };
        var expiredBlockFrame = blockedFrame with { Header = new(2_500, 1, 1) };

        Assert.False(PartyQuery.IsAllyReachable(blockedFrame, ally, 25f));
        Assert.True(PartyQuery.IsAllyReachable(expiredBlockFrame, ally, 25f));
        Assert.False(PartyQuery.IsAllyReachable(expiredBlockFrame, ally, 5f));
    }

    [Fact]
    public void RaidBuffQueryDistinguishesOwnAndTeammateBuffsAndChecksBufferJobs()
    {
        var frame = BaseFrame() with
        {
            Party = new[]
            {
                new PartyMemberSnapshot(2, 20, JobId.Dragoon, 100, 100, 100, 10_000, 10_000, false),
            },
            Statuses = new[]
            {
                new StatusSnapshot(PlayerId, 141, PlayerId, 15_000, 1),
                new StatusSnapshot(PlayerId, 786, 20, 12_000, 1),
                new StatusSnapshot(TargetId, 3849, 21, 18_000, 1),
            },
        };

        Assert.True(RaidBuffQuery.HasPartyBuffer(frame));
        Assert.Equal(18_000, RaidBuffQuery.ActiveRemainingMs(frame, TargetId, excludePlayerSource: false));
        Assert.Equal(18_000, RaidBuffQuery.ActiveRemainingMs(frame, TargetId, excludePlayerSource: true));
        Assert.Equal(12_000, RaidBuffQuery.ActiveRemainingMs(frame, null, excludePlayerSource: true));
        Assert.Equal(15_000, RaidBuffQuery.ActiveRemainingMs(frame, null, excludePlayerSource: false));

        var onlySelfBuff = frame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 141, PlayerId, 15_000, 1) },
        };
        Assert.Equal(0, RaidBuffQuery.ActiveRemainingMs(onlySelfBuff, TargetId, excludePlayerSource: true));
    }

    [Fact]
    public void RangedMitigationQueryRejectsExpiredImpactAndDetectsMutuallyExclusiveStatuses()
    {
        var frame = BaseFrame() with
        {
            Header = new(5_000, 1, 1),
            Statuses = new[] { new StatusSnapshot(PlayerId, RangedMitigationQuery.ShieldSambaStatus, 22, 8_000, 1) },
        };

        Assert.False(RangedMitigationQuery.TryTimeToImpactMs(frame, new MitigationRequest(TargetId, 1, 5_000), out _));
        Assert.False(RangedMitigationQuery.TryTimeToImpactMs(frame, new MitigationRequest(TargetId, 1, 4_500), out _));
        Assert.True(RangedMitigationQuery.TryTimeToImpactMs(frame, new MitigationRequest(TargetId, 1, 8_000), out var remaining));
        Assert.Equal(3_000, remaining);
        Assert.True(RangedMitigationQuery.IsCoveredByRangedPartyMitigation(frame, remaining));
        Assert.False(RangedMitigationQuery.IsCoveredByRangedPartyMitigation(frame, 9_000));

        var indefiniteFrame = BaseFrame() with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, RangedMitigationQuery.TroubadourStatus, 22, null, 1) },
        };
        Assert.True(RangedMitigationQuery.IsStatusCoveringImpact(indefiniteFrame, PlayerId, RangedMitigationQuery.TroubadourStatus, 10_000));
        Assert.True(RangedMitigationQuery.IsCoveredByRangedPartyMitigation(indefiniteFrame, 10_000));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(null, true)]
    public void BardRotationBlocksPvpAndAllowsNonPvpOrUnknown(bool? isPvp, bool expectsDecision)
    {
        var entry = new BardAiRotationEntry();
        var control = new BardControl();

        var harness = new HeadlessCombatHarness { NowMs = 3_000 };
        harness.Player = harness.Player!.Value with { JobId = JobId.Bard, Level = 100 };
        harness.Encounter = harness.Encounter with { IsPvp = isPvp };
        harness.ConfigureActions([.. BardActions.Catalog.Entries.Select(e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);
        harness.Entities.Clear();
        harness.Entities.Add(HostileEntity(TargetId, new(0, 0, 5)));
        harness.CurrentTarget = new CurrentTargetSnapshot(TargetId);

        ICombatFrame captured = null!;
        Assert.True(harness.Publish(frame =>
        {
            captured = frame with
            {
                ExecutionWindow = OpenWindow(),
            };
        }));

        var gcd = entry.ResolveGcd(captured, context: null, control);
        var ogcd = entry.ResolveOgcd(captured, context: null, control);

        if (expectsDecision)
        {
            Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        }
        else
        {
            Assert.Equal(ResolverOutcome.NoDecision, gcd.Outcome);
            Assert.Equal(ResolverOutcome.NoDecision, ogcd.Outcome);
        }
    }

    [Fact]
    public void BardMitigationIgnoresExpiredImpactAndRaidBuffQueryDistinguishesTeammateBuff()
    {
        var troubadourKey = BardActions.Of(BardAction.Troubadour).Key;
        var expiredFrame = BaseFrame() with
        {
            Header = new(5_000, 1, 1),
            Player = BasePlayer(JobId.Bard, 100, isDead: false),
            ActionStates = new[]
            {
                new ActionStateSnapshot(
                    troubadourKey, Availability.Available, 7405, 7405, true, true, 90_000, 0, 1, 1, 0, 0, 600, 0, 0, ActionTargetCompatibility.Self),
            },
        };

        var expiredResult = BardAiCommands.SelectMitigation(expiredFrame, new ResolverContext(1, default), new MitigationRequest(TargetId, 1, 5_000));
        Assert.Null(expiredResult);

        var offPhaseOwnBuff = expiredFrame with
        {
            Header = new(40_000, 1, 1),
            CurrentTarget = new(TargetId),
            Statuses = new[] { new StatusSnapshot(PlayerId, 141, PlayerId, 15_000, 1) },
            Encounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with { InCombat = true },
        };
        Assert.Equal(0, RaidBuffQuery.ActiveRemainingMs(offPhaseOwnBuff, TargetId, excludePlayerSource: true));

        var offPhaseTeammateBuff = offPhaseOwnBuff with
        {
            Header = new(41_000, 1, 1),
            Statuses = new[] { new StatusSnapshot(PlayerId, 786, 20, 15_000, 1) },
        };
        Assert.Equal(15_000, RaidBuffQuery.ActiveRemainingMs(offPhaseTeammateBuff, TargetId, excludePlayerSource: true));
    }

    [Fact]
    public void PriorityChainEvaluatesTopToBottomWithRefStructContextAndZeroHeapAllocation()
    {
        PriorityRule<RefStructProbeContext>[] rules =
        [
            new("first.stop", static (in RefStructProbeContext c) => c.Block ? ResolverResult.StopLane : ResolverResult.NoDecision),
            new("second.match", static (in RefStructProbeContext c) => c.Threshold >= 10 ? IntentBuild.Gcd(new("high")) : ResolverResult.NoDecision),
            new("third.fallback", static (in RefStructProbeContext _) => IntentBuild.Gcd(new("fallback"))),
        ];

        // 1. 首条命中 StopLane 立即截断后续规则。
        var stopped = new RefStructProbeContext(Block: true, Threshold: 20);
        var stopResult = PriorityChain.Evaluate<RefStructProbeContext>(rules, in stopped, out var stopRuleId);
        Assert.Equal(ResolverOutcome.StopLane, stopResult.Outcome);
        Assert.Equal("first.stop", stopRuleId);

        // 2. 首条 NoDecision，第二条命中胜出，不继续第三条。
        var high = new RefStructProbeContext(Block: false, Threshold: 15);
        var highResult = PriorityChain.Evaluate<RefStructProbeContext>(rules, in high, out var highRuleId);
        Assert.Equal(ResolverOutcome.Execute, highResult.Outcome);
        Assert.Equal("second.match", highRuleId);
        Assert.Equal("high", highResult.Intent.ActionKey.Value);

        // 3. 空链返回 NoDecision 且 ruleId 为 null。
        var emptyResult = PriorityChain.Evaluate<RefStructProbeContext>(ReadOnlySpan<PriorityRule<RefStructProbeContext>>.Empty, in high, out var emptyRuleId);
        Assert.Equal(ResolverOutcome.NoDecision, emptyResult.Outcome);
        Assert.Null(emptyRuleId);

        // 4. 稳态零堆分配验证。
        for (var w = 0; w < 32; w++)
            PriorityChain.Evaluate<RefStructProbeContext>(rules, in high, out _);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 256; i++)
            PriorityChain.Evaluate<RefStructProbeContext>(rules, in high, out _);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void DecisionTraceRingPreservesChronologicalOrderWrapAroundAndZeroAllocation()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DecisionTraceRing(0));

        var ring = new DecisionTraceRing(capacity: 3);
        Assert.Equal(3, ring.Capacity);
        Assert.Equal(0, ring.Count);
        Assert.False(ring.TryGetLatest(out _));

        ring.Record(100, ResolverLane.Gcd, "r1", new("a1"));
        ring.Record(200, ResolverLane.Ogcd, "r2", new("a2"));
        ring.Record(300, ResolverLane.Gcd, "r3", new("a3"));
        ring.Record(400, ResolverLane.Ogcd, "r4", new("a4"));

        Assert.Equal(3, ring.Count);
        Assert.True(ring.TryGetLatest(out var latest));
        Assert.Equal(new DecisionTraceEntry(400, ResolverLane.Ogcd, "r4", new("a4")), latest);

        Span<DecisionTraceEntry> fullCopy = new DecisionTraceEntry[4];
        var copied = ring.CopyTo(fullCopy);
        Assert.Equal(3, copied);
        Assert.Equal("r2", fullCopy[0].RuleId);
        Assert.Equal("r3", fullCopy[1].RuleId);
        Assert.Equal("r4", fullCopy[2].RuleId);

        // 较短目标 span 取最新若干条且仍按从旧到新排序。
        Span<DecisionTraceEntry> tailCopy = new DecisionTraceEntry[2];
        Assert.Equal(2, ring.CopyTo(tailCopy));
        Assert.Equal("r3", tailCopy[0].RuleId);
        Assert.Equal("r4", tailCopy[1].RuleId);

        // 零堆分配验证。
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 256; i++)
            ring.Record(500 + i, ResolverLane.Gcd, "r-hot", new("burst-shot"));
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        ring.Clear();
        Assert.Equal(0, ring.Count);
        Assert.False(ring.TryGetLatest(out _));
    }

    [Fact]
    public void AcrStandardUiBuilderBuildsDefaultPanesAndPreservesExplicitPanes()
    {
        var ui = new AcrStandardUiBuilder()
            .AddToggle("dot", "ai.dot", "ai.dot.short", defaultValue: true, sectionKey: "sec.combat", descriptionKey: "ai.dot.hint")
            .AddToggle("internal-only", "ai.internal", null, defaultValue: false, includeInOverlay: false)
            .AddSelectSetting("opener", "ai.opener", "3g", [new UiOption("2g", "op.2g"), new UiOption("3g", "op.3g")])
            .AddSliderSetting("safety", "ai.safety", 2.0, 0.0, 5.0, 0.5)
            .AddButton("clear", "ai.clear", new Binding(BindingKind.Mutation, "mut.dot.off"))
            .AddHotkey("hk.dot", "ai.hk.dot", new HotkeyChord(VirtualKeys.VK_G, Control: true), new Binding(BindingKind.Mutation, "mut.dot.off"))
            .AddMutation("mut.dot.off", "dot", SettingValue.FromBool(false))
            .AddPreset("preset.safe", "mut.dot.off")
            .AddChangelog("1.2.0", "2026-12-11", "chg.title", "chg.item1", "chg.item2")
            .Build();

        Assert.Equal(3, ui.Controls.Count);
        Assert.Equal("ai.dot.short", ui.Controls[0].ShortLabelKey);
        Assert.Equal(2, ui.Settings.Count);
        Assert.Single(ui.Hotkeys);
        Assert.Single(ui.Mutations);
        Assert.Single(ui.Presets);
        var log = Assert.Single(ui.Changelog);
        Assert.Equal("1.2.0", log.Version);
        Assert.Equal(2, log.ItemKeys.Count);

        Assert.Equal(2, ui.Panes.Count);
        Assert.Equal(["dot"], ui.Panes[0].ItemKeys);
        Assert.Equal(["dot"], ui.Panes[0].DefaultHiddenKeys);
        Assert.Equal(["hk.dot"], ui.Panes[1].ItemKeys);
        Assert.Empty(ui.Panes[1].DefaultHiddenKeys);

        // 显式指定 defaultHidden: false 时不写入 DefaultHiddenKeys。
        var visibleToggleUi = new AcrStandardUiBuilder()
            .AddToggle("dot", "ai.dot", "ai.dot.short", defaultValue: true, defaultHidden: false)
            .Build();
        Assert.Empty(visibleToggleUi.Panes[0].DefaultHiddenKeys);

        // 显式声明窗格时必须原样保留，不自动覆盖。
        var customPane = new OverlayPane("custom.pane", "custom.title", OverlayPaneKind.Controls, ["dot"], DefaultPerRow: 2);
        var explicitUi = new AcrStandardUiBuilder()
            .AddToggle("dot", "ai.dot", "ai.dot.short", defaultValue: true)
            .AddOverlayPane(customPane)
            .Build();
        var preserved = Assert.Single(explicitUi.Panes);
        Assert.Equal("custom.pane", preserved.Key);
        Assert.Equal(2, preserved.DefaultPerRow);
    }

    [Fact]
    public void MeleeEngagementTrackerHandlesMicroDisengageApproachCastTailDowntimeAndToggle()
    {
        var tracker = new MeleeEngagementTracker();
        static CombatFrame MakeFrame(long nowMs, float playerZ, bool moving = true, bool bossCasting = false, long castRemMs = 0, long? downtimeMs = null)
        {
            var player = new PlayerSnapshot(1, JobId.Dragoon, 100, new System.Numerics.Vector3(0, 0, playerZ), 0, 100, 100, 10000, 10000, moving)
            {
                HitboxRadiusYalms = 0.5f,
            };
            var boss = new EntitySnapshot(2, 100, CombatEntityCategory.Hostile, System.Numerics.Vector3.Zero, 1.0f, 0, false, bossCasting, bossCasting ? 99u : 0u, bossCasting ? castRemMs : 0, true, true, false, true, 1000, 1000, 0, 0, 1);
            var hints = downtimeMs is { } dt ? new WorldHints { IsAvailable = true, NextDowntimeInMs = dt } : default;
            return new CombatFrame(
                new CombatFrameHeader(nowMs, 1, 1),
                player,
                new CurrentTargetSnapshot(2),
                default,
                new[] { boss },
                default,
                null,
                default,
                new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 0, false, false, false, 100),
                default,
                default,
                default,
                default,
                default,
                default)
            {
                WorldHints = hints,
            };
        }

        // ① 6y 站桩无贴身前史：第 1 帧立即放行（保障 ranged6y 离线审计 100% Uptime）。
        var farStart = MakeFrame(1000, 7.0f, moving: false);
        tracker.Observe(farStart, farStart.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(farStart, farStart.Entities.Span[0], 6.0f, long.MaxValue, true));

        // ② 贴身后微退到 4.0y：450ms 内憋刀，满 450ms 后放行。
        tracker.Reset();
        var melee = MakeFrame(1000, 3.0f, moving: false);
        tracker.Observe(melee, melee.Entities.Span[0], 3.0f);
        var stepOut = MakeFrame(1100, 5.0f, moving: false); // dist = 4.0y (gap = 1.0y)
        tracker.Observe(stepOut, stepOut.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(stepOut, stepOut.Entities.Span[0], 4.0f, long.MaxValue, true));
        var holdWait = MakeFrame(1400, 5.0f, moving: false);
        tracker.Observe(holdWait, holdWait.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(holdWait, holdWait.Entities.Span[0], 4.0f, long.MaxValue, true));
        var timedOut = MakeFrame(1550, 5.0f, moving: false);
        tracker.Observe(timedOut, timedOut.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(timedOut, timedOut.Entities.Span[0], 4.0f, long.MaxValue, true));

        // ③ 目标读条尾段 <= 800ms：顺延憋刀窗口到 castRemMs + 250ms。
        var castTail = MakeFrame(1600, 5.0f, moving: false, bossCasting: true, castRemMs: 600);
        tracker.Observe(castTail, castTail.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(castTail, castTail.Entities.Span[0], 4.0f, long.MaxValue, true));

        // ④ 即将上天/停手 <= 2000ms：无条件立即放行。
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(castTail, castTail.Entities.Span[0], 4.0f, 1_500, true));

        // ⑤ 玩家关闭开关：全程拦截。
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(timedOut, timedOut.Entities.Span[0], 6.0f, 1_000, false));

        // ⑥ 从 7.0y 以 > 5y/s 高速冲向近战圈（ETA <= 0.80s）：憋住飞镖与超距 AoE 回退。
        tracker.Reset();
        var run0 = MakeFrame(2000, 8.0f, moving: true); // dist = 7.0y
        var run1 = MakeFrame(2100, 7.2f, moving: true); // dist = 6.2y (delta = 0.8y / 0.1s = 8 y/s)
        var run2 = MakeFrame(2200, 6.4f, moving: true); // dist = 5.4y, gap = 2.4y, eta ~= 0.3s
        tracker.Observe(run0, run0.Entities.Span[0], 3.0f);
        tracker.Observe(run1, run1.Entities.Span[0], 3.0f);
        tracker.Observe(run2, run2.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(run2, run2.Entities.Span[0], 5.4f, long.MaxValue, true));
        Assert.True(tracker.Snapshot.IsApproachingMeleeSoon(run2.Entities.Span[0], 5.4f, 3.0f));

        // ⑦ 停步站桩后（无继续接近）不再判定为临近入圈；首帧无前史静止同样为 false。
        var stationary = MakeFrame(2350, 6.4f, moving: false);
        tracker.Observe(stationary, stationary.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.IsApproachingMeleeSoon(stationary.Entities.Span[0], 5.4f, 3.0f));
        tracker.Reset();
        tracker.Observe(farStart, farStart.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.IsApproachingMeleeSoon(farStart.Entities.Span[0], 6.0f, 3.0f));
    }

    [Fact]
    public void PriorityDebugSnapshotCapturesTraceZeroAllocation()
    {
        var ring = new DecisionTraceRing(capacity: 8);
        ring.Record(100, ResolverLane.Gcd, "gcd-1", new("burst-shot"));
        ring.Record(200, ResolverLane.Ogcd, "ogcd-1", new("bloodletter"));

        var snapshot = new PriorityDebugSnapshot(traceCapacity: 4);
        snapshot.Metrics.Add(new MetricEntry("Song", "Wanderer", Highlight: true));
        snapshot.Bars.Add(new ProgressEntry("SoulVoice", 0.8f, "80/100"));
        snapshot.Switches.Add(new DebugSwitchEntry("dot", "DoT", true, _ => { }));
        Assert.Equal(2, snapshot.CaptureTrace(ring));
        Assert.Equal("gcd-1", snapshot.Traces[0].RuleId);
        Assert.Equal("ogcd-1", snapshot.Traces[1].RuleId);

        // 预热后稳态零堆分配读取验证。
        for (var i = 0; i < 16; i++)
            snapshot.CaptureTrace(ring);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 128; i++)
            snapshot.CaptureTrace(ring);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        snapshot.Clear();
        Assert.Empty(snapshot.Metrics);
        Assert.Empty(snapshot.Bars);
        Assert.Empty(snapshot.Switches);
        Assert.Equal(0, snapshot.TraceCount);
    }

    private readonly ref struct RefStructProbeContext(bool Block, int Threshold)
    {
        public bool Block { get; } = Block;
        public int Threshold { get; } = Threshold;
    }

    [Fact]
    public void MachinistInvalidRobotBatteryFallsBackToAutomaticModeWithoutThrowing()
    {
        WithLoadedPackage("MachinistAI", "ai.mch", (_, rotation) =>
        {
            var ogcdReg = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Ogcd);
            var ogcd = rotation.ResolverHandlers[ogcdReg.Key];
            var robotEntry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == MachinistJobFacts.RookAutoturret);
            var splitEntry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == MachinistJobFacts.SplitShot);

            var baseFrame = BaseFrame() with
            {
                Header = new(2_000, 1, 1),
                Player = BasePlayer(JobId.Machinist, 100, isDead: false) with { Combo = new ComboSnapshot(0, 0) },
                CurrentTarget = new(TargetId),
                Entities = new[] { HostileEntity(TargetId, new(0, 0, 5)) },
                ExecutionWindow = OpenWindow(),
                ActionStates = new[]
                {
                    ReadyState(robotEntry, MachinistJobFacts.AutomatonQueen),
                    ReadyState(splitEntry, MachinistJobFacts.HeatedSplitShot),
                },
            };

            var badContext = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["robot-battery"] = SettingValue.FromOptionKey("corrupted-value"),
                ["wildfire-boss-only"] = SettingValue.FromBool(false),
            });

            // 60 电能且非爆发：自动模式保留人偶，不会因非法字符串抛 FormatException。
            var holdFrame = baseFrame with
            {
                BurstDisabled = true,
                JobGauge = new(JobGaugeKind.Machinist, 1, null) { Machinist = new(0, 60, false, false, 0, 0, 0) },
            };
            var holdResult = ogcd(holdFrame, badContext);
            Assert.Equal(ResolverOutcome.NoDecision, holdResult.Outcome);

            // 100 电能：自动模式立即召唤人偶防溢出。
            var capFrame = holdFrame with
            {
                JobGauge = new(JobGaugeKind.Machinist, 1, null) { Machinist = new(0, 100, false, false, 0, 0, 0) },
            };
            var summonResult = ogcd(capFrame, badContext);
            Assert.Equal(ResolverOutcome.Execute, summonResult.Outcome);
            Assert.Equal(robotEntry.Key, summonResult.Intent.ActionKey);
        });
    }

    [Fact]
    public void MachinistPreviewFrameForwardsAllFlagsAndHandlesMoreThan256Actions()
    {
        WithLoadedPackage("MachinistAI", "ai.mch", (assembly, rotation) =>
        {
            var aoeSelector = rotation.AoeTargeting;
            Assert.NotNull(aoeSelector);

            var spreadEntry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == MachinistJobFacts.SpreadShot);
            var splitEntry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == MachinistJobFacts.SplitShot);

            // 构造超过旧固定上限（256）的动作状态数组，验证 PreviewFrame 按需扩容不抛异常。
            var actions = new ActionStateSnapshot[300];
            actions[0] = ReadyState(spreadEntry, MachinistJobFacts.Scattergun);
            actions[1] = ReadyState(splitEntry, MachinistJobFacts.HeatedSplitShot);
            for (var i = 2; i < actions.Length; i++)
                actions[i] = new ActionStateSnapshot(new($"extra-{i}"), Availability.Available, (uint)(90_000 + i), (uint)(90_000 + i), true, true, 0, 0, 1, 1, 0, 0, 600, 0, 25, ActionTargetCompatibility.Hostile);

            var enemies = new[]
            {
                HostileEntity(11, new(0, 0, 6)),
                HostileEntity(12, new(1, 0, 7)),
                HostileEntity(13, new(-1, 0, 7)),
            };

            var source = new SpyCombatFrame(BaseFrame() with
            {
                Header = new(3_000, 1, 1),
                Player = BasePlayer(JobId.Machinist, 100, isDead: false) with { Combo = new ComboSnapshot(0, 0) },
                CurrentTarget = new(11),
                Entities = enemies,
                ActionStates = actions,
                ExecutionWindow = OpenWindow(),
                AutoMitigationEnabled = true,
                BurstDisabled = true,
                AoeDisabled = false,
                AoeTargeting = new AoeTargetingDecision(11, splitEntry.Key, 100, 2),
            }, reachabilityResult: true);

            var targetingContext = new AoeTargetingContext(
                new[] { new AoeTargetCandidate(enemies[0], 10), new AoeTargetCandidate(enemies[1], 10) },
                enemies,
                ReadOnlyMemory<EntitySnapshot>.Empty,
                11);
            var decision = aoeSelector!(source, new ResolverContext(1, default), targetingContext);
            Assert.True(decision.IsValid);
            Assert.Equal(spreadEntry.Key, decision.ActionKey);

            // 核实 PreviewFrame 显式转发全部 ICombatFrame 默认接口成员（BurstDisabled/AutoMitigationEnabled/AoeDisabled/IsActionTargetReachable）
            // 并将 EntityIndex/AoeTargeting 显式置空以匹配替换后的敌人切片。
            var previewType = assembly.GetType("AEAssist.ACR.MachinistAI.MachinistTargeting+PreviewFrame", throwOnError: true)!;
            var preview = (ICombatFrame)Activator.CreateInstance(previewType)!;
            previewType.GetMethod("Prepare")!.Invoke(preview, [source, (ReadOnlyMemory<EntitySnapshot>)enemies]);
            previewType.GetMethod("SetTarget")!.Invoke(preview, [enemies[0]]);

            Assert.Equal(300, preview.ActionStates.Length);
            Assert.True(preview.BurstDisabled);
            Assert.True(preview.AutoMitigationEnabled);
            Assert.False(preview.AoeDisabled);
            Assert.True(preview.IsActionTargetReachable(spreadEntry.Key, 11));
            Assert.True(preview.EntityIndex.IsEmpty);
            Assert.False(preview.AoeTargeting.IsValid);
        });
    }

    [Theory]
    [InlineData(JobId.Paladin)]
    [InlineData(JobId.Warrior)]
    [InlineData(JobId.DarkKnight)]
    [InlineData(JobId.Gunbreaker)]
    public void TanksUseReprisalForFourHittableTrashEnemiesWithoutACastOrSelectedTarget(JobId job)
    {
        static EntitySnapshot Trash(ulong id, float x) => HostileEntity(id, new Vector3(x, 0, 0)) with
        {
            IsBoss = false,
            IsDummy = false,
            HasIgnoreMarker = false,
            HitboxRadiusYalms = 0.5f,
        };

        WithLoadedPackage($"{job}AI", null, (_, rotation) =>
        {
            var resolver = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Ogcd);
            var resolve = rotation.ResolverHandlers[resolver.Key];
            var ui = Assert.IsType<RotationUi>(rotation.Ui);
            var context = new ResolverContext(1, default, ui.Controls.Concat(ui.Settings).ToDictionary(c => c.Key, c => c.DefaultValue));
            var entry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == WarriorActions.Reprisal.CanonicalId);
            var ready = ReadyState(entry, entry.CanonicalId);
            var firstThree = new[] { Trash(11, -3), Trash(12, 1), Trash(13, 3) };
            var edge = Trash(14, 5.5f);
            var baseline = BaseFrame();
            var frame = baseline with
            {
                Encounter = baseline.Encounter with { IsDungeon = true, IsHighEndDuty = false, IsDutyStarted = true, InBossBattle = false },
                Player = BasePlayer(job, 100, isDead: false) with { Role = JobRole.Tank },
                Entities = firstThree.Append(edge).ToArray(),
                ExecutionWindow = OpenWindow(),
                AutoMitigationEnabled = true,
                ActionStates = new[] { ready },
            };

            var result = resolve(frame, context);
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(entry.Key, result.Intent.ActionKey);
            Assert.Equal(ActionTarget.Self, result.Intent.Target);

            var five = frame with { Entities = firstThree.Append(edge).Append(Trash(15, 2)).ToArray(), AoeDisabled = true };
            Assert.Equal(entry.Key, resolve(five, context).Intent.ActionKey);

            void AssertNoReprisal(CombatFrame sample)
            {
                var decision = resolve(sample, context);
                if (decision.Outcome == ResolverOutcome.Execute)
                    Assert.NotEqual(entry.Key, decision.Intent.ActionKey);
            }

            // 转火小怪或 Boss 暂时离场时，仍应为 Boss 团伤保留雪仇。
            var adds = frame with { CurrentTarget = new(11), Player = frame.Player with { CurrentTargetObjectId = 11 } };
            var battle = adds with { Encounter = adds.Encounter with { InBossBattle = true } };
            AssertNoReprisal(battle);

            var boss = Trash(20, 3) with { IsBoss = true };
            EntitySnapshot[] WithBoss(EntitySnapshot enemy) => firstThree.Append(edge).Append(enemy).ToArray();
            var pending = adds with { Encounter = adds.Encounter with { InBossBattle = false } };
            AssertNoReprisal(pending with
            {
                Entities = WithBoss(boss with { PositionYalms = new Vector3(25, 0, 0), IsTargetable = false }),
            });
            AssertNoReprisal(adds with { Entities = WithBoss(boss) });
            var idle = pending with { Entities = WithBoss(boss with { InCombat = false }) };
            Assert.Equal(entry.Key, resolve(idle, context).Intent.ActionKey);
            var defeated = pending with { Entities = WithBoss(boss with { IsDead = true }) };
            Assert.Equal(entry.Key, resolve(defeated, context).Intent.ActionKey);

            var raidwide = new MitigationRequest(boss.ObjectId, 1000, 2_500) { Severity = TimelineEventSeverity.High };
            Assert.NotNull(rotation.Mitigation);
            var mitigation = rotation.Mitigation(battle with { Entities = WithBoss(boss) }, context, raidwide);
            Assert.Equal(entry.Key, mitigation?.ActionKey);

            AssertNoReprisal(frame with { Entities = firstThree });
            AssertNoReprisal(frame with { AutoMitigationEnabled = false });
            AssertNoReprisal(frame with { Encounter = frame.Encounter with { InCombat = false } });
            AssertNoReprisal(frame with { ActionStates = new[] { ready with { IsUsable = false, IsOffCooldown = false } } });
            AssertNoReprisal(frame with
            {
                Entities = firstThree.Concat(new[]
                {
                    Trash(14, 5.51f),
                    Trash(15, 2) with { IsBoss = true, InCombat = false },
                    Trash(16, 2) with { IsDummy = true },
                    Trash(17, 2) with { IsDead = true },
                    Trash(18, 2) with { IsTargetable = false },
                    Trash(19, 2) with { HasIgnoreMarker = true },
                }).ToArray(),
            });
        });
    }

    [Theory]
    [InlineData(JobId.Paladin)]
    [InlineData(JobId.Warrior)]
    [InlineData(JobId.DarkKnight)]
    [InlineData(JobId.Gunbreaker)]
    public void TanksAlternateRampartAndReprisalOnlyForFourHealthyTrashEnemies(JobId job)
    {
        WithLoadedPackage($"{job}AI", null, (_, rotation) =>
        {
            var resolver = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Ogcd);
            var resolve = rotation.ResolverHandlers[resolver.Key];
            var ui = Assert.IsType<RotationUi>(rotation.Ui);
            var context = new ResolverContext(1, default, ui.Controls.Concat(ui.Settings).ToDictionary(c => c.Key, c => c.DefaultValue));
            var rampart = WarriorActions.Rampart;
            var reprisal = WarriorActions.Reprisal;
            var wall = ReadyState(rampart, rampart.CanonicalId);
            var debuff = ReadyState(reprisal, reprisal.CanonicalId);
            var wallCd = wall with { IsUsable = false, IsOffCooldown = false };
            var debuffCd = debuff with { IsUsable = false, IsOffCooldown = false };
            static EntitySnapshot Mob(ulong id, uint hp) => HostileEntity(id, new Vector3(3, 0, 0)) with
            {
                IsBoss = false, IsDummy = false, HasIgnoreMarker = false, CurrentHp = hp, MaxHp = 100,
            };
            var pack = new[] { Mob(11, 100), Mob(12, 100), Mob(13, 100), Mob(14, 40) };
            var baseline = BaseFrame();
            var frame = baseline with
            {
                Encounter = baseline.Encounter with { IsDungeon = true, IsHighEndDuty = false, IsDutyStarted = true, InBossBattle = false },
                Player = BasePlayer(job, 100, isDead: false) with { Role = JobRole.Tank },
                Entities = pack,
                ExecutionWindow = OpenWindow(),
                AutoMitigationEnabled = true,
                ActionStates = new[] { wall, debuff },
            };

            ActionCatalogKey? Pick(CombatFrame sample)
            {
                var decision = resolve(sample, context);
                return decision.Outcome == ResolverOutcome.Execute ? decision.Intent.ActionKey : null;
            }

            Assert.Equal(wall.ActionKey, Pick(frame));
            Assert.Equal(wall.ActionKey, Pick(frame with { ActionStates = new[] { wall, debuffCd } }));
            var afterWall = frame with { ActionStates = new[] { wallCd, debuff } };
            Assert.Equal(debuff.ActionKey, Pick(afterWall));
            Assert.Null(Pick(afterWall with { Statuses = new[] { new StatusSnapshot(PlayerId, WarriorJobFacts.RampartStatus, PlayerId, 1, 1) } }));
            Assert.Null(Pick(frame with { ActionStates = new[] { wallCd, debuffCd } }));
            Assert.Null(Pick(frame with { AutoMitigationEnabled = false }));
            Assert.Null(Pick(frame with { Encounter = frame.Encounter with { InBossBattle = true } }));
            Assert.Null(Pick(frame with { Entities = pack.Append(Mob(21, 100) with { IsBoss = true }).ToArray() }));

            var low = frame with { Player = frame.Player with { CurrentHp = 50_000 } };
            var covered = low with { Statuses = new[] { new StatusSnapshot(14, WarriorJobFacts.ReprisalStatus, PlayerId, 1, 1) } };
            Assert.Null(Pick(covered));
            Assert.Equal(wall.ActionKey, Pick(low));
            var finishing = low with { Entities = new[] { Mob(11, 100), Mob(12, 100), Mob(13, 100), Mob(14, 39) } };
            Assert.Null(Pick(finishing));
            Assert.Null(Pick(finishing with { ActionStates = new[] { wallCd, debuff } }));
            Assert.Equal(wall.ActionKey, Pick(frame with { Entities = pack.Prepend(Mob(15, 10)).ToArray() }));
            Assert.Equal(wall.ActionKey, Pick(finishing with { Encounter = frame.Encounter with { InBossBattle = true } }));

            var shortAction = job switch
            {
                JobId.Paladin => PaladinActions.Sheltron,
                JobId.Warrior => WarriorActions.Intuition,
                JobId.DarkKnight => DarkKnightActions.TheBlackestNight,
                _ => GunbreakerActions.HeartOfStone,
            };
            var shortReady = ReadyState(shortAction, shortAction.CanonicalId);
            Assert.Equal(shortAction.Key, Pick(finishing with { ActionStates = new[] { wall, debuff, shortReady } }));
        });
    }

    [Fact]
    public void WarriorShirkCommandSkipsBlockedTankAndWhiteMageAttacksNativeAcceptedFriendlyTarget()
    {
        WithLoadedPackage("WarriorAI", "ai.war", (_, rotation) =>
        {
            var shirk = rotation.CommandHandlers["ShirkOtherTank"];
            var shirkEntry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == WarriorActions.Shirk.CanonicalId);
            var blockedTank = new PartyMemberSnapshot(2, 20, JobId.Paladin, 100, 100, 100, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(10, 0, 0),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            };
            var clearTank = blockedTank with { Slot = 3, ObjectId = 21 };

            var frame = BaseFrame() with
            {
                Header = new(1_000, 1, 1),
                Player = BasePlayer(JobId.Warrior, 100, isDead: false),
                Encounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with { InCombat = true },
                Party = new[] { blockedTank, clearTank },
                BlockedTargets = new[] { new BlockedTarget(20, 5_000) },
                ActionStates = new[] { ReadyState(shirkEntry, shirkEntry.CanonicalId) with { IsOffCooldown = true } },
            };

            var result = shirk(frame, new NamedCommandContext(1, default));
            Assert.Equal(NamedCommandOutcome.Execute, result.Outcome);
            Assert.Equal(ActionTarget.ForObjectId(21UL), result.Intent.Target);
        });

        WithLoadedPackage("WhiteMageAI", "ai.whm", (_, rotation) =>
        {
            var gcdReg = Assert.Single(rotation.Resolvers, r => r.Lane == ResolverLane.Gcd && r.Key == "Gcd:white-mage-gcd");
            var gcd = rotation.ResolverHandlers[gcdReg.Key];
            var fillerEntry = Assert.Single(rotation.ActionCatalog.Entries, e => e.CanonicalId == WhiteMageActions.Filler.CanonicalId);
            var friendlyMechanicTarget = HostileEntity(TargetId, new(0, 0, 8)) with
            {
                Category = CombatEntityCategory.Friendly,
                IsHostile = false,
            };

            var frame = BaseFrame() with
            {
                Header = new(1_000, 1, 1),
                Player = BasePlayer(JobId.WhiteMage, 100, isDead: false),
                CurrentTarget = new(TargetId),
                Entities = new[] { friendlyMechanicTarget },
                ExecutionWindow = OpenWindow(),
                ActionStates = new[]
                {
                    ReadyState(fillerEntry, 25859) with { NativeAcceptedTargetObjectId = TargetId },
                },
            };

            var result = gcd(frame, new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["heal"] = SettingValue.FromBool(false),
                ["moving_lily"] = SettingValue.FromBool(true),
                ["delay_caress"] = SettingValue.FromBool(false),
            }));
            Assert.Equal(ResolverOutcome.Execute, result.Outcome);
            Assert.Equal(fillerEntry.Key, result.Intent.ActionKey);
            Assert.Equal(ActionTarget.ForObjectId(TargetId), result.Intent.Target);
        });
    }

    [Theory]
    [InlineData(130_000L, false, false)]
    [InlineData(140_000L, false, true)]
    [InlineData(140_000L, true, true)]
    [InlineData(200_000L, true, true)]
    [InlineData(552_526L, false, false)]
    [InlineData(560_000L, false, false)]
    [InlineData(578_182L, false, false)]
    [InlineData(578_183L, false, true)]
    [InlineData(590_182L, false, true)]
    public void BardDotLifetimeUsesTheCurrentAppearanceOfTheSameEnemy(long nowMs, bool reverse, bool dying)
    {
        var first = new TimelineTarget("door", 12603, TimelineTargetRole.Aoe, 0, 146_520, []);
        var second = new TimelineTarget("return", 12603, TimelineTargetRole.Focus, 552_526, 590_182, []);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(1_200_000, [], [], reverse ? [second, first] : [first, second], []));
        var target = HostileEntity(TargetId, new(0, 0, 8)) with { DataId = 12603, IsBoss = true };
        var frame = BaseFrame() with { Player = BasePlayer(JobId.Bard, 100, false), Entities = new[] { target } };

        var analysis = BardTargetAnalyzer.AnalyzeForTarget(frame, in target, view, nowMs);

        Assert.Equal(dying, analysis.PrimaryDying);
    }

    [Theory]
    [InlineData(500L, null, 0L)]
    [InlineData(1_000L, 5_000L, 3_000L)]
    [InlineData(3_500L, 5_000L, 500L)]
    [InlineData(4_000L, null, 6_000L)]
    [InlineData(5_000L, null, 5_000L)]
    [InlineData(10_000L, null, 0L)]
    [InlineData(12_000L, null, 6_000L)]
    [InlineData(18_000L, null, 0L)]
    [InlineData(20_000L, null, long.MaxValue)]
    public void TargetWindowResolvesOverlapsGapsAndOpenEnds(long nowMs, long? despawn, long available)
    {
        TimelineTarget[] targets =
        [
            new("return", 42, TimelineTargetRole.Focus, 3_000, null, [new(3_000, 10_000), new(12_000, 18_000)]),
            new("late", 42, TimelineTargetRole.Focus, 20_000, null, []),
            new("early", 42, TimelineTargetRole.Focus, 1_000, 5_000, [new(1_000, 4_000)])
        ];

        var window = AcrTimelineView.TargetWindow(targets, 42, nowMs);
        Assert.Equal(despawn, window.DespawnMs);
        Assert.Equal(available, window.AvailableRemainingMs);
    }

    [Fact]
    public void TargetWindowHonorsBoundInstancesAndTheOptionalDummyFallback()
    {
        TimelineTarget[] targets =
        [
            new("first", 42, TimelineTargetRole.Focus, 0, 5_000, [], objectId: 20),
            new("second", 42, TimelineTargetRole.Focus, 0, 20_000, [], objectId: 30)
        ];

        Assert.Equal(18_000L, AcrTimelineView.TargetWindow(targets, 42, 2_000, 30).AvailableRemainingMs);
        Assert.Equal(0L, AcrTimelineView.TargetWindow(targets, 42, 5_000, 20).AvailableRemainingMs);
        Assert.Equal(long.MaxValue, AcrTimelineView.TargetWindow(targets, 42, 2_000, 40).AvailableRemainingMs);
        Assert.Equal(3_000L, AcrTimelineView.TargetWindow(targets, 42, 2_000, 40, fallbackToFirst: true).AvailableRemainingMs);
    }

    [Fact]
    public void AcrTimelineViewProjectsFightEndDowntimeBurstWindowsAndBlacklist()
    {
        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments:
            [
                new TimelineSegment(20_000, 26_000, TimelineWindowFlags.Untargetable),
            ],
            dotBlacklist:
            [
                new TimelineDotBlacklistEntry(9001, "exempt-add"),
            ],
            targets:
            [
                new TimelineTarget("boss", 8001, TimelineTargetRole.Focus, 0, 120_000, []),
            ],
            burstWindows:
            [
                new TimelineBurstWindow(0, 18_000, TimelineBurstMode.Allowed),
                new TimelineBurstWindow(18_000, 60_000, TimelineBurstMode.Forbidden),
                new TimelineBurstWindow(60_000, 80_000, TimelineBurstMode.Allowed),
            ]);

        var view = new AcrTimelineView();
        var timeline = new StaticTimeline(schedule);
        view.Refresh(timeline);

        Assert.True(view.HasFacts);
        Assert.True(view.HasBurstWindows);
        Assert.Equal(120_000L, view.FightEndMs);
        Assert.Equal(110_000L, view.FightRemainingMs(10_000));
        Assert.True(view.IsBurstAllowed(5_000));
        Assert.False(view.IsBurstAllowed(30_000));
        Assert.Equal(18_000L, view.CurrentAllowedBurstEndMs(5_000));
        Assert.Equal(60_000L, view.NextAllowedBurstStartMs(5_000));
        Assert.Equal(30_000L, view.NextAllowedBurstInMs(30_000));
        Assert.Equal(10_000L, view.NextDowntimeInMs(10_000));
        Assert.Equal(0L, view.NextDowntimeInMs(22_000));
        Assert.True(view.IsDowntimeAt(22_000));
        Assert.True(view.IsDotBlacklisted(9001));
        Assert.False(view.IsDotBlacklisted(8001));
        Assert.Equal(120_000L, view.TargetDespawnMs(8001));

        // 二次同引用刷新零分配。
        var before = GC.GetAllocatedBytesForCurrentThread();
        view.Refresh(timeline);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void PhaseWindowsFollowActualEntryAndDoNotLeakAcrossPhases()
    {
        var graph = new TimelinePhaseGraph("p1", [
            new("p1", null, null, [new(2000, 3000, TimelineWindowFlags.Untargetable)], [], [], []),
            new("p2", null, null, [], [], [], []),
        ]);
        var schedule = new TimelineSchedule(120000, [], [], [], [], [], graph);
        var view = new AcrTimelineView();
        view.Refresh(new PhaseTimeline(schedule, new("p1", 1500, 0)));
        Assert.Equal(500, view.NextDowntimeInMs(71000));
        view.Refresh(new PhaseTimeline(schedule, new("p1", 2000, 0)));
        Assert.True(view.IsDowntimeAt(71500));
        view.Refresh(new PhaseTimeline(schedule, new("p2", 0, 1)));
        Assert.False(view.IsDowntimeAt(71600));
    }

    [Fact]
    public void AcrTimelineViewSeparatesGlobalActionLockFromBossUntargetableWhenLiveTargetExists()
    {
        var graph = new TimelinePhaseGraph("untargetable", [
            new("untargetable", null, null, [new(0, 10_000, TimelineWindowFlags.Untargetable)], [], [], []),
            new("untargetable_then_lock", null, null, [
                new(0, 10_000, TimelineWindowFlags.Untargetable),
                new(6_000, 4_000, TimelineWindowFlags.ActionLocked),
            ], [], [], []),
            new("untargetable_then_dead", null, null, [
                new(0, 5_000, TimelineWindowFlags.Untargetable),
                new(8_000, 3_000, TimelineWindowFlags.PlayerDead),
            ], [], [], []),
            new("locked", null, null, [new(0, 10_000, TimelineWindowFlags.ActionLocked)], [], [], []),
        ]);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], graph);
        var view = new AcrTimelineView();
        var zeroHintFrame = default(CombatFrame) with { WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 0 } };
        var futureHintFrame = default(CombatFrame) with { WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 500 } };

        view.Refresh(new PhaseTimeline(schedule, new("untargetable", 2_000, 0)));
        Assert.False(view.IsGlobalDowntimeAt(2_000, hasAttackableTarget: true));
        Assert.True(view.IsGlobalDowntimeAt(2_000, hasAttackableTarget: false));
        Assert.Equal(long.MaxValue, view.EffectiveDowntimeInMs(zeroHintFrame, 2_000, hasAttackableTarget: true));
        Assert.Equal(500L, view.EffectiveDowntimeInMs(futureHintFrame, 2_000, hasAttackableTarget: true));
        Assert.Equal(0L, view.EffectiveDowntimeInMs(zeroHintFrame, 2_000, hasAttackableTarget: false));

        // 宿主已发布 TimingProjection 时，AcrTimelineView 直接消费单点投影，不再依赖调用方传 WorldHints。
        var projectedFrame = zeroHintFrame with
        {
            TimingProjection = new EncounterTimingProjection(
                IsProjected: true,
                EffectiveDowntimeInMs: 7_777L,
                GlobalActionLockInMs: 9_000L,
                PrimaryTargetUntargetableInMs: 0L,
                FightRemainingMs: 12_345L,
                IsPhaseGraphActive: true,
                HasAttackableTarget: true,
                IsGlobalDowntime: false)
        };
        Assert.Equal(7_777L, view.EffectiveDowntimeInMs(projectedFrame, 2_000, hasAttackableTarget: false));
        Assert.Equal(12_345L, view.FightRemainingMs(projectedFrame, 2_000));

        // 当前处于不可选中窗但仍有可攻击目标时，后续 ActionLocked / PlayerDead 窗必须返回剩余时间而非 long.MaxValue。
        view.Refresh(new PhaseTimeline(schedule, new("untargetable_then_lock", 2_000, 1)));
        Assert.Equal(4_000L, view.EffectiveDowntimeInMs(zeroHintFrame, 2_000, hasAttackableTarget: true));
        Assert.Equal(500L, view.EffectiveDowntimeInMs(futureHintFrame, 2_000, hasAttackableTarget: true));
        Assert.Equal(0L, view.EffectiveDowntimeInMs(zeroHintFrame, 2_000, hasAttackableTarget: false));

        view.Refresh(new PhaseTimeline(schedule, new("untargetable_then_dead", 2_000, 2)));
        Assert.Equal(6_000L, view.EffectiveDowntimeInMs(zeroHintFrame, 2_000, hasAttackableTarget: true));

        view.Refresh(new PhaseTimeline(schedule, new("locked", 2_000, 3)));
        Assert.True(view.IsGlobalDowntimeAt(2_000, hasAttackableTarget: true));
        Assert.Equal(0L, view.EffectiveDowntimeInMs(zeroHintFrame, 2_000, hasAttackableTarget: true));
    }

    [Fact]
    public void AcrTimelineViewAndHealerThreatQueryInspectGlobalPhaseAndLiveCastsZeroAlloc()
    {
        var globalEvent = new TimelineEncounterEvent(
            "rw-global", 10_000, 5001, "Raidwide", 4_000, 4_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var phaseEvent = new TimelineEncounterEvent(
            "mh-p2", 2_000, 5002, "MultiHit", 3_000, 3_000,
            TimelineEncounterEventKind.MultiHit, TimelineDamageType.Magical, TimelineEventSeverity.Lethal, "p2");
        var tbEvent = new TimelineEncounterEvent(
            "tb-p2", 8_000, 5003, "Buster", 4_000, 4_000,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p2");

        var graph = new TimelinePhaseGraph(
            "p2",
            [new TimelinePhase("p2", "Phase 2", null, [], [phaseEvent, tbEvent], [], [])]);

        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [],
            events: [globalEvent],
            phaseGraph: graph);

        var timeline = new PhaseTimeline(schedule, new TimelinePhaseState("p2", 1_500, 1));
        var view = new AcrTimelineView();
        view.Refresh(timeline);

        var nextParty = view.NextEncounterEventInMs(2_000, TimelineEventKindMask.PartyDamage, out var nextEv);
        Assert.Equal(3_500L, nextParty);
        Assert.Equal("mh-p2", nextEv?.Id);
        Assert.True(view.TryMatchCastEvent(5001, out var matchedGlobal));
        Assert.Equal("rw-global", matchedGlobal?.Id);
        Assert.True(view.TryMatchCastEvent(5003, out var matchedTb));
        Assert.Equal("tb-p2", matchedTb?.Id);
        var aliasEvent = phaseEvent with { ActionIds = [5012] };
        var aliasGraph = new TimelinePhaseGraph("p2", [new TimelinePhase("p2", "Phase 2", null, [], [aliasEvent], [], [])]);
        var aliasSchedule = new TimelineSchedule(120_000, [], [], [], [], [], aliasGraph);
        var aliasView = new AcrTimelineView();
        aliasView.Refresh(new PhaseTimeline(aliasSchedule, new TimelinePhaseState("p2", 1_500, 1)));
        Assert.True(aliasView.TryMatchCastEvent(5012, out var matchedAlias));
        Assert.Same(aliasEvent, matchedAlias);

        var tank = new PartyMemberSnapshot(2, 20, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new(3, 0, 0),
            Role = JobRole.Tank
        };
        var boss = HostileEntity(TargetId, new(0, 0, 8)) with
        {
            IsBoss = true,
            IsCasting = true,
            CastActionId = 5003,
            CastRemainingMs = 2_800,
            CastTargetObjectId = 20
        };
        var frame = BaseFrame() with
        {
            Header = new(1_000, 1, 1),
            Player = BasePlayer(JobId.Astrologian, 100, isDead: false),
            Party = new[] { tank },
            Entities = new[] { boss, HostileEntity(20, new(3, 0, 0)) with { Category = CombatEntityCategory.PartyMember, IsHostile = false } }
        };

        ICombatFrame ifaceFrame = frame;
        Assert.True(HealerThreatQuery.HasIncomingPartyDamage(ifaceFrame, view, 2_000, 4_000, out var impactMs, out var kind, out var severity));
        Assert.Equal(3_500L, impactMs);
        Assert.Equal(TimelineEncounterEventKind.MultiHit, kind);
        Assert.Equal(TimelineEventSeverity.Lethal, severity);

        // 实时读条比阶段事件更早时，保留该读条的动作 ID 和实际剩余时间。
        var live = frame with { Entities = new[] { boss with { CastActionId = 5001 } } };
        var damage = HealerThreatQuery.NextPartyDamage(live, view, 2_000, 4_000, out var liveImpact);
        Assert.Equal(5001u, damage?.ActionId);
        Assert.Equal(2_800L, liveImpact);

        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(ifaceFrame, view, 2_000, 4_500, 30f, out var tbTarget, out var tbImpact, out var tbType));
        Assert.Equal(20ul, tbTarget);
        Assert.Equal(2_800L, tbImpact);
        Assert.Equal(TimelineDamageType.Physical, tbType);

        var before = GC.GetAllocatedBytesForCurrentThread();
        view.Refresh(timeline);
        HealerThreatQuery.HasIncomingPartyDamage(ifaceFrame, view, 2_000, 4_000, out _, out _, out _);
        HealerThreatQuery.TryFindIncomingTankBuster(ifaceFrame, view, 2_000, 4_500, 30f, out _, out _, out _);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Theory]
    [InlineData(1_000L, 1_000L, 3_000L)]
    [InlineData(0L, 0L, 2_000L)]
    public void PartyDamageCastEndingBeforeTheNextCastStartsDoesNotCancelIt(
        long castMs, long impactOffsetMs, long expectedImpact)
    {
        var boss = HostileEntity(TargetId, new(0, 0, 8)) with
        {
            IsCasting = true, CastActionId = 5003, CastRemainingMs = 400
        };
        ICombatFrame frame = BaseFrame() with { Entities = new[] { boss } };
        var next = new TimelineEncounterEvent("next", 4_000, 5003, "Raidwide", castMs, impactOffsetMs,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [next]));

        Assert.Same(next, HealerThreatQuery.NextPartyDamage(frame, view, 2_000, 4_000, out var impact));
        Assert.Equal(expectedImpact, impact);
    }

    [Theory]
    [InlineData(5003u)]
    [InlineData(5004u)]
    public void PartyDamageUsesLiveTimingAndKeepsTheNextIndependentForecast(uint nextAction)
    {
        var earlier = new TimelineEncounterEvent("earlier", 0, 5003, "Spread", 0, 0,
            TimelineEncounterEventKind.Spread, TimelineDamageType.Magical, TimelineEventSeverity.Low);
        var current = new TimelineEncounterEvent("current", 500, 5003, "Stack", 2_000, 2_000,
            TimelineEncounterEventKind.Stack, TimelineDamageType.Physical, TimelineEventSeverity.High, "p2");
        var inactive = new TimelineEncounterEvent("inactive", 500, 5005, "Raidwide", 1_500, 1_500,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Physical, TimelineEventSeverity.Lethal, "p1");
        var next = new TimelineEncounterEvent("next", 4_000, nextAction, "Raidwide", 1_000, 1_000,
            TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.Lethal);
        var graph = new TimelinePhaseGraph("p1", [
            new TimelinePhase("p1", "Phase 1", null, [], [inactive], [], []),
            new TimelinePhase("p2", "Phase 2", null, [], [current], [], [])
        ]);
        var view = new AcrTimelineView();
        var schedule = new TimelineSchedule(120_000, [], [], [], [], [earlier, next], graph);
        view.Refresh(new PhaseTimeline(schedule, new TimelinePhaseState("p2", 1_000, 1)));
        var boss = HostileEntity(TargetId, new(0, 0, 8)) with
        {
            IsCasting = true, CastActionId = 5003, CastRemainingMs = 2_200
        };
        var frame = BaseFrame() with { Entities = new[] { boss } };
        Assert.Same(current, HealerThreatQuery.NextPartyDamage(frame, view, 2_000, 4_000, out var live));
        Assert.Equal(2_200L, live);

        ICombatFrame late = frame with { Entities = new[] { boss with { CastRemainingMs = 400 } } };
        Assert.Same(current, HealerThreatQuery.NextPartyDamage(late, view, 2_000, 4_000, out var reserve,
            TimelineEventSeverity.High, minLeadMs: 0));
        Assert.Equal(400L, reserve);
        Assert.Same(next, HealerThreatQuery.NextPartyDamage(late, view, 2_000, 4_000, out var impact));
        Assert.Equal(3_000L, impact);

        var before = GC.GetAllocatedBytesForCurrentThread();
        HealerThreatQuery.NextPartyDamage(late, view, 2_000, 4_000, out _);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void PartyDamageSkipsTooLateForecastsUnlessReservingResources()
    {
        ICombatFrame frame = BaseFrame() with { Entities = ReadOnlyMemory<EntitySnapshot>.Empty };
        var view = ForecastPair(TimelineEncounterEventKind.Raidwide);

        var reserve = HealerThreatQuery.NextPartyDamage(frame, view, 2_000, 4_000, out var early,
            TimelineEventSeverity.High, minLeadMs: 0);
        Assert.Equal(5003u, reserve?.ActionId);
        Assert.Equal(400L, early);
        var next = HealerThreatQuery.NextPartyDamage(frame, view, 2_000, 4_000, out var impact);
        Assert.Equal(5004u, next?.ActionId);
        Assert.Equal(3_500L, impact);
    }

    [Fact]
    public void TankBusterSkipsTooLateForecastsUnlessReservingResources()
    {
        var (frame, _) = TankBusterScenario(5003, 30, 400);
        ICombatFrame idle = frame with { Entities = ReadOnlyMemory<EntitySnapshot>.Empty };
        var view = ForecastPair(TimelineEncounterEventKind.TankBuster);

        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(idle, view, 2_000, 4_000, 30f,
            out _, out var early, out var firstDamage, minLeadMs: 0));
        Assert.Equal(TimelineDamageType.Physical, firstDamage);
        Assert.Equal(400L, early);
        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(idle, view, 2_000, 4_000, 30f,
            out _, out var impact, out var nextDamage));
        Assert.Equal(TimelineDamageType.Magical, nextDamage);
        Assert.Equal(3_500L, impact);
    }

    private static AcrTimelineView ForecastPair(TimelineEncounterEventKind kind)
    {
        var early = new TimelineEncounterEvent("early", 1_000, 5003, "First", 1_400, 1_400,
            kind, TimelineDamageType.Physical, TimelineEventSeverity.High);
        var next = new TimelineEncounterEvent("next", 4_000, 5004, "Second", 1_500, 1_500,
            kind, TimelineDamageType.Magical, TimelineEventSeverity.High);
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [early, next]));
        return view;
    }

    [Theory]
    [InlineData(41f, false, JobRole.Tank)]
    [InlineData(8f, true, JobRole.Tank)]
    [InlineData(8f, false, JobRole.Healer)]
    public void TankBusterDoesNotRedirectAnExplicitTargetToTheAggroTank(float distance, bool dead, JobRole role)
    {
        var (frame, view) = TankBusterScenario(5003, 30, 2_800, distance, dead, role);

        Assert.False(HealerThreatQuery.TryFindIncomingTankBuster(frame, view, 2_000, 4_500, 30f,
            out var target, out var impact, out _));
        Assert.Equal(0UL, target);
        Assert.Equal(long.MaxValue, impact);
    }

    [Theory]
    [InlineData(5003u, 30UL, 400L, 0UL, long.MaxValue)]
    [InlineData(5003u, 30UL, 650L, 0UL, long.MaxValue)]
    [InlineData(5003u, 30UL, 6_800L, 0UL, long.MaxValue)]
    [InlineData(5013u, 30UL, 400L, 0UL, long.MaxValue)]
    [InlineData(5003u, 30UL, 2_800L, 30UL, 2_800L)]
    [InlineData(5003u, null, 2_800L, 20UL, 2_800L)]
    [InlineData(5003u, TargetId, 2_800L, 20UL, 2_800L)]
    [InlineData(5004u, 30UL, 400L, 20UL, 3_000L)]
    public void TankBusterLiveCastSupersedesOnlyTheMatchingForecast(
        uint actionId, ulong? castTarget, long remaining, ulong expectedTarget, long expectedImpact)
    {
        var (frame, view) = TankBusterScenario(actionId, castTarget, remaining);

        var found = HealerThreatQuery.TryFindIncomingTankBuster(frame, view, 2_000, 4_500, 30f,
            out var target, out var impact, out _);
        Assert.Equal(expectedTarget != 0, found);
        Assert.Equal(expectedTarget, target);
        Assert.Equal(expectedImpact, impact);
    }

    [Theory]
    [InlineData(1_000L, 1_000L, 3_000L)]
    [InlineData(0L, 1_000L, 3_000L)]
    [InlineData(0L, 0L, 2_000L)]
    public void TankBusterCastEndingBeforeTheNextCastStartsDoesNotCancelIt(
        long castMs, long impactOffsetMs, long expectedImpact)
    {
        var (frame, view) = TankBusterScenario(5003, 30, 400);
        var next = new TimelineEncounterEvent("next", 4_000, 5003, "Buster", castMs, impactOffsetMs,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Magical, TimelineEventSeverity.High);
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [next]));

        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(frame, view, 2_000, 4_500, 30f,
            out var target, out var impact, out var damage));
        Assert.Equal(20UL, target);
        Assert.Equal(expectedImpact, impact);
        Assert.Equal(TimelineDamageType.Magical, damage);
    }

    [Theory]
    [InlineData(5003u)]
    [InlineData(5004u)]
    public void TankBusterSupersededForecastDoesNotHideTheNextHit(uint nextAction)
    {
        var (frame, view) = TankBusterScenario(5003, 30, 400);
        var current = new TimelineEncounterEvent("current", 1_000, 5003, "Buster", 4_000, 4_000,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High);
        var inactive = new TimelineEncounterEvent("inactive", 500, 5005, "Buster", 1_500, 1_500,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High, "p1");
        var next = new TimelineEncounterEvent("next", 3_000, nextAction, "Buster", 1_500, 1_500,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Magical, TimelineEventSeverity.High, "p2");
        var graph = new TimelinePhaseGraph("p1", [
            new TimelinePhase("p1", "Phase 1", null, [], [inactive], [], []),
            new TimelinePhase("p2", "Phase 2", null, [], [next], [], [])
        ]);
        var schedule = new TimelineSchedule(120_000, [], [], [], [], [current], graph);
        view.Refresh(new PhaseTimeline(schedule, new TimelinePhaseState("p2", 1_000, 1)));
        ICombatFrame sample = frame;

        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(sample, view, 2_000, 4_500, 30f,
            out var target, out var impact, out var damage));
        Assert.Equal(20UL, target);
        Assert.Equal(3_500L, impact);
        Assert.Equal(TimelineDamageType.Magical, damage);
        Assert.Equal(3_000L, view.NextEncounterEventInMs(2_000, TimelineEventKindMask.TankBuster, out var unfiltered));
        Assert.Equal("current", unfiltered?.Id);

        var before = GC.GetAllocatedBytesForCurrentThread();
        HealerThreatQuery.TryFindIncomingTankBuster(sample, view, 2_000, 4_500, 30f, out _, out _, out _);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void TankBusterReservationIncludesLateLiveCasts()
    {
        var (frame, view) = TankBusterScenario(5003, 30, 400);

        Assert.True(HealerThreatQuery.TryFindIncomingTankBuster(frame, view, 2_000, 4_500, 30f,
            out var target, out var impact, out _, minLeadMs: 0));
        Assert.Equal(30UL, target);
        Assert.Equal(400L, impact);
    }

    private static (CombatFrame, AcrTimelineView) TankBusterScenario(
        uint actionId, ulong? castTarget, long remaining, float distance = 8f, bool dead = false, JobRole role = JobRole.Tank)
    {
        var buster = new TimelineEncounterEvent("tb", 1_000, 5003, "Buster", 4_000, 4_000,
            TimelineEncounterEventKind.TankBuster, TimelineDamageType.Physical, TimelineEventSeverity.High)
        {
            ActionIds = [5013]
        };
        var view = new AcrTimelineView();
        view.SetSchedule(new TimelineSchedule(120_000, [], [], [], [], [buster]));
        var tank = new PartyMemberSnapshot(2, 20, JobId.Paladin, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank, IsTargetable = true, PositionYalms = new(5, 0, 0), HitboxRadiusYalms = 0.5f
        };
        var other = new PartyMemberSnapshot(3, 30, role == JobRole.Tank ? JobId.Warrior : JobId.Sage,
            100, dead ? 0u : 100_000u, 100_000, 10_000, 10_000, dead)
        {
            Role = role, IsTargetable = true, PositionYalms = new(distance, 0, 0), HitboxRadiusYalms = 0.5f
        };
        var boss = HostileEntity(TargetId, new(0, 0, 8)) with
        {
            IsBoss = true, IsCasting = true, CastActionId = actionId, CastRemainingMs = remaining,
            CastTargetObjectId = castTarget, CurrentTargetObjectId = tank.ObjectId
        };
        return (BaseFrame() with { Party = new[] { tank, other }, Entities = new[] { boss } }, view);
    }

    private sealed class PhaseTimeline(TimelineSchedule? schedule, TimelinePhaseState phaseState) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => phaseState;
    }

    private sealed class StaticTimeline(TimelineSchedule? schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    public static TheoryData<JobId, byte> RecoveryCases()
    {
        var cases = new TheoryData<JobId, byte>();
        foreach (var job in JobCatalog.All)
            cases.Add(job.Job, job.Job switch { JobId.BlueMage => 80, JobId.Beastmaster => 50, _ => 100 });
        // 黑魔在学会冰封前也不能用自己的回蓝阈值。
        cases.Add(JobId.BlackMage, 30);
        return cases;
    }

    [Theory]
    [MemberData(nameof(RecoveryCases))]
    public void OnlyTheHostChoosesSecondWindAndLucidDreaming(JobId job, byte level)
    {
        WithLoadedPackage($"{job}AI", null, (_, rotation) =>
        {
            // 只让内丹、浴血和醒梦就绪，避免更高优先级的输出或自保技能遮住重复出招。
            var recovery = rotation.ActionCatalog.Entries.Where(e => e.CanonicalId is 7541 or 7542 or 7562).ToArray();
            var frame = BaseFrame() with
            {
                Player = BasePlayer(job, level, false) with { CurrentHp = 40_000, CurrentMp = 6_000, CurrentTargetObjectId = TargetId },
                CurrentTarget = new(TargetId),
                Entities = new[] { HostileEntity(TargetId, new(2, 0, 0)) },
                EnemyList = new(Availability.Available, new[] { new EnemyListEntry(TargetId, 0) }),
                JobGauge = JobCatalog.For(job)!.World.CreateGaugeModel().GetPayload(),
                ActionStates = recovery.Select(e => ReadyState(e, e.CanonicalId)).ToArray(),
                AutoMitigationEnabled = true,
                ExecutionWindow = OpenWindow() with { CanSubmitGcd = false, GcdRemainingMs = 1_800 }
            };
            var ui = Assert.IsType<RotationUi>(rotation.Ui);
            var context = new ResolverContext(1, default, ui.Controls.Concat(ui.Settings).ToDictionary(c => c.Key, c => c.DefaultValue));
            var resolvers = rotation.Resolvers.Where(r => r.Lane is ResolverLane.Always or ResolverLane.Ogcd).ToArray();
            Assert.NotEmpty(resolvers);
            foreach (var resolver in resolvers)
            {
                var result = rotation.ResolverHandlers[resolver.Key](frame, context);
                if (result.Outcome == ResolverOutcome.Execute)
                    Assert.DoesNotContain(recovery, e => e.Key == result.Intent.ActionKey);
            }
        });
    }

    [Theory]
    [InlineData(JobId.WhiteMage)]
    [InlineData(JobId.Scholar)]
    [InlineData(JobId.Astrologian)]
    [InlineData(JobId.Sage)]
    public void OnlyTheHostChoosesEsunaForHealers(JobId job)
    {
        WithLoadedPackage($"{job}AI", null, (_, rotation) =>
        {
            var ui = Assert.IsType<RotationUi>(rotation.Ui);
            Assert.DoesNotContain(ui.Controls, c => c.Key == "esuna");
            Assert.DoesNotContain(ui.Settings, s => s.Key == "esuna");

            var esuna = rotation.ActionCatalog.Entries.Single(e => e.CanonicalId == 7568u);
            var ally = new PartyMemberSnapshot(2, 20UL, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = JobRole.Tank,
                PositionYalms = new Vector3(4, 0, 0),
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true
            };
            var allyEntity = new EntitySnapshot(20UL, 20u, CombatEntityCategory.PartyMember, new Vector3(4, 0, 0), 0.5f, 0f,
                false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null);
            var frame = BaseFrame() with
            {
                Player = BasePlayer(job, 100, false) with { Role = JobRole.Healer, CurrentHp = 100_000, CurrentMp = 10_000, CurrentTargetObjectId = TargetId },
                CurrentTarget = new(TargetId),
                Entities = new[] { HostileEntity(TargetId, new(2, 0, 0)), allyEntity },
                Party = new[] { ally },
                Statuses = new[] { new StatusSnapshot(20UL, 999u, TargetId, 15_000, 1) { CanDispel = true } },
                HasAnyDispellableStatus = true,
                EnemyList = new(Availability.Available, new[] { new EnemyListEntry(TargetId, 0) }),
                JobGauge = JobCatalog.For(job)!.World.CreateGaugeModel().GetPayload(),
                ActionStates = new[] { ReadyState(esuna, esuna.CanonicalId) },
                ExecutionWindow = OpenWindow()
            };
            var context = new ResolverContext(1, default, ui.Controls.Concat(ui.Settings).ToDictionary(c => c.Key, c => c.DefaultValue));
            foreach (var resolver in rotation.Resolvers.Where(r => r.Lane is ResolverLane.Always or ResolverLane.Gcd))
            {
                var result = rotation.ResolverHandlers[resolver.Key](frame, context);
                if (result.Outcome == ResolverOutcome.Execute)
                    Assert.NotEqual(esuna.Key, result.Intent.ActionKey);
            }
        });
    }

    private static void WithLoadedPackage(string folder, string? rotationId, Action<Assembly, FrozenRotation> verify)
    {
        var entryPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder, $"{folder}.dll");
        var alc = new PackageAssemblyLoadContext(entryPath, PackageSessionKey.Create($"common-test-{folder}"));
        try
        {
            var assembly = alc.ResolveManagedAssembly(new AssemblyName(folder))!;
            var packageType = assembly.GetTypes().Single(t => !t.IsAbstract && typeof(IRoutinePackage).IsAssignableFrom(t));
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var id = rotationId is null ? Assert.Single(package.GetRotations()).RotationId : new RotationId(rotationId);
            var frozen = package.CreateRotation(id).Freeze();
            try
            {
                verify(assembly, frozen);
            }
            finally
            {
                frozen.ClearDelegates();
            }
        }
        finally
        {
            alc.Unload();
        }
    }

    private static CombatFrame BaseFrame() => new(
        new CombatFrameHeader(1_000, 1, 1),
        BasePlayer(JobId.Machinist, 100, isDead: false),
        new CurrentTargetSnapshot(null),
        ReadOnlyMemory<PartyMemberSnapshot>.Empty,
        ReadOnlyMemory<EntitySnapshot>.Empty,
        ReadOnlyMemory<StatusSnapshot>.Empty,
        null,
        ReadOnlyMemory<ActionStateSnapshot>.Empty,
        BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null),
        default,
        default,
        default,
        default,
        default);

    private static PlayerSnapshot BasePlayer(JobId job, byte level, bool? isDead) => new(
        PlayerId, job, level, Vector3.Zero, 0, 100_000, 100_000, 10_000, 10_000,
        IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
        IsDead: isDead, InCombat: true, CurrentTargetObjectId: null)
    {
        HitboxRadiusYalms = 0.5f,
    };

    private static EncounterSnapshot BaseEncounter(bool? isPvp, bool isSynced, byte? syncedLevel) => new(
        InCombat: true,
        CombatElapsedMs: 10_000,
        CountdownRemainingMs: null,
        TerritoryId: 1,
        ContentId: 1,
        DutyState.InProgress,
        WeatherId: 1,
        IsPvp: isPvp,
        IsHighEndDuty: true,
        IsLevelSynced: isSynced,
        SyncedLevel: syncedLevel);

    private static EntitySnapshot HostileEntity(ulong objectId, Vector3 position) => new(
        objectId, 1, CombatEntityCategory.Hostile, position, 1f, 0,
        null, false, null, null,
        IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
        CurrentHp: 1_000_000, MaxHp: 1_000_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: PlayerId);

    private static ExecutionWindow OpenWindow() => new(
        GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 0, GcdQueueOpenMs: 500,
        AnimationLockRemainingMs: 0, EstimatedLatencyMs: 0, SafetyMarginMs: 0,
        WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
        ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
        RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true,
        CanSubmitOgcd: true, SecondHalfOpen: false, ClosedForCycle: false);

    private static ActionStateSnapshot ReadyState(ActionCatalogEntry entry, uint resolvedId) => new(
        entry.Key, Availability.Available, entry.CanonicalId, resolvedId, true, true,
        2_500, 0, 1, 1, 0, 0, 600, 0, 25, entry.TargetCompatibility,
        IsOffCooldown: true, IsResourceSufficient: true);

    [Fact]
    public void PriorityDebugPanelBaseFormatsRelativeTimestampsAndBuildsCopyText()
    {
        Assert.Equal("00:00.0", PriorityDebugPanelBase.FormatTraceTimestamp(5_000, 5_000));
        Assert.Equal("00:02.5", PriorityDebugPanelBase.FormatTraceTimestamp(7_500, 5_000));
        Assert.Equal("01:05.4", PriorityDebugPanelBase.FormatTraceTimestamp(70_400, 5_000));

        DecisionTraceEntry[] traces =
        [
            new(5_000, ResolverLane.Gcd, "rule-a", new("heavy-shot")),
            new(7_500, ResolverLane.Ogcd, "rule-b", new("bloodletter")),
        ];
        var copied = PriorityDebugPanelBase.BuildTraceCopyText(traces, 5_000);
        Assert.Contains("[00:02.5] Ogcd rule-b bloodletter", copied, StringComparison.Ordinal);
        Assert.Contains("[00:00.0] Gcd rule-a heavy-shot", copied, StringComparison.Ordinal);
        Assert.True(copied.IndexOf("rule-b", StringComparison.Ordinal) < copied.IndexOf("rule-a", StringComparison.Ordinal));
    }

    [Fact]
    public void JobDefinitionsKeepFactsHashInSyncWithJobFactsHasher()
    {
        Assert.Equal(WarriorJobFacts.FactsHash, WarriorJobFacts.ComputeFactsHash());
        Assert.Equal(WhiteMageJobFacts.FactsHash, WhiteMageJobFacts.ComputeFactsHash());
        Assert.Equal(MachinistJobFacts.FactsHash, MachinistJobFacts.ComputeFactsHash());
        Assert.Equal(PaladinJobFacts.FactsHash, PaladinJobFacts.ComputeFactsHash());
        Assert.Equal(DarkKnightJobFacts.FactsHash, DarkKnightJobFacts.ComputeFactsHash());
        Assert.Equal(GunbreakerJobFacts.FactsHash, GunbreakerJobFacts.ComputeFactsHash());
        Assert.Equal(ScholarJobFacts.FactsHash, ScholarJobFacts.ComputeFactsHash());
        Assert.Equal(AstrologianJobFacts.FactsHash, AstrologianJobFacts.ComputeFactsHash());
        Assert.Equal(SageJobFacts.FactsHash, SageJobFacts.ComputeFactsHash());
        Assert.Equal(DancerJobFacts.FactsHash, DancerJobFacts.ComputeFactsHash());
        Assert.Equal(BlackMageJobFacts.FactsHash, BlackMageJobFacts.ComputeFactsHash());
        Assert.Equal(SummonerJobFacts.FactsHash, SummonerJobFacts.ComputeFactsHash());
        Assert.Equal(RedMageJobFacts.FactsHash, RedMageJobFacts.ComputeFactsHash());
        Assert.Equal(JobCatalog.For(JobId.BlueMage)!.FactsHash, BlueMageJobFacts.ComputeFactsHash());
        Assert.Equal(BardJobFacts.FactsHash, BardJobFacts.ComputeFactsHash());
        Assert.Equal(BeastmasterJobFacts.FactsHash, BeastmasterJobFacts.ComputeFactsHash());
        Assert.Equal(MonkJobFacts.FactsHash, MonkJobFacts.ComputeFactsHash());
        Assert.Equal(DragoonJobFacts.FactsHash, DragoonJobFacts.ComputeFactsHash());
        Assert.Equal(NinjaJobFacts.FactsHash, NinjaJobFacts.ComputeFactsHash());
        Assert.Equal(SamuraiJobFacts.FactsHash, SamuraiJobFacts.ComputeFactsHash());
        Assert.Equal(ReaperJobFacts.FactsHash, ReaperJobFacts.ComputeFactsHash());
        Assert.Equal(ViperJobFacts.FactsHash, ViperJobFacts.ComputeFactsHash());
        Assert.Matches("^[0-9a-f]{64}$", JobCatalog.For(JobId.Pictomancer)!.FactsHash);
    }

    [Theory]
    [InlineData("BardAI")]
    [InlineData("MachinistAI")]
    [InlineData("WarriorAI")]
    [InlineData("WhiteMageAI")]
    [InlineData("PictomancerAI")]
    [InlineData("PaladinAI")]
    [InlineData("DarkKnightAI")]
    [InlineData("GunbreakerAI")]
    [InlineData("ScholarAI")]
    [InlineData("AstrologianAI")]
    [InlineData("SageAI")]
    [InlineData("DancerAI")]
    [InlineData("BlackMageAI")]
    [InlineData("SummonerAI")]
    [InlineData("RedMageAI")]
    [InlineData("BlueMageAI")]
    [InlineData("BeastmasterAI")]
    [InlineData("MonkAI")]
    [InlineData("DragoonAI")]
    [InlineData("NinjaAI")]
    [InlineData("SamuraiAI")]
    [InlineData("ReaperAI")]
    [InlineData("ViperAI")]
    public void AllProductionAcrsHaveSymmetricLocKeysChangelogAndDebugPanel(string folder)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, folder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = System.Runtime.Loader.AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var zhResource = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith(".loc.zh-CN.json", StringComparison.OrdinalIgnoreCase));
        var enResource = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith(".loc.en.json", StringComparison.OrdinalIgnoreCase));

        using var zhDoc = JsonDocument.Parse(assembly.GetManifestResourceStream(zhResource)!);
        using var enDoc = JsonDocument.Parse(assembly.GetManifestResourceStream(enResource)!);
        var zhKeys = zhDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var enKeys = enDoc.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(zhKeys.Except(enKeys, StringComparer.Ordinal));
        Assert.Empty(enKeys.Except(zhKeys, StringComparer.Ordinal));

        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId).Freeze();

        Assert.NotNull(rotation.Ui);
        Assert.NotEmpty(rotation.Ui.Changelog);
        Assert.NotEmpty(rotation.StandalonePanels);
        Assert.Contains(rotation.StandalonePanels, p => p is PriorityDebugPanelBase);

        foreach (var entry in rotation.Ui.Changelog)
        {
            Assert.Contains(entry.TitleKey, zhKeys);
            foreach (var itemKey in entry.ItemKeys)
                Assert.Contains(itemKey, zhKeys);
        }
        foreach (var ctrl in rotation.Ui.Controls.Concat(rotation.Ui.Settings))
        {
            Assert.Contains(ctrl.LabelKey, zhKeys);
            if (!string.IsNullOrEmpty(ctrl.ShortLabelKey))
                Assert.Contains(ctrl.ShortLabelKey, zhKeys);
            if (!string.IsNullOrEmpty(ctrl.SectionKey))
                Assert.Contains(ctrl.SectionKey, zhKeys);
            if (!string.IsNullOrEmpty(ctrl.DescriptionKey))
                Assert.Contains(ctrl.DescriptionKey, zhKeys);
        }
        foreach (var hk in rotation.Ui.Hotkeys)
            Assert.Contains(hk.LabelKey, zhKeys);
        foreach (var panel in rotation.StandalonePanels)
            Assert.Contains(panel.TitleKey, zhKeys);
    }

    private sealed class SpyCombatFrame(CombatFrame inner, bool? reachabilityResult) : ICombatFrame
    {
        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => inner.Statuses;
        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => reachabilityResult;
        public EncounterSnapshot Encounter => inner.Encounter;
        public ExecutionWindow ExecutionWindow => inner.ExecutionWindow;
        public CombatEventBatch Events => inner.Events;
        public ExecutionHistory ExecutionHistory => inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => inner.TargetMemory;
        public ActionStateIndex ActionIndex => inner.ActionIndex;
        public StatusIndex StatusIndex => inner.StatusIndex;
        public EntityIndex EntityIndex => inner.EntityIndex;
        public EnemyListSnapshot EnemyList => inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => inner.AoeTargeting;
        public bool AutoMitigationEnabled => inner.AutoMitigationEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
    }

    [Fact]
    public void TargetQueryCanReachTrustsNativeResultAndFallsBackToGeometryWhenNull()
    {
        var actionKey = new ActionCatalogKey("melee-skill");
        // 玩家在原点 (hitbox 0.5f)，近目标在 z=3 (hitbox 1f) -> 表面距 1.5y <= 3y；远目标在 z=10 -> 表面距 8.5y > 3y。
        var nearTarget = HostileEntity(TargetId, new(0, 0, 3));
        var farTarget = HostileEntity(TargetId + 1, new(0, 0, 10));
        var baseFrame = BaseFrame();

        var nativeFalseFrame = new SpyCombatFrame(baseFrame, reachabilityResult: false);
        Assert.False(TargetQuery.CanReach(nativeFalseFrame, actionKey, nearTarget, 3f));
        Assert.False(TargetQuery.CanReach(nativeFalseFrame, actionKey, nearTarget.ObjectId, withinGeometryRange: true));
        Assert.False(TargetQuery.IsReachableOrUnknown(nativeFalseFrame, actionKey, nearTarget.ObjectId));

        var nativeTrueFrame = new SpyCombatFrame(baseFrame, reachabilityResult: true);
        Assert.True(TargetQuery.CanReach(nativeTrueFrame, actionKey, farTarget, 3f));
        Assert.True(TargetQuery.CanReach(nativeTrueFrame, actionKey, farTarget.ObjectId, withinGeometryRange: false));
        Assert.True(TargetQuery.IsReachableOrUnknown(nativeTrueFrame, actionKey, farTarget.ObjectId));

        var nativeNullFrame = new SpyCombatFrame(baseFrame, reachabilityResult: null);
        Assert.True(TargetQuery.CanReach(nativeNullFrame, actionKey, nearTarget, 3f));
        Assert.False(TargetQuery.CanReach(nativeNullFrame, actionKey, farTarget, 3f));
        Assert.True(TargetQuery.CanReach(nativeNullFrame, actionKey, nearTarget.ObjectId, withinGeometryRange: true));
        Assert.False(TargetQuery.CanReach(nativeNullFrame, actionKey, farTarget.ObjectId, withinGeometryRange: false));
        Assert.True(TargetQuery.IsReachableOrUnknown(nativeNullFrame, actionKey, farTarget.ObjectId));
    }

    [Fact]
    public void SettingQueryReadsDeclaredValuesAndFallsBackWithoutThrowing()
    {
        var emptyContext = new ResolverContext(1, default);
        Assert.True(SettingQuery.ReadBoolOrDefault(emptyContext, "missing-bool", fallback: true));
        Assert.False(SettingQuery.ReadBoolOrDefault(null, "missing-bool", fallback: false));
        var lifecycleCtx = new LifecycleContext(1, default);
        Assert.True(SettingQuery.ReadBoolOrDefault(lifecycleCtx, "missing-bool", fallback: true));
        Assert.False(SettingQuery.ReadBoolOrDefault(lifecycleCtx, "missing-bool", fallback: false));
        Assert.Equal(15, SettingQuery.ReadIntOrDefault(emptyContext, "missing-int", fallback: 15));
        Assert.Equal("auto", SettingQuery.ReadOptionOrDefault(emptyContext, "missing-opt", fallback: "auto"));

        var declaredContext = new ResolverContext(
            1,
            default,
            new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["flag-true"] = SettingValue.FromBool(true),
                ["flag-false"] = SettingValue.FromBool(false),
                ["threshold"] = SettingValue.FromInt64(42),
                ["opener"] = SettingValue.FromOptionKey("2g100"),
            });

        Assert.True(SettingQuery.ReadBoolOrDefault(declaredContext, "flag-true", fallback: false));
        Assert.False(SettingQuery.ReadBoolOrDefault(declaredContext, "flag-false", fallback: true));
        Assert.Equal(42, SettingQuery.ReadIntOrDefault(declaredContext, "threshold", fallback: 10));
        Assert.Equal("2g100", SettingQuery.ReadOptionOrDefault(declaredContext, "opener", fallback: "auto"));

        // 类型不匹配时安全回退而不抛出 SettingAccessException。
        Assert.True(SettingQuery.ReadBoolOrDefault(declaredContext, "threshold", fallback: true));
        Assert.Equal(7, SettingQuery.ReadIntOrDefault(declaredContext, "flag-true", fallback: 7));
        Assert.Equal("auto", SettingQuery.ReadOptionOrDefault(declaredContext, "threshold", fallback: "auto"));
    }

    [Fact]
    public void DungeonTrashQueryDistinguishesBossDummyAndHealthyVsDyingPacks()
    {
        var trashTarget = HostileEntity(TargetId, new(0, 0, 3)) with { CurrentHp = 600_000, MaxHp = 1_000_000 };
        var dungeonEncounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with
        {
            IsHighEndDuty = false,
            IsDungeon = true,
            InBossBattle = false,
        };

        // 非迷宫 / Boss 战 / Boss 实体 / 木桩均不视为小怪。
        var nonDungeonFrame = BaseFrame() with { Encounter = dungeonEncounter with { IsDungeon = false } };
        Assert.False(DungeonTrashQuery.IsDungeonTrash(nonDungeonFrame, trashTarget));
        var nonDungeonMetrics = DungeonTrashQuery.Measure(nonDungeonFrame, trashTarget);
        Assert.False(nonDungeonMetrics.IsDungeonTrash);
        Assert.Equal(0, nonDungeonMetrics.AliveCombatEnemies);

        var bossBattleFrame = BaseFrame() with { Encounter = dungeonEncounter with { InBossBattle = true } };
        Assert.False(DungeonTrashQuery.IsDungeonTrash(bossBattleFrame, trashTarget));

        var dungeonFrame = BaseFrame() with { Encounter = dungeonEncounter };
        Assert.False(DungeonTrashQuery.IsDungeonTrash(dungeonFrame, trashTarget with { IsBoss = true }));
        Assert.False(DungeonTrashQuery.IsDungeonTrash(dungeonFrame, trashTarget with { IsDummy = true }));
        Assert.True(DungeonTrashQuery.IsDungeonTrash(dungeonFrame, trashTarget));

        // 健康 3 只怪群（60%, 70%, 50% -> avg 60%），排除未进战/死亡/不可选中实体。
        var healthyFrame = dungeonFrame with
        {
            Entities = new[]
            {
                trashTarget,
                HostileEntity(11, new(1, 0, 3)) with { CurrentHp = 700_000, MaxHp = 1_000_000 },
                HostileEntity(12, new(-1, 0, 3)) with { CurrentHp = 500_000, MaxHp = 1_000_000 },
                HostileEntity(13, new(5, 0, 3)) with { InCombat = false, CurrentHp = 100_000, MaxHp = 1_000_000 },
                HostileEntity(14, new(5, 0, 3)) with { IsDead = true, CurrentHp = 0, MaxHp = 1_000_000 },
                HostileEntity(15, new(5, 0, 3)) with { IsTargetable = false, CurrentHp = 100_000, MaxHp = 1_000_000 },
            },
        };
        var healthy = DungeonTrashQuery.Measure(healthyFrame, trashTarget);
        Assert.True(healthy.IsDungeonTrash);
        Assert.Equal(3, healthy.AliveCombatEnemies);
        Assert.Equal(60f, healthy.PackAvgHpPercent, precision: 2);
        Assert.Equal(60f, healthy.TargetHpPercent, precision: 2);
        Assert.True(healthy.HasHealthyPack());
        Assert.False(healthy.IsDyingPack());

        // 残血小怪收尾：2 只均 20% 血。
        var dyingTarget = trashTarget with { CurrentHp = 200_000, MaxHp = 1_000_000 };
        var dyingPackFrame = dungeonFrame with
        {
            Entities = new[]
            {
                dyingTarget,
                HostileEntity(11, new(1, 0, 3)) with { CurrentHp = 200_000, MaxHp = 1_000_000 },
            },
        };
        var dyingPack = DungeonTrashQuery.Measure(dyingPackFrame, dyingTarget);
        Assert.True(dyingPack.IsDungeonTrash);
        Assert.Equal(2, dyingPack.AliveCombatEnemies);
        Assert.Equal(20f, dyingPack.PackAvgHpPercent, precision: 2);
        Assert.False(dyingPack.HasHealthyPack());
        Assert.True(dyingPack.IsDyingPack());

        // 单只残血收尾：1 只 20% 血。
        var dyingSingleFrame = dungeonFrame with { Entities = new[] { dyingTarget } };
        var dyingSingle = DungeonTrashQuery.Measure(dyingSingleFrame, dyingTarget);
        Assert.Equal(1, dyingSingle.AliveCombatEnemies);
        Assert.False(dyingSingle.HasHealthyPack());
        Assert.True(dyingSingle.IsDyingPack());
    }

    [Fact]
    public void ChannelGuardHoldsActiveChannelsAndClearsWhenExpired()
    {
        uint[] channels = [PaladinJobFacts.PassageOfArmsStatus, 1231u];
        var idleFrame = BaseFrame();

        Assert.False(ChannelGuard.IsChanneling(idleFrame, PaladinJobFacts.PassageOfArmsStatus));
        Assert.False(ChannelGuard.IsChannelingAny(idleFrame, channels));
        Assert.Null(ChannelGuard.HoldIfChanneling(idleFrame, PaladinJobFacts.PassageOfArmsStatus));
        Assert.Null(ChannelGuard.HoldIfChannelingAny(idleFrame, channels));

        var expiredFrame = idleFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.PassageOfArmsStatus, PlayerId, 0, 1) },
        };
        Assert.False(ChannelGuard.IsChanneling(expiredFrame, PaladinJobFacts.PassageOfArmsStatus));
        Assert.Null(ChannelGuard.HoldIfChanneling(expiredFrame, PaladinJobFacts.PassageOfArmsStatus));

        var permanentFrame = idleFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.PassageOfArmsStatus, PlayerId, 0, 1) { IsPermanent = true } },
        };
        Assert.True(ChannelGuard.IsChanneling(permanentFrame, PaladinJobFacts.PassageOfArmsStatus));
        Assert.Equal(ResolverOutcome.StopLane, ChannelGuard.HoldIfChanneling(permanentFrame, PaladinJobFacts.PassageOfArmsStatus)?.Outcome);

        var activeFrame = idleFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.PassageOfArmsStatus, PlayerId, 4_000, 1) },
        };
        Assert.True(ChannelGuard.IsChanneling(activeFrame, PaladinJobFacts.PassageOfArmsStatus));
        Assert.True(ChannelGuard.IsChannelingAny(activeFrame, channels));
        Assert.Equal(ResolverOutcome.StopLane, ChannelGuard.HoldIfChanneling(activeFrame, PaladinJobFacts.PassageOfArmsStatus)?.Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ChannelGuard.HoldIfChannelingAny(activeFrame, channels)?.Outcome);

        var indefiniteFrame = idleFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, 1231u, PlayerId, null, 1) },
        };
        Assert.True(ChannelGuard.IsChannelingAny(indefiniteFrame, channels));
        Assert.Equal(ResolverOutcome.StopLane, ChannelGuard.HoldIfChannelingAny(indefiniteFrame, channels)?.Outcome);
    }

    [Fact]
    public void InterruptQueryPrioritizesCurrentTargetThenShortestRemainingCastAndRespectsGates()
    {
        var interject = PaladinActions.Interject;
        var readyForExplicitTarget = ReadyState(interject, interject.CanonicalId) with
        {
            IsUsable = false,
            IsOffCooldown = true,
            IsResourceSufficient = true,
        };

        var currentUncast = HostileEntity(10, new(0, 0, 2));
        var secondarySlow = HostileEntity(20, new(0, 0, 2.5f)) with
        {
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9001,
            CastRemainingMs = 2_400,
        };
        var secondaryFast = HostileEntity(21, new(0, 0, 2.5f)) with
        {
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9002,
            CastRemainingMs = 1_100,
        };
        var outOfRangeFast = HostileEntity(22, new(0, 0, 10)) with
        {
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9003,
            CastRemainingMs = 500,
        };
        var blockedFast = HostileEntity(23, new(0, 0, 2)) with
        {
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9004,
            CastRemainingMs = 400,
        };
        var uninterruptibleFast = HostileEntity(24, new(0, 0, 2)) with
        {
            IsCasting = true,
            IsCastInterruptible = false,
            CastActionId = 9005,
            CastRemainingMs = 300,
        };

        // 硬目标未读条时，仍可打断敌对列表内、射程内剩余时间最短且未被拉黑的可打断副目标。
        var secondaryFrame = BaseFrame() with
        {
            Player = BasePlayer(JobId.Paladin, 100, isDead: false),
            CurrentTarget = new(10),
            Entities = new[] { currentUncast, secondarySlow, secondaryFast, outOfRangeFast, blockedFast, uninterruptibleFast },
            EnemyList = new EnemyListSnapshot(Availability.Available, new[]
            {
                new EnemyListEntry(10, 100),
                new EnemyListEntry(20, 90),
                new EnemyListEntry(21, 90),
                new EnemyListEntry(22, 90),
                new EnemyListEntry(23, 90),
                new EnemyListEntry(24, 90),
            }),
            BlockedTargets = new[] { new BlockedTarget(23, 5_000) },
            ActionStates = new[] { readyForExplicitTarget },
        };
        var secondaryPick = InterruptQuery.TryInterrupt(secondaryFrame, interject, maxRangeYalms: 3f);
        Assert.NotNull(secondaryPick);
        Assert.Equal(ResolverOutcome.Execute, secondaryPick!.Value.Outcome);
        Assert.Equal(interject.Key, secondaryPick.Value.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(21ul), secondaryPick.Value.Intent.Target);

        // 限制 maxRemainingMs 时，跳过剩余时间过长的读条。
        Assert.Null(InterruptQuery.TryInterrupt(secondaryFrame, interject, maxRangeYalms: 3f, maxRemainingMs: 900));

        // 当前硬目标也在可读条打断集合内时，优先打断当前目标（即使副目标剩余时间更短）。
        var currentInterruptible = currentUncast with
        {
            IsCasting = true,
            IsCastInterruptible = true,
            CastActionId = 9006,
            CastRemainingMs = 2_800,
        };
        var currentPriorityFrame = secondaryFrame with
        {
            Entities = new[] { currentInterruptible, secondaryFast },
        };
        var currentPick = InterruptQuery.TryInterrupt(currentPriorityFrame, interject, maxRangeYalms: 3f);
        Assert.Equal(ActionTarget.ForObjectId(10ul), currentPick?.Intent.Target);
    }

    [Fact]
    public void MotionStateTrackerTracksSettlingUnsampledFramesTargetLossAndReset()
    {
        var tracker = new MotionStateTracker();

        // 从未采样到 IsMoving==true 时，离线帧 IsMoving==null 默认视为已停稳，保持向后兼容。
        var unsampledFrame = BaseFrame() with
        {
            Header = new(1_000, 1, 1),
            Player = BasePlayer(JobId.Paladin, 100, isDead: false) with { IsMoving = null },
        };
        Assert.Equal(long.MaxValue, tracker.StationaryDurationMs(unsampledFrame));
        Assert.True(tracker.IsSettled(unsampledFrame, 1_000));

        // 开始移动后立即清零停稳时长并累计移动时长。
        var moving1 = unsampledFrame with
        {
            Header = new(2_000, 2, 1),
            Player = unsampledFrame.Player with { IsMoving = true },
        };
        tracker.Observe(moving1, hasAttackTarget: true);
        Assert.Equal(0, tracker.StationaryDurationMs(moving1));
        Assert.False(tracker.IsSettled(moving1, 1_000));

        var moving2 = moving1 with { Header = new(2_600, 3, 1) };
        tracker.Observe(moving2, hasAttackTarget: false);
        Assert.Equal(600, tracker.MovingDurationMs(moving2));
        Assert.Equal(0, tracker.TargetLostDurationMs(moving2));

        var moving3 = moving2 with { Header = new(3_200, 4, 1) };
        tracker.Observe(moving3, hasAttackTarget: false);
        Assert.Equal(1_200, tracker.MovingDurationMs(moving3));
        Assert.Equal(600, tracker.TargetLostDurationMs(moving3));

        // 停步首帧静止时长为 0（未达 1000ms 阈值），同时恢复攻击目标清空失目标计时。
        var stopped1 = moving3 with
        {
            Header = new(3_500, 5, 1),
            Player = unsampledFrame.Player with { IsMoving = false },
        };
        tracker.Observe(stopped1, hasAttackTarget: true);
        Assert.Equal(0, tracker.StationaryDurationMs(stopped1));
        Assert.False(tracker.IsSettled(stopped1, 1_000));
        Assert.Equal(0, tracker.MovingDurationMs(stopped1));
        Assert.Equal(0, tracker.TargetLostDurationMs(stopped1));

        // 持续站定达到 1000ms 后判定停稳。
        var stopped2 = stopped1 with { Header = new(4_500, 6, 1) };
        tracker.Observe(stopped2, hasAttackTarget: true);
        Assert.Equal(1_000, tracker.StationaryDurationMs(stopped2));
        Assert.True(tracker.IsSettled(stopped2, 1_000));

        // Reset 清零所有锚点。
        tracker.Reset();
        Assert.Equal(0, tracker.StationaryDurationMs(stopped2));
        Assert.False(tracker.IsSettled(stopped2, 1_000));

        // 时间戳回退、会话切换、切换副本区域与角色死亡均应重置停稳锚点。
        var t0 = BaseFrame() with
        {
            Header = new(10_000, 1, 100),
            Encounter = BaseFrame().Encounter with { TerritoryId = 10 },
            Player = BasePlayer(JobId.Paladin, 100, isDead: false) with { IsMoving = false },
        };
        tracker.Observe(t0, hasAttackTarget: true);
        var settledAt12s = t0 with { Header = new(12_000, 2, 100) };
        tracker.Observe(settledAt12s, hasAttackTarget: true);
        Assert.True(tracker.IsSettled(settledAt12s, 1_000));

        // 1) 时间戳回退：重置锚点后停稳时长归零。
        var regressed = t0 with { Header = new(8_000, 3, 100) };
        tracker.Observe(regressed, hasAttackTarget: true);
        Assert.Equal(0, tracker.StationaryDurationMs(regressed));

        tracker.Observe(t0 with { Header = new(11_000, 4, 100) }, hasAttackTarget: true);
        Assert.True(tracker.IsSettled(t0 with { Header = new(12_500, 5, 100) }, 1_000));

        // 2) 会话 ID 变化：重置锚点。
        var newSession = t0 with { Header = new(13_000, 6, 101) };
        tracker.Observe(newSession, hasAttackTarget: true);
        Assert.Equal(0, tracker.StationaryDurationMs(newSession));

        // 3) 区域 ID 变化：重置锚点。
        tracker.Observe(newSession with { Header = new(14_500, 7, 101) }, hasAttackTarget: true);
        Assert.True(tracker.IsSettled(newSession with { Header = new(14_500, 7, 101) }, 1_000));
        var newTerritory = newSession with
        {
            Header = new(15_000, 8, 101),
            Encounter = newSession.Encounter with { TerritoryId = 20 },
        };
        tracker.Observe(newTerritory, hasAttackTarget: true);
        Assert.Equal(0, tracker.StationaryDurationMs(newTerritory));

        // 4) 死亡清空停稳锚点，复活首帧不直接继承前一条命的停稳计时。
        tracker.Observe(newTerritory with { Header = new(16_500, 9, 101) }, hasAttackTarget: true);
        Assert.True(tracker.IsSettled(newTerritory with { Header = new(16_500, 9, 101) }, 1_000));
        var deadFrame = newTerritory with
        {
            Header = new(17_000, 10, 101),
            Player = newTerritory.Player with { IsDead = true },
        };
        tracker.Observe(deadFrame, hasAttackTarget: false);
        var respawnFrame = newTerritory with { Header = new(17_500, 11, 101) };
        tracker.Observe(respawnFrame, hasAttackTarget: false);
        Assert.Equal(0, tracker.StationaryDurationMs(respawnFrame));

        // 5) 移动中切为 IsMoving == null 时清零移动锚点，保留离线无移动采样兼容性。
        var movingBeforeNull = respawnFrame with
        {
            Header = new(18_000, 12, 101),
            Player = respawnFrame.Player with { IsMoving = true },
        };
        tracker.Observe(movingBeforeNull, hasAttackTarget: true);
        var nullAfterMoving = movingBeforeNull with
        {
            Header = new(19_000, 13, 101),
            Player = movingBeforeNull.Player with { IsMoving = null },
        };
        tracker.Observe(nullAfterMoving, hasAttackTarget: true);
        Assert.Equal(0, tracker.MovingDurationMs(nullAfterMoving));
        Assert.True(tracker.IsSettled(nullAfterMoving, 1_000));
    }

    [Fact]
    public void TankTrashMitigationSetRotatesMutuallyExclusivelyAndRespectsLocksAndBoss()
    {
        var majorStatuses = new[] { PaladinJobFacts.SentinelStatus, PaladinJobFacts.GuardianStatus };
        var invulnStatuses = new[] { PaladinJobFacts.HallowedGroundStatus };
        var set = new TankTrashMitigationSet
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
            InvulnStatuses = invulnStatuses,
        };

        var trashPack = new[]
        {
            HostileEntity(11, new(1, 0, 2)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
            HostileEntity(12, new(-1, 0, 2)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
            HostileEntity(13, new(2, 0, -1)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
            HostileEntity(14, new(-2, 0, -1)) with { IsBoss = false, IsDummy = false, CurrentHp = 800_000, MaxHp = 1_000_000 },
        };
        ActionStateSnapshot[] allReady =
        [
            ReadyState(PaladinActions.Sentinel, PaladinActions.GuardianId),
            ReadyState(PaladinActions.Rampart, PaladinActions.Rampart.CanonicalId),
            ReadyState(PaladinActions.ArmsLength, PaladinActions.ArmsLength.CanonicalId),
            ReadyState(PaladinActions.Bulwark, PaladinActions.Bulwark.CanonicalId),
            ReadyState(PaladinActions.Reprisal, PaladinActions.Reprisal.CanonicalId),
        ];

        var settledFrame = BaseFrame() with
        {
            Header = new(2_000, 10, 1),
            Player = BasePlayer(JobId.Paladin, 100, isDead: false),
            Encounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with
            {
                IsHighEndDuty = false,
                IsDungeon = true,
                InBossBattle = false,
            },
            Entities = trashPack,
            ActionStates = allReady,
            AutoMitigationEnabled = true,
        };

        // 未停稳或移动中不开小怪减伤。
        Assert.Null(TankMitigationPlanner.TrashMitigation(settledFrame, in set, isSettled: false));
        Assert.Null(TankMitigationPlanner.TrashMitigation(
            settledFrame with { Player = settledFrame.Player with { IsMoving = true } },
            in set,
            isSettled: true));

        // 停稳轮转顺序：120s 大减 -> 铁壁 -> 亲疏 -> 次级 -> 雪仇。
        Assert.Equal(PaladinActions.Sentinel.Key, TankMitigationPlanner.TrashMitigation(settledFrame, in set, true)?.Intent.ActionKey);

        var rampartTurn = settledFrame with
        {
            ActionStates = new[] { allReady[1], allReady[2], allReady[3], allReady[4] },
        };
        Assert.Equal(PaladinActions.Rampart.Key, TankMitigationPlanner.TrashMitigation(rampartTurn, in set, true)?.Intent.ActionKey);

        var armsTurn = settledFrame with
        {
            ActionStates = new[] { allReady[2], allReady[3], allReady[4] },
        };
        Assert.Equal(PaladinActions.ArmsLength.Key, TankMitigationPlanner.TrashMitigation(armsTurn, in set, true)?.Intent.ActionKey);

        var secondaryTurn = settledFrame with
        {
            ActionStates = new[] { allReady[3], allReady[4] },
        };
        Assert.Equal(PaladinActions.Bulwark.Key, TankMitigationPlanner.TrashMitigation(secondaryTurn, in set, true)?.Intent.ActionKey);

        var reprisalTurn = settledFrame with
        {
            ActionStates = new[] { allReady[4] },
        };
        Assert.Equal(PaladinActions.Reprisal.Key, TankMitigationPlanner.TrashMitigation(reprisalTurn, in set, true)?.Intent.ActionKey);

        // 1500ms 最近施放互斥锁与无敌状态锁：刚交过任意一件时禁止同组连开。
        var recentMajorFrame = rampartTurn with
        {
            ExecutionHistory = new ExecutionHistory(
                new[]
                {
                    new ExecutionHistoryEntry(
                        1, new(1, 1), null, PaladinActions.Sentinel.Key, PaladinActions.GuardianId,
                        PlayerId, PlayerId, null, 1_500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.ActionEffect)
                }),
        };
        Assert.Null(TankMitigationPlanner.TrashMitigation(recentMajorFrame, in set, true));

        var invulnFrame = settledFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, PaladinJobFacts.HallowedGroundStatus, PlayerId, 5_000, 1) },
        };
        Assert.Null(TankMitigationPlanner.TrashMitigation(invulnFrame, in set, true));

        // 存在进战 Boss 时立即退出小怪减伤。
        var bossMixedFrame = settledFrame with
        {
            Entities = trashPack.Append(HostileEntity(99, new(0, 0, 15)) with { IsBoss = true, InCombat = true }).ToArray(),
        };
        Assert.Null(TankMitigationPlanner.TrashMitigation(bossMixedFrame, in set, true));
    }

    [Fact]
    public void HealerStatusQueryDetectsLivingDeadWalkingDeadHolmgangAndShieldBarriers()
    {
        var baseFrame = BaseFrame();

        Assert.False(HealerStatusQuery.HasLivingDead(baseFrame, 20));
        Assert.False(HealerStatusQuery.HasWalkingDead(baseFrame, 20, out _));
        Assert.False(HealerStatusQuery.HasHolmgang(baseFrame, 20));
        Assert.False(HealerStatusQuery.HasShieldBarrier(baseFrame, 20));

        var livingDeadFrame = baseFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(20, HealerStatusQuery.DarkKnightLivingDeadStatus, 20, 6_000, 1),
                new StatusSnapshot(21, HealerStatusQuery.WarriorHolmgangStatus, 21, 5_000, 1),
            },
        };
        Assert.True(HealerStatusQuery.HasLivingDead(livingDeadFrame, 20));
        Assert.False(HealerStatusQuery.HasWalkingDead(livingDeadFrame, 20, out _));
        Assert.True(HealerStatusQuery.HasHolmgang(livingDeadFrame, 21));

        var walkingDeadFrame = baseFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(20, HealerStatusQuery.DarkKnightWalkingDeadStatus, 20, 4_200, 1),
            },
        };
        Assert.True(HealerStatusQuery.HasWalkingDead(walkingDeadFrame, 20, out var remaining));
        Assert.Equal(4_200, remaining);

        var shieldFrame = baseFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(20, HealerStatusQuery.ScholarGalvanizeStatus, 30, 12_000, 1),
                new StatusSnapshot(21, HealerStatusQuery.SageEukrasianDiagnosisStatus, 31, 3_000, 1),
                new StatusSnapshot(22, HealerStatusQuery.SageEukrasianPrognosisStatus, 31, 20_000, 1),
            },
        };
        Assert.True(HealerStatusQuery.HasShieldBarrier(shieldFrame, 20, 10_000));
        Assert.False(HealerStatusQuery.HasShieldBarrier(shieldFrame, 21, 5_000));
        Assert.True(HealerStatusQuery.HasShieldBarrier(shieldFrame, 21, 2_000));
        Assert.True(HealerStatusQuery.HasShieldBarrier(shieldFrame, 22, 15_000));
    }

    // 三条同键状态，唯一的桶指向 0 → 1 → 2。
    private static readonly StatusIndex ThreeMatchingStatuses = new(new[] { 1 }, new[] { 1, 2, -1 }, 0);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HealerStatusQueryHandlesDuplicateStatuses(bool indexed)
    {
        CombatFrame Frame(uint id, long? first, long? second, long? third) => BaseFrame() with
        {
            Statuses = new[]
            {
                new StatusSnapshot(20, id, 30, first, 1),
                new StatusSnapshot(20, id, 31, second, 1),
                new StatusSnapshot(20, id, 32, third, 1),
            },
            StatusIndex = indexed ? ThreeMatchingStatuses : default,
        };

        const uint walkingDead = HealerStatusQuery.DarkKnightWalkingDeadStatus;
        var walking = Frame(walkingDead, -1, 4_200, -1);
        Assert.True(HealerStatusQuery.HasWalkingDead(walking, 20, out var remaining));
        Assert.Equal(4_200, remaining);
        Assert.False(HealerStatusQuery.HasWalkingDead(walking, 21, out remaining));
        Assert.Equal(0, remaining);

        Assert.True(HealerStatusQuery.HasWalkingDead(Frame(walkingDead, -1, 4_200, 8_000), 20, out remaining));
        Assert.Equal(8_000, remaining);
        Assert.True(HealerStatusQuery.HasWalkingDead(Frame(walkingDead, -1, 8_000, 4_200), 20, out remaining));
        Assert.Equal(8_000, remaining);
        Assert.True(HealerStatusQuery.HasWalkingDead(Frame(walkingDead, -1, 4_200, null), 20, out remaining));
        Assert.Equal(long.MaxValue, remaining);

        Assert.True(HealerStatusQuery.HasLivingDead(Frame(HealerStatusQuery.DarkKnightLivingDeadStatus, 0, null, -1), 20));
        Assert.True(HealerStatusQuery.HasHolmgang(Frame(HealerStatusQuery.WarriorHolmgangStatus, -1, 0, 1), 20));

        var shield = Frame(HealerStatusQuery.ScholarGalvanizeStatus, 500, 0, 2_500);
        Assert.True(HealerStatusQuery.HasShieldBarrier(shield, 20, 2_500));
        Assert.False(HealerStatusQuery.HasShieldBarrier(shield, 20, 2_501));
        Assert.False(HealerStatusQuery.HasShieldBarrier(Frame(HealerStatusQuery.SageEukrasianDiagnosisStatus, 0, -1, 0), 20));
        Assert.True(HealerStatusQuery.HasShieldBarrier(Frame(HealerStatusQuery.SageEukrasianPrognosisStatus, 0, -1, null), 20, 2_500));
    }

    [Fact]
    public void TargetsLocalPlayerAndDpsMitigationCallbacksSkipSelfShieldsForNonSelfSpread()
    {
        var baseFrame = BaseFrame();
        Assert.True(RangedMitigationQuery.TargetsLocalPlayer(baseFrame, new MitigationRequest(20, 100, 3_000)));
        Assert.False(RangedMitigationQuery.TargetsLocalPlayer(baseFrame,
            new MitigationRequest(20, 100, 3_000) { TargetObjectId = 2 }));
        Assert.False(RangedMitigationQuery.TargetsLocalPlayer(baseFrame,
            new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.TankBuster, MarkerTargetObjectId = 2 }));
        Assert.False(RangedMitigationQuery.TargetsLocalPlayer(baseFrame,
            new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.Spread, MarkerTargetObjectId = 2 }));
        Assert.True(RangedMitigationQuery.TargetsLocalPlayer(baseFrame,
            new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.Spread, MarkerTargetObjectId = PlayerId }));
        Assert.True(RangedMitigationQuery.TargetsLocalPlayer(baseFrame,
            new MitigationRequest(0, 0, 3_000) { MarkerKind = DamageMarkerKind.Stack, MarkerTargetObjectId = 2 }));

        // 非自身点名的分散波次：近战无法牵制时不空放自保盾；自身被点名或分摊时才交自保盾。
        WithLoadedPackage("SamuraiAI", null, (_, rotation) =>
        {
            var thirdEye = rotation.ActionCatalog.Entries.Single(e => e.CanonicalId == SamuraiActions.ThirdEye.CanonicalId);
            var samFrame = baseFrame with
            {
                Player = BasePlayer(JobId.Samurai, 100, isDead: false),
                ActionStates = new[] { ReadyState(thirdEye, SamuraiActions.TengentsuId) }
            };
            var ui = Assert.IsType<RotationUi>(rotation.Ui);
            var ctx = new ResolverContext(1, default, ui.Controls.Concat(ui.Settings).ToDictionary(c => c.Key, c => c.DefaultValue));

            var spreadOther = new MitigationRequest(0, 0, 3_000)
            {
                MarkerKind = DamageMarkerKind.Spread,
                MarkerTargetObjectId = 2
            };
            Assert.Null(rotation.Mitigation!(samFrame, ctx, spreadOther));

            var spreadSelf = spreadOther with { MarkerTargetObjectId = PlayerId };
            Assert.Equal(thirdEye.Key, rotation.Mitigation!(samFrame, ctx, spreadSelf)?.ActionKey);

            var stackOther = new MitigationRequest(0, 0, 3_000)
            {
                MarkerKind = DamageMarkerKind.Stack,
                MarkerTargetObjectId = 2
            };
            Assert.Equal(thirdEye.Key, rotation.Mitigation!(samFrame, ctx, stackOther)?.ActionKey);
        });
    }

    [Fact]
    public void BurstWindowSnapshotReadConsumesWorldHintsVulnerabilityWindow()
    {
        var target = HostileEntity(TargetId, new(0, 0, 5)) with { IsBoss = true };
        var soloPlayer = BasePlayer(JobId.Warrior, 100, isDead: false);
        var soloEncounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with
        {
            InCombat = true,
            CombatElapsedMs = 30_000
        };
        var baseFrame = BaseFrame() with
        {
            Player = soloPlayer,
            Encounter = soloEncounter,
            Party = Array.Empty<PartyMemberSnapshot>(),
            Entities = new[] { target },
            CurrentTarget = new(TargetId)
        };
        var opts = new BurstWindowOptions(CarryHorizonMs: 15_000);

        // 易伤激活中：即使没有团辅队友且未进自身爆发，也识别为正在易伤倾泻期。
        var activeVulnFrame = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextVulnerableInMs = 0, NextVulnerableEndInMs = 12_000 }
        };
        var activeBurst = BurstWindowSnapshot.Read(
            activeVulnFrame, target, timeline: null, 30_000, default, inOwnBurst: false, ownMajorCdRemainingMs: null, in opts);
        Assert.Equal(12_000L, activeBurst.RemainingMs);
        Assert.Null(activeBurst.ExpectedInMs);

        // 易伤 8 秒后开启：识别为即将开窗以攒资源。
        var upcomingVulnFrame = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextVulnerableInMs = 8_000, NextVulnerableEndInMs = 20_000 }
        };
        var upcomingBurst = BurstWindowSnapshot.Read(
            upcomingVulnFrame, target, timeline: null, 30_000, default, inOwnBurst: false, ownMajorCdRemainingMs: null, in opts);
        Assert.Equal(0L, upcomingBurst.RemainingMs);
        Assert.Equal(8_000L, upcomingBurst.ExpectedInMs);

        // WorldHints 不可用时保持原样降级。
        var unavailableFrame = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = false, NextVulnerableInMs = 0, NextVulnerableEndInMs = 12_000 }
        };
        var degraded = BurstWindowSnapshot.Read(
            unavailableFrame, target, timeline: null, 30_000, default, inOwnBurst: false, ownMajorCdRemainingMs: null, in opts);
        Assert.Equal(0L, degraded.RemainingMs);
        Assert.Null(degraded.ExpectedInMs);
    }

    [Fact]
    public void SharedMeleeHelpersHandleRejectionBackoffDyingAddHardcastCancelAndIncomingHits()
    {
        var baseFrame = BaseFrame() with
        {
            Header = new(5_000, 1, 1),
            Encounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with { InCombat = true },
        };

        // 1. PendingEffectQuery.WasActionRecentlyRejected：窗口内 Rejected 返回 true，超时或 Confirmed 返回 false。
        var gyotenKey = SamuraiActions.Gyoten.Key;
        var rejectedEntry = new ExecutionHistoryEntry(
            Sequence: 1,
            AttemptId: new AttemptId(1, 1),
            RequestId: null,
            ActionKey: gyotenKey,
            ActualId: SamuraiActions.Gyoten.CanonicalId,
            ActorObjectId: PlayerId,
            TargetObjectId: TargetId,
            TargetLocationYalms: null,
            OccurredAtMs: 4_700,
            State: ExecutionHistoryState.Rejected,
            Evidence: ExecutionEvidenceKind.HostCancellation);
        var rejectedFrame = baseFrame with { ExecutionHistory = new ExecutionHistory(new[] { rejectedEntry }) };
        Assert.True(PendingEffectQuery.WasActionRecentlyRejected(rejectedFrame, gyotenKey, 500));
        Assert.False(PendingEffectQuery.WasActionRecentlyRejected(rejectedFrame with { Header = new(5_300, 1, 1) }, gyotenKey, 500));
        var confirmedFrame = baseFrame with
        {
            ExecutionHistory = new ExecutionHistory(new[] { rejectedEntry with { State = ExecutionHistoryState.Confirmed } })
        };
        Assert.False(PendingEffectQuery.WasActionRecentlyRejected(confirmedFrame, gyotenKey, 500));

        // 2. TargetQuery.IsDyingNonBossTarget：非首领/非木桩/非玩家且血量 <= 10% 返回 true。
        var dyingAdd = HostileEntity(TargetId, new(0, 0, 2)) with { CurrentHp = 80_000, MaxHp = 1_000_000, IsBoss = false, IsDummy = false, IsPlayerCharacter = false };
        Assert.True(TargetQuery.IsDyingNonBossTarget(in dyingAdd));
        Assert.False(TargetQuery.IsDyingNonBossTarget(dyingAdd with { IsBoss = true }));
        Assert.False(TargetQuery.IsDyingNonBossTarget(dyingAdd with { IsDummy = true }));
        Assert.False(TargetQuery.IsDyingNonBossTarget(dyingAdd with { CurrentHp = 500_000 }));

        // 3. HardcastGuard + CastCancelTracker：校验 MaxCastTimeMs 与断条后移动压力防抖（默认未 Reset 结构安全）。
        var tracker = default(CastCancelTracker);
        Assert.Equal(long.MinValue, tracker.LastCastCancelledAtMs);
        var tightCastFrame = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 900 }
        };
        Assert.True(HardcastGuard.CannotHardcast(tightCastFrame, 1_300));
        Assert.False(HardcastGuard.CannotHardcast(tightCastFrame with { WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 1_500 } }, 1_300));

        var cancelEvent = new CombatEvent(CombatEventKind.CastCancelled, PlayerId, ReaperJobFacts.CommunioId, 5_000, 0, 1);
        var cancelFrame = baseFrame with
        {
            Events = new CombatEventBatch(4_900, 5_000, new EventLoss(EventLossKind.Complete, null), new[] { cancelEvent })
        };
        tracker.Observe(cancelFrame, [ReaperJobFacts.CommunioId]);
        Assert.Equal(5_000, tracker.LastCastCancelledAtMs);

        var movePressureFrame = baseFrame with
        {
            Header = new(5_200, 1, 1),
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 2_000 }
        };
        Assert.True(HardcastGuard.CannotHardcast(movePressureFrame, 1_300, tracker.LastCastCancelledAtMs));
        Assert.False(HardcastGuard.CannotHardcast(movePressureFrame with { Header = new(5_600, 1, 1) }, 1_300, tracker.LastCastCancelledAtMs));

        // 3b. 活跃 WorldHints 下刚强断条后即使脚下暂时安全，也有 250ms 无条件退避（防同拍双断条），临近特殊模式保留完整 450ms 宽限；
        //     而离线无 WorldHints 时保留立即可重试语义。
        var calmAfterCancel = baseFrame with
        {
            Header = new(5_150, 1, 1),
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 2_000 }
        };
        Assert.True(HardcastGuard.CannotHardcast(calmAfterCancel, 1_300, tracker.LastCastCancelledAtMs));
        Assert.False(HardcastGuard.CannotHardcast(calmAfterCancel with { Header = new(5_300, 1, 1) }, 1_300, tracker.LastCastCancelledAtMs));
        var specialAfterCancel = calmAfterCancel with
        {
            Header = new(5_400, 1, 1),
            WorldHints = calmAfterCancel.WorldHints with { ImminentSpecialMode = WorldSpecialMode.Pyretic }
        };
        Assert.True(HardcastGuard.CannotHardcast(specialAfterCancel, 1_300, tracker.LastCastCancelledAtMs));
        Assert.False(HardcastGuard.CannotHardcast(specialAfterCancel with { Header = new(5_500, 1, 1) }, 1_300, tracker.LastCastCancelledAtMs));
        Assert.False(HardcastGuard.CannotHardcast(calmAfterCancel with { WorldHints = default }, 1_300, tracker.LastCastCancelledAtMs));

        // 4. MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs & TrySelectFeint(isPreparation)。
        var raidwideFrame = baseFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 2_000 }
        };
        Assert.True(MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(raidwideFrame, null, 5_000, 450, 4_400, out var ttiMs));
        Assert.Equal(2_000, ttiMs);
        Assert.False(MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(raidwideFrame, null, 5_000, 450, 1_500, out _));

        var feintFrame = baseFrame with
        {
            Entities = new[] { HostileEntity(TargetId, new(0, 0, 2)) },
            EnemyList = new EnemyListSnapshot(Availability.Available, new[] { new EnemyListEntry(TargetId, 100) }),
            ActionStates = new[] { ReadyState(ReaperActions.Feint, ReaperActions.Feint.CanonicalId) },
        };
        var req = new MitigationRequest(TargetId, 100, 7_500);
        Assert.True(MeleeMitigationQuery.TrySelectFeint(feintFrame, in req, in ReaperActions.Feint, ReaperJobFacts.FeintRange, ReaperJobFacts.FeintStatus, out var feintNormal));
        Assert.False(feintNormal.IsPreparation);
        Assert.True(MeleeMitigationQuery.TrySelectFeint(feintFrame, in req, in ReaperActions.Feint, ReaperJobFacts.FeintRange, ReaperJobFacts.FeintStatus, out var feintPrep, isPreparation: true));
        Assert.True(feintPrep.IsPreparation);
    }

    [Fact]
    public void AcrTimelineViewPhaseGraphGuardsInstanceTargetWindowAndDespawn()
    {
        TimelineTarget[] targets =
        [
            new TimelineTarget("king_thordan", 12604u, TimelineTargetRole.Focus, 146_520L, 324_844L, [new(146_520L, 180_282L)])
        ];
        var phaseGraph = new TimelinePhaseGraph(
            "p1-door",
            [
                new TimelinePhase("p1-door", "Door", null, [], [], [], []),
                new TimelinePhase("p1", "Thordan", null, [], [], [], [])
            ]);

        var phaseSchedule = new TimelineSchedule(1_100_000L, [], [], targets, [], [], phaseGraph);
        var phaseView = new AcrTimelineView();
        phaseView.SetSchedule(phaseSchedule);

        Assert.True(phaseView.HasPhaseGraph);
        Assert.Equal((null, long.MaxValue), phaseView.TargetWindow(12604u, 5_000L));
        Assert.Null(phaseView.TargetDespawnMs(12604u));
        Assert.Null(phaseView.TargetDespawnMs(12604u, 5_000L));

        // 无相位图静态时间轴仍保持原有目标窗口与退场时间查询语义。
        var staticSchedule = new TimelineSchedule(400_000L, [], [], targets, [], []);
        var staticView = new AcrTimelineView();
        staticView.SetSchedule(staticSchedule);

        Assert.False(staticView.HasPhaseGraph);
        Assert.Equal((null, 0L), staticView.TargetWindow(12604u, 5_000L));
        Assert.Equal((324_844L, 20_282L), staticView.TargetWindow(12604u, 160_000L));
        Assert.Equal(324_844L, staticView.TargetDespawnMs(12604u));
        Assert.Equal(324_844L, staticView.TargetDespawnMs(12604u, 160_000L));
    }

    [Fact]
    public void AcrTimelineViewPhaseGraphGuardsFightRemainingAndStaticOvertimeFallsBackToUnknown()
    {
        var noEnrageGraph = new TimelinePhaseGraph(
            "p5",
            [new TimelinePhase("p5", "Finale", null, [], [], [], [])]);
        var noEnrageSchedule = new TimelineSchedule(515_000L, [], [], [], [], [], noEnrageGraph);
        var view = new AcrTimelineView();
        var lateTimeline = new PhaseTimeline(noEnrageSchedule, new TimelinePhaseState("p5", 140_000L, 4));
        view.Refresh(lateTimeline);

        Assert.True(view.HasPhaseGraph);
        Assert.Null(view.FightEndMs);
        Assert.Equal(long.MaxValue, view.FightRemainingMs(512_500L));
        Assert.Equal(long.MaxValue, view.FightRemainingMs(540_000L));

        // 稳态重复查询零堆分配。
        var beforeAlloc = GC.GetAllocatedBytesForCurrentThread();
        _ = view.FightRemainingMs(540_000L);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - beforeAlloc);

        // 相位图仅在当前阶段存在尚未结算的 Enrage 事件时返回剩余狂暴时间。
        var enrageEvent = new TimelineEncounterEvent(
            "p5_enrage", 150_000L, 9999, "Enrage", 10_000L, 10_000L,
            TimelineEncounterEventKind.Enrage, TimelineDamageType.Magical, TimelineEventSeverity.Lethal, "p5");
        var enrageGraph = new TimelinePhaseGraph(
            "p5",
            [new TimelinePhase("p5", "Finale", null, [], [enrageEvent], [], [])]);
        var enrageSchedule = new TimelineSchedule(515_000L, [], [], [], [], [], enrageGraph);

        view.Refresh(new PhaseTimeline(enrageSchedule, new TimelinePhaseState("p5", 155_000L, 4)));
        Assert.Null(view.FightEndMs);
        Assert.Equal(5_000L, view.FightRemainingMs(510_000L));

        view.Refresh(new PhaseTimeline(enrageSchedule, new TimelinePhaseState("p5", 160_000L, 4)));
        Assert.Equal(long.MaxValue, view.FightRemainingMs(515_000L));
        view.Refresh(new PhaseTimeline(enrageSchedule, new TimelinePhaseState("p5", 165_000L, 4)));
        Assert.Equal(long.MaxValue, view.FightRemainingMs(520_000L));

        // 静态无相位图时间轴：终战前返回剩余时长，超时仍在战斗时回退 long.MaxValue 而非死锁 0。
        var staticSchedule = new TimelineSchedule(120_000L, [], [], [], [], []);
        view.Refresh(new StaticTimeline(staticSchedule));
        Assert.False(view.HasPhaseGraph);
        Assert.Equal(120_000L, view.FightEndMs);
        Assert.Equal(10_000L, view.FightRemainingMs(110_000L));
        Assert.Equal(0L, view.FightRemainingMs(120_000L));
        Assert.Equal(long.MaxValue, view.FightRemainingMs(120_001L));
    }

    [Fact]
    public void MitigationTimingCanDeferOneGcdRespectsWeaveCapacityAndGcdRemaining()
    {
        var singleWeave = new ExecutionWindow(
            GcdCycle: 1, GcdDurationMs: 1_500, GcdRemainingMs: 800, GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0, EstimatedLatencyMs: 80, SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600, WeavesThatFit: 1, AllowedWeaves: 1,
            ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
            RemainingWeaveCapacity: 1, CanSubmitGcd: false, OgcdQueueOpen: true, CanSubmitOgcd: true,
            SecondHalfOpen: false, ClosedForCycle: false);
        // 800 + 600 + 80 + 100 + 650 = 2230ms
        Assert.True(MitigationTiming.CanDeferOneGcd(in singleWeave, 2_900L));
        Assert.False(MitigationTiming.CanDeferOneGcd(in singleWeave, 2_230L));
        Assert.False(MitigationTiming.CanDeferOneGcd(in singleWeave, 1_800L));

        // 2.5s 双插窗剩 >=2 插槽时只需等待本 GCD 第二插槽（600 + 80 + 100 + 650 = 1430ms）。
        var doubleWeave = singleWeave with { GcdDurationMs = 2_500, GcdRemainingMs = 1_800, WeavesThatFit = 2, AllowedWeaves = 2, RemainingWeaveCapacity = 2 };
        Assert.True(MitigationTiming.CanDeferOneGcd(in doubleWeave, 1_600L));
        Assert.False(MitigationTiming.CanDeferOneGcd(in doubleWeave, 1_400L));

        // 指定真实动作生效延迟的重载正常委派。
        Assert.True(MitigationTiming.CanDeferOneGcdForAction(in singleWeave, 3_000L, ReaperActions.Feint.CanonicalId));
        Assert.False(MitigationTiming.CanDeferOneGcdForAction(in singleWeave, 1_500L, ReaperActions.Feint.CanonicalId));
    }

    [Fact]
    public void DungeonTrashQueryIsDyingDungeonBossAndPackOrBossHonorAllGuards()
    {
        var dungeonBossEncounter = BaseEncounter(isPvp: false, isSynced: false, syncedLevel: null) with
        {
            InCombat = true,
            IsDungeon = true,
            InBossBattle = true
        };
        var dyingBoss = HostileEntity(TargetId, new(0, 0, 2)) with { IsBoss = true, CurrentHp = 40_000, MaxHp = 1_000_000 };
        var healthyBoss = dyingBoss with { CurrentHp = 200_000 };
        var dummyBoss = dyingBoss with { IsDummy = true };

        var bossFrame = BaseFrame() with { Encounter = dungeonBossEncounter, Entities = new[] { dyingBoss } };
        Assert.True(DungeonTrashQuery.IsDyingDungeonBoss(bossFrame, in dyingBoss, long.MaxValue));
        Assert.True(DungeonTrashQuery.IsDyingDungeonPackOrBoss(bossFrame, in dyingBoss, long.MaxValue));
        Assert.False(DungeonTrashQuery.IsDyingDungeonBoss(bossFrame, in healthyBoss, long.MaxValue));
        Assert.False(DungeonTrashQuery.IsDyingDungeonBoss(bossFrame, in dummyBoss, long.MaxValue));

        // 关闭四人本留爆发开关、有时间轴剩余时间、或非四人本均不得触发。
        Assert.False(DungeonTrashQuery.IsDyingDungeonBoss(bossFrame with { DungeonSaveBurstDisabled = true }, in dyingBoss, long.MaxValue));
        Assert.False(DungeonTrashQuery.IsDyingDungeonPackOrBoss(bossFrame with { DungeonSaveBurstDisabled = true }, in dyingBoss, long.MaxValue));
        Assert.False(DungeonTrashQuery.IsDyingDungeonBoss(bossFrame, in dyingBoss, 30_000L));
        Assert.False(DungeonTrashQuery.IsDyingDungeonBoss(bossFrame with { Encounter = dungeonBossEncounter with { IsDungeon = false } }, in dyingBoss, long.MaxValue));

        // 健康四人本小怪波次中选中单只 3% 血量小怪：不得误判为残血 Boss 或残血波次。
        var trashEncounter = dungeonBossEncounter with { InBossBattle = false };
        var lowTrash = HostileEntity(TargetId, new(0, 0, 2)) with { IsBoss = false, CurrentHp = 3_000, MaxHp = 100_000, InCombat = true };
        var healthyTrashA = HostileEntity(TargetId + 1, new(1, 0, 2)) with { IsBoss = false, CurrentHp = 95_000, MaxHp = 100_000, InCombat = true };
        var healthyTrashB = HostileEntity(TargetId + 2, new(-1, 0, 2)) with { IsBoss = false, CurrentHp = 90_000, MaxHp = 100_000, InCombat = true };
        var healthyTrashFrame = BaseFrame() with { Encounter = trashEncounter, Entities = new[] { lowTrash, healthyTrashA, healthyTrashB } };
        Assert.False(DungeonTrashQuery.IsDyingDungeonBoss(healthyTrashFrame, in lowTrash, long.MaxValue));
        Assert.False(DungeonTrashQuery.IsDyingDungeonPackOrBoss(healthyTrashFrame, in lowTrash, long.MaxValue));

        // 残血小怪波次：IsDyingDungeonPackOrBoss 返回 true。
        var dyingTrashFrame = BaseFrame() with { Encounter = trashEncounter, Entities = new[] { lowTrash } };
        Assert.True(DungeonTrashQuery.IsDyingDungeonPackOrBoss(dyingTrashFrame, in lowTrash, long.MaxValue));
    }

    [Fact]
    public void MeleeEngagementTrackerInitialMovingGraceOnPullAndPostRaisePreservesStationaryAudit()
    {
        var tracker = new MeleeEngagementTracker();
        static CombatFrame MakeFrame(long nowMs, float playerZ, bool moving, bool isDead = false)
        {
            var player = new PlayerSnapshot(1, JobId.Samurai, 100, new System.Numerics.Vector3(0, 0, playerZ), 0, isDead ? 0u : 100u, 100, 10000, 10000, moving)
            {
                HitboxRadiusYalms = 0.5f,
                IsDead = isDead
            };
            var boss = new EntitySnapshot(2, 100, CombatEntityCategory.Hostile, System.Numerics.Vector3.Zero, 1.0f, 0, false, false, 0, 0, true, true, false, true, 1000, 1000, 0, 0, 1);
            return new CombatFrame(
                new CombatFrameHeader(nowMs, 1, 1),
                player,
                new CurrentTargetSnapshot(2),
                default,
                new[] { boss },
                default,
                null,
                default,
                new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 0, false, false, false, 100),
                default,
                default,
                default,
                default,
                default,
                default);
        }

        // ① 开怪首帧移动趋近（尚无贴身前史且速度未采样）：450ms 内抑制低威力远程填充，满 450ms 后放行。
        var pullFrame0 = MakeFrame(1_000, 7.0f, moving: true); // dist = 6.0y
        tracker.Observe(pullFrame0, pullFrame0.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(pullFrame0, pullFrame0.Entities.Span[0], 6.0f, long.MaxValue, true));

        var pullFrameWait = MakeFrame(1_300, 7.0f, moving: true);
        tracker.Observe(pullFrameWait, pullFrameWait.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(pullFrameWait, pullFrameWait.Entities.Span[0], 6.0f, long.MaxValue, true));

        var pullFrameExpired = MakeFrame(1_450, 7.0f, moving: true);
        tracker.Observe(pullFrameExpired, pullFrameExpired.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(pullFrameExpired, pullFrameExpired.Entities.Span[0], 6.0f, long.MaxValue, true));

        // ② 主动远离（负接近速度 <= -1.5y/s）不吃初始宽限，立即放行远程填充。
        tracker.Reset();
        var retreat0 = MakeFrame(2_000, 6.0f, moving: true);
        var retreat1 = MakeFrame(2_100, 6.5f, moving: true); // -5 y/s
        tracker.Observe(retreat0, retreat0.Entities.Span[0], 3.0f);
        tracker.Observe(retreat1, retreat1.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(retreat1, retreat1.Entities.Span[0], 5.5f, long.MaxValue, true));

        // ③ 死亡清空后复活起身移动跑回 Boss：重新获得 450ms 初始宽限。
        var deadFrame = MakeFrame(3_000, 8.0f, moving: false, isDead: true);
        tracker.Observe(deadFrame, deadFrame.Entities.Span[0], 3.0f);
        var revivedMoving = MakeFrame(3_200, 8.0f, moving: true, isDead: false);
        tracker.Observe(revivedMoving, revivedMoving.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(revivedMoving, revivedMoving.Entities.Span[0], 7.0f, long.MaxValue, true));
    }

    [Fact]
    public void PendingEffectQueryMatchesManualActionEntriesByActualId()
    {
        var meikyoKey = SamuraiActions.MeikyoShisui.Key;
        var manualMeikyoKey = new ActionCatalogKey($"host.manual.{SamuraiActions.MeikyoShisui.CanonicalId}");
        var manualSubmitted = new ExecutionHistoryEntry(
            Sequence: 1,
            AttemptId: new AttemptId(1, 1),
            RequestId: null,
            ActionKey: manualMeikyoKey,
            ActualId: SamuraiActions.MeikyoShisui.CanonicalId,
            ActorObjectId: PlayerId,
            TargetObjectId: PlayerId,
            TargetLocationYalms: null,
            OccurredAtMs: 4_800,
            State: ExecutionHistoryState.Submitted,
            Evidence: ExecutionEvidenceKind.RequestAccepted)
        {
            Origin = ExecutionOrigin.HostManual
        };
        var frame = BaseFrame() with
        {
            Header = new(5_000, 1, 1),
            ActionStates = new[] { ReadyState(SamuraiActions.MeikyoShisui, SamuraiActions.MeikyoShisui.CanonicalId) },
            ExecutionHistory = new ExecutionHistory(new[] { manualSubmitted })
        };

        Assert.True(PendingEffectQuery.IsTransitionPending(frame, meikyoKey, 1_500));
        Assert.True(PendingEffectQuery.IsActionOnDebounce(frame, meikyoKey, 1_500));
        Assert.False(PendingEffectQuery.WasActionRecentlyRejected(frame, meikyoKey, 500));

        var rejectedFrame = frame with
        {
            ExecutionHistory = new ExecutionHistory(new[] { manualSubmitted with { State = ExecutionHistoryState.Rejected } })
        };
        Assert.False(PendingEffectQuery.IsTransitionPending(rejectedFrame, meikyoKey, 1_500));
        Assert.True(PendingEffectQuery.WasActionRecentlyRejected(rejectedFrame, meikyoKey, 500));
    }

    [Fact]
    public void MeleeEngagementTrackerHoldsRangedFillerUntilGcdQueueCommitWindowAndAdaptsToLatency()
    {
        var tracker = new MeleeEngagementTracker();
        static CombatFrame MakeFrame(long nowMs, float playerZ, long? gcdRemMs, long? latencyMs = null, long? safetyMs = null)
        {
            var player = new PlayerSnapshot(1, JobId.Warrior, 100, new System.Numerics.Vector3(0, 0, playerZ), 0, 100, 100, 10000, 10000, false)
            {
                HitboxRadiusYalms = 0.5f,
            };
            var boss = new EntitySnapshot(2, 100, CombatEntityCategory.Hostile, System.Numerics.Vector3.Zero, 1.0f, 0, false, false, 0, 0, true, true, false, true, 1000, 1000, 0, 0, 1);
            return new CombatFrame(
                new CombatFrameHeader(nowMs, 1, 1),
                player,
                new CurrentTargetSnapshot(2),
                default,
                new[] { boss },
                default,
                null,
                default,
                new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 0, false, false, false, 100),
                default,
                default,
                default,
                default,
                default,
                default)
            {
                ExecutionWindow = OpenWindow() with
                {
                    CanSubmitGcd = true,
                    GcdRemainingMs = gcdRemMs,
                    EstimatedLatencyMs = latencyMs,
                    SafetyMarginMs = safetyMs
                }
            };
        }

        // ① 默认窗口 150ms：距目标 10y 站桩，在 485ms / 151ms 时暂缓，降至 150ms 才放行。
        var f485 = MakeFrame(1_000, 11.5f, gcdRemMs: 485);
        tracker.Observe(f485, f485.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(f485, f485.Entities.Span[0], 10.0f, long.MaxValue, true));

        var f151 = MakeFrame(1_050, 11.5f, gcdRemMs: 151);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(f151, f151.Entities.Span[0], 10.0f, long.MaxValue, true));

        var f150 = MakeFrame(1_051, 11.5f, gcdRemMs: 150);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(f150, f150.Entities.Span[0], 10.0f, long.MaxValue, true));

        // ② 高延迟自适应：latency=200, safety=120 => 200+120+30=350ms 钳位上限 300ms。
        var fHighLatHold = MakeFrame(1_100, 11.5f, gcdRemMs: 301, latencyMs: 200, safetyMs: 120);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(fHighLatHold, fHighLatHold.Entities.Span[0], 10.0f, long.MaxValue, true));

        var fHighLatAllow = MakeFrame(1_101, 11.5f, gcdRemMs: 300, latencyMs: 200, safetyMs: 120);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(fHighLatAllow, fHighLatAllow.Entities.Span[0], 10.0f, long.MaxValue, true));

        // ③ 显式配置阈值覆盖：传入 220ms 时覆盖默认 150ms 与自适应上限。
        var fOverrideHold = MakeFrame(1_150, 11.5f, gcdRemMs: 221, latencyMs: 200, safetyMs: 120);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(fOverrideHold, fOverrideHold.Entities.Span[0], 10.0f, long.MaxValue, true, rangedQueueCommitMs: 220));

        var fOverrideAllow = MakeFrame(1_151, 11.5f, gcdRemMs: 220);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(fOverrideAllow, fOverrideAllow.Entities.Span[0], 10.0f, long.MaxValue, true, rangedQueueCommitMs: 220));
    }

    [Fact]
    public void MeleeEngagementTrackerBlocksBoundaryPenetrationWhileClosingOrJustEnteredMelee()
    {
        var tracker = new MeleeEngagementTracker();
        static CombatFrame MakeFrame(long nowMs, float distYalms, bool moving, long gcdRemMs = 0)
        {
            var player = new PlayerSnapshot(1, JobId.Warrior, 100, new System.Numerics.Vector3(0, 0, distYalms + 4.5f), 0, 100, 100, 10000, 10000, moving)
            {
                HitboxRadiusYalms = 0.5f,
            };
            var boss = new EntitySnapshot(2, 100, CombatEntityCategory.Hostile, System.Numerics.Vector3.Zero, 4.0f, 0, false, false, 0, 0, true, true, false, true, 1000, 1000, 0, 0, 1);
            return new CombatFrame(
                new CombatFrameHeader(nowMs, 1, 1),
                player,
                new CurrentTargetSnapshot(2),
                default,
                new[] { boss },
                default,
                null,
                default,
                new EncounterSnapshot(true, nowMs, null, 1, 1, DutyState.InProgress, 0, false, false, false, 100),
                default,
                default,
                default,
                default,
                default,
                default)
            {
                ExecutionWindow = OpenWindow() with { CanSubmitGcd = true, GcdRemainingMs = gcdRemMs }
            };
        }

        // ① 复现 #485 样本 A：先近战接触后出圈到 5.43y，快速跑回至圈内 2.59y（gap<=0 仍在接近），不得穿透防抖放飞斧。
        var startInMelee = MakeFrame(1_000, 2.0f, moving: false);
        tracker.Observe(startInMelee, startInMelee.Entities.Span[0], 3.0f);
        var out1 = MakeFrame(1_200, 5.43f, moving: true);
        tracker.Observe(out1, out1.Entities.Span[0], 3.0f);
        var approach = MakeFrame(1_450, 3.24f, moving: true);
        tracker.Observe(approach, approach.Entities.Span[0], 3.0f);
        var enteredWhileClosing = MakeFrame(1_550, 2.59f, moving: true);
        tracker.Observe(enteredWhileClosing, enteredWhileClosing.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(enteredWhileClosing, enteredWhileClosing.Entities.Span[0], 2.59f, long.MaxValue, true));

        // ② 刚从圈外步入边界且移动中（速度已降缓）：250ms 内维持边界宽限，到期后放行避免原生不可达死锁。
        tracker.Reset();
        var melee0 = MakeFrame(2_000, 2.0f, moving: false);
        tracker.Observe(melee0, melee0.Entities.Span[0], 3.0f);
        var out2 = MakeFrame(2_200, 3.4f, moving: true);
        tracker.Observe(out2, out2.Entities.Span[0], 3.0f);
        var slowStepIn = MakeFrame(2_500, 2.95f, moving: true); // instantClosing = 0.45 / 0.3 = 1.5 => 0.9y/s < MinClosingSpeedYps
        tracker.Observe(slowStepIn, slowStepIn.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(slowStepIn, slowStepIn.Entities.Span[0], 2.95f, long.MaxValue, true));

        var graceAlmostDone = MakeFrame(2_700, 2.95f, moving: true);
        tracker.Observe(graceAlmostDone, graceAlmostDone.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(graceAlmostDone, graceAlmostDone.Entities.Span[0], 2.95f, long.MaxValue, true));

        var graceExpired = MakeFrame(2_760, 2.95f, moving: true);
        tracker.Observe(graceExpired, graceExpired.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(graceExpired, graceExpired.Entities.Span[0], 2.95f, long.MaxValue, true));

        // ③ 无前史单帧静止（如近战技能原生不可达单测场景）：立即放行避免死锁。
        tracker.Reset();
        var stationaryBlocked = MakeFrame(3_000, 2.5f, moving: false);
        tracker.Observe(stationaryBlocked, stationaryBlocked.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(stationaryBlocked, stationaryBlocked.Entities.Span[0], 2.5f, long.MaxValue, true));

        // ④ 无近战接触前史但曾处于圈外，首次慢速步入近战圈时同样享有 250ms 边界宽限。
        tracker.Reset();
        var pullOut = MakeFrame(4_000, 3.4f, moving: true);
        tracker.Observe(pullOut, pullOut.Entities.Span[0], 3.0f);
        var firstStepIn = MakeFrame(4_300, 2.95f, moving: true); // instantClosing = 1.5 => 0.9y/s < MinClosingSpeedYps
        tracker.Observe(firstStepIn, firstStepIn.Entities.Span[0], 3.0f);
        Assert.Equal(4_300L, tracker.Snapshot.EnteredMeleeAtMs);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(firstStepIn, firstStepIn.Entities.Span[0], 2.95f, long.MaxValue, true));

        var firstGraceStillActive = MakeFrame(4_500, 2.95f, moving: true);
        tracker.Observe(firstGraceStillActive, firstGraceStillActive.Entities.Span[0], 3.0f);
        Assert.False(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(firstGraceStillActive, firstGraceStillActive.Entities.Span[0], 2.95f, long.MaxValue, true));

        var firstGraceExpired = MakeFrame(4_560, 2.95f, moving: true);
        tracker.Observe(firstGraceExpired, firstGraceExpired.Entities.Span[0], 3.0f);
        Assert.True(tracker.Snapshot.ShouldAllowLowPotencyRangedFiller(firstGraceExpired, firstGraceExpired.Entities.Span[0], 2.95f, long.MaxValue, true));
    }
}
