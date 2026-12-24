using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 68497);

        plan.OnMechanic("p2_46101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重彗星 (Raidwide/Medium) · 坚角清汁全团减伤", "P2 Crushing Comet (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击 (Raidwide/High) · 整体论群盾+10%群减", "P2 Heavy Weight (Physical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁强力群减", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47082_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("统治的战舞 (Raidwide/High) · 哲学增疗与全团HOT", "P2 Dance of Domination (Physical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("霸王飓风 (MultiHit/High) · 泛海马全团多层盾", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击连续波 (Raidwide/High) · 坚角清汁覆盖两轮重打击", "P2 Heavy Weight (Physical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
