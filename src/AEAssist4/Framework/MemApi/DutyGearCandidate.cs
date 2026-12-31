using System.Globalization;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace AEAssist4.Framework.MemApi;

/// <summary>CrossSort 只返回一个来源格和一个目标部位。物品编号中的百万位区分 HQ。</summary>
internal readonly record struct DutyGearCandidate(InventoryType Source, ushort Slot, ushort Target,
    uint Item, uint Previous, int OldLevel, int NewLevel)
{
    private static readonly InventoryType[] Armory =
    [
        InventoryType.ArmoryMainHand, InventoryType.ArmoryOffHand,
        InventoryType.ArmoryHead, InventoryType.ArmoryBody, InventoryType.ArmoryHands,
        InventoryType.Invalid, InventoryType.ArmoryLegs, InventoryType.ArmoryFeets,
        InventoryType.ArmoryEar, InventoryType.ArmoryNeck, InventoryType.ArmoryWrist,
        InventoryType.ArmoryRings, InventoryType.ArmoryRings
    ];

    internal static bool TryParse(string? response, out DutyGearCandidate candidate)
    {
        candidate = default;
        if (response is not { Length: > 0 and <= 100 }) return false;
        Span<uint> fields = stackalloc uint[7];
        var count = 0;
        foreach (var range in response.AsSpan().Split('|'))
        {
            var field = response.AsSpan(range);
            if (count == fields.Length || field.Length is < 1 or > 7 ||
                !uint.TryParse(field, NumberStyles.None, CultureInfo.InvariantCulture, out fields[count++]))
                return false;
        }
        if (count != fields.Length || fields[2] >= Armory.Length || fields[2] == 5 ||
            fields[3] >= 2000000 || fields[3] % 1000000 <= 19 || fields[4] >= 2000000 ||
            fields[4] != 0 && fields[4] % 1000000 <= 19 || fields[3] % 1000000 == fields[4] % 1000000 ||
            (fields[4] == 0) != (fields[5] == 0) || fields[5] >= fields[6] || fields[6] > 9999)
            return false;
        var source = (InventoryType)fields[0];
        if (source is >= InventoryType.Inventory1 and <= InventoryType.Inventory4
                ? fields[1] >= 35 : source != Armory[fields[2]] || fields[1] >= 140)
            return false;
        candidate = new(source, (ushort)fields[1], (ushort)fields[2], fields[3], fields[4], (int)fields[5], (int)fields[6]);
        return true;
    }

    // 只接受普通单部位装备。双手武器不能挤掉副手，左右戒指用不同的穿戴格。
    internal bool Fits(uint category, ReadOnlySpan<GearPiece> current, bool unique)
    {
        if (current.Length != RecommendedGearUpgrade.Slots || Target >= Armory.Length || Target == 5) return false;
        var worn = current[Target];
        if (worn.ItemId + (worn.HighQuality ? 1000000u : 0u) != Previous || worn.Level != OldLevel) return false;
        return Target switch
        {
            0 => category == 1 || category == 13 && current[1].ItemId == 0,
            11 or 12 => category == 12 && (!unique || current[23 - Target].ItemId != Item % 1000000),
            _ => category == Target + 1
        };
    }

    // 连体装只在主部位有实物。EquipSlotCategory 的 1 表示主部位，-1 表示额外占用，只有 0 可共存。
    internal bool CanKeepArmor(int wornSlot, int head, int body, int gloves, int legs, int feet) =>
        wornSlot switch
        {
            3 when body == 1 => Target switch
            {
                2 => head == 0,
                4 => gloves == 0,
                6 => legs == 0,
                7 => feet == 0,
                _ => false
            },
            6 when legs == 1 && Target == 7 => feet == 0,
            _ => false
        };

    internal bool Propose(ReadOnlySpan<GearPiece> current, GearPiece item, Span<GearPiece> expected)
    {
        if (current.Length != RecommendedGearUpgrade.Slots || expected.Length != current.Length ||
            item.ItemId + (item.HighQuality ? 1000000u : 0u) != Item || item.Level != NewLevel) return false;
        current.CopyTo(expected);
        expected[Target] = item;
        return RecommendedGearUpgrade.IsUpgrade(current, expected);
    }
}
