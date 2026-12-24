using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 28525);
        plan.AllowBurstWindow("p2", 52656, 60656);

        plan.OnMechanic("p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎（落地全屏AOE交雪仇）", "P2 Hellfire (Magical Raidwide / High) - Reprisal (party mitigation) [post-retarget]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11095_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开亲疏自行）", "P2 Vulcan Burst (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11094_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 烈焰焚烧（火神死刑魔力充足时开启黑盾）", "P2 Incinerate (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_11094_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 烈焰焚烧（火神二段死刑开奉献）", "P2 Incinerate (Magical Tankbuster / High) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd()
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11099_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P2 灼热咆哮（提前开铁壁覆盖灼热连击）", "P2 Inferno Howl (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11289_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 火狱之锁（锁链期魔力充足时开启黑盾）", "P2 Infernal Fetters (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎（觉醒致命AOE交雪仇）", "P2 Hellfire (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_11099_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 灼热咆哮（魔力充足时开启黑盾）", "P2 Inferno Howl (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p2_11099_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 灼热咆哮（魔力充足时开启黑盾）", "P2 Inferno Howl (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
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
