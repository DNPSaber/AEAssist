using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Monk;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 炽焰冲击（Physical/TankBuster/Lethal）· 牵制物理减伤", "[D1] P1 Hot Impact (Physical TankBuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 空中旋火（Magical/MultiHit/Medium）· 真言增疗", "[D1] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P1 火浪回切（Magical/Raidwide/High）· 金刚极意减伤", "[D1] P1 Cutback Blaze (Magical Raidwide / High) - Riddle of Earth (personal mitigation)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 空中旋火（Magical/MultiHit/Medium）· 真言增疗", "[D2] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Mantra (party healing boost)")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P1 火浪回切（Magical/Raidwide/High）· 金刚极意减伤", "[D2] P1 Cutback Blaze (Magical Raidwide / High) - Riddle of Earth (personal mitigation)")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);
    }
}
