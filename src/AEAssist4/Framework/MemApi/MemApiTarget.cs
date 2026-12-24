using System.Numerics;
using System.Text.RegularExpressions;
using AEAssist4.Framework.Di;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.MemApi;

// 目标信息 MemApi 适配器。
[Service(typeof(IMemApiTarget))]
public sealed class MemApiTarget : IMemApiTarget
{
    // 热分裂弹仅允许敌对目标。只查询目标兼容性，不检查复唱或请求施放。
    public const uint HostileTargetProbeActionId = 7411;

    private readonly ITargetManager _targetManager;
    private readonly IObjectTable _objectTable;
    private readonly ITargetFacts _facts;
    private readonly IMemApiCombat _combat;

    public MemApiTarget(ITargetManager targetManager, IObjectTable objectTable, ITargetFacts facts, IMemApiCombat combat)
    {
        _targetManager = targetManager;
        _objectTable = objectTable;
        _facts = facts;
        _combat = combat;
    }

    public void SetTarget(IGameObject? target) =>
        _targetManager.Target = target;

    public void ClearTarget() =>
        _targetManager.Target = null;

    public ulong? FocusTargetObjectId =>
        _targetManager.FocusTarget is { EntityId: > 0 and var id } ? id : null;

    public ulong? MouseOverTargetObjectId =>
        _targetManager.MouseOverTarget is { EntityId: > 0 and var id } ? id : null;

    public bool TryClearTarget(ulong objectId, uint dataId)
    {
        if (_targetManager.Target is not { } current || current.EntityId != objectId || current.BaseId != dataId)
            return false;

        ClearTarget();
        return _targetManager.Target is null;
    }

