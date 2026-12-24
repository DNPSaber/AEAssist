using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 70497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命双体死刑 · 立式水浪 (TankBuster/Magical/Lethal) - 天眼通", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("双体AOE · 斗志昂扬 (Raidwide/Magical/High) - 天眼通", "P3 Divers' Dare (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45953_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("双蛇夺浪AOE · 火蛇夺浪 (Raidwide/Magical/High) - 天眼通", "P3 Firesnaking (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .Poll(PollTengentsu);
        plan.OnMechanic("p3_46464_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火浪死刑 · 炽焰冲击 (TankBuster/Physical/Low) - 天眼通", "P3 Hot Impact (Physical Tankbuster / Low) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("踏浪死刑 · 腾火踏浪 (TankBuster/Magical/High) - 天眼通", "P3 Hot Aerial (Magical Tankbuster / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P3 惊涛骇浪（全团击退）· 亲疏自行防击退", "P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 火浪回切 (Raidwide/Magical/High) - 天眼通", "P3 Cutback Blaze (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理死刑 · 深海冲击 (TankBuster/Physical/Lethal) - 牵制", "P3 Deep Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46564_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("踏浪分摊 · 腾水踏浪 (TankBuster/Magical/Medium) - 天眼通", "P3 Deep Aerial (Magical Tankbuster / Medium) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }

    private static bool PollTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ThirdEyeKey) is not { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            return false;

        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }
}
