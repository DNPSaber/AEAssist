using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 46927);
        plan.AllowBurstWindow("p6", 116852, 124852);
        plan.AllowBurstWindow("p6", 151927, 166927);
        plan.AllowBurstWindow("p6", 176852, 184852);

        plan.OnMechanic("p6_27946_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 真龙爪击（开场平A魔力充足时开启黑盾）", "P6 Wyrmclaw (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready) [opener]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第1次冰火吐息交暗黑布道）", "P6 Akh Afah (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27945_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 神圣之羽（第1次喷吐死刑开暗影墙）", "P6 Hallowed Plume (Magical Tankbuster / Low) - Shadowed Vigil (major personal mitigation)")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27953_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 灭杀的誓言（传毒期间魔力充足时开启黑盾）", "P6 Mortal Vow (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 交错吐息（双龙连吐死刑开奉献）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 交错吐息（魔力充足时叠加黑盾）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_27953_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 灭杀的誓言（魔力充足时开启黑盾）", "P6 Mortal Vow (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第2次冰火吐息交雪仇）", "P6 Akh Afah (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 神圣之羽（第2次致命喷吐死刑开弃明投暗）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 神圣之羽（魔力充足时叠加黑盾）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_27946_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 真龙爪击（开铁壁覆盖双龙平A）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Rampart (20% personal mitigation) [3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27938_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 真龙爪击（俯冲前平A开奉献）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27946_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 真龙爪击（魔力充足时开启黑盾）", "P6 Wyrmclaw (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 圣力俯冲（双龙俯冲致命AOE交暗黑布道）", "P6 Cauterize (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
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
