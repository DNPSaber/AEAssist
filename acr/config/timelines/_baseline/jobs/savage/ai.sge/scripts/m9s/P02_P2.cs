using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 60866, 80866);

        plan.OnMechanic("p2_47048_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("棺材匠段平A (TankBuster/Low) · 白牛清汁稳T血线", "P2 Attack (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p2_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/High) · 坚角清汁覆盖全团AOE", "P2 Sadistic Screech (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p2_47048_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("棺材匠段平A (TankBuster/Low) · 混合强化坦克受疗", "P2 Attack (Magical Tankbuster / Low) - Krasis (single-target healing boost)")
            .UseCommand("mit.ally.krasis");
    }
}
