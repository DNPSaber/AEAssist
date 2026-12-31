using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>验证装备与军票商品按名称、拼音和当前目录筛选。</summary>
public sealed class DutyGearSearchTests
{
    private static readonly GearItemInfo[] Gear =
    [
        new(34815, "亚伊太利斯御敌项环", 548),
        new(34818, "亚伊太利斯治愈项环", 548),
        new(34820, "亚伊太利斯御敌手环", 548)
    ];

    [Theory]
    [InlineData("项环")]
    [InlineData("xianghuan")]
    [InlineData(" Xiang Huan ")]
    [InlineData("XH")]
    public void SearchMatchesNamesFullPinyinAndInitials(string query)
    {
        var search = new DutyItemSearch<GearItemInfo>(static item => item.Name);
        Assert.True(search.Update(Gear, query));
        Assert.Equal([34815u, 34818u], search.Results.Select(row => row.ItemId));
    }

    [Fact]
    public void CanNarrowAndClearWithoutMatchingTheInternalId()
    {
        var search = new DutyItemSearch<GearItemInfo>(static item => item.Name);
        Assert.True(search.Update(Gear, "yytlsydxh"));
        Assert.Equal(34815u, Assert.Single(search.Results).ItemId);
        Assert.True(search.Update(Gear, "34815"));
        Assert.Empty(search.Results);
        Assert.True(search.Update(Gear, "治愈"));
        Assert.Equal(34818u, Assert.Single(search.Results).ItemId);
        Assert.True(search.Update(Gear, "  "));
        Assert.Empty(search.Results);
    }

    [Fact]
    public void LatinCatalogReturnsNameMatchesOnFirstFrameEvenAfterAnUnfinishedPinyinSearch()
    {
        var search = new DutyItemSearch<string>(static name => name);
        var chinese = Enumerable.Repeat("御敌项环", 3000).ToArray();
        string[] english = [..Enumerable.Repeat("Healer's Ring", 3000), "Réplica Choker"];
        Assert.False(search.Update(chinese, "choker"));
        Assert.True(search.Update(english, "choker"));
        Assert.Equal("Réplica Choker", Assert.Single(search.Results));
        Assert.True(search.Update(english, "RÉPLICA"));
        Assert.Equal("Réplica Choker", Assert.Single(search.Results));
    }

    [Fact]
    public void MixedCatalogOnlySpendsTheIndexingBudgetOnChineseNames()
    {
        var search = new DutyItemSearch<string>(static name => name);
        string[] english = [..Enumerable.Repeat("Venture", 3000), "TXB Token"];
        string[] mixed = ["探险币", ..english, "活动探险币"];
        Assert.True(search.Update(english, "txb"));
        Assert.Equal("TXB Token", Assert.Single(search.Results));
        Assert.True(search.Update(mixed, "txb"));
        Assert.Equal(["探险币", "TXB Token", "活动探险币"], search.Results);
        Assert.True(search.Update(mixed, "tan xian bi"));
        Assert.Equal(["探险币", "活动探险币"], search.Results);
        Assert.True(search.Update(english, "tan xian bi"));
        Assert.Empty(search.Results);
    }

    [Fact]
    public void SwitchingQueryDuringIndexingNeverShowsStaleMatches()
    {
        GearItemInfo[] catalog = [..Enumerable.Repeat(Gear[2], 3000), Gear[1]];
        var search = new DutyItemSearch<GearItemInfo>(static item => item.Name);
        Assert.False(search.Update(catalog, "shouhuan"));
        Assert.Empty(search.Results);
        Assert.True(search.Update(catalog, "治愈"));
        Assert.Equal(Gear[1], Assert.Single(search.Results));
        for (var i = 0; i < 8 && !search.Update(catalog, "zyxh"); i++)
            Assert.Empty(search.Results);
        Assert.Equal(Gear[1], Assert.Single(search.Results));
        Assert.True(search.Update([Gear[0]], "zyxh"));
        Assert.Empty(search.Results);
    }

    [Theory]
    [InlineData("探险币")]
    [InlineData("tanxianbi")]
    [InlineData("Tan Xian Bi")]
    [InlineData("TXB")]
    public void OfferSearchTracksTheCurrentCatalogWithoutMatchingIdsOrPrices(string query)
    {
        var search = new DutyItemSearch<DutyCompanyOffer>(static item => item.Name);
        var offers = DutyCompanyOffer.Parse("21072:200,4632:1440,21800:200,1:1", Name);
        Assert.Equal(3, offers.Length);
        Assert.True(search.Update(offers, query));
        Assert.Equal(new DutyCompanyOffer(21072, "探险币", 200), Assert.Single(search.Results));
        Assert.True(search.Update(DutyCompanyOffer.Parse("4632:1440", Name), query));
        Assert.Empty(search.Results);
        foreach (var number in new[] { "200", "21072" })
        {
            Assert.True(search.Update(offers, number));
            Assert.Empty(search.Results);
        }
        Assert.True(search.Update(offers, "hxlJ"));
        Assert.Equal(21800u, Assert.Single(search.Results).ItemId);

        static string? Name(uint id) => id switch
        {
            21072 => "探险币",
            4632 => "军用工程学指南",
            21800 => "幻象棱晶",
            _ => null
        };
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("21072:200,21072:201")]
    [InlineData("21072:200,211")]
    [InlineData("21072:0")]
    [InlineData("21072:100001")]
    [InlineData("0:200")]
    [InlineData("1000000:200")]
    [InlineData("21072:200:1")]
    [InlineData("21072:200,")]
    public void InvalidOfferPayloadDoesNotExposeASelectableItem(string? payload)
    {
        Assert.Empty(DutyCompanyOffer.Parse(payload, _ => "item"));
    }
}
