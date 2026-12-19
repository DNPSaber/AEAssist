using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("聚能波动死刑 (TankBuster/Medium) - 原初的血气减伤", "P4 Passage of Naught (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘攻击二连 (TankBuster/Medium) - 死斗无敌稳血", "P4 Attack (Magical Tankbuster / Medium) - Holmgang (invuln) [finale, 2 hits]")
            .UseCommand("mit.self.holmgang");
        plan.OnMechanic("p4_49937_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("死斗收尾后平A (TankBuster/Low) - 战栗抬升血线", "P4 Attack (Magical Tankbuster / Low) - Thrill of Battle (max HP & healing boost) [finale]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("狂暴前攻击 (TankBuster/Medium, 慢速分支) - 原初的血气减伤", "P4 Attack (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
