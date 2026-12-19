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
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_46107_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击 (Raidwide/High) · 整体论群盾+10%群减", "P2 Heavy Weight (Physical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p2_46085_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("彗星后平A (TankBuster/Low) · 白牛清汁单体减伤", "P2 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Lethal) · 坚角清汁强力群减", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶后平A (TankBuster/Low) · 混合强化受疗", "P2 Attack (Physical Tankbuster / Low) - Krasis (single-target healing boost) [3 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p2_47082_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("统治的战舞 (Raidwide/High) · 哲学增疗与全团HOT", "P2 Dance of Domination (Physical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia");
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("霸王飓风 (MultiHit/High) · 泛海马全团多层盾", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Panhaima (party multi-stack shield) [4 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p2_46085_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("战舞后平A (TankBuster/Low) · 白牛清汁稳血", "P2 Attack (Physical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_46107_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重打击连续波 (Raidwide/High) · 坚角清汁覆盖两轮重打击", "P2 Heavy Weight (Physical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
    }
}
