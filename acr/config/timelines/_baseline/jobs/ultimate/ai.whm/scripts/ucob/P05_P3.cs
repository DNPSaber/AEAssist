using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.WhiteMage;

public sealed class P05_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 92347, 100976);
        plan.AllowBurstWindow("p3", 212347, 218923);

        plan.OnMechanic("p3_9941_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（起手击飞死刑交神祝祷）", "P3 Flatten (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [opener]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（击飞死刑交神祝祷）", "P3 Flatten (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9919_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 进军黑炎（黑炎分散前交水流幕）", "P3 Hypernova (Magical Tankbuster / Low) - Aquaveil (single-target mitigation) [4 hits]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 进军十亿核爆（致命AOE交全大赦）", "P3 Gigaflare (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（三连吐息前交神祝祷）", "P3 Flare Breath (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9943_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑炎风暴之翼（双T死刑交神祝祷）", "P3 Tempest Wing (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 黑炎十亿核爆（致命AOE交节制）", "P3 Gigaflare (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（致命击飞死刑交水流幕）", "P3 Flatten (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9912_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 灾厄天崩地裂（致命AOE交全大赦）", "P3 Heavensfall (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（高伤死刑交神祝祷）", "P3 Flare Breath (Magical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9942_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 连击十亿核爆（致命AOE交节制）", "P3 Gigaflare (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [2 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9941_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 夷为平地（致命击飞死刑交水流幕）", "P3 Flatten (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p3_9940_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 核爆吐息（死刑交神祝祷）", "P3 Flare Breath (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
