using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>预报投影的容量与视界上限（纯常量，供作者与宿主共用）。</summary>
public static class ForecastLimits
{
    /// <summary>每帧投影窗口容量上限；超出即标记受影响分区 <see cref="ForecastCoverage.Truncated"/>。</summary>
    public const int MaxWindows = 64;

    /// <summary>同一事件键分组内最多保留的现场分支数。</summary>
    public const int MaxSiteBranchesPerGroup = 8;

    /// <summary>短期几何（硬危险、可选中性、可读条判定）证据上限毫秒。</summary>
    public const int ShortHorizonMs = 6_000;

    /// <summary>计划（移动/驻留需求）证据上限毫秒。</summary>
    public const int PlanHorizonMs = 60_000;

    /// <summary>移动/驻留计划的默认前瞻预算毫秒（31 秒需求在 1 秒后进入该预算）。</summary>
    public const int MovementBudgetMs = 30_000;
}

/// <summary>预报证据来源；用于按来源查询与同事件键折叠时的优先级比较。</summary>
public enum ForecastSourceKind : byte
{
    /// <summary>未指定/任意来源。</summary>
    None = 0,
    /// <summary>可选 forecast v1 伴随注解。</summary>
    ForecastAnnotation = 1,
    /// <summary>v4 副本轴阶段/事件投影。</summary>
    Timeline = 2,
    /// <summary>分段停手（阶段窗或 WorldHints 停手提示）。</summary>
    Downtime = 3,
    /// <summary>HP 退场边短期外推。</summary>
    HpExit = 4,
    /// <summary>外部世界提示（WorldHints）。</summary>
    WorldHints = 5,
    /// <summary>读条职业机动/驻留提示（CasterMobilityHints）。</summary>
    CasterMobility = 6,
    /// <summary>机制/避险现场求解结果。</summary>
    Mechanics = 7,
    /// <summary>现场读条（敌人当前施法）。</summary>
    LiveCast = 8,
    /// <summary>现场分支集合（未确认的互斥落点）。</summary>
    SiteBranch = 9,
    /// <summary>目标可选中性现场读数（当前目标不可选中/无敌）。</summary>
    Target = 10
}

/// <summary>预报窗口语义种类；保持停手、目标无敌、行动锁与普通危险彼此可区分。</summary>
public enum ForecastWindowKind : byte
{
    /// <summary>未来强制移动需求（最晚起步、距离、是否连续）。</summary>
    Move = 0,
    /// <summary>需要离开目标碰撞圈的范围窗口。</summary>
    Disengage = 1,
    /// <summary>可停留的软驻留区间。</summary>
    Station = 2,
    /// <summary>硬危险（必须离开/不可停留）。</summary>
    Hazard = 3,
    /// <summary>全局行动锁。</summary>
    ActionLock = 4,
    /// <summary>目标不可选中窗口。</summary>
    TargetUntargetable = 5,
    /// <summary>禁止发起新读条（与物理移动解耦）。</summary>
    CastHold = 6,
    /// <summary>停手/上天窗口（含 HP 退场预测与分段停手）。</summary>
    Downtime = 7,
    /// <summary>HP 阈值退场边短期外推，持续时间未知时不得假设延续。</summary>
    HpExit = 8,
    /// <summary>伤害/减伤归属等只读信息事件（不阻止读条，也不产生减伤请求）。</summary>
    Damage = 9,
    /// <summary>Observed hostile cast with no inferred damage or forced movement.</summary>
    ObservedCast = 10
}

/// <summary>事件键（dutyKey, run, phaseVisit, eventId, occurrence, kind, affectedSubject）；用于同事件跨源去重与多段区分。</summary>
public readonly record struct ForecastEventKey
{
    /// <summary>当前所选副本轴的稳定 dutyKey（旧目录回退为 encounterId）。</summary>
    public string? DutyKey { get; init; }

    /// <summary>run 代次。</summary>
    public long Run { get; init; }

    /// <summary>阶段访问代次（同名阶段重入换代）。</summary>
    public long PhaseVisit { get; init; }

    /// <summary>轴事件 ID；0 表示非事件来源（现场提示/注解窗口使用稳定散列 ID）。</summary>
    public int EventId { get; init; }

    /// <summary>同事件内的独立 occurrence 或 hit 序号（多段保留，不以 ActionId 去重）。</summary>
    public int Occurrence { get; init; }

    /// <summary>窗口种类。</summary>
    public ForecastWindowKind Kind { get; init; }

    /// <summary>受影响对象稳定标识；0 表示对当前玩家/任意对象生效。</summary>
    public ulong AffectedSubject { get; init; }
}

