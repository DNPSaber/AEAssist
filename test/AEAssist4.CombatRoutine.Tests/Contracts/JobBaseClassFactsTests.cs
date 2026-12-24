using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证基础职业到固定特职的映射。
public sealed class JobBaseClassFactsTests
{
    [Theory]
    [InlineData(JobId.Gladiator, JobId.Paladin)]
    [InlineData(JobId.Pugilist, JobId.Monk)]
    [InlineData(JobId.Marauder, JobId.Warrior)]
    [InlineData(JobId.Lancer, JobId.Dragoon)]
    [InlineData(JobId.Archer, JobId.Bard)]
    [InlineData(JobId.Conjurer, JobId.WhiteMage)]
    [InlineData(JobId.Thaumaturge, JobId.BlackMage)]
    [InlineData(JobId.Arcanist, JobId.Summoner)]
    [InlineData(JobId.Rogue, JobId.Ninja)]
    public void BaseClassResolvesToFixedJob(JobId baseClass, JobId job)
    {
        Assert.Equal(job, JobBaseClassFacts.Resolve(baseClass));
        Assert.True(JobBaseClassFacts.IsBaseClass(baseClass));
        Assert.False(JobBaseClassFacts.IsBaseClass(job));
        Assert.NotEqual(baseClass, job);
    }

    [Theory]
    [InlineData(JobId.Monk)]
    [InlineData(JobId.Scholar)]
    [InlineData(JobId.Machinist)]
    [InlineData(JobId.Carpenter)]
    [InlineData(JobId.Miner)]
    [InlineData((JobId)9000)]
    public void OtherJobIdsAreUnaffected(JobId job)
    {
        Assert.Equal(job, JobBaseClassFacts.Resolve(job));
        Assert.False(JobBaseClassFacts.IsBaseClass(job));
    }

    [Theory]
    [InlineData(JobId.Arcanist, JobId.Summoner)]
    [InlineData(JobId.Pugilist, JobId.Monk)]
    [InlineData(JobId.Gladiator, JobId.Paladin)]
    public void BaseClassNeverResolvesToItself(JobId baseClass, JobId job)
    {
        Assert.Equal(job, JobBaseClassFacts.Resolve(baseClass));
        Assert.NotEqual(baseClass, JobBaseClassFacts.Resolve(baseClass));
    }
}
