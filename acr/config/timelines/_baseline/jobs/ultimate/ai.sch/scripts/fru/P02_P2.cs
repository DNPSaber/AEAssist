using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Scholar;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ExcogitationKey = new("excogitation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 77047, 92047);
        plan.HoldBurstWindow("p2", 179036, 204787);
        plan.AllowBurstWindow("p2", 204787, 219787);

        plan.OnMechanic("p2", "p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩 #1（开场致命死刑交生命回生法）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Protraction (max HP & healing boost) [opener, tank swap]")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p2", "p2_40192_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 四剑斩 #2（致命死刑交深谋远虑之策）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Excogitation fallback if Aetherflow ready [tank swap]")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（致命AOE前召唤炽天铺慰藉盾）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p2", "p2_40209_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘罪神圣（跑位多段AOE开炽天附体HoT）", "P2 Sinbound Holy (Magical Multi-Hit / High) - Seraphism (party instant shields & HoT) [8 hits]")
            .UseCommand("mit.party.seraphism");
        plan.OnMechanic("p2", "p2_40211_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 神圣射线（落地致命分摊交野战治疗阵）", "P2 Hallowed Ray (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [post-retarget]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p2", "p2_40176_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 镜之国前平A（死刑交深谋远虑之策）", "P2 Attack (Physical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_40176_6", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控前平A（死刑交生命回生法）", "P2 Attack (Physical Tankbuster / Medium) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p2", "p2_40176_7", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控后平A（死刑交深谋远虑之策）", "P2 Attack (Physical Tankbuster / Medium) - Excogitation fallback if Aetherflow ready [2 hits]")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（致命魔法AOE交异想的幻光）", "P2 Light Rampant (Magical Raidwide / Lethal) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p2", "p2_40217_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光爆（多段AOE交野战治疗阵）", "P2 Powerful Light (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen) [2 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p2", "p2_40333_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 绝对零度（转冰晶致命AOE交野战治疗阵）", "P2 Absolute Zero (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p2", "p2_40257_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 严冬射线（死刑交深谋远虑之策）", "P2 Hiemal Ray (Magical Tankbuster / Low) - Excogitation fallback if Aetherflow ready")
            .Run(TryExcogitation);
        plan.OnMechanic("p2", "p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（进P3前致命AOE交野战治疗阵）", "P2 Junction (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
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
