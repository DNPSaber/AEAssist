using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Machinist;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6_670, 77_913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 197_913, 212_913);
        plan.AllowBurstWindow("p6", 317_913, 332_913);

        plan.OnMechanic("p6", "p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判 #1（未来观测α高伤AOE交策动）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p6", "p6_18577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 诛罚 #1（双T致命死刑交武装解除）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连 #1（大圈分散致命AOE交策动）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18579_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 加重诛罚 #3（尾段致命死刑交武装解除）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [finale, tank swap, 3 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
