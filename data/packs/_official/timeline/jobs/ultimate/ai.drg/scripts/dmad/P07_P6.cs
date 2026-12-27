using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Dragoon;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10607, 17636);
        plan.AllowBurstWindow("p6", 65472, 73472);
        plan.AllowBurstWindow("p6", 130607, 150607);
        plan.AllowBurstWindow("p6", 185472, 193472);
        plan.AllowBurstWindow("p6", 250607, 268472);

        plan.OnMechanic("p6_47937_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 二段多段AOE（Magical/MultiHit/High）· 牵制 · 错峰牵制(条件5%魔减)", "[D1] P6 Multi #2 (47937) (Magical MultiHit / High) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p6_47926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 究极连发 #2（Magical/Raidwide/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D2] P6 Ultima Spam #2 (47926) (Magical Raidwide / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
