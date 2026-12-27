namespace AEAssist.ACR.BlackMageAI;

/// <summary>离线续演路径在首步或任一步被否决的原因（按位组合）；先否决这些路径，再比较输出与回场延误。</summary>
[Flags]
public enum BlackMageContinuationRejection
{
    None = 0,
    TakesHit = 1 << 0,
    ViolatesConstraint = 1 << 1,
    Expired = 1 << 2,
    ResourceFloorUnmet = 1 << 3,
    InsufficientResource = 1 << 4,
}

/// <summary>离线首步比较的最终裁决：选替代首步、保留基准首步，或对照未验证（同样保留基准）。</summary>
public enum BlackMageContinuationDecision
{
    KeepBaseline = 0,
    SelectAlternative = 1,
    Unverified = 2,
}

/// <summary>离线首步比较的详细原因，供测试与离线报告区分平局、拒绝、越界与预算耗尽。</summary>
public enum BlackMageContinuationReason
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

/// <summary>下一已知机制关心的窗口末资源维度（按位组合），用于“资源差异影响机制但缺后续样本”判定。</summary>
[Flags]
public enum BlackMageContinuationResource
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

/// <summary>完整旧轴事件带的事件类型：强制移动、停手（不可选中）与团辅窗。</summary>
public enum BlackMageContinuationAxisEventKind
{
    ForcedMovement = 0,
    Downtime = 1,
    BuffWindow = 2,
}

/// <summary>离线续演单步结果类型：执行动作、合法空过（停手/移动损失）、缺少后续对照。</summary>
public enum BlackMageContinuationStepKind
{
    Action = 0,
    Skip = 1,
    Missing = 2,
}

/// <summary>离线续演固定的真实初始状态（MP/相位/灵极心/星极魂/通晓/三连/瞬发/DoT 与溢出计数）。</summary>
public sealed class BlackMageContinuationState
{
    public uint Mp { get; set; }
    public byte AstralFireStacks { get; set; }
    public byte UmbralIceStacks { get; set; }
    public byte UmbralHearts { get; set; }
    public byte AstralSoulStacks { get; set; }
    public byte PolyglotStacks { get; set; }
    public byte TriplecastCharges { get; set; }
    public byte ActiveInstantStacks { get; set; }
    public bool SwiftcastReady { get; set; }
    public bool Firestarter { get; set; }
    public bool Thunderhead { get; set; }
    public long EnochianRemainingMs { get; set; }
    public long DotRemainingMs { get; set; }
    public int PolyglotOverflowCount { get; set; }
    public int TriplecastOverflowCount { get; set; }
    public int MpOverflowCount { get; set; }

    /// <summary>是否存在任何可用于瞬发 GCD 的资源（三连/即刻/生效中的瞬发层）；仅用于首步资源可行性检查。</summary>
    public bool HasInstantResource => ActiveInstantStacks > 0 || SwiftcastReady || TriplecastCharges > 0;

    /// <summary>独立复制一份状态，保证各候选路径从同一初始状态出发、互不共享可变引用。</summary>
    public BlackMageContinuationState Clone() => (BlackMageContinuationState)MemberwiseClone();

