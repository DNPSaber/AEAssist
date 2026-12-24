using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Bard;

/// <summary>
/// 恩欧歼殛战 P1（恩欧 前半）：开场与 2 分钟爆发窗口，以及三轮致死全屏 AoE 的行吟/恋歌分配。
/// </summary>
public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_49984_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("回归重波动（魔法全屏/Lethal）：行吟 15% 团减保命", "P1 Great Return to Nothing (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50044_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深度冻结（魔法全屏/Lethal）：行吟转好后覆盖高伤全屏", "P1 Deep Freeze (Magical Raidwide / Lethal) - Troubadour (party mitigation) [2 hits]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50049_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("流星雨（魔法全屏/Lethal）：大地神的抒情恋歌增疗，衔接 P1 末转场前团血", "P1 Meteorain (Magical Raidwide / Lethal) - Nature's Minne (party healing boost) [pre-intermission]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
