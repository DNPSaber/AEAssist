using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>逐事件对齐键：run + phaseVisit + eventId + occurrence + actor（主设计 §8 口径）。</summary>
public readonly record struct CollaborationEventKey(
    string Run,
    string PhaseVisit,
    string EventId,
    int Occurrence,
    string Actor) : IComparable<CollaborationEventKey>
{
    public int CompareTo(CollaborationEventKey other)
    {
        var cmp = string.CompareOrdinal(Run, other.Run);
        if (cmp != 0)
            return cmp;
        cmp = string.CompareOrdinal(PhaseVisit, other.PhaseVisit);
        if (cmp != 0)
            return cmp;
        cmp = string.CompareOrdinal(EventId, other.EventId);
        if (cmp != 0)
            return cmp;
        cmp = Occurrence.CompareTo(other.Occurrence);
        return cmp != 0 ? cmp : string.CompareOrdinal(Actor, other.Actor);
    }

    public override string ToString() => $"{Run}/{PhaseVisit}/{EventId}#{Occurrence}@{Actor}";
}

/// <summary>公开可观察事件类别：回放输入、动作请求、玩家动作效果与对本地玩家的可避免受击。</summary>
public enum CollaborationEventKind : byte
{
    Input = 0,
    Request = 1,
    ActionEffect = 2,
    AvoidableHit = 3
}

/// <summary>单条可观察事件；比较器按 <see cref="Key"/> 对齐基线与候选（不从总伤害反推单次正确性）。</summary>
public sealed record CollaborationEvent(
    CollaborationEventKey Key,
    long AtMs,
    CollaborationEventKind Kind,
    uint ActionId = 0,
    ulong? TargetObjectId = null,
    bool Accepted = true,
    double? Amount = null,
    string? Label = null);

/// <summary>实际覆盖分类：输入未供给、条件不成立、已触发、结果匹配、结果不符（主设计 §8.1）。</summary>
public enum CollaborationCoverageState : byte
{
    NotProvided = 0,
    ConditionNotMet = 1,
    Triggered = 2,
    ResultMatched = 3,
    ResultMismatched = 4
}

/// <summary>预先声明的机会类型：窗口内应有 GCD 动作效果，或窗口内不得有可避免受击落地。</summary>
public enum CollaborationOpportunityKind : byte
{
    GcdActionWindow = 0,
    AvoidableHitWindow = 1
}

/// <summary>预先声明的唯一机会：窗口、预期结果、禁止结果与最少匹配次数。</summary>
public sealed record CollaborationOpportunity(
    string OpportunityId,
    CollaborationOpportunityKind Kind,
    long WindowStartMs,
    long WindowEndMs,
    string ExpectedOutcome,
    string ForbiddenOutcome,
    int MinCount = 1);

/// <summary>某个声明机会的观察结论；缺少对应结论按未供给处理。</summary>
public sealed record CollaborationOpportunityResult(
    string OpportunityId,
    CollaborationCoverageState State,
    string? Detail = null);

/// <summary>误停排除原因：手操、动画锁、强制空转或无合法目标/动作均不计误停（主设计 §8.2）。</summary>
public enum CollaborationBlocker : byte
{
    None = 0,
    Manual = 1,
    AnimationLock = 2,
    ForcedIdle = 3,
    NoLegalTarget = 4
}

/// <summary>单帧可观察采样：位置、可行动性、GCD 活跃、误停判定与排除原因。</summary>
public readonly record struct CollaborationFrameSample(
    long AtMs,
    float PlayerX,
    float PlayerZ,
    bool GcdActive,
    bool Actionable,
    bool FalseStop,
    CollaborationBlocker Blocker = CollaborationBlocker.None,
    bool RequestIssued = false,
    bool LegalTarget = false,
    bool Casting = false);

/// <summary>每次实验固定的身份：宿主/ACR/内容版本、职业与等级、装备技能速度、种子、帧节奏与 A/B 变体。</summary>
public sealed record CollaborationRunIdentity(
    string Run,
    string Variant,
    string CaseId,
    string FightKey,
    string FrameCadence,
    JobId Job,
    string JobVersion,
    string HostVersion,
    string ContentVersion,
    byte Level,
    uint GearSkillSpeed,
    int Seed);

/// <summary>一次回放运行的完整公开观察：事件流、帧采样、声明机会结论、输入键、延迟样本与输出。</summary>
public sealed record CollaborationRunObservation(
    CollaborationRunIdentity Identity,
    IReadOnlyList<CollaborationEvent> Events,
    IReadOnlyList<CollaborationFrameSample> Frames,
    IReadOnlyList<CollaborationOpportunity> DeclaredOpportunities,
    IReadOnlyList<CollaborationOpportunityResult> OpportunityResults,
    IReadOnlyList<string> Inputs,
    IReadOnlyList<string> RequiredInputs,
    IReadOnlyList<long> LatencySamplesMs,
    double Rpps,
    double TotalDamage,
    long DurationMs);

