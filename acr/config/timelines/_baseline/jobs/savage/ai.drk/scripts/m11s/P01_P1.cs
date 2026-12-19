using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.DarkKnight;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46085_1", TimelineAnchor.Impact, leadMs: 764, windowMs: 2000)
            .Note("开场物理死刑 (TankBuster/Physical/High) - 至黑之夜", "P1 Attack (Physical Tankbuster / High) - The Blackest Night (personal shield) [opener, tank swap, 2 hits]")
            .UseCommand("mit.self.blackest_night");
        plan.OnMechanic("p1_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (Raidwide/Physical/Lethal) - 雪仇", "P1 Crown of Arcadia (Physical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("Boss 物理普攻 (TankBuster/Physical/Low) - 献奉", "P1 Attack (Physical Tankbuster / Low) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46085_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("Boss 物理重击 (TankBuster/Physical/High) - 铁壁", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
    }
}
