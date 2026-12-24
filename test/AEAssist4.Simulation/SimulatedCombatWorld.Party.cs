namespace AEAssist4.Simulation;

// 队友伤害与玩家伤害分开统计：前者仅受 `PartyWide` 团辅与爆发窗口影响（期望口径，无暴击/直击判定）。
public sealed partial class SimulatedCombatWorld
{
    // 没声明队伍时是"没有队友"：`PartyDamage` 恒 0，团辅对队友的加成也就没有落点。
    // 不默认给一份 `Default`——默认值会让"这个场景要不要算队友"变成一个隐式决定。
    private SimulatedPartySpec _partySpec;
    private bool _partyDeclared;
    private double _partyDamage;
    // 同一段时间里、不乘玩家团辅的队友伤害。两者相减才是"这个诗人给队伍多打出来的部分"。
    private double _partyBaseDamage;

    /// <summary>声明这一场的队伍抽象。只在 setup 阶段声明；容量没有上限（它是一条值，不是表）。</summary>
    public void DeclareParty(SimulatedPartySpec spec) => SetPartySpec(spec);

    /// <summary>累计队友伤害（含团辅与爆发窗口，不含暴击直击——它是期望口径）。换场景时归零。</summary>
    public double PartyDamage => _partyDamage;

    /// <summary>同一段推演里，队友在没有玩家团辅时的伤害。只是对照项，不参与输出。</summary>
    public double PartyBaseDamage => _partyBaseDamage;

    /// <summary>
    /// 玩家团辅给队友带来的增量伤害：`PartyDamage - PartyBaseDamage`。
    /// 评估"诗人总贡献"时要加的是这一份，而不是把队友的基础 DPS 也算成诗人的输出。
    /// </summary>
    public double PartyBuffDamage => Math.Max(0d, _partyDamage - _partyBaseDamage);

    /// <summary>队友当前的基准 DPS（含团辅与窗口倍率，不含玩家自己的读数）。没声明队伍时是 0。</summary>
    public double PartyDps
    {
        get
        {
            if (!_partyDeclared)
                return 0;
            var burst = PartyBurstActive ? _partySpec.BurstFactor : 1f;
            return _partySpec.BaseDps * PartyDamageMultiplier * burst;
        }
    }

    /// <summary>当前这一刻是不是团辅爆发窗口（周期边界对齐战斗开始的 0）。</summary>
    public bool PartyBurstActive
    {
        get
        {
            if (!_partyDeclared || !IsInCombat || _partySpec.CycleMs <= 0)
                return false;
            var cycle = _partySpec.CycleMs;
            var phase = ((CombatElapsedMs % cycle) + cycle) % cycle;
            return phase >= _partySpec.BurstStartMs && phase < _partySpec.BurstStartMs + _partySpec.BurstDurationMs;
        }
    }

    /// <summary>
    /// 当前这一刻是不是队友给玩家的支援窗口：`SimulatedPartySpec.SupportStartMs` 起、
    /// `SupportDurationMs` 长，周期与队友的爆发窗口共用 `CycleMs`。
    ///
    /// 锚点是战斗开始（`CombatElapsedMs`），不是世界时间：倒计时那段 `InCombat` 为 false，
    /// 锚 `_clock.ElapsedMs` 会让第一个窗口在开打之前就被吃掉。它描述的是队友给玩家什么，
    /// 与 `PartyBurstActive`（队友自己打多少）是两条独立的周期内窗口。
    /// </summary>
    public bool PartySupportActive
    {
        get
        {
            if (!_partyDeclared)
                return false;
            // 非周期口径（party-follow）：支援窗由一张绝对时刻表给，周期字段整个不参与。
            if (_partySpec.SupportWindows is { Count: > 0 } table)
            {
                var at = CombatElapsedMs;
                for (var index = 0; index < table.Count; index++)
                {
                    if (at >= table[index].StartMs && at < table[index].EndMs)
                        return true;
                }

                return false;
            }

            if (_partySpec.CycleMs <= 0)
                return false;
            var cycle = _partySpec.CycleMs;
            var phase = ((CombatElapsedMs % cycle) + cycle) % cycle;
            return phase >= _partySpec.SupportStartMs && phase < _partySpec.SupportStartMs + _partySpec.SupportDurationMs;
        }
    }

    /// <summary>
    /// 支援窗口内玩家自己的伤害倍率（`SupportFactor`，1.15），窗口外恒 1；没声明队伍时也恒 1
    /// ——"没有队友"不该变成"玩家被削弱"，也不该凭空多出一个 15%。
    /// 它只经 `DamageMultiplierFor` 乘进玩家伤害（直伤 + DoT 快照），见那里的注释。
    /// </summary>
    public float PartySupportMultiplier
    {
        get
        {
            if (!_partyDeclared)
                return 1f;
            return PartySupportActive ? _partySpec.SupportFactor : 1f;
        }
    }

