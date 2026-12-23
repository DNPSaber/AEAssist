using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Simulation;

// 伤害统计与 DoT 快照：
//   1. 直伤按 `威力 × 段数 × 增伤 × 信念 × 暴击/直击` 逐段结算；DoT 在施加时锁定增伤与双率快照，刷新时重拍。
//   2. 暴击/直击采用确定性累加器节拍，保证长期频率等于发动率且结果可复现。
//   3. `TotalRatedPotency`（乘期望双率系数）用于训练判据，`TotalWeightedPotency` 保留不含期望双率的加权威力，`TotalPotency` 为原始威力（不扣训练假人 HP）。
public sealed partial class SimulatedCombatWorld
{
    // 威力分表按 id 记：直伤按动作 id，DoT 按状态 id（跳伤害的那条状态才是源头，动作只管施加）。
    // 两张表分开是因为同一个数字域里两种 id 会撞（动作 1200 与状态 1200 不是一回事）。
    private readonly Dictionary<uint, double> _potencyByAction = [];
    private readonly Dictionary<uint, double> _potencyByStatus = [];
    // 诊断：逐次 DoT 跳与直伤的绝对时刻/来源/目标；只读，不参与结算、不影响读数。
    // 小容量起步避开 LOH，达到上限时批量截断而非逐条 RemoveAt(0)。
    private const int MaxDamageLogEntries = 65_536;
    private readonly List<DiagnosticDamageEvent> _damageLog = new(64);
    public IReadOnlyList<DiagnosticDamageEvent> DamageLog => _damageLog;

    /// <summary>整场累计伤害（威力 × 增伤 × 信念 × 暴击/直击，逐段）；换场景时随其余战斗态归零。</summary>
    public long TotalDamageDealt { get; private set; }

    /// <summary>整场累计威力（不含增伤与暴击/直击，逐段累加）。这是"这段推演打了多少威力"的读数。</summary>
    public double TotalPotency { get; private set; }

    /// <summary>累计直伤威力（动作每一段各记一次）。</summary>
    public double DirectPotency { get; private set; }

    /// <summary>累计 DoT 威力（每跳各记一次，含刷新前后）。</summary>
    public double DotPotency { get; private set; }

    /// <summary>
    /// 累计加权威力：每次结算按 `本次威力 × 本次增伤倍率` 累加（直伤取当帧倍率，DoT 取施加快照；不含信念/暴击/直击/DoT 速度）。
    /// </summary>
    public double TotalWeightedPotency { get; private set; }

    /// <summary>
    /// 累计计权威力（训练判据分子）：含增伤、期望发动率及必直的相对属性收益，排除基准信念和 DoT 速度。
    /// </summary>
    public double TotalRatedPotency { get; private set; }

    /// <summary>累计直伤加权威力（动作每一段各记一次；含增伤，不含信念/暴击/直击）。</summary>
    public double WeightedDirectPotency { get; private set; }

    /// <summary>累计 DoT 加权威力（每跳各记一次；取施加快照倍率，含增伤，不含信念/暴击/直击/DoT 速度）。</summary>
    public double WeightedDotPotency { get; private set; }

    /// <summary>
    /// 落进队友支援窗口的原始威力（仅用于报告诊断，不改 `TotalPotency` 等原始威力口径）。
    /// </summary>
    public double PotencyInSupportWindow { get; private set; }

    /// <summary>
    /// 累计暴击/直击调整后的威力：取实际命中倍率、必直的相对属性收益与 DoT 速度，排除增伤和基准信念。
    /// </summary>
    public double TotalAdjustedPotency { get; private set; }

    /// <summary>伤害事件个数：直伤按段数、DoT 按跳数。</summary>
    public int DamageEvents { get; private set; }

    /// <summary>
    /// 期望伤害：暴击/直击按发动率取期望，避免确定性节拍相位波动干扰策略评估；报告仍输出实际伤害 <see cref="TotalDamageDealt"/>。
    /// </summary>
    public double TotalExpectedDamage { get; private set; }

