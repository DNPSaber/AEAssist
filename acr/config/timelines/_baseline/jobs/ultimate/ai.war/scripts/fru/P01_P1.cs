using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Warrior;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 125000, 140000);

        plan.OnMechanic("p1_40116_1", TimelineAnchor.Impact, leadMs: 761, windowMs: 2000)
            .Note("P1 攻击（开场接怪平A开战栗抬血线）", "P1 Attack (Physical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40149_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 罪雷（开场引导雷AOE交雪仇）", "P1 Sinsmite (Magical Multi-Hit / High) - Reprisal (party mitigation) [opener, 8 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（首轮爆印死刑开铁壁）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（首轮爆印死刑补原初的血气）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40116_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（爆印易伤平A死刑开死斗硬吃）", "P1 Attack (Physical Tankbuster / Lethal) - Holmgang (invuln) [tank swap, 2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p1_40169_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 爆印（爆印引爆接雾龙阶段开复仇）", "P1 Burn Mark (Magical Tankbuster / Lethal) - Damnation (major personal mitigation) [2 hits]")
            .UseCommand("mit.self.vengeance");
        plan.OnMechanic("p1_40116_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 攻击（雾龙落地平A开原初的血气）", "P1 Attack (Physical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal) [post-retarget]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 光焰圆光（雾龙后致命AOE交雪仇）", "P1 Burnished Glory (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40142_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 罪雷（高伤引导死刑开战栗抬血线）", "P1 Sinsmite (Magical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（二轮爆印死刑开铁壁）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_40168_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 连锁爆印铭刻（二轮爆印死刑补原初的血气）", "P1 Powder Mark Trail (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