/// <summary>投影后的只读预报窗口（纯值，相对当前采样时点的毫秒偏移，区间为左闭右开）。</summary>
public readonly record struct ForecastWindow
{
    /// <summary>窗口种类。</summary>
    public ForecastWindowKind Kind { get; init; }

    /// <summary>证据来源。</summary>
    public ForecastSourceKind Source { get; init; }

    /// <summary>同事件多段/多次 occurrence 的序号（0 起）。</summary>
    public int Occurrence { get; init; }

    /// <summary>轴事件 ID；非事件来源可为稳定散列 ID。</summary>
    public int EventId { get; init; }

    /// <summary>受影响对象稳定标识；0 表示全员/当前玩家。</summary>
    public ulong AffectedSubject { get; init; }

    /// <summary>窗口起点相对采样时点的毫秒偏移。</summary>
    public long StartOffsetMs { get; init; }

    /// <summary>窗口终点相对采样时点的毫秒偏移（左闭右开）；终点未知时等于证据期限且置 <see cref="EndUnknown"/>。</summary>
    public long EndOffsetMs { get; init; }

    /// <summary>最晚起步/截止相对毫秒；无单独截止时等于起点。</summary>
    public long DeadlineOffsetMs { get; init; }

    /// <summary>预计移动距离（yalms）；0 表示无或未知。</summary>
    public float DistanceYalms { get; init; }

    /// <summary>该需求实际发生的概率（0..1）；确定需求为 1。</summary>
    public float Probability { get; init; }

    /// <summary>是否连续移动（期间不可停步）。</summary>
    public bool Continuous { get; init; }

    /// <summary>是否为硬禁止（优先于未知与许可；未知不放宽）。</summary>
    public bool IsHard { get; init; }

    /// <summary>窗口终点未知；只可确认起点至证据期限，禁止把未知持续时间外推为长期。</summary>
    public bool EndUnknown { get; init; }

    /// <summary>脱离目标所需最小距离（yalms）；仅 <see cref="ForecastWindowKind.Disengage"/> 使用。</summary>
    public float MinRangeYalms { get; init; }

    /// <summary>脱离目标所需最大距离（yalms）；仅 <see cref="ForecastWindowKind.Disengage"/> 使用。</summary>
    public float MaxRangeYalms { get; init; }

    /// <summary>现场分支分组；0 表示非分支。同组最多保留 <see cref="ForecastLimits.MaxSiteBranchesPerGroup"/> 个分支。</summary>
    public int BranchGroup { get; init; }

    /// <summary>映射到公开预报分区。</summary>
    public ForecastPartition Partition
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => Kind switch
        {
            ForecastWindowKind.Move or ForecastWindowKind.Disengage => ForecastPartition.Movement,
            ForecastWindowKind.Station => ForecastPartition.Station,
            ForecastWindowKind.TargetUntargetable => ForecastPartition.Targetable,
            _ => ForecastPartition.Hazard
        };
    }

    internal bool BlocksCast => Kind switch
    {
        ForecastWindowKind.Move or ForecastWindowKind.Disengage => true,
        ForecastWindowKind.Hazard or ForecastWindowKind.ActionLock or ForecastWindowKind.CastHold
            or ForecastWindowKind.Downtime or ForecastWindowKind.HpExit => IsHard,
        _ => false
    };
}

/// <summary>固定容量 64 的窗口内联数组缓冲区（纯值，零堆分配，不可跨回调保留）。</summary>
[InlineArray(ForecastLimits.MaxWindows)]
[StructLayout(LayoutKind.Sequential)]
public struct ForecastWindowBuffer64
{
    private ForecastWindow _element0;
}

