using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using Xunit;
using Recovery = AEAssist4.ACR.Common.OpenerAndManualRecoveryPolicy;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Checks receipt ordering and live job decisions during a manual handoff.</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class OpenerAndManualRecoveryTests
{
    [Theory]
    [InlineData(JobId.Samurai, "samurai", "jinpu", "gekko", "hakaze")]
    [InlineData(JobId.Samurai, "samurai", "jinpu", "gekko", "hakaze", true)]
    [InlineData(JobId.Reaper, "reaper", "slice", "waxing-slice", "slice")]
    [InlineData(JobId.Ninja, "ninja", "spinning-edge", "gust-slash", "spinning-edge")]
    [InlineData(JobId.RedMage, "redmage", "enchanted-riposte", "enchanted-zwerchhau", "jolt")]
    public void ConfirmedHotbarGcdBridgesOneStaleComboSnapshot(
        JobId job, string prefix, string pressed, string expected, string starter, bool customHotkey = false)
    {
        var package = CollaborationRollbackAcrTests.LoadPackage(job + "AI");
        var frozen = package.CreateRotation(Assert.Single(package.GetRotations()).RotationId).Freeze();
        var entry = Assert.Single(frozen.ActionCatalog.Entries, candidate => candidate.Key.Value == pressed);
        var frame = CollaborationRollbackAcrTests.BuildFrame(frozen, job, harness =>
        {
            harness.Entities[0] = harness.Entities[0] with { PositionYalms = new Vector3(0, 0, 2), IsBoss = true };
            harness.Player = harness.Player!.Value with { Role = job == JobId.RedMage ? JobRole.MagicDps : JobRole.MeleeDps };
            harness.Gauge = job switch
            {
                JobId.Samurai => new(JobGaugeKind.Samurai, 1, null) { Samurai = new(0, 0, SamuraiSen.None, SamuraiKaeshi.None) },
                JobId.Reaper => new(JobGaugeKind.Reaper, 1, null) { Reaper = new() },
                JobId.Ninja => new(JobGaugeKind.Ninja, 1, null) { Ninja = new() },
                JobId.RedMage => new(JobGaugeKind.RedMage, 1, null) { RedMage = new(40, 40, 1) },
                _ => null
            };
        }, actionOverride: state =>
        {
            var key = state.ActionKey.Value;
            var enabled = key == pressed || key == expected || key == starter;
            return state with
            {
                IsUnlocked = enabled,
                IsUsable = enabled,
                IsResourceSufficient = enabled,
                IsOffCooldown = enabled,
                CooldownRemainingMs = enabled ? 0 : 30_000,
                NativeAcceptedTargetObjectId = 10
            };
        });
        var receipt = Manual(entry, frame.Header.SampledAtMs - 100);
        if (customHotkey)
            receipt = receipt with { ActionKey = new("host.custom-hotkey." + entry.CanonicalId), Origin = ExecutionOrigin.HostCustomHotkey };
        frame = frame with { ExecutionHistory = new(new[] { receipt }) };
        frozen.Update?.Invoke(frame, new LifecycleContext(1, default));

        var result = frozen.ResolverHandlers["Gcd:" + prefix + "-gcd"](frame, new ResolverContext(1, default));
        Assert.Equal(expected, result.Intent.ActionKey.Value);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);

        var abilityKey = job switch
        {
            JobId.Samurai => "shinten",
            JobId.Reaper => "arcane-circle",
            JobId.Ninja => "bhavacakra",
            _ => "fleche"
        };
        var ability = Assert.Single(frozen.ActionCatalog.Entries, candidate => candidate.Key.Value == abilityKey);
        var weave = Manual(ability, frame.Header.SampledAtMs - 10) with { Sequence = 2, AttemptId = new(1, 2) };
        var stale = frame with { ExecutionHistory = new(new[] { receipt, weave }) };
        var current = frame with
        {
            Player = frame.Player with { Combo = new ComboSnapshot(entry.CanonicalId, 20_000) },
            ExecutionHistory = new(new[] { weave })
        };
        foreach (var afterWeave in new[] { stale, current })
        {
            var next = frozen.ResolverHandlers["Gcd:" + prefix + "-gcd"](afterWeave, new ResolverContext(1, default));
            Assert.Equal(ResolverOutcome.Execute, next.Outcome);
            Assert.Equal(expected, next.Intent.ActionKey.Value);
        }

        Assert.Equal(0u, Recovery.ComboAction(frame with
        {
            ExecutionHistory = new(new[] { receipt, receipt with { Sequence = 2, State = ExecutionHistoryState.Cancelled } })
        }, [entry.CanonicalId]));
        Assert.Equal(0u, Recovery.ComboAction(frame with { Header = new(frame.Header.SampledAtMs + 501, 1, 1) }, [entry.CanonicalId]));
    }

    [Fact]
    public void ManualBuffWaitEndsAtTheFirstSpenderOrFailureEvenWhenTheActionIsNotSampled()
    {
        foreach (var (action, spender) in new[]
                 {
                     (SamuraiActions.MeikyoShisui, SamuraiActions.Gekko),
                     (ReaperActions.Gluttony, ReaperActions.Gibbet),
                     (NinjaActions.Kassatsu, NinjaActions.Ninjutsu)
                 })
        {
            var trigger = Manual(action, 4_800);
            var frame = new CombatFrame
            {
                Header = new(5_000, 1, 1),
                Player = new PlayerSnapshot { ObjectId = 1 },
                ExecutionHistory = new(new[] { trigger })
            };
            Assert.True(Recovery.AwaitingFollowUp(frame, action, 1_000, [spender.CanonicalId]));
            var used = Manual(spender, 4_990) with { Sequence = 2, AttemptId = new(1, 2) };
            Assert.False(Recovery.AwaitingFollowUp(frame with { ExecutionHistory = new(new[] { trigger, used }) },
                action, 1_000, [spender.CanonicalId]));
            var failed = trigger with { Sequence = 2, State = ExecutionHistoryState.Rejected };
            Assert.False(Recovery.AwaitingFollowUp(frame with { ExecutionHistory = new(new[] { trigger, failed }) },
                action, 1_000, [spender.CanonicalId]));
        }
    }

    private static ExecutionHistoryEntry Manual(ActionCatalogEntry entry, long when) =>
        new(1, new(1, 1), null, new("host.manual." + entry.CanonicalId), entry.CanonicalId,
            1, 10, null, when, ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect)
        {
            Origin = ExecutionOrigin.HostManual
        };
}
