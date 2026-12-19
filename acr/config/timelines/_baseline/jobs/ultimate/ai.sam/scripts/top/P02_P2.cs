using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3_384);
        plan.AllowBurstWindow("p2", 3_384, 18_384);
        plan.AllowBurstWindow("p2", 123_384, 138_384);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 太阳射线（开场致命死刑交天眼通）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31742_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 双体物理平A1（高伤死刑交牵制）", "P2 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31743_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 一运后攻击2（高伤死刑交天眼通）", "P2 Attack (Magical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 宇宙记忆（狂暴前致命全团AOE交天眼通）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
