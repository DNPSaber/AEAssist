using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.HoldBurstWindow("p2", 0, 3384);
        plan.AllowBurstWindow("p2", 3384, 18384);
        plan.AllowBurstWindow("p2", 123384, 138384);

        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P2 太阳射线（双体起手双T死刑提前开暗影墙）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [opener]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 太阳射线（魔法死刑开弃明投暗）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_32362_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P2 太阳射线（魔力充足时叠加黑盾）", "P2 Solar Ray (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_32363_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("P2 太阳射线（必要时交行尸走肉）", "P2 Solar Ray (Magical Tankbuster / Lethal) - Living Dead (invuln)")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p2_31742_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击（双体平A开铁壁）", "P2 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_31742_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 攻击（一运后平A开奉献）", "P2 Attack (Physical Tankbuster / High) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_31743_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻击（魔力充足时开启黑盾）", "P2 Attack (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 5 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_31528_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 盾连击S（二运后引导魔力充足时开启黑盾）", "P2 Beyond Defense (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_31538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 欧米茄陨石流星（致命连发交雪仇）", "P2 Optimized Meteor (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [3 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_31524_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 宇宙记忆（转场前致命AOE交暗黑布道）", "P2 Cosmo Memory (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation) [pre-intermission]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
