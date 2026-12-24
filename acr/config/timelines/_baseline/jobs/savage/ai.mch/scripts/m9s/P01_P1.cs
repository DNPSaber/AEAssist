using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Machinist;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5_000, 20_000);

        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 魅亡之音 — 全团魔法高伤，提前 3s 策动减伤", "P1 Killer Voice (Magical Raidwide / High) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 硬核之声 — 致命魔法死刑（2 连），提前 3s 武装解除降伤", "P1 Hardcore (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
