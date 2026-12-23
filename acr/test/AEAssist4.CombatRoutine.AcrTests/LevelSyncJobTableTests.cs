using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>全职业技能表等级数据不变量：按等级暴露的动作、重复项与替换边目标的一致性。</summary>
public sealed class LevelSyncJobTableTests
{
    public static TheoryData<JobId, byte> Jobs { get; } = new()
    {
        { JobId.Astrologian, 100 },
        { JobId.Bard, 100 },
        { JobId.Beastmaster, 50 },
        { JobId.BlackMage, 100 },
        { JobId.BlueMage, 80 },
        { JobId.Dancer, 100 },
        { JobId.DarkKnight, 100 },
        { JobId.Dragoon, 100 },
        { JobId.Gunbreaker, 100 },
        { JobId.Machinist, 100 },
        { JobId.Monk, 100 },
        { JobId.Ninja, 100 },
        { JobId.Paladin, 100 },
        { JobId.Pictomancer, 100 },
        { JobId.Reaper, 100 },
        { JobId.RedMage, 100 },
        { JobId.Sage, 100 },
        { JobId.Samurai, 100 },
        { JobId.Scholar, 100 },
        { JobId.Summoner, 100 },
        { JobId.Viper, 100 },
        { JobId.Warrior, 100 },
        { JobId.WhiteMage, 100 },
    };

    [Theory]
    [MemberData(nameof(Jobs))]
    public void ActionsForLevelExposeUnlockedActionsWithResolvableReplacementTargets(JobId job, byte maxLevel)
    {
        var world = JobCatalog.For(job)!.World;
        var maxById = world.ActionsForLevel(maxLevel).ToDictionary(static spec => spec.ActionId);
        for (var level = 1; level <= maxLevel; level++)
        {
            var seen = new HashSet<uint>();
            foreach (var spec in world.ActionsForLevel((byte)level))
            {
                Assert.True(spec.Level <= level, $"{job} L{level}: {spec.ActionId} requires level {spec.Level}.");
                Assert.True(seen.Add(spec.ActionId), $"{job} L{level}: duplicate ActionId {spec.ActionId}.");
                if (spec.ReplacementInto == 0)
                    continue;

                Assert.True(maxById.TryGetValue(spec.ReplacementInto, out var target),
                    $"{job} L{level}: replacement target {spec.ReplacementInto} missing at max level.");
                if (spec.ReplacementMinLevel > 0)
                {
                    Assert.True(spec.ReplacementMinLevel >= target.Level,
                        $"{job} L{level}: {spec.ActionId}→{spec.ReplacementInto} activates at {spec.ReplacementMinLevel} before target level {target.Level}.");
                }
            }
        }
    }
}