    /// <summary>按需比较两个状态的资源维度；任一被要求维度不同即返回 true。</summary>
    public bool DiffersFrom(BlackMageContinuationState other, BlackMageContinuationResource resources)
    {
        ArgumentNullException.ThrowIfNull(other);
        if ((resources & BlackMageContinuationResource.Mp) != 0 && Mp != other.Mp)
            return true;
        if ((resources & BlackMageContinuationResource.Phase) != 0
            && (AstralFireStacks != other.AstralFireStacks || UmbralIceStacks != other.UmbralIceStacks))
            return true;
        if ((resources & BlackMageContinuationResource.Polyglot) != 0 && PolyglotStacks != other.PolyglotStacks)
            return true;
        if ((resources & BlackMageContinuationResource.TriplecastCharges) != 0 && TriplecastCharges != other.TriplecastCharges)
            return true;
        if ((resources & BlackMageContinuationResource.ActiveInstant) != 0 && ActiveInstantStacks != other.ActiveInstantStacks)
            return true;
        if ((resources & BlackMageContinuationResource.Swiftcast) != 0 && SwiftcastReady != other.SwiftcastReady)
            return true;
        if ((resources & BlackMageContinuationResource.Firestarter) != 0 && Firestarter != other.Firestarter)
            return true;
        if ((resources & BlackMageContinuationResource.Thunderhead) != 0 && Thunderhead != other.Thunderhead)
            return true;
        if ((resources & BlackMageContinuationResource.UmbralHearts) != 0 && UmbralHearts != other.UmbralHearts)
            return true;
        if ((resources & BlackMageContinuationResource.AstralSoul) != 0 && AstralSoulStacks != other.AstralSoulStacks)
            return true;
        if ((resources & BlackMageContinuationResource.Enochian) != 0 && EnochianRemainingMs != other.EnochianRemainingMs)
            return true;
        if ((resources & BlackMageContinuationResource.Dot) != 0 && DotRemainingMs != other.DotRemainingMs)
            return true;
        if ((resources & BlackMageContinuationResource.Overflow) != 0
            && (PolyglotOverflowCount != other.PolyglotOverflowCount
                || TriplecastOverflowCount != other.TriplecastOverflowCount
                || MpOverflowCount != other.MpOverflowCount))
            return true;
        return false;
    }
}

/// <summary>完整旧轴事件带中的一个区间事件；时间均为绝对毫秒，区间为左闭右开。</summary>
public sealed class BlackMageContinuationAxisEvent
{
    public BlackMageContinuationAxisEventKind Kind { get; set; }
    public long StartMs { get; set; }
    public long EndMs { get; set; }
}

/// <summary>下一已知机制：发生时刻、可观察结果的最早采样时刻与它关心的窗口末资源。</summary>
public sealed class BlackMageContinuationMechanic
{
    public long AtMs { get; set; }
    public long SampleAtMs { get; set; }
    public BlackMageContinuationResource RequiredResources { get; set; }
}

/// <summary>离线续演实验的固定输入：初始状态、事件带、动作延迟、种子、完整旧轴、真终战终点与可信范围。</summary>
public sealed class BlackMageContinuationScenario
{
    /// <summary>离线首步短推演的总展开节点硬上限（基准与全部候选共享）。</summary>
    public const int MaxNodeBudget = 128;

    /// <summary>除基准首步外最多再评估的可行首步数（总路径 ≤ 3）。</summary>
    public const int MaxAlternativeFirstSteps = 2;

    /// <summary>结算窗口 T 的默认基准 GCD 数（起点后固定六个基准 GCD）；T2 也至少再覆盖六个。</summary>
    public const int DefaultFirstWindowGcds = 6;

    /// <summary>续演窗口至少覆盖的基准 GCD 数。</summary>
    public const int MinimumContinuationGcds = 6;

    public BlackMageContinuationState InitialState { get; set; } = new();

    /// <summary>基准 GCD 时长（毫秒）；T、T2 与全部展开槽位均以它对齐。</summary>
    public int BaseGcdMs { get; set; } = 2_400;

    /// <summary>结算时刻 T = StartMs + FirstWindowGcds * BaseGcdMs（默认六个基准 GCD）。</summary>
    public int FirstWindowGcds { get; set; } = DefaultFirstWindowGcds;

    public long StartMs { get; set; }

    /// <summary>固定动作延迟（毫秒），供续演策略换算动作生效时刻；首步或读条可另给绝对生效时刻。</summary>
    public long ActionDelayMs { get; set; } = 500;

    /// <summary>固定随机种子：仅在候选首步池超过两个时决定保留哪两个（先规范排序再确定性洗牌），不参与平局裁决。</summary>
    public int Seed { get; set; }

    /// <summary>真终战实际终点；long.MaxValue 表示尚未到达真终战。</summary>
    public long FightEndMs { get; set; } = long.MaxValue;

