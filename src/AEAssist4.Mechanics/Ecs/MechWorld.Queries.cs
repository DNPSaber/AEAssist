using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>机制世界认领 ID、咏唱序号与活跃状态查询/维护。</summary>
public sealed partial class MechWorld
{
    // 活跃状态追踪表（供 StatusPairTargetRule 与状态绑定回收使用）
    private readonly ulong[] _statusEntityId = new ulong[MaxActiveStatuses];
    private readonly uint[] _statusId = new uint[MaxActiveStatuses];
    private readonly float[] _statusStartSec = new float[MaxActiveStatuses];
    private readonly float[] _statusEndSec = new float[MaxActiveStatuses];
    private int _statusCount;

    // 咏唱实例序号环形追踪（防同 ActionId 连续两段读条互相误清）
    private readonly ulong[] _castSeqEntity = new ulong[64];
    private readonly uint[] _castSeqAction = new uint[64];
    private readonly uint[] _castSeqValue = new uint[64];
    private int _castSeqCursor;
    private uint _nextCastSeq = 1u;

    // 认领 ID 并集表（Legacy ∪ FactTable，防自动感知双发）
    private readonly uint[] _ownedActionIds = new uint[MaxOwnedIds];
    private int _ownedActionIdCount;
    private readonly uint[] _ownedIconIds = new uint[MaxOwnedIds];
    private int _ownedIconIdCount;
    private readonly uint[] _ownedTetherIds = new uint[MaxOwnedIds];
    private int _ownedTetherIdCount;

    /// <summary>当前追踪的活跃状态条目数。</summary>
    public int ActiveStatusCount => _statusCount;
    /// <summary>已认领的 ActionId 只读切片。</summary>
    public ReadOnlySpan<uint> OwnedActionIds => _ownedActionIds.AsSpan(0, _ownedActionIdCount);
    /// <summary>已认领的 IconId 只读切片。</summary>
    public ReadOnlySpan<uint> OwnedIconIds => _ownedIconIds.AsSpan(0, _ownedIconIdCount);
    /// <summary>已认领的 TetherId 只读切片。</summary>
    public ReadOnlySpan<uint> OwnedTetherIds => _ownedTetherIds.AsSpan(0, _ownedTetherIdCount);

    /// <summary>清空并重新准备本帧认领 ID 并集。</summary>
    public void ClearOwnedIds()
    {
        _ownedActionIdCount = 0;
        _ownedIconIdCount = 0;
        _ownedTetherIdCount = 0;
    }

    /// <summary>注册已认领 ActionId（去重）。</summary>
    public void RegisterOwnedActionId(uint actionId)
    {
        if (actionId == 0u)
            return;
        for (var i = 0; i < _ownedActionIdCount; i++)
        {
            if (_ownedActionIds[i] == actionId)
                return;
        }
        if (_ownedActionIdCount < _ownedActionIds.Length)
            _ownedActionIds[_ownedActionIdCount++] = actionId;
    }

    /// <summary>注册已认领 IconId（去重）。</summary>
    public void RegisterOwnedIconId(uint iconId)
    {
        if (iconId == 0u)
            return;
        for (var i = 0; i < _ownedIconIdCount; i++)
        {
            if (_ownedIconIds[i] == iconId)
                return;
        }
        if (_ownedIconIdCount < _ownedIconIds.Length)
            _ownedIconIds[_ownedIconIdCount++] = iconId;
    }

    /// <summary>注册已认领 TetherId（去重）。</summary>
    public void RegisterOwnedTetherId(uint tetherId)
    {
        if (tetherId == 0u)
            return;
        for (var i = 0; i < _ownedTetherIdCount; i++)
        {
            if (_ownedTetherIds[i] == tetherId)
                return;
        }
        if (_ownedTetherIdCount < _ownedTetherIds.Length)
            _ownedTetherIds[_ownedTetherIdCount++] = tetherId;
    }

