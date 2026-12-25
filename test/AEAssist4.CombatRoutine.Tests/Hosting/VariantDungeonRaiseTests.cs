using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 特殊迷宫探索的多变复活：走共用复活流程，但在 ACR 声明了即刻咏唱时让出 ACR 的即刻排布。
public sealed class VariantDungeonRaiseTests
{
    private const ulong PlayerId = 1;
    private const ulong MemberId = 2;

    [Fact]
    public void VariantRaiseCanHardcastWhenEnabled()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false
            },
            acrUsesSwiftcast: false);

        Assert.NotNull(decision);
        Assert.Equal(29731u, decision.Value.ActionId);
        Assert.Equal(ActionKind.Gcd, decision.Value.Intent.Kind);
        Assert.Equal(8000, decision.Value.CastTimeMs);
    }

    [Fact]
    public void VariantRaiseIIUsesTheSameRaiseSettings()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false,
                VariantRaiseUseLimitedRaiseII = true
            },
            acrUsesSwiftcast: false,
            raiseId: 29734);

        Assert.NotNull(decision);
        Assert.Equal(29734u, decision.Value.ActionId);
    }

    [Fact]
    public void VariantRaisePreparesSwiftcastWhenAllowed()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = false,
                VariantRaiseUseSwiftcast = true
            },
            acrUsesSwiftcast: false);

        Assert.NotNull(decision);
        Assert.Equal(7561u, decision.Value.ActionId);
        Assert.Equal(ActionKind.Ogcd, decision.Value.Intent.Kind);
        Assert.Equal("host.action.raise.swiftcast", decision.Value.Intent.ActionKey.Value);
    }

    [Fact]
    public void VariantRaiseLeavesAcrSwiftcastAlone()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = true
            },
            acrUsesSwiftcast: true);

        Assert.NotNull(decision);
        Assert.Equal(29731u, decision.Value.ActionId);
        Assert.Equal(8000, decision.Value.CastTimeMs);
    }

    [Fact]
    public void VariantRaiseDoesNotConsumeAcrSwiftcastForHardcast()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = true
            },
            acrUsesSwiftcast: true,
            swiftcastActive: true);

        Assert.Null(decision);
    }

    [Fact]
    public void VariantRaiseDoesNotConsumeSwiftcastWhenInstantRaiseIsDisabled()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false
            },
            acrUsesSwiftcast: false,
            swiftcastActive: true);

        Assert.Null(decision);
    }

    [Fact]
    public void VariantRaiseIIIsUsedWhenResurrectionIsRestricted()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false,
                VariantRaiseUseLimitedRaiseII = true
            },
            acrUsesSwiftcast: false,
            raiseId: 29734,
            job: JobId.WhiteMage,
            resurrectionRestricted: true);

        Assert.NotNull(decision);
        Assert.Equal(29734u, decision.Value.ActionId);
    }

    [Fact]
    public void VariantRaiseIIDoesNotAutoConsumeLimitedRaiseByDefault()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false
            },
            acrUsesSwiftcast: false,
            raiseId: 29734,
            job: JobId.WhiteMage,
            resurrectionRestricted: true);

        Assert.Null(decision);
    }

    [Fact]
    public void VariantRaiseIsNotUsedWhenResurrectionIsRestrictedWithoutRaiseII()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false,
                VariantRaiseUseLimitedRaiseII = true
            },
            acrUsesSwiftcast: false,
            raiseId: 29731,
            job: JobId.WhiteMage,
            resurrectionRestricted: true);

        Assert.Null(decision);
    }

    [Fact]
    public void VariantRaiseIIIsPreferredWhenBothRaiseActionsAreAvailable()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = false,
                VariantRaiseUseLimitedRaiseII = true
            },
            acrUsesSwiftcast: false,
            raiseId: 29731,
            raiseId2: 29734,
            job: JobId.WhiteMage,
            resurrectionRestricted: true);

        Assert.NotNull(decision);
        Assert.Equal(29734u, decision.Value.ActionId);
    }

    [Fact]
    public void VariantRaiseDoesNotUseSwiftcastWhenAcrOwnsIt()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = false,
                VariantRaiseUseSwiftcast = true
            },
            acrUsesSwiftcast: true);

        Assert.Null(decision);
    }

    [Fact]
    public void VariantRaiseUsesActiveSwiftcastForInstantCast()
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = false,
                VariantRaiseUseSwiftcast = true
            },
            acrUsesSwiftcast: false,
            swiftcastActive: true);

        Assert.NotNull(decision);
        Assert.Equal(29731u, decision.Value.ActionId);
        Assert.Equal(0, decision.Value.CastTimeMs);
    }

    [Theory]
    [InlineData(148u)]
    [InlineData(1140u)]
    public void AutoRaiseSkipsDeadTargetWithPendingRaiseStatus(uint pendingStatusId)
    {
        var decision = Select(
            new CombatRoutineSettings { IsEnabled = true, AutoRaise = true },
            new DutyActionSettings
            {
                AutoUseVariantActions = true,
                VariantRaiseAllowHardcast = true,
                VariantRaiseUseSwiftcast = true
            },
            acrUsesSwiftcast: false,
            targetPendingRaiseStatusId: pendingStatusId);

        Assert.Null(decision);
    }

    private static FrameworkActionChoice? Select(CombatRoutineSettings settings, DutyActionSettings variantSettings,
        bool acrUsesSwiftcast, bool swiftcastActive = false, uint raiseId = 29731,
        JobId job = JobId.BlackMage, bool resurrectionRestricted = false, uint raiseId2 = 0,
        uint targetPendingRaiseStatusId = 0)
    {
        PhantomActionSlots slots = default;
        slots[0] = raiseId;
        if (raiseId2 != 0)
            slots[1] = raiseId2;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => 8000L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) =>
            method.Name == nameof(IMemApiDuty.InVariantCriterionDungeon)
                ? true
                : DispatchProxyStub.Default(method.ReturnType));
        var decision = new FrameworkRaiseDecision(settings, actions, variantSettings, duty);
        var frame = Frame(swiftcastActive, job, resurrectionRestricted, targetPendingRaiseStatusId);
        return decision.Select(frame, canUseOgcd: true, out _, acrUsesSwiftcast: acrUsesSwiftcast);
    }

    private static CombatFrame Frame(bool swiftcastActive, JobId job, bool resurrectionRestricted, uint targetPendingRaiseStatusId = 0)
    {
        var member = CombatRoutineServiceFixture.Member(MemberId, 2) with
        {
            CurrentHp = 0,
            MaxHp = 1000,
            IsDead = true,
            IsTargetable = true,
            PositionYalms = new Vector3(2, 0, 0)
        };
        var self = CombatRoutineServiceFixture.Friendly(PlayerId, 0) with
        {
            PositionYalms = Vector3.Zero,
            IsTargetable = true
        };
        var party = new PartyMemberSnapshot(2, MemberId, JobId.WhiteMage, 100, 0, 1000, 0, 0, true)
        {
            IsTargetable = true,
            Role = JobRole.Healer,
            PositionYalms = new Vector3(2, 0, 0)
        };
        var window = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2500,
            GcdRemainingMs: 0,
            GcdQueueOpenMs: 0,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 0,
            SafetyMarginMs: 0,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 2,
            AllowedWeaves: 2,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 2,
            CanSubmitGcd: true,
            OgcdQueueOpen: true,
            CanSubmitOgcd: true,
            SecondHalfOpen: true,
            ClosedForCycle: false);
        var statuses = new List<StatusSnapshot>();
        if (swiftcastActive)
            statuses.Add(new StatusSnapshot(PlayerId, 167, PlayerId, 10_000, 1));
        if (resurrectionRestricted)
            statuses.Add(new StatusSnapshot(PlayerId, 3380, PlayerId, 10_000, 1));
        if (targetPendingRaiseStatusId != 0)
            statuses.Add(new StatusSnapshot(MemberId, targetPendingRaiseStatusId, PlayerId, 60_000, 1));
        return new CombatFrame
        {
            Header = new(1000, 0, 1),
            Player = new(PlayerId, job, 100, Vector3.Zero, 0, 100, 100, 10_000, 10_000,
                IsMoving: false, IsDead: false, InCombat: true),
            Party = new[] { party },
            Entities = new[] { self, member },
            Statuses = statuses.ToArray(),
            Encounter = new() { InCombat = true, IsPvp = false },
            ExecutionWindow = window
        };
    }
}
