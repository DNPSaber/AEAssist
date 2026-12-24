using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.WhiteMage;

public sealed class P05_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 73898, 88898);
        plan.AllowBurstWindow("p4", 193898, 208898);

        plan.OnMechanic("p4_47858_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双王开场AOE（高伤全屏交全大赦）", "P4 _rsv_47858_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost) [opener]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47884_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑1A（致命死刑交水流幕）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47884_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑1B（致命死刑交神祝祷）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47864_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 连段多段AOE1（致命伤害交节制）", "P4 _rsv_47864_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Temperance (party mitigation & healing boost) [8 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47884_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑2A（致命死刑交神祝祷）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47884_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑2B（致命死刑交水流幕）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47884_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑3A（致命死刑交神祝祷）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47868_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 连续多段AOE2（致命伤害交全大赦）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Plenary Indulgence (party AoE heal boost) [3 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47884_9", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑4A（致命死刑交水流幕）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47884_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 死刑4B（致命死刑交神祝祷）", "P4 _rsv_47884_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47868_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 连续多段AOE3（致命伤害交节制）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Multi-Hit / Lethal) - Temperance (party mitigation & healing boost) [3 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd()
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_47868_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 末段死刑（致命伤害交神祝祷）", "P4 _rsv_47868_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47875_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 软狂暴致命AOE（全屏伤害交全大赦）", "P4 _rsv_47875_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_47856_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 软狂暴致命死刑（坦克保护交水流幕）", "P4 _rsv_47856_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
    }
}
