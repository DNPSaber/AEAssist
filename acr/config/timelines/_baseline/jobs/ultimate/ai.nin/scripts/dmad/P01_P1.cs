using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Ninja;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);
        plan.AllowBurstWindow("p1", 65_000, 73_000);
        plan.AllowBurstWindow("p1", 125_000, 140_000);
        plan.AllowBurstWindow("p1", 185_000, 193_000);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 爆炸（Magical/MultiHit/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D1] P1 Explosion (Magical MultiHit / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 爆炸（Magical/MultiHit/Lethal）· 残影", "[D1] P1 Explosion (Magical MultiHit / Lethal) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 制裁之光（Magical/Raidwide/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D2] P1 Light of Judgment (Magical Raidwide / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 制裁之光（Magical/Raidwide/Lethal）· 残影", "[D2] P1 Light of Judgment (Magical Raidwide / Lethal) - Shade Shift")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