    /// <summary>
    /// 已挂 DoT 剩余跳数的期望伤害存量（按各自快照折算），用于短视界 rollout 评估续期价值。
    /// </summary>
    public double RemainingDotExpectedDamage
    {
        get
        {
            var total = 0d;
            for (var index = 0; index < _statusCount; index++)
            {
                var runtime = _statusRuntimes[index];
                if (!runtime.IsDot || _statuses[index].RemainingMs is not { } remaining)
                    continue;
                var ticks = DotTicksLeft(remaining);
                if (ticks <= 0)
                    continue;
                var perTick = (double)runtime.Potency * runtime.SnapshotMultiplier * _determinationMultiplier
                              * (1 + runtime.CriticalHitRate * (runtime.CriticalHitMultiplier - 1))
                              * (1 + runtime.DirectHitRate * (runtime.DirectHitMultiplier - 1))
                              * _dotSpeedMultiplier;
                total += ticks * perTick;
            }

            return total;
        }
    }

    // 剩余跳数：DoT 跳伤害是目标身上的全局 3 秒时钟（`_dotTickPhaseMs`），所以"还剩几跳"取决于相位，
    // 不是 `RemainingMs / 3000`。与 `AdvanceStatuses` 同口径：正好落在到期边界的那一跳算（`remaining < offset` 才跳过）。
    private int DotTicksLeft(long remainingMs)
    {
        var toFirstTick = _dotTickIntervalMs - _dotTickPhaseMs;
        if (remainingMs < toFirstTick)
            return 0;
        return (int)((remainingMs - toFirstTick) / _dotTickIntervalMs) + 1;
    }

    /// <summary>
    /// 总威力系数：`TotalDamageDealt / TotalPotency`——每 1 点威力最终换回多少伤害。
    /// 它把暴击/直击/信念/增伤/DoT 速度强度全都折进去了，是"这段推演的输出效率"的一个数；
    /// 不含攻击力/武器伤害那条绝对刻度（那需要主属性与武器面板）。没有威力时是 0。
    /// </summary>
    public double DamageCoefficient => TotalPotency > 0 ? TotalDamageDealt / TotalPotency : 0;

    /// <summary>按动作 id 的直伤威力合计（刷新场景时清空）。</summary>
    public IReadOnlyDictionary<uint, double> PotencyByAction => _potencyByAction;

    /// <summary>按状态 id 的 DoT 威力合计（刷新场景时清空）。</summary>
    public IReadOnlyDictionary<uint, double> PotencyByStatus => _potencyByStatus;

    /// <summary>最近一次伤害事件的数值；没造成过伤害时是 0。</summary>
    public long LastDamageAmount { get; private set; }

    /// <summary>最近一次伤害（最后一段/最后一跳）是否暴击/直击（按当时的发动率逐段/逐跳判定）。</summary>
    public bool LastDamageWasCritical { get; private set; }

    public bool LastDamageWasDirectHit { get; private set; }

    private bool _lastActionDealtCriticalHit;

    /// <summary>当前生效的增伤倍率（玩家 buff/条件 × 目标易伤 × 队友支援窗口，按层数的乘上去）。
    /// DoT 快照就是它在施加那一刻的值。</summary>
    private float DamageMultiplierFor(ulong targetObjectId)
    {
        var multiplier = 1f;
        for (var modifierIndex = 0; modifierIndex < _damageModifierCount; modifierIndex++)
            multiplier *= SingleModifierMultiplier(_damageModifiers[modifierIndex], targetObjectId);

        // 这里是玩家伤害（直伤 + DoT 快照，`ApplyStatus` 拍的就是这个方法）唯一的增伤入口，
        // 所以支援窗口的 +15% 只在这里乘一次就够了，两条路都覆盖。
        // 不乘队友账：队友走的是 `PartyDamageMultiplier`（含 `PartyWide` 团辅的那一份），
        // 两边都乘等于把同一份 15% 算两遍——一次在玩家伤害里、一次在 `PartyBuffDamage` 里。
        return multiplier * PartySupportMultiplier;
    }

    // 一条修正的倍率（条件不成立 / 状态不在身上 → 1）。抽出来是因为团辅（`PartyWide`）要走同一份判据：
    // 同一批数字在两个地方各写一遍，早晚会有一边改漏。
    private float SingleModifierMultiplier(in SimulatedDamageModifier modifier, ulong targetObjectId)
    {
        if (modifier.Condition is { } condition && !ConditionMet(condition, CurrentGauge))
            return 1f;

        // 纯条件修正（战歌那类）：不查状态表。
        if (modifier.StatusId == 0)
            return modifier.Multiplier;

        var owner = modifier.Side == SimulatedDamageSide.Player ? _player.ObjectId : targetObjectId;
        for (var statusIndex = 0; statusIndex < _statusCount; statusIndex++)
        {
            var status = _statuses[statusIndex];
            if (status.TargetObjectId != owner || status.StatusId != modifier.StatusId)
                continue;
            // 按层数：Radiant Finale 是 1 种尾声 2% / 2 种 4% / 3 种 6%，层数就是尾声种类数。
            return modifier.Multiplier + modifier.PerStackBonus * (status.Stacks ?? 1);
        }

        return 1f;
    }