    public bool TrySetHostileTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId) =>
        TrySetBattleNpcTarget(objectId, dataId, expectedCurrentTargetId, requireHostile: true);

    public bool CanAttackBattleNpc(IGameObject target) =>
        target is IBattleChara { ObjectKind: ObjectKind.BattleNpc }
        && _facts.TryCanUseActionOn(target, HostileTargetProbeActionId) == true;

    public bool CanAttackPlayer(IGameObject target) =>
        target is IPlayerCharacter { ObjectKind: ObjectKind.Pc }
        && _facts.TryCanUseActionOn(target, HostileTargetProbeActionId) == true;

    public bool CanAttackUnflaggedBattleNpc(ulong objectId, uint dataId) =>
        FindTargetableBattleNpc(objectId, dataId) is { } candidate
        && (candidate.StatusFlags & StatusFlags.Hostile) == 0 && CanAttackBattleNpc(candidate);

    public bool TrySetMechanicTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId) =>
        TrySetBattleNpcTarget(objectId, dataId, expectedCurrentTargetId, requireHostile: false);

    public bool TryRestoreTarget(ulong objectId, ulong? expectedCurrentTargetId)
    {
        if (expectedCurrentTargetId is { } expected)
        {
            if (_targetManager.Target is not { } current
                || (current.GameObjectId != expected && current.EntityId != expected))
            {
                return false;
            }
        }

        if (objectId == 0UL)
        {
            ClearTarget();
            return _targetManager.Target is null;
        }

        var candidate = _objectTable.SearchById(objectId)
            ?? (objectId <= uint.MaxValue ? _objectTable.SearchByEntityId((uint)objectId) : null);
        if (candidate is null || !candidate.IsTargetable)
            return false;

        SetTarget(candidate);
        return _targetManager.Target is { } actual
            && (actual.GameObjectId == objectId || actual.EntityId == objectId);
    }

    private bool TrySetBattleNpcTarget(ulong objectId, uint dataId, ulong? expectedCurrentTargetId, bool requireHostile)
    {
        if (objectId == expectedCurrentTargetId || _targetManager.Target?.EntityId != expectedCurrentTargetId
            || FindTargetableBattleNpc(objectId, dataId) is not { } candidate)
            return false;

        if (requireHostile && !_combat.IsDummy(candidate) && !CanAttackBattleNpc(candidate))
            return false;

        SetTarget(candidate);
        return _targetManager.Target is { } actual && actual.EntityId == objectId && actual.BaseId == dataId;
    }

    private IBattleChara? FindTargetableBattleNpc(ulong objectId, uint dataId) =>
        objectId is > 0 and <= uint.MaxValue
        && _objectTable.SearchByEntityId((uint)objectId) is IBattleChara
            { ObjectKind: ObjectKind.BattleNpc, IsTargetable: true, IsDead: false, CurrentHp: > 0 } candidate
        && candidate.EntityId == objectId && candidate.BaseId == dataId ? candidate : null;

    public Vector3 FrontPosition(IBattleChara? target)
    {
        if (target == null) return Vector3.Zero;
        var r = target.Rotation;
        var dis = 3f + target.HitboxRadius;
        return new Vector3(
            target.Position.X - dis * MathF.Sin(r + MathF.PI),
            target.Position.Y,
            target.Position.Z - dis * MathF.Cos(r + MathF.PI));
    }

    public Vector3 BehindPosition(IBattleChara? target)
    {
        if (target == null) return Vector3.Zero;
        var r = target.Rotation;
        var dis = 3f + target.HitboxRadius;
        return new Vector3(
            target.Position.X - dis * MathF.Sin(r),
            target.Position.Y,
            target.Position.Z - dis * MathF.Cos(r));
    }

    public Vector3 SidePosition(IBattleChara? target)
    {
        if (target == null) return Vector3.Zero;
        var r = target.Rotation;
        var dis = 3f + target.HitboxRadius;
        return new Vector3(
            target.Position.X - dis * MathF.Sin(r + MathF.PI / 2),
            target.Position.Y,
            target.Position.Z - dis * MathF.Cos(r + MathF.PI / 2));
    }

    public Vector3 ClosestAttackPosition(IBattleChara? target)
    {
        var me = _objectTable.LocalPlayer;
        if (target == null || me == null) return Vector3.Zero;
        var self = me.Position;
        var tar = target.Position;
        var dis = 3f + target.HitboxRadius;
        var dx = self.X - tar.X;
        var dz = self.Z - tar.Z;
        var dist = MathF.Sqrt(dx * dx + dz * dz);
        if (dist < 0.001f) return tar;

        return new Vector3(
            tar.X + dx / dist * dis,
            tar.Y,
            tar.Z + dz / dist * dis);
    }

    public Vector3 FlankPosition(IBattleChara? target)
    {
        var me = _objectTable.LocalPlayer;
        if (target == null || me == null) return Vector3.Zero;
        var self = me.Position;
        var tar = target.Position;
        var r = target.Rotation;
        var dx = self.X - tar.X;
        var dz = self.Z - tar.Z;
        var d = MathF.Sqrt(dx * dx + dz * dz);
        var ce1 = new Vector3(tar.X - d * MathF.Sin(r - MathF.PI / 4 - 0.05f), tar.Y, tar.Z - d * MathF.Cos(r - MathF.PI / 4 - 0.05f));
        var ce2 = new Vector3(tar.X - d * MathF.Sin(r + MathF.PI / 4 + 0.05f), tar.Y, tar.Z - d * MathF.Cos(r + MathF.PI / 4 + 0.05f));
        return (self - ce1).LengthSquared() < (self - ce2).LengthSquared() ? ce1 : ce2;
    }

    public List<IGameObject> FindByDataId(uint dataId)
    {
        var list = new List<IGameObject>();
        foreach (var obj in _objectTable)
        {
            if (obj != null && obj.BaseId == dataId)
                list.Add(obj);
        }
        return list;
    }

    private string? _lastRegexName;
    private Regex? _lastRegex;

    public bool TryFindByName(string name, float range, out IGameObject? result)
    {
        result = null;
        if (!float.IsFinite(range) || range < 0f) return false;
        var me = _objectTable.LocalPlayer;
        if (string.IsNullOrEmpty(name) || me == null) return false;

        Regex pattern;
        if (string.Equals(_lastRegexName, name, StringComparison.Ordinal) && _lastRegex is { } cached)
        {
            pattern = cached;
        }
        else
        {
            try
            {
                pattern = new Regex(name, RegexOptions.None, TimeSpan.FromMilliseconds(5));
                _lastRegexName = name;
                _lastRegex = pattern;
            }
            catch (RegexParseException)
            {
                return false;
            }
        }

        var pos = me.Position;
        var minD = float.MaxValue;
        foreach (var obj in _objectTable)
        {
            if (obj is not { EntityId: > 0 }) continue;
            if (obj.ObjectKind == ObjectKind.BattleNpc) continue;
            if (!obj.IsTargetable) continue;

            var d = Vector3.Distance(pos, obj.Position);
            if (d > range || d >= minD) continue;

            try
            {
                if (!pattern.IsMatch(obj.Name.TextValue)) continue;
            }
            catch (RegexMatchTimeoutException)
            {
                continue;
            }

            minD = d;
            result = obj;
        }
        return result != null;
    }

    public bool InStoryline(IBattleChara? target)
    {
        if (target == null || target.ObjectKind == ObjectKind.None) return false;
        return target.OnlineStatus.RowId == 15;
    }

    public bool CanUseActionOn(IGameObject? target, uint actionId) =>
        _facts.CanUseActionOn(target, actionId);

    public bool HasPositional(IBattleChara? target) =>
        target != null && !_facts.IsOmnidirectional(target.BaseId);

    public uint ShieldPercent(IGameObject? obj) => _facts.ShieldPercent(obj);

    public float DistanceTo(IGameObject? source, IGameObject? target)
    {
        if (source == null || target == null) return float.MaxValue;
        return Vector3.Distance(source.Position, target.Position);
    }

    public float DistanceToPlayer(IGameObject? obj)
    {
        if (obj == null) return float.MaxValue;
        var player = _objectTable.LocalPlayer;
        return player == null ? float.MaxValue : Vector3.Distance(obj.Position, player.Position);
    }

    public bool InRange(IGameObject? obj, float rangeYalms) =>
        DistanceToPlayer(obj) <= rangeYalms;

    public bool IsPlayer(IGameObject? obj) =>
        obj?.ObjectKind == ObjectKind.Pc;
}
