using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Bard;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34_849, 54_849);
        plan.AllowBurstWindow("p2", 154_849, 174_849);

        plan.OnMechanic("p2", "p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 补天之手（分裂后高危全屏AOE交行吟）", "P2 The Fixer (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_46237_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 极饿伸展（高危全屏AOE交大地神增疗）", "P2 Ravenous Reach (Magical Raidwide / Lethal) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 喋血（第1次高危全屏AOE交行吟）", "P2 Slaughtershed (Magical Raidwide / Lethal) - Troubadour (party mitigation)")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 追猎重击（击退前交亲疏自行防击退）", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }
}
