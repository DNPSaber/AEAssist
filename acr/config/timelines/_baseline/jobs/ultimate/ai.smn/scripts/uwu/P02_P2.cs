using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 31525);
        plan.AllowBurstWindow("p2", 52656, 60656);

        plan.OnMechanic("p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 地狱之火炎 · 昏乱（魔法）", "[D4] Hellfire - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 地狱之火炎 · 守护之光（AOE自保）", "[D4] Hellfire - Radiant Aegis (AoE only)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 火神爆裂 · 沉稳咏唱防击退", "[D4] Vulcan Burst - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }
}
