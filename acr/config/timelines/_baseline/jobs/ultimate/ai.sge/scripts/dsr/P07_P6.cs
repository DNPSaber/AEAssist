using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Sage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 31927, 51927);
        plan.AllowBurstWindow("p6", 151927, 158970);

        plan.OnMechanic("p6_27970_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第1次冰火吐息致命AOE交坚角清汁）", "P6 Akh Afah (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27972_1", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P6 无尽轮回（第1次冰火吐息交泛输血）", "P6 Akh Afah (Magical Raidwide / Lethal) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima")
            .RetryUntilWindowEnd()
            .Confirm("panhaima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27974_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 死亡轮回（大圈踩塔连续AOE交坚角清汁）", "P6 Akh Morn (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27965_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 交错吐息（双龙死刑交白牛清汁）", "P6 Staggering Breath (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27970_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 无尽轮回（第2次冰火吐息致命AOE交坚角清汁）", "P6 Akh Afah (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27972_2", TimelineAnchor.Impact, leadMs: 6000, windowMs: 2000)
            .Note("P6 无尽轮回（第2次冰火吐息交整体论）", "P6 Akh Afah (Magical Raidwide / Lethal) - Holos (party heal, shield & 10% mitigation)")
            .UseCommand("mit.party.holos")
            .RetryUntilWindowEnd()
            .Confirm("holos", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27945_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 神圣之羽（圣龙死刑交输血）", "P6 Hallowed Plume (Magical Tankbuster / Lethal) - Haima (multi-stack single-target shield) [2 hits]")
            .UseCommand("mit.ally.haima")
            .RetryUntilWindowEnd()
            .Confirm("haima", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_27953_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 灭杀的誓言（传毒死刑交白牛清汁）", "P6 Mortal Vow (Magical Tankbuster / Low) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_27967_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 圣力俯冲（双龙俯冲致命AOE交坚角清汁）", "P6 Cauterize (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_26810_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 苦闷怒嚎（邪眼上天AOE交智慧之爱覆盖冲击波）", "P6 Resentment (Magical Raidwide / High) - Philosophia (party healing boost & HoT)")
            .UseCommand("mit.party.philosophia")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p6_29752_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 异史终结（进P7转场致命AOE交坚角清汁）", "P6 Alternative End (Magical Raidwide / Lethal) - Kerachole (party 10% mitigation & regen) [intermission]")
            .UseCommand("mit.party.kerachole")
            .RetryUntilWindowEnd();
    }
}
