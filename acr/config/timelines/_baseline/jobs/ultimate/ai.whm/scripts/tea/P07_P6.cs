using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.WhiteMage;

public sealed class P07_P6Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6670, 77913);
        plan.AllowBurstWindow("p6", 77913, 92913);
        plan.AllowBurstWindow("p6", 197913, 212913);
        plan.AllowBurstWindow("p6", 317913, 332913);

        plan.OnMechanic("p6_19083_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 完美亚历山大开场平砍（坦克保护交神祝祷）", "P6 Attack (Physical Tankbuster / Medium) - Divine Benison (single-target shield) [opener, 2 hits]")
            .UseCommand("mit.ally.benison")
            .Confirm("divine-benison", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18528_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 未来观测α污名神判（高伤死刑交神祝祷）", "P6 Plaint of Obloquy (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p6_18530_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 未来观测α连带神判（分摊AOE交节制）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance");
        plan.OnMechanic("p6_18577_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 诛罚1（致命死刑交水流幕）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 未来观测β连带神判（分摊AOE交全大赦）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚2（致命死刑交水流幕）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.ally.aquaveil");
        plan.OnMechanic("p6_18577_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 诛罚2（致命死刑交神祝祷）", "P6 Ordained Punishment (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 株连1（致命八人分摊AOE交节制）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Temperance (party mitigation & healing boost)")
            .UseCommand("mit.party.temperance")
            .Confirm("temperance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p6_18579_3", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 加重诛罚3（致命死刑交神祝祷）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [tank swap, 3 hits]")
            .UseCommand("mit.ally.benison");
        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 株连2（致命八人分摊AOE交全大赦）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary");
        plan.OnMechanic("p6_19083_10", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P6 狂暴前平砍（坦克保护交水流幕）", "P6 Attack (Physical Tankbuster / Low) - Aquaveil (single-target mitigation) [2 hits]")
            .UseCommand("mit.ally.aquaveil");
    }
}
