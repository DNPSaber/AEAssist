using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.DarkKnight;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 73324);
        plan.AllowBurstWindow("p7", 92403, 100403);
        plan.AllowBurstWindow("p7", 152403, 160403);
        plan.AllowBurstWindow("p7", 178324, 193324);
        plan.AllowBurstWindow("p7", 212403, 220403);
        plan.AllowBurstWindow("p7", 272403, 280403);
        plan.AllowBurstWindow("p7", 298324, 313324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙记忆（开场致命AOE交雪仇）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Reprisal (party mitigation) [opener]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 闪光风（第1次平A魔力充足时开启黑盾）", "P6 Flash Gale (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 4500, windowMs: 2000)
            .Note("P6 宇宙龙炎（第1次全屏AOE交暗黑布道）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P6 宇宙龙炎（第1次双T死刑开奉献）", "P6 Cosmo Dive (Magical Tankbuster / Lethal) - Oblation (10% mitigation) [2 hits]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31655_1", TimelineAnchor.Impact, leadMs: 1000, windowMs: 2000)
            .Note("P6 宇宙龙炎（魔力充足时叠加黑盾）", "P6 Cosmo Dive (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_32223_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 闪光风（魔法平A开弃明投暗）", "P6 Flash Gale (Magical Tankbuster / Low) - Dark Mind (personal magic mitigation)")
            .UseCommand("mit.self.dark_mind")
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 波动炮（第1次连线波动炮交雪仇）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 闪光风（魔力充足时开启黑盾）", "P6 Flash Gale (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_32223_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 闪光风（魔力充足时开启黑盾）", "P6 Flash Gale (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙龙炎（第2次全屏AOE交雪仇）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_32223_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 闪光风（魔力充足时开启黑盾）", "P6 Flash Gale (Magical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_31667_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 宇宙流星与魔数（提前交暗黑布道覆盖流星与第1次魔数）", "P6 Cosmo Meteor (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 魔数（第2次魔数交雪仇）", "P6 Magic Number (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 代码：＊能＊（狂暴前死刑开奉献）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 代码：＊能＊（魔力充足时叠加黑盾）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - The Blackest Night (poll until MP ready)")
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
