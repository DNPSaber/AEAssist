using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 50029, 57928);

        plan.OnMechanic("p6_11137_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 以太炸弹（二运连环冲击交暗黑布道）", "P6 Aetheroplasm (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_11137_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 以太炸弹（二运撞球魔力充足时开启黑盾）", "P6 Aetheroplasm (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_11137_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 以太炸弹（二运撞球交行尸走肉）", "P6 Aetheroplasm (Magical Tankbuster / High) - Living Dead (invuln) [2 hits]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p6_11131_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 追踪射线（魔力充足时开启黑盾）", "P6 Homing Lasers (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
