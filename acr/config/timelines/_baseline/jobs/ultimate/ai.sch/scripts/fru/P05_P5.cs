using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Scholar;

public sealed class P05_P5Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8217);
        plan.AllowBurstWindow("p5", 113217, 128217);
        plan.AllowBurstWindow("p5", 233217, 248217);
        plan.AllowBurstWindow("p5", 353217, 363552);

        plan.OnMechanic("p5", "p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #1（开场致命AOE交异想的幻光）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost) [opener]")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p5", "p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #1（致命分摊AOE交野战治疗阵）", "P5 Akh Morn (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼 #1（致命死刑交深谋远虑之策）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [tank swap]")
            .Run(TryExcogitation);
        plan.OnMechanic("p5", "p5_39880_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼 #1（双T死刑交生命回生法）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p5", "p5_40317_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光之波涛 #1（踩塔连续AOE交野战治疗阵）", "P5 Cruel Path of Light (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_40317_4", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光之波涛 #4（跑位踩塔开疾风怒涛之计）", "P5 Cruel Path of Light (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p5", "p5_40326_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 潘多拉魔盒（致命大AOE交野战治疗阵）", "P5 Pandora's Box (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #2（召唤炽天铺慰藉盾）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p5", "p5_40311_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #2（致命分摊交异想的幻光）", "P5 Akh Morn (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p5", "p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #2（叠加野战治疗阵）", "P5 Akh Morn (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼 #2（致命死刑交深谋远虑之策）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [tank swap]")
            .Run(TryExcogitation);
        plan.OnMechanic("p5", "p5_39880_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光与暗的孤翼 #2（双T死刑交生命回生法）", "P5 Wings Dark and Light (Magical Tankbuster / Lethal) - Protraction (max HP & healing boost) [tank swap]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p5", "p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 光尘之剑 #3（致命AOE交野战治疗阵）", "P5 Fulgent Blade (Physical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p5", "p5_40115_12", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 尾段平A（死刑交深谋远虑之策）", "P5 unknown_9cb3 (Physical Tankbuster / High) - Excogitation fallback if Aetherflow ready [finale, tank swap]")
            .Run(TryExcogitation);
        plan.OnMechanic("p5", "p5_40311_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 死亡轮回 #3（狂暴前致命分摊开疾风怒涛之计）", "P5 Akh Morn (Magical Raidwide / Lethal) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p5", "p5_40312_3", TimelineAnchor.Impact, leadMs: 1500, windowMs: 2000)
            .Note("P5 死亡轮回 #3（开启炽天附体全队HoT+瞬发盾）", "P5 Akh Morn (Magical Raidwide / Lethal) - Seraphism (party instant shields & HoT)")
            .UseCommand("mit.party.seraphism");
        plan.OnMechanic("p5", "p5_40115_16", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 狂暴前平A（死刑交生命回生法）", "P5 unknown_9cb3 (Physical Tankbuster / Low) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
    }

    private static void TryExcogitation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 }
            && FrameQuery.Action(in frame, ExcogitationKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }
}