    // 面板发动率与当前生效的条件增益分别保留，保证命中的伤害换算需要未封顶的增益量。
    // 直伤在出手时调用一次，DoT 在施加或刷新时由 RuntimeFor 调用。
    private (double CriticalHitRate, double CriticalHitMultiplier, double DirectHitRate, double DirectHitMultiplier,
        double CriticalHitBonus, double DirectHitBonus) CurrentHitRates()
    {
        var criticalRate = _hitRates.CriticalHitRate;
        var directHitRate = _hitRates.DirectHitRate;
        var criticalBonus = 0.0;
        var directHitBonus = 0.0;
        if (_rateModifierCount > 0)
        {
            var gauge = CurrentGauge;
            for (var index = 0; index < _rateModifierCount; index++)
            {
                var modifier = _rateModifiers[index];
                if (!ConditionMet(modifier.Condition, gauge))
                    continue;
                criticalRate += modifier.CriticalHitRateBonus;
                directHitRate += modifier.DirectHitRateBonus;
                criticalBonus += modifier.CriticalHitRateBonus;
                directHitBonus += modifier.DirectHitRateBonus;
            }
        }

        // 发动率是概率，钳到 [0, 1]：状态叠满时 20%+3% 之类不会"超过必然"。
        return (Math.Clamp(criticalRate, 0, 1), _hitRates.CriticalHitMultiplier,
            Math.Clamp(directHitRate, 0, 1), _hitRates.DirectHitMultiplier, criticalBonus, directHitBonus);
    }

    // 浮点展开可能让精确档位稍微低于对应整数，取整前补偿这类误差。
    private static double GuaranteedRateMultiplier(double hitMultiplier, double bonusRate) =>
        bonusRate <= 0 ? 1 : Math.Floor((1 + (hitMultiplier - 1) * bonusRate) * 1000 + 1e-10) / 1000;

    // 分段威力：档按声明顺序取第一个成立的；都不成立退回规格里的固定威力。
    // 判据用动作落下之前的量谱（`castGauge`）——Apex Arrow 会把灵魂之声打空，用它之后的读数会算成 140。
    internal float ResolvePotency(in SimulatedActionSpec spec, in JobGaugePayload gauge)
    {
        var basePotency = ResolveBasePotency(spec, gauge);
        if (_simulationHooks is not { } hooks)
            return basePotency;

        _hookCastGauge = gauge;
        _hasHookCastGauge = true;
        try
        {
            if (hooks.AdjustPotency(spec.ActionId, (int)MathF.Round(basePotency), HookWorldView) is { } adjusted)
                return Math.Max(0, adjusted);
        }
        finally
        {
            _hasHookCastGauge = false;
            _hookCastGauge = default;
        }

        return basePotency;
    }

    private float ResolveBasePotency(in SimulatedActionSpec spec, in JobGaugePayload gauge)
    {
        // 线性形式先查（每一点都涨的：绝峰箭）。它只有一个字段，读不到就退回固定威力。
        for (var linearIndex = 0; linearIndex < _linearPotencyScalingCount; linearIndex++)
        {
            var linear = _linearPotencyScalings[linearIndex];
            if (linear.ActionId != spec.ActionId)
                continue;
            if (TryReadGaugeFieldOf(gauge, linear.Field.Id, out var fieldValue)
                && fieldValue >= linear.FieldBase)
                return linear.PotencyAtBase + linear.PotencyPerPoint * (fieldValue - linear.FieldBase);
            break;
        }

        for (var scalingIndex = 0; scalingIndex < _potencyScalingCount; scalingIndex++)
        {
            var scaling = _potencyScalings[scalingIndex];
            if (scaling.ActionId != spec.ActionId)
                continue;

            for (var tierIndex = 0; tierIndex < scaling.Tiers.Count; tierIndex++)
            {
                var tier = scaling.Tiers[tierIndex];
                if (ConditionMet(tier.Condition, gauge))
                    return tier.Potency;
            }

            break;
        }

        return spec.ComboFromActionId != 0 && IsComboAfter(spec.ComboFromActionId) ? spec.ComboPotency : spec.Potency;
    }