/// <summary>分场比较的失败码；任一场景出现即整场比较失败，场景收益不得抵消。</summary>
public enum CollaborationFailureCode : byte
{
    IdentityMismatch = 0,
    JobVersionMismatch = 1,
    MissingInputs = 2,
    ExtraInputs = 3,
    AddedAvoidableHits = 4,
    AddedDuplicateRequests = 5,
    FalseStopRegression = 6,
    CoverageNotMet = 7,
    CoverageMismatch = 8,
    BaselineUnverified = 9,
    NoDeclaredOpportunities = 10
}

/// <summary>带场景键的失败记录，便于逐场归因与“不得由其他场景收益抵消”。</summary>
public sealed record CollaborationFailure(string ScenarioKey, CollaborationFailureCode Code, string Detail);

/// <summary>事件差异类别：候选新增、候选缺失或同键字段变化。</summary>
public enum CollaborationEventDifferenceKind : byte
{
    Added = 0,
    Removed = 1,
    Changed = 2
}

/// <summary>逐事件差异；对齐键含 run + phaseVisit + eventId + occurrence + actor。</summary>
public sealed record CollaborationEventDifference(
    CollaborationEventDifferenceKind Kind,
    CollaborationEventKey Key,
    CollaborationEvent? Baseline,
    CollaborationEvent? Candidate,
    string Detail);

/// <summary>最近秩分位数：最小、P50、P95、P99、最大值（毫秒）。</summary>
public sealed record CollaborationQuantiles(
    int Count,
    double MinMs,
    double P50Ms,
    double P95Ms,
    double P99Ms,
    double MaxMs);

/// <summary>单场可比较指标：实际覆盖、误停、位置折线、输出、输入与延迟/帧间隔分位数。</summary>
public sealed record CollaborationFightMetrics(
    double CoverageRate,
    int OpportunitiesDeclared,
    int OpportunitiesMatched,
    int AvoidableHits,
    int Requests,
    int AcceptedRequests,
    int DuplicateRequests,
    int FalseStopFrames,
    double FalseStopMs,
    double Rpps,
    double TotalDamage,
    double DistanceWalkedYalms,
    CollaborationQuantiles LatencyMs,
    CollaborationQuantiles FrameGapMs,
    int InputsObserved,
    int InputsRequired,
    int LatencySamples);

/// <summary>逐场差异：候选减基线；位置偏差为同时间戳帧的二维欧氏距离最大值（yalms）。</summary>
public sealed record CollaborationFightDelta(
    double CoverageRateDelta,
    int AvoidableHitsDelta,
    int AddedAvoidableHits,
    int DuplicateRequestsDelta,
    int FalseStopFramesDelta,
    double FalseStopMsDelta,
    double RppsDelta,
    double DistanceWalkedDeltaYalms,
    double MaxPositionDeviationYalms,
    double LatencyP50DeltaMs,
    double LatencyP95DeltaMs,
    double LatencyP99DeltaMs,
    double FrameGapP50DeltaMs,
    double FrameGapP95DeltaMs,
    int MissingInputs,
    int ExtraInputs,
    int AddedEvents,
    int RemovedEvents,
    int ChangedEvents,
    bool JobVersionChanged);

/// <summary>单场 A/B 比较结论：通过与否、失败明细、双方指标、逐场差异与逐事件差异。</summary>
public sealed record CollaborationScenarioComparison(
    string ScenarioKey,
    CollaborationRunIdentity Baseline,
    CollaborationRunIdentity Candidate,
    bool Passed,
    IReadOnlyList<CollaborationFailure> Failures,
    CollaborationFightMetrics BaselineMetrics,
    CollaborationFightMetrics CandidateMetrics,
    CollaborationFightDelta Delta,
    IReadOnlyList<CollaborationEventDifference> EventDifferences);

/// <summary>整份比较报告：逐场结论 + 全局失败表；任一场景失败则整份失败，总收益只作展示不参与放行。</summary>
public sealed record CollaborationComparisonReport(
    IReadOnlyList<CollaborationScenarioComparison> Scenarios,
    IReadOnlyList<CollaborationFailure> Failures)
{
    public bool Passed => Scenarios.Count > 0 && Failures.Count == 0 && Scenarios.All(static scenario => scenario.Passed);

    public int FailedScenarioCount => Scenarios.Count(static scenario => !scenario.Passed);

    public double TotalRppsDelta => Scenarios.Sum(static scenario => scenario.Delta.RppsDelta);

    public double TotalCoverageRateDelta => Scenarios.Sum(static scenario => scenario.Delta.CoverageRateDelta);

    public double TotalFalseStopDeltaMs => Scenarios.Sum(static scenario => scenario.Delta.FalseStopMsDelta);

    public int TotalAddedAvoidableHits => Scenarios.Sum(static scenario => scenario.Delta.AddedAvoidableHits);

    public bool HasAggregateBenefit => TotalRppsDelta > 0 || TotalCoverageRateDelta > 0 || TotalFalseStopDeltaMs < 0;
}

/// <summary>比较阈值选项；重复请求判定窗口默认 250ms（同一动作在确认前再次请求）。</summary>
public sealed record CollaborationComparisonOptions
{
    public double DuplicateRequestWindowMs { get; init; } = 250;
}
