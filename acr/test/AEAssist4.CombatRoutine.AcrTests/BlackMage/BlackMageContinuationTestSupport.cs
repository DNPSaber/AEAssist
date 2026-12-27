using System.Reflection;
using System.Runtime.Loader;

namespace AEAssist4.CombatRoutine.Tests;

// B15a 黑魔离线续演测试夹具：ACR 包通过 AssemblyLoadContext 载入（测试工程对 BlackMageAI 仅作构建依赖），
// 用反射构造固定场景/首步/步骤结果，并用 DispatchProxy 实现公开的 IBlackMageContinuationPolicy 端口。
// 测试侧规格类型是独立镜像；所有枚举按模块当前数值对齐，任何数值漂移都会让测试直接失败。

internal enum BlmAxisKind
{
    ForcedMovement = 0,
    Downtime = 1,
    BuffWindow = 2,
}

[Flags]
public enum BlmRejectFlags
{
    None = 0,
    TakesHit = 1 << 0,
    ViolatesConstraint = 1 << 1,
    Expired = 1 << 2,
    ResourceFloorUnmet = 1 << 3,
    InsufficientResource = 1 << 4,
}

[Flags]
internal enum BlmResource
{
    None = 0,
    Mp = 1 << 0,
    Phase = 1 << 1,
    Polyglot = 1 << 2,
    TriplecastCharges = 1 << 3,
    ActiveInstant = 1 << 4,
    Swiftcast = 1 << 5,
    Firestarter = 1 << 6,
    Thunderhead = 1 << 7,
    UmbralHearts = 1 << 8,
    AstralSoul = 1 << 9,
    Enochian = 1 << 10,
    Dot = 1 << 11,
    Overflow = 1 << 12,
}

internal enum BlmStepKind
{
    Action = 0,
    Skip = 1,
    Missing = 2,
}

internal enum BlmDecision
{
    KeepBaseline = 0,
    SelectAlternative = 1,
    Unverified = 2,
}

internal enum BlmReason
{
    None = 0,
    Tie = 1,
    BaselinePreferred = 2,
    NoFeasibleCandidate = 3,
    CandidatesRejected = 4,
    UnstableRanking = 5,
    StateDifferenceNeedsSample = 6,
    BaselineRejected = 7,
    TruncatedAxis = 8,
    UntrustedHorizon = 9,
    IncompleteContinuation = 10,
    NodeBudgetExceeded = 11,
    RecursiveEvaluation = 12,
    InvalidScenario = 13,
    PolicyFailure = 14,
}

internal sealed record BlmStateSpec(
    uint Mp = 8_000,
    byte Af = 3,
    byte Ui = 0,
    byte Uh = 1,
    byte Soul = 0,
    byte Poly = 1,
    byte Triple = 0,
    byte Instant = 0,
    bool Swift = false,
    bool Firestarter = false,
    bool Thunderhead = false,
    long Enochian = 20_000,
    long Dot = 0,
    int PolyOverflow = 0,
    int TripleOverflow = 0,
    int MpOverflow = 0);

internal sealed record BlmAxisEventSpec(BlmAxisKind Kind, long StartMs, long EndMs);

internal sealed record BlmMechanicSpec(long AtMs, long SampleAtMs, BlmResource RequiredResources);

internal sealed record BlmScenarioSpec(
    BlmStateSpec? InitialState = null,
    int BaseGcdMs = 2_400,
    int FirstWindowGcds = 6,
    long StartMs = 0,
    long ActionDelayMs = 500,
    int Seed = 1,
    long FightEndMs = long.MaxValue,
    long TrustedUntilMs = 200_000,
    long AxisCoverageEndMs = 200_000,
    BlmAxisEventSpec[]? Axis = null,
    BlmMechanicSpec[]? Mechanics = null,
    int NodeBudget = 128)
{
    public BlmStateSpec State => InitialState ?? new BlmStateSpec();
}

