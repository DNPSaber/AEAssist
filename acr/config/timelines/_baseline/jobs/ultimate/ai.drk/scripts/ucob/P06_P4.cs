using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ucob.DarkKnight;

public sealed class P06_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 62442, 77442);
        plan.AllowBurstWindow("p4", 182442, 197442);

        plan.OnMechanic("p4_9906_1", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P4 群龙八重奏 旋风冲与百万核爆（延迟开亲疏自行同时防击退）", "P4 Twisting Dive (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p4_9909_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体 巴哈姆特之爪（开暗影墙减伤）", "P4 Bahamut's Claw (Physical Tankbuster / Medium) - Shadowed Vigil (major personal mitigation) [5 hits]")
            .UseCommand("mit.self.shadow_wall");
        plan.OnMechanic("p4_9896_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 双体 垂直下落（魔力充足时开启黑盾）", "P4 Plummet (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_9918_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 双体 凶鸟冲（魔力充足时开启黑盾）", "P4 Raven Dive (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_9917_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体 热离子光束（高伤魔法分摊交暗黑布道）", "P4 Thermionic Beam (Magical Raidwide / High) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9914_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 双体 百万核爆（致命AOE交雪仇）", "P4 Megaflare (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9910_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("P4 双体 凶鸟尖喙（双T死刑提前开铁壁）", "P4 Ravensbeak (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 双体 死刑（双T死刑开奉献）", "P4 Death Sentence (Physical Tankbuster / Lethal) - Oblation (10% mitigation) [tank swap]")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_9897_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 双体 死刑（魔力充足时叠加黑盾）", "P4 Death Sentence (Physical Tankbuster / Lethal) - The Blackest Night (poll until MP ready) [tank swap]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_9918_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 双体 凶鸟冲（魔力充足时开启黑盾）", "P4 Raven Dive (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_9961_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 万亿核爆（转场前致命AOE交雪仇）", "P4 Teraflare (Magical Raidwide / Lethal) - Reprisal (party mitigation) [pre-intermission]")
            .UseCommand("mit.party.reprisal");
    }

    private static bool TryBlackestNight(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.Player.CurrentMp < 3000 || !FrameQuery.ActionReady(in frame, TbnKey))
            return false;

        ctx.InvokeCommand("mit.self.blackest_night");
        return true;
    }
}
