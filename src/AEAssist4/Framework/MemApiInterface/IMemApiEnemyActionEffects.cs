namespace AEAssist4.Framework.MemApi;

/// <summary>供AoE采集使用的有界动作效果来源。</summary>
public interface IMemApiEnemyActionEffects
{
    /// <summary>是否复制动作效果；只有已验证的小队战斗帧才启用。</summary>
    bool CaptureActive { set; }

    /// <summary>启动采样；成功返回 null，接口不可用时返回原因。</summary>
    string? Start();

    /// <summary>停止采样、释放监听并清空剩余数据。</summary>
    void Stop();

    /// <summary>读取下一笔至少包含四个伤害目标的动作效果；队列为空时返回 false。</summary>
    bool TryRead(out EnemyActionEffect effect);

    /// <summary>启动伤害数值采样（与 AoE 名单采样互相独立）；成功返回 null，接口不可用时返回原因。</summary>
    string? StartDamageSampling();

    /// <summary>停止伤害数值采样并清空剩余数据。</summary>
    void StopDamageSampling();

    /// <summary>是否把动作结算中对本地玩家的伤害读数写入队列；只有已验证的 PvE 战斗帧才启用。</summary>
    bool DamageSamplingActive { set; }

    /// <summary>读取下一笔对本地玩家的伤害读数；队列为空时返回 false。</summary>
    bool TryReadDamage(out EnemyActionDamage damage);
}

/// <summary>单次动作结算的来源、时刻和收到伤害的目标。尚未判定来源敌我。</summary>
public readonly record struct EnemyActionEffect(ulong SourceObjectId, uint ActionId, long ReceivedAtMs, ReadOnlyMemory<ulong> DamagedTargets);

/// <summary>
/// 单次动作结算对本地玩家的伤害读数（不区分来源敌我）：Amount 为扣盾后的 HP 伤害，
/// 被吸收/格挡/招架时不得作为基线样本；PreHitShieldPercent 是结算前的护盾百分比。
/// </summary>
public readonly record struct EnemyActionDamage(
    ulong SourceObjectId, uint ActionId, long ReceivedAtMs, ulong TargetObjectId,
    uint Amount, bool Absorbed, bool Blocked, bool Parried, byte PreHitShieldPercent);
