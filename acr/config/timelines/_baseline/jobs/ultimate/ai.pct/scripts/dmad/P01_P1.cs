using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Pictomancer;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆炸（全团致命魔法连击，交昏乱）", "P1 Explosion (Magical Multi-Hit / Lethal) - Addle (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 制裁之光#1（全团致命AOE，交坦培拉扩散团盾）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Tempera Grassa (party shield)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
