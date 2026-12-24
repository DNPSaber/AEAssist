using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Reaper;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 10_605);
        plan.AllowBurstWindow("p5", 113_217, 133_217);
        plan.AllowBurstWindow("p5", 143_552, 151_552);
        plan.AllowBurstWindow("p5", 203_552, 211_552);
        plan.AllowBurstWindow("p5", 233_217, 253_217);
        plan.AllowBurstWindow("p5", 263_552, 271_552);
        plan.AllowBurstWindow("p5", 323_552, 331_552);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5", "p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #1（物理致命全屏AOE交牵制）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40311_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回 #1（致命全屏连击交神秘纹）", "P5 Akh Morn (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40317_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光之波涛 #1（光暗之波高伤全屏交神秘纹）", "P5 Cruel Path of Light (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40326_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（致命全屏AOE交神秘纹）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #2（物理致命全屏AOE交牵制）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40312_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回 #2（致命全屏连击交神秘纹）", "P5 Akh Morn (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40317_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 光之波涛 #5（二轮光暗之波高伤全屏交神秘纹）", "P5 Cruel Path of Light (Magical Raidwide / High) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p5", "p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #3（物理致命全屏AOE交牵制）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p5", "p5_40312_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P5 死亡轮回 #3（狂暴前致命全屏连击交神秘纹）", "P5 Akh Morn (Magical Raidwide / Lethal) - Arcane Crest (personal shield)")
            .UseCommand("mit.self.arcane_crest")
            .RetryUntilWindowEnd()
            .Confirm("arcane-crest", timeoutMs: 4000, phaseBound: true);
    }
}
