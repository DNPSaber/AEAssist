using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Samurai;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8_217);
        plan.AllowBurstWindow("p5", 113_217, 128_217);
        plan.AllowBurstWindow("p5", 143_552, 151_552);
        plan.AllowBurstWindow("p5", 203_552, 211_552);
        plan.AllowBurstWindow("p5", 233_217, 248_217);
        plan.AllowBurstWindow("p5", 263_552, 271_552);
        plan.AllowBurstWindow("p5", 323_552, 331_552);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 0, windowMs: 2000)
            .Note("P5 光尘之剑1（大风车开场物理致命AOE交天眼通）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回1（地火后致命全团分摊交天眼通）", "P5 Akh Morn (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼1（物理双死刑交牵制）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光与暗的孤翼1（物理双死刑交天眼通）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40317_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光之波涛1（踩塔高伤全团AOE交天眼通）", "P5 Cruel Path of Light (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（坦克LB致命AOE交天眼通）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回2（致命全团分摊交天眼通）", "P5 Akh Morn (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼2（物理双死刑交牵制）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光与暗的孤翼2（物理双死刑交天眼通）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap]")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40317_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光之波涛5（踩塔高伤全团AOE交天眼通）", "P5 Cruel Path of Light (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .Poll(PollTengentsu);

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光尘之剑3（物理致命全团AOE交天眼通）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回3（致命全团分摊交天眼通）", "P5 Akh Morn (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .RetryUntilWindowEnd()
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }

    private static bool PollTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ThirdEyeKey) is not { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            return false;

        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }
}
