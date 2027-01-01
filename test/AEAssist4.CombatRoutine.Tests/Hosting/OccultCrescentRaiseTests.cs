using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 蜃景幻界新月岛辅助复活（苏生/魔复活）：瞬发且不消耗 MP，可用时优先于常规复活与即刻准备，并保留血线门控与落地防重。
public sealed class OccultCrescentRaiseTests
{
    private const uint OccultSouth = 1252;
    private const uint OccultNorth = 1346;
    private const uint NormalTerritory = 1000;
    private const ulong PlayerId = 1;
    private const ulong DeadMemberId = 2;
    private const ulong AliveAllyId = 3;
    private const uint ReviveId = 41634;
    private const uint OccultRaiseId = 49070;
    private const uint SwiftcastId = 7561;
    private const uint ThinAirId = 7430;
    private const uint WhmRaiseId = 125;
    private const uint SmnRaiseId = 173;
    private const uint RdmVerraiseId = 7523;
    private const uint SwiftcastStatusId = 167;
    private const uint DualcastStatusId = 1249;
    private const uint CannotBeRaisedStatusId = 4263;

    [Theory]
    [InlineData(ReviveId, JobId.WhiteMage, SwiftcastStatusId)]
    [InlineData(OccultRaiseId, JobId.WhiteMage, SwiftcastStatusId)]
    [InlineData(ReviveId, JobId.Summoner, 0u)]
    [InlineData(OccultRaiseId, JobId.Summoner, 0u)]
    [InlineData(ReviveId, JobId.RedMage, DualcastStatusId)]
    [InlineData(OccultRaiseId, JobId.RedMage, DualcastStatusId)]
    public void OccultRaiseTakesPriorityOverJobRaiseEvenWithSwiftcastOrDualcast(
        uint occultRaiseId, JobId job, uint instantStatusId)
    {
        var decision = Select(
            occultRaiseId,
            job: job,
            playerStatusId: instantStatusId,
            allowHardcastRaise: true);

        Assert.NotNull(decision);
        Assert.Equal(occultRaiseId, decision.Value.ActionId);
        Assert.Equal("host.action.raise", decision.Value.Intent.ActionKey.Value);
        Assert.Equal(ActionKind.Gcd, decision.Value.Intent.Kind);
        Assert.Equal(0L, decision.Value.CastTimeMs);
        Assert.Equal(DeadMemberId, decision.Value.Target?.ObjectId);
    }

    [Theory]
    [InlineData(ReviveId, JobId.WhiteMage)]
    [InlineData(OccultRaiseId, JobId.WhiteMage)]
    [InlineData(ReviveId, JobId.Summoner)]
    [InlineData(OccultRaiseId, JobId.Summoner)]
    public void OccultRaiseSuppressesSwiftcastAndThinAirDuringOgcdWindowWhenReadyForNextGcd(
        uint occultRaiseId, JobId job)
    {
        var decision = Select(
            occultRaiseId,
            job: job,
            canSubmitGcd: false,
            canUseOgcd: true,
            gcdRemainingMs: 1200f,
            occultCooldownMs: 1200f,
            holdFrame: out var holdFrame);

        Assert.Null(decision);
        Assert.False(holdFrame);
    }

    [Theory]
    [InlineData(ReviveId, 30_000f, true, false, OccultSouth)]
    [InlineData(OccultRaiseId, 30_000f, true, false, OccultNorth)]
    [InlineData(ReviveId, 0f, false, false, OccultSouth)]
    [InlineData(OccultRaiseId, 0f, true, true, OccultSouth)]
    [InlineData(ReviveId, 0f, true, false, NormalTerritory)]
    public void FallsBackToJobRaiseWhenOccultRaiseOnCooldownOrDisabledOrOutsideTerritory(
        uint occultRaiseId, float occultCooldownMs, bool autoUseOccult, bool disableAction, uint territoryId)
    {
        var dutySettings = new DutyActionSettings { AutoUseOccultCrescentActions = autoUseOccult };
        if (disableAction)
            dutySettings.DisabledOccultCrescentActions.Add(occultRaiseId);

        var decision = Select(
            occultRaiseId,
            job: JobId.Summoner,
            territoryId: territoryId,
            occultCooldownMs: occultCooldownMs,
            dutySettings: dutySettings,
            playerStatusId: SwiftcastStatusId);

        Assert.NotNull(decision);
        Assert.Equal(SmnRaiseId, decision.Value.ActionId);
    }

