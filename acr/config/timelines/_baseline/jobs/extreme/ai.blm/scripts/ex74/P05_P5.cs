using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.BlackMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 36718);
        plan.AllowBurstWindow("p5", 136718, 156718);

        plan.OnMechanic("p5", "p5_45669_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P5 掉落 (物理2连全屏/高伤) · 魔罩AoE护盾", "[D4] P5 Plummet (Physical Raidwide/High, 2 hits) - Manaward (AoE)")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd()
            .Confirm("manaward", timeoutMs: 4000, phaseBound: true);
    }
}
