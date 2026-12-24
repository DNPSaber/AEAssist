using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 26808);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40284_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 真夜舞蹈1（连段致命死刑交水流幕）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_40285_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 真夜舞蹈2（连段致命死刑交神祝祷）", "P4 Somber Dance (Physical Tankbuster / Lethal) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 无尽顿悟1（双体分摊致命AOE交全大赦）", "P4 Morn Afah (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 时间结晶黑暗暴风（致命AOE交节制）", "P4 Dark Aero III (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [2 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_40241_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 时间结晶圣龙气息（致命死刑交神祝祷）", "P4 Longing of the Lost (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_40289_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 时间结晶碎灵一击（死刑交水流幕）", "P4 Spirit Taker (Physical Tankbuster / Medium) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 无尽顿悟2（转P5前致命AOE交全大赦）", "P4 Morn Afah (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
    }
}
