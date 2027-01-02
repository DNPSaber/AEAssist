using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

/// <summary>单帧排除/阻挡/定向格挡集合刷新结果。</summary>
internal readonly record struct TargetExclusionRefreshResult(
    bool ExclusionsChanged,
    bool BlockedChanged,
    bool ParriedChanged);

/// <summary>
/// 选敌排除集状态：集中管理不可选、禁伤、提权、临时阻挡与定向格挡集合，
/// 在每帧 Stage 1 无条件刷新或清空，永不被 KeepCurrentTarget 或节流早退跳过。
/// </summary>
internal sealed class TargetExclusionState
{
    private const float DefaultDirectionalParryHalfAngleRad = MathF.PI * 0.25f;

    private readonly HashSet<ulong> _statusGateBypassBuffer = new(8);
    private HashSet<ulong> _excludedTargets = [];
    private HashSet<ulong> _nextExcludedTargets = [];
    private HashSet<ulong> _damageExcludedTargets = [];
    private HashSet<ulong> _nextDamageExcludedTargets = [];
    private HashSet<ulong> _preferredTargets = new(8);
    private HashSet<ulong> _nextPreferredTargets = new(8);
    private HashSet<ulong> _blockedTargets = new(16);
    private HashSet<ulong> _nextBlockedTargets = new(16);
    private HashSet<ulong> _parriedTargets = new(8);
    private HashSet<ulong> _nextParriedTargets = new(8);

    /// <summary>当帧排除的硬目标集合。</summary>
    public IReadOnlySet<ulong> ExcludedTargets => _excludedTargets;

    /// <summary>当帧状态提权目标集合。</summary>
    public IReadOnlySet<ulong> PreferredTargets => _preferredTargets;

    /// <summary>当帧临时阻挡（无敌或视线遮挡）目标集合。</summary>
    public IReadOnlySet<ulong> BlockedTargets => _blockedTargets;

    /// <summary>当帧定向格挡扇区覆盖的目标集合。</summary>
    public IReadOnlySet<ulong> ParriedTargets => _parriedTargets;

    /// <summary>是否存在生效中的定向格挡目标。</summary>
    public bool HasParriedTargets => _parriedTargets.Count > 0;

    /// <summary>清空全部集合（停用、切图或倒计时阶段调用）。</summary>
    public void ClearAll()
    {
        _excludedTargets.Clear();
        _damageExcludedTargets.Clear();
        _preferredTargets.Clear();
        _blockedTargets.Clear();
        _parriedTargets.Clear();
    }

    /// <summary>判定指定实体是否被禁伤（用于副目标 DoT / AoE 过滤）。</summary>
    public bool IsDamageExcluded(in CombatFrame frame, in EntitySnapshot entity, EnemyTargetRanker ranker)
    {
        var id = entity.ObjectId;
        if (id == 0UL || id == frame.Player.ObjectId || entity.IsInvincible || entity.IsHostile != true)
            return false;
        if (_damageExcludedTargets.Contains(id))
            return true;
        return !ranker.IsAllowedByDuty(in frame, id);
    }

    /// <summary>刷新排除、提权、临时阻挡与定向格挡集合。</summary>
    public TargetExclusionRefreshResult Refresh(
        in CombatFrame frame,
        TargetSelectorSettings settings,
        EnemyTargetRanker ranker,
        StatusDamageGate? statusDamageGate,
        MechanicsWorldHintsChannel? mechanicsHints,
        IMechanicPriorityTargetSource? priorityTargetSource,
        ReadOnlySpan<CombatHintSpec> directionalParries,
        long now)
    {
        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;
        var exclusionsChanged = false;
        _nextBlockedTargets.Clear();

        if (inCombat || HasHostileOrInvincibleEntity(frame.Entities.Span))
        {
            exclusionsChanged = RefreshExcludedTargets(
                in frame,
                settings,
                ranker,
                statusDamageGate,
                mechanicsHints,
                priorityTargetSource);
        }
        else if (_excludedTargets.Count > 0 || _preferredTargets.Count > 0 || _damageExcludedTargets.Count > 0)
        {
            _excludedTargets.Clear();
            _damageExcludedTargets.Clear();
            _preferredTargets.Clear();
            exclusionsChanged = true;
        }

        var blockedChanged = RefreshBlockedTargets(in frame, now);
        var parriedChanged = RefreshParriedTargets(in frame, directionalParries);
        return new TargetExclusionRefreshResult(exclusionsChanged, blockedChanged, parriedChanged);
    }

