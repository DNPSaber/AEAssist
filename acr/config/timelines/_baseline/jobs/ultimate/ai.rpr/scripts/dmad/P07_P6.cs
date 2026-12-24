using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dmad.Reaper;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.AllowBurstWindow("p6", 10_607, 17_636);
        plan.AllowBurstWindow("p6", 65_472, 73_472);
        plan.AllowBurstWindow("p6", 130_607, 150_607);
        plan.AllowBurstWindow("p6", 185_472, 193_472);
        plan.AllowBurstWindow("p6", 250_607, 268_472);

        plan.OnMechanic("p6", "p6_47954_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 致命分摊点名 #1（开神秘纹自保）", "P6 _rsv_47954_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [tank swap, 2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_47939_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 高伤连击分摊 #2（开神秘纹自保）", "P6 _rsv_47939_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / High) - Arcane Crest (personal shield) [2 hits]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_47955_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 致命分摊点名 #2（开神秘纹自保）", "P6 _rsv_47955_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Tankbuster / Lethal) - Arcane Crest (personal shield) [tank swap]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6", "p6_47926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 连续究极致命全屏 #1（开神秘纹自保）", "P6 _rsv_47926_-1_4_0_0_SE2DC5B04_EE2DC5B04 (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