    // 分段段数：与威力表同一份判定、同一份"落下之前"的量谱。没有声明就是 1 段。
    // 段数是这一发的属性——纷乱箭的 128 会在伤害结算之后被消耗掉，所以这里读到的就是"落下时还在不在"。
    internal int ResolveHits(in SimulatedActionSpec spec, in JobGaugePayload gauge)
    {
        for (var scalingIndex = 0; scalingIndex < _hitScalingCount; scalingIndex++)
        {
            var scaling = _hitScalings[scalingIndex];
            if (scaling.ActionId != spec.ActionId)
                continue;

            for (var tierIndex = 0; tierIndex < scaling.Tiers.Count; tierIndex++)
            {
                var tier = scaling.Tiers[tierIndex];
                if (ConditionMet(tier.Condition, gauge))
                    return Math.Max(1, tier.Hits);
            }

            break;
        }

        return 1;
    }

    // 一次出手的各段和各目标共用双率快照。落地时再逐段判定并记录各自的目标。
    private readonly record struct DirectDamageSnapshot(
        double CriticalRate, double CriticalMultiplier, double DirectHitRate, double DirectHitMultiplier,
        double DeterminationMultiplier, double RelativeDetermination);

    private DirectDamageSnapshot CaptureDirectDamageSnapshot(bool guaranteedHit, bool guaranteedCrit)
    {
        var (criticalRate, criticalMultiplier, directHitRate, directHitMultiplier, criticalBonus, directHitBonus) = CurrentHitRates();
        if (guaranteedHit || guaranteedCrit)
        {
            criticalRate = 1;
            criticalMultiplier *= GuaranteedRateMultiplier(criticalMultiplier, criticalBonus);
        }
        if (guaranteedHit)
        {
            directHitRate = 1;
            directHitMultiplier *= GuaranteedRateMultiplier(directHitMultiplier, directHitBonus);
        }

        var bonus = guaranteedHit ? _guaranteedDirectHitDeterminationBonus : 0;
        var determinationMultiplier = _determinationMultiplier + bonus;
        return new(criticalRate, criticalMultiplier, directHitRate, directHitMultiplier, determinationMultiplier,
            bonus == 0 ? 1 : determinationMultiplier / _determinationMultiplier);
    }

    private void DealDirectDamage(uint actionId, float potency, float multiplier, ulong targetObjectId, in DirectDamageSnapshot snapshot) =>
        DealDamage(actionId, potency, multiplier, isDot: false, snapshot.CriticalRate, snapshot.CriticalMultiplier,
            snapshot.DirectHitRate, snapshot.DirectHitMultiplier, snapshot.DeterminationMultiplier, targetObjectId,
            relativeDetermination: snapshot.RelativeDetermination);

