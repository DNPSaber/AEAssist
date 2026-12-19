using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Reaper;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17_047, 25_047);
        plan.AllowBurstWindow("p2", 77_047, 97_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 224_787);
        plan.AllowBurstWindow("p2", 257_047, 265_047);

        plan.OnMechanic("p2", "p2_40197_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 钻石星尘（上天前致命全屏AOE交神秘纹）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40211_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 神圣射线（镜子后致命全屏分摊交神秘纹）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 攻击 #3（物理死刑交牵制）", "P2 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [2 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40212_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 光之失控（上天前致命全屏AOE交神秘纹）", "P2 Light Rampant (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40333_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 绝对零度（转场不可选中前先开神秘纹覆盖AOE）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [intermission]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2", "p2_40226_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P2 融合光波（光之泛滥尾段致命AOE交神秘纹）", "P2 Junction (Magical Raidwide / Lethal) - Arcane Crest (personal shield) [finale]")
            .UseCommand("mit.self.arcane_crest")
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
