using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 78_324);
        plan.AllowBurstWindow("p7", 92_403, 100_403);
        plan.AllowBurstWindow("p7", 152_403, 160_403);
        plan.AllowBurstWindow("p7", 178_324, 198_324);
        plan.AllowBurstWindow("p7", 212_403, 220_403);
        plan.AllowBurstWindow("p7", 272_403, 280_403);
        plan.AllowBurstWindow("p7", 298_324, 318_324);

        plan.OnMechanic("p7", "p7_31649_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 宇宙记忆（起手致命全屏AOE交神秘纹）", "P6 Cosmo Memory (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [opener]")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31656_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #1（致命全屏分摊交神秘纹）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31658_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 波动炮 #1（致命分摊全屏交神秘纹）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31658_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 波动炮 #2（致命分摊全屏交神秘纹）", "P6 Wave Cannon (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31656_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 宇宙龙炎 #2（致命全屏分摊交神秘纹）", "P6 Cosmo Dive (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31670_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 魔数 #1（塔后致命全屏AOE交神秘纹）", "P6 Magic Number (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7", "p7_31648_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 代码：＊能＊（狂暴前致命分摊开神秘纹）", "P6 Run: ****mi* (Magical Tankbuster / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
