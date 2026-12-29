using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.TankSupportBar;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证支援栏的目标状态、动作变化、长冷却、保护复位与全量采样开关。</summary>
public sealed class TankSupportBarServiceTests
{
    [Fact]
    public void RequiresFullFrameSamplingOnlyWhileEnabledAndTank()
    {
        var state = new FakeState();
        var harness = new Harness(state);
        harness.Frames.OnCombatFrame(Frame(JobId.Paladin), false, false);
        Assert.False(harness.Frames.RequiresFullFrameSampling);

        harness.Config.TankSupportBar.Enabled = true;
        Assert.True(harness.Frames.RequiresFullFrameSampling);

        harness.Frames.OnCombatFrame(Frame(JobId.Machinist), false, false);
        Assert.False(harness.Frames.RequiresFullFrameSampling);

        harness.Frames.OnCombatFrame(Frame(JobId.Warrior), false, false);
        Assert.True(harness.Frames.RequiresFullFrameSampling);

        harness.Config.TankSupportBar.Enabled = false;
        Assert.False(harness.Frames.RequiresFullFrameSampling);
    }

    [Fact]
    public void SlotStateReportsPlayerDeadTargetableAndRange()
    {
        var state = new FakeState();
        var harness = new Harness(state);
        harness.Config.TankSupportBar.Enabled = true;

        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2)), false, false);
        var ready = harness.Service.GetSlotState(2);
        Assert.Equal(TankSupportUnavailableReason.None, ready.Reason);
        Assert.True(ready.TargetReady);
        Assert.True(ready.CanActivate);

        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2, targetable: false)), false, false);
        var untargetable = harness.Service.GetSlotState(2);
        Assert.Equal(TankSupportUnavailableReason.Untargetable, untargetable.Reason);
        Assert.False(untargetable.TargetReady);

        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2, position: new Vector3(100f, 0f, 0f))), false, false);
        Assert.Equal(TankSupportUnavailableReason.OutOfRange, harness.Service.GetSlotState(2).Reason);

        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2, dead: true)), false, false);
        Assert.Equal(TankSupportUnavailableReason.Dead, harness.Service.GetSlotState(2).Reason);

        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2), playerDead: true), false, false);
        Assert.Equal(TankSupportUnavailableReason.PlayerDead, harness.Service.GetSlotState(2).Reason);
    }

    [Fact]
    public void GunbreakerResolvesUpgradedAction()
    {
        var state = new FakeState { ActionChange = true };
        var harness = new Harness(state);
        harness.Config.TankSupportBar.Enabled = true;
        harness.Frames.OnCombatFrame(Frame(JobId.Gunbreaker, Member(2)), false, false);

        Assert.Equal(25758u, harness.Service.ResolveActionId(TankSupportMode.Primary));
        Assert.Equal(25758u, harness.Service.GetSlotState(2).ActionId);
    }

    [Fact]
    public void CaptureActionSnapshotMatchesPerSlotStateAndSamplesOnceForAllSlots()
    {
        var state = new FakeState { ActionChange = true };
        var harness = new Harness(state);
        harness.Config.TankSupportBar.Enabled = true;
        harness.Frames.OnCombatFrame(Frame(JobId.Gunbreaker, Member(2)), false, false);

        var selection = harness.Service.CurrentSelection!.Value;
        var snapshot = harness.Service.CaptureActionSnapshot(selection);
        for (byte slot = TankSupportBarSettings.FirstSlot;
             slot < TankSupportBarSettings.FirstSlot + TankSupportBarSettings.SlotCount;
             slot++)
        {
            var batched = harness.Service.GetSlotState(slot, in snapshot);
            Assert.Equal(slot, batched.Slot);
            Assert.Equal(25758u, batched.ActionId);
            Assert.Equal(slot == 2 ? TankSupportUnavailableReason.None : TankSupportUnavailableReason.EmptySlot, batched.Reason);
        }

        Assert.Equal(1, state.SampleCount);
    }

    [Fact]
    public void LongCooldownBlocksKeyboardActivationAndKeepsCoverMode()
    {
        var state = new FakeState();
        var harness = new Harness(state);
        harness.Config.TankSupportBar.Enabled = true;
        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2)), false, false);
        harness.Service.SetMode(TankSupportMode.Cover);
        state.CooldownMs = 5_000f;

        Assert.False(harness.Service.TryActivate(2));
        Assert.Equal(0, state.DispatchCount);
        Assert.Equal(TankSupportMode.Cover, harness.Service.Mode);

        state.CooldownMs = 0f;
        Assert.True(harness.Service.TryActivate(2));
        Assert.Equal(1, state.DispatchCount);
        Assert.Equal(TankSupportMode.Primary, harness.Service.Mode);
        Assert.True(harness.Service.IsSlotActive(2));

        state.NowMs = 400;
        Assert.False(harness.Service.IsSlotActive(2));
    }

    [Fact]
    public void RejectedDispatchKeepsCoverModeAndDoesNotHighlight()
    {
        var state = new FakeState { DispatchAccepted = false };
        var harness = new Harness(state);
        harness.Config.TankSupportBar.Enabled = true;
        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2)), false, false);
        harness.Service.SetMode(TankSupportMode.Cover);

        Assert.False(harness.Service.TryActivate(2));
        Assert.Equal(1, state.DispatchCount);
        Assert.Equal(TankSupportMode.Cover, harness.Service.Mode);
        Assert.False(harness.Service.IsSlotActive(2));
    }

    [Fact]
    public void SwitchingJobsResetsCoverMode()
    {
        var state = new FakeState();
        var harness = new Harness(state);
        harness.Config.TankSupportBar.Enabled = true;
        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2)), false, false);
        harness.Service.SetMode(TankSupportMode.Cover);
        Assert.Equal(TankSupportMode.Cover, harness.Service.Mode);

        harness.Frames.OnCombatFrame(Frame(JobId.Warrior, Member(2)), false, false);
        Assert.Equal(TankSupportMode.Primary, harness.Service.Mode);

        harness.Frames.OnCombatFrame(Frame(JobId.Paladin, Member(2)), false, false);
        Assert.Equal(TankSupportMode.Primary, harness.Service.Mode);
    }

    private static CombatFrame Frame(JobId job, PartyMemberSnapshot? member = null, bool playerDead = false)
    {
        var party = member is { } value
            ? new[] { value }
            : System.Array.Empty<PartyMemberSnapshot>();
        var player = new PlayerSnapshot(1UL, job, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsDead: playerDead)
        {
            HitboxRadiusYalms = 0.5f,
        };
        return new CombatFrame(
            Header: default,
            Player: player,
            CurrentTarget: default,
            Party: party,
            Entities: default,
            Statuses: default,
            JobGauge: null,
            ActionStates: default,
            Encounter: default,
            ExecutionWindow: default,
            Events: default,
            ExecutionHistory: default,
            PriorityRequestHistory: default,
            TargetMemory: default);
    }

    private static PartyMemberSnapshot Member(byte slot, bool dead = false, bool targetable = true,
        Vector3? position = null) =>
        new(slot, 100UL + slot, JobId.Warrior, 100, 100_000, 100_000, 10_000, 10_000, dead)
        {
            PositionYalms = position ?? Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = targetable,
        };

    private sealed class FakeState
    {
        public bool ActionChange { get; init; }
        public bool Unlocked { get; set; } = true;
        public bool LevelEnough { get; set; } = true;
        public bool ResourceSufficient { get; set; } = true;
        public bool DispatchAccepted { get; set; } = true;
        public float CooldownMs { get; set; }
        public float ActionRange { get; set; } = 30f;
        public long NowMs { get; set; }
        public int DispatchCount { get; set; }
        public int SampleCount { get; set; }
    }

    private sealed class Harness
    {
        public Configuration Config { get; } = new();
        public TankSupportFrameState Frames { get; }
        public TankSupportBarService Service { get; }

        public Harness(FakeState state)
        {
            Frames = new TankSupportFrameState(Config);
            var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
            {
                nameof(IMemApiAction.CheckActionChange) => ChangeAction(state, args),
                nameof(IMemApiAction.GetCooldownMs) => state.CooldownMs,
                nameof(IMemApiAction.GetNextChargeMs) => 0f,
                nameof(IMemApiAction.GetRemainingGCDMs) => 0f,
                nameof(IMemApiAction.IsUnlocked) => state.Unlocked,
                nameof(IMemApiAction.IsLevelEnough) => state.LevelEnough,
                nameof(IMemApiAction.IsResourceSufficient) => state.ResourceSufficient,
                nameof(IMemApiAction.GetActionRange) => state.ActionRange,
                nameof(IMemApiAction.CurrentCharges) => 1u,
                nameof(IMemApiAction.MaxCharges) => 1,
                nameof(IMemApiAction.SampleHotkeyUiState) => SampleHotkey(state, args),
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            var dispatcher = DispatchProxyStub.Create<IBindingDispatcher>((method, args) =>
            {
                if (method.Name != nameof(IBindingDispatcher.Dispatch) || args is not [CustomHotkeyDefinition, ..])
                    return DispatchProxyStub.Default(method.ReturnType);
                state.DispatchCount++;
                return new BindingDispatchResult(state.DispatchAccepted
                    ? BindingDispatchOutcome.Accepted
                    : BindingDispatchOutcome.Rejected);
            });
            var session = DispatchProxyStub.Create<IRotationUiSession>((method, _) =>
                DispatchProxyStub.Default(method.ReturnType));
            var ui = DispatchProxyStub.Create<IRotationUiService>((method, _) =>
                method.Name == "get_Current" ? session : DispatchProxyStub.Default(method.ReturnType));
            var combat = DispatchProxyStub.Create<ICombatRoutineService>((method, _) => method.Name switch
            {
                "get_IsEnabled" => true,
                "get_IsPaused" => false,
                "get_IsStopped" => false,
                "get_IsPvpArea" => false,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            var clock = DispatchProxyStub.Create<IClock>((method, _) => method.Name switch
            {
                "get_ElapsedMs" => state.NowMs,
                "get_ElapsedMicroseconds" => state.NowMs * 1000,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            Service = new TankSupportBarService(Frames, actions, null, dispatcher, ui, combat, Config, clock);
        }

        private static uint ChangeAction(FakeState state, object?[]? args)
        {
            var baseId = (uint)args![0]!;
            return state.ActionChange && baseId == 16161u ? 25758u : baseId;
        }

        private static HotkeyActionUiSnapshot SampleHotkey(FakeState state, object?[]? args)
        {
            state.SampleCount++;
            var baseId = (uint)args![0]!;
            var checkChange = (bool)args[1]!;
            var actualId = checkChange && state.ActionChange && baseId == 16161u ? 25758u : baseId;
            return new HotkeyActionUiSnapshot(
                actualId,
                state.CooldownMs,
                0f,
                1u,
                1,
                state.Unlocked,
                state.LevelEnough,
                state.Unlocked && state.ResourceSufficient,
                state.Unlocked && state.ResourceSufficient);
        }
    }
}
