using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey KrasisKey = new("krasis");
    private static readonly TimelineValue TargetBossTarget = TimelineValue.FromUtf8String("boss_target");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 坚角清汁（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Kerachole (H1 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 补天之手 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] The Fixer (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 致命灾变 (TankBuster/Magical/High) · 白牛清汁→mt", "[H1] Mortal Slayer (Magical TankBuster / High) - Taurochole -> mt")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46230_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 致命灾变 (TankBuster/Magical/High) · 白牛清汁→st", "[H2] Mortal Slayer (Magical TankBuster / High) - Taurochole -> st")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞轰炸 (Raidwide/Magical/Lethal) · 坚角清汁（H2轴）", "[H2] Fourth-wall Fusion (Magical Raidwide / Lethal) - Kerachole (H2 rotation)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 脏腑爆裂 (TankBuster/Magical/Lethal) · 海马→mt", "[H1] Visceral Burst (Magical TankBuster / Lethal) - Haima -> mt")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46294_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 脏腑爆裂 (TankBuster/Magical/Lethal) · 海马→st", "[H2] Visceral Burst (Magical TankBuster / Lethal) - Haima -> st")
            .UseCommand("mit.ally.haima", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 补天之手 (Raidwide/Magical/Lethal) · 整体论（H1轴）", "[H1] The Fixer (Magical Raidwide / Lethal) - Holos (H1 rotation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 补天之手 (Raidwide/Magical/Lethal) · 泛海马（H2轴）", "[H2] The Fixer (Magical Raidwide / Lethal) - Panhaima (H2 rotation)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 细胞爆炸 (TankBuster/Magical/High) · 白牛清汁→boss_target", "[H1] Dramatic Lysis (Magical TankBuster / High) - Taurochole -> boss_target")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞爆炸 (TankBuster/Magical/High) · 白牛清汁→boss_target", "[H2] Dramatic Lysis (Magical TankBuster / High) - Taurochole -> boss_target")
            .UseCommand("mit.ally.taurochole", "target", TimelineValue.FromUtf8String("boss_target"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 细胞爆炸 (TankBuster/Magical/High) · 混合→boss_target", "[H1] Dramatic Lysis (Magical TankBuster / High) - Krasis -> boss_target")
            .Run(TryKrasisBossTarget);
        plan.OnMechanic("p1_46260_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 细胞爆炸 (TankBuster/Magical/High) · 混合→boss_target", "[H2] Dramatic Lysis (Magical TankBuster / High) - Krasis -> boss_target")
            .Run(TryKrasisBossTarget);
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 溅血 (Raidwide/Magical/High) · 整体论（H2轴）", "[H2] Splattershed (Magical Raidwide / High) - Holos (H2 rotation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd();
    }

    private static void TryKrasisBossTarget(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, KrasisKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.ally.krasis", "target", TargetBossTarget);
    }
}
