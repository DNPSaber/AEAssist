using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>v3 候选构建批次的拒绝原因；任意非法写入都使整批无效，不执行部分结果。</summary>
public enum CandidateWriteError : byte
{
    /// <summary>无错误。</summary>
    None = 0,
    /// <summary>超过单次最多 3 项候选。</summary>
    CapacityExceeded = 1,
    /// <summary>同一批次出现重复的 LocalId。</summary>
    DuplicateLocalId = 2,
    /// <summary>候选动作 lane 与所附加的普通 Resolver lane 不一致。</summary>
    LaneMismatch = 3,
    /// <summary>候选动作键不在本 rotation 的动作目录中。</summary>
    InvalidActionKey = 4,
    /// <summary>候选附带的后续计划步数超过 8。</summary>
    InvalidPlan = 5
}

/// <summary>
/// v3 单个候选：LocalId 仅在当次构建调用内唯一，列表顺序即偏好；ActionIntent 必须使用所附加 Resolver 的 lane。
/// 候选是纯值，不得持有跨帧回调或借用集合。
/// </summary>
public readonly record struct Candidate(
    // 本次调用局部唯一 ID。
    int LocalId,
    // 候选动作意图。
    ActionIntent Intent)
{
    private readonly PlannedGcdPlan? _plan;

    /// <summary>可选后续 GCD 计划；null 表示没有后续计划，不得据此覆盖现有安全逻辑。</summary>
    public PlannedGcdPlan? Plan { get => _plan; init => _plan = value; }

    internal bool HasInvalidPlan => _plan.HasValue && _plan.GetValueOrDefault().Count > PlannedGcdPlan.MaxSteps;
}

/// <summary>固定容量 3 的候选批次快照；顺序即偏好，Count 为 0 表示无候选。</summary>
public readonly record struct CandidateBatch
{
    /// <summary>有效候选数（0..3）。</summary>
    public int Count { get; init; }

    private readonly Candidate _first;
    private readonly Candidate _second;
    private readonly Candidate _third;

    /// <summary>第 0 个候选（首选）。</summary>
    public Candidate First { get => _first; init => _first = value; }

    /// <summary>第 1 个候选。</summary>
    public Candidate Second { get => _second; init => _second = value; }

    /// <summary>第 2 个候选。</summary>
    public Candidate Third { get => _third; init => _third = value; }

    /// <summary>空批次。</summary>
    public static CandidateBatch Empty => default;

    /// <summary>按偏好顺序读取第 index 个候选；越界抛 <see cref="ArgumentOutOfRangeException"/>。</summary>
    public Candidate this[int index] => GetReference(in this, index);

    // Each candidate embeds up to eight planned steps. Keep both host passes by reference.
    internal static ref readonly Candidate GetReference(in CandidateBatch batch, int index)
    {
        if (index < batch.Count)
        {
            switch (index)
            {
                case 0: return ref batch._first;
                case 1: return ref batch._second;
                case 2: return ref batch._third;
            }
        }
        throw new ArgumentOutOfRangeException(nameof(index));
    }

    /// <summary>按偏好顺序读取候选；越界返回 false。</summary>
    public bool TryGet(int index, out Candidate candidate)
    {
        if ((uint)index < CandidateWriter.MaxCandidates && index < Count)
        {
            candidate = GetReference(in this, index);
            return true;
        }

        candidate = default;
        return false;
    }

    /// <summary>由至多 3 个候选构造批次；超出部分截断（作者应通过 <see cref="CandidateWriter"/> 构建候选）。</summary>
    public static CandidateBatch Create(ReadOnlySpan<Candidate> candidates)
    {
        var count = Math.Min(candidates.Length, CandidateWriter.MaxCandidates);
        return new CandidateBatch
        {
            Count = count,
            First = count > 0 ? candidates[0] : default,
            Second = count > 1 ? candidates[1] : default,
            Third = count > 2 ? candidates[2] : default
        };
    }
}

/// <summary>正式目标解析后冻结的目标；默认值表示无对象目标且无位置。</summary>
public readonly record struct FrozenTarget(
    // 目标 ObjectId；0 表示无对象目标（如地面动作）。
    ulong ObjectId = 0,
    // 锁定的地面坐标；非地面目标为 null。
    Vector3? LocationYalms = null)
{
    /// <summary>是否存在对象目标。</summary>
    public bool HasObjectId => ObjectId != 0;

    /// <summary>是否存在锁定的地面坐标。</summary>
    public bool HasLocation => LocationYalms is not null;
}