    /// <summary>判定玩家是否处于目标的定向格挡扇区内。</summary>
    public static bool IsBlockedByDirectionalParry(
        in CombatFrame frame,
        in EntitySnapshot enemy,
        ReadOnlySpan<CombatHintSpec> directionalParries)
    {
        if (directionalParries.IsEmpty || frame.Player.PositionYalms is not { } playerPos || !Geometry.IsFinite(playerPos))
            return false;

        for (var i = 0; i < directionalParries.Length; i++)
        {
            ref readonly var parry = ref directionalParries[i];
            if (parry.Kind != CombatHintKind.DirectionalParry || parry.SourceEntityId != enemy.ObjectId)
                continue;

            if (IsPlayerInsideDirectionalParryArc(in enemy, playerPos, in parry))
                return true;
        }

        return false;
    }

    private bool RefreshExcludedTargets(
        in CombatFrame frame,
        TargetSelectorSettings settings,
        EnemyTargetRanker ranker,
        StatusDamageGate? statusDamageGate,
        MechanicsWorldHintsChannel? mechanicsHints,
        IMechanicPriorityTargetSource? priorityTargetSource)
    {
        _nextExcludedTargets.Clear();
        _nextDamageExcludedTargets.Clear();
        _nextPreferredTargets.Clear();

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsInvincible)
                _nextBlockedTargets.Add(entity.ObjectId);
            if (entity.CurrentHp == 1)
            {
                _nextExcludedTargets.Add(entity.ObjectId);
                _nextDamageExcludedTargets.Add(entity.ObjectId);
            }
            else if (settings.ExcludeIgnoreMarkedTargets && entity.HasIgnoreMarker
                || settings.ExcludeTrainingDummies && entity.IsDummy == true)
            {
                _nextExcludedTargets.Add(entity.ObjectId);
            }
        }

        if (statusDamageGate is not null)
        {
            _statusGateBypassBuffer.Clear();
            statusDamageGate.CollectTargetGates(frame, _statusGateBypassBuffer, _nextPreferredTargets);
            foreach (var candidateId in _statusGateBypassBuffer)
            {
                if (TargetSelection.TryFindEntity(frame, candidateId, out var candidateEntity)
                    && ranker.ShouldBypassStatusDamageGate(in frame, in candidateEntity))
                {
                    continue;
                }
                _nextExcludedTargets.Add(candidateId);
                _nextDamageExcludedTargets.Add(candidateId);
            }
        }

        if (mechanicsHints is { IsMechanicsSolverActive: true })
            CollectMechanicsForbiddenTargets(in frame, mechanicsHints.ForbidAllTargets, mechanicsHints.LatestForbiddenTargets);

        var activePrioritySource = priorityTargetSource ?? ((object?)mechanicsHints as IMechanicPriorityTargetSource);
        if (activePrioritySource is not null)
            CollectMechanicsForbiddenTargets(in frame, activePrioritySource.ForbidAllTargets, activePrioritySource.ForbiddenTargets);

        if (_nextPreferredTargets.Count > 0 && _nextExcludedTargets.Count > 0)
        {
            foreach (var excludedId in _nextExcludedTargets)
                _nextPreferredTargets.Remove(excludedId);
        }

        var excludedChanged = !_excludedTargets.SetEquals(_nextExcludedTargets);
        if (excludedChanged)
            (_excludedTargets, _nextExcludedTargets) = (_nextExcludedTargets, _excludedTargets);

        if (!_damageExcludedTargets.SetEquals(_nextDamageExcludedTargets))
            (_damageExcludedTargets, _nextDamageExcludedTargets) = (_nextDamageExcludedTargets, _damageExcludedTargets);

        var preferredChanged = !_preferredTargets.SetEquals(_nextPreferredTargets);
        if (preferredChanged)
            (_preferredTargets, _nextPreferredTargets) = (_nextPreferredTargets, _preferredTargets);

        return excludedChanged || preferredChanged;
    }

    private void CollectMechanicsForbiddenTargets(
        in CombatFrame frame,
        bool forbidAll,
        ReadOnlySpan<PriorityTargetSpec> forbidden)
    {
        var entities = frame.Entities.Span;
        if (forbidAll)
        {
            for (var i = 0; i < entities.Length; i++)
            {
                ref readonly var entity = ref entities[i];
                if (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true)
                {
                    _nextExcludedTargets.Add(entity.ObjectId);
                    _nextDamageExcludedTargets.Add(entity.ObjectId);
                }
            }
            return;
        }

        for (var f = 0; f < forbidden.Length; f++)
        {
            ref readonly var spec = ref forbidden[f];
            if (spec.EntityId != 0UL)
            {
                _nextExcludedTargets.Add(spec.EntityId);
                _nextDamageExcludedTargets.Add(spec.EntityId);
            }
            else if (spec.DataId != 0u)
            {
                for (var i = 0; i < entities.Length; i++)
                {
                    ref readonly var entity = ref entities[i];
                    if (entity.DataId == spec.DataId)
                    {
                        _nextExcludedTargets.Add(entity.ObjectId);
                        _nextDamageExcludedTargets.Add(entity.ObjectId);
                    }
                }
            }
        }
    }

    private bool RefreshBlockedTargets(in CombatFrame frame, long now)
    {
        foreach (ref readonly var entry in frame.BlockedTargets.Span)
        {
            if (entry.ExpiresAtMs > now)
                _nextBlockedTargets.Add(entry.ObjectId);
        }

        if (_blockedTargets.SetEquals(_nextBlockedTargets))
            return false;

        (_blockedTargets, _nextBlockedTargets) = (_nextBlockedTargets, _blockedTargets);
        return true;
    }

    private bool RefreshParriedTargets(in CombatFrame frame, ReadOnlySpan<CombatHintSpec> directionalParries)
    {
        _nextParriedTargets.Clear();
        if (!directionalParries.IsEmpty && frame.Player.PositionYalms is { } playerPos && Geometry.IsFinite(playerPos))
        {
            for (var p = 0; p < directionalParries.Length; p++)
            {
                ref readonly var parry = ref directionalParries[p];
                if (parry.Kind != CombatHintKind.DirectionalParry || parry.SourceEntityId == 0UL)
                    continue;

                if (TargetSelection.TryFindEntity(frame, parry.SourceEntityId, out var enemy)
                    && IsPlayerInsideDirectionalParryArc(in enemy, playerPos, in parry))
                {
                    _nextParriedTargets.Add(parry.SourceEntityId);
                }
            }
        }

        if (_parriedTargets.SetEquals(_nextParriedTargets))
            return false;

        (_parriedTargets, _nextParriedTargets) = (_nextParriedTargets, _parriedTargets);
        return true;
    }

    private static bool IsPlayerInsideDirectionalParryArc(
        in EntitySnapshot enemy,
        System.Numerics.Vector3 playerPos,
        in CombatHintSpec parry)
    {
        if (enemy.PositionYalms is not { } enemyPos || !Geometry.IsFinite(enemyPos))
            return false;

        var shieldDir = float.IsFinite(parry.DirectionRad)
            ? parry.DirectionRad
            : (enemy.FacingRadians ?? float.NaN);
        if (!float.IsFinite(shieldDir))
            return false;

        var halfAngle = float.IsFinite(parry.ArcHalfAngleRad) && parry.ArcHalfAngleRad > 0f
            ? parry.ArcHalfAngleRad
            : DefaultDirectionalParryHalfAngleRad;

        if (!Geometry.TryBearing(enemyPos, playerPos, out var bearing)
            || !Geometry.TryShortestTurn(shieldDir, bearing, out var offset))
        {
            return false;
        }

        return MathF.Abs(offset) <= halfAngle;
    }

    private static bool HasHostileOrInvincibleEntity(ReadOnlySpan<EntitySnapshot> entities)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true || entity.IsInvincible)
                return true;
        }
        return false;
    }
}
