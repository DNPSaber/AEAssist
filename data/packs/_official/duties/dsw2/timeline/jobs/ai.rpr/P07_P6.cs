using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Reaper;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ArcaneCrestKey = new("arcane-crest");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 51_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_29156_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 冲击波（Magical/Raidwide/High）· 神秘纹", "[D2] P6 Shockwave (Magical Raidwide / High) - Arcane Crest")
            .Run(TryArcaneCrest);
    }

    private static void TryArcaneCrest(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ArcaneCrestKey))
            ctx.InvokeCommand("mit.self.arcane_crest");
    }
}
