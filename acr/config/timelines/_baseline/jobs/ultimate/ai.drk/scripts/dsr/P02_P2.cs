using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 46317, 54317);
        plan.AllowBurstWindow("p2", 73845, 88845);
        plan.AllowBurstWindow("p2", 106317, 114317);

        plan.OnMechanic("p2_26388_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳（1塔阶段致命魔法AOE开弃明投暗自保）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26382_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P2 黑暗高跳（1塔阶段魔力充足时开启黑盾）", "P2 Dark High Jump (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_26383_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P2 黑暗破碎冲（2塔阶段提前开铁壁）", "P2 Dark Spineshatter Dive (Physical Tankbuster / Medium) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26384_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 黑暗回避跳跃（2塔阶段开暗影墙）", "P2 Dark Elusive Jump (Physical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26385_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 黑暗龙炎冲（魔力充足时开启黑盾）", "P2 Darkdragon Dive (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_26388_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 暴君之瞳（3塔后致命AOE交雪仇）", "P2 Eye of the Tyrant (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26416_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻击（四塔期魔力充足时开启黑盾）", "P2 attack (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 追魂炮（致命分摊死刑开奉献）", "P2 Soul Tether (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_26396_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P2 追魂炮（魔力充足时叠加黑盾）", "P2 Soul Tether (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_26416_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻击（拉线后平A交行尸走肉）", "P2 attack (Magical Tankbuster / Medium) - Living Dead (invuln) [4 hits]")
            .UseCommand("mit.self.living_dead");
        plan.OnMechanic("p2_26416_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻击（狂暴前魔力充足时开启黑盾）", "P2 attack (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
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
