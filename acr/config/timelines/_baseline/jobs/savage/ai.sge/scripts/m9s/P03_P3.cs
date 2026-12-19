using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 97091, 117091);

        plan.OnMechanic("p3_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全场杀伤 (Raidwide/High) · 泛海马全团多层盾", "P3 Crowd Kill (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p3_45935_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (Raidwide/Lethal) · 坚角清汁强力群减", "P3 Finale Fatale (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_47048_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("闭幕曲后平A (TankBuster/Low) · 白牛清汁单减抬血", "P3 Attack (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_45970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("以太流失死刑 (TankBuster/High) · 海马单体多层盾", "P3 Aetherletting (Magical Tankbuster / High) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p3_45970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("以太流失连击 (MultiHit/High) · 整体论群盾+10%群减", "P3 Aetherletting (Magical Multi-Hit / High) - Holos (party heal, shield & 10% mitigation) [6 hits]")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p3_47048_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("平A稳血 (TankBuster/Low) · 混合强化受疗", "P3 Attack (Magical Tankbuster / Low) - Krasis (single-target healing boost) [2 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p3_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P3 Hardcore (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p3_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("共振波 (MultiHit/Medium) · 坚角清汁覆盖多段伤害", "P3 Blast Beat (Magical Multi-Hit / Medium) - Kerachole (party 10% mitigation & regen) [8 hits]")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_45938_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("贪欲无厌 (Raidwide/High) · 坚角清汁全团减伤", "P3 Insatiable Thirst (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p3_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/High) · 泛海马全团多层盾", "P3 Sadistic Screech (Magical Raidwide / High) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
    }
}