internal sealed record BlmFirstStepSpec(
    string ActionKey,
    double Potency = 0,
    Func<BlmStateSpec, BlmStateSpec>? NextState = null,
    long? EffectDelayMs = null,
    long ReturnDelayMs = 0,
    BlmRejectFlags Rejection = BlmRejectFlags.None,
    uint MpCost = 0,
    uint MinimumMpAfter = 0,
    byte PolyglotCost = 0,
    byte TriplecastCost = 0,
    byte ActiveInstantCost = 0,
    bool RequiresInstant = false,
    long ExpiresAtMs = long.MaxValue);

internal sealed record BlmStepInput(
    int Depth,
    long SlotStartMs,
    BlmStateSpec State,
    BlmFirstStepSpec? ForcedFirstStep,
    BlmScenarioSpec Scenario);

internal sealed record BlmStepOutcome(
    BlmStepKind Kind,
    string ActionKey = "",
    double Potency = 0,
    long? EffectTimeMs = null,
    long ReturnDelayMs = 0,
    Func<BlmStateSpec, BlmStateSpec>? NextState = null,
    BlmRejectFlags Rejection = BlmRejectFlags.None)
{
    public static BlmStepOutcome Action(
        double potency,
        long? effectTimeMs = null,
        long returnDelayMs = 0,
        Func<BlmStateSpec, BlmStateSpec>? nextState = null,
        BlmRejectFlags rejection = BlmRejectFlags.None) =>
        new(BlmStepKind.Action, Potency: potency, EffectTimeMs: effectTimeMs, ReturnDelayMs: returnDelayMs, NextState: nextState, Rejection: rejection);

    public static BlmStepOutcome Skip(long returnDelayMs = 0) =>
        new(BlmStepKind.Skip, ReturnDelayMs: returnDelayMs);

    public static BlmStepOutcome Missing() => new(BlmStepKind.Missing);
}

internal sealed class BlmContinuationScript
{
    public BlmFirstStepSpec Baseline { get; set; } = new("baseline-fire");
    public List<BlmFirstStepSpec> Alternatives { get; } = [];
    public Func<BlmStepInput, BlmStepOutcome>? Continuation { get; set; }
    public Action<BlmStepInput>? OnStep { get; set; }
    public Action? RecursiveCall { get; set; }
    private bool _recursiveCalled;

    public BlmStepOutcome Step(BlmStepInput input)
    {
        OnStep?.Invoke(input);
        if (input.ForcedFirstStep is { } forced)
        {
            var next = forced.NextState?.Invoke(input.State) ?? input.State;
            var effect = input.SlotStartMs + (forced.EffectDelayMs ?? input.Scenario.ActionDelayMs);
            return new BlmStepOutcome(
                BlmStepKind.Action,
                ActionKey: forced.ActionKey,
                Potency: forced.Potency,
                EffectTimeMs: effect,
                ReturnDelayMs: forced.ReturnDelayMs,
                NextState: _ => next);
        }

        if (RecursiveCall is not null && !_recursiveCalled)
        {
            _recursiveCalled = true;
            RecursiveCall();
        }

        return Continuation is null ? BlmStepOutcome.Action(0) : Continuation(input);
    }

    public BlmFirstStepSpec? FindFirstStep(string actionKey) =>
        string.Equals(Baseline.ActionKey, actionKey, StringComparison.Ordinal)
            ? Baseline
            : Alternatives.Find(a => string.Equals(a.ActionKey, actionKey, StringComparison.Ordinal));
}

/// <summary>DispatchProxy 基类：把离线续演端口的调用转给测试脚本（接口公开，仅离线使用）。</summary>
public class BlmContinuationPolicyProxy : DispatchProxy
{
    internal BlmContinuationScript Script { get; set; } = new();
    internal BlmScenarioSpec ScenarioSpec { get; set; } = new();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
            return null;
        var host = BlmContinuationHost.Instance;
        switch (targetMethod.Name)
        {
            case "SelectBaselineFirstStep":
                return host.BuildFirstStep(Script.Baseline);
            case "GetAlternativeFirstSteps":
                return host.BuildFirstSteps(Script.Alternatives);
            case "Step":
                return host.BuildStepResult(StepInput(args?[0], host), Script);
            default:
                return targetMethod.ReturnType.IsValueType ? Activator.CreateInstance(targetMethod.ReturnType) : null;
        }
    }

    private BlmStepInput StepInput(object? context, BlmContinuationHost host)
    {
        if (context is null)
            throw new InvalidOperationException("Continuation step context must not be null.");
        var depth = (int)host.GetProperty(context, "Depth")!;
        var slotStart = (long)host.GetProperty(context, "SlotStartMs")!;
        var state = host.ReadState(host.GetProperty(context, "State")!);
        var forcedRaw = host.GetProperty(context, "ForcedFirstStep");
        BlmFirstStepSpec? forced = null;
        if (forcedRaw is not null)
        {
            var actionKey = (string)host.GetProperty(forcedRaw, "ActionKey")!;
            forced = Script.FindFirstStep(actionKey);
        }

        return new BlmStepInput(depth, slotStart, state, forced, ScenarioSpec);
    }
}

