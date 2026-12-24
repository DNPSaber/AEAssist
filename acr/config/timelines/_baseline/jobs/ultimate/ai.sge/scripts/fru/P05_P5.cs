using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Sage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10605);
        plan.AllowBurstWindow("p5", 113217, 133217);
        plan.AllowBurstWindow("p5", 233217, 253217);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第1轮多段分摊致命AOE交坚角清汁）", "P5 Akh Morn (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第1轮双坦死刑交白牛清汁）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_39880_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第1轮双坦死刑交输血）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [tank swap]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40317_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光之波涛（第1轮踩塔前高伤AOE交坚角清汁）", "P5 Cruel Path of Light (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（LB硬吃致命AOE交坚角清汁）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（第2次大风车致命AOE交整体论）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40311_2", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P5 死亡轮回（第2轮多段分摊致命AOE交泛输血）", "P5 Akh Morn (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第2轮多段分摊交坚角清汁）", "P5 Akh Morn (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第2轮双坦死刑交白牛清汁）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [tank swap]")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40314_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼（第2轮双坦死刑交输血）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Haima (multi-stack single-target shield)")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑（第3次大风车致命AOE交坚角清汁）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回（第3轮多段分摊致命AOE交智慧之爱）", "P5 Akh Morn (Magical Raidwide / Lethal) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd()
            .Confirm("philosophia", timeoutMs: 4000, phaseBound: true);
    }
}
