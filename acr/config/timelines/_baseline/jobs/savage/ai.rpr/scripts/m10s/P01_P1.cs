using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 65000, 73000);

        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽焰冲击 (致命物理死刑) → 牵制降伤", "P1 Hot Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46523_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("浪顶炽火 (魔法高伤死刑) → 神秘纹自保", "P1 Flame Floater (Magical Tankbuster / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火浪回切 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P1 Cutback Blaze (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
