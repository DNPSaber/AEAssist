using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Viper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 54849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 174849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 294849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 414849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 534849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 654849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46367_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (TankBuster/High) - 后半开场换坦物理死刑，牵制减伤", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap, 3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (TankBuster/Medium) - 落火飞溅后物理死刑，牵制过渡并对齐双重飞踢CD", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("双重飞踢 (TankBuster/Lethal) - 致死换坦物理死刑，牵制减伤", "P3 Double Sobat (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_28", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (TankBuster/Medium) - 境中奇奥后多段物理死刑，牵制过渡", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [6 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("攻击 (TankBuster/Lethal) - 狂暴前致死多段物理死刑，牵制减伤", "P3 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
