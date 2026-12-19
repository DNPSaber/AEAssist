using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P04_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 41977, 49977);
        plan.AllowBurstWindow("p3", 104071, 119071);

        plan.OnMechanic("p3_31744_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（HW开场平A魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [opener, tank swap, 4 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_31583_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第1轮HW提前开奉献）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31584_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P3 潜在错误：性能（第1轮HW开弃明投暗）", "P3 Latent Performance Defect (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31574_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（第1轮HW分摊交雪仇）", "P3 Critical Synchronization Bug (Magical Raidwide / High) - Reprisal (party mitigation) [2 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_31583_2", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第2轮HW提前开铁壁）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31584_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P3 潜在错误：性能（第2轮HW开暗影墙）", "P3 Latent Performance Defect (Magical Tankbuster / Low) - Shadowed Vigil (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.shadow_wall")
            .Confirm("shadow-wall", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_31574_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误：同步（第3轮HW分摊交暗黑布道）", "P3 Critical Synchronization Bug (Magical Raidwide / Medium) - Dark Missionary (party magic mitigation) [2 hits]")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_31583_4", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P3 潜在错误：下溢（第4轮HW提前开奉献）", "P3 Cascading Latent Defect (Magical Tankbuster / Low) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31584_4", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P3 潜在错误：性能（第4轮HW开弃明投暗）", "P3 Latent Performance Defect (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap, 4 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_31588_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P3 严重错误（HW收尾致命AOE交雪仇）", "P3 Critical Error (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_31744_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [3 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p3_31744_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P3 攻击（转场前魔力充足时开启黑盾）", "P3 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [pre-intermission]")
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