internal sealed class BlmContinuationHost
{
    private static readonly Lazy<BlmContinuationHost> Lazy = new(static () => new BlmContinuationHost());
    public static BlmContinuationHost Instance => Lazy.Value;

    private readonly Assembly _assembly;
    private readonly Type _scenarioType;
    private readonly Type _stateType;
    private readonly Type _firstStepType;
    private readonly Type _axisEventType;
    private readonly Type _axisKindType;
    private readonly Type _mechanicType;
    private readonly Type _resourceType;
    private readonly Type _stepResultType;
    private readonly Type _stepKindType;
    private readonly Type _rejectionType;
    private readonly Type _engineType;
    private readonly Type _policyType;

    private BlmContinuationHost()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "BlackMageAI", "BlackMageAI.dll");
        _assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        _scenarioType = Type("BlackMageContinuationScenario");
        _stateType = Type("BlackMageContinuationState");
        _firstStepType = Type("BlackMageContinuationFirstStep");
        _axisEventType = Type("BlackMageContinuationAxisEvent");
        _axisKindType = Type("BlackMageContinuationAxisEventKind");
        _mechanicType = Type("BlackMageContinuationMechanic");
        _resourceType = Type("BlackMageContinuationResource");
        _stepResultType = Type("BlackMageContinuationStepResult");
        _stepKindType = Type("BlackMageContinuationStepKind");
        _rejectionType = Type("BlackMageContinuationRejection");
        _engineType = Type("BlackMageContinuationEngine");
        _policyType = Type("IBlackMageContinuationPolicy");
    }

    private Type Type(string name) => _assembly.GetType("AEAssist.ACR.BlackMageAI." + name, throwOnError: true)!;

    public BlmContinuationResultView Run(BlmScenarioSpec scenarioSpec, BlmContinuationScript script)
    {
        var scenario = BuildScenario(scenarioSpec);
        var create = typeof(DispatchProxy).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetGenericArguments().Length == 2);
        var proxy = create.MakeGenericMethod(_policyType, typeof(BlmContinuationPolicyProxy)).Invoke(null, null)!;
        var typedProxy = (BlmContinuationPolicyProxy)proxy;
        typedProxy.Script = script;
        typedProxy.ScenarioSpec = scenarioSpec;

        var evaluate = _engineType.GetMethod("Evaluate", BindingFlags.Public | BindingFlags.Static)!;
        var raw = evaluate.Invoke(null, [scenario, proxy])!;
        return new BlmContinuationResultView(raw, this);
    }

    internal object? GetProperty(object target, string name) =>
        target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

    private static void SetProperty(object target, string name, object? value)
    {
        var property = target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"Missing property {target.GetType().Name}.{name}");
        property.SetValue(target, value);
    }

    private object BuildScenario(BlmScenarioSpec spec)
    {
        var scenario = Activator.CreateInstance(_scenarioType)!;
        SetProperty(scenario, "InitialState", BuildState(spec.State));
        SetProperty(scenario, "BaseGcdMs", spec.BaseGcdMs);
        SetProperty(scenario, "FirstWindowGcds", spec.FirstWindowGcds);
        SetProperty(scenario, "StartMs", spec.StartMs);
        SetProperty(scenario, "ActionDelayMs", spec.ActionDelayMs);
        SetProperty(scenario, "Seed", spec.Seed);
        SetProperty(scenario, "FightEndMs", spec.FightEndMs);
        SetProperty(scenario, "TrustedUntilMs", spec.TrustedUntilMs);
        SetProperty(scenario, "AxisCoverageEndMs", spec.AxisCoverageEndMs);
        SetProperty(scenario, "NodeBudget", spec.NodeBudget);

        var axis = spec.Axis ?? [];
        var axisArray = Array.CreateInstance(_axisEventType, axis.Length);
        for (var i = 0; i < axis.Length; i++)
        {
            var item = Activator.CreateInstance(_axisEventType)!;
            SetProperty(item, "Kind", Enum.ToObject(_axisKindType, (int)axis[i].Kind));
            SetProperty(item, "StartMs", axis[i].StartMs);
            SetProperty(item, "EndMs", axis[i].EndMs);
            axisArray.SetValue(item, i);
        }

        SetProperty(scenario, "OldAxis", axisArray);

        var mechanics = spec.Mechanics ?? [];
        var mechanicArray = Array.CreateInstance(_mechanicType, mechanics.Length);
        for (var i = 0; i < mechanics.Length; i++)
        {
            var item = Activator.CreateInstance(_mechanicType)!;
            SetProperty(item, "AtMs", mechanics[i].AtMs);
            SetProperty(item, "SampleAtMs", mechanics[i].SampleAtMs);
            SetProperty(item, "RequiredResources", Enum.ToObject(_resourceType, (int)mechanics[i].RequiredResources));
            mechanicArray.SetValue(item, i);
        }

        SetProperty(scenario, "KnownMechanics", mechanicArray);
        return scenario;
    }

    private object BuildState(BlmStateSpec spec)
    {
        var state = Activator.CreateInstance(_stateType)!;
        SetProperty(state, "Mp", spec.Mp);
        SetProperty(state, "AstralFireStacks", spec.Af);
        SetProperty(state, "UmbralIceStacks", spec.Ui);
        SetProperty(state, "UmbralHearts", spec.Uh);
        SetProperty(state, "AstralSoulStacks", spec.Soul);
        SetProperty(state, "PolyglotStacks", spec.Poly);
        SetProperty(state, "TriplecastCharges", spec.Triple);
        SetProperty(state, "ActiveInstantStacks", spec.Instant);
        SetProperty(state, "SwiftcastReady", spec.Swift);
        SetProperty(state, "Firestarter", spec.Firestarter);
        SetProperty(state, "Thunderhead", spec.Thunderhead);
        SetProperty(state, "EnochianRemainingMs", spec.Enochian);
        SetProperty(state, "DotRemainingMs", spec.Dot);
        SetProperty(state, "PolyglotOverflowCount", spec.PolyOverflow);
        SetProperty(state, "TriplecastOverflowCount", spec.TripleOverflow);
        SetProperty(state, "MpOverflowCount", spec.MpOverflow);
        return state;
    }

    internal BlmStateSpec ReadState(object state) =>
        new(
            Mp: (uint)GetProperty(state, "Mp")!,
            Af: (byte)GetProperty(state, "AstralFireStacks")!,
            Ui: (byte)GetProperty(state, "UmbralIceStacks")!,
            Uh: (byte)GetProperty(state, "UmbralHearts")!,
            Soul: (byte)GetProperty(state, "AstralSoulStacks")!,
            Poly: (byte)GetProperty(state, "PolyglotStacks")!,
            Triple: (byte)GetProperty(state, "TriplecastCharges")!,
            Instant: (byte)GetProperty(state, "ActiveInstantStacks")!,
            Swift: (bool)GetProperty(state, "SwiftcastReady")!,
            Firestarter: (bool)GetProperty(state, "Firestarter")!,
            Thunderhead: (bool)GetProperty(state, "Thunderhead")!,
            Enochian: (long)GetProperty(state, "EnochianRemainingMs")!,
            Dot: (long)GetProperty(state, "DotRemainingMs")!,
            PolyOverflow: (int)GetProperty(state, "PolyglotOverflowCount")!,
            TripleOverflow: (int)GetProperty(state, "TriplecastOverflowCount")!,
            MpOverflow: (int)GetProperty(state, "MpOverflowCount")!);

    internal object BuildFirstStep(BlmFirstStepSpec spec)
    {
        var step = Activator.CreateInstance(_firstStepType)!;
        SetProperty(step, "ActionKey", spec.ActionKey);
        SetProperty(step, "Rejection", Enum.ToObject(_rejectionType, (int)spec.Rejection));
        SetProperty(step, "MpCost", spec.MpCost);
        SetProperty(step, "MinimumMpAfter", spec.MinimumMpAfter);
        SetProperty(step, "PolyglotCost", spec.PolyglotCost);
        SetProperty(step, "TriplecastCost", spec.TriplecastCost);
        SetProperty(step, "ActiveInstantCost", spec.ActiveInstantCost);
        SetProperty(step, "RequiresInstant", spec.RequiresInstant);
        SetProperty(step, "ExpiresAtMs", spec.ExpiresAtMs);
        return step;
    }

    internal Array BuildFirstSteps(IReadOnlyList<BlmFirstStepSpec> specs)
    {
        var array = Array.CreateInstance(_firstStepType, specs.Count);
        for (var i = 0; i < specs.Count; i++)
            array.SetValue(BuildFirstStep(specs[i]), i);
        return array;
    }

    internal object BuildStepResult(BlmStepInput input, BlmContinuationScript script)
    {
        var outcome = script.Step(input);
        var result = Activator.CreateInstance(_stepResultType)!;
        SetProperty(result, "Kind", Enum.ToObject(_stepKindType, (int)outcome.Kind));
        SetProperty(result, "ActionKey", outcome.ActionKey);
        SetProperty(result, "EffectTimeMs", outcome.EffectTimeMs ?? input.SlotStartMs + input.Scenario.ActionDelayMs);
        SetProperty(result, "Potency", outcome.Potency);
        SetProperty(result, "ReturnDelayMs", outcome.ReturnDelayMs);
        var next = outcome.NextState?.Invoke(input.State) ?? input.State;
        SetProperty(result, "NextState", BuildState(next));
        SetProperty(result, "Rejection", Enum.ToObject(_rejectionType, (int)outcome.Rejection));
        return result;
    }
}

