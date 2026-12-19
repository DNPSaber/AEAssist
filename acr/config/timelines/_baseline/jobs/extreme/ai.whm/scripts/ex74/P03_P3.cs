using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.HoldBurstWindow("p3", 28344, 34163);
        plan.AllowBurstWindow("p3", 34163, 49163);
        plan.AllowBurstWindow("p3", 154163, 164075);

        plan.OnMechanic("p3_45715_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("雷电爆发致命死刑：神祝祷单保", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_45680_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("无控急行致命全屏：节制全队减伤与增疗", "P3 Unlimited Express (Physical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p3_45715_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷电爆发致命死刑：神赐之息护盾", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_45693_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("以太射线死刑：神祝祷单保", "P3 Aetherial Ray (Magical Tankbuster / Low) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_45645_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("无尽狂奔致命全屏：全大赦减伤接群抬", "P3 Runaway Train (Physical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .Confirm("plenary-indulgence", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45716_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("幽灵列车后段死刑：神赐之息单保", "P3 unknown_b294 (Magical Tankbuster / Medium) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_45699_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("冲击波高伤全屏：节制覆盖长窗口减伤", "P3 Shockwave (Magical Raidwide / High) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45715_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷电爆发致命死刑：神祝祷单保", "P3 Lightning Burst (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
    }
}
