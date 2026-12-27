using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.BlackMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 81785);
        plan.AllowBurstWindow("p6", 95967, 97913);
        plan.AllowBurstWindow("p6", 197913, 217913);
        plan.AllowBurstWindow("p6", 317913, 337913);

        plan.OnMechanic("p6_18573_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P6 群体断罪（Magical/MultiHit/Low）· 昏乱 · 昏乱(魔法)", "[D4] P6 Collective Reprobation (Magical MultiHit / Low) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P6 株连（Magical/Raidwide/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P6 Irresistible Grace (Magical Raidwide / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P6 株连（Magical/Raidwide/Lethal）· 魔罩", "[D4] P6 Irresistible Grace (Magical Raidwide / Lethal) - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd()
            .Confirm("manaward", timeoutMs: 4000, phaseBound: true);
    }
}
