namespace AEAssist4.Framework.MemApi;

/// <summary>只保存值，不在推荐计算与穿戴确认之间保留游戏指针。</summary>
internal readonly record struct GearPiece(uint ItemId, int Level, bool HighQuality = false);

internal static class RecommendedGearUpgrade
{
    internal const int Slots = 14;

    internal static bool IsUpgrade(ReadOnlySpan<GearPiece> before, ReadOnlySpan<GearPiece> proposed)
    {
        if (before.Length != Slots || proposed.Length != Slots || before[0].ItemId == 0 ||
            proposed[13] != before[13]) return false;

        // 游戏的一键换装提交整套。没有确定提升时不切换同装等装备，左右戒指按组合比较。
        var improved = false;
        for (var i = 0; i <= 10; i++)
        {
            if (i == 5) continue;
            if (!Compatible(before[i], proposed[i])) return false;
            improved |= proposed[i].Level > before[i].Level;
        }

        var direct = Compatible(before[11], proposed[11]) && Compatible(before[12], proposed[12]);
        var swapped = Compatible(before[11], proposed[12]) && Compatible(before[12], proposed[11]);
        return (direct || swapped) && (improved ||
            proposed[11].Level + proposed[12].Level > before[11].Level + before[12].Level);
    }

    private static bool Compatible(GearPiece old, GearPiece next)
        => old == next || (next.ItemId != 0 && next.Level > old.Level);

    internal static bool Matches(ReadOnlySpan<GearPiece> expected, ReadOnlySpan<GearPiece> actual)
        => expected.Length == Slots && actual.Length == Slots &&
           expected[..11].SequenceEqual(actual[..11]) && expected[13] == actual[13] &&
           ((expected[11] == actual[11] && expected[12] == actual[12]) ||
            (expected[11] == actual[12] && expected[12] == actual[11]));
}
