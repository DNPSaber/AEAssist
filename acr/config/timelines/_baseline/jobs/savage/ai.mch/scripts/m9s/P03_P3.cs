using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Machinist;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97_091, 112_091);

        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 致命的闭幕曲 — 致命魔法全团，提前 3s 策动减伤", "P3 Finale Fatale (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 硬核之声 — 致命魔法死刑，提前 3s 武装解除降伤", "P3 Hardcore (Magical Tankbuster / Lethal) - Dismantle (party mitigation) [2 hits]")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 贪欲无厌 — 全团魔法高伤，提前 3s 策动减伤", "P3 Insatiable Thirst (Magical Raidwide / High) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
    }
}
