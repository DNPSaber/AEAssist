using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

[assembly: CombatRoutinePackage("StarterAcr", ContractVersion = CombatRoutineContractVersion.Current)]

namespace StarterAcr;

/// <summary>外部自研 ACR 最小示例包（吟游诗人 1–100 级）：演示分层模态路由（PriorityPhase + PriorityChain.EvaluatePhases）、Context + GcdRules + OgcdRules 范式、Standard UI 构建器、标准命令与开怪守卫。</summary>
public sealed class StarterPackage : IRoutinePackage
{
    private const string RotationIdValue = "starter.bard";
    private const string BurstEnabledKey = "starter.burst.enabled";
    private const string BurstToggleMutationKey = "starter.burst.toggle";
    private const string TroubadourHotkeyKey = "starter.troubadour";
    private const float WeaponRangeYalms = 25f;
    private const long PrePullLeadWindowMs = 500;
    private const uint SprintActionId = 3;

    internal static readonly ActionCatalogEntry HeavyShot = new(
        new("heavy-shot"),
        ActionKind.Gcd,
        CanonicalId: BardActionIds.HeavyShot,
        ActionTargetCompatibility.Hostile,
        RequiresReplacementResolution: true);

    internal static readonly ActionCatalogEntry BurstShot = new(
        new("burst-shot"),
        ActionKind.Gcd,
        CanonicalId: BardActionIds.BurstShot,
        ActionTargetCompatibility.Hostile,
        RequiresReplacementResolution: false);

    internal static readonly ActionCatalogEntry Troubadour = new(
        new("troubadour"),
        ActionKind.Ogcd,
        CanonicalId: BardActionIds.Troubadour,
        ActionTargetCompatibility.Self,
        RequiresReplacementResolution: false);

    internal static readonly ActionCatalogEntry SecondWind = new(
        new("second-wind"),
        ActionKind.Ogcd,
        CanonicalId: BardActionIds.SecondWind,
        ActionTargetCompatibility.Self,
        RequiresReplacementResolution: false);

    internal static readonly ActionCatalogEntry Sprint = new(
        new("sprint"),
        ActionKind.Ogcd,
        CanonicalId: SprintActionId,
        ActionTargetCompatibility.Self,
        RequiresReplacementResolution: false);

    private static readonly ActionCatalog Catalog = new([HeavyShot, BurstShot, Troubadour, SecondWind, Sprint]);

    private static readonly RotationUi UiSchema = new AcrStandardUiBuilder()
        .AddToggle(
            BurstEnabledKey,
            "starter.burst.enabled", // 启用爆发
            shortLabelKey: null,
            defaultValue: true,
            sectionKey: "starter.title",
            descriptionKey: "starter.burst.enabled_hint")
        .AddHotkey(
            TroubadourHotkeyKey,
            "starter.troubadour", // 行吟 (团队减伤)
            new HotkeyChord(VirtualKeys.VK_T, Control: true),
            new Binding(BindingKind.Command, "mit.party"),
            iconActionId: Troubadour.CanonicalId)
        .AddMutation(
            BurstToggleMutationKey,
            BurstEnabledKey,
            SettingValue.FromBool(false))
        .Build();

    private static readonly CommandSpec MitPartySpec = AcrCommonCommands.MitigationSpec(
        "Request Troubadour party mitigation within the next oGCD weave window.",
        "mit.party");

    private static readonly CommandSpec UtilSprintSpec = AcrCommonCommands.UtilitySpec(
        "Request Sprint within the next oGCD weave window.",
        "util.sprint");

    /// <summary>返回包唯一标识（必须与程序集特性 <see cref="CombatRoutinePackageAttribute"/> 一致）。</summary>
    public PackageId PackageId => new("StarterAcr");

