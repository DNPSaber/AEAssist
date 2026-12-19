using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48497, 63497);
        plan.AllowBurstWindow("p2", 108497, 116497);

        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Physical/Lethal) - 雪仇", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46085_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 献奉", "P2 Attack (Physical Tankbuster / Low) - Oblation (10% mitigation) [3 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46116_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("霸王飓风 (MultiHit/Magical/High) - 暗黑布道", "P2 Eye of the Hurricane (Magical Multi-Hit / High) - Dark Missionary (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }
}
