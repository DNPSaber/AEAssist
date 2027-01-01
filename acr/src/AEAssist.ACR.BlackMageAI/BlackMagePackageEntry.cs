using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.BlackMage;

[assembly: CombatRoutinePackage("AEAssist.ACR.BlackMageAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师 PvE 轮转、减伤、控制命令、实时事实与倒计时起手入口。</summary>
public sealed class BlackMagePackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    public const string FactPolyglot = "blm.polyglot";
    public const string FactTripleCharges = "blm.triple_charges";
    public const string FactSwiftReady = "blm.swift_ready";
    public const string FactInstantBudget = "blm.instant_budget";
    public const string FactLlActive = "blm.ll_active";
    public const string FactLlInCircle = "blm.ll_in_circle";
    public const string FactLlRemainingMs = "blm.ll_remaining_ms";
    public const string FactRetraceReady = "blm.retrace_ready";
    public const string FactAmReady = "blm.am_ready";
    public const string FactAstralSoul = "blm.astral_soul";
    public const string FactInFire = "blm.in_fire";
    public const string FactCastRemainingMs = "blm.cast_remaining_ms";
    public const string FactDoubleLeyLinesStrategy = "blm.experiment.double_ley_lines_strategy";
    public const string FactDoubleLeyLinesTriggers = "blm.experiment.double_ley_lines_triggers";
    public const string FactDoubleLeyLinesHastedGcds = "blm.experiment.double_ley_lines_hasted_gcds";
    public const string FactDoubleLeyLinesSavedMs = "blm.experiment.double_ley_lines_saved_ms";

    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.BlackMageAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(new("ai.blm"), "Black Mage", "AEAssist4", [JobId.BlackMage],
            MinLevel: BlackMageJobFacts.MinLevel, MaxLevel: BlackMageJobFacts.MaxLevel)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId.Value != "ai.blm")
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var policy = new BlackMagePolicy(
            _host?.Services.Get<ICombatTimeline>(),
            _host?.Services.Get<ICasterMoveCommitmentChannel>());
        var commands = new BlackMageCommands(policy.Tracker);
        var targeting = new BlackMageTargeting(policy);
        var debugMonitor = new AcrDebugMonitor<BlackMageDebugMetrics>();
        var debugPanel = new BlackMageDebugPanel(debugMonitor);
        return Rotation.Create()
            .ActionCatalog(BlackMageActions.Catalog)
            .Ui(BlackMageSettings.Ui)
            .StandalonePanels(debugPanel)
            .Plans([BlackMageOpener.Build()])
            .AoeTargeting(targeting.Select)
            .Mitigation(BlackMageMitigation.Select)
            .Command(BlackMageCommands.CommandMitPartyAddle, BlackMageCommands.MitPartyAddle, BlackMageCommands.SpecMitPartyAddle)
            .Command(BlackMageCommands.CommandMitSelfManaward, BlackMageCommands.MitSelfManaward, BlackMageCommands.SpecMitSelfManaward)
            .Command(BlackMageCommands.CommandUtilAntiKb, BlackMageCommands.UtilAntiKb, BlackMageCommands.SpecUtilAntiKb)
            .Command(BlackMageCommands.CommandReserveInstants, commands.ReserveInstants, BlackMageCommands.SpecReserveInstants)
            .Command(BlackMageCommands.CommandReleaseReserve, commands.ReleaseReserve, BlackMageCommands.SpecReleaseReserve)
            .Command(BlackMageCommands.CommandHoldLeyLines, commands.HoldLeyLines, BlackMageCommands.SpecHoldLeyLines)
            .Command(BlackMageCommands.CommandReleaseLeyLines, commands.ReleaseLeyLines, BlackMageCommands.SpecReleaseLeyLines)
            .Command(BlackMageCommands.CommandUseLeyLines, commands.UseLeyLines, BlackMageCommands.SpecUseLeyLines)
            .Command(BlackMageCommands.CommandSetRetracePolicy, commands.SetRetracePolicy, BlackMageCommands.SpecSetRetracePolicy)
            .Command(BlackMageCommands.CommandUseRetrace, commands.UseRetrace, BlackMageCommands.SpecUseRetrace)
            .Command(BlackMageCommands.CommandUseBtl, commands.UseBtl, BlackMageCommands.SpecUseBtl)
            .Command(BlackMageCommands.CommandSetAmPolicy, commands.SetAmPolicy, BlackMageCommands.SpecSetAmPolicy)
            .Command(BlackMageCommands.CommandSetTurretMode, commands.SetTurretMode, BlackMageCommands.SpecSetTurretMode)
            .Command(BlackMageCommands.CommandSetAddRetargetMode, commands.SetAddRetargetMode, BlackMageCommands.SpecSetAddRetargetMode)
            .Command(BlackMageCommands.CommandRestoreDefaults, commands.RestoreDefaults, BlackMageCommands.SpecRestoreDefaults)
            .Facts(
                new RotationFactDeclaration(FactPolyglot, RotationFactKind.Int64)
                {
                    Summary = "Current Polyglot stacks (0-3).",
                },
                new RotationFactDeclaration(FactTripleCharges, RotationFactKind.Int64)
                {
                    Summary = "Current Triplecast charges (0-2).",
                },
                new RotationFactDeclaration(FactSwiftReady, RotationFactKind.Bool)
                {
                    Summary = "Whether Swiftcast is ready to execute.",
                },
                new RotationFactDeclaration(FactInstantBudget, RotationFactKind.Int64)
                {
                    Summary = "Combined instant-cast GCD budget (polyglot, triple, swift, paradox, firestarter).",
                },
                new RotationFactDeclaration(FactLlActive, RotationFactKind.Bool)
                {
                    Summary = "Whether Ley Lines status (737) is active.",
                },
                new RotationFactDeclaration(FactLlInCircle, RotationFactKind.Bool)
                {
                    Summary = "Whether Circle of Power status (738) is active.",
                },
                new RotationFactDeclaration(FactLlRemainingMs, RotationFactKind.Int64)
                {
                    Summary = "Remaining Ley Lines duration in milliseconds.",
                },
                new RotationFactDeclaration(FactRetraceReady, RotationFactKind.Bool)
                {
                    Summary = "Whether Ley Lines is active and Retrace is ready.",
                },
                new RotationFactDeclaration(FactAmReady, RotationFactKind.Bool)
                {
                    Summary = "Whether Aetherial Manipulation is ready.",
                },
                new RotationFactDeclaration(FactAstralSoul, RotationFactKind.Int64)
                {
                    Summary = "Current Astral Soul stacks (0-6).",
                },
                new RotationFactDeclaration(FactInFire, RotationFactKind.Bool)
                {
                    Summary = "Whether Astral Fire is active.",
                },
                new RotationFactDeclaration(FactCastRemainingMs, RotationFactKind.Int64)
                {
                    Summary = "Remaining hardcast duration in milliseconds (0 when not casting).",
                },
                new RotationFactDeclaration(FactDoubleLeyLinesStrategy, RotationFactKind.Text)
                {
                    Summary = "Enabled B15b double-anchor Ley Lines strategy name (off when disabled).",
                },
                new RotationFactDeclaration(FactDoubleLeyLinesTriggers, RotationFactKind.Int64)
                {
                    Summary = "Second-anchor Ley Lines placements actually triggered by the experiment.",
                },
                new RotationFactDeclaration(FactDoubleLeyLinesHastedGcds, RotationFactKind.Int64)
                {
                    Summary = "Estimated hasted GCDs in the last proven second anchor interval.",
                },
                new RotationFactDeclaration(FactDoubleLeyLinesSavedMs, RotationFactKind.Int64)
                {
                    Summary = "Estimated time saved by haste in the last proven second anchor interval.",
                })
            .OnEnter(_ =>
            {
                policy.Reset();
                debugMonitor.Reset();
            })
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame);
                debugMonitor.Observe(frame, BlackMageDebugPanel.SampleMetrics);
                if (context is ILifecycleContext lifecycle)
                    PublishFacts(policy, frame, lifecycle);
            })
            .Resolver(ResolverLane.Pull, "blackmage-pull", (frame, context) =>
            {
                var result = policy.Pull(frame, context);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "blm-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Always, "blackmage-idle-ogcd", (frame, context) =>
            {
                var win = frame.ExecutionWindow;
                if (win is { CanSubmitOgcd: false, CanSubmitIdleOgcd: true })
                {
                    var result = policy.IdleOgcd(frame, context, out var ruleId);
                    debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "blm-idle-ogcd", in result);
                    return result;
                }

                if (!win.CanSubmitOgcd
                    && win.OgcdQueueOpen
                    && !win.ClosedForCycle
                    && !win.ServerAckPending
                    && win.SubmittedReservations == 0
                    && win.PrePullOpenMs is not > 0
                    && win.GcdRemainingMs is > 0
                    && win.GcdQueueOpenMs is > 0
                    && win.GcdRemainingMs <= win.GcdQueueOpenMs)
                {
                    var tailResult = policy.GcdTailOgcd(frame, context, out var tailRuleId);
                    debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, tailRuleId ?? "blm-tail-ogcd", in tailResult);
                    return tailResult;
                }

                return ResolverResult.NoDecision;
            })
            // v3 受限窗口接管：候选与纯前瞻只覆盖受限移动/读条窗口（移动、窄读条上限、停手迫近）；
            // 非受限帧不产出候选/空预告，继续由既有 blackmage-gcd 与旧路径处理；此键旧 handler 在
            // v1/v2/Plan/脱战等非候选路径保持 NoDecision，不改变原优先链。
            .Resolver(ResolverLane.Gcd, BlackMagePolicy.WindowGcdResolverName, static (_, _) => ResolverResult.NoDecision)
            .WithCandidates(ResolverLane.Gcd, BlackMagePolicy.WindowGcdResolverName, policy.BuildWindowGcdCandidates, policy.OnWindowGcdCandidateAccepted)
            .WithOutlook(policy.BuildOutlook)
            .Resolver(ResolverLane.Gcd, "blackmage-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "blm-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "blackmage-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "blm-ogcd", in result);
                return result;
            });
    }

    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    public void Stop() => _host = null;

    private static void PublishFacts(BlackMagePolicy policy, ICombatFrame frame, ILifecycleContext lifecycle)
    {
        if (!BlackMagePolicy.TryState(frame, out var level, out var gauge))
            return;

        var buffs = policy.GetPlayerBuffMask(frame);
        var playerId = frame.Player.ObjectId;
        var llActive = (buffs & BlackMagePolicy.BuffLeyLines) != 0;
        var llInCircle = (buffs & BlackMagePolicy.BuffCircleOfPower) != 0;
        var llRemainingMs = llActive
            ? Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, playerId, BlackMageJobFacts.LeyLinesStatus) ?? 0L)
            : 0L;
        long tripleCharges = level >= BlackMageJobFacts.TriplecastLevel
            ? FrameQuery.Action(frame, BlackMageActions.Triplecast.Key)?.CurrentCharges ?? 0
            : 0;
        var swiftReady = level >= BlackMageJobFacts.SwiftcastLevel
            && BlackMagePolicy.Ready(frame, BlackMageActions.Swiftcast);
        long tripleActiveStacks = (buffs & BlackMagePolicy.BuffTriplecast) != 0
            ? (buffs & BlackMagePolicy.TriplecastStacksMask) >> BlackMagePolicy.TriplecastStacksShift
            : 0;
        var swiftActive = (buffs & BlackMagePolicy.BuffSwiftcast) != 0;
        var paradoxReady = level >= BlackMageJobFacts.ParadoxLevel && gauge.IsParadoxActive;
        var firestarter = (buffs & BlackMagePolicy.BuffFirestarter) != 0;
        var instantBudget = gauge.PolyglotStacks
            + tripleActiveStacks
            + (tripleCharges * 3L)
            + (swiftActive ? 1L : 0L)
            + (swiftReady ? 1L : 0L)
            + (paradoxReady ? 1L : 0L)
            + (firestarter ? 1L : 0L);
        var retraceReady = llActive && BlackMagePolicy.Ready(frame, BlackMageActions.Retrace);
        var amReady = BlackMagePolicy.Ready(frame, BlackMageActions.AetherialManipulation);
        var castRemainingMs = frame.Player.IsCasting == true
            ? Math.Max(0L, frame.Player.CastRemainingMs ?? 0L)
            : 0L;

        lifecycle.TrySetFact(FactPolyglot, SettingValue.FromInt64(gauge.PolyglotStacks));
        lifecycle.TrySetFact(FactTripleCharges, SettingValue.FromInt64(tripleCharges));
        lifecycle.TrySetFact(FactSwiftReady, SettingValue.FromBool(swiftReady));
        lifecycle.TrySetFact(FactInstantBudget, SettingValue.FromInt64(instantBudget));
        lifecycle.TrySetFact(FactLlActive, SettingValue.FromBool(llActive));
        lifecycle.TrySetFact(FactLlInCircle, SettingValue.FromBool(llInCircle));
        lifecycle.TrySetFact(FactLlRemainingMs, SettingValue.FromInt64(llRemainingMs));
        lifecycle.TrySetFact(FactRetraceReady, SettingValue.FromBool(retraceReady));
        lifecycle.TrySetFact(FactAmReady, SettingValue.FromBool(amReady));
        lifecycle.TrySetFact(FactAstralSoul, SettingValue.FromInt64(gauge.AstralSoulStacks));
        lifecycle.TrySetFact(FactInFire, SettingValue.FromBool(gauge.InAstralFire));
        lifecycle.TrySetFact(FactCastRemainingMs, SettingValue.FromInt64(castRemainingMs));
        var experimentOn = BlackMagePolicy.ReadBoolSetting(lifecycle, BlackMageSettings.ExperimentDoubleLeyLines, false);
        var experiments = policy.Experiments;
        lifecycle.TrySetFact(
            FactDoubleLeyLinesStrategy,
            SettingValue.FromText(experimentOn ? BlackMageExperimentState.StrategyDoubleLeyLines : BlackMageExperimentState.StrategyOff));
        lifecycle.TrySetFact(FactDoubleLeyLinesTriggers, SettingValue.FromInt64(experiments.DoubleLeyLinesTriggers));
        lifecycle.TrySetFact(FactDoubleLeyLinesHastedGcds, SettingValue.FromInt64(experiments.LastUsefulHastedGcds));
        lifecycle.TrySetFact(FactDoubleLeyLinesSavedMs, SettingValue.FromInt64(experiments.LastEstimatedSavedMs));
    }
}
