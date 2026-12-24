using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（开场致命AOE交雪仇）", "P1 Mistral Song (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_1", TimelineAnchor.Impact, leadMs: 5000, windowMs: 2000)
            .Note("P1 下行突风（物理死刑提前开铁壁覆盖后续气旋）", "P1 Downburst (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 气旋（魔法死刑开弃明投暗）", "P1 Cyclone (Magical Tankbuster / High) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11077_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P1 气旋（魔力充足时叠加黑盾）", "P1 Cyclone (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p1_11077_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P1 气旋（上天期间魔法死刑开奉献）", "P1 Cyclone (Magical Tankbuster / High) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之啸（高伤魔法AOE交暗黑布道）", "P1 Mistral Shriek (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11093_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 大气爆发（觉醒致命AOE交雪仇）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11083_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 寒风之歌（美杜莎前高伤魔法AOE开弃明投暗自保）", "P1 Mistral Song (Magical Raidwide / High) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_11088_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 下行突风（转阶段前魔力充足时开启黑盾）", "P1 Downburst (Physical Tankbuster / High) - The Blackest Night (poll until MP ready)")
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