    /// <summary>查询某 ActionId 是否已被声明式或桥接层认领。</summary>
    public bool IsActionOwned(uint actionId)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < _ownedActionIdCount; i++)
        {
            if (_ownedActionIds[i] == actionId)
                return true;
        }
        return false;
    }

    /// <summary>为新开始咏唱分配单调递增实例序号。</summary>
    public uint AllocateCastSeq(ulong casterEntityId, uint actionId)
    {
        var seq = _nextCastSeq++;
        if (_nextCastSeq == 0u)
            _nextCastSeq = 1u;
        var idx = _castSeqCursor++ % _castSeqEntity.Length;
        _castSeqEntity[idx] = casterEntityId;
        _castSeqAction[idx] = actionId;
        _castSeqValue[idx] = seq;
        return seq;
    }

    /// <summary>查询某施法者与技能最近一次分配的咏唱实例序号。</summary>
    public uint GetLatestCastSeq(ulong casterEntityId, uint actionId)
    {
        for (var i = 0; i < _castSeqEntity.Length; i++)
        {
            var idx = (_castSeqCursor - 1 - i + _castSeqEntity.Length * 4) % _castSeqEntity.Length;
            if (_castSeqEntity[idx] == casterEntityId && _castSeqAction[idx] == actionId)
                return _castSeqValue[idx];
        }
        return 0u;
    }

    /// <summary>记录或刷新实体获得状态（默认常驻不过期）。</summary>
    public void AddActiveStatus(ulong entityId, uint statusId, float startSec = 0f, float endSec = float.PositiveInfinity)
    {
        if (entityId == 0UL || statusId == 0u)
            return;
        for (var i = 0; i < _statusCount; i++)
        {
            if (_statusEntityId[i] == entityId && _statusId[i] == statusId)
            {
                _statusStartSec[i] = startSec;
                _statusEndSec[i] = endSec;
                return;
            }
        }
        if (_statusCount < MaxActiveStatuses)
        {
            _statusEntityId[_statusCount] = entityId;
            _statusId[_statusCount] = statusId;
            _statusStartSec[_statusCount] = startSec;
            _statusEndSec[_statusCount] = endSec;
            _statusCount++;
        }
    }

    /// <summary>移除实体指定状态。</summary>
    public void RemoveActiveStatus(ulong entityId, uint statusId)
    {
        for (var i = _statusCount - 1; i >= 0; i--)
        {
            if (_statusEntityId[i] == entityId && _statusId[i] == statusId)
            {
                var last = --_statusCount;
                _statusEntityId[i] = _statusEntityId[last];
                _statusId[i] = _statusId[last];
                _statusStartSec[i] = _statusStartSec[last];
                _statusEndSec[i] = _statusEndSec[last];
                return;
            }
        }
    }

    /// <summary>移除某实体名下全部追踪状态（死亡/销毁时调用）。</summary>
    public void RemoveAllStatusesForEntity(ulong entityId)
    {
        for (var i = _statusCount - 1; i >= 0; i--)
        {
            if (_statusEntityId[i] != entityId)
                continue;
            var last = --_statusCount;
            _statusEntityId[i] = _statusEntityId[last];
            _statusId[i] = _statusId[last];
            _statusStartSec[i] = _statusStartSec[last];
            _statusEndSec[i] = _statusEndSec[last];
        }
    }

    /// <summary>按当前时间自动过期有限持续时间的状态（保留 0.1s 宽限窗，常驻状态正无穷不过期）。</summary>
    public void ExpireStatuses(float nowSec)
    {
        for (var i = _statusCount - 1; i >= 0; i--)
        {
            if (float.IsFinite(_statusEndSec[i]) && nowSec > _statusEndSec[i] + 0.1f)
            {
                var last = --_statusCount;
                _statusEntityId[i] = _statusEntityId[last];
                _statusId[i] = _statusId[last];
                _statusStartSec[i] = _statusStartSec[last];
                _statusEndSec[i] = _statusEndSec[last];
            }
        }
    }

    /// <summary>查询某实体是否持有指定状态。</summary>
    public bool HasStatus(ulong entityId, uint statusId)
    {
        if (entityId == 0UL || statusId == 0u)
            return false;
        for (var i = 0; i < _statusCount; i++)
        {
            if (_statusEntityId[i] == entityId && _statusId[i] == statusId)
                return true;
        }
        return false;
    }

    /// <summary>读取第 <paramref name="index"/> 条活跃状态记录。</summary>
    public void GetActiveStatusAt(int index, out ulong entityId, out uint statusId)
    {
        entityId = _statusEntityId[index];
        statusId = _statusId[index];
    }

    /// <summary>读取第 <paramref name="index"/> 条活跃状态记录（含起止时间戳）。</summary>
    public void GetActiveStatusAt(int index, out ulong entityId, out uint statusId, out float startSec, out float endSec)
    {
        entityId = _statusEntityId[index];
        statusId = _statusId[index];
        startSec = _statusStartSec[index];
        endSec = _statusEndSec[index];
    }
}
