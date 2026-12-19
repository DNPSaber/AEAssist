using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_48039_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("开场平A死刑 (TankBuster/High) · 提前海马护盾", "P1 Attack (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [opener, tank swap]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p1_45956_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("魅亡之音 (Raidwide/High) · 坚角清汁群减与HOT", "P1 Killer Voice (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_45951_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("硬核之声 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P1 Hardcore (Magical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation) [2 hits]")
            .UseCommand("mit.ally.taurochole");
                plan.OnMechanic("p1_45942_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("共振波 (MultiHit/Medium) · 整体论群盾+10%群减", "P1 Blast Beat (Magical Multi-Hit / Medium) - Holos (party heal, shield & 10% mitigation) [12 hits]")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p1_45926_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("施虐的尖啸 (Raidwide/High) · 转好即开坚角清汁", "P1 Sadistic Screech (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
    }
}