    // 直伤传动作结算时的快照。DoT 使用施加时的发动率快照（`StatusRuntime`）及每跳当下的信念倍率。
    // 分成两个入口而不是加个 bool：读错来源是这一块最容易犯的错，而它不会抛，只会让数字悄悄变小。
    private void DealDamage(uint sourceId, float potency, float multiplier, bool isDot,
        double criticalRate, double criticalMultiplier, double directHitRate, double directHitMultiplier, double determinationMultiplier,
        ulong? targetObjectId = null, long? atMs = null, long? statusRemainingMs = null,
        double relativeDetermination = 1)
    {
        if (potency <= 0f)
            return;

        // 免疫窗口：这一发没有伤害事件，不是"伤害显示为 0"。所以暴击/直击节拍不推进、威力账不动、
        // 分表也不记——这些数的作用是"这个计划打出了多少"，而免疫窗口里的输入不产生任何输出。
        // 与"不可选中"是两个独立事实：这里能选中、能提交，只是白打。
        if ((_window & FightWindow.Invulnerable) != 0)
            return;

        // 零伤害机制模式：跳过暴击/直击累加器、信念属性倍率与伤害随机波动，
        // 仅以确定性 `基础威力 × 当前倍率` 记账，保证 FFLogs 影子替换仿真零方差可复现。
        if (Mode == SimulationMode.MechanicsOnly)
        {
            _damageHitIndex++;
            LastDamageWasCritical = false;
            LastDamageWasDirectHit = false;
            LastDamageAmount = 0;

            DamageEvents++;
            TotalPotency += potency;
            TotalWeightedPotency += potency * multiplier;
            TotalRatedPotency += potency * multiplier;
            if (InRecoveryWindow(_clock.ElapsedMs))
                PostResurrectionPotency += potency;
            if (PartySupportActive)
                PotencyInSupportWindow += potency;
            TotalAdjustedPotency += potency;
            if (isDot)
            {
                DotPotency += potency;
                WeightedDotPotency += potency * multiplier;
                _potencyByStatus[sourceId] = _potencyByStatus.GetValueOrDefault(sourceId) + potency;
            }
            else
            {
                DirectPotency += potency;
                WeightedDirectPotency += potency * multiplier;
                _potencyByAction[sourceId] = _potencyByAction.GetValueOrDefault(sourceId) + potency;
            }

            if (RecordDiagnostics)
            {
                if (_damageLog.Count >= MaxDamageLogEntries)
                    _damageLog.RemoveRange(0, MaxDamageLogEntries / 4);
                _damageLog.Add(new DiagnosticDamageEvent(
                    atMs ?? _clock.ElapsedMs,
                    sourceId,
                    targetObjectId ?? 0,
                    potency,
                    statusRemainingMs,
                    isDot));
            }

            return;
        }

        // 暴击/直击是每次伤害事件单独判定的（含 DoT 每跳、纷乱箭的每一段）。累加器节拍：
        // 发动率 25% 时序列是"否否否是"，50% 时是"否是否"，100% 时次次触发。
        // 必暴/必直（rate >= 1）直接判定成功，不推进常规累加器，避免清零普通技能攒下的进度。
        _damageHitIndex++;
        LastDamageWasCritical = criticalRate >= 1 || NextOutcome(ref _criticalAccumulator, criticalRate);
        LastDamageWasDirectHit = directHitRate >= 1 || NextOutcome(ref _directHitAccumulator, directHitRate);
        if (!isDot && LastDamageWasCritical)
            _lastActionDealtCriticalHit = true;

        var amount = potency * multiplier * (float)determinationMultiplier;
        var adjustedPotency = potency * relativeDetermination;
        // 速度强度只乘 DoT/HoT：直伤的速度收益已经以"GCD 更短、打更多发"的形式存在，不能再乘一次。
        if (isDot)
        {
            amount *= (float)_dotSpeedMultiplier;
            adjustedPotency *= _dotSpeedMultiplier;
        }
        if (LastDamageWasCritical)
        {
            amount *= (float)criticalMultiplier;
            adjustedPotency *= criticalMultiplier;
        }
        if (LastDamageWasDirectHit)
        {
            amount *= (float)directHitMultiplier;
            adjustedPotency *= directHitMultiplier;
        }

        var rounded = (long)MathF.Round(amount);
        if (rounded <= 0)
            rounded = 1;
        TotalDamageDealt += rounded;
        LastDamageAmount = rounded;

        // 期望伤害：同一份威力，但暴击/直击按这组发动率取期望，而不是按这一下的判定结果。
        // 判定出来的那两位（`NextOutcome`）只影响 `TotalDamageDealt` 与 `TotalAdjustedPotency`。
        var expected = (double)potency * multiplier * determinationMultiplier
                       * (1 + criticalRate * (criticalMultiplier - 1))
                       * (1 + directHitRate * (directHitMultiplier - 1));
        if (isDot)
            expected *= _dotSpeedMultiplier;
        TotalExpectedDamage += expected;

        DamageEvents++;
        TotalPotency += potency;
        // 计权威力包含期望发动率及必直的相对属性收益；基准信念和 DoT 速度计入期望伤害。
        TotalWeightedPotency += potency * multiplier;
        TotalRatedPotency += potency * multiplier
                             * (1 + criticalRate * (criticalMultiplier - 1))
                             * (1 + directHitRate * (directHitMultiplier - 1))
                             * relativeDetermination;
        if (InRecoveryWindow(_clock.ElapsedMs))
            PostResurrectionPotency += potency;
        if (PartySupportActive)
            PotencyInSupportWindow += potency;
        TotalAdjustedPotency += adjustedPotency;
        if (isDot)
        {
            DotPotency += potency;
            WeightedDotPotency += potency * multiplier;
            _potencyByStatus[sourceId] = _potencyByStatus.GetValueOrDefault(sourceId) + potency;
        }
        else
        {
            DirectPotency += potency;
            WeightedDirectPotency += potency * multiplier;
            _potencyByAction[sourceId] = _potencyByAction.GetValueOrDefault(sourceId) + potency;
        }

        // 记录直伤（动作 ID）与 DoT（状态 ID）诊断事件，供对账与覆盖率检查使用。
        if (RecordDiagnostics)
        {
            if (_damageLog.Count >= MaxDamageLogEntries)
                _damageLog.RemoveRange(0, MaxDamageLogEntries / 4);
            _damageLog.Add(new DiagnosticDamageEvent(
                atMs ?? _clock.ElapsedMs,
                sourceId,
                targetObjectId ?? 0,
                potency,
                statusRemainingMs,
                isDot));
        }
    }

