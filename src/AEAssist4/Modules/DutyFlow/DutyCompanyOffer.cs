using System.Globalization;

namespace AEAssist4.DutyFlow;

/// <summary>军团服务仅提供当前可兑换的商品编号和单价。名称取自本地物品表。</summary>
internal readonly record struct DutyCompanyOffer(uint ItemId, string Name, int Price)
{
    public static DutyCompanyOffer[] Parse(string? value, Func<uint, string?> itemName)
    {
        if (value is not { Length: > 0 and <= 16384 }) return [];
        var entries = value.Split(',');
        var seen = new HashSet<uint>();
        var offers = new List<DutyCompanyOffer>(entries.Length);
        foreach (var entry in entries)
        {
            var colon = entry.IndexOf(':');
            if (colon <= 0 ||
                !uint.TryParse(entry.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ||
                id is 0 or > 999999 || !seen.Add(id) ||
                !int.TryParse(entry.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var price) ||
                price is < 1 or > 100000) return [];
            var name = itemName(id);
            if (!string.IsNullOrWhiteSpace(name)) offers.Add(new(id, name, price));
        }
        return offers.ToArray();
    }
}
