using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.DarkKnight;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11081_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三运 中高压（上天阶段开奉献）", "P7 Mesohigh (Magical Tankbuster / Low) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三运 羽枪（魔力充足时开启黑盾）", "P7 Featherlance (Magical Tankbuster / High) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三运究极（落地致命AOE交雪仇）", "P7 Ultima (Magical Raidwide / Lethal) - Reprisal (party mitigation) [post-retarget]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 以太波动（击退前开亲疏自行）", "P7 Aetheric Boom (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 以太炸弹（连爆致命分摊交暗黑布道）", "P7 Aetheroplasm (Magical Multi-Hit / Lethal) - Dark Missionary (party magic mitigation) [4 hits]")
            .UseCommand("mit.party.dark_missionary")
            .RetryUntilWindowEnd()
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
