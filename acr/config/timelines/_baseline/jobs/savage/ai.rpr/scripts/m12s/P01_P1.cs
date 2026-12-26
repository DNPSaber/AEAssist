using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ArcaneCrestKey = new("arcane-crest");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 145000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 补天之手 (Raidwide/Magical/Lethal) · 神秘纹个人减伤", "[D1/D2] The Fixer (Magical Raidwide / Lethal) - Arcane Crest (personal mit)")
            .Run(TryArcaneCrest);
        plan.OnMechanic("p1_46254_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 细胞轰炸 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Fourth-wall Fusion (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 补天之手 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] The Fixer (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 补天之手 (Raidwide/Magical/Lethal) · 神秘纹个人减伤", "[D1/D2] The Fixer (Magical Raidwide / Lethal) - Arcane Crest (personal mit)")
            .Run(TryArcaneCrest);
        plan.OnMechanic("p1_47558_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 溅血 (Raidwide/Magical/High) · 神秘纹个人减伤", "[D1/D2] Splattershed (Magical Raidwide / High) - Arcane Crest (personal mit)")
            .Run(TryArcaneCrest);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }

    private static void TryArcaneCrest(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ArcaneCrestKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.arcane_crest");
    }
}
