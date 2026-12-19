using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Warrior;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2_49982_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("虚无大冲击转场死刑 (TankBuster/Low) - 原初的血气覆盾", "P2 Looming Emptiness (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [intermission]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("小怪阶段高伤平A (TankBuster/Low) - 戮罪40%减伤反伤", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Damnation (major personal mitigation) [4 hits]")
            .UseCommand("mit.self.vengeance")
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50751_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("小怪双T平A (TankBuster/Low) - 原初的血气回血", "P2 Attack (Magical Tankbuster / Low) - Bloodwhetting (personal mitigation & heal) [2 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_50016_4", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("转场前平A (TankBuster/Low) - 战栗抬升血线", "P2 Enhanced Vitality III (Magical Tankbuster / Low) - Thrill of Battle (max HP & healing boost) [pre-intermission, 2 hits]")
            .UseCommand("mit.self.thrill")
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
    }
}
