using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Paladin;

public sealed class P06_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);
        plan.AllowBurstWindow("p5", 72470, 80470);

        plan.OnMechanic("p5_47892_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 究极连击 #1（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P5 Ultima Raidwide #1 (47892) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 机制AOE #2（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P5 Mech Raidwide #2 (47905) (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[MT] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 武装戍卫 · 武装戍卫", "[MT] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Passage of Arms - Passage of Arms")
            .UseCommand("mit.party.passage_of_arms")
            .RetryUntilWindowEnd()
            .Confirm("passage-of-arms", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[ST] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 雪仇 · 错峰雪仇", "[MT] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal - staggered Reprisal")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] P5 扑腾腾究极（Magical/Raidwide/Lethal）· 圣光幕帘 · 错峰90s团减", "[ST] P5 Ultima Upsurge (Magical Raidwide / Lethal) - Divine Veil - staggered 90s party mit")
            .UseCommand("mit.party.divine_veil")
            .RetryUntilWindowEnd()
            .Confirm("divine-veil", timeoutMs: 4000, phaseBound: true);
    }
}
