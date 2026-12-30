using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 时基与推进：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // ── 时基 ────────────────────────────────────────────────────────

    /// <summary>模拟环境的唯一时基，供宿主替换掉 `IClock` 单例。</summary>
    public IClock Clock => _clock;

    public long MonotonicTimeMs => _clock.ElapsedMs;

    /// <summary>
    /// 战斗开始至今的毫秒数：只在 `IsInCombat` 时累加，`Reset` 归零。
    ///
    /// 为什么不直接用 `_clock.ElapsedMs`：它是敌人开始掉血之前的倒计时也在走的时间。真机的
    /// 15 秒倒计时里 `InCombat` 为 false，锚世界时间会让第一个队友支援窗口
    /// （`SimulatedPartySpec.SupportStartMs`）在倒计时里被吃掉一截——"开场 5 秒后给 20 秒增伤"
    /// 变成"开场 5 秒后只剩 10 秒"。所以窗口的相位锚在开打那一刻，与倒计时长短无关。
    /// 它只由 `Advance` 推进（读时不补算），与 `Advance` 切多少刀无关。
    /// </summary>
    public long CombatElapsedMs { get; private set; }

    /// <summary>
    /// 推进模拟时间（唯一入口，负数抛异常）。内部按事件与排队放出时刻切段（见 <see cref="AdvanceUntil"/>），使任意分段推进至同一时刻结果一致。
    /// 段内演化顺序：虚拟时钟 → 队伍收益 → 时间轴窗口 → 复唱组 → 动画锁 → 咏唱 → 状态剩余 → 量谱 → 道具复唱。
    /// 血量仅按场景声明的 <c>ApplyDamage</c>/<c>ApplyHeal</c> 变化，世界不做伤害折算扣血。
    /// </summary>
    public long Advance(long deltaMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(deltaMs);
        return AdvanceUntil(_clock.ElapsedMs + deltaMs);
    }

    // 放出到点的单槽排队动作，返回放出数量供批处理收敛判断。
    private int FireDueQueued()
    {
        if (!_hasQueuedAction || _queuedAction.FireAtMs > _clock.ElapsedMs)
            return 0;

        return FireQueued() ? 1 : 0;
    }

    private long AdvanceCore(long deltaMs)
    {
        var from = _clock.ElapsedMs;
        var now = _clock.Advance(deltaMs);
        // 战斗时间只在这段推进处于战斗中时走：倒计时那一段不算。它排在其它演化之前，
        // 这样同一段里的支援窗口判定（`PartySupportActive`，读 `CombatElapsedMs`）看到的是推进之后的相位。
        if (IsInCombat)
            CombatElapsedMs += deltaMs;
        // 倒计时是时间，不是场景常量：场景铺一个初值，之后由 `Advance` 推它。
        // 归零后停在 0（"变 null"是宿主/场景的事，世界不替它决定那一刻）。
        // 少了这一步，"15 秒倒计时"在模拟器里永远停在 15000，起手的倒计时锚点（`countdown: 1_500`）
        // 一次都到不了——`--ai-run` 的倒计时阶段就只看得到"归零那一帧"。
        AdvanceCountdown(deltaMs);
        // 队伍抽象排在最先：它读的是"这一段开始时"的团辅状态（提交发生在 Advance 之前）。
        AdvanceParty(from, now);
        // 时间轴窗口排在其余演化之前：这一步里的 DoT 跳伤与复唱要看到同一份"能不能打"。
        AdvanceSchedule(from, now);
        AdvanceRecasts(deltaMs);
        _animationLockMs = MathF.Max(0f, _animationLockMs - deltaMs);
        _movementIntegrator?.Invoke(deltaMs);
        AdvanceCast(deltaMs);
        AdvanceNpcCasts(deltaMs);
        // 须在 AdvanceStatuses 推动 _dotTickPhaseMs 之前按段起点相位计算 3 秒回蓝边界，避免被事件切分到 3000ms 整点时漏跳。
        AdvancePassiveMpRegen(from, now);
        AdvanceStatuses(deltaMs);
        // 目标消失的收尾排在 DoT 跳伤之后：跨过消失点的那一步仍要结算消失点之前的跳。
        FinalizeTimelineTargets();
        AdvanceGauge(deltaMs, now);
        AdvanceItemRecasts(deltaMs);
        return now;
    }

    // 战斗自然回蓝沿全局 3 秒 DoT 网格推进（战斗中 +200 / 脱战 +600 MP），不向 _events 塞永续事件以保持 PendingEvents 口径。
    private void AdvancePassiveMpRegen(long from, long now)
    {
        if (!_passiveMpRegenEnabled || now <= from || IsPlayerDead || _player.MaxMp == 0 || _player.CurrentMp >= _player.MaxMp)
            return;
        if (_simulationHooks is { } hooks && !hooks.AllowPassiveMpRegen(HookWorldView))
            return;

        var tick = NextDotTickAt(from);
        if (tick > now)
            return;

        var perTick = IsInCombat ? CombatPassiveMpPerTick : OutOfCombatPassiveMpPerTick;
        while (tick <= now && _player.CurrentMp < _player.MaxMp)
        {
            RestoreMp(perTick);
            tick += _dotTickIntervalMs;
        }
    }



    private void AdvanceCountdown(long deltaMs)
    {
        if (_encounter.CountdownRemainingMs is not > 0)
            return;
        _encounter = _encounter with
        {
            CountdownRemainingMs = Math.Max(0, _encounter.CountdownRemainingMs.Value - deltaMs)
        };
    }

    private void StartItemRecast(uint itemId, in SimulatedActionSpec spec)
    {
        var total = PerChargeOf(spec);
        var index = IndexOfKeyOrAppend<ItemRecastState, uint, ItemRecastItemIdSelector>(_itemRecasts, ref _itemRecastCount, itemId,
            new ItemRecastState(itemId, total, 0), "道具复唱表");
        _itemRecasts[index] = new ItemRecastState(itemId, total, 0);
    }

    // 转好了就整条去掉，不留一条"剩余为 0"的记录（读的时候两种写法答案一样，但少一条记录少一处要对齐的地方）。
    private void AdvanceItemRecasts(long deltaMs)
    {
        var write = 0;
        for (var read = 0; read < _itemRecastCount; read++)
        {
            var state = _itemRecasts[read];
            var elapsed = state.ElapsedMs + deltaMs;
            if (elapsed >= state.TotalMs)
                continue;
            _itemRecasts[write++] = state with { ElapsedMs = elapsed };
        }
        _itemRecastCount = write;
    }

    // 道具复唱条目的下标；-1 = 这个道具不在复唱中（从没喝过，或者早就转好了）。
    private int FindItemRecast(uint itemId) =>
        IndexOfKey<ItemRecastState, uint, ItemRecastItemIdSelector>(_itemRecasts, _itemRecastCount, itemId);

    // 值类型键提取器：供定长表泛型特化内联。
    private readonly struct ItemRecastItemIdSelector : IKeySelector<ItemRecastState, uint>
    {
        public uint Select(in ItemRecastState item) => item.ItemId;
    }

    // null = 这个道具不在复唱中（从没喝过，或者早就转好了）。
    private long? ItemRecastElapsedMs(uint itemId)
    {
        var index = FindItemRecast(itemId);
        return index >= 0 ? _itemRecasts[index].ElapsedMs : null;
    }

    /// <summary>
    /// 把 DoT 全局相位设到指定毫秒；只允许在推演前调用，默认 0 不变（世界仍按 3 秒节拍归一化）。
    /// 两个消费者：保真度把相位对齐到日志首跳；训练扰动在训练侧给固定种子偏移。
    /// 评估路径不调用它（不传扰动时相位保持默认），所以两边的口径不混。
    /// </summary>
    public void SetDotTickPhase(long phaseMs)
    {
        var normalized = phaseMs % _dotTickIntervalMs;
        if (normalized < 0)
            normalized += _dotTickIntervalMs;
        _dotTickPhaseMs = normalized;
    }

    /// <summary>
    /// 这一毫秒是否落在时间轴声明的"不可选中"段里。只读 `_schedule`，不判目标：`FightWindow.Untargetable`
    /// 的语义就是"整段战斗的敌人一律选不中"（见 `FightSchedule.WindowAt`）。
    /// </summary>
    private bool IsScheduleUntargetableAt(long atMs) =>
        (_schedule.WindowAt(atMs) & FightWindow.Untargetable) != 0;

    // 状态在此仅等量递减剩余时长并推进全局 DoT 相位；跳伤与到期由 `ProcessDueBatch` 作为离散事件处理，
    // 保证无论分段粒度如何，每一跳只触发一次。剩余时长钳位至 0 防止下溢。
    private void AdvanceStatuses(long deltaMs)
    {
        for (var index = 0; index < _statusCount; index++)
        {
            if (_statusRuntimes[index].ReportsZeroRemainingMs)
                continue;
            var status = _statuses[index];
            if (status.RemainingMs is not { } remaining)
                continue;
            _statuses[index] = status with { RemainingMs = Math.Max(0, remaining - deltaMs) };
        }

        // 全局 DoT 网格的相位照旧推进：`RemainingDotExpectedDamage` 的"还剩几跳"读它，
        // 而下一跳的时刻是 `现在 + (节拍 − 相位)`。相位在事件时刻正好归零。
        _dotTickPhaseMs = (_dotTickPhaseMs + deltaMs) % _dotTickIntervalMs;
    }

    // 量谱演化：只认时间，不认动作。"歌生效时每 GCD 攒灵魂之声/诗心"是累积规则（`DeclareGaugeRules`），
    // 触发源是提交，不是推进——两者分工不同，别把累积写进这里，否则同一个增量会有两个触发源。
    //
    // 具体怎么推由那个职业的量谱模型说（`JobGaugeModel.AdvanceTime`）：诗人是"歌剩余递减、归零就结束歌"，
    // 别的职业可能是"什么都不做"。世界这一层只负责在正确的时机叫它。
    //
    // 读时不补算：与其余演化步骤同一条口径——只有 `Advance` 会改量谱，未推进时它逐字段不变。
}

