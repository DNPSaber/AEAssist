using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("开场死刑 · 攻击 (TankBuster/Physical/High) - 牵制", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 魅亡之音 (Raidwide/Magical/High) - 天眼通", "P1 Killer Voice (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45942_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("连续分摊 · 共振波 (MultiHit/Magical/Medium) - 天眼通", "P1 Blast Beat (Magical Multi-Hit / Medium) - Tengentsu (personal mitigation) [12 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("转阶段AOE · 施虐的尖啸 (Raidwide/Magical/High) - 天眼通", "P1 Sadistic Screech (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
