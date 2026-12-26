using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex75.DarkKnight;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 15395, 23395);
        plan.AllowBurstWindow("p2", 75395, 82270);

        plan.OnMechanic("p2", "p2_49982_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 1500)
            .ForPositions(PartyPosition.MT, PartyPosition.ST)
            .Note("[MT/ST] 虚无大冲击 (魔法击退/中伤) · 亲疏自行防击退", "[MT/ST] P2 Looming Emptiness (Magical Knockback/Med) - Arm's Length (KB immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 奉献支援搭档(小怪期需打断汲取之触/防无之重压直线死刑)", "[MT] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Oblation (co-tank; interrupt Drain Touch & point Weight of Nothing away)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.MT)
            .Note("[MT] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 弃暗投明魔法自减(应对小怪线死刑)", "[MT] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Dark Mind (adds Weight of Nothing)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 奉献支援搭档(小怪期需打断汲取之触/防无之重压直线死刑)", "[ST] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Oblation (co-tank; interrupt Drain Touch & point Weight of Nothing away)")
            .UseCommand("mit.ally.oblation", "target", TimelineValue.FromUtf8String("cotank"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_50023_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.ST)
            .Note("[ST] 恶魔之瞳 (小怪阶段背对/死刑窗口) · 弃暗投明魔法自减(应对小怪线死刑)", "[ST] P2 Demon Eye (Magical TB/Low; adds gaze + interrupt Drain Touch) - Dark Mind (adds Weight of Nothing)")
            .UseCommand("mit.self.dark_mind")
            .RetryUntilWindowEnd()
            .Confirm("dark-mind", timeoutMs: 4000, phaseBound: true);
    }
}
