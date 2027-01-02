using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>防击退与击退预定位统一仲裁建议模式。</summary>
public enum KnockbackArbitrationMode : byte
{
    /// <summary>无活跃击退威胁。</summary>
    None = 0,
    /// <summary>已真实观测到覆盖结算的防击退免疫 Buff，原地保持输出并抑制击退逆像拉离。</summary>
    AlreadyImmuneStay = 1,
    /// <summary>Plan A：排程防击退技能并在安全确认窗内保持输出（抑制击退逆像拉离）。</summary>
    PlanA_UseAntiKnockback = 2,
    /// <summary>Plan A 超时回退：距击退不足回退阈值（默认 1.2s）且仍未观测到免疫 Buff，立即回退至击退预定位保命。</summary>
    PlanA_FallbackPrePosition = 3,
    /// <summary>Plan B：主动顺势吃击退（如直接顺推到 Boss 脚下或下一安全区），保留防击退冷却并减少跑动。</summary>
    PlanB_RideKnockback = 4,
    /// <summary>Plan B 强制预定位：无可用防击退或击退不可免疫，必须按逆像安全域预定位。</summary>
    PlanB_PrePositionMandatory = 5
}

/// <summary>统一防击退仲裁器输入快照（纯值类型、零堆分配）。</summary>
public readonly struct KnockbackArbitrationInput
{
    /// <summary>默认 Plan A 回退至避险的安全倒计时阈值（秒）。</summary>
    public const float DefaultFallbackThresholdSec = 1.2f;
    /// <summary>默认防击退冷却机会成本折算（yalms 等效，避免无净收益时白白交出长冷却防击退）。</summary>
    public const float DefaultAntiKbOpportunityCostYalms = 1.5f;

    /// <summary>待仲裁的击退解析逆像描述。</summary>
    public KnockbackPreImage Knockback { get; init; }
    /// <summary>玩家当前世界坐标 XZ。</summary>
    public Vector2 PlayerPositionXZ { get; init; }
    /// <summary>玩家当前有效移速（yalms/s）。</summary>
    public float PlayerMoveSpeedYps { get; init; }
    /// <summary>当前有效 GCD 时长（秒）。</summary>
    public float EffectiveGcdSec { get; init; }
    /// <summary>当前逻辑时刻（秒）。</summary>
    public float NowSec { get; init; }

    /// <summary>是否已真实观测到防击退免疫 Buff 上身。</summary>
    public bool HasObservedImmunityBuff { get; init; }
    /// <summary>已观测到的防击退免疫剩余秒数。</summary>
    public float ObservedImmunityRemainingSec { get; init; }
    /// <summary>防击退技能（亲疏自行/沉稳咏唱等）当前是否就绪可用。</summary>
    public bool IsAntiKnockbackSkillReady { get; init; }
    /// <summary>宿主或排程器是否已为本击退排程防击退计划。</summary>
    public bool IsAntiKnockbackScheduled { get; init; }

    /// <summary>玩家是否处于硬读条状态。</summary>
    public bool IsCasting { get; init; }
    /// <summary>剩余读条秒数。</summary>
    public float RemainingCastSec { get; init; }

    /// <summary>可选连续战斗输出价值场（提供 Boss 坐标、近战攻击环与增益锚点）。</summary>
    public CombatValueField CombatValue { get; init; }

    /// <summary>是否存在已知的下一阶段安全区目标（用于评估 Plan B 顺推收益）。</summary>
    public bool HasNextSafeZoneTarget { get; init; }
    /// <summary>下一阶段安全区中心坐标 XZ。</summary>
    public Vector2 NextSafeZoneCenterXZ { get; init; }
    /// <summary>下一阶段安全区半径（yalms）。</summary>
    public float NextSafeZoneRadiusYalms { get; init; }

    /// <summary>安全边距（yalms；&lt;= 0 时取默认 0.25y）。</summary>
    public float SafetyMarginYalms { get; init; }
    /// <summary>Plan A 未见免疫 Buff 时的强制回退倒计时阈值（秒；&lt;= 0 时取默认 1.2s）。</summary>
    public float FallbackThresholdSec { get; init; }
    /// <summary>免疫覆写与网络延迟缓冲（秒；&lt;= 0 时取默认 0.30s）。</summary>
    public float LatencyBufferSec { get; init; }
    /// <summary>防击退冷却机会成本折算（yalms 等效；&lt; 0 时取默认 1.5y）。</summary>
    public float AntiKbCooldownOpportunityCostYalms { get; init; }
}

