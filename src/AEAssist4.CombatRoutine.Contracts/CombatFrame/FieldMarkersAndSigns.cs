using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>场地标点槽位（A–D 与 1–4 共 8 槽）。</summary>
public enum FieldWaymarkSlot : byte
{
    /// <summary>标点 A。</summary>
    A = 0,
    /// <summary>标点 B。</summary>
    B = 1,
    /// <summary>标点 C。</summary>
    C = 2,
    /// <summary>标点 D。</summary>
    D = 3,
    /// <summary>标点 1。</summary>
    One = 4,
    /// <summary>标点 2。</summary>
    Two = 5,
    /// <summary>标点 3。</summary>
    Three = 6,
    /// <summary>标点 4。</summary>
    Four = 7
}

/// <summary>单个场地标点的内联缓冲（8 槽，零堆分配）。</summary>
[InlineArray(FieldWaymarkSnapshot.MaxSlots)]
public struct FieldWaymarkBuffer
{
    private Vector3 _element0;
}

/// <summary>场地标点快照（A–D、1–4 共 8 槽，零堆分配值类型）。</summary>
public readonly struct FieldWaymarkSnapshot
{
    /// <summary>场地标点最大槽位数。</summary>
    public const int MaxSlots = 8;

    private readonly FieldWaymarkBuffer _positions;

    /// <summary>激活位掩码（bit i 为 1 表示第 i 槽已放置标点）。</summary>
    public byte ActiveMask { get; init; }

    /// <summary>当前已激活的标点数量。</summary>
    public int Count => BitOperations.PopCount(ActiveMask);

    /// <summary>判断指定槽位是否已放置标点。</summary>
    public bool IsActive(int slot) => (uint)slot < MaxSlots && (ActiveMask & (1 << slot)) != 0;

    /// <summary>判断指定枚举槽位是否已放置标点。</summary>
    public bool IsActive(FieldWaymarkSlot slot) => IsActive((int)slot);

    /// <summary>读取指定槽位的标点世界坐标（yalms）；未激活或越界返回 false。</summary>
    public bool TryGet(int slot, out Vector3 positionYalms)
    {
        if (!IsActive(slot))
        {
            positionYalms = default;
            return false;
        }

        positionYalms = _positions[slot];
        return true;
    }

    /// <summary>读取指定枚举槽位的标点世界坐标（yalms）；未激活返回 false。</summary>
    public bool TryGet(FieldWaymarkSlot slot, out Vector3 positionYalms) => TryGet((int)slot, out positionYalms);

    /// <summary>返回设置指定槽位后的新快照（值语义，零堆分配）。</summary>
    public FieldWaymarkSnapshot With(FieldWaymarkSlot slot, Vector3 positionYalms)
    {
        var idx = (int)slot;
        if ((uint)idx >= MaxSlots)
            return this;

        var copy = _positions;
        copy[idx] = positionYalms;
        return new FieldWaymarkSnapshot(copy, (byte)(ActiveMask | (1 << idx)));
    }

    /// <summary>返回清除指定槽位后的新快照（值语义，零堆分配）。</summary>
    public FieldWaymarkSnapshot Clear(FieldWaymarkSlot slot)
    {
        var idx = (int)slot;
        if ((uint)idx >= MaxSlots)
            return this;

        var copy = _positions;
        copy[idx] = default;
        return new FieldWaymarkSnapshot(copy, (byte)(ActiveMask & ~(1 << idx)));
    }

    /// <summary>构造场地标点快照。</summary>
    public FieldWaymarkSnapshot(FieldWaymarkBuffer positions, byte activeMask)
    {
        _positions = positions;
        ActiveMask = activeMask;
    }
}

