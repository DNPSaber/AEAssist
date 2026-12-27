using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>客户端连续拒绝已就绪的自动攻击魔法或战技时，暂让同一目标的其他 GCD 参与选招。</summary>
internal sealed class ResolverGcdRejectionGuard
{
    private const int RefusalThreshold = 3;
    private const long MinRefusalSpanMs = 40;
    private const long MaxGapMs = 250;
    private const long RetryAfterMs = 500;

    // 只保留最近几个失败候选，避免两个都不可用的技能来回抢占。
    private readonly Entry[] _recent = new Entry[4];
    private int _count;
    private ulong? _currentTarget;
    private bool _queueWindow;

    private struct Entry
    {
        public ActionCatalogKey Key;
        public uint Id;
        public ulong Target;
        public long FirstMs;
        public long LastMs;
        public int Count;

        public readonly bool IsDeferred => Count >= RefusalThreshold && LastMs - FirstMs >= MinRefusalSpanMs;
    }

    public bool HasRefusals => _count != 0;

    public void Reset()
    {
        _recent.AsSpan(0, _count).Clear();
        _count = 0;
    }

    public void ObserveFrame(in CombatFrame frame, bool queueWindow)
    {
        // 排队期间的拒绝不推迟 GCD 真正转好后的首次尝试。
        if (_queueWindow != queueWindow)
        {
            Reset();
            _queueWindow = queueWindow;
        }
        if (_count == 0)
            return;
        if (frame.CurrentTarget.ObjectId != _currentTarget)
        {
            Reset();
            return;
        }

        for (var i = _count - 1; i >= 0; i--)
        {
            ref var item = ref _recent[i];
            var age = frame.Header.SampledAtMs - item.LastMs;
            if (age >= 0 && age < (item.IsDeferred ? RetryAfterMs : MaxGapMs)
                && FrameQuery.Action(frame, item.Key)?.ResolvedId == item.Id)
                continue;
            item = _recent[--_count];
            _recent[_count] = default;
        }
    }

    public void Refused(in CombatFrame frame, ActionCatalogKey key, uint id, ulong target)
    {
        if (target == 0 || target == frame.Player.ObjectId
            || FrameQuery.Action(frame, key) is not { TargetCompatibility: ActionTargetCompatibility.Hostile, ResolvedId: { } sampledId }
            || sampledId != id)
            return;

        _currentTarget = frame.CurrentTarget.ObjectId;
        var index = 0;
        for (; index < _count; index++)
            if (_recent[index].Key == key && _recent[index].Target == target)
                break;

        if (index == _recent.Length)
        {
            index = 0;
            for (var i = 1; i < _count; i++)
                if (_recent[i].LastMs < _recent[index].LastMs)
                    index = i;
            _recent[index] = default;
        }
        else if (index == _count)
            _count++;

        ref var item = ref _recent[index];
        item.Key = key;
        item.Id = id;
        item.Target = target;
        if (item.Count == 0)
            item.FirstMs = frame.Header.SampledAtMs;
        item.LastMs = frame.Header.SampledAtMs;
        item.Count++;
    }

    public bool IsDeferred(ActionCatalogKey key, ulong target)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var item = ref _recent[i];
            if (item.IsDeferred && item.Key == key && item.Target == target)
                return true;
        }
        return false;
    }

    // 未读取退避提示、直接返回固定意图的规则也不能持续重试。仅排除同一动作和目标。
    public bool ShouldSkip(FrameView frame, in ActionIntent intent)
    {
        if (intent.Lane != ActionLane.Gcd || intent.PrePull)
            return false;
        var target = intent.Target.Kind switch
        {
            ActionTargetKind.CurrentTarget => frame.CurrentTarget.ObjectId,
            ActionTargetKind.ObjectId => intent.Target.Value,
            ActionTargetKind.LastSelectedHostile => frame.TargetMemory.Hostile?.ObjectId,
            _ => null
        };
        return target is { } id && IsDeferred(intent.ActionKey, id);
    }
}
