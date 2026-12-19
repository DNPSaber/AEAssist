using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74607, 94607);
        plan.AllowBurstWindow("p4", 194607, 214607);

        plan.OnMechanic("p4_45963_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("掉落 (TankBuster/Medium) · 白牛清汁单体减伤", "P4 Plummet (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (Raidwide/High) · 坚角清汁全团减伤", "P4 Killer Voice (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (Raidwide/High) · 整体论群盾+10%群减", "P4 Killer Voice (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p4_47048_5", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("转阶段前平A (TankBuster/Low) · 白牛清汁稳血", "P4 Attack (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/High) · 坚角清汁全团减伤", "P4 Sadistic Screech (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_45933_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全场杀伤 (Raidwide/High) · 哲学增疗与全团HOT", "P4 Crowd Kill (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia");
        plan.OnMechanic("p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命的闭幕曲 (Raidwide/Lethal) · 坚角清汁强力群减", "P4 Finale Fatale (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_45978_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血棘鞭打 (TankBuster/Low) · 混合强化受疗", "P4 Blood Lash (Magical Tankbuster / Low) - Krasis (single-target healing boost) [3 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p4_45982_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散 (Raidwide/High) · 泛海马全团多层盾兼顾后续音速集聚", "P4 Ultrasonic Spread (Magical Raidwide / High) - Panhaima (party multi-stack shield) [2 hits]")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p4_47235_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("音速流散死刑 (TankBuster/Lethal) · 白牛清汁单减抬血", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_45983_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速集聚 (Raidwide/High) · 坚角清汁全团减伤", "P4 Ultrasonic Amp (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p4_47235_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("音速流散死刑 (TankBuster/Lethal) · 海马单体多层盾", "P4 Ultrasonic Spread (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("血锁牢狱 (Raidwide/High) · 整体论群盾+10%群减", "P4 Bloody Bondage (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation) [2 hits]")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p4_47048_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘平A (TankBuster/Low) · 混合强化受疗", "P4 Attack (Magical Tankbuster / Low) - Krasis (single-target healing boost) [finale, 2 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p4_45987_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("爆炸死刑 (TankBuster/High) · 白牛清汁单体减伤", "P4 Explosion (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("粗暴之雨 (Raidwide/Medium) · 坚角清汁收尾减伤", "P4 Brutal Rain (Magical Raidwide / Medium) - Kerachole (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.kerachole");
    }
}
