using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Samurai;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 94849, 102849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 补天之手 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] The Fixer (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p2_46237_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 极饿伸展 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Ravenous Reach (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p2_47558_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 溅血 (Raidwide/Magical/High) · 天眼通个人减伤", "[D1/D2] Splattershed (Magical Raidwide / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 喋血 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] Slaughtershed (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 喋血 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Slaughtershed (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 喋血 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Slaughtershed (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (P2末尾击退) · 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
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
