using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Bard;

/// <summary>
/// 恩欧歼殛战 P3（恩欧 后半）：续接 4 分钟爆发与 6 分钟爆发，覆盖至高无上、回归重波动与爆炸多段掉血。
/// </summary>
public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 13125);
        plan.AllowBurstWindow("p3", 113125, 133125);

        plan.OnMechanic("p3_49972_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("至高无上（魔法全屏/High）：大地神的抒情恋歌辅助团血恢复", "P3 Almagest (Magical Raidwide / High) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动（魔法全屏/Lethal）：行吟 15% 团减保命", "P3 Great Return to Nothing (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_50006_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("爆炸（魔法多段/High）：大地神的抒情恋歌覆盖连续爆炸掉血", "P3 Burst (Magical Multi-Hit / High) - Nature's Minne (party healing boost) [3 hits]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
