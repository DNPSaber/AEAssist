using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 82362, 92170);

        plan.OnMechanic("p5_25531_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 攻击（至天风枪前平A开原初的血气）", "P5 attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 螺旋枪（风枪致命死刑开铁壁）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [2 hits]")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p5_27530_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 螺旋枪（风枪致命死刑补原初的血气）", "P5 Spiral Pierce (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 天踵（风枪后死刑开原初的血气）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25543_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 天踵（风枪后换T致命死刑开死斗硬吃）", "P5 Heavenly Heel (Physical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p5_25553_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 龙眼之邪（死刻前开原初的血气）", "P5 the Dragon's Gaze (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting");
        plan.OnMechanic("p5_25542_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 古代爆震（死刻后致命全团AOE交雪仇）", "P5 Ancient Quaga (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25531_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 攻击（收尾平A段开原初的血气）", "P5 attack (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [finale, tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p5_25541_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 阿斯卡隆之威（转场前高伤死刑开复仇）", "P5 Ascalon's Might (Physical Tankbuster / High) - Damnation (major personal mitigation) [pre-intermission, tank swap, 3 hits]")
            .UseCommand("mit.self.vengeance");
    }
}
