using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Reaper;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 0, 3497);
        plan.AllowBurstWindow("p3", 55497, 75497);
        plan.AllowBurstWindow("p3", 115497, 123497);

        plan.OnMechanic("p3_46585_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("立式火浪 (魔法高伤死刑) → 神秘纹自保", "P3 Vertical Blast (Magical Tankbuster / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_45953_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火蛇夺浪 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P3 Firesnaking (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .Note("P3 惊涛骇浪（全团击退）· 亲疏自行防击退", "P3 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("火浪回切 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P3 Cutback Blaze (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (致命物理死刑) → 牵制降伤", "P3 Deep Impact (Physical Tankbuster / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
