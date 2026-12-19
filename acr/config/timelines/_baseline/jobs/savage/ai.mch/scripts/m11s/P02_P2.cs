using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 48_497, 63_497);

        plan.OnMechanic("p2_46086_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 天顶的主宰 — 致命物理全团，提前 3s 策动减伤", "P2 Crown of Arcadia (Physical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_46085_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 兵器库平A死刑 — 提前 3s 武装解除压制，确保转 P3 火焰流冷却就绪", "P2 Attack (Physical Tankbuster / Low) - Dismantle (party mitigation) [3 hits]")
            .UseCommand("mit.party.dismantle")
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);
    }
}
