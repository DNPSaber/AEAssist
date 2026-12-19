using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);

        plan.OnMechanic("p1_45716_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("开场死刑：神祝祷单保坦克", "P1 unknown_b294 (Magical Tankbuster / Low) - Aquaveil (single-target mitigation) [opener, 3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p1_45716_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("前期死刑：神赐之息预铺护盾", "P1 unknown_b294 (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p1_45670_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("超增压急行击退：沉稳咏唱防击退", "P1 Dead Man's Express (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p1_45680_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("无控急行致命全屏：提前放置礼仪之铃", "P1 Unlimited Express (Physical Raidwide / Lethal) - Liturgy of the Bell (party reactive heal)")
            .UseCommand("mit.party.liturgy")
            .Confirm("liturgy-of-the-bell", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45716_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("转场前死刑：神赐之息预铺护盾", "P1 unknown_b294 (Magical Tankbuster / Low) - Divine Benison (single-target shield) [pre-intermission]")
            .UseCommand("mit.ally.benison");
    }
}