    /// <summary>声明本包提供的循环定义列表。</summary>
    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(new(RotationIdValue), "Starter Bard", "External", [JobId.Bard], MinLevel: 1, MaxLevel: 100),
    ];

    /// <summary>按循环标识装配动作目录、作者 UI、标准控制命令与优先级规则链。</summary>
    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId.Value != RotationIdValue)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        var monitor = new AcrDebugMonitor<StarterDebugMetrics>();
        return Rotation.Create()
            .ActionCatalog(Catalog)
            .Ui(UiSchema)
            .Command("mit.party", static (frame, _) => AcrCommonCommands.ExecuteSelfOgcd(frame, Troubadour, JobId.Bard), MitPartySpec)
            .Command("util.sprint", static (frame, _) => AcrCommonCommands.ExecuteSelfOgcd(frame, Sprint, JobId.Bard), UtilSprintSpec)
            .OnEnter(_ => monitor.Reset())
            .OnUpdate((frame, _) => monitor.Observe(frame, static f => new StarterDebugMetrics(f.Encounter.InCombat == true, f.Player.Level)))
            .Resolver(ResolverLane.Pull, "starter-pull", (frame, context) =>
            {
                var result = ResolvePull(frame, context);
                monitor.Record(frame.Header.SampledAtMs, ResolverLane.Pull, "starter.pull.pre-pull", in result);
                return result;
            })
            .Resolver(ResolverLane.Gcd, "starter-gcd", (frame, context) => ResolveGcd(frame, context, monitor))
            .Resolver(ResolverLane.Ogcd, "starter-ogcd", (frame, context) => ResolveOgcd(frame, context, monitor));
    }

    private static ResolverResult ResolvePull(ICombatFrame frame, IResolverContext context)
    {
        _ = context;
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _)
            || frame.ExecutionWindow.PrePullOpenMs is not (> 0 and { } countdown)
            || countdown > PrePullLeadWindowMs
            || !frame.ExecutionWindow.CanSubmitGcd)
        {
            return ResolverResult.NoDecision;
        }

        if (!TargetQuery.TryAttackTarget(frame, out var target, out var nativeTargetObjectId, WeaponRangeYalms)
            || target is not ({ IsBoss: true } or { IsDummy: true }))
        {
            return ResolverResult.NoDecision;
        }

        var actionTarget = ActionTarget.ForObjectId(nativeTargetObjectId ?? target.ObjectId);
        if (TryReadyOnTarget(frame, BurstShot, nativeTargetObjectId))
            return IntentBuild.Gcd(BurstShot.Key, actionTarget, prePull: true);

        if (TryReadyOnTarget(frame, HeavyShot, nativeTargetObjectId))
            return IntentBuild.Gcd(HeavyShot.Key, actionTarget, prePull: true);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveGcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrDebugMonitor<StarterDebugMetrics> monitor)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _))
            return ResolverResult.NoDecision;

        // 倒计时预拉阶段由 Pull 队列接管；脱战且无宿主主动攻击授权或敌方未进战时不主动开怪。
        if (frame.ExecutionWindow.PrePullOpenMs is > 0 || !frame.ExecutionWindow.CanSubmitGcd)
            return ResolverResult.NoDecision;

        if (!TryCreateCombatContext(frame, context, out var ctx))
            return ResolverResult.NoDecision;

        var result = StarterGcdRules.Evaluate(in ctx, out var ruleId);
        if (ruleId is not null)
            monitor.Record(frame.Header.SampledAtMs, ResolverLane.Gcd, ruleId, in result);
        return result;
    }

    private static ResolverResult ResolveOgcd(
        ICombatFrame frame,
        IResolverContext context,
        AcrDebugMonitor<StarterDebugMetrics> monitor)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _))
            return ResolverResult.NoDecision;

        if (frame.ExecutionWindow.PrePullOpenMs is > 0 || !frame.ExecutionWindow.CanSubmitOgcd)
            return ResolverResult.NoDecision;

        if (!TryCreateCombatContext(frame, context, out var ctx))
            return ResolverResult.NoDecision;

        var result = StarterOgcdRules.Evaluate(in ctx, out var ruleId);
        if (ruleId is not null)
            monitor.Record(frame.Header.SampledAtMs, ResolverLane.Ogcd, ruleId, in result);
        return result;
    }

    private static bool TryCreateCombatContext(ICombatFrame frame, IResolverContext context, out StarterContext ctx)
    {
        if (frame.Encounter.InCombat != true && !frame.IsProactiveAttack && !FrameQuery.IsCurrentTargetInCombat(frame))
        {
            ctx = default;
            return false;
        }

        // 安全读取布尔设置：即使设置未声明或类型为非布尔，也零异常回退到默认值。
        var burstEnabled = SettingQuery.ReadBoolOrDefault(context, BurstEnabledKey, true);

        if (!TargetQuery.TryAttackTarget(frame, out var target, out var nativeTargetObjectId, WeaponRangeYalms))
        {
            ctx = default;
            return false;
        }

        var actionTarget = ActionTarget.ForObjectId(nativeTargetObjectId ?? target.ObjectId);
        ctx = new StarterContext(frame, context, target, actionTarget, nativeTargetObjectId, burstEnabled);
        return true;
    }

    internal static bool TryReadyOnTarget(ICombatFrame frame, in ActionCatalogEntry entry, ulong? nativeTargetObjectId)
    {
        var state = FrameQuery.Action(frame, entry.Key);
        return ActionReadyQuery.TryReadyResolved(state, entry, frame.AoeDisabled, out var resolvedId)
            && (entry.RequiresReplacementResolution || resolvedId == entry.CanonicalId)
            && ActionReadyQuery.AcceptsNativeTarget(state, nativeTargetObjectId);
    }

    private readonly record struct StarterDebugMetrics(bool InCombat, byte? Level);
}
