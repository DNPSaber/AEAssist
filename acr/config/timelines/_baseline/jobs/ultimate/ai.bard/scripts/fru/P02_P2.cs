using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Bard;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 77_047, 97_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 224_787);

        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（开场致命AOE交行吟）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（二运开场致命AOE交行吟）", "P2 Light Rampant (Magical Raidwide / Lethal) - Troubadour (party mitigation) [opener]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（转场小怪狂暴致命AOE前交大地神增疗）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Nature's Minne (party healing boost) [intermission]")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（进P3转场致命AOE交行吟）", "P2 Junction (Magical Raidwide / Lethal) - Troubadour (party mitigation) [intermission]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
