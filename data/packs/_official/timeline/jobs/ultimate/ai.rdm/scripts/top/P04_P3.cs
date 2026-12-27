using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.RedMage;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 0, 4071);
        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 124071);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 严重错误（Magical/Raidwide/Lethal） · 昏乱(魔法) · 法系90s团减", "[D4] P3 Critical Error (Magical Raidwide / Lethal) - Addle (Magical) - caster 90s party mit")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 严重错误（Magical/Raidwide/Lethal） · 抗魔领域(魔法)", "[D4] P3 Critical Error (Magical Raidwide / Lethal) - Magick Barrier (Magical)")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