/// <summary>投影窗口只读列表视图（内联容量 64，纯值；不持有宿主借用集合）。</summary>
public readonly struct ForecastWindowList
{
    private readonly ForecastWindowBuffer64 _windows;

    /// <summary>有效窗口数量（0..<see cref="ForecastLimits.MaxWindows"/>）。</summary>
    public byte Count { get; init; }

    /// <summary>构造只读列表视图（宿主用缓冲区与数量初始化）；超出容量时只读取前 64 项。</summary>
    public ForecastWindowList(in ForecastWindowBuffer64 windows, byte count)
    {
        _windows = windows;
        Count = count > ForecastLimits.MaxWindows ? (byte)ForecastLimits.MaxWindows : count;
    }

    internal static ReadOnlySpan<ForecastWindow> AsSpan(in ForecastWindowList list)
    {
        ReadOnlySpan<ForecastWindow> windows = list._windows;
        return windows[..Math.Min((int)list.Count, windows.Length)];
    }

    /// <summary>按索引读取窗口；越界或超出 Count 返回 false。</summary>
    public bool TryGetWindow(int index, out ForecastWindow window)
    {
        if ((uint)index < (uint)Count && index < ForecastLimits.MaxWindows)
        {
            window = _windows[index];
            return true;
        }

        window = default;
        return false;
    }

    /// <summary>按索引读取窗口；越界抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public ForecastWindow GetWindow(int index)
        => TryGetWindow(index, out var window) ? window : throw new ArgumentOutOfRangeException(nameof(index));
}

/// <summary>单次预报查询请求：按分区、对象、代次、来源与窗口种类过滤；时间与偏移均为宿主毫秒。</summary>
public readonly record struct ForecastQuery
{
    /// <summary>目标分区。</summary>
    public ForecastPartition Partition { get; init; }

    /// <summary>查询起点（绝对宿主毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>查询持续毫秒（如读条时长）；0 表示时间点查询。</summary>
    public long DurationMs { get; init; }

    /// <summary>前瞻预算毫秒；0 表示分区默认（移动/驻留 30s，其余 0），负数表示仅时间点。</summary>
    public long BudgetMs { get; init; }

    /// <summary>要求匹配的 run 代次；与 <see cref="PhaseVisit"/>/<see cref="PhaseId"/> 同为默认值时不做代次过滤。</summary>
    public long RunGeneration { get; init; }

    /// <summary>要求匹配的阶段访问代次。</summary>
    public long PhaseVisit { get; init; }

    /// <summary>要求匹配的阶段 ID；null 表示不做阶段过滤。</summary>
    public string? PhaseId { get; init; }

    /// <summary>查询对象稳定标识；0 表示当前玩家/任意对象（可选中查询必须带目标）。</summary>
    public ulong SubjectId { get; init; }

    /// <summary>来源过滤；<see cref="ForecastSourceKind.None"/> 表示任意来源。</summary>
    public ForecastSourceKind Source { get; init; }

    /// <summary>窗口种类过滤；null 表示该分区全部种类。</summary>
    public ForecastWindowKind? Kind { get; init; }
}

/// <summary>预报查询答复与证据期限；未知不得用于放宽安全条件，也不得单独导致普通循环停摆。</summary>
public readonly record struct ForecastEvidence
{
    /// <summary>答复：未知/允许/受限。</summary>
    public ForecastAnswer Answer { get; init; }

    /// <summary>查询分区的覆盖状态。</summary>
    public ForecastCoverage Coverage { get; init; }

    /// <summary>查询分区。</summary>
    public ForecastPartition Partition { get; init; }

    /// <summary>命中证据来源；允许答复时为 <see cref="ForecastSourceKind.None"/>。</summary>
    public ForecastSourceKind Source { get; init; }

    /// <summary>本答复证据有效期限（绝对宿主毫秒）；超过后同一查询返回未知。</summary>
    public long DeadlineMs { get; init; }

    /// <summary>采样时点（绝对宿主毫秒）。</summary>
    public long SampledAtMs { get; init; }

    /// <summary>预报内容修订号（内容变化时递增，与帧/代次无关）。</summary>
    public long ContentRevision { get; init; }

    /// <summary>视图 run 代次。</summary>
    public long RunGeneration { get; init; }

    /// <summary>视图阶段访问代次。</summary>
    public long PhaseVisit { get; init; }

    /// <summary>匹配的窗口数量。</summary>
    public int MatchedWindows { get; init; }

    /// <summary>下一处受限窗口的绝对起点；无则 0。</summary>
    public long NextBlockingAtMs { get; init; }

    /// <summary>查询指定代次/阶段与视图不一致（答复按未知处理）。</summary>
    public bool GenerationMismatch { get; init; }

    /// <summary>查询时间早于采样时点或已超过证据期限。</summary>
    public bool IsExpired { get; init; }
}

