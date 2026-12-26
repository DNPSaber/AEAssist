using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 空中旋火（Magical/MultiHit/Medium）· 泛海马全团多层盾", "[H2] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 火浪回切（Magical/Raidwide/High）· 坚角清汁10%减伤", "[H2] P1 Cutback Blaze (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 斗志昂扬（Magical/Raidwide/Medium）· 整体论群盾+10%减伤", "[H2] P1 Divers' Dare (Magical Raidwide / Medium) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 空中旋火（Magical/MultiHit/Medium）· 坚角清汁10%减伤", "[H1] P1 Alley-oop Inferno (Magical MultiHit / Medium) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 火浪回切（Magical/Raidwide/High）· 整体论群盾+10%减伤", "[H1] P1 Cutback Blaze (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 炽焰冲击（Physical/TankBuster/Lethal）· 白牛清汁10%减伤", "[H1] P1 Hot Impact (Physical TankBuster / Lethal) - Taurochole [target=mt]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 炽焰冲击（Physical/TankBuster/Lethal）· 白牛清汁10%减伤", "[H2] P1 Hot Impact (Physical TankBuster / Lethal) - Taurochole [target=st]")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1", "p1_46525_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] P1 浪顶炽火（Magical/TankBuster/High）· 混合强化受疗（就绪时）", "[H1] P1 Flame Floater (Magical TankBuster / High) - Krasis if ready [target=mt]")
            .Run(TryKrasisMt);

        plan.OnMechanic("p1", "p1_46525_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] P1 浪顶炽火（Magical/TankBuster/High）· 混合强化受疗（就绪时）", "[H2] P1 Flame Floater (Magical TankBuster / High) - Krasis if ready [target=mt]")
            .Run(TryKrasisMt);
    }

    private static void TryKrasisMt(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.ally.krasis", "target", TimelineValue.FromUtf8String("mt"));
    }
}
