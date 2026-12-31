using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.RedMage;
using Xunit;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Checks that collaboration probes preserve the original resolvers and their decisions.</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class CollaborationRollbackAcrTests
{
    private const string RedMageFolder = "RedMageAI";
    private const string WhiteMageFolder = "WhiteMageAI";
    private const string MonkFolder = "MonkAI";
    private const string BlackMageFolder = "BlackMageAI";
    private const string SamuraiFolder = "SamuraiAI";
    private const ulong Dummy = 10;

    [Fact]
    public void RedMageWindowAndForecastQueriesDoNotConsumeAcceleration()
    {
        var frozen = LoadFrozen(RedMageFolder);
        Assert.Equal("Gcd:redmage-gcd-window", Assert.Single(frozen.CandidateRegistrations).ResolverKey);
        Assert.NotNull(frozen.Outlook);
        Assert.Contains("Gcd:redmage-gcd", frozen.ResolverHandlers.Keys);
        Assert.Contains("Ogcd:redmage-ogcd", frozen.ResolverHandlers.Keys);
        Assert.Contains("Always:redmage-idle-ogcd", frozen.ResolverHandlers.Keys);

        // 移动中且处于近战收尾/连击/近战入场态：旧路径必须在同帧无约束/无损瞬发查询后仍不消耗加速。
        static ActionStateSnapshot OnlyMobilityInstantsReady(ActionStateSnapshot state) =>
            state.ActionKey.Value is "fleche" or "contre-sixte" or "embolden" or "manafication"
                or "engagement" or "displacement" or "corps-a-corps"
                ? state with { IsOffCooldown = false, IsUsable = false, CooldownRemainingMs = 30_000 }
                : state;

        var ctx = new ResolverContext(1, default);
        var lifecycle = new LifecycleContext(1, default);
        var finisherFrame = BuildFrame(frozen, JobId.RedMage, configure: harness =>
        {
            harness.Party.Clear();
            harness.Player = harness.Player!.Value with { IsMoving = true };
            harness.Gauge = new(JobGaugeKind.RedMage, 1, null) { RedMage = new RedMageGauge(50, 50, 3) };
            harness.Statuses.Add(new StatusSnapshot(1, EmboldenSelfStatus, 1, 15_000, 1));
        }, openGcd: false, openOgcd: true, actionOverride: OnlyMobilityInstantsReady);
        frozen.Update?.Invoke(finisherFrame, lifecycle);

        Assert.True(frozen.Outlook(finisherFrame, default).IsEmpty);
        var first = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](finisherFrame, ctx);
        var second = frozen.ResolverHandlers["Ogcd:redmage-ogcd"](finisherFrame, ctx);
        Assert.Equal(first.Outcome, second.Outcome);
        Assert.Equal(first.Intent.ActionKey, second.Intent.ActionKey);
        Assert.True(first.Intent.ActionKey.Value != "acceleration", $"finisher Ogcd returned acceleration ({first.Outcome}/{first.Intent.ActionKey.Value})");
        Assert.True(first.Intent.ActionKey.Value != "swiftcast", $"finisher Ogcd returned swiftcast ({first.Outcome}/{first.Intent.ActionKey.Value})");

        // 连击在途、移动中：旧逻辑仍不把加速/即刻咏唱当作移动救场消耗。
        var comboFrame = BuildFrame(frozen, JobId.RedMage, configure: harness =>
        {
            harness.Party.Clear();
            harness.Entities.Clear();
            harness.Entities.Add(new EntitySnapshot(
                Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
            harness.Player = harness.Player!.Value with { IsMoving = true, Combo = new ComboSnapshot(7527u, 20_000) };
            harness.Gauge = new(JobGaugeKind.RedMage, 1, null) { RedMage = new RedMageGauge(40, 40, 1) };
        }, openGcd: true, openOgcd: false, ogcdQueueOpen: true, actionOverride: OnlyMobilityInstantsReady);
        frozen.Update?.Invoke(comboFrame, lifecycle);
        var combo = frozen.ResolverHandlers["Always:redmage-idle-ogcd"](comboFrame, ctx);
        Assert.True(combo.Intent.ActionKey.Value != "acceleration", $"combo Always returned acceleration ({combo.Outcome}/{combo.Intent.ActionKey.Value})");
        Assert.True(combo.Intent.ActionKey.Value != "swiftcast", $"combo Always returned swiftcast ({combo.Outcome}/{combo.Intent.ActionKey.Value})");
        // 同帧重复调用结果一致（预测查询为纯读，不写跟踪器/状态）。
        var comboAgain = frozen.ResolverHandlers["Always:redmage-idle-ogcd"](comboFrame, ctx);
        Assert.Equal(combo.Outcome, comboAgain.Outcome);
        Assert.Equal(combo.Intent.ActionKey, comboAgain.Intent.ActionKey);

        Assert.True(frozen.Outlook(comboFrame, default).IsEmpty);
    }

    [Fact]
    public void HealerWhiteMageOriginalResolversStayDeterministicAfterOutlook()
    {
        var frozen = LoadFrozen(WhiteMageFolder);
        Assert.Equal("Gcd:white-mage-gcd-window", Assert.Single(frozen.CandidateRegistrations).ResolverKey);
        Assert.NotNull(frozen.Outlook);
        Assert.Contains("Gcd:white-mage-gcd", frozen.ResolverHandlers.Keys);
        Assert.Contains("Ogcd:white-mage-ogcd", frozen.ResolverHandlers.Keys);
        Assert.Contains("Always:white-mage-caress", frozen.ResolverHandlers.Keys);

        var ctx = new ResolverContext(1, default);
        var lifecycle = new LifecycleContext(1, default);
        var frame = BuildFrame(frozen, JobId.WhiteMage, configure: harness =>
        {
            harness.Party.Clear();
            harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                PositionYalms = Vector3.Zero,
                HitboxRadiusYalms = 0.5f,
                IsTargetable = true,
            });
            harness.Player = harness.Player!.Value with { Role = JobRole.Healer };
        });
        frozen.Update?.Invoke(frame, lifecycle);

        var gcd1 = frozen.ResolverHandlers["Gcd:white-mage-gcd"](frame, ctx);
        _ = frozen.Outlook(frame, default);
        var gcd2 = frozen.ResolverHandlers["Gcd:white-mage-gcd"](frame, ctx);
        Assert.Equal(gcd1.Outcome, gcd2.Outcome);
        Assert.Equal(gcd1.Intent.ActionKey, gcd2.Intent.ActionKey);
        var ogcd1 = frozen.ResolverHandlers["Ogcd:white-mage-ogcd"](frame, ctx);
        var ogcd2 = frozen.ResolverHandlers["Ogcd:white-mage-ogcd"](frame, ctx);
        Assert.Equal(ogcd1.Outcome, ogcd2.Outcome);
        Assert.Equal(ogcd1.Intent.ActionKey, ogcd2.Intent.ActionKey);
        var caress1 = frozen.ResolverHandlers["Always:white-mage-caress"](frame, ctx);
        var caress2 = frozen.ResolverHandlers["Always:white-mage-caress"](frame, ctx);
        Assert.Equal(caress1.Outcome, caress2.Outcome);
    }

    [Fact]
    public void MeleeMonkOldResolversStayDeterministicWithoutNewCapabilities()
    {
        var frozen = LoadFrozen(MonkFolder);
        Assert.Empty(frozen.CandidateRegistrations);
        Assert.Null(frozen.Outlook);
        Assert.Contains("Gcd:monk-gcd", frozen.ResolverHandlers.Keys);
        Assert.Contains("Ogcd:monk-ogcd", frozen.ResolverHandlers.Keys);
        Assert.Contains("Always:monk-idle-ogcd", frozen.ResolverHandlers.Keys);

        var ctx = new ResolverContext(1, default);
        var lifecycle = new LifecycleContext(1, default);
        var frame = BuildFrame(frozen, JobId.Monk, configure: harness =>
        {
            harness.Player = harness.Player!.Value with { Role = JobRole.MeleeDps };
        }, openGcd: true, openOgcd: true);
        frozen.Update?.Invoke(frame, lifecycle);

        var gcd1 = frozen.ResolverHandlers["Gcd:monk-gcd"](frame, ctx);
        var gcd2 = frozen.ResolverHandlers["Gcd:monk-gcd"](frame, ctx);
        Assert.Equal(gcd1.Outcome, gcd2.Outcome);
        Assert.Equal(gcd1.Intent.ActionKey, gcd2.Intent.ActionKey);
        var ogcd1 = frozen.ResolverHandlers["Ogcd:monk-ogcd"](frame, ctx);
        var ogcd2 = frozen.ResolverHandlers["Ogcd:monk-ogcd"](frame, ctx);
        Assert.Equal(ogcd1.Outcome, ogcd2.Outcome);
        Assert.Equal(ogcd1.Intent.ActionKey, ogcd2.Intent.ActionKey);
    }

    [Fact]
    public void ProductionPackageCapabilityMapMatchesRollbackDesign()
    {
        var blackMage = LoadFrozen(BlackMageFolder);
        var candidate = Assert.Single(blackMage.CandidateRegistrations);
        Assert.Equal("Gcd:blackmage-gcd-window", candidate.ResolverKey);
        Assert.Equal(ResolverLane.Gcd, candidate.Lane);
        Assert.NotNull(blackMage.Outlook);
        Assert.Contains("Gcd:blackmage-gcd", blackMage.ResolverHandlers.Keys);
        Assert.Contains("Ogcd:blackmage-ogcd", blackMage.ResolverHandlers.Keys);
        Assert.Contains("Always:blackmage-idle-ogcd", blackMage.ResolverHandlers.Keys);

        // 武士：只声明 Outlook（B13），未启用候选；旧 resolver 仍是执行路径。
        var samurai = LoadFrozen(SamuraiFolder);
        Assert.Empty(samurai.CandidateRegistrations);
        Assert.NotNull(samurai.Outlook);
        Assert.Contains("Gcd:samurai-gcd", samurai.ResolverHandlers.Keys);
        Assert.Contains("Ogcd:samurai-ogcd", samurai.ResolverHandlers.Keys);

        foreach (var folder in new[] { "PictomancerAI", RedMageFolder, "SummonerAI", "BlueMageAI",
                     WhiteMageFolder, "AstrologianAI", "ScholarAI", "SageAI" })
        {
            var frozen = LoadFrozen(folder);
            var window = Assert.Single(frozen.CandidateRegistrations);
            Assert.Equal(ResolverLane.Gcd, window.Lane);
            Assert.NotNull(frozen.Outlook);
            Assert.Contains(window.ResolverKey, frozen.ResolverHandlers.Keys);
            Assert.Contains(window.ResolverKey[..^"-window".Length], frozen.ResolverHandlers.Keys);
        }

        var monk = LoadFrozen(MonkFolder);
        Assert.Empty(monk.CandidateRegistrations);
        Assert.Null(monk.Outlook);
    }

    internal static CombatFrame BuildFrame(
        FrozenRotation frozen,
        JobId job,
        Action<HeadlessCombatHarness>? configure = null,
        bool openGcd = true,
        bool openOgcd = false,
        bool? ogcdQueueOpen = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.CurrentTarget = new CurrentTargetSnapshot(Dummy);
        harness.Player = new PlayerSnapshot(
            1, job, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: Dummy)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            Dummy, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 5f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, job, 100, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        configure?.Invoke(harness);
        harness.ConfigureActions(frozen.ActionCatalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_380,
                GcdRemainingMs: openGcd ? 0 : 1_200,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: openOgcd ? 2 : 0,
                AllowedWeaves: openOgcd ? 2 : 0,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: openOgcd ? 2 : 0,
                CanSubmitGcd: openGcd,
                OgcdQueueOpen: ogcdQueueOpen ?? openOgcd,
                CanSubmitOgcd: openOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false)
        };
    }

    private static FrozenRotation LoadFrozen(string folder)
    {
        var package = LoadPackage(folder);
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    internal static IRoutinePackage LoadPackage(string folder)
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder, folder + ".dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes()
            .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        return (IRoutinePackage)Activator.CreateInstance(packageType)!;
    }
}
