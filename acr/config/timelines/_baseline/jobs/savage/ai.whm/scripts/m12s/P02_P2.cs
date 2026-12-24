using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.WhiteMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("分裂灾变 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P2 Split Scourge (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (全场AOE/魔法·致命) · 节制 10% 团减+20% 增疗保命", "P2 The Fixer (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("极饿伸展 (全场AOE/魔法·致命) · 全大赦 10% 减伤并联动群疗", "P2 Ravenous Reach (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变 #1 (死刑/魔法·高伤) · 神祝祷预铺 15s 单体护盾", "P2 Mortal Slayer (Magical Tankbuster / High) - Divine Benison (single-target shield) [4 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变 #2 (死刑/魔法·致命) · 水流幕 15% 单体减伤", "P2 Mortal Slayer (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 #1 (全场AOE/魔法·致命) · 若礼仪之铃就绪则离体群抬保命", "P2 Slaughtershed (Magical Raidwide / Lethal) - Liturgy of the Bell fallback if ready")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血 #2 (全场AOE/魔法·致命) · 节制 10% 团减覆盖后续细胞轰炸", "P2 Slaughtershed (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (击退/物理·中伤) · 沉稳咏唱 6s 防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }
}
