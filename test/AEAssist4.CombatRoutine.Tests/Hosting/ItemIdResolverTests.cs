using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>验证 HQ/NQ 物品 ID 解析：HQ 优先，只有 NQ 时回退基础 ID。</summary>
public sealed class ItemIdResolverTests
{
    private const uint PotionItemId = 44163;

    [Theory]
    [InlineData(0, 0, PotionItemId)]
    [InlineData(3, 0, PotionItemId)]
    [InlineData(0, 3, PotionItemId + ItemIdResolver.HqOffset)]
    [InlineData(3, 3, PotionItemId + ItemIdResolver.HqOffset)]
    public void Resolve_PrefersHqAndFallsBackToNq(int nqCount, int hqCount, uint expected)
    {
        Assert.Equal(expected, ItemIdResolver.Resolve(PotionItemId, nqCount, hqCount));
        Assert.Equal(expected, ItemIdResolver.Resolve(PotionItemId + ItemIdResolver.HqOffset, nqCount, hqCount));
    }
}