    // AoE 溅射段：按圈内各存活敌对目标依次走完整 `DealDamage`，与主目标共用独立暴击/直击节拍。
    private void DealAoeSplash(uint actionId, float potency, int hits, ulong mainTargetObjectId, in SimulatedActionSpec spec,
        in DirectDamageSnapshot hitSnapshot)
    {
        var hasPrimary = !spec.AoeFromSelf;
        ulong? preferredPrimary = null;
        if (spec.AoeFromSelf && spec.AoeSecondaryPotencyMultiplier != 1f && _currentTarget.ObjectId is { } selected
            && TryGetEntity(selected, out var target) && IsAoeSplashTarget(spec, mainTargetObjectId, target.Snapshot))
            preferredPrimary = selected;

        for (var index = 0; index < _entityCount; index++)
        {
            var entity = _entities[index].Snapshot;
            if (!IsAoeSplashTarget(spec, mainTargetObjectId, entity))
                continue;

            var primary = !hasPrimary && (preferredPrimary == null || preferredPrimary == entity.ObjectId);
            hasPrimary |= primary;
            var splashPotency = primary ? potency : potency * spec.AoeSecondaryPotencyMultiplier;
            var multiplier = DamageMultiplierFor(entity.ObjectId);
            for (var hit = 0; hit < hits; hit++)
                DealDirectDamage(actionId, splashPotency, multiplier, entity.ObjectId, in hitSnapshot);
        }
    }

    // 累加器节拍：加一份发动率，满 1 触发并减 1。rate <= 0 直接返回 false 并清零累加器；
    // rate >= 1（必暴/必直）已由 DealDamage 提前短路，不经由此方法。
    private static bool NextOutcome(ref double accumulator, double rate)
    {
        if (rate <= 0)
        {
            accumulator = 0;
            return false;
        }

        accumulator += rate;
        if (accumulator < 1)
            return false;
        accumulator -= 1;
        return true;
    }

    private void ResetDamage()
    {
        TotalDamageDealt = 0;
        TotalPotency = 0;
        DirectPotency = 0;
        DotPotency = 0;
        TotalWeightedPotency = 0;
        TotalRatedPotency = 0;
        WeightedDirectPotency = 0;
        WeightedDotPotency = 0;
        TotalAdjustedPotency = 0;
        TotalExpectedDamage = 0;
        DamageEvents = 0;
        _damageLog.Clear();
        _potencyByAction.Clear();
        _potencyByStatus.Clear();
        LastDamageAmount = 0;
        LastDamageWasCritical = false;
        LastDamageWasDirectHit = false;
        _lastActionDealtCriticalHit = false;
        _damageHitIndex = 0;
        // 属性与命中率也是场景输入：Reset 之后回到裸装面板，场景要改就在 setup 里改。
        _combatStats = SimulatedCombatStats.Level100Base;
        _hitRates = SimulatedCombatStats.Level100Base.ToHitRates();
        _determinationMultiplier = 1.0;
        _guaranteedDirectHitDeterminationBonus = 0;
        _criticalAccumulator = 0;
        _directHitAccumulator = 0;
        MoveInterruptedCastCount = 0;
        UnforcedMoveInterruptedCastCount = 0;
        NextMoveInterruptIsEmergency = false;
        OutOfRangeFailureCount = 0;
        ResetPositionalStats();
    }
}

/// <summary>
/// 只读伤害诊断记录：直伤 `SourceId` 为动作 ID，DoT 为状态 ID（与日志侧 `1_000_000 + statusId` 的映射在 `FidelityMeasurement.DotStatusOf` 处理）。
/// </summary>
public readonly record struct DiagnosticDamageEvent(
    long AtMs,
    uint SourceId,
    ulong TargetObjectId,
    float Potency,
    long? StatusRemainingMs = null,
    bool IsDot = false);
