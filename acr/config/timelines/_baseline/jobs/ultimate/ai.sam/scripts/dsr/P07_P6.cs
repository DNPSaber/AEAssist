using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Samurai;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31_927, 46_927);
        plan.AllowBurstWindow("p6", 116_852, 124_852);
        plan.AllowBurstWindow("p6", 151_927, 166_927);
        plan.AllowBurstWindow("p6", 176_852, 184_852);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 无尽轮回1（双龙息致命全团AOE交天眼通）", "P6 Akh Afah (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27974_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 死亡轮回（高伤全团分摊交天眼通）", "P6 Akh Morn (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 无尽轮回2（双龙息致命全团AOE交天眼通）", "P6 Akh Afah (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27946_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 真龙爪击5（俯冲前物理平A交牵制）", "P6 Wyrmclaw (Physical Tankbuster / Low) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 圣力俯冲（双俯冲致命全团AOE交天眼通）", "P6 Cauterize (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_26810_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 苦闷怒嚎（上天高伤全团AOE开天眼通自保）", "P6 Resentment (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu");

        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 异史终结（转P7致命全团AOE开天眼通自保）", "P6 Alternative End (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu");
    }
}