    /// <summary>可信输入范围的绝对终点；T2（及稳定性延长终点）必须被覆盖，否则比较未验证。</summary>
    public long TrustedUntilMs { get; set; } = long.MaxValue;

    /// <summary>完整旧轴的覆盖终点；缺后半段（小于所需终点）时比较未验证。</summary>
    public long AxisCoverageEndMs { get; set; } = long.MaxValue;

    public BlackMageContinuationAxisEvent[] OldAxis { get; set; } = [];

    public BlackMageContinuationMechanic[] KnownMechanics { get; set; } = [];

    /// <summary>本次短推演总展开节点上限，不得超过 <see cref="MaxNodeBudget"/>；默认 128。</summary>
    public int NodeBudget { get; set; } = MaxNodeBudget;
}

/// <summary>候选首步及其资源可行性元数据；基准首步同样经此校验。</summary>
public sealed class BlackMageContinuationFirstStep
{
    public string ActionKey { get; set; } = string.Empty;

    /// <summary>策略在枚举时已给出的否决原因（受击/违约/过期等），与引擎按资源计算的否决按位合并。</summary>
    public BlackMageContinuationRejection Rejection { get; set; }

    public uint MpCost { get; set; }

    /// <summary>执行首步后必须保留的最低 MP（资源下限）；不足即否决。</summary>
    public uint MinimumMpAfter { get; set; }

    public byte PolyglotCost { get; set; }
    public byte TriplecastCost { get; set; }
    public byte ActiveInstantCost { get; set; }
    public bool RequiresInstant { get; set; }

    /// <summary>首步依赖的增益/窗口绝对到期时刻；早于起点或早于首步生效时刻即否决。</summary>
    public long ExpiresAtMs { get; set; } = long.MaxValue;
}

/// <summary>续演策略的只读规划上下文：固定场景、初始状态与（枚举候选时可见的）基准首步。</summary>
public sealed class BlackMageContinuationPlanContext
{
    public BlackMageContinuationScenario Scenario { get; set; } = new();
    public BlackMageContinuationState InitialState { get; set; } = new();
    public BlackMageContinuationFirstStep? BaselineFirstStep { get; set; }
}

/// <summary>续演单步上下文：深度（槽位序号，0 为强制首步）、槽位起点、当前状态与首步来源。</summary>
public sealed class BlackMageContinuationStepContext
{
    public BlackMageContinuationScenario Scenario { get; set; } = new();

    /// <summary>槽位序号；0 表示强制首步，其余深度只按相同旧优先级推进。</summary>
    public int Depth { get; set; }

    public long SlotStartMs { get; set; }
    public BlackMageContinuationState State { get; set; } = new();

    /// <summary>仅深度 0 非空；其余深度必须为空，保证所有路径从第二步起走同一旧优先级续演。</summary>
    public BlackMageContinuationFirstStep? ForcedFirstStep { get; set; }
}

/// <summary>离线续演单步输出：动作/空过/缺失、按生效时间计分的威力、下一状态、回场延误与否决原因。</summary>
public sealed class BlackMageContinuationStepResult
{
    public BlackMageContinuationStepKind Kind { get; set; } = BlackMageContinuationStepKind.Action;
    public string ActionKey { get; set; } = string.Empty;

    /// <summary>动作生效的绝对时刻；只有生效时刻落在 [StartMs,T) 或 [T,T2) 的威力才计入对应窗口，且只计一次。</summary>
    public long EffectTimeMs { get; set; }

    public double Potency { get; set; }

    /// <summary>该步造成的回场延误（毫秒）；路径取所有步的最大值，仅在输出相同时作为次级比较。</summary>
    public long ReturnDelayMs { get; set; }

    public BlackMageContinuationState NextState { get; set; } = new();

    /// <summary>续演策略发现的否决原因（受击/违约/过期/资源下限不满足等）。</summary>
    public BlackMageContinuationRejection Rejection { get; set; }
}

