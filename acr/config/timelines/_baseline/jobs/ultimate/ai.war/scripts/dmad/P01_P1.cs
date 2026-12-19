using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（开场平A高伤开战栗抬血线）", "P1 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡（首轮致命死刑开铁壁）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡（首轮致命死刑补原初的血气）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡（二段致命死刑开死斗硬吃）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Holmgang (invuln) [tank swap]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆炸（多段致命AOE交雪仇）", "P1 Explosion (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 超驱动（致命死刑开原初的血气）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 攻击（中段高伤平A开复仇）", "P1 Attack (Physical Tankbuster / High) - Damnation (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 恶狠狠毁荡（二轮致命死刑开原初的血气）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_11", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 攻击（中后段高伤平A开战栗抬血线）", "P1 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap, 5 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 制裁之光（二轮致命全团AOE交雪仇）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 超驱动（二轮致命死刑开铁壁）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 超驱动（二轮致命死刑补原初的血气）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap, 3 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
