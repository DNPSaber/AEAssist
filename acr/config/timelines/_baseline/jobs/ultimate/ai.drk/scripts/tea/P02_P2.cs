using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 32805, 40805);
        plan.AllowBurstWindow("p2", 92805, 107805);

        plan.OnMechanic("p2_18882_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P2 龙卷风（开场高伤魔法AOE开弃明投暗自保）", "P2 Whirlwind (Magical Raidwide / High) - Dark Mind (personal magic mitigation) [opener]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18487_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光子炮（致命多段判定交雪仇）", "P2 Photon (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [8 hits]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18496_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 冲击波（水雷处理全屏魔法AOE交暗黑布道）", "P2 Crashing Wave (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18497_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷（魔力充足时开启黑盾）", "P2 Crashing Thunder (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_18514_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 地雷爆炸（魔力充足时开启黑盾）", "P2 Hidden Mine (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_18497_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 冲击雷（二轮死刑开奉献）", "P2 Crashing Thunder (Magical Tankbuster / High) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18502_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 大火炎放射（魔力充足时开启黑盾）", "P2 Flarethrower (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_18882_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 龙卷风（高伤AOE交雪仇）", "P2 Whirlwind (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18497_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冲击雷（三轮死刑魔力充足时开启黑盾）", "P2 Crashing Thunder (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 双重火箭飞拳（致命双T死刑开奉献）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_18503_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 双重火箭飞拳（魔力充足时叠加黑盾）", "P2 Double Rocket Punch (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
