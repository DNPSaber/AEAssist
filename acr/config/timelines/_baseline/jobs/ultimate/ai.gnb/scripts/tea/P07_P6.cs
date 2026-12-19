using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Gunbreaker;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6_670, 77_913);
        plan.AllowBurstWindow("p6", 77_913, 92_913);
        plan.AllowBurstWindow("p6", 134_579, 142_579);
        plan.AllowBurstWindow("p6", 197_913, 212_913);
        plan.AllowBurstWindow("p6", 317_913, 332_913);
        plan.AllowBurstWindow("p6", 374_579, 382_579);

        plan.OnMechanic("p6", "p6_19083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 攻击 #1（开场物理平A交伪装）", "P6 Attack (Physical Tankbuster / Low) - Camouflage (personal mitigation & parry) [opener]")
            .UseCommand("mit.self.camouflage")
            .Confirm("camouflage", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_19083_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 攻击 #2（死刑期平A交石之心）", "P6 Attack (Physical Tankbuster / Medium) - Heart of Corundum (personal mitigation) [2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_19083_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 攻击 #4（分摊前补极光自保）", "P6 Attack (Physical Tankbuster / Low) - Aurora (regen) [2 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18528_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 污名神判（未来观测α后死刑交铁壁）", "P6 Plaint of Obloquy (Magical Tankbuster / High) - Rampart (20% personal mitigation)")
            .UseCommand("mit.self.rampart");

        plan.OnMechanic("p6", "p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 连带神判 #1（未来观测α分摊魔法AOE交光之心）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light");

        plan.OnMechanic("p6", "p6_18579_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚 #1（双T连续死刑前开极光）", "P6 Ordained Capital Punishment (Magical Tankbuster / High) - Aurora (regen) [tank swap, 3 hits]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18577_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P6 诛罚 #1（致命魔法死刑交星云）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Great Nebula (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.nebula")
            .Confirm("nebula", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18577_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 诛罚 #1（致命魔法死刑叠石之心）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18530_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 连带神判 #2（未来观测β分摊魔法AOE交光之心）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Heart of Light (party magic mitigation)")
            .UseCommand("mit.party.heart_of_light");

        plan.OnMechanic("p6", "p6_18579_2", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P6 加重诛罚 #2（致命魔法死刑交铁壁）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.rampart")
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18579_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚 #2（致命魔法死刑叠石之心）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 诛罚 #2（致命魔法死刑交极光抬血）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Aurora (regen) [tank swap]")
            .UseCommand("mit.self.aurora")
            .Confirm("aurora", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连 #1（圣典期致命AOE交雪仇）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18579_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚 #3（致命魔法死刑交石之心）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Heart of Corundum (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_18577_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 诛罚 #3（致命魔法死刑开超火流星无敌吃）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Superbolide (invuln) [tank swap]")
            .UseCommand("mit.self.superbolide");

        plan.OnMechanic("p6", "p6_18580_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连 #2（终盘致命魔法AOE交光之心）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Heart of Light (party magic mitigation) [finale]")
            .UseCommand("mit.party.heart_of_light")
            .Confirm("heart-of-light", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_19083_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 攻击 #10（尾段平A交石之心）", "P6 Attack (Physical Tankbuster / Low) - Heart of Corundum (personal mitigation) [finale, 2 hits]")
            .UseCommand("mit.self.heart_of_corundum")
            .Confirm("heart-of-stone", timeoutMs: 4000, phaseBound: true);
    }
}
