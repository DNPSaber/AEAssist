using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 49682, 57682);
        plan.HoldBurstWindow("p3", 64618, 84311);

        plan.OnMechanic("p3_26811_1", TimelineAnchor.Impact, leadMs: 1114, windowMs: 2000)
            .Note("P3 攻击（双龙眼起手魔力充足时开启黑盾）", "P3 attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [opener, tank swap, 4 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 苦闷怒嚎（开场AOE交雪仇）", "P3 Resentment (Magical Raidwide / High) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26811_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（开铁壁覆盖双T平A）", "P3 attack (Physical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26817_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 核爆灾祸（撞球高伤魔法伤害交暗黑布道）", "P3 Flare Nova (Magical Multi-Hit / High) - Dark Missionary (party magic mitigation) [3 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26811_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（魔力充足时开启黑盾）", "P3 attack (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_26820_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 幻象冲（第1次连线冲锋魔力充足时开启黑盾）", "P3 Mirage Dive (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_26820_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 幻象冲（第2次连线冲锋开奉献）", "P3 Mirage Dive (Physical Tankbuster / High) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_26811_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 攻击（开暗影墙覆盖后续平A与冲锋）", "P3 attack (Physical Tankbuster / Low) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
