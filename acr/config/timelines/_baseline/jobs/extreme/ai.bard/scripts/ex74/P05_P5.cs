using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Bard;

/// <summary>
/// 格莱杨拉波尔歼殛战 P5（脱轨捶打与终盘）：6/8 分钟爆发窗口与连续掉落全屏减伤/增疗。
/// </summary>
public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第1轮（物理全屏/High）：行吟 15% 团减覆盖", "P5 Plummet (Physical Raidwide / High) - Troubadour (party mitigation) [2 hits]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落第2轮（物理多段/High）：大地神的抒情恋歌增疗覆盖多段掉血", "P5 Plummet (Physical Multi-Hit / High) - Nature's Minne (party healing boost) [3 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
