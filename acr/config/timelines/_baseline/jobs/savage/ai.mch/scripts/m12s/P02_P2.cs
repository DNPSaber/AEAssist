using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey DismantleKey = new("dismantle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34_849, 49_849);
        plan.AllowBurstWindow("p2", 154_849, 169_849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 3000)
            .Note("P2 分裂灾变 — 落地后致命魔法死刑，目标可选中且武装解除就绪时降伤", "P2 Split Scourge (Magical Tankbuster / Lethal) - Dismantle if boss targetable & ready [post-retarget]")
            .Poll(TryUseDismantle);

        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 补天之手 — 致命魔法全团，提前 3s 策动减伤", "P2 The Fixer (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 喋血 #1 — 致命魔法全团，提前 3s 策动减伤", "P2 Slaughtershed (Magical Raidwide / Lethal) - Tactician (party mitigation)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_44489_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 喋血 #2 — 终段致命魔法全团，提前 3s 武装解除降伤", "P2 Slaughtershed (Magical Raidwide / Lethal) - Dismantle (party mitigation)")
            .UseCommand("mit.party.dismantle")
            .RetryUntilWindowEnd()
            .Confirm("dismantle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P2 追猎重击 — 击退判定，提前 2.5s 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryUseDismantle(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame))
            return false;

        if (FrameQuery.Action(in frame, DismantleKey) is
            { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsOffCooldown: true })
        {
            ctx.InvokeCommand("mit.party.dismantle");
        }

        return true;
    }
}
