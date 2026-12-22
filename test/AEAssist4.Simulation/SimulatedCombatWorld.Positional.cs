using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Simulation;

// 近战身位结算与真北统计：`SimulatedCombatWorld` 的这一部分。
// 默认关闭（`EnforcePositionals = false`），保持既有模拟测试与木桩基准口径完全不变；
// 开启后，对有身位要求的非全向目标战技按几何扇区与真北状态结算真实威力惩罚与命中率。
public sealed partial class SimulatedCombatWorld
{
    private const float QuarterPi = MathF.PI * 0.25f;
    private const float ThreeQuarterPi = MathF.PI * 0.75f;

    private bool _trueNorthWindowActive;
    private bool _trueNorthSavedAny;

    /// <summary>
    /// 是否在伤害结算时启用近战身位判定与威力扣减。
    /// 默认 <c>false</c>（兼容既有全部无身位木桩测试）；设为 <c>true</c> 时依据玩家与目标几何扇区及真北状态结算。
    /// </summary>
    public bool EnforcePositionals { get; set; }

    /// <summary>本场已结算的身位技能总次数（仅统计对非全向目标的身位技能）。</summary>
    public int PositionalAttempts { get; private set; }

    /// <summary>本场命中身位（含真北保底）的次数。</summary>
    public int PositionalHits { get; private set; }

    /// <summary>本场未命中身位且无真北保底的次数。</summary>
    public int PositionalMisses { get; private set; }

    /// <summary>本场原本位于错误扇区、仅凭真北救回身位的次数。</summary>
    public int PositionalTrueNorthSaves { get; private set; }

    /// <summary>本场成功施放真北的次数。</summary>
    public int TrueNorthCasts { get; private set; }

    /// <summary>本场真北在到期、被刷新或玩家死亡前未救回任何一次身位的浪费次数。</summary>
    public int TrueNorthWastedCasts { get; private set; }

    /// <summary>本场因未命中身位累计损失的原始威力（未乘增伤与暴直倍率）。</summary>
    public double PositionalPenaltyPotency { get; private set; }

    /// <summary>身位命中率（无身位出手时返回 1.0）。</summary>
    public double PositionalHitRate => PositionalAttempts > 0 ? (double)PositionalHits / PositionalAttempts : 1.0;

    /// <summary>
    /// 计算玩家相对目标朝向所在的 FF14 身位扇区：
    /// 正面 `[0°, 45°]` → <see cref="JobActionPositional.Front"/>，
    /// 背面 `[135°, 180°]` → <see cref="JobActionPositional.Rear"/>，
    /// 侧面 `(45°, 135°)` → <see cref="JobActionPositional.Flank"/>；
    /// 坐标重合或含非有限值时返回 <see cref="JobActionPositional.None"/>。
    /// </summary>
    public static byte EvaluateSector(Vector3 playerPosition, Vector3 targetPosition, float targetFacingRadians)
    {
        if (!Geometry.TryBearing(targetPosition, playerPosition, out var bearingFromTarget)
            || !Geometry.TryShortestTurn(targetFacingRadians, bearingFromTarget, out var delta))
        {
            return JobActionPositional.None;
        }

        var absDelta = MathF.Abs(delta);
        if (absDelta >= ThreeQuarterPi)
            return JobActionPositional.Rear;
        if (absDelta <= QuarterPi)
            return JobActionPositional.Front;
        return JobActionPositional.Flank;
    }

    /// <summary>原地更新指定实体的面向弧度（不改写其余字段、不触发读条差分事件）；未找到目标实体时返回 <c>false</c>。</summary>
    public bool TrySetEntityFacing(ulong objectId, float facingRadians)
    {
        if (!float.IsFinite(facingRadians))
            throw new ArgumentOutOfRangeException(nameof(facingRadians), "facingRadians must be finite.");

        var index = IndexOfEntity(objectId);
        if (index < 0)
            return false;

        var entity = _entities[index];
        if (entity.Snapshot.FacingRadians is { } existing && MathF.Abs(existing - facingRadians) < 1e-4f)
            return true;

        _entities[index] = entity with { Snapshot = entity.Snapshot with { FacingRadians = facingRadians } };
        return true;
    }

    internal ReadOnlySpan<StatusSnapshot> Statuses =>
        _sourceLost ? ReadOnlySpan<StatusSnapshot>.Empty : _statuses.AsSpan(0, _statusCount);

    /// <summary>查询玩家当前是否挂载指定状态（来源不限；失联时返回 false）。</summary>
    public bool HasPlayerStatus(uint statusId)
    {
        if (_sourceLost)
            return false;

        var playerId = _player.ObjectId;
        for (var i = 0; i < _statusCount; i++)
        {
            ref readonly var st = ref _statuses[i];
            if (st.TargetObjectId == playerId && st.StatusId == statusId)
                return true;
        }

        return false;
    }

    private float ApplyPositionalEvaluation(uint actionId, ulong targetObjectId, float potency)
    {
        if (!EnforcePositionals)
            return potency;

        if (actionId == JobActionPositional.TrueNorthActionId)
        {
            TrueNorthCasts++;
            return potency;
        }

        var required = JobActionPositional.Of(actionId);
        if (required is not (JobActionPositional.Rear or JobActionPositional.Flank))
            return potency;

        if (IsTargetInvulnerable
            || !TryReadLiveEntity(targetObjectId, out var target)
            || target.IsOmnidirectional == true
            || target.PositionYalms is not { } targetPosition
            || target.FacingRadians is not { } targetFacing)
        {
            return potency;
        }

        PositionalAttempts++;

        var currentSector = EvaluateSector(_player.PositionYalms, targetPosition, targetFacing);
        if (currentSector == required)
        {
            PositionalHits++;
            return potency;
        }

        if (OwnsStatus(JobActionPositional.TrueNorthStatusId))
        {
            PositionalHits++;
            PositionalTrueNorthSaves++;
            _trueNorthSavedAny = true;
            return potency;
        }

        PositionalMisses++;
        var penalty = JobActionPositional.MissedPotencyPenalty(actionId);
        if (penalty > 0f)
        {
            var deducted = MathF.Min(potency, penalty);
            PositionalPenaltyPotency += deducted;
            return potency - deducted;
        }

        return potency;
    }

    private void OnPlayerStatusAppliedForPositional(uint statusId)
    {
        if (!EnforcePositionals || statusId != JobActionPositional.TrueNorthStatusId)
            return;

        // 上一层真北尚未救回任何身位即被新真北覆盖，记一次浪费。
        if (_trueNorthWindowActive && !_trueNorthSavedAny)
            TrueNorthWastedCasts++;

        _trueNorthWindowActive = true;
        _trueNorthSavedAny = false;
    }

    private void OnPlayerStatusRemovedForPositional(uint statusId)
    {
        if (!EnforcePositionals || statusId != JobActionPositional.TrueNorthStatusId)
            return;

        if (_trueNorthWindowActive && !_trueNorthSavedAny)
            TrueNorthWastedCasts++;

        _trueNorthWindowActive = false;
        _trueNorthSavedAny = false;
    }

    private void ResetPositionalStats()
    {
        PositionalAttempts = 0;
        PositionalHits = 0;
        PositionalMisses = 0;
        PositionalTrueNorthSaves = 0;
        TrueNorthCasts = 0;
        TrueNorthWastedCasts = 0;
        PositionalPenaltyPotency = 0;
        _trueNorthWindowActive = false;
        _trueNorthSavedAny = false;
    }
}
