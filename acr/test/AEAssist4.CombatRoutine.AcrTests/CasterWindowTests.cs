using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Exercises production callbacks through the host candidate writer.</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class CasterWindowTests
{
    [Theory]
    [InlineData(JobId.Pictomancer, "fire-in-red", "holy-in-white")]
    [InlineData(JobId.RedMage, "jolt", "enchanted-reprise")]
    [InlineData(JobId.Summoner, "ruby-rite", "ruin-iv")]
    [InlineData(JobId.BlueMage, "sonic-boom", "goblin-punch")]
    [InlineData(JobId.WhiteMage, "stone", "aero")]
    [InlineData(JobId.Astrologian, "malefic", "combust")]
    [InlineData(JobId.Scholar, "ruin", "ruin-ii")]
    [InlineData(JobId.Sage, "dosis", "toxikon")]
    public void LimitedStationaryTimeSwitchesTheRealRotationToAnInstant(JobId job, string hardcast, string instant)
    {
        var package = CollaborationRollbackAcrTests.LoadPackage(job + "AI");
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var window = Assert.Single(frozen.CandidateRegistrations);
        var original = frozen.ResolverHandlers[window.ResolverKey[..^"-window".Length]];
        var outlook = Assert.IsType<OutlookCallback>(frozen.Outlook);
        var context = new ResolverContext(1, default);
        var frame = BuildFrame(frozen, job, hardcast, instant);
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));

        var before = original(frame, context);
        Assert.Equal(hardcast, before.Intent.ActionKey.Value);
        var queued = frame with { ExecutionWindow = frame.ExecutionWindow with { CanSubmitGcd = false, GcdRemainingMs = 400 } };
        var preview = outlook(queued, default);
        Assert.True(preview.Gcd.TryGetStep(0, out var step));
        Assert.Equal(hardcast, step.ActionKey.Value);
        Assert.Equal(400, step.StartOffsetMs);
        Assert.Equal(1_500, step.CastTimeMs);
        Assert.Equal(ActionTarget.CurrentTarget, step.Target);
        Assert.True(outlook(queued with { CurrentTarget = default }, default).IsEmpty);
        var casting = queued with
        {
            Player = queued.Player with { IsCasting = true, CastRemainingMs = 350 },
            ExecutionWindow = queued.ExecutionWindow with { GcdRemainingMs = 0 }
        };
        Assert.True(outlook(casting, default).IsEmpty);
        Assert.True(outlook(queued with { ExecutionWindow = queued.ExecutionWindow with { GcdRemainingMs = 501 } }, default).IsEmpty);

        var constrained = new DecisionView
        {
            Constraints = new ActionConstraintView { IsAvailable = true, MaxStationaryMs = 700 }
        };
        Assert.True(outlook(queued, in constrained).IsEmpty);
        Assert.False(BuildCandidates(package, info, frozen, frame, default).HasCandidates);
        var result = BuildCandidates(package, info, frozen, frame, constrained);
        Assert.Equal(CandidateBuildOutcome.Candidates, result.Outcome);
        Assert.True(result.Batch.TryGet(0, out var fallback));
        Assert.Equal(instant, fallback.Intent.ActionKey.Value);
        Assert.True(fallback.Plan is { } plan && plan.GetStep(0).CastTimeMs == 0);
        Assert.False(BuildCandidates(package, info, frozen, queued, constrained).HasCandidates);
        Assert.False(BuildCandidates(package, info, frozen, frame with { Encounter = frame.Encounter with { InCombat = false } }, constrained).HasCandidates);
        Assert.Equal(before, original(frame, context));
    }

    [Fact]
    public void ShortCastBudgetDoesNotReplaceSelfHealingWithAnAttack()
    {
        var package = CollaborationRollbackAcrTests.LoadPackage("RedMageAI");
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var window = Assert.Single(frozen.CandidateRegistrations);
        var original = frozen.ResolverHandlers[window.ResolverKey[..^"-window".Length]];
        var frame = BuildFrame(frozen, JobId.RedMage, "vercure", "enchanted-reprise");
        frame = frame with { Player = frame.Player with { CurrentHp = 500 } };
        var settings = new Dictionary<string, SettingValue> { ["heal"] = SettingValue.FromBool(true) };
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        var before = original(frame, new ResolverContext(1, default, settings));
        Assert.Equal("vercure", before.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.Self, before.Intent.Target);
        var limited = new DecisionView
        {
            SettingsRead = new DecisionSettingsRead(settings),
            Constraints = new ActionConstraintView { IsAvailable = true, MaxStationaryMs = 700 }
        };
        Assert.False(BuildCandidates(package, info, frozen, frame, limited).HasCandidates);
    }

    [Theory]
    [InlineData(JobId.Sage, "prognosis", "dyskrasia", false)]
    [InlineData(JobId.Sage, "prognosis", "eukrasia", false)]
    [InlineData(JobId.Sage, "diagnosis", "eukrasia", true)]
    [InlineData(JobId.Scholar, "succor", "art-of-war", false)]
    [InlineData(JobId.WhiteMage, "holy", "aero", true)]
    public void MovementFallbackFollowsRulePurposeAcrossTargetChanges(
        JobId job, string hardcast, string instant, bool allowed)
    {
        var package = CollaborationRollbackAcrTests.LoadPackage(job + "AI");
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        var window = Assert.Single(frozen.CandidateRegistrations);
        var original = frozen.ResolverHandlers[window.ResolverKey[..^"-window".Length]];
        var frame = BuildFrame(frozen, job, hardcast, instant, harness =>
        {
            if (job is JobId.WhiteMage or JobId.Scholar)
            {
                var enemy = harness.Entities[0] with { IsBoss = false };
                harness.Entities[0] = enemy;
                harness.Entities.Add(enemy with { ObjectId = 11 });
                harness.Entities.Add(enemy with { ObjectId = 12 });
                if (job == JobId.WhiteMage)
                    return;
            }

            var group = hardcast is "prognosis" or "succor";
            if (hardcast == "prognosis")
                harness.Player = harness.Player!.Value with { CurrentMp = 800 };
            for (byte i = 2; i <= (group ? 4 : 2); i++)
            {
                harness.Party.Add(new PartyMemberSnapshot(i, i, i == 2 ? JobId.Paladin : JobId.Dragoon,
                    100, group ? 60_000u : 10_000u, 100_000, 10_000, 10_000, false)
                {
                    PositionYalms = Vector3.UnitX,
                    HitboxRadiusYalms = 0.5f,
                    IsTargetable = true
                });
            }
        });
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
        var context = new ResolverContext(1, default);
        var before = original(frame, context);
        Assert.Equal(hardcast, before.Intent.ActionKey.Value);
        var moving = original(frame with { HoldCasts = true }, context);
        Assert.Equal(instant, moving.Intent.ActionKey.Value);
        var limited = new DecisionView
        {
            Constraints = new ActionConstraintView { IsAvailable = true, MaxStationaryMs = 700 }
        };
        var result = BuildCandidates(package, info, frozen, frame, limited);
        Assert.Equal(allowed, result.HasCandidates);
        if (allowed)
        {
            Assert.True(result.Batch.TryGet(0, out var fallback));
            Assert.Equal(moving.Intent, fallback.Intent);
        }
    }

    [Theory]
    [InlineData(JobId.BlackMage, "blizzard-iii", "xenoglossy")]
    [InlineData(JobId.Pictomancer, "fire-in-red", "holy-in-white")]
    [InlineData(JobId.Summoner, "ruin", "ruin-iv")]
    public void PrecombatCasterCanEngageOnlyAfterTheHostileTargetIsPulledDuringCountdown(
        JobId job, string hardcast, string instant)
    {
        var package = CollaborationRollbackAcrTests.LoadPackage(job + "AI");
        var frozen = package.CreateRotation(Assert.Single(package.GetRotations()).RotationId).Freeze();
        var resolve = frozen.ResolverHandlers["Gcd:" + job.ToString().ToLowerInvariant() + "-gcd"];
        foreach (var engaged in new[] { false, true })
        {
            var frame = BuildFrame(frozen, job, hardcast, instant, harness =>
            {
                harness.Player = harness.Player!.Value with { InCombat = false };
                harness.Entities[0] = harness.Entities[0] with { InCombat = engaged };
            });
            frame = frame with
            {
                Encounter = frame.Encounter with { InCombat = false, CombatElapsedMs = 0, CountdownRemainingMs = 7_000 }
            };
            frozen.Update?.Invoke(frame, new LifecycleContext(1, default));
            var result = resolve(frame, new ResolverContext(1, default));
            Assert.Equal(engaged, result.Outcome == ResolverOutcome.Execute);
            if (engaged)
                Assert.Contains(result.Intent.ActionKey.Value, new[] { hardcast, instant });
        }
    }

    private static CandidateBuildResult BuildCandidates(
        IRoutinePackage package, RotationInfo info, FrozenRotation frozen, CombatFrame frame, DecisionView view)
    {
        var registration = Assert.Single(frozen.CandidateRegistrations);
        var key = registration.ResolverKey;
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("cast-window-" + Guid.NewGuid().ToString("N"));
        registry.RegisterSession(session, static () => { });
        try
        {
            CandidateBuildCallback build = (ICombatFrame current, in DecisionView actual, ref CandidateWriter writer) =>
            {
                var supplied = actual with { Constraints = view.Constraints, Forecast = view.Forecast, SettingsRead = view.SettingsRead };
                registration.Build(current, in supplied, ref writer);
            };
            var callbacks = new PackageCallbackMap
            {
                Resolvers = new() { [key] = registry.Register(session, PackageCallbackKind.Resolve, frozen.ResolverHandlers[key]) },
                Commands = [],
                Plans = [],
                CandidateBuilds = new() { [key] = registry.Register(session, PackageCallbackKind.CandidateBuild, build) },
                CandidateAccepted = new() { [key] = registry.Register(session, PackageCallbackKind.CandidateAccepted, registration.Accepted) }
            };
            var metadata = new RotationMetadata(new RotationIdentity(package.PackageId, info.RotationId), info.Name,
                info.Author, info.SupportedJobs, info.MinLevel, info.MaxLevel, info.Kind, frozen.Resolvers, frozen.Plans,
                frozen.Commands, frozen.ActionCatalog) { ContentKind = info.ContentKind, ContractVersion = CombatRoutineContractVersion.Current };
            var facts = new RotationFactStore(frozen.Facts, new TimelineInterpreter());
            using var proxy = new PackageRotationProxy(registry, session, metadata, callbacks, facts);
            return proxy.BuildCandidates(frame, key, 1);
        }
        finally
        {
            registry.Close(session);
        }
    }

    private static CombatFrame BuildFrame(FrozenRotation frozen, JobId job, string hardcast, string instant,
        Action<HeadlessCombatHarness>? configure = null) =>
        CollaborationRollbackAcrTests.BuildFrame(frozen, job, harness =>
        {
            harness.Player = harness.Player!.Value with
            {
                Level = job == JobId.BlueMage ? (byte)80 : (byte)100,
                Role = job is JobId.WhiteMage or JobId.Astrologian or JobId.Scholar or JobId.Sage ? JobRole.Healer : JobRole.MagicDps
            };
            harness.Entities[0] = harness.Entities[0] with { PositionYalms = new Vector3(0, 0, 2), IsBoss = true };
            harness.Gauge = job switch
            {
                JobId.BlackMage => new(JobGaugeKind.BlackMage, 1, null) { BlackMage = new(0, 0, 1, 0, 0, 0, false, false, false, false) },
                JobId.Pictomancer => new(JobGaugeKind.Pictomancer, 1, null) { Pictomancer = new(0, 1, 0, 0) },
                JobId.RedMage => new(JobGaugeKind.RedMage, 1, null) { RedMage = new(20, 20, 0) },
                JobId.Summoner => new(JobGaugeKind.Summoner, 1, null)
                {
                    Summoner = new SummonerGauge(2, 20_000, 0, 0, false, SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
                        SummonerAttunement.Ifrit, false, false, false, false, false, true, false, false)
                },
                JobId.WhiteMage => new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(0, 0, 15_000) },
                JobId.Astrologian => new(JobGaugeKind.Astrologian, 1, null) { Astrologian = new() },
                JobId.Scholar => new(JobGaugeKind.Scholar, 1, null) { Scholar = new(0, 0, 0, ScholarDismissedFairy.None) { HasPet = true } },
                JobId.Sage => new(JobGaugeKind.Sage, 1, null) { Sage = new(0, 1, false, 10_000) },
                _ => null
            };
            if (job == JobId.WhiteMage)
                harness.Statuses.Add(new StatusSnapshot(10, WhiteMageJobFacts.DiaStatus, 1, 6_000, 1));
            if (job == JobId.Astrologian)
                harness.Statuses.Add(new StatusSnapshot(10, AstrologianJobFacts.CombustIIIStatus, 1, 6_000, 1));
            if (job == JobId.Summoner)
                harness.Statuses.Add(new StatusSnapshot(1, SummonerJobFacts.FurtherRuinStatus, 1, 40_000, 1));
            configure?.Invoke(harness);
        }, actionOverride: state =>
        {
            var enabled = state.ActionKey.Value == hardcast || state.ActionKey.Value == instant;
            return state with
            {
                Availability = Availability.Available,
                ResolvedId = state.CanonicalId,
                IsUnlocked = enabled,
                IsUsable = enabled,
                IsOffCooldown = enabled,
                IsResourceSufficient = enabled,
                CastTimeMs = state.ActionKey.Value == hardcast ? 1_500 : 0,
                CooldownRemainingMs = enabled ? 0 : 30_000,
                NativeAcceptedTargetObjectId = 10UL
            };
        });
}
