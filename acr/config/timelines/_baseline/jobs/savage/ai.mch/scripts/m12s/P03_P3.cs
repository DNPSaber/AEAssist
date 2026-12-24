using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Machinist;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34_849, 49_849);
        plan.AllowBurstWindow("p3", 154_849, 169_849);
        plan.AllowBurstWindow("p3", 274_849, 289_849);
        plan.AllowBurstWindow("p3", 394_849, 409_849);
        plan.AllowBurstWindow("p3", 514_849, 529_849);
        plan.AllowBurstWindow("p3", 634_849, 649_849);

        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 强力魔法 — 连段魔法高伤，提前 3s 策动减伤", "P3 Mighty Magic (Magical Multi-Hit / High) - Tactician (party mitigation) [4 hits]")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 魔力爆发 — 魔法高伤接重猛击，提前 3s 武装解除同步覆盖", "P3 Mana Burst (Magical Multi-Hit / High) - Dismantle (party mitigation) [3 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 境中奇焰 #2 — 致命魔法全团，提前 3s 策动减伤", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 魔力连击 #1 — 致命魔法死刑，提前 3s 武装解除降伤", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 林德布鲁姆陨石 — 致命魔法全团，提前 3s 策动减伤", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 境中奇梦 #2 — 致命魔法全团，提前 3s 策动减伤", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 魔力连击 #2 — 终盘致命魔法死刑，提前 3s 武装解除降伤", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [finale, tank swap, 2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
