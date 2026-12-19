using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.OnMechanic("p3_18529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 重罚神判（时停期魔力充足时开启黑盾）", "P3 Plaint of Severity (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 神罚射线（高伤魔法死刑开弃明投暗）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [tank swap]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_19072_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 神罚射线（魔力充足时叠加黑盾）", "P3 Chastening Heat (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_19074_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P3 圣炎（提前开铁壁覆盖后续平A）", "P3 Divine Spear (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_19074_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 圣炎（叠加暗影墙减伤）", "P3 Divine Spear (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_18812_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（死刑期平A交行尸走肉）", "P3 Attack (Physical Tankbuster / High) - Living Dead (invuln) [tank swap, 2 hits]")
            .UseCommand("mit.self.living_dead");
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
