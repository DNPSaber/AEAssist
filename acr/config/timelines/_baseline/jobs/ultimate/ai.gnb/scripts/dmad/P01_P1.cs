using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Gunbreaker;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.AllowBurstWindow("p1", 65000, 73000);
        plan.AllowBurstWindow("p1", 125000, 140000);
        plan.AllowBurstWindow("p1", 185000, 193000);

        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 开场物理攻击（伪装提前减伤）", "P1 Attack (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .Note("P1 开场物理攻击与后续毁荡（铁壁覆盖前段至恶狠狠毁荡）", "P1 Attack (Physical Tankbuster / High) - Rampart (20% personal mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_1", TimelineAnchor.Impact, leadMs: 800, windowMs: 2000)
            .Note("P1 开场物理攻击（极光缓回续航）", "P1 Attack (Physical Tankbuster / High) - Aurora (regen) [opener, tank swap, 3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 第一次恶狠狠毁荡魔法死刑（刚玉之心减伤与回血）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50401_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第一次恶狠狠毁荡后段（星云高额减伤）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_47786_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 波动炮与爆炸连段AOE（雪仇覆盖全队伤害）", "P1 Explosion (Magical Multi-Hit / Lethal) - Reprisal (party mitigation) [4 hits]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50722_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第一次制裁之光全屏AOE（光之心全队魔法减伤）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第一次超驱动死刑（极光续航恢复）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap, 3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49739_1", TimelineAnchor.Impact, leadMs: 1800, windowMs: 2000)
            .Note("P1 第一次超驱动死刑（刚玉之心减伤）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 第二次恶狠狠毁荡前段（刚玉之心减伤）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50179_2", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P1 第二次恶狠狠毁荡死刑（超火流星无敌承伤）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Superbolide (invuln) [tank swap]")
            .UseCommand("mit.self.superbolide");
        plan.OnMechanic("p1_49746_10", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第二轮恶狠狠毁荡前后物理平A（伪装长效物理减伤）", "P1 Attack (Physical Tankbuster / High) - Camouflage (personal mitigation & parry) [tank swap, 4 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50401_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P1 第二次恶狠狠毁荡后段（铁壁转好补足减伤）", "P1 Revolting Ruin III (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_50722_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 第二次制裁之光全屏AOE（雪仇群体减伤）", "P1 Light of Judgment (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49739_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 第二次超驱动魔法死刑（刚玉之心减伤）", "P1 Hyperdrive (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_49746_14", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P1 超驱动后物理平A（极光持续恢复）", "P1 Attack (Physical Tankbuster / High) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
    }
}