/// <summary>
/// v3 获选候选的受理通知值：仅在游戏接受请求且宿主已记账后由宿主调用一次。
/// 受理不等于效果已确认；职业只能据此建立待确认状态，命中/资源/位移由终态或后续实测确认。
/// </summary>
public readonly record struct AcceptedCandidate(
    // 获选候选的本次调用局部 ID。
    int LocalId,
    // 宿主签发的动作尝试 ID。
    AttemptId AttemptId,
    // 游戏侧解析后的实际动作 ID。
    uint ActualId,
    // 正式解析后冻结的目标。
    FrozenTarget FrozenTarget,
    // 请求提交时刻（帧时间轴毫秒）。
    long SubmittedAtMs)
{
    /// <summary>获选候选所带的后续计划；仅该候选受理后生效，拒绝/取消/超时/换代时释放。</summary>
    public PlannedGcdPlan? Plan { get; init; }
}

/// <summary>v3 候选构建回调：纯函数，只读帧与视图，并向 <see cref="CandidateWriter"/> 写入最多 3 项候选。</summary>
public delegate void CandidateBuildCallback(ICombatFrame frame, in DecisionView view, ref CandidateWriter writer);

/// <summary>v3 候选受理通知回调：由宿主在请求受理且记账后调用一次，不得自行调用宿主受理函数。</summary>
public delegate void CandidateAcceptedCallback(in AcceptedCandidate accepted);

/// <summary>冻结后的候选能力注册：附加到同键普通 Gcd/Ogcd Resolver 的构建与受理回调。</summary>
public readonly record struct CandidateRegistration(
    // 附加的 Resolver 诊断键（"Gcd:Name" / "Ogcd:Name"）。
    string ResolverKey,
    // 所在普通 Resolver lane。
    ResolverLane Lane,
    // 候选构建回调。
    CandidateBuildCallback Build,
    // 候选受理回调。
    CandidateAcceptedCallback Accepted);

/// <summary>
/// v3 候选写入器：把候选写入宿主预分配槽。一次最多 3 项、同 lane、局部 ID 唯一且动作键在目录内；
/// 任意非法写入都会使整批无效（<see cref="Error"/> 非 None），宿主不返回部分结果。
/// 这是仅限当前候选构建回调栈上使用的 ref struct，不得保存到字段或跨回调传递。
/// </summary>
public ref struct CandidateWriter
{
    /// <summary>单次候选构建最多 3 项候选。</summary>
    public const int MaxCandidates = 3;

    private readonly Span<Candidate> _slots;
    private readonly ActionCatalog _catalog;
    private readonly ActionLane _expectedLane;
    private int _count;
    private CandidateWriteError _error;

    internal CandidateWriter(Span<Candidate> slots, ActionCatalog catalog, ResolverLane lane)
    {
        _slots = slots;
        _catalog = catalog;
        _expectedLane = lane == ResolverLane.Ogcd ? ActionLane.Ogcd : ActionLane.Gcd;
        _count = 0;
        _error = CandidateWriteError.None;
    }

    /// <summary>当前已写入的候选数（0..3）；批次非法时宿主仍按整批拒绝。</summary>
    public int Count => _count;

    /// <summary>首个内容非法原因；<see cref="CandidateWriteError.None"/> 表示当前批次合法。</summary>
    public CandidateWriteError Error => _error;

    /// <summary>当前批次是否合法且尚未写入任何候选。</summary>
    public bool IsEmpty => _error == CandidateWriteError.None && _count == 0;

    /// <summary>追加一个候选；返回 false 表示本次写入非法并使整批无效（保留首个错误）。</summary>
    public bool TryAdd(Candidate candidate)
    {
        if (!Validate(in candidate, out var error))
        {
            Fail(error);
            return false;
        }

        _slots[_count++] = candidate;
        return true;
    }

    /// <summary>按 LocalId 与动作意图追加候选（可选后续计划）；返回 false 表示本次写入非法并使整批无效。</summary>
    public bool TryAdd(int localId, ActionIntent intent, PlannedGcdPlan? plan = null)
        => TryAdd(new Candidate(localId, intent) { Plan = plan });

    private bool Validate(in Candidate candidate, out CandidateWriteError error)
    {
        if (_error != CandidateWriteError.None)
        {
            error = _error;
            return false;
        }

        if (_count >= MaxCandidates)
        {
            error = CandidateWriteError.CapacityExceeded;
            return false;
        }

        for (var index = 0; index < _count; index++)
        {
            if (_slots[index].LocalId == candidate.LocalId)
            {
                error = CandidateWriteError.DuplicateLocalId;
                return false;
            }
        }

        if (candidate.Intent.Lane != _expectedLane)
        {
            error = CandidateWriteError.LaneMismatch;
            return false;
        }

        if (candidate.Intent.ActionKey.Value is not { } actionKey
            || string.IsNullOrWhiteSpace(actionKey)
            || !_catalog.TryGetEntry(candidate.Intent.ActionKey, out _))
        {
            error = CandidateWriteError.InvalidActionKey;
            return false;
        }

        if (candidate.HasInvalidPlan)
        {
            error = CandidateWriteError.InvalidPlan;
            return false;
        }

        error = CandidateWriteError.None;
        return true;
    }

    private void Fail(CandidateWriteError error)
    {
        if (_error == CandidateWriteError.None)
            _error = error;
    }
}