/// <summary>目标头顶标记槽位（共 17 槽，对应游戏内全部标记）。</summary>
public enum TargetSignSlot : byte
{
    /// <summary>攻击 1。</summary>
    Attack1 = 0,
    /// <summary>攻击 2。</summary>
    Attack2 = 1,
    /// <summary>攻击 3。</summary>
    Attack3 = 2,
    /// <summary>攻击 4。</summary>
    Attack4 = 3,
    /// <summary>攻击 5。</summary>
    Attack5 = 4,
    /// <summary>止步 1。</summary>
    Bind1 = 5,
    /// <summary>止步 2。</summary>
    Bind2 = 6,
    /// <summary>止步 3。</summary>
    Bind3 = 7,
    /// <summary>禁止 1。</summary>
    Ignore1 = 8,
    /// <summary>禁止 2。</summary>
    Ignore2 = 9,
    /// <summary>方块。</summary>
    Square = 10,
    /// <summary>圆圈。</summary>
    Circle = 11,
    /// <summary>十字。</summary>
    Plus = 12,
    /// <summary>三角。</summary>
    Triangle = 13,
    /// <summary>攻击 6。</summary>
    Attack6 = 14,
    /// <summary>攻击 7。</summary>
    Attack7 = 15,
    /// <summary>攻击 8。</summary>
    Attack8 = 16
}

/// <summary>目标头顶标记对象 ID 内联缓冲（17 槽，零堆分配）。</summary>
[InlineArray(TargetSignSnapshot.MaxSlots)]
public struct TargetSignBuffer
{
    private ulong _element0;
}

/// <summary>目标头顶标记快照（17 槽，零堆分配值类型）。</summary>
public readonly struct TargetSignSnapshot
{
    /// <summary>目标标记最大槽位数。</summary>
    public const int MaxSlots = 17;

    private readonly TargetSignBuffer _targets;

    /// <summary>激活位掩码（bit i 为 1 表示第 i 槽绑定了有效目标 ObjectId）。</summary>
    public uint ActiveMask { get; init; }

    /// <summary>当前已激活的标记数量。</summary>
    public int Count => BitOperations.PopCount(ActiveMask);

    /// <summary>判断指定槽位是否有绑定目标。</summary>
    public bool IsActive(int slot) => (uint)slot < MaxSlots && (ActiveMask & (1u << slot)) != 0;

    /// <summary>判断指定枚举槽位是否有绑定目标。</summary>
    public bool IsActive(TargetSignSlot slot) => IsActive((int)slot);

    /// <summary>读取指定槽位绑定的目标 ObjectId；未激活或越界返回 false。</summary>
    public bool TryGetTarget(int slot, out ulong targetObjectId)
    {
        if (!IsActive(slot))
        {
            targetObjectId = 0;
            return false;
        }

        targetObjectId = _targets[slot];
        return targetObjectId != 0;
    }

    /// <summary>读取指定枚举槽位绑定的目标 ObjectId；未激活返回 false。</summary>
    public bool TryGetTarget(TargetSignSlot slot, out ulong targetObjectId) => TryGetTarget((int)slot, out targetObjectId);

    /// <summary>按目标 ObjectId 反查其携带的首个标记槽位；未找到返回 false。</summary>
    public bool TryFindSign(ulong targetObjectId, out TargetSignSlot slot)
    {
        if (targetObjectId != 0 && ActiveMask != 0)
        {
            var mask = ActiveMask;
            while (mask != 0)
            {
                var idx = BitOperations.TrailingZeroCount(mask);
                mask &= mask - 1;
                if ((uint)idx < MaxSlots && _targets[idx] == targetObjectId)
                {
                    slot = (TargetSignSlot)idx;
                    return true;
                }
            }
        }

        slot = default;
        return false;
    }

    /// <summary>返回设置指定槽位后的新快照（目标为 0 时自动清除该槽）。</summary>
    public TargetSignSnapshot With(TargetSignSlot slot, ulong targetObjectId)
    {
        var idx = (int)slot;
        if ((uint)idx >= MaxSlots)
            return this;

        var copy = _targets;
        copy[idx] = targetObjectId;
        var mask = targetObjectId != 0 ? ActiveMask | (1u << idx) : ActiveMask & ~(1u << idx);
        return new TargetSignSnapshot(copy, mask);
    }

    /// <summary>构造目标标记快照。</summary>
    public TargetSignSnapshot(TargetSignBuffer targets, uint activeMask)
    {
        _targets = targets;
        ActiveMask = activeMask;
    }
}