/// <summary>单步轨迹记录，供离线报告与测试核对生效时刻、跨界与空过。</summary>
public sealed class BlackMageContinuationStepRecord
{
    public int Depth { get; set; }
    public long SlotStartMs { get; set; }
    public BlackMageContinuationStepKind Kind { get; set; }
    public string ActionKey { get; set; } = string.Empty;
    public long EffectTimeMs { get; set; }
    public double Potency { get; set; }
    public long ReturnDelayMs { get; set; }
    public BlackMageContinuationRejection Rejection { get; set; }
    public BlackMageContinuationState StateAfter { get; set; } = new();
}

/// <summary>单条首步路径的完整对照：T/T2 分段收益、窗口末状态、回场延误、轨迹与完整性。</summary>
public sealed class BlackMageContinuationPath
{
    public string FirstActionKey { get; set; } = string.Empty;
    public bool IsBaseline { get; set; }
    public BlackMageContinuationRejection Rejection { get; set; }
    public bool IsComplete { get; set; }
    public int NodeCount { get; set; }

    /// <summary>[StartMs,T) 内已生效收益。</summary>
    public double FirstWindowPotency { get; set; }

    /// <summary>[T,T2) 内已生效续演净收益。</summary>
    public double ContinuationPotency { get; set; }

    /// <summary>[T,EvaluationEndMs) 内已生效续演收益（终点延长一个基准 GCD 的稳定性对照；真终战截断时等于 T2）。</summary>
    public double ExtendedContinuationPotency { get; set; }

    public long ReturnDelayMs { get; set; }

    /// <summary>窗口末（T 时刻）已生效状态：保留 MP/相位/通晓/三连充能/溢出等对照。</summary>
    public BlackMageContinuationState WindowEndState { get; set; } = new();

    /// <summary>续演终点（T2 时刻）已生效状态。</summary>
    public BlackMageContinuationState ContinuationEndState { get; set; } = new();

    public BlackMageContinuationStepRecord[] Steps { get; set; } = [];

    /// <summary>T2 结算总分 = 首窗收益 + [T,T2) 续演收益。</summary>
    public double TotalAtT2 => FirstWindowPotency + ContinuationPotency;

    /// <summary>延长一个基准 GCD 后的总分 = 首窗收益 + [T,EvaluationEndMs) 续演收益。</summary>
    public double TotalAtExtendedEnd => FirstWindowPotency + ExtendedContinuationPotency;
}

/// <summary>被否决候选的记录：动作键、合并后的否决原因与发生阶段。</summary>
public sealed class BlackMageContinuationRejectionRecord
{
    public string ActionKey { get; set; } = string.Empty;
    public BlackMageContinuationRejection Rejection { get; set; }
    public string Stage { get; set; } = string.Empty;
}

/// <summary>离线首步与后续价值实验的完整结果：裁决、基准/替代路径、T/T2 边界、节点数与未验证原因。</summary>
public sealed class BlackMageContinuationResult
{
    public BlackMageContinuationDecision Decision { get; set; }
    public BlackMageContinuationReason Reason { get; set; }
    public BlackMageContinuationFirstStep SelectedFirstStep { get; set; } = new();
    public string SelectedActionKey => SelectedFirstStep.ActionKey;
    public int Seed { get; set; }
    public long StartMs { get; set; }
    public long T { get; set; }
    public long T2 { get; set; }
    public long EvaluationEndMs { get; set; }
    public bool StabilityChecked { get; set; }
    public int ExpandedNodes { get; set; }
    public int NodeBudget { get; set; }
    public BlackMageContinuationPath[] Paths { get; set; } = [];
    public BlackMageContinuationRejectionRecord[] Rejections { get; set; } = [];

    /// <summary>基准首步路径（总是存在，除非场景无效到无法选择基准）。</summary>
    public BlackMageContinuationPath? BaselinePath => Array.Find(Paths, static p => p.IsBaseline);

    /// <summary>最终选中的首步路径；未验证/保留基准时指向基准路径。</summary>
    public BlackMageContinuationPath? SelectedPath => Array.Find(Paths, p => string.Equals(p.FirstActionKey, SelectedActionKey, StringComparison.Ordinal));
}