internal sealed class BlmContinuationResultView
{
    private readonly object _raw;
    private readonly BlmContinuationHost _host;

    public BlmContinuationResultView(object raw, BlmContinuationHost host)
    {
        _raw = raw;
        _host = host;
    }

    public BlmDecision Decision => (BlmDecision)Convert.ToInt32(_host.GetProperty(_raw, "Decision"));
    public BlmReason Reason => (BlmReason)Convert.ToInt32(_host.GetProperty(_raw, "Reason"));
    public string SelectedActionKey => (string)_host.GetProperty(_raw, "SelectedActionKey")!;
    public int Seed => (int)_host.GetProperty(_raw, "Seed")!;
    public long StartMs => (long)_host.GetProperty(_raw, "StartMs")!;
    public long T => (long)_host.GetProperty(_raw, "T")!;
    public long T2 => (long)_host.GetProperty(_raw, "T2")!;
    public long EvaluationEndMs => (long)_host.GetProperty(_raw, "EvaluationEndMs")!;
    public bool StabilityChecked => (bool)_host.GetProperty(_raw, "StabilityChecked")!;
    public int ExpandedNodes => (int)_host.GetProperty(_raw, "ExpandedNodes")!;
    public int NodeBudget => (int)_host.GetProperty(_raw, "NodeBudget")!;
    public bool SelectedAlternative => Decision == BlmDecision.SelectAlternative;

