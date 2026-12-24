using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 37091, 45091);
        plan.AllowBurstWindow("p3", 97091, 112091);

        plan.OnMechanic("p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全场杀伤 (Raidwide/Magical/High) - 暗黑布道", "P3 Crowd Kill (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (Raidwide/Magical/Lethal) - 雪仇", "P3 Finale Fatale (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("以太流失 (TankBuster/Magical/High) - 献奉", "P3 Aetherletting (Magical Tankbuster / High) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Magical/Lethal) - 献奉", "P3 Hardcore (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2200, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Magical/Lethal) - 弃明投暗", "P3 Hardcore (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("贪欲无厌 (Raidwide/Magical/High) - 雪仇", "P3 Insatiable Thirst (Magical Raidwide / High) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/Magical/High) - 暗黑布道", "P3 Sadistic Screech (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }
}
