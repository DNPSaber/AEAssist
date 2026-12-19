using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.RedMage;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 29052, 37052);
        plan.AllowBurstWindow("p5", 82235, 99023);

        plan.OnMechanic("p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运尾段寒风之啸（致命AOE交昏乱）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Addle (party magic mitigation) [finale]")
            .UseCommand("mit.party.addle")
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
