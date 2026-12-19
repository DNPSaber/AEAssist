using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.Warrior;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 0, 5088);
        plan.AllowBurstWindow("p4", 47703, 55703);

        plan.OnMechanic("p4_45716_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("脱轨捶打后平A连击 (TankBuster/Low) - 原初的血气自保", "P4 unknown_b294 (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45713_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷光雨 (TankBuster/Medium) - 原初的血气减伤", "P4 Hail of Thunder (Magical Tankbuster / Medium) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_45715_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("雷电爆发 (TankBuster/Lethal, 慢速分支) - 原初的血气减伤", "P4 Lightning Burst (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
    }
}
