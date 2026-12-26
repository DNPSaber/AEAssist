using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Monk;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 93898);
        plan.AllowBurstWindow("p4", 133898, 141898);
        plan.AllowBurstWindow("p4", 193898, 213898);
        plan.AllowBurstWindow("p4", 253898, 261898);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 致命八段连击（Magical/MultiHit/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 致命八段连击（Magical/MultiHit/Lethal）· 真言", "[D1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 致命八段连击（Magical/MultiHit/Lethal）· 金刚极意", "[D1] P4 Lethal 8-Hit Multi (47864) (Magical MultiHit / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 致命三段AOE #1（Magical/MultiHit/Lethal）· 牵制 · 错峰牵制(条件5%魔减)", "[D2] P4 Lethal 3-Hit Multi #1 (47868) (Magical MultiHit / Lethal) - Feint - staggered Feint (conditional 5% magic mit)")
            .Run(TryFeint);

        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 致命三段AOE #2（Magical/MultiHit/Lethal）· 金刚极意", "[D2] P4 Lethal 3-Hit Multi #2 (47868) (Magical MultiHit / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
