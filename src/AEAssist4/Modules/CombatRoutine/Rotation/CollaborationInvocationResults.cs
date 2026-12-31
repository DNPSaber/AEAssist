using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>v3 候选构建会话代理的调用结果类别。</summary>
public enum CandidateBuildOutcome : byte
{
    /// <summary>该键未注册候选、声明版本低于 v3 或能力未启用。</summary>
    Unsupported = 0,
    /// <summary>回调成功且未写入候选；按 <see cref="ResolverOutcome.NoDecision"/> 处理，不再调用该键旧 handler。</summary>
    NoCandidates = 1,
    /// <summary>回调写入 1..3 项合法候选；顺序即偏好。</summary>
    Candidates = 2,
    /// <summary>内容非法（超容量、重复 ID、跨 lane、目录键无效或计划步数非法），整批拒绝并记录。</summary>
    Invalid = 3,
    /// <summary>回调未执行（会话关闭中、rotation 已故障或职业不匹配）。</summary>
    Rejected = 4,
    /// <summary>回调抛异常；已在注册表边界隔离并丢弃已写部分（SettingFault 仍会停用 rotation）。</summary>
    Faulted = 5
}

/// <summary>v3 候选构建结果；批次内候选为按值拷贝，仅在当前决策内有效。</summary>
public readonly record struct CandidateBuildResult(
    // 结果类别。
    CandidateBuildOutcome Outcome,
    // 合法候选批次；仅 Outcome 为 Candidates 时非空。
    CandidateBatch Batch)
{
    private readonly CandidateBatch _batch = Batch;

    public CandidateBatch Batch { get => _batch; init => _batch = value; }

    // Borrow the embedded batch for this decision only.
    internal static ref readonly CandidateBatch GetBatch(in CandidateBuildResult result) => ref result._batch;

    /// <summary>不支持/未注册候选。</summary>
    public static CandidateBuildResult Unsupported => new(CandidateBuildOutcome.Unsupported, default);

    /// <summary>是否得到可继续预检的非空候选。</summary>
    public bool HasCandidates => Outcome == CandidateBuildOutcome.Candidates && _batch.Count > 0;
}

/// <summary>v3 纯前瞻会话代理调用结果类别。</summary>
public enum OutlookInvocationOutcome : byte
{
    /// <summary>未声明 Outlook 或声明版本低于 v3。</summary>
    Unsupported = 0,
    /// <summary>回调返回空计划（默认值）。</summary>
    NoPlan = 1,
    /// <summary>回调返回有效计划（首版视界不超过 500ms）。</summary>
    Plan = 2,
    /// <summary>计划非法（视界越界或步骤超限），整份丢弃并记录。</summary>
    Invalid = 3,
    /// <summary>回调未执行（会话关闭中、rotation 已故障或职业不匹配）。</summary>
    Rejected = 4,
    /// <summary>回调抛异常；已在注册表边界隔离。</summary>
    Faulted = 5
}

/// <summary>v3 纯前瞻调用结果；计划为按值拷贝，仅当前决策内有效。</summary>
public readonly record struct OutlookInvocationResult(
    // 结果类别。
    OutlookInvocationOutcome Outcome,
    // 有效计划；仅 Outcome 为 Plan 时非空。
    OutlookPlan Plan)
{
    /// <summary>不支持/未声明 Outlook。</summary>
    public static OutlookInvocationResult Unsupported => new(OutlookInvocationOutcome.Unsupported, default);

    /// <summary>是否得到可用计划。</summary>
    public bool HasPlan => Outcome == OutlookInvocationOutcome.Plan;
}
