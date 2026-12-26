using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Samurai;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 补天之手 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] The Fixer (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 细胞轰炸 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Fourth-wall Fusion (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 细胞轰炸 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Fourth-wall Fusion (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 补天之手 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] The Fixer (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 溅血 (Raidwide/Magical/High) · 天眼通个人减伤", "[D1/D2] Splattershed (Magical Raidwide / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }

    private static void TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
