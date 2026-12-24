using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Bard;

/// <summary>
/// 格莱杨拉波尔歼殛战 P3（雷击与幽灵列车）：上天停手留爆发、2/4 分钟爆发窗口与三轮全屏减伤/增疗。
/// </summary>
public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 54163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行（物理全屏/Lethal）：大地神的抒情恋歌抬血增疗，衔接上天转场", "P3 Unlimited Express (Physical Raidwide / Lethal) - Nature's Minne (party healing boost) [intermission]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无尽狂奔（物理全屏/Lethal）：行吟 15% 团减保命", "P3 Runaway Train (Physical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("冲击波（魔法全屏/High）：大地神的抒情恋歌辅助团血恢复", "P3 Shockwave (Magical Raidwide / High) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
