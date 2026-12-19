using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Sage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);

        plan.OnMechanic("p1_48639_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("赤热开场三连平A (TankBuster/High) · 提前海马多层护盾", "P1 Attack (Physical Tankbuster / High) - Haima (multi-stack single-target shield) [opener, tank swap, 3 hits]")
            .UseCommand("mit.ally.haima");
        plan.OnMechanic("p1_46518_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("炽焰冲击 (TankBuster/Lethal) · 白牛清汁单体10%减伤", "P1 Hot Impact (Physical Tankbuster / Lethal) - Taurochole (single-target heal & 10% mitigation)")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_48639_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("赤热二连平A (TankBuster/High) · 混合强化受疗", "P1 Attack (Physical Tankbuster / High) - Krasis (single-target healing boost) [2 hits]")
            .UseCommand("mit.ally.krasis");
        plan.OnMechanic("p1_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (MultiHit/Medium) · 整体论群盾+10%群减", "P1 Alley-oop Inferno (Magical Multi-Hit / Medium) - Holos (party heal, shield & 10% mitigation) [8 hits]")
            .UseCommand("mit.party.holos");
        plan.OnMechanic("p1_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (Raidwide/High) · 坚角清汁全团减伤", "P1 Cutback Blaze (Magical Raidwide / High) - Kerachole (party 10% mitigation & regen)")
            .UseCommand("mit.party.kerachole");
        plan.OnMechanic("p1_48639_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("红炎段后半平A (TankBuster/Medium) · 白牛清汁稳T血线", "P1 Attack (Physical Tankbuster / Medium) - Taurochole (single-target heal & 10% mitigation) [3 hits]")
            .UseCommand("mit.ally.taurochole");
        plan.OnMechanic("p1_46520_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (Raidwide/Medium) · 泛海马全团多层盾", "P1 Divers' Dare (Magical Raidwide / Medium) - Panhaima (party multi-stack shield)")
            .UseCommand("mit.party.panhaima");
        plan.OnMechanic("p1_48640_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("转阶段前平A (TankBuster/Low) · 混合强化受疗", "P1 Attack (Physical Tankbuster / Low) - Krasis (single-target healing boost) [2 hits]")
            .UseCommand("mit.ally.krasis");
    }
}
