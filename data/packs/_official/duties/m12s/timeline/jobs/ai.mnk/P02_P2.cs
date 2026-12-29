using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Monk;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 54849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 174849);

        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1] 补天之手 (Raidwide/Magical/Lethal) · 真言群疗增效（D1/D2通用）", "[D1] The Fixer (Magical Raidwide / Lethal) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 喋血 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] Slaughtershed (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1] 喋血 (Raidwide/Magical/Lethal) · 真言群疗增效（D1/D2通用）", "[D1] Slaughtershed (Magical Raidwide / Lethal) - Mantra (party heal boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 喋血 (Raidwide/Magical/Lethal) · 金刚极意个人减伤", "[D1/D2] Slaughtershed (Magical Raidwide / Lethal) - Riddle of Earth (personal mit)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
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