/// <summary>统一防击退仲裁方案输出（纯值类型、零堆分配）：包含建议模式、双方案详评与净收益量化。</summary>
public readonly struct KnockbackArbitrationPlan
{
    /// <summary>最终仲裁建议模式。</summary>
    public KnockbackArbitrationMode Mode { get; init; }
    /// <summary>防击退免疫状态评估结果。</summary>
    public KnockbackImmunityState ImmunityState { get; init; }
    /// <summary>距击退结算的剩余秒数。</summary>
    public float TimeToImpactSec { get; init; }

    /// <summary>是否建议排程或立即施放防击退技能（Plan A）。</summary>
    public bool ShouldRequestAntiKnockback { get; init; }
    /// <summary>是否应抑制将击退逆像注入避险求解器（避免防击退就绪或已生效时提前拉离 Boss）。</summary>
    public bool SuppressKnockbackPreImage { get; init; }
    /// <summary>是否必须立即回退至击退预定位避险（如倒计时不足 1.2s 未见免疫 Buff 或击退不可免疫）。</summary>
    public bool ShouldFallbackToAvoidance { get; init; }

    /// <summary>Plan A（防击退留场）是否可行。</summary>
    public bool PlanAFeasible { get; init; }
    /// <summary>Plan A 建议站位坐标 XZ。</summary>
    public Vector2 PlanAPositionXZ { get; init; }
    /// <summary>Plan A 所需总移动距离（含结算后前往下一安全区/近战环的步行距离，yalms）。</summary>
    public float PlanAMoveDistanceYalms { get; init; }
    /// <summary>Plan A 预计损失的 GCD 当量。</summary>
    public float PlanALostGcds { get; init; }
    /// <summary>Plan A 综合代价（越低越优）。</summary>
    public float PlanATotalCost { get; init; }

    /// <summary>Plan B（走位预定位或顺势吃击退）是否可行。</summary>
    public bool PlanBFeasible { get; init; }
    /// <summary>Plan B 建议起跳坐标 XZ。</summary>
    public Vector2 PlanBLaunchPositionXZ { get; init; }
    /// <summary>Plan B 预测击退落点坐标 XZ。</summary>
    public Vector2 PlanBLandingPositionXZ { get; init; }
    /// <summary>Plan B 预测落点安全性。</summary>
    public KnockbackLandingSafety PlanBLandingSafety { get; init; }
    /// <summary>Plan B 起跳前预定位移动距离（yalms）。</summary>
    public float PlanBPreMoveDistanceYalms { get; init; }
    /// <summary>Plan B 落地后返回攻击环或进入下一安全区的恢复移动距离（yalms）。</summary>
    public float PlanBPostRecoveryMoveYalms { get; init; }
    /// <summary>Plan B 累计总移动距离（预定位 + 落地恢复，yalms）。</summary>
    public float PlanBTotalMoveDistanceYalms { get; init; }
    /// <summary>Plan B 预计损失的 GCD 当量。</summary>
    public float PlanBLostGcds { get; init; }
    /// <summary>Plan B 综合代价（越低越优）。</summary>
    public float PlanBTotalCost { get; init; }
    /// <summary>Plan B 落点是否直接落入攻击环或下一安全区（顺推直达）。</summary>
    public bool PlanBLandsInTargetOrNextSafeZone { get; init; }

    /// <summary>所选方案相对备选方案净节省的移动距离（yalms，>= 0）。</summary>
    public float NetSavedMoveDistanceYalms { get; init; }
    /// <summary>所选方案相对备选方案净保住的 GCD 当量（>= 0）。</summary>
    public float NetSavedGcds { get; init; }
    /// <summary>Plan A 相对 Plan B 的净收益分（&gt; 0 偏好 Plan A，&lt; 0 偏好 Plan B）。</summary>
    public float PlanANetBenefitScore { get; init; }

    /// <summary>当模式为 <see cref="KnockbackArbitrationMode.PlanA_UseAntiKnockback"/> 时由仲裁器给出的防击退施放时间窗；其他模式为默认值（未激活）。</summary>
    public AntiKnockbackWindow AntiKnockbackWindow { get; init; }
}
