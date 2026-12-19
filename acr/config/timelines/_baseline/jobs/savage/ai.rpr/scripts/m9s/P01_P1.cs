using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Reaper;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("开场死刑物理高伤 (攻击) → 牵制降伤", "P1 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [opener, tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("魅亡之音 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P1 Killer Voice (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("施虐的尖啸 (全屏魔法高伤) → 神秘纹护盾与群体回血", "P1 Sadistic Screech (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
