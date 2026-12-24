using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.DarkKnight;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end", "p5");

        plan.HoldBurstWindow("p4", 0, 446);
        plan.AllowBurstWindow("p4", 446, 15446);
        plan.AllowBurstWindow("p4", 25371, 33371);

        plan.OnMechanic("p4_25369_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 光翼闪（第1次魔法死刑魔力充足时开启黑盾）", "P4 Brightwing (Magical Tankbuster / High) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p4_25369_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 光翼闪（第2次魔法死刑开铁壁）", "P4 Brightwing (Magical Tankbuster / Low) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_25369_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P4 光翼闪（第3次魔法死刑开弃明投暗）", "P4 Brightwing (Magical Tankbuster / High) - Dark Mind (personal magic mitigation) [2 hits]")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_25369_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P4 光翼闪（第4次魔法死刑魔力充足时开启黑盾）", "P4 Brightwing (Magical Tankbuster / Low) - The Blackest Night (poll until MP ready) [2 hits]")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_25316_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P4 纯洁心灵（转场致命AOE交雪仇）", "P4 Pure of Heart (Magical Raidwide / Lethal) - Reprisal (party mitigation) [intermission]")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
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
