using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.WhiteMage;

public sealed class P04_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 104071, 119071);

        plan.OnMechanic("p3_31573_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 你好世界（转场致命AOE交全大赦）", "P3 Hello, World (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost) [intermission]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 开场平砍（死刑保护交水流幕）", "P3 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [opener, tank swap, 4 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_31744_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 第一次严重错误期平砍（死刑交神祝祷）", "P3 Attack (Physical Tankbuster / High) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 第三轮严重错误同步（分摊炸线交全大赦）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Plenary Indulgence (party AoE heal boost) [2 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p3_31744_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 第三轮平砍（坦克保护交神祝祷）", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p3_31744_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 第四轮平砍（死刑保护交水流幕）", "P3 Attack (Physical Tankbuster / High) - Aquaveil (single-target mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误收尾（致命全屏AOE交节制）", "P3 Critical Error (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost) [finale]")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 狂暴前平砍（死刑交神祝祷）", "P3 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison");
    }
}
