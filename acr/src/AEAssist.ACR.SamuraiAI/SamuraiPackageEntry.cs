using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;

[assembly: CombatRoutinePackage("AEAssist.ACR.SamuraiAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.SamuraiAI;

/// <summary>注册覆盖 PvE 等级同步的武士循环。</summary>
public sealed class SamuraiPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private static readonly RotationId RotationId = new("ai.sam");
    private ICombatRoutineHostAbilities? _host;
    private ICombatTimeline? _timelineSource;

    public const string FactKaeshiReserveStrategy = "sam.experiment.kaeshi_reserve_strategy";
    public const string FactKaeshiReserveTriggers = "sam.experiment.kaeshi_reserve_triggers";
    public const string FactMeditateStrategy = "sam.experiment.meditate_strategy";
    public const string FactMeditateTriggers = "sam.experiment.meditate_triggers";
    public const string FactMeditateTicks = "sam.experiment.meditate_ticks";
    public const string FactMeditateExits = "sam.experiment.meditate_exits";
    public const string FactYatenStrategy = "sam.experiment.yaten_strategy";
    public const string FactYatenTriggers = "sam.experiment.yaten_triggers";

    public PackageId PackageId => new("AEAssist.ACR.SamuraiAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [new(RotationId, "Samurai", "AEAssist4", [JobId.Samurai], MinLevel: SamuraiJobFacts.MinLevel, MaxLevel: SamuraiJobFacts.MaxLevel)];

    public void Start(ICombatRoutineHostAbilities host)
    {
        _host = host;
        _timelineSource = host.Services.Get<ICombatTimeline>();
    }

    public void Stop()
    {
        _host = null;
        _timelineSource = null;
    }

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId != RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        _timelineSource ??= _host?.Services.Get<ICombatTimeline>();
        var debugMonitor = new AcrDebugMonitor<SamuraiDebugMetrics>();
        var debugPanel = new SamuraiDebugPanel(debugMonitor);
        var policy = new SamuraiPolicy(_timelineSource, () => _host?.Log);
        var targeting = new SamuraiTargeting(policy);
        var positionalPublisher = new MeleePositionalPlanPublisher(() => _host);

        return Rotation.Create()
            .ActionCatalog(SamuraiActions.Catalog)
            .Ui(SamuraiSettings.Ui)
            .StandalonePanels(debugPanel)
            .AoeTargeting(targeting.Select)
            .ManagesAutoTrueNorth()
            .Facts(
                new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64),
                new RotationFactDeclaration(FactKaeshiReserveStrategy, RotationFactKind.Text)
                {
                    Summary = "Enabled B15b Kaeshi-reservation strategy name (off when disabled).",
                },
                new RotationFactDeclaration(FactKaeshiReserveTriggers, RotationFactKind.Int64)
                {
                    Summary = "Distinct Kaeshi-reservation windows actually triggered.",
                },
                new RotationFactDeclaration(FactMeditateStrategy, RotationFactKind.Text)
                {
                    Summary = "Enabled B15b auto-Meditate strategy name (off when disabled).",
                },
                new RotationFactDeclaration(FactMeditateTriggers, RotationFactKind.Int64)
                {
                    Summary = "Accepted auto-Meditate attempts.",
                },
                new RotationFactDeclaration(FactMeditateTicks, RotationFactKind.Int64)
                {
                    Summary = "Observed effective Meditate ticks (Kenki/Meditation gains) delivered.",
                },
                new RotationFactDeclaration(FactMeditateExits, RotationFactKind.Int64)
                {
                    Summary = "Auto-Meditate exit requests (target return, move deadline, mitigation).",
                },
                new RotationFactDeclaration(FactYatenStrategy, RotationFactKind.Text)
                {
                    Summary = "Enabled B15b Yaten strategy name (off when disabled).",
                },
                new RotationFactDeclaration(FactYatenTriggers, RotationFactKind.Int64)
                {
                    Summary = "Distinct gated Yaten uses actually triggered.",
                })
            .Command(SamuraiCommands.CommandFeint, SamuraiCommands.MitPartyFeint, SamuraiCommands.SpecFeint)
            .Command(SamuraiCommands.CommandTengentsu, SamuraiCommands.MitSelfTengentsu, SamuraiCommands.SpecTengentsu)
            .Command(SamuraiCommands.CommandTrueNorth, SamuraiCommands.UtilTrueNorth, SamuraiCommands.SpecTrueNorth)
            .Command(SamuraiCommands.CommandAntiKb, SamuraiCommands.UtilAntiKb, SamuraiCommands.SpecAntiKb)
            .Mitigation((frame, context, request) => SamuraiMitigation.Select(frame, context, request, policy.Experiments))
            .OnEnter(_ =>
            {
                debugMonitor.Reset();
                policy.Reset();
                positionalPublisher.Clear();
            })
            .OnExit(_ => positionalPublisher.Clear())
            .OnUpdate((frame, context) =>
            {
                policy.Observe(frame, context);
                policy.PublishMobilityLease(frame, context);
                debugMonitor.Observe(frame, SamuraiDebugPanel.Sample);
                var plan = policy.EvaluatePositionalPlan(frame, context);
                positionalPublisher.Publish(in plan);
                var desiredPositional = SamuraiPolicy.ResolveDesiredPositional(frame, in plan);
                context.TrySetFact(
                    "melee.desired_positional",
                    SettingValue.FromInt64(desiredPositional));
                if (context is ILifecycleContext lifecycle)
                    PublishExperimentFacts(policy, lifecycle);
            })
            // B15b 自动默想实验通道（Always / IdleOgcd）：默认关闭时恒为 NoDecision，不改变原 GCD/oGCD 链路。
            .Resolver(ResolverLane.Always, "samurai-idle-ogcd", (frame, context) =>
            {
                var result = policy.IdleOgcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Always, ruleId ?? "sam-idle-ogcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "samurai-gcd", (frame, context) =>
            {
                var result = policy.Gcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId ?? "sam-gcd", in result);
                return result;
            })
            .Resolver(ResolverLane.Ogcd, "samurai-ogcd", (frame, context) =>
            {
                var result = policy.Ogcd(frame, context, out var ruleId);
                debugMonitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId ?? "sam-ogcd", in result);
                return result;
            })
            // v3 纯前瞻：仅预告下一发硬读条的起手提前量与有效读条时长，供宿主 P11 与 P5 停步预告；
            // 不写状态/承诺/冻结，未获选前的停步预告只走此通道。受理后的排队冻结由宿主既有 pending queued cast 路径建立。
            .WithOutlook(policy.BuildOutlook);
    }

    private static void PublishExperimentFacts(SamuraiPolicy policy, ILifecycleContext lifecycle)
    {
        var experiments = policy.Experiments;
        lifecycle.TrySetFact(FactKaeshiReserveStrategy, SettingValue.FromText(experiments.KaeshiReserveStrategy));
        lifecycle.TrySetFact(FactKaeshiReserveTriggers, SettingValue.FromInt64(experiments.KaeshiReserveTriggers));
        lifecycle.TrySetFact(FactMeditateStrategy, SettingValue.FromText(experiments.MeditateStrategy));
        lifecycle.TrySetFact(FactMeditateTriggers, SettingValue.FromInt64(experiments.MeditateTriggers));
        lifecycle.TrySetFact(FactMeditateTicks, SettingValue.FromInt64(experiments.MeditateTicks));
        lifecycle.TrySetFact(FactMeditateExits, SettingValue.FromInt64(experiments.MeditateExits));
        lifecycle.TrySetFact(FactYatenStrategy, SettingValue.FromText(experiments.YatenStrategy));
        lifecycle.TrySetFact(FactYatenTriggers, SettingValue.FromInt64(experiments.YatenTriggers));
    }
}
