using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2", "fire-end");

        plan.HoldBurstWindow("p2", 0, 13525);
        plan.AllowBurstWindow("p2", 13525, 28525);

        plan.OnMechanic("p2", "p2_11102_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎 #1（落地AOE开炽天附体全队HoT+瞬发盾）", "P2 Hellfire (Magical Raidwide / High) - Seraphism (party instant shields & HoT) [post-retarget]")
            .UseCommand("mit.party.seraphism")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11095_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P2 火神爆裂（击退前开沉稳咏唱防击退）", "P2 Vulcan Burst (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11094_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 烈焰焚烧 #1（连续死刑交生命回生法）", "P2 Incinerate (Magical Tankbuster / High) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd()
            .Confirm("protraction", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11289_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 火狱之锁（死刑兜底交深谋远虑之策）", "P2 Infernal Fetters (Magical Tankbuster / Low) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2", "p2_11096_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 火狱之炎（连续分摊前召唤炽天铺慰藉盾）", "P2 Infernal Surge (Magical Multi-Hit / Medium) - Summon Seraph (party Consolation shields) [6 hits]")
            .UseCommand("mit.party.seraph")
            .RetryUntilWindowEnd()
            .Confirm("summon-seraph", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2", "p2_11102_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 地狱之火炎 #2（楔子后致命AOE交野战治疗阵）", "P2 Hellfire (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }
}