    /// <summary>
    /// 玩家身上的团辅给队友的伤害倍率：只乘 `PartyWide` 那几条声明。
    ///
    /// 发动率类团辅（战斗之声的 +20% 直击、战歌的 +2% 暴击 / +3% 直击）在这里折算成伤害倍率：
    /// `1 + Σ 暴击率增量 × (暴击倍率 − 1) + Σ 直击率增量 × (直击倍率 − 1)`。
    /// 折的是相对增量，所以用玩家自己的暴击/直击倍率（队友面板没有声明，按同一套基准算）。
    /// </summary>
    public double PartyDamageMultiplier
    {
        get
        {
            if (!_partyDeclared)
                return 1.0;

            var multiplier = 1.0;
            for (var index = 0; index < _damageModifierCount; index++)
            {
                ref readonly var modifier = ref _damageModifiers[index];
                if (!modifier.PartyWide)
                    continue;
                multiplier *= SingleModifierMultiplier(modifier, _player.ObjectId);
            }

            var criticalBonus = 0.0;
            var directHitBonus = 0.0;
            if (_rateModifierCount > 0)
            {
                var gauge = CurrentGauge;
                for (var index = 0; index < _rateModifierCount; index++)
                {
                    ref readonly var modifier = ref _rateModifiers[index];
                    if (!modifier.PartyWide || !ConditionMet(modifier.Condition, gauge))
                        continue;
                    criticalBonus += modifier.CriticalHitRateBonus;
                    directHitBonus += modifier.DirectHitRateBonus;
                }
            }

            if (criticalBonus > 0 || directHitBonus > 0)
            {
                var baseCrit = _hitRates.CriticalHitRate;
                var baseDh = _hitRates.DirectHitRate;
                var critMult = _hitRates.CriticalHitMultiplier - 1.0;
                var dhMult = _hitRates.DirectHitMultiplier - 1.0;
                var critRatio = (1.0 + Math.Clamp(baseCrit + criticalBonus, 0.0, 1.0) * critMult)
                                / (1.0 + Math.Clamp(baseCrit, 0.0, 1.0) * critMult);
                var dhRatio = (1.0 + Math.Clamp(baseDh + directHitBonus, 0.0, 1.0) * dhMult)
                              / (1.0 + Math.Clamp(baseDh, 0.0, 1.0) * dhMult);
                multiplier *= critRatio * dhRatio;
            }

            return multiplier;
        }
    }

    private void SetPartySpec(in SimulatedPartySpec spec)
    {
        _partySpec = spec;
        _partyDeclared = true;
        _partyDamage = 0;
        _partyBaseDamage = 0;
    }

    private void ResetParty()
    {
        _partySpec = default;
        _partyDeclared = false;
        _partyDamage = 0;
        _partyBaseDamage = 0;
    }

    // 队友伤害按这一段开始那一刻的团辅倍率累计（左侧取值）：提交发生在 `Advance` 之前，
    // 所以"这一发挂上的团辅"从下一次推进开始计时，不会与同一段里玩家自己的伤害对不上。
    private void AdvanceParty(long from, long to)
    {
        if (!_partyDeclared || !IsInCombat || to <= from)
            return;

        var deltaMs = to - from;
        var combatTo = CombatElapsedMs;
        var combatFrom = Math.Max(0L, combatTo - deltaMs);
        var elapsedSec = (combatTo - combatFrom) / 1_000.0;
        var burstSec = BurstMsBetween(combatFrom, combatTo) / 1_000.0;
        var baseAmount = _partySpec.BaseDps * (elapsedSec + (_partySpec.BurstFactor - 1.0) * burstSec);
        _partyBaseDamage += baseAmount;
        _partyDamage += baseAmount * PartyDamageMultiplier;
    }

    // 区间 [from, to) 与所有爆发窗口的重叠毫秒数。周期边界对齐 0（战斗开始），所以它是绝对时间的函数，
    // 与"调用方一次推多少毫秒"无关——分十次 100ms 推和一次推 1 秒，结果逐位相同。
    private long BurstMsBetween(long from, long to)
    {
        if (_partySpec.BurstFactor <= 1f || _partySpec.CycleMs <= 0 || _partySpec.BurstDurationMs <= 0)
            return 0;

        var burstStart = _partySpec.BurstStartMs;
        var burstEnd = burstStart + _partySpec.BurstDurationMs;
        var cycle = _partySpec.CycleMs;
        var total = 0L;
        // 从 from 之前最近的一个周期起点扫起（from 可能落在窗口里）。
        for (var start = (from / cycle - 1) * cycle; start < to; start += cycle)
        {
            var windowStart = start + burstStart;
            var windowEnd = Math.Min(start + burstEnd, to);
            if (windowEnd <= windowStart)
                continue;
            var overlapStart = Math.Max(windowStart, from);
            if (windowEnd > overlapStart)
                total += windowEnd - overlapStart;
        }

        return total;
    }
}
