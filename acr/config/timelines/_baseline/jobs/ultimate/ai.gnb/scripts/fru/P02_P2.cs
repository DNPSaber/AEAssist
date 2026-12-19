using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Gunbreaker;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17047, 25047);
        plan.AllowBurstWindow("p2", 77047, 92047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 219787);
        plan.AllowBurstWindow("p2", 257047, 265047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P2 四剑斩物理死刑（铁壁减伤覆盖两连斩）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 四剑斩第一段（刚玉之心补强）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P2 四剑斩第二段（星云接力物理死刑）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40192_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 四剑斩第二段（极光回血续航）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘全屏AOE（雪仇团减）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 神圣射线全屏AOE（光之心全队魔法减伤）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 镜之国前物理平A（刚玉之心减伤）", "P2 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 镜之国期物理平A（极光自回）", "P2 Attack (Physical Tankbuster / Low) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_6", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 失控前物理平A（刚玉之心减伤）", "P2 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控AOE（雪仇覆盖大伤害与后续平A）", "P2 Light Rampant (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40176_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控后物理平A（伪装长效物理减伤）", "P2 Attack (Physical Tankbuster / Medium) - Camouflage (personal mitigation & parry) [2 hits]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光流侵蚀魔法伤害（不可选中期提前铁壁预减伤）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Rampart (20% personal mitigation) [8 hits]")
            .UseCommand("mit.self.rampart");
        plan.OnMechanic("p2_40176_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 回归前后物理平A（刚玉之心减伤）", "P2 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum");
        plan.OnMechanic("p2_40176_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度前物理平A（星云长效减伤）", "P2 Attack (Physical Tankbuster / Medium) - Great Nebula (major personal mitigation)")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 1500)
            .Note("P2 绝对零度全屏AOE（上天前光之心覆盖魔法伤害）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40257_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 冰柱后严冬射线（刚玉之心单体减伤）", "P2 Hiemal Ray (Magical Tankbuster / Low) - Heart of Corundum (personal mitigation)")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波全屏AOE（雪仇收尾减伤）", "P2 Junction (Magical Raidwide / Lethal) - Reprisal (party mitigation) [finale]")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
    }
}
