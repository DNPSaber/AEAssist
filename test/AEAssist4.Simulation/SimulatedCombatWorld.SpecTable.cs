using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 技能表、替换链与使用账：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{

    // ── 技能表声明（setup 阶段）────────────────────────────────────────
    //
    // 世界的动作机制只有一份输入：环境持有的技能表（职业定义声明的动作规格），由环境在场景 setup 时
    // 一次性声明进来。表里没有的动作一律报不可用——"假定就绪"会让所有等待类规则在模拟环境里失去意义。
    // 声明只在 setup 阶段做（`Select` 里），运行中改声明是可复现性的敌人。

    /// <summary>声明一个动作的规格。同一个 ActionId 重复声明是覆盖（场景据此撤掉或改掉一条替换边）。</summary>
    public void Declare(SimulatedActionSpec spec)
    {
        if (spec.ActionId == 0)
            throw new ArgumentOutOfRangeException(nameof(spec), "动作规格的 ActionId 不能是 0");
        if (spec.FixedAdditionalGcdMs < 0 || (spec.FixedAdditionalGcdMs > 0 && !spec.UsesAdditionalGlobalCooldown))
            throw new ArgumentException("固定附加 GCD 时长不能为负，且仅在启用附加 GCD 时允许非零值", nameof(spec));
        if (spec.UsesAdditionalGlobalCooldown && (spec.Kind != SimulatedActionKind.Gcd
            || spec.RecastGroup is null || spec.RecastGroup == _timing.GcdRecastGroup))
            throw new ArgumentException("附加 GCD 需要战技声明自己的独立复唱组", nameof(spec));

        // 速度只影响"仍使用职业定义声明的 GCD 复唱基准"的 GCD；显式声明了别的复唱值的规格（测试/特殊动作）不动。
        // 必须在 Declare 之前 SetSkillSpeed，声明之后改速度不会回头改已经进表的行。
        if (spec.Kind == SimulatedActionKind.Gcd && !spec.UsesAdditionalGlobalCooldown
            && _skillSpeed is { } skillSpeed
            && (spec.RecastMs == _timing.GcdRecastMs || spec.RecastMs == SimulatedActionTiming.GcdRecastMs))
        {
            spec = spec with { RecastMs = SimulatedActionTiming.GcdMsForSkillSpeed(skillSpeed) };
        }

        var slot = SpecInsertionSlot(spec.ActionId, out var existing);
        int stored;
        if (existing)
        {
            stored = _specSlots[slot];
            // 独占组是 Declare 分配的：覆盖时别把已经分配好的组号换掉，否则同一个动作换了一次声明
            // 就会从"和刚才那发同一组"变成"另一组"。
            _specs[stored] = spec with { RecastGroup = spec.RecastGroup ?? _specs[stored].RecastGroup };
        }
        else
        {
            ThrowIfFull(_specCount, SpecCapacity, "技能表");
            stored = _specCount;
            _specs[_specCount++] = spec;
            // 插进升序位置（查找走二分）。三个数组必须同序，所以搬移一起做；声明是 setup 阶段的事，
            // 这点搬移不在每帧路径上。
            ShiftRight(_specIds, _specCount - 1, slot);
            ShiftRight(_specSlots, _specCount - 1, slot);
            _specIds[slot] = spec.ActionId;
            _specSlots[slot] = stored;
        }

        var declared = _specs[stored];
        // 规范 id 与动作 id 不同 = 一条"规范 id 解析成它"的边（真机上等级替换的模拟）。两条边共用同一个
        // `ReplacementMinLevel`；一条边只有一个源头——两处都写当场抛，不让同一条边有两个源头。
        if (declared.CanonicalId != 0 && declared.ReplacementInto != 0)
            throw new ArgumentException($"动作 {declared.ActionId} 同时声明了 CanonicalId 与 ReplacementInto：一条边只有一个源头", nameof(spec));
        if (declared.CanonicalId != 0 && declared.CanonicalId != declared.ActionId)
            SetReplacement(declared.CanonicalId, declared.ActionId, declared.ReplacementMinLevel);
        if (declared.ReplacementInto != 0)
            SetReplacement(declared.ActionId, declared.ReplacementInto, declared.ReplacementMinLevel);

        // 没声明复唱组的动作（oGCD/道具）独占一组；有组的（GCD）与同组动作共用复唱计时。
        if (_specs[stored].RecastGroup is null)
            _specs[stored] = _specs[stored] with { RecastGroup = _nextExclusiveRecastGroup++ };
    }

    /// <summary>批量声明，顺序会影响独占复唱组的分号，也就影响"谁是同一组"——所以别乱序调用。</summary>
    public void DeclareRange(IEnumerable<SimulatedActionSpec> specs)
    {
        foreach (var spec in specs)
            Declare(spec);
    }


    // 出手日志：只读、仅诊断。世界自己就是"哪一发什么时候真的打出去"的唯一权威——动作队列会把
    // `waitMs <= ActionQueueWindowMs` 的提交先收下、延后到 `FireQueued` 才放行（那时才 `ActionRequests++`），
    // 而 `QueuedFires` 只覆盖走过队列的那些（非队列动作是即时出手）。所以出手时刻统一在这里记一份，
    // 调用方不必拿"决策日志 + 提交次数增量"反推（反推会把决策时刻当出手时刻，最多早一个队列窗）。
    private readonly List<(long AtMs, uint ActionId)> _useLog = [];
    private readonly List<(long AtMs, uint ActionId, ulong TargetObjectId)> _useTargetLog = [];
    private readonly List<SimulatedActionUseRecord> _useActionDetailLog = [];

    /// <summary>
    /// 本场成功出手的日志：(战斗毫秒, 动作 id)，按时间升序。只读、仅诊断——
    /// 不参与任何时序、伤害、状态或事件判定。走队列的动作记的是<b>放行</b>时刻，不是请求时刻。
    /// </summary>
    public IReadOnlyList<(long AtMs, uint ActionId)> UseLog => _useLog;

    /// <summary>
    /// 本场成功出手的含目标日志：(战斗毫秒, 动作 id, 目标 ObjectId)，按时间升序。只读、仅诊断。
    /// </summary>
    public IReadOnlyList<(long AtMs, uint ActionId, ulong TargetObjectId)> UseTargetLog => _useTargetLog;

    /// <summary>
    /// 本场成功出手的完整目标记录（含地面坐标）。只读、仅诊断。
    /// </summary>
    public IReadOnlyList<SimulatedActionUseRecord> UseActionDetailLog => _useActionDetailLog;

    // 记一次动作提交并推进动作序号；同步写入只读诊断表 `_useLog`、`_useTargetLog`、`_useActionDetailLog` 与使用计数 `_usedActionCounts`。
    private void RecordActionUsed(
        uint actionId,
        in SimulatedActionSpec spec,
        ulong targetObjectId = 0,
        bool hasTargetLocation = false,
        System.Numerics.Vector3 targetLocation = default)
    {
        _lastAdvanceActionId = actionId;
        _actionSequence++;
        if (RecordDiagnostics)
        {
            var atMs = MonotonicTimeMs;
            if (_useLog.Count >= MaxDamageLogEntries)
                _useLog.RemoveRange(0, MaxDamageLogEntries / 4);
            _useLog.Add((atMs, actionId));
            if (_useTargetLog.Count >= MaxDamageLogEntries)
                _useTargetLog.RemoveRange(0, MaxDamageLogEntries / 4);
            _useTargetLog.Add((atMs, actionId, targetObjectId));
            if (_useActionDetailLog.Count >= MaxDamageLogEntries)
                _useActionDetailLog.RemoveRange(0, MaxDamageLogEntries / 4);
            _useActionDetailLog.Add(new SimulatedActionUseRecord(atMs, actionId, targetObjectId, hasTargetLocation, targetLocation));
        }

        if (StorageSlotOf(spec, out var stored))
            _usedActionCounts[stored]++;
        else if (spec.ActionId == SharedCombatFacts.SprintActionId)
            _builtInSprintUseCount++;
    }

    /// <summary>
    /// 某个动作 id 本场推演里成功提交过几次。
    ///
    /// 按解析之后的形态查（与提交走同一条替换链）：90 级下提交 100 记的是 caustic-bite 7406 那一行，
    /// 所以这里也要问 7406 才读得到。未声明或没提交过一律报 0。
    /// </summary>
    public int UsedActionCount(uint actionId)
    {
        if (!TryFindSpec(actionId, out var spec))
            return 0;
        if (StorageSlotOf(spec, out var stored))
            return _usedActionCounts[stored];
        return spec.ActionId == SharedCombatFacts.SprintActionId ? _builtInSprintUseCount : 0;
    }

    /// <summary>
    /// 本场推演里被成功提交过（次数 &gt; 0）的动作 id，写进 <paramref name="destination"/>，
    /// 返回写入的条数（不写超出容量的部分）。按表里的存储序输出，不是按 id 序——调用方要的是集合。
    ///
    /// 只列用过的，不是把整张技能表列出来：`--combat-run` 的"GCD lane 与 oGCD lane 都出过手"就是
    /// 拿这个集合逐条查 `SimulatedActionSpec.Kind` 判出来的。
    /// </summary>
    public int CopyUsedActions(Span<uint> destination)
    {
        var written = 0;
        for (var index = 0; index < _specCount && written < destination.Length; index++)
        {
            if (_usedActionCounts[index] <= 0)
                continue;
            destination[written++] = _specs[index].ActionId;
        }

        if (_builtInSprintUseCount > 0 && written < destination.Length
            && !FindSpecById(SharedCombatFacts.SprintActionId, out _))
        {
            destination[written++] = SharedCombatFacts.SprintActionId;
        }

        return written;
    }

    // 一条规格落在 `_specs` 的哪个存储槽（使用账按它记账）。按 `ActionId` 查表：规格是值类型，
    // 内容相等不代表同一行（两条 id 不同的条目可以有逐字段相同的其余部分），所以只认 id。
    private bool StorageSlotOf(in SimulatedActionSpec spec, out int stored)
    {
        var slot = SortedSlotOf<uint, uint, IdentityUIntSelector>(_specIds, _specCount, spec.ActionId, out var found);
        stored = found ? _specSlots[slot] : -1;
        return found && (uint)stored < (uint)_usedActionCounts.Length;
    }


    // ── 技能表与替换链的查找 ─────────────────────────────────────────

    // 按 id 找规格：先沿替换链把 id 解析到底，再查表。所有就绪/冷却读数都走这里，
    // 于是"规范 id 与动作 id 不同"这件事对调用方是透明的（真机上 GetAdjustedActionId 也是这么做的）。
    private bool TryFindSpec(uint actionId, out SimulatedActionSpec spec)
    {
        if (actionId == 0)
        {
            spec = default;
            return false;
        }
        return TryFindSpecResolved(ResolveActionId(actionId), out spec);
    }

    private bool TryFindSpecResolved(uint resolved, out SimulatedActionSpec spec)
    {
        if (FindSpecById(resolved, out spec))
            return true;
        if (resolved == SharedCombatFacts.SprintActionId)
        {
            spec = IsInCombat ? BuiltInSprintInCombatSpec : BuiltInSprintOutOfCombatSpec;
            return true;
        }
        return false;
    }

    private bool FindSpecById(uint actionId, out SimulatedActionSpec spec)
    {
        var slot = SpecInsertionSlot(actionId, out var found);
        spec = found ? _specs[_specSlots[slot]] : default;
        return found;
    }

    // 二分找 id 的槽位；found 为 false 时返回的是它该插入的位置（表按 id 升序）。
    // 二分本体在 `FixedTable` 那一份里（与替换边共用），这里只提供"拿什么当键"。
    private int SpecInsertionSlot(uint actionId, out bool found) =>
        SortedSlotOf<uint, uint, IdentityUIntSelector>(_specIds, _specCount, actionId, out found);

    // 值类型键提取器：供定长表泛型特化内联，避免热路径委托间接调用。
    private readonly struct ReplacementFromSelector : IKeySelector<Replacement, uint>
    {
        public uint Select(in Replacement item) => item.From;
    }

    private readonly struct IdentityUIntSelector : IKeySelector<uint, uint>
    {
        public uint Select(in uint item) => item;
    }

    private void SetReplacement(uint from, uint to, byte minLevel)
    {
        var slot = ReplacementInsertionSlot(from, out var found);
        if (found)
        {
            _replacements[slot] = new Replacement(from, to, minLevel);
            return;
        }

        ThrowIfFull(_replacementCount, ReplacementCapacity, "替换边");
        ShiftRight(_replacements, _replacementCount, slot);
        _replacements[slot] = new Replacement(from, to, minLevel);
        _replacementCount++;
    }

    // 沿等级允许的替换链走到底。无效的环停在最后一个未重复的形态。
    private uint ResolveActionId(uint actionId)
    {
        var current = actionId;
        var slot = ReplacementInsertionSlot(current, out var found);
        if (!found)
            return current;

        Span<uint> visited = stackalloc uint[_replacementCount];
        var length = 0;
        do
        {
            var edge = _replacements[slot];
            if (edge.MinLevel != 0 && EffectivePlayerLevel < edge.MinLevel)
                break;
            visited[length++] = current;
            if (visited[..length].Contains(edge.To))
                break;
            current = edge.To;
            slot = ReplacementInsertionSlot(current, out found);
        } while (found);

        return current;
    }

    // 二分找替换边的槽位。二分本体在 `FixedTable` 那一份里（与技能表共用）。
    private int ReplacementInsertionSlot(uint from, out bool found) =>
        SortedSlotOf<Replacement, uint, ReplacementFromSelector>(_replacements, _replacementCount, from, out found);

    // 一条单步替换边。多步链由多条边接起来，`Declare` 负责把规格里那两个字段翻成边。
    // `MinLevel` 是这一跳生效的最低等级（0 = 无条件）；它就是 `SimulatedActionSpec.ReplacementMinLevel`
    // 落到边上的那份，所以"什么时候开始替换"的答案仍然只有一处。
    private readonly record struct Replacement(uint From, uint To, byte MinLevel);

    // 窄口子的一组声明：BaseId 是不是全方位。
    private readonly record struct OmnidirectionalFact(uint BaseId, bool Omnidirectional);

    // 窄口子的一组声明：能不能对这个目标用这个动作。
    private readonly record struct ActionUsableFact(ulong TargetObjectId, uint ActionId, bool Usable);
}

