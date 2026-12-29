using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1", "p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 魅亡之音 (魔法全屏/高伤) · 昏乱(魔法团减)", "[D4] P1 Killer Voice (Magical Raidwide/High) - Addle (magic party mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] 共振波 (魔法多段/中伤) · 魔罩个人护盾", "[D4] P1 Blast Beat (Magical MultiHit/Med, 12 hits) - Manaward (AoE personal shield)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }
}
