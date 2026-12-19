using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.WhiteMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 83430);

        plan.OnMechanic("p4_19080_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 一运结晶破碎（拉线期坦克保护交神祝祷）", "P4 Tetrashatter (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p4_18539_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 一运阿尔法之剑（落地前AOE交全大赦）", "P4 Alpha Sword (Physical Multi-Hit / High) - Plenary Indulgence (party AoE heal boost) [post-retarget, 3 hits]")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p4_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 一运后神罚射线（致命死刑交水流幕）", "P4 Chastening Heat (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p4_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 一运后圣炎（致命死刑交神祝祷）", "P4 Divine Spear (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p4_18517_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 二运激光战轮（击退前开沉稳咏唱）", "P4 Eye of the Chakram (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_18535_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 二运罪恶感（连击收尾交神祝祷）", "P4 Repentance (Magical Tankbuster / Medium) - Divine Benison (single-target shield) [finale, 2 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p4_19025_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 二运净化射线（高伤分摊AOE交全大赦）", "P4 Incinerating Heat (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p4_18812_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双百万神圣前平砍（坦克保护交水流幕）", "P4 Attack (Physical Tankbuster / Low) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双百万神圣（连续致命AOE交节制覆盖两发）", "P4 Mega Holy (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
    }
}
