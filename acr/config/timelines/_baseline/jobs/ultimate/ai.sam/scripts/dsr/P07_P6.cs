using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TengentsuKey = new("tengentsu");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 46_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 无尽轮回（Magical/Raidwide/Lethal）· 心眼/天眼通", "[D1] P6 Akh Afah (Magical Raidwide / Lethal) - Tengentsu")
            .Run(TryTengentsu);
    }

    private static void TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, TengentsuKey))
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
