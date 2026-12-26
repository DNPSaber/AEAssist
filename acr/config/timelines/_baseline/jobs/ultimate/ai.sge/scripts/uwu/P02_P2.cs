using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Sage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 33525);

        plan.OnMechanic("p2", "p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 坚角清汁 (Lv78+)", "[H2] Hellfire - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 地狱之火炎 · 坚角清汁 (Lv78+)", "[H2] Hellfire - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈焰焚烧 · 白牛清汁 (MT)", "[H2] Incinerate - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 地狱之火炎 · 坚角清汁 (Lv78+)", "[H1] Hellfire - Kerachole (Lv78+)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈焰焚烧 · 白牛清汁 (MT)", "[H1] Incinerate - Taurochole (mt)")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 火神爆裂 · 沉稳咏唱防击退", "[H1] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 火神爆裂 · 沉稳咏唱防击退", "[H2] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }
}
