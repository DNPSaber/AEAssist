using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Summoner;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 21384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 昏乱(魔法) · 法系90s团减", "[D4] P2 Optimized Meteor (Magical MultiHit / Lethal) - Addle (Magical) - caster 90s party mit")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 守护之光(个人盾·非死刑)", "[D4] P2 Optimized Meteor (Magical MultiHit / Lethal) - Radiant Aegis (self shield - Raidwide)")
            .UseCommand("mit.self.radiant_aegis")
            .RetryUntilWindowEnd();
    }
}
