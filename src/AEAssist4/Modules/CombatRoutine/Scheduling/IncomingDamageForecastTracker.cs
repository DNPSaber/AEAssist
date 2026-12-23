using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// 记录本地玩家受到的同动作实际伤害并预测下一次命中：先按观测时减伤还原无减伤基线，
// 命中前再乘当前覆盖到命中时刻的减伤与护盾，得到宿主侧“能不能活”的结论。
[Service]
public sealed class IncomingDamageForecastTracker(IMemApiEnemyActionEffects effects) : IDisposable
{
    private const int MaxBaselines = 256;
    private const int MaxDamagePerFrame = 64;
    private const int MaxSamplesPerAction = 32;
    private const float MinMitigationFactor = 0.05f;

    private readonly Dictionary<uint, Baseline> _baselines = new();
    private readonly record struct MitigationFactors(float All, float Physical, float Magical, bool Invulnerable, bool PreventsDeath);

    private uint _territoryId;
    private ulong _runtimeSessionId;
    private bool _started;
    private bool _failed;
    private bool _disposed;

    /// <summary>每帧排空伤害读数并维护动作基线；跨会话/切图会清空基线。</summary>
    internal void Observe(in CombatFrame frame)
    {
        if (_disposed || _failed)
            return;
        if (!_started)
        {
            var error = effects.StartDamageSampling();
            if (error is not null)
            {
                _failed = true;
                CoreLogger.Warning($"Incoming damage sampling unavailable: {error}");
                return;
            }
            _started = true;
        }

        if (frame.Header.RuntimeSessionId != _runtimeSessionId || frame.Header.TerritoryId != _territoryId)
        {
            _runtimeSessionId = frame.Header.RuntimeSessionId;
            _territoryId = frame.Header.TerritoryId;
            _baselines.Clear();
        }

        if (frame.Encounter is not { InCombat: true, IsPvp: false } || frame.Player.ObjectId == 0)
        {
            effects.DamageSamplingActive = false;
            // 脱战/换场景时丢弃未排空的旧样本，避免下一场战斗拿旧读数配新帧状态还原基线。
            while (effects.TryReadDamage(out _)) { }
            return;
        }

        effects.DamageSamplingActive = true;
        for (var i = 0; i < MaxDamagePerFrame && effects.TryReadDamage(out var damage); i++)
            ObserveDamage(in frame, damage);
    }

    /// <summary>帧未发布时停止伤害采样，避免无消费者的队列堆积。</summary>
    internal void Idle()
    {
        effects.DamageSamplingActive = false;
        while (effects.TryReadDamage(out _)) { }
    }

    /// <summary>按已有基线与当前减伤/护盾预测本次命中；无同动作基线时返回 null。</summary>
    internal IncomingDamageForecast? Predict(in CombatFrame frame, in MitigationRequest request)
    {
        if (request.EnemyActionId == 0 || !_baselines.TryGetValue(request.EnemyActionId, out var baseline) || baseline.Count == 0)
            return null;
        var player = frame.Player;
        if (player.ObjectId == 0 || player.CurrentHp is not { } currentHp || player.MaxHp is not (> 0 and var maxHp))
            return null;

        var remainingMs = Math.Max(0, request.ImpactAtMs - frame.Header.SampledAtMs);
        var mitigation = ActiveMitigation(in frame, player.ObjectId, request.CasterObjectId, remainingMs);
        var (baseDamage, factor) = request.DamageType switch
        {
            TimelineDamageType.Physical => (baseline.PhysicalAverage, mitigation.All * mitigation.Physical),
            TimelineDamageType.Magical => (baseline.MagicalAverage, mitigation.All * mitigation.Magical),
            _ => (baseline.AllAverage, mitigation.All)
        };
        var predicted = mitigation.Invulnerable ? 0u : (uint)Math.Max(0d, Math.Round(baseDamage * factor));
        var shieldPercent = Math.Clamp((int)(player.ShieldPercent ?? 0u), 0, 100);
        var effectiveHp = currentHp + (uint)Math.Round(maxHp * shieldPercent / 100.0, MidpointRounding.AwayFromZero);
        return new IncomingDamageForecast((uint)Math.Round(baseDamage), predicted, effectiveHp, baseline.Count)
        {
            MitigationPercent = mitigation.Invulnerable ? 1f : 1f - factor,
            ShieldPercent = shieldPercent,
            PreventsDeath = mitigation.PreventsDeath
        };
    }