    [Theory]
    [InlineData(ReviveId)]
    [InlineData(OccultRaiseId)]
    public void FallsBackToSwiftcastPreparationDuringOgcdWindowWhenOccultRaiseOnCooldown(uint occultRaiseId)
    {
        var decision = Select(
            occultRaiseId,
            job: JobId.Summoner,
            canSubmitGcd: false,
            canUseOgcd: true,
            gcdRemainingMs: 1200f,
            occultCooldownMs: 25_000f);

        Assert.NotNull(decision);
        Assert.Equal(SwiftcastId, decision.Value.ActionId);
        Assert.Equal("host.action.raise.swiftcast", decision.Value.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(ReviveId, JobId.WhiteMage, JobRole.Tank, 40, false)]
    [InlineData(OccultRaiseId, JobId.WhiteMage, JobRole.Tank, 40, false)]
    [InlineData(ReviveId, JobId.WhiteMage, JobRole.Tank, 50, true)]
    [InlineData(OccultRaiseId, JobId.WhiteMage, JobRole.Tank, 50, true)]
    [InlineData(ReviveId, JobId.WhiteMage, JobRole.MagicDps, 30, false)]
    [InlineData(ReviveId, JobId.Bard, JobRole.MagicDps, 30, false)]
    [InlineData(OccultRaiseId, JobId.Bard, JobRole.MagicDps, 30, false)]
    [InlineData(ReviveId, JobId.Bard, JobRole.MagicDps, 50, true)]
    [InlineData(OccultRaiseId, JobId.Bard, JobRole.MagicDps, 50, true)]
    public void OccultRaiseHonorsHealthEmergencyGateForHealerAndNonHealer(
        uint occultRaiseId, JobId playerJob, JobRole aliveAllyRole, int aliveAllyHpPercent, bool expectedRaise)
    {
        var decision = Select(
            occultRaiseId,
            job: playerJob,
            aliveAllyRole: aliveAllyRole,
            aliveAllyHpPercent: aliveAllyHpPercent);

        if (expectedRaise)
        {
            Assert.NotNull(decision);
            Assert.Equal(occultRaiseId, decision.Value.ActionId);
        }
        else
        {
            Assert.Null(decision);
        }
    }

    [Theory]
    [InlineData(ReviveId, 400L, false)]
    [InlineData(OccultRaiseId, 400L, false)]
    [InlineData(ReviveId, 1_100L, true)]
    [InlineData(OccultRaiseId, 1_100L, true)]
    public void RecentlyUsedOccultRaiseBlocksDuplicateJobRaiseDuringLandingWindow(
        uint occultRaiseId, long elapsedSinceRaiseMs, bool expectedFallback)
    {
        const long nowMs = 5_000L;
        var history = new ExecutionHistory(new[]
        {
            new ExecutionHistoryEntry(
                1,
                new AttemptId(1, 1),
                null,
                new ActionCatalogKey("host.action.raise"),
                occultRaiseId,
                PlayerId,
                DeadMemberId,
                null,
                nowMs - elapsedSinceRaiseMs,
                ExecutionHistoryState.Submitted,
                ExecutionEvidenceKind.RequestAccepted)
        });

        var decision = Select(
            occultRaiseId,
            job: JobId.WhiteMage,
            occultCooldownMs: 60_000f,
            playerStatusId: SwiftcastStatusId,
            nowMs: nowMs,
            history: history);

        if (expectedFallback)
        {
            Assert.NotNull(decision);
            // 落地窗结束后，白魔回退常规复活流程（先准备无中生有）。
            Assert.Equal(ThinAirId, decision.Value.ActionId);
        }
        else
        {
            Assert.Null(decision);
        }
    }

    [Theory]
    [InlineData(ReviveId)]
    [InlineData(OccultRaiseId)]
    public void OccultRaiseWorksWithZeroMpAndHardcastDisabledAndAcrManagedRaise(uint occultRaiseId)
    {
        var decision = Select(
            occultRaiseId,
            job: JobId.WhiteMage,
            hasEnoughMp: false,
            allowHardcastRaise: false,
            suppressNormalRaise: true,
            isMoving: true);

        Assert.NotNull(decision);
        Assert.Equal(occultRaiseId, decision.Value.ActionId);
        Assert.Equal(0L, decision.Value.CastTimeMs);
    }

    [Theory]
    [InlineData(ReviveId)]
    [InlineData(OccultRaiseId)]
    public void OccultRaiseSkipsCannotBeRaisedTargetAndValidateOccultRaiseBlocksIt(uint occultRaiseId)
    {
        var decision = Select(
            occultRaiseId,
            job: JobId.WhiteMage,
            targetStatusId: CannotBeRaisedStatusId,
            playerStatusId: SwiftcastStatusId);

        Assert.Null(decision);

        var config = new Configuration { DutyActions = new() { AutoUseOccultCrescentActions = true } };
        PhantomActionSlots slots = default;
        slots[0] = occultRaiseId;
        var actions = CreateActions(slots, occultRaiseId, 0f, hasEnoughMp: true);
        var automation = new DutyActionAutomation(config, actions, null);
        var frame = BuildFrame(
            JobId.WhiteMage,
            OccultSouth,
            canSubmitGcd: true,
            canUseOgcd: true,
            gcdRemainingMs: 0f,
            playerStatusId: 0,
            targetStatusId: CannotBeRaisedStatusId,
            aliveAllyRole: null,
            aliveAllyHpPercent: 100,
            isMoving: false,
            nowMs: 1_000L,
            history: default);
        var targetEntity = frame.Entities.Span.ToArray().Single(e => e.ObjectId == DeadMemberId);
        var frozen = ActionTargetResolver.FreezeEntity(targetEntity);
        var source = DispatchProxyStub.Create<ICombatFrameSnapshotSource>((method, args) =>
        {
            if (method.Name == nameof(ICombatFrameSnapshotSource.TryReadLiveEntity) && (ulong)args![0]! == DeadMemberId)
            {
                args[1] = targetEntity;
                return true;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

        Assert.Equal(ErrorCode.TargetUnavailable, automation.ValidateOccultRaise(frame, occultRaiseId, frozen, source));
    }

    [Theory]
    [InlineData(ReviveId)]
    [InlineData(OccultRaiseId)]
    public void SchedulerSubmitsOccultRaiseAheadOfJobRaiseAndOtherPhantomActions(uint occultRaiseId)
    {
        const uint shurikenId = 49062;
        var config = new Configuration
        {
            CombatRoutine = new() { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true },
            DutyActions = new() { AutoUseOccultCrescentActions = true }
        };
        PhantomActionSlots slots = default;
        slots[0] = shurikenId;
        slots[1] = occultRaiseId;
        var actions = CreateActions(slots, occultRaiseId, 0f, hasEnoughMp: true);
        var scheduler = new CombatScheduler(
            config.CombatRoutine,
            aoeActions: null,
            frameworkActionDecision: new(config.CombatRoutine, actions, null, config.DutyActions),
            diagnosticsEnabled: false,
            actions: actions,
            dutyActions: new(config, actions, null));
        var executor = new HarnessExecutionHost();
        var frame = BuildFrame(
            JobId.RedMage,
            OccultSouth,
            canSubmitGcd: true,
            canUseOgcd: true,
            gcdRemainingMs: 0f,
            playerStatusId: DualcastStatusId,
            targetStatusId: 0,
            aliveAllyRole: null,
            aliveAllyHpPercent: 100,
            isMoving: false,
            nowMs: 1_000L,
            history: default);

        scheduler.ExecuteFrame(frame, new(1_000L, PlayerId, 0f, 2500f, 0f, false), executor, null, true, false);

        var attempt = Assert.Single(scheduler.Attempts);
        Assert.Equal(occultRaiseId, attempt.ActualId);
        Assert.Equal("host.action.raise", attempt.ActionKey.Value);
        Assert.Equal(DeadMemberId, executor.Target.ObjectId);
    }

    [Theory]
    [InlineData(ReviveId)]
    [InlineData(OccultRaiseId)]
    public void CombatRoutineServiceRoutesFrameworkRaiseKeyToOccultValidation(uint occultRaiseId)
    {
        using var configDirectory = new TemporaryDirectory("AEAssist4.OccultRaiseValidate");
        var configuration = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new() { IsEnabled = true, AutoRaise = true, RaiseScope = RaiseTargetScope.PartyOnly },
            DutyActions = new() { AutoUseOccultCrescentActions = true }
        };
        PhantomActionSlots slots = default;
        slots[0] = occultRaiseId;
        uint? submittedActionId = null;
        ulong? submittedTargetId = null;
        // 刻意让 IsUnlocked / IsLevelEnough 返回 false，证明新月岛复活走的是 ValidateOccultRaise 而非普通技能解锁检查。
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2500f,
            nameof(IMemApiAction.GetRemainingGCDMs) => 0f,
            nameof(IMemApiAction.TryUseAction) => CaptureUseAction((uint)args![0]!, ((ResolvedActionTarget)args[2]!).ObjectId, ref submittedActionId, ref submittedTargetId),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var deadMember = CombatRoutineServiceFixture.Member(DeadMemberId, 2) with
        {
            CurrentHp = 0,
            MaxHp = 1000,
            IsDead = true,
            IsTargetable = true,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.Healer
        };
        var selfEntity = CombatRoutineServiceFixture.Friendly(PlayerId, 0) with
        {
            PositionYalms = Vector3.Zero,
            IsTargetable = true,
            CurrentHp = 1000,
            MaxHp = 1000
        };
        var deadParty = new PartyMemberSnapshot(2, DeadMemberId, JobId.WhiteMage, 100, 0, 1000, 0, 0, true)
        {
            IsTargetable = true,
            Role = JobRole.Healer,
            PositionYalms = new Vector3(4, 0, 0)
        };
        var source = new OccultRaiseSnapshotSource(OccultSouth, [selfEntity, deadMember], [deadParty]);
        using var service = CombatRoutineTestHost.Create(
            actions,
            CombatRoutineServiceStubs.Aura(),
            CombatRoutineServiceStubs.Client(),
            source,
            configuration,
            CombatRoutineServiceStubs.PluginInterface(configDirectory.Path),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(configuration, actions, CombatRoutineServiceStubs.Aura()));

        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            dispatcher,
            new RecordingInput
            {
                State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                    PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
            },
            new HotkeyCapture());
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);

        Assert.Equal(occultRaiseId, submittedActionId);
        Assert.Equal(DeadMemberId, submittedTargetId);

        var host = (IActionExecutionHost)service;
        var intent = new ActionIntent(
            new ActionCatalogKey("host.action.raise"),
            ActionKind.Gcd,
            ActionLane.Gcd,
            ActionTarget.ForObjectId(DeadMemberId),
            Source: "host.action");
        var frozen = ActionTargetResolver.FreezeEntity(deadMember);

        Assert.Equal(ErrorCode.None, host.ValidateLive(intent, occultRaiseId, frozen));

        configuration.DutyActions.DisabledOccultCrescentActions.Add(occultRaiseId);
        Assert.Equal(ErrorCode.ActionUnavailable, host.ValidateLive(intent, occultRaiseId, frozen));

        configuration.DutyActions.DisabledOccultCrescentActions.Remove(occultRaiseId);
        configuration.CombatRoutine.AutoRaise = false;
        Assert.Equal(ErrorCode.ActionUnavailable, host.ValidateLive(intent, occultRaiseId, frozen));
    }

    [Theory]
    [InlineData(ReviveId)]
    [InlineData(OccultRaiseId)]
    public void CastedOccultRaiseDoesNotPreemptInstantJobRaiseOrSuppressSwiftcast(uint occultRaiseId)
    {
        var instantJobDecision = Select(
            occultRaiseId,
            job: JobId.Summoner,
            occultCastTimeMs: 2_500L,
            playerStatusId: SwiftcastStatusId,
            allowHardcastRaise: true);

        Assert.NotNull(instantJobDecision);
        Assert.Equal(SmnRaiseId, instantJobDecision.Value.ActionId);

        var ogcdPrepDecision = Select(
            occultRaiseId,
            job: JobId.Summoner,
            canSubmitGcd: false,
            canUseOgcd: true,
            gcdRemainingMs: 1200f,
            occultCooldownMs: 1200f,
            occultCastTimeMs: 2_500L,
            allowHardcastRaise: true);

        Assert.NotNull(ogcdPrepDecision);
        Assert.Equal(SwiftcastId, ogcdPrepDecision.Value.ActionId);
        Assert.Equal("host.action.raise.swiftcast", ogcdPrepDecision.Value.Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(ReviveId, false, false, false, 0u, false, false)]
    [InlineData(ReviveId, true, true, false, 0u, false, false)]
    [InlineData(ReviveId, true, false, true, 0u, false, false)]
    [InlineData(ReviveId, true, false, false, SwiftcastStatusId, false, false)]
    [InlineData(ReviveId, true, false, false, 0u, true, false)]
    [InlineData(ReviveId, true, false, false, 0u, false, true)]
    [InlineData(OccultRaiseId, true, false, false, 0u, false, true)]
    public void CastedOccultRaiseHonorsHardcastAndMovementGates(
        uint occultRaiseId, bool allowHardcastRaise, bool isMoving, bool holdCasts,
        uint playerStatusId, bool instantOnlyMode, bool expectedRaise)
    {
        const long castTimeMs = 2_500L;
        var decision = Select(
            occultRaiseId,
            job: JobId.Bard,
            occultCastTimeMs: castTimeMs,
            allowHardcastRaise: allowHardcastRaise,
            isMoving: isMoving,
            holdCasts: holdCasts,
            playerStatusId: playerStatusId,
            mode: instantOnlyMode ? RaiseSelectionMode.InstantOnly : RaiseSelectionMode.All);

        if (expectedRaise)
        {
            Assert.NotNull(decision);
            Assert.Equal(occultRaiseId, decision.Value.ActionId);
            Assert.Equal(castTimeMs, decision.Value.CastTimeMs);
        }
        else
        {
            Assert.Null(decision);
        }
    }

    [Theory]
    [InlineData(ReviveId, 1_500L, false)]
    [InlineData(OccultRaiseId, 1_500L, false)]
    [InlineData(ReviveId, 3_000L, true)]
    [InlineData(OccultRaiseId, 3_000L, true)]
    public void CastedOccultRaisePropagatesCastTimeToCastSubmissionGateInScheduler(
        uint occultRaiseId, long maxCastTimeMs, bool expectedSubmitted)
    {
        const long castTimeMs = 2_500L;
        var config = new Configuration
        {
            CombatRoutine = new() { IsEnabled = true, AutoRaise = true, AllowHardcastRaise = true },
            DutyActions = new() { AutoUseOccultCrescentActions = true }
        };
        PhantomActionSlots slots = default;
        slots[0] = occultRaiseId;
        var actions = CreateActions(slots, occultRaiseId, 0f, hasEnoughMp: true, occultCastTimeMs: castTimeMs);
        var scheduler = new CombatScheduler(
            config.CombatRoutine,
            aoeActions: null,
            frameworkActionDecision: new(config.CombatRoutine, actions, null, config.DutyActions),
            diagnosticsEnabled: false,
            actions: actions,
            dutyActions: new(config, actions, null));
        var executor = new HarnessExecutionHost();
        var frame = BuildFrame(
            JobId.Bard,
            OccultSouth,
            canSubmitGcd: true,
            canUseOgcd: true,
            gcdRemainingMs: 0f,
            playerStatusId: 0,
            targetStatusId: 0,
            aliveAllyRole: null,
            aliveAllyHpPercent: 100,
            isMoving: false,
            nowMs: 1_000L,
            history: default);
        var hostState = new ExecutionHostState(1_000L, PlayerId, 0f, 2500f, 0f, false)
        {
            MaxCastTimeMs = maxCastTimeMs
        };

        scheduler.ExecuteFrame(frame, hostState, executor, null, true, false);

        if (expectedSubmitted)
        {
            var attempt = Assert.Single(scheduler.Attempts);
            Assert.Equal(occultRaiseId, attempt.ActualId);
            Assert.Equal("host.action.raise", attempt.ActionKey.Value);
        }
        else
        {
            Assert.Empty(scheduler.Attempts);
            Assert.Equal(0, executor.Requests);
        }
    }

    private static ActionUseResult CaptureUseAction(uint actionId, ulong targetId, ref uint? capturedActionId, ref ulong? capturedTargetId)
    {
        capturedActionId = actionId;
        capturedTargetId = targetId;
        return ActionUseResult.Success;
    }

    private sealed class OccultRaiseSnapshotSource(
        uint territoryId,
        EntitySnapshot[] entities,
        PartyMemberSnapshot[] party) : ICombatFrameSnapshotSource
    {
        public long MonotonicTimeMs => 1_000L;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, territoryId, 1);
        public PlayerSnapshot? ReadPlayer() => new(PlayerId, JobId.WhiteMage, 100, Vector3.Zero, 0, 1000, 1000, 10_000, 10_000,
            IsMoving: false, IsDead: false, InCombat: true);
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) { target = default; return true; }
        public bool TryReadEncounter(out EncounterSnapshot encounter)
        {
            encounter = new EncounterSnapshot(true, 0, null, 1, null, DutyState.InProgress, 0, false, false, false, null);
            return true;
        }
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            entities.CopyTo(destination);
            count = entities.Length;
            return true;
        }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
        {
            party.CopyTo(destination);
            count = party.Length;
            return true;
        }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count) { count = 0; return true; }
        public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new(EventLossKind.Complete, null);
            return 0;
        }
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity)
        {
            foreach (var candidate in entities)
            {
                if (candidate.ObjectId == objectId)
                {
                    entity = candidate;
                    return true;
                }
            }
            entity = default;
            return false;
        }
    }

    private static FrameworkActionChoice? Select(
        uint occultRaiseId,
        JobId job,
        uint territoryId = OccultSouth,
        bool canSubmitGcd = true,
        bool canUseOgcd = true,
        float gcdRemainingMs = 0f,
        float occultCooldownMs = 0f,
        long occultCastTimeMs = 0L,
        uint playerStatusId = 0,
        uint targetStatusId = 0,
        bool allowHardcastRaise = false,
        bool hasEnoughMp = true,
        bool suppressNormalRaise = false,
        bool isMoving = false,
        bool holdCasts = false,
        RaiseSelectionMode mode = RaiseSelectionMode.All,
        DutyActionSettings? dutySettings = null,
        JobRole? aliveAllyRole = null,
        int aliveAllyHpPercent = 100,
        long nowMs = 1_000L,
        ExecutionHistory history = default)
        => Select(
            occultRaiseId,
            job,
            out _,
            territoryId,
            canSubmitGcd,
            canUseOgcd,
            gcdRemainingMs,
            occultCooldownMs,
            occultCastTimeMs,
            playerStatusId,
            targetStatusId,
            allowHardcastRaise,
            hasEnoughMp,
            suppressNormalRaise,
            isMoving,
            holdCasts,
            mode,
            dutySettings,
            aliveAllyRole,
            aliveAllyHpPercent,
            nowMs,
            history);

    private static FrameworkActionChoice? Select(
        uint occultRaiseId,
        JobId job,
        out bool holdFrame,
        uint territoryId = OccultSouth,
        bool canSubmitGcd = true,
        bool canUseOgcd = true,
        float gcdRemainingMs = 0f,
        float occultCooldownMs = 0f,
        long occultCastTimeMs = 0L,
        uint playerStatusId = 0,
        uint targetStatusId = 0,
        bool allowHardcastRaise = false,
        bool hasEnoughMp = true,
        bool suppressNormalRaise = false,
        bool isMoving = false,
        bool holdCasts = false,
        RaiseSelectionMode mode = RaiseSelectionMode.All,
        DutyActionSettings? dutySettings = null,
        JobRole? aliveAllyRole = null,
        int aliveAllyHpPercent = 100,
        long nowMs = 1_000L,
        ExecutionHistory history = default)
    {
        PhantomActionSlots slots = default;
        slots[0] = occultRaiseId;
        var actions = CreateActions(slots, occultRaiseId, occultCooldownMs, hasEnoughMp, occultCastTimeMs);
        var settings = new CombatRoutineSettings
        {
            IsEnabled = true,
            AutoRaise = true,
            AllowHardcastRaise = allowHardcastRaise
        };
        var decision = new FrameworkRaiseDecision(settings, actions, dutySettings ?? new DutyActionSettings());
        var frame = BuildFrame(
            job,
            territoryId,
            canSubmitGcd,
            canUseOgcd,
            gcdRemainingMs,
            playerStatusId,
            targetStatusId,
            aliveAllyRole,
            aliveAllyHpPercent,
            isMoving,
            nowMs,
            history);
        return decision.Select(
            frame,
            canUseOgcd: canUseOgcd,
            out holdFrame,
            holdCasts: holdCasts,
            mode: mode,
            suppressNormalRaise: suppressNormalRaise);
    }

    private static IMemApiAction CreateActions(
        PhantomActionSlots slots,
        uint occultRaiseId,
        float occultCooldownMs,
        bool hasEnoughMp,
        long occultCastTimeMs = 0L)
    {
        return DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadPhantomActions) => slots,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => (uint)args![0]! is WhmRaiseId or SmnRaiseId or RdmVerraiseId or SwiftcastId or ThinAirId,
            nameof(IMemApiAction.IsLevelEnough) => (uint)args![0]! is WhmRaiseId or SmnRaiseId or RdmVerraiseId or SwiftcastId or ThinAirId,
            nameof(IMemApiAction.IsReady) => (uint)args![0]! is SwiftcastId or ThinAirId,
            nameof(IMemApiAction.IsReadyOnTarget) => (uint)args![0]! != occultRaiseId || occultCooldownMs <= 0f,
            nameof(IMemApiAction.CanQueueGcd) => false,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.GetCooldownMs) => (uint)args![0]! == occultRaiseId ? occultCooldownMs : 0f,
            nameof(IMemApiAction.IsResourceSufficient) => hasEnoughMp,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.GetCastTimeMs) => (uint)args![0]! == occultRaiseId ? occultCastTimeMs : 8000L,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
    }

    private static CombatFrame BuildFrame(
        JobId job,
        uint territoryId,
        bool canSubmitGcd,
        bool canUseOgcd,
        float gcdRemainingMs,
        uint playerStatusId,
        uint targetStatusId,
        JobRole? aliveAllyRole,
        int aliveAllyHpPercent,
        bool isMoving,
        long nowMs,
        ExecutionHistory history)
    {
        var self = CombatRoutineServiceFixture.Friendly(PlayerId, 0) with
        {
            PositionYalms = Vector3.Zero,
            IsTargetable = true,
            CurrentHp = 1000,
            MaxHp = 1000
        };
        var deadMember = CombatRoutineServiceFixture.Member(DeadMemberId, 2) with
        {
            CurrentHp = 0,
            MaxHp = 1000,
            IsDead = true,
            IsTargetable = true,
            PositionYalms = new Vector3(4, 0, 0),
            Role = JobRole.Healer
        };
        var deadParty = new PartyMemberSnapshot(2, DeadMemberId, JobId.WhiteMage, 100, 0, 1000, 0, 0, true)
        {
            IsTargetable = true,
            Role = JobRole.Healer,
            PositionYalms = new Vector3(4, 0, 0)
        };

        var entities = new List<EntitySnapshot> { self, deadMember };
        var party = new List<PartyMemberSnapshot> { deadParty };
        if (aliveAllyRole is { } role)
        {
            var hp = (uint)Math.Clamp(aliveAllyHpPercent * 10, 1, 1000);
            entities.Add(CombatRoutineServiceFixture.Member(AliveAllyId, 3) with
            {
                CurrentHp = hp,
                MaxHp = 1000,
                IsDead = false,
                IsTargetable = true,
                PositionYalms = new Vector3(5, 0, 0),
                Role = role
            });
            party.Add(new PartyMemberSnapshot(3, AliveAllyId, null, 100, hp, 1000, 0, 10_000, false)
            {
                IsTargetable = true,
                Role = role,
                PositionYalms = new Vector3(5, 0, 0)
            });
        }

        var statuses = new List<StatusSnapshot>();
        if (playerStatusId != 0)
            statuses.Add(new StatusSnapshot(PlayerId, playerStatusId, PlayerId, 10_000, 1));
        if (targetStatusId != 0)
            statuses.Add(new StatusSnapshot(DeadMemberId, targetStatusId, PlayerId, 10_000, 1));

        var window = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2500,
            GcdRemainingMs: (long)gcdRemainingMs,
            GcdQueueOpenMs: canSubmitGcd ? 0L : Math.Max(0L, (long)gcdRemainingMs - 500L),
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 0,
            SafetyMarginMs: 0,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: canUseOgcd ? 2 : 0,
            AllowedWeaves: 2,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: canUseOgcd ? 2 : 0,
            CanSubmitGcd: canSubmitGcd,
            OgcdQueueOpen: canUseOgcd,
            CanSubmitOgcd: canUseOgcd,
            SecondHalfOpen: canUseOgcd,
            ClosedForCycle: false);

        return new CombatFrame
        {
            Header = new(nowMs, territoryId, 1),
            Player = new(PlayerId, job, 100, Vector3.Zero, 0, 1000, 1000, 10_000, 10_000,
                IsMoving: isMoving, IsDead: false, InCombat: true),
            Party = party.ToArray(),
            Entities = entities.ToArray(),
            Statuses = statuses.ToArray(),
            Encounter = new() { InCombat = true, IsPvp = false },
            ExecutionWindow = window,
            ExecutionHistory = history
        };
    }
}
