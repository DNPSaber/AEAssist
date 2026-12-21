using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1", 101891, 152528);
        plan.AllowBurstWindow("p1", 152528, 167528);

        plan.OnMechanic("p1", "p1_25531_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 开场平A（死刑单保交深谋远虑之策）", "P1 attack (Physical Tankbuster / High) - Excogitation (single-target heal) [opener, tank swap, 2 hits]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p1", "p1_25541_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威 #1（死刑交生命回生法）", "P1 Ascalon's Might (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p1", "p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 雷枪穿天（分摊跑位交野战治疗阵）", "P1 Skyward Leap (Magical Multi-Hit / Lethal) - Sacred Soil (party 10% mitigation & regen) [3 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1", "p1_25551_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 邪龙魔炎（全屏魔法AOE交异想的幻光）", "P1 the Dragon's Rage (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p1", "p1_25542_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 古代爆震（落地致命AOE召唤炽天铺慰藉盾）", "P1 Ancient Quaga (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields) [post-retarget]")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p1", "p1_25543_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 天踵（致命换T死刑交深谋远虑之策）", "P1 Heavenly Heel (Physical Tankbuster / Lethal) - Excogitation (single-target heal) [tank swap]")
            .UseCommand("mit.ally.excogitation");
        plan.OnMechanic("p1", "p1_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 阿斯卡隆之威 #2（死刑交生命回生法）", "P1 Ascalon's Might (Physical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap, 3 hits]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p1", "p1_25571_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 圣杖神圣裂斩（分摊跑位交野战治疗阵）", "P1 Sacred Sever (Physical Multi-Hit / High) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1", "p1_25571_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 圣杖神圣裂斩（叠加疾风怒涛之计跑位减伤）", "P1 Sacred Sever (Physical Multi-Hit / High) - Expedient (party mitigation & sprint) [4 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p1", "p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);
        plan.OnMechanic("p1", "p1_25534_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 万物终结（致命全屏AOE交野战治疗阵）", "P1 Ultimate End (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p1", "p1_26377_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 灭绝之诗（转P2致命魔法AOE交异想的幻光）", "P1 Final Chorus (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p1", "p1_26416_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 尾段平A（死刑交深谋远虑之策）", "P1 attack (Magical Tankbuster / High) - Excogitation (single-target heal) [finale, tank swap, 3 hits]")
            .UseCommand("mit.ally.excogitation");
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 3500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
