using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Pictomancer;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 23384);
        plan.AllowBurstWindow("p2", 123384, 139313);

        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 欧米茄陨石流星（Magical/MultiHit/Lethal） · 昏乱(魔法) · 法系90s团减", "[D4] P2 Optimized Meteor (Magical MultiHit / Lethal) - Addle (Magical) - caster 90s party mit")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P2 宇宙记忆（Magical/Raidwide/Lethal） · 坦培拉彩画(群体盾·Lv88可用)", "[D4] P2 Cosmo Memory (Magical Raidwide / Lethal) - Tempera Grassa (party shield - Lv88)")
            .UseCommand("mit.party.tempera_grassa")
            .RetryUntilWindowEnd();
    }
}
