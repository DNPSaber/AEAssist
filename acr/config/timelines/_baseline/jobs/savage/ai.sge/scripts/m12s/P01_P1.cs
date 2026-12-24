using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (Raidwide/Lethal) · 坚角清汁强力群减", "P1 The Fixer (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变第一击 (TankBuster/High) · 海马单体多层盾", "P1 Mortal Slayer (Magical Tankbuster / High) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变第二击 (TankBuster/High) · 混合强化受疗", "P1 Mortal Slayer (Magical Tankbuster / High) - Krasis (single-target healing boost) [2 hits]")
            .UseCommand("mit.ally.krasis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("致命灾变终击 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸第一波 (Raidwide/Lethal) · 坚角清汁全团减伤", "P1 Fourth-wall Fusion (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脏腑爆裂 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P1 Visceral Burst (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47545_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞轰炸第二波 (Raidwide/High) · 哲学增疗与全团HOT稳血", "P1 Fourth-wall Fusion (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手 (Raidwide/Lethal) · 泛海马全团多层盾", "P1 The Fixer (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("细胞爆炸第一击 (TankBuster/High) · 白牛清汁单体减伤", "P1 Dramatic Lysis (Magical Tankbuster / High) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞爆炸第二击 (TankBuster/High) · 混合强化受疗", "P1 Dramatic Lysis (Magical Tankbuster / High) - Krasis (single-target healing boost) [2 hits]")
            .UseCommand("mit.ally.krasis")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("细胞爆炸第三击 (TankBuster/High) · 海马单体多层盾", "P1 Dramatic Lysis (Magical Tankbuster / High) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("溅血 (Raidwide/High) · 整体论群盾+10%群减", "P1 Splattershed (Magical Raidwide / High) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
    }
}
