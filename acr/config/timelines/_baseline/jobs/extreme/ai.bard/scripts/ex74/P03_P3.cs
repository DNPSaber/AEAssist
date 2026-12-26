using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Bard;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 54163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3", "p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 无控急行 (物理全屏/致命) · 大地神增疗", "[D3] P3 Unlimited Express (Physical Raidwide/Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45645_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 无尽狂奔 (物理全屏/致命) · 行吟90s团减", "[D3] P3 Runaway Train (Physical Raidwide/Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3", "p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P3 冲击波 (魔法全屏/高伤) · 大地神增疗", "[D3] P3 Shockwave (Magical Raidwide/High) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
