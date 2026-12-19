using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.Samurai;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 50030, 65030);

        plan.OnMechanic("p4_49937_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("常规魔法攻击 (TankBuster/Low) - 天眼通自保", "P4 Attack (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49985_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("聚能波动 (TankBuster/Magical/Medium) - 天眼通自保", "P4 Passage of Naught (Magical Tankbuster / Medium) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_49937_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("终盘魔法攻击 (TankBuster/Low) - 天眼通自保", "P4 Attack (Magical Tankbuster / Low) - Tengentsu (personal mitigation) [finale]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }
}
