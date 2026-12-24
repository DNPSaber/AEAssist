using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 职业 → 职能事实，以及实机帧把职业与表值合成 JobRole 的规则。
public sealed class JobRoleFactsTests
{
    [Theory]
    [InlineData(JobId.Gladiator, JobRole.Tank)]
    [InlineData(JobId.Marauder, JobRole.Tank)]
    [InlineData(JobId.Paladin, JobRole.Tank)]
    [InlineData(JobId.Warrior, JobRole.Tank)]
    [InlineData(JobId.DarkKnight, JobRole.Tank)]
    [InlineData(JobId.Gunbreaker, JobRole.Tank)]
    [InlineData(JobId.Conjurer, JobRole.Healer)]
    [InlineData(JobId.WhiteMage, JobRole.Healer)]
    [InlineData(JobId.Scholar, JobRole.Healer)]
    [InlineData(JobId.Astrologian, JobRole.Healer)]
    [InlineData(JobId.Sage, JobRole.Healer)]
    [InlineData(JobId.Pugilist, JobRole.MeleeDps)]
    [InlineData(JobId.Lancer, JobRole.MeleeDps)]
    [InlineData(JobId.Rogue, JobRole.MeleeDps)]
    [InlineData(JobId.Monk, JobRole.MeleeDps)]
    [InlineData(JobId.Dragoon, JobRole.MeleeDps)]
    [InlineData(JobId.Ninja, JobRole.MeleeDps)]
    [InlineData(JobId.Samurai, JobRole.MeleeDps)]
    [InlineData(JobId.Reaper, JobRole.MeleeDps)]
    [InlineData(JobId.Viper, JobRole.MeleeDps)]
    [InlineData(JobId.Beastmaster, JobRole.MeleeDps)]
    [InlineData(JobId.Archer, JobRole.RangedDps)]
    [InlineData(JobId.Bard, JobRole.RangedDps)]
    [InlineData(JobId.Machinist, JobRole.RangedDps)]
    [InlineData(JobId.Dancer, JobRole.RangedDps)]
    [InlineData(JobId.Thaumaturge, JobRole.MagicDps)]
    [InlineData(JobId.BlackMage, JobRole.MagicDps)]
    [InlineData(JobId.Arcanist, JobRole.MagicDps)]
    [InlineData(JobId.Summoner, JobRole.MagicDps)]
    [InlineData(JobId.RedMage, JobRole.MagicDps)]
    [InlineData(JobId.BlueMage, JobRole.MagicDps)]
    [InlineData(JobId.Pictomancer, JobRole.MagicDps)]
    public void EveryCombatJobMapsToItsRole(JobId job, JobRole expected)
        => Assert.Equal(expected, JobRoleFacts.RoleOf(job));

    [Theory]
    [InlineData(JobId.Carpenter)]
    [InlineData(JobId.Blacksmith)]
    [InlineData(JobId.Miner)]
    [InlineData(JobId.Fisher)]
    public void NonCombatJobsHaveNoRole(JobId job)
        => Assert.Equal(JobRole.None, JobRoleFacts.RoleOf(job));

    [Fact]
    public void UnknownOrMissingJobHasNoRole()
    {
        Assert.Equal(JobRole.None, JobRoleFacts.RoleOf(null));
        Assert.Equal(JobRole.None, JobRoleFacts.RoleOf((JobId)240));
    }

    [Fact]
    public void EveryCatalogJobHasARole()
    {
        foreach (var definition in JobCatalog.All)
            Assert.NotEqual(JobRole.None, JobRoleFacts.RoleOf(definition.Job));
    }

    // 游戏 ClassJob.Role 表值把远程物理与法系都记为 3，帧快照必须按职业身份补出法系。
    [Theory]
    [InlineData(JobId.BlackMage, JobRole.MagicDps)]
    [InlineData(JobId.Summoner, JobRole.MagicDps)]
    [InlineData(JobId.RedMage, JobRole.MagicDps)]
    [InlineData(JobId.BlueMage, JobRole.MagicDps)]
    [InlineData(JobId.Pictomancer, JobRole.MagicDps)]
    [InlineData(JobId.Bard, JobRole.RangedDps)]
    [InlineData(JobId.Machinist, JobRole.RangedDps)]
    [InlineData(JobId.Dancer, JobRole.RangedDps)]
    [InlineData(JobId.WhiteMage, JobRole.Healer)]
    [InlineData(JobId.Warrior, JobRole.Tank)]
    public void JobIdentityDeterminesTheRoleEvenWhenTheSheetRoleIsThree(JobId job, JobRole expected)
        => Assert.Equal(expected, MemApiCombatFrameSnapshotSource.ToJobRole(job, 3));

    [Theory]
    [InlineData((byte)3, JobRole.RangedDps)]
    [InlineData((byte)4, JobRole.Healer)]
    [InlineData((byte)0, JobRole.None)]
    public void UnknownJobFallsBackToTheSheetRole(byte sheetRole, JobRole expected)
        => Assert.Equal(expected, MemApiCombatFrameSnapshotSource.ToJobRole(null, sheetRole));

    [Fact]
    public void NonCombatJobKeepsTheEmptySheetRole()
        => Assert.Equal(JobRole.None, MemApiCombatFrameSnapshotSource.ToJobRole(JobId.Carpenter, 0));

    [Fact]
    public void OutOfRangeOrMissingSheetRoleIsUnknown()
    {
        Assert.Null(MemApiCombatFrameSnapshotSource.ToJobRole(null, 7));
        Assert.Null(MemApiCombatFrameSnapshotSource.ToJobRole(null, null));
    }
}