/// <summary>
/// v3 副本预报只读视图。默认值表示未启用/未知（B04 语义），B07 由宿主投影填充真实预测；
/// 内容修订仅表示预测内容变化，不是帧版本或跨回调访问凭据。支持按对象/代次/来源查询、证据期限、
/// 短期几何（≤6s）与计划（≤60s）视界。纯值内联窗口，不持有宿主集合/帧/委托；不得跨回调保留。
/// </summary>
public readonly record struct EncounterForecastView
{
    /// <summary>预报投影是否启用并已为本回调发布。</summary>
    public bool IsAvailable { get; init; }

    /// <summary>预报内容修订号；内容变化时递增。</summary>
    public long ContentRevision { get; init; }

    /// <summary>移动需求分区覆盖状态。</summary>
    public ForecastCoverage MovementCoverage { get; init; }

    /// <summary>驻留分区覆盖状态。</summary>
    public ForecastCoverage StationCoverage { get; init; }

    /// <summary>硬危险分区覆盖状态。</summary>
    public ForecastCoverage HazardCoverage { get; init; }

    /// <summary>目标可选中分区覆盖状态。</summary>
    public ForecastCoverage TargetableCoverage { get; init; }

    /// <summary>读取指定分区的覆盖状态；未启用的视图一律返回 <see cref="ForecastCoverage.Unknown"/>。</summary>
    public ForecastCoverage GetCoverage(ForecastPartition partition) => !IsAvailable
        ? ForecastCoverage.Unknown
        : partition switch
        {
            ForecastPartition.Movement => MovementCoverage,
            ForecastPartition.Station => StationCoverage,
            ForecastPartition.Hazard => HazardCoverage,
            ForecastPartition.Targetable => TargetableCoverage,
            _ => ForecastCoverage.Unknown
        };

    /// <summary>采样时点（绝对宿主毫秒）；视图内窗口偏移相对该时刻。</summary>
    public long SampledAtMs { get; init; }

    /// <summary>采样所属 run 代次。</summary>
    public long RunGeneration { get; init; }

    /// <summary>采样所属阶段访问代次（同名阶段重入递增）。</summary>
    public long PhaseVisit { get; init; }

    /// <summary>采样所属阶段 ID。</summary>
    public string? PhaseId { get; init; }

    /// <summary>当前所选副本轴的稳定 dutyKey。</summary>
    public string? DutyKey { get; init; }

    /// <summary>移动分区证据有效期截止（绝对宿主毫秒）；0 表示无证据。</summary>
    public long MovementEvidenceEndMs { get; init; }

    /// <summary>驻留分区证据有效期截止（绝对宿主毫秒）；0 表示无证据。</summary>
    public long StationEvidenceEndMs { get; init; }

    /// <summary>硬危险分区证据有效期截止（绝对宿主毫秒）；0 表示无证据。</summary>
    public long HazardEvidenceEndMs { get; init; }

    /// <summary>目标可选中分区证据有效期截止（绝对宿主毫秒）；0 表示无证据。</summary>
    public long TargetableEvidenceEndMs { get; init; }

    /// <summary>当前是否禁止发起新读条（未知不得放宽，也不得单独停摆普通循环）。</summary>
    public bool CastsHeld { get; init; }

    /// <summary>当前是否处于全局动作锁。</summary>
    public bool ActionLocked { get; init; }

    /// <summary>最早唤醒重算时刻（绝对宿主毫秒）；预算边界、窗口到期或证据失效时即使无事件也须重算。</summary>
    public long NextWakeAtMs { get; init; }

    private readonly ForecastWindowList _windows;

    /// <summary>投影窗口列表（至多 64 个，按硬限制、最近截止、稳定事件键排序）。</summary>
    public ForecastWindowList Windows
    {
        get => _windows;
        init => _windows = value;
    }

    /// <summary>投影窗口数量（0..<see cref="ForecastLimits.MaxWindows"/>）。</summary>
    public int WindowCount => ForecastWindowList.AsSpan(in _windows).Length;

    /// <summary>按索引读取投影窗口；越界或超出数量返回 false。</summary>
    public bool TryGetWindow(int index, out ForecastWindow window) => _windows.TryGetWindow(index, out window);

    /// <summary>按索引读取投影窗口；越界抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public ForecastWindow GetWindow(int index) => _windows.GetWindow(index);

    /// <summary>读取分区证据期限（绝对宿主毫秒）；未启用或无证据时返回 0。</summary>
    public long GetEvidenceDeadline(ForecastPartition partition) => !IsAvailable
        ? 0
        : partition switch
        {
            ForecastPartition.Movement => MovementEvidenceEndMs,
            ForecastPartition.Station => StationEvidenceEndMs,
            ForecastPartition.Hazard => HazardEvidenceEndMs,
            ForecastPartition.Targetable => TargetableEvidenceEndMs,
            _ => 0
        };

    /// <summary>完整事件键：把视图级 dutyKey/run/phaseVisit 与窗口局部键组合为七元组。</summary>
    public ForecastEventKey EventKeyOf(in ForecastWindow window) => new()
    {
        DutyKey = DutyKey,
        Run = RunGeneration,
        PhaseVisit = PhaseVisit,
        EventId = window.EventId,
        Occurrence = window.Occurrence,
        Kind = window.Kind,
        AffectedSubject = window.AffectedSubject
    };

    /// <summary>视图是否属于指定 run/阶段访问/阶段；用于拒绝套用失效代次的预测。</summary>
    public bool MatchesGeneration(long runGeneration, long phaseVisit, string? phaseId)
        => IsAvailable
            && RunGeneration == runGeneration
            && PhaseVisit == phaseVisit
            && string.Equals(PhaseId, phaseId, StringComparison.Ordinal);

    /// <summary>按对象/代次/来源查询并返回证据期限。</summary>
    public ForecastEvidence Query(in ForecastQuery request)
    {
        if (!IsAvailable)
            return UnknownEvidence(in request, default, generationMismatch: false);

        var partition = request.Partition;
        var coverage = GetCoverage(partition);
        var evidenceEnd = GetEvidenceDeadline(partition);
        var scanStart = request.AtMs;

        // 查询早于采样时点（时钟回退）或超出区间/证据期限：未知；仍有效的硬禁止在下面先判定。
        var hasGenerationFilter = request.RunGeneration != 0 || request.PhaseVisit != 0 || request.PhaseId is not null;
        if (hasGenerationFilter && !MatchesGeneration(request.RunGeneration, request.PhaseVisit, request.PhaseId))
            return UnknownEvidence(in request, coverage, generationMismatch: true);
        if (scanStart < SampledAtMs)
            return UnknownEvidence(in request, coverage, generationMismatch: false);

        var lookahead = ResolveLookahead(partition, request);
        var duration = request.DurationMs > 0 ? request.DurationMs : 0;
        var startOffset = scanStart - SampledAtMs;
        var scanEndOffset = startOffset + Math.Max(lookahead, duration);
        var wasExpired = evidenceEnd > 0 && scanStart >= evidenceEnd;

        var matched = 0;
        var blocked = false;
        var blocker = default(ForecastWindow);
        long nextBlockingAtMs = 0;
        foreach (ref readonly var window in ForecastWindowList.AsSpan(in _windows))
        {
            var windowPartition = window.Partition;
            if (partition == ForecastPartition.Station)
            {
                // 驻留可行性取可行区间交集：移动需求与任何硬限制都使驻留受限，不能被软驻留偏好放宽。
                if (windowPartition != ForecastPartition.Station
                    && windowPartition != ForecastPartition.Movement
                    && !window.IsHard)
                    continue;
            }
            else if (windowPartition != partition)
            {
                continue;
            }
            if (request.Kind is { } kindFilter && window.Kind != kindFilter)
                continue;
            if (request.Source != ForecastSourceKind.None && window.Source != request.Source)
                continue;
            if (!MatchesSubject(partition, in request, in window))
                continue;

            var activeOrAhead = Overlaps(in window, startOffset, scanEndOffset, lookahead, duration);
            if (!activeOrAhead)
                continue;
            matched++;
            if (!IsBlocking(partition, in window))
                continue;

            var startAbs = SampledAtMs + window.StartOffsetMs;
            if (nextBlockingAtMs == 0 || startAbs < nextBlockingAtMs)
                nextBlockingAtMs = startAbs;

            // 硬禁止优先于未知与许可；同一窗口内优先保留更早/更硬者作为证据来源。
            if (!blocked || PreferBlocker(in window, in blocker))
            {
                blocked = true;
                blocker = window;
            }
        }

        if (blocked)
        {
            var deadline = blocker.EndUnknown || blocker.EndOffsetMs <= blocker.StartOffsetMs
                ? evidenceEnd
                : SampledAtMs + blocker.EndOffsetMs;
            return new ForecastEvidence
            {
                Answer = ForecastAnswer.Blocked,
                Coverage = coverage,
                Partition = partition,
                Source = blocker.Source,
                DeadlineMs = deadline,
                SampledAtMs = SampledAtMs,
                ContentRevision = ContentRevision,
                RunGeneration = RunGeneration,
                PhaseVisit = PhaseVisit,
                MatchedWindows = matched,
                NextBlockingAtMs = nextBlockingAtMs,
                IsExpired = wasExpired
            };
        }

        // 无正面禁止证据时，必须完整 Known 覆盖到所问区间末尾才可肯定放行；Unknown/Truncated/过期一律未知。
        var requiredEndOffset = Math.Max(0, scanEndOffset);
        var covered = coverage == ForecastCoverage.Known
            && evidenceEnd > 0
            && scanStart < evidenceEnd
            && SampledAtMs + requiredEndOffset <= evidenceEnd;
        if (!covered)
        {
            return new ForecastEvidence
            {
                Answer = ForecastAnswer.Unknown,
                Coverage = coverage,
                Partition = partition,
                Source = ForecastSourceKind.None,
                DeadlineMs = evidenceEnd,
                SampledAtMs = SampledAtMs,
                ContentRevision = ContentRevision,
                RunGeneration = RunGeneration,
                PhaseVisit = PhaseVisit,
                MatchedWindows = matched,
                NextBlockingAtMs = nextBlockingAtMs,
                IsExpired = wasExpired
            };
        }

        return new ForecastEvidence
        {
            Answer = ForecastAnswer.Allowed,
            Coverage = coverage,
            Partition = partition,
            Source = ForecastSourceKind.None,
            DeadlineMs = evidenceEnd,
            SampledAtMs = SampledAtMs,
            ContentRevision = ContentRevision,
            RunGeneration = RunGeneration,
            PhaseVisit = PhaseVisit,
            MatchedWindows = matched,
            NextBlockingAtMs = nextBlockingAtMs
        };
    }

    /// <summary>按分区与时间点查询（移动/驻留默认 30s 前瞻预算）。</summary>
    public ForecastAnswer Query(ForecastPartition partition, long atMs)
        => Query(new ForecastQuery { Partition = partition, AtMs = atMs }).Answer;

    /// <summary>按分区/对象/来源/时间查询并返回证据期限。</summary>
    public ForecastAnswer Query(ForecastPartition partition, long atMs, ulong subjectId, ForecastSourceKind source, out ForecastEvidence evidence)
    {
        evidence = Query(new ForecastQuery
        {
            Partition = partition,
            AtMs = atMs,
            SubjectId = subjectId,
            Source = source
        });
        return evidence.Answer;
    }

    /// <summary>按来源查询指定分区并返回证据期限。</summary>
    public ForecastEvidence QuerySource(ForecastPartition partition, ForecastSourceKind source, long atMs)
        => Query(new ForecastQuery { Partition = partition, AtMs = atMs, Source = source });

    /// <summary>按 run/阶段访问/阶段查询指定分区（代次不符返回未知）。</summary>
    public ForecastEvidence QueryGeneration(ForecastPartition partition, long atMs, long runGeneration, long phaseVisit, string? phaseId)
        => Query(new ForecastQuery
        {
            Partition = partition,
            AtMs = atMs,
            RunGeneration = runGeneration,
            PhaseVisit = phaseVisit,
            PhaseId = phaseId
        });

    /// <summary>
    /// 在已知限制下，从 <paramref name="atMs"/> 起完成 <paramref name="castTimeMs"/> 静止读条是否可行；
    /// 仅表示限制判定，不替代提交许可，未知不得当作允许。
    /// </summary>
    public ForecastAnswer CanHardcastAt(long atMs, long castTimeMs)
        => CanHardcastAt(atMs, castTimeMs, out _);

    /// <summary>在已知限制下判定读条可行性并返回证据期限。</summary>
    public ForecastAnswer CanHardcastAt(long atMs, long castTimeMs, out ForecastEvidence evidence)
    {
        if (!IsAvailable || castTimeMs <= 0)
        {
            evidence = new ForecastEvidence
            {
                Answer = ForecastAnswer.Unknown,
                Coverage = IsAvailable ? HazardCoverage : ForecastCoverage.Unknown,
                Partition = ForecastPartition.Hazard,
                SampledAtMs = SampledAtMs,
                ContentRevision = ContentRevision,
                RunGeneration = RunGeneration,
                PhaseVisit = PhaseVisit,
                IsExpired = true
            };
            return ForecastAnswer.Unknown;
        }

        evidence = Query(new ForecastQuery
        {
            Partition = ForecastPartition.Hazard,
            AtMs = atMs,
            DurationMs = castTimeMs
        });
        if (evidence.Answer == ForecastAnswer.Blocked)
            return ForecastAnswer.Blocked;

        // 行动锁/停手/读条禁止与移动需求即使在硬危险分区外也阻止完成读条；逐类检查并保持硬禁止优先。
        var blocked = false;
        var blocker = default(ForecastWindow);
        var matched = 0;
        var castAtOffset = atMs - SampledAtMs;
        var hazardEnd = HazardEvidenceEndMs;
        var expired = atMs < SampledAtMs || (hazardEnd > 0 && atMs >= hazardEnd);
        foreach (ref readonly var window in ForecastWindowList.AsSpan(in _windows))
        {
            if (!window.BlocksCast)
                continue;
            if (!Overlaps(in window, castAtOffset, castAtOffset + castTimeMs, 0, castTimeMs))
                continue;
            matched++;
            if (!blocked || PreferBlocker(in window, in blocker))
            {
                blocked = true;
                blocker = window;
            }
        }

        if (blocked)
        {
            var deadline = blocker.EndUnknown || blocker.EndOffsetMs <= blocker.StartOffsetMs
                ? Math.Min(hazardEnd, SampledAtMs + ForecastLimits.ShortHorizonMs)
                : SampledAtMs + blocker.EndOffsetMs;
            evidence = new ForecastEvidence
            {
                Answer = ForecastAnswer.Blocked,
                Coverage = HazardCoverage,
                Partition = ForecastPartition.Hazard,
                Source = blocker.Source,
                DeadlineMs = deadline,
                SampledAtMs = SampledAtMs,
                ContentRevision = ContentRevision,
                RunGeneration = RunGeneration,
                PhaseVisit = PhaseVisit,
                MatchedWindows = matched,
                NextBlockingAtMs = SampledAtMs + blocker.StartOffsetMs,
                IsExpired = expired
            };
            return ForecastAnswer.Blocked;
        }

        // 读条可行性依赖短期几何证据：硬危险分区必须完整 Known 覆盖到读条结束，且不超过 6s 短期视界。
        var requiredEnd = atMs + castTimeMs;
        var covered = HazardCoverage == ForecastCoverage.Known
            && hazardEnd > 0
            && atMs >= SampledAtMs
            && atMs < hazardEnd
            && requiredEnd <= hazardEnd
            && requiredEnd <= SampledAtMs + ForecastLimits.ShortHorizonMs;
        if (!covered)
        {
            var unknown = evidence;
            evidence = new ForecastEvidence
            {
                Answer = ForecastAnswer.Unknown,
                Coverage = HazardCoverage,
                Partition = ForecastPartition.Hazard,
                Source = ForecastSourceKind.None,
                DeadlineMs = hazardEnd,
                SampledAtMs = SampledAtMs,
                ContentRevision = ContentRevision,
                RunGeneration = RunGeneration,
                PhaseVisit = PhaseVisit,
                MatchedWindows = matched,
                NextBlockingAtMs = unknown.NextBlockingAtMs,
                IsExpired = expired
            };
            return ForecastAnswer.Unknown;
        }

        evidence = new ForecastEvidence
        {
            Answer = ForecastAnswer.Allowed,
            Coverage = ForecastCoverage.Known,
            Partition = ForecastPartition.Hazard,
            Source = ForecastSourceKind.None,
            DeadlineMs = hazardEnd,
            SampledAtMs = SampledAtMs,
            ContentRevision = ContentRevision,
            RunGeneration = RunGeneration,
            PhaseVisit = PhaseVisit,
            MatchedWindows = matched
        };
        return ForecastAnswer.Allowed;
    }

    /// <summary>指定目标在 <paramref name="atMs"/> 是否可选中；必须带非零目标标识，未知不得当作可选中。</summary>
    public ForecastAnswer IsTargetableAt(ulong targetId, long atMs)
        => IsTargetableAt(targetId, atMs, out _);

    /// <summary>指定目标在 <paramref name="atMs"/> 是否可选中并返回证据期限。</summary>
    public ForecastAnswer IsTargetableAt(ulong targetId, long atMs, out ForecastEvidence evidence)
    {
        if (targetId == 0)
        {
            evidence = new ForecastEvidence
            {
                Answer = ForecastAnswer.Unknown,
                Coverage = IsAvailable ? GetCoverage(ForecastPartition.Targetable) : ForecastCoverage.Unknown,
                Partition = ForecastPartition.Targetable,
                SampledAtMs = SampledAtMs,
                ContentRevision = ContentRevision,
                RunGeneration = RunGeneration,
                PhaseVisit = PhaseVisit,
                IsExpired = true
            };
            return ForecastAnswer.Unknown;
        }

        evidence = Query(new ForecastQuery
        {
            Partition = ForecastPartition.Targetable,
            AtMs = atMs,
            SubjectId = targetId
        });
        return evidence.Answer;
    }

    private static long ResolveLookahead(ForecastPartition partition, in ForecastQuery request)
    {
        if (request.BudgetMs < 0)
            return 0;
        if (request.BudgetMs > 0)
            return request.BudgetMs;
        return partition is ForecastPartition.Movement or ForecastPartition.Station
            ? ForecastLimits.MovementBudgetMs
            : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool MatchesSubject(ForecastPartition partition, in ForecastQuery request, in ForecastWindow window)
    {
        if (partition == ForecastPartition.Targetable)
            return request.SubjectId != 0 && (window.AffectedSubject == 0 || window.AffectedSubject == request.SubjectId);
        return window.AffectedSubject == 0 || (request.SubjectId != 0 && window.AffectedSubject == request.SubjectId);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool Overlaps(in ForecastWindow window, long startOffset, long endOffset, long lookahead, long duration)
    {
        // 全部换算为相对视图采样时点的偏移，避免绝对/相对混用；区间左闭右开。
        if (lookahead > 0)
            return window.StartOffsetMs <= endOffset && window.EndOffsetMs > startOffset;
        if (duration > 0)
            return window.StartOffsetMs < endOffset && window.EndOffsetMs > startOffset;
        return window.StartOffsetMs <= startOffset && window.EndOffsetMs > startOffset;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsBlocking(ForecastPartition partition, in ForecastWindow window)
    {
        return partition switch
        {
            ForecastPartition.Movement => window.Kind is ForecastWindowKind.Move or ForecastWindowKind.Disengage,
            ForecastPartition.Station => window.Kind is ForecastWindowKind.Move or ForecastWindowKind.Disengage
                || window.IsHard,
            ForecastPartition.Targetable => window.Kind == ForecastWindowKind.TargetUntargetable,
            ForecastPartition.Hazard => window.IsHard && window.Kind != ForecastWindowKind.Damage,
            _ => false
        };
    }

    private static bool PreferBlocker(in ForecastWindow candidate, in ForecastWindow current)
    {
        if (candidate.IsHard != current.IsHard)
            return candidate.IsHard;
        return candidate.StartOffsetMs < current.StartOffsetMs;
    }

    private ForecastEvidence UnknownEvidence(in ForecastQuery request, ForecastCoverage coverage, bool generationMismatch) => new()
    {
        Answer = ForecastAnswer.Unknown,
        Coverage = coverage,
        Partition = request.Partition,
        Source = ForecastSourceKind.None,
        DeadlineMs = 0,
        SampledAtMs = SampledAtMs,
        ContentRevision = ContentRevision,
        RunGeneration = RunGeneration,
        PhaseVisit = PhaseVisit,
        GenerationMismatch = generationMismatch,
        IsExpired = true
    };
}
