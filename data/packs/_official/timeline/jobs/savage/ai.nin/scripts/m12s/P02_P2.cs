using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 喋血 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] Slaughtershed (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 喋血 (Raidwide/Magical/Lethal) · 残影个人减伤", "[D1/D2] Slaughtershed (Magical Raidwide / Lethal) - Shade Shift (personal mit)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (P2末尾击退) · 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }
}
