using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53172, 68172);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 时间压缩·绝（一运开场致命AOE交全大赦）", "P3 Ultimate Relativity (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [opener]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_40276_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑暗爆炎（连环判定死刑交水流幕）", "P3 Dark Fire III (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 黑色光环（致命死刑交神祝祷）", "P3 Black Halo (Physical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 暗夜舞蹈（二运引导死刑交水流幕）", "P3 Darkest Dance (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_40264_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 脉冲星前平砍（死刑交神祝祷）", "P3 Attack (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 脉冲星震波2（致命全屏AOE交节制）", "P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_40335_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 记忆终结（转P4狂暴致命AOE交全大赦）", "P3 Memory's End (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
    }
}