    public BlmPathView[] Paths
    {
        get
        {
            var raw = (Array)_host.GetProperty(_raw, "Paths")!;
            var result = new BlmPathView[raw.Length];
            for (var i = 0; i < raw.Length; i++)
                result[i] = new BlmPathView(raw.GetValue(i)!, _host);
            return result;
        }
    }

    public BlmRejectionView[] Rejections
    {
        get
        {
            var raw = (Array)_host.GetProperty(_raw, "Rejections")!;
            var result = new BlmRejectionView[raw.Length];
            for (var i = 0; i < raw.Length; i++)
            {
                var item = raw.GetValue(i)!;
                result[i] = new BlmRejectionView(
                    (string)_host.GetProperty(item, "ActionKey")!,
                    (BlmRejectFlags)Convert.ToInt32(_host.GetProperty(item, "Rejection")),
                    (string)_host.GetProperty(item, "Stage")!);
            }

            return result;
        }
    }

    public BlmPathView? BaselinePath => Paths.FirstOrDefault(static p => p.IsBaseline);
    public BlmPathView? SelectedPath => Paths.FirstOrDefault(p => string.Equals(p.FirstActionKey, SelectedActionKey, StringComparison.Ordinal));
    public BlmPathView Path(string firstActionKey) => Paths.Single(p => string.Equals(p.FirstActionKey, firstActionKey, StringComparison.Ordinal));
}