    private void ObserveDamage(in CombatFrame frame, in EnemyActionDamage damage)
    {
        if (damage.ActionId == 0 || !IsHostileTarget(in frame, damage.SourceObjectId))
            return;
        var player = frame.Player;
        if (player.ObjectId == 0 || damage.TargetObjectId != player.ObjectId)
            return;
        // 阵亡帧可能已经清掉减伤状态；带盾受击的读数是扣盾后的 HP 伤害，二者都不能还原无减伤基线。
        if (player.IsDead == true || player.CurrentHp == 0 || damage.PreHitShieldPercent > 0)
            return;
        if (damage.Absorbed || damage.Blocked || damage.Parried || damage.Amount == 0)
            return;

        // 观测帧的减伤状态通常仍保留着，据此还原无减伤基准。
        var mitigation = ActiveMitigation(in frame, player.ObjectId, damage.SourceObjectId, 0);
        if (mitigation.Invulnerable || mitigation.PreventsDeath || mitigation.All < MinMitigationFactor)
            return;

        if (!_baselines.TryGetValue(damage.ActionId, out var baseline) && _baselines.Count >= MaxBaselines)
            return;
        if (baseline.Count >= MaxSamplesPerAction)
            baseline = baseline.Halved();
        var amount = (double)damage.Amount;
        baseline.All += amount / Math.Max(MinMitigationFactor, mitigation.All);
        baseline.Physical += amount / Math.Max(MinMitigationFactor, mitigation.All * mitigation.Physical);
        baseline.Magical += amount / Math.Max(MinMitigationFactor, mitigation.All * mitigation.Magical);
        baseline.Count++;
        _baselines[damage.ActionId] = baseline;
    }

    private static MitigationFactors ActiveMitigation(in CombatFrame frame, ulong playerId, ulong casterId, long untilMs)
    {
        var all = 1f;
        var physical = 1f;
        var magical = 1f;
        var invulnerable = false;
        var preventsDeath = false;
        var seenGroups = 0UL;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.StatusId == 0)
                continue;
            if (status.TargetObjectId == playerId)
            {
                if (!DefensiveMitigationTable.TryGetIncoming(status.StatusId, out var profile)
                    || !CoversImpact(status.RemainingMs, untilMs, profile.Persistent))
                    continue;
                if (profile.Group != 0)
                {
                    var bit = 1UL << (profile.Group - 1);
                    if ((seenGroups & bit) != 0)
                        continue;
                    seenGroups |= bit;
                }
                if (profile.Invulnerable)
                {
                    invulnerable = true;
                    continue;
                }
                if (profile.PreventsDeath)
                    preventsDeath = true;
                all *= 1f - profile.All;
                physical *= 1f - profile.Physical;
                magical *= 1f - profile.Magical;
            }
            else if (casterId != 0 && status.TargetObjectId == casterId
                && DefensiveMitigationTable.TryGetOutgoing(status.StatusId, out var debuff)
                && CoversImpact(status.RemainingMs, untilMs, persistent: false))
            {
                all *= 1f - debuff.All;
                physical *= 1f - debuff.Physical;
                magical *= 1f - debuff.Magical;
            }
        }
        return new(all, physical, magical, invulnerable, preventsDeath);
    }

    // 观测帧（untilMs == 0）按 FrameQuery.IsStatusActive 语义统计仍在列表里的状态（含 RemainingMs == 0）；
    // 预测时普通状态要求剩余时间严格大于到命中的间隔，常驻区域/引导光环以 0 表示持续生效。
    private static bool CoversImpact(long? remainingMs, long untilMs, bool persistent)
    {
        if (remainingMs is not { } remaining)
            return true;
        if (remaining < 0)
            return false;
        if (untilMs <= 0)
            return true;
        return remaining == 0 ? persistent : remaining > untilMs;
    }

    private static bool IsHostileTarget(in CombatFrame frame, ulong objectId)
    {
        if (objectId == 0)
            return false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == objectId)
                return entity.IsHostile == true;
        }
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_started)
            effects.StopDamageSampling();
        _started = false;
        _baselines.Clear();
    }

    // 单个动作的基准伤害累加器：分别按全减/物减/魔减三种假设还原，查询时按机制属性取用。
    private struct Baseline
    {
        public double All;
        public double Physical;
        public double Magical;
        public int Count;

        public readonly double AllAverage => All / Count;
        public readonly double PhysicalAverage => Physical / Count;
        public readonly double MagicalAverage => Magical / Count;

        public readonly Baseline Halved() => new()
        {
            All = All * 0.5,
            Physical = Physical * 0.5,
            Magical = Magical * 0.5,
            Count = Count / 2
        };
    }
}
