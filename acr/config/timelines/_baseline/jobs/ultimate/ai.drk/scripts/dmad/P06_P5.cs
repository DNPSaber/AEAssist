using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.DarkKnight;

public sealed class P06_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TbnKey = new("the-blackest-night");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5", "p5-end");

        plan.HoldBurstWindow("p5", 7974, 17605);
        plan.AllowBurstWindow("p5", 17605, 32605);
        plan.AllowBurstWindow("p5", 72470, 80470);
        plan.AllowBurstWindow("p5-end", 10607, 17636);

        plan.OnMechanic("p5_49746_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P5 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_47905_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("全屏大AOE (魔法) · 雪仇", "P5 _rsv_47905_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_49746_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P5 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [4 hits]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_49746_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P5 Attack (Physical Tankbuster / Low) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_49746_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P5 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_49746_6", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 奉献", "P5 Attack (Physical Tankbuster / Medium) - Oblation (10% mitigation)")
            .UseCommand("mit.self.oblation")
            .Confirm("oblation", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49738_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极 (全屏AOE/魔法) · 暗黑布道", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Dark Missionary (party magic mitigation)")
            .UseCommand("mit.party.dark_missionary")
            .Confirm("dark-missionary", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_49746_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P5 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready)")
            .Poll(TryBlackestNight);
        plan.OnMechanic("p5_49746_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("攻击 (平A死刑/物理) · 至黑之夜", "P5 Attack (Physical Tankbuster / Medium) - The Blackest Night (poll until MP ready) [4 hits]")
            .Poll(TryBlackestNight);

        plan.OnMechanic("p5_49738_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("扑腾腾究极 (全屏AOE/魔法) · 雪仇", "P5 Ultima Upsurge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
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