internal sealed class BlmPathView
{
    private readonly object _raw;
    private readonly BlmContinuationHost _host;

    public BlmPathView(object raw, BlmContinuationHost host)
    {
        _raw = raw;
        _host = host;
    }

    public string FirstActionKey => (string)_host.GetProperty(_raw, "FirstActionKey")!;
    public bool IsBaseline => (bool)_host.GetProperty(_raw, "IsBaseline")!;
    public BlmRejectFlags Rejection => (BlmRejectFlags)Convert.ToInt32(_host.GetProperty(_raw, "Rejection"));
    public bool IsComplete => (bool)_host.GetProperty(_raw, "IsComplete")!;
    public int NodeCount => (int)_host.GetProperty(_raw, "NodeCount")!;
    public double FirstWindowPotency => (double)_host.GetProperty(_raw, "FirstWindowPotency")!;
    public double ContinuationPotency => (double)_host.GetProperty(_raw, "ContinuationPotency")!;
    public double ExtendedContinuationPotency => (double)_host.GetProperty(_raw, "ExtendedContinuationPotency")!;
    public double TotalAtT2 => (double)_host.GetProperty(_raw, "TotalAtT2")!;
    public double TotalAtExtendedEnd => (double)_host.GetProperty(_raw, "TotalAtExtendedEnd")!;
    public long ReturnDelayMs => (long)_host.GetProperty(_raw, "ReturnDelayMs")!;
    public BlmStateSpec WindowEndState => _host.ReadState(_host.GetProperty(_raw, "WindowEndState")!);
    public BlmStateSpec ContinuationEndState => _host.ReadState(_host.GetProperty(_raw, "ContinuationEndState")!);

    public BlmStepView[] Steps
    {
        get
        {
            var raw = (Array)_host.GetProperty(_raw, "Steps")!;
            var result = new BlmStepView[raw.Length];
            for (var i = 0; i < raw.Length; i++)
                result[i] = new BlmStepView(raw.GetValue(i)!, _host);
            return result;
        }
    }
}

internal sealed class BlmStepView
{
    private readonly object _raw;
    private readonly BlmContinuationHost _host;

    public BlmStepView(object raw, BlmContinuationHost host)
    {
        _raw = raw;
        _host = host;
    }

    public int Depth => (int)_host.GetProperty(_raw, "Depth")!;
    public long SlotStartMs => (long)_host.GetProperty(_raw, "SlotStartMs")!;
    public BlmStepKind Kind => (BlmStepKind)Convert.ToInt32(_host.GetProperty(_raw, "Kind"));
    public string ActionKey => (string)_host.GetProperty(_raw, "ActionKey")!;
    public long EffectTimeMs => (long)_host.GetProperty(_raw, "EffectTimeMs")!;
    public double Potency => (double)_host.GetProperty(_raw, "Potency")!;
    public long ReturnDelayMs => (long)_host.GetProperty(_raw, "ReturnDelayMs")!;
    public BlmRejectFlags Rejection => (BlmRejectFlags)Convert.ToInt32(_host.GetProperty(_raw, "Rejection"));
    public BlmStateSpec StateAfter => _host.ReadState(_host.GetProperty(_raw, "StateAfter")!);
}

internal sealed record BlmRejectionView(string ActionKey, BlmRejectFlags Rejection, string Stage);
