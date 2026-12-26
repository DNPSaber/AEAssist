using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Monk;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 无尽轮回（Magical/Raidwide/Lethal）· 真言", "[D1] P6 Akh Afah (Magical Raidwide / Lethal) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27974_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 死亡轮回（Magical/Raidwide/High）· 金刚极意", "[D2] P6 Akh Morn (Magical Raidwide / High) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_26810_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 苦闷怒嚎（Magical/Raidwide/High）· 真言", "[D1] P6 Resentment (Magical Raidwide / High) - Mantra")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }
}
