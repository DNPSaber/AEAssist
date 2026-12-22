using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 64 位小队/实体槽位掩码值类型（零堆分配；标准 8 人小队使用低 8 位 0..7）。
/// </summary>
public readonly record struct PartyBitMask(ulong Bits)
{
    /// <summary>空掩码。</summary>
    public static PartyBitMask Empty => new(0UL);

    /// <summary>标准 8 人小队全员掩码（位 0..7）。</summary>
    public static PartyBitMask All8 => new(0xFFUL);

    /// <summary>掩码是否为空。</summary>
    public bool IsEmpty => Bits == 0UL;

    /// <summary>已置位数量。</summary>
    public int Count => BitOperations.PopCount(Bits);

    /// <summary>第一个置位的索引（0..63），为空时返回 -1。</summary>
    public int FirstSetSlot => Bits == 0UL ? -1 : BitOperations.TrailingZeroCount(Bits);

    /// <summary>由单个槽位索引（0..63）构造掩码；越界返回空掩码。</summary>
    public static PartyBitMask FromSlot(int slot) =>
        (uint)slot < 64u ? new PartyBitMask(1UL << slot) : Empty;

    /// <summary>判断指定槽位是否已置位。</summary>
    public bool Has(int slot) =>
        (uint)slot < 64u && (Bits & (1UL << slot)) != 0UL;

    /// <summary>返回置位指定槽位后的新掩码。</summary>
    public PartyBitMask With(int slot) =>
        (uint)slot < 64u ? new PartyBitMask(Bits | (1UL << slot)) : this;

    /// <summary>返回清除指定槽位后的新掩码。</summary>
    public PartyBitMask Without(int slot) =>
        (uint)slot < 64u ? new PartyBitMask(Bits & ~(1UL << slot)) : this;

    /// <summary>判断是否与另一掩码有交集。</summary>
    public bool Overlaps(PartyBitMask other) => (Bits & other.Bits) != 0UL;

    /// <summary>判断是否包含另一掩码的全部位。</summary>
    public bool Includes(PartyBitMask other) => (Bits & other.Bits) == other.Bits;

    /// <summary>按位或。</summary>
    public static PartyBitMask operator |(PartyBitMask a, PartyBitMask b) => new(a.Bits | b.Bits);

    /// <summary>按位与。</summary>
    public static PartyBitMask operator &(PartyBitMask a, PartyBitMask b) => new(a.Bits & b.Bits);

    /// <summary>按位异或。</summary>
    public static PartyBitMask operator ^(PartyBitMask a, PartyBitMask b) => new(a.Bits ^ b.Bits);

    /// <summary>按位取反。</summary>
    public static PartyBitMask operator ~(PartyBitMask a) => new(~a.Bits);
}
