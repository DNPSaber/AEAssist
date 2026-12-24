namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>宿主发现的伤害机制；预计命中时刻使用战斗帧的单调时钟。</summary>
/// <param name="CasterObjectId">已识别的施法者；未知时为 0。</param>
/// <param name="EnemyActionId">已识别的敌方动作 ID；未知时为 0。</param>
/// <param name="ImpactAtMs">预计命中时刻；只有标记时由宿主按反应窗口估算。</param>
public readonly record struct MitigationRequest(ulong CasterObjectId, uint EnemyActionId, long ImpactAtMs)
{
    /// <summary>识别到的伤害标记；只有读条时为 <see cref="DamageMarkerKind.None"/>。</summary>
    public DamageMarkerKind MarkerKind { get; init; }

    /// <summary>标记附着的单位；只有读条或目标未知时为 0。</summary>
    public ulong MarkerTargetObjectId { get; init; }

    /// <summary>死刑明确指向的小队成员或玩家；未识别到独立伤害目标时为 0。</summary>
    public ulong TargetObjectId { get; init; }

    /// <summary>机制伤害属性；未从副本时间轴识别时为 <see cref="TimelineDamageType.Unknown"/>。</summary>
    public TimelineDamageType DamageType { get; init; }

    /// <summary>机制威胁等级；未从副本时间轴识别时为 null。</summary>
    public TimelineEventSeverity? Severity { get; init; }

    /// <summary>是否为连续多段伤害（如多段分摊）。</summary>
    public bool IsMultiHit { get; init; }

    /// <summary>宿主对本地玩家本次命中的伤害预测；无同动作基线或非本地目标时为 null。</summary>
    public IncomingDamageForecast? Forecast { get; init; }
}

/// <summary>
/// 宿主对本地玩家下一次命中伤害的预测：基线来自同动作历史实际受伤（按观测时减伤还原），
/// 再按当前覆盖到命中时刻的减伤与护盾折算；致死判定含 5% 伤害浮动余量。
/// </summary>
public readonly record struct IncomingDamageForecast(
    // 还原后的无减伤基准伤害（HP）。
    uint BaselineDamage,
    // 当前减伤下的预计伤害（HP）。
    uint PredictedDamage,
    // 当前 HP + 护盾可吸收量（HP）。
    uint EffectiveHp,
    // 基线样本数；0 表示没有可用基线。
    int Samples)
{
    private const double DamageVarianceSafety = 1.05d;

    /// <summary>是否有可用的同动作伤害基线。</summary>
    public bool HasBaseline => Samples > 0;

    /// <summary>按 5% 伤害浮动上限估算仍会死亡（不适用于只保不死、仍会掉血的技能）。</summary>
    public bool Lethal => HasBaseline && !PreventsDeath && PredictedDamage * DamageVarianceSafety >= EffectiveHp;

    /// <summary>预计剩余生命（HP + 护盾 − 预计伤害，钳位至 <c>int</c> 范围）；负值表示还差多少。</summary>
    public int MarginHp => (int)Math.Clamp((long)EffectiveHp - PredictedDamage, int.MinValue, int.MaxValue);

    /// <summary>命中时生效的总减伤比例（0–1，含玩家减伤与施法者伤害下降）。</summary>
    public float MitigationPercent { get; init; }

    /// <summary>命中时的护盾百分比（0–100）。</summary>
    public int ShieldPercent { get; init; }

    /// <summary>命中时处于“不会死亡”而非免疫伤害的状态（如死斗、行尸走肉）。</summary>
    public bool PreventsDeath { get; init; }
}

/// <summary>在线特效名单识别出的伤害标记。</summary>
public enum DamageMarkerKind : byte
{
    /// <summary>未识别到标记。</summary>
    None,
    /// <summary>普通分摊。</summary>
    Stack,
    /// <summary>连续分摊。</summary>
    MultiHitStack,
    /// <summary>分散伤害。</summary>
    Spread,
    /// <summary>坦克死刑。</summary>
    TankBuster
}

/// <summary>本次减伤使用的能力技与目标，动作键必须来自当前循环的目录。</summary>
public readonly record struct MitigationAction(ActionCatalogKey ActionKey, ActionTarget Target)
{
    /// <summary>动作确认后允许宿主为同一伤害机制继续求值，例如把准备好的个人盾转换成团盾。</summary>
    public bool IsPreparation { get; init; }
}

/// <summary>按伤害机制选择减伤能力技；返回 null 表示当前不出手。宿主可能在后续帧重新求值。</summary>
public delegate MitigationAction? MitigationCallback(ICombatFrame frame, ICallbackContext context, MitigationRequest request);
