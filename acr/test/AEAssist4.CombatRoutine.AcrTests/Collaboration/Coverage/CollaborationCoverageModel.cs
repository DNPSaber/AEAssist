namespace AEAssist4.CombatRoutine.Tests.Collaboration.Coverage;

/// <summary>覆盖观察者身份：直接注入提示，或经生产求解/提示通道感知后由职业包消费。</summary>
public enum CoverageObserverKind
{
    /// <summary>测试直接构造 <c>WorldHints</c>/<c>CasterMobilityHints</c> 后喂给职业包，只证明职业侧消费。</summary>
    DirectHintInjection,

    /// <summary>生产求解器/提示通道/提供方产出提示后由职业包消费，才可作为端到端覆盖证据。</summary>
    ProductionSensedJobConsumption,
}

/// <summary>按窗口/动作机会去重后的覆盖状态：输入未供给 → 条件不成立 → 已触发 → 结果匹配。</summary>
public enum CoverageState
{
    InputNotSupplied,
    ConditionNotMet,
    /// <summary>输入已供给且条件成立，但应有分支没有被执行（按失败处理）。</summary>
    ConditionMetNotTriggered,
    Triggered,
    ResultMatched,
}

/// <summary>覆盖门禁结论；未验证与失败一样阻止放行。</summary>
public enum CoverageVerdict
{
    Passed,
    Failed,
    Unverified,
}

/// <summary>§8.1 报告键：caseId / variant / seed / opportunityId。</summary>
public readonly record struct CoverageKey(string CaseId, string Variant, int Seed, string OpportunityId)
{
    public override string ToString() => $"{CaseId}/{Variant}/seed={Seed}/{OpportunityId}";
}

/// <summary>事先声明的覆盖预期：应触发条件、唯一机会数、应观察结果、禁止结果与所需观察者。</summary>
public sealed record CoverageExpectation(
    string CaseId,
    string OpportunityId,
    CoverageObserverKind RequiredObserver,
    string Condition,
    string ExpectedResult,
    IReadOnlyList<string> ForbiddenResults)
{
    public string KeyText => $"{CaseId}/{OpportunityId}";
}

/// <summary>单帧观察：输入是否供给、条件是否成立、分支是否触发、结果是否匹配；<paramref name="OpportunityToken"/> 用于机会去重。</summary>
public sealed record CoverageObservation(
    string CaseId,
    string Variant,
    int Seed,
    CoverageObserverKind Observer,
    string OpportunityId,
    string OpportunityToken,
    int FrameIndex,
    bool InputSupplied,
    bool ConditionMet,
    bool Triggered,
    bool ResultMatched,
    string ObservedResult,
    string Detail);

/// <summary>按机会令牌去重后的覆盖记录（帧数只作分母）。</summary>
public sealed record CoverageRecord(
    CoverageKey Key,
    CoverageObserverKind Observer,
    CoverageState State,
    int OpportunityCount,
    int FrameCount,
    int SuppliedCount,
    int ConditionMetCount,
    int TriggeredCount,
    int MatchedCount,
    bool ForbiddenObserved,
    string ExpectedResult,
    IReadOnlyList<string> ObservedResults,
    string Detail);

/// <summary>单个键的门禁结论及原因。</summary>
public sealed record CoverageGateResult(
    CoverageKey Key,
    CoverageObserverKind RequiredObserver,
    CoverageVerdict Verdict,
    CoverageState State,
    string Reason,
    CoverageRecord? Record)
{
    public bool Passed => Verdict == CoverageVerdict.Passed;
}

/// <summary>覆盖门禁未通过（未验证或失败）时抛出；未通过永远不能按通过放行。</summary>
public sealed class CoverageGateException(CoverageGateResult result)
    : Exception($"{result.Key}: {result.Verdict} ({result.State}) - {result.Reason}")
{
    public CoverageGateResult Result { get; } = result;
}
