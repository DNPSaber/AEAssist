using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 92047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 219787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 四剑斩（开场物理死刑魔力充足时开启黑盾）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [opener, tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P2 四剑斩（二段死刑提前开铁壁）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 四剑斩（二段死刑叠加暗影墙）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Shadowed Vigil (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（开场致命AOE交雪仇）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40185_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 闪光护甲（DD期间魔力充足时开启黑盾）", "P2 Shining Armor (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 神圣射线（镜子期致命AOE交暗黑布道）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（魔力充足时开启黑盾）", "P2 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40176_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（魔力充足时开启黑盾）", "P2 Attack (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40176_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（魔力充足时开启黑盾）", "P2 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（致命AOE交雪仇）", "P2 Light Rampant (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 攻撃（平A开奉献）", "P2 Attack (Physical Tankbuster / Medium) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光流侵蚀（光爆期魔力充足时开启黑盾）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [8 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40217_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 光爆（高伤魔法AOE开弃明投暗自保）", "P2 Powerful Light (Magical Raidwide / High) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind");
        plan.OnMechanic("p2_40176_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 攻撃（魔力充足时开启黑盾）", "P2 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（转冰晶前致命AOE交暗黑布道）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary");
        plan.OnMechanic("p2_40257_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 严冬射线（魔力充足时开启黑盾）", "P2 Hiemal Ray (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（P2狂暴前致命AOE交雪仇）", "P2 Junction (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
