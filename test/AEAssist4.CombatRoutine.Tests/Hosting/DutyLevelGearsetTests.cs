using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>用离线套装记录验证预检与实际切职共用的筛选规则。</summary>
public sealed class DutyLevelGearsetTests
{
    [Fact]
    public void MissingItemsComeFromOneBestMatchingSetAndUseBaseIds()
    {
        var choice = new MemApiDutyControl.LevelGearsetChoice(23, collectMissing: true);
        var set = new RaptureGearsetModule.GearsetEntry
        {
            ClassJob = 23, ItemLevel = 700,
            Flags = RaptureGearsetModule.GearsetFlag.Exists | RaptureGearsetModule.GearsetFlag.MainHandMissing
        };
        set.Items[0].ItemId = 1_000_123;
        set.Items[2].ItemId = 456;
        set.Items[2].Flags = RaptureGearsetModule.GearsetItemFlag.ItemMissing;
        choice.Consider(0, ref set);
        Assert.Equal([123u, 456u], choice.MissingItems);
        set.Flags = RaptureGearsetModule.GearsetFlag.Exists;
        set.ItemLevel = 470;
        choice.Consider(1, ref set);
        Assert.Equal(DutyLevelJobIssue.MissingGear, choice.Issue);
        Assert.Equal([456u], choice.MissingItems);
        set.ItemLevel = 500;
        set.Items[2].ItemId = 1_000_789;
        choice.Consider(2, ref set);
        set.ItemLevel = 480;
        set.Items[2].ItemId = 999;
        choice.Consider(3, ref set);
        Assert.Equal([789u], choice.MissingItems);
        set.Items[2].Flags = RaptureGearsetModule.GearsetItemFlag.None;
        choice.Consider(4, ref set);
        Assert.Equal(4, choice.Index);
        Assert.Empty(choice.MissingItems);
    }

    [Fact]
    public void OnlyCompleteMatchingSetsCanWinAndTiesKeepTheFirstSlot()
    {
        var choice = new MemApiDutyControl.LevelGearsetChoice(23);
        var set = new RaptureGearsetModule.GearsetEntry
        {
            ClassJob = 25, ItemLevel = 700, Flags = RaptureGearsetModule.GearsetFlag.Exists
        };
        set.Items[0].ItemId = 123;
        choice.Consider(0, ref set);
        Assert.Equal(DutyLevelJobIssue.NoGearset, choice.Issue);
        set.ClassJob = 23;
        set.Flags |= RaptureGearsetModule.GearsetFlag.MainHandMissing;
        choice.Consider(1, ref set);
        Assert.Equal(DutyLevelJobIssue.MissingMainHand, choice.Issue);
        set.Flags = RaptureGearsetModule.GearsetFlag.Exists;
        set.Items[0].Flags = RaptureGearsetModule.GearsetItemFlag.ItemMissing;
        choice.Consider(2, ref set);
        Assert.Equal(DutyLevelJobIssue.MissingMainHand, choice.Issue);
        set.Items[0].Flags = RaptureGearsetModule.GearsetItemFlag.ColorDiffers;
        set.Items[2].ItemId = 456;
        set.Items[2].Flags = RaptureGearsetModule.GearsetItemFlag.ItemMissing;
        choice.Consider(3, ref set);
        Assert.Equal(DutyLevelJobIssue.MissingGear, choice.Issue);
        Assert.Equal(-1, choice.Index);

        set.Items[2].Flags = RaptureGearsetModule.GearsetItemFlag.MateriaDiffers;
        set.ItemLevel = 470;
        choice.Consider(4, ref set);
        set.ItemLevel = 500;
        choice.Consider(5, ref set);
        choice.Consider(6, ref set);
        set.ItemLevel = 700;
        set.Flags |= RaptureGearsetModule.GearsetFlag.MainHandMissing;
        choice.Consider(7, ref set);
        Assert.Equal(DutyLevelJobIssue.None, choice.Issue);
        Assert.Equal(5, choice.Index);
    }
}
