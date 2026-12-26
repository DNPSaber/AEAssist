using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Machinist;

public sealed class P02_P2Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey DismantleKey = new("dismantle");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 49849);
        plan.AllowBurstWindow("p2", 154849, 169849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 3000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 分裂灾变 (TankBuster/Magical/Lethal) · 落地后武装解除降伤（目标可选中且就绪时）", "[D3] Split Scourge (Magical TankBuster / Lethal) - Dismantle if boss targetable & ready [post-retarget]")
            .Poll(TryUseDismantle);
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 补天之手 (Raidwide/Magical/Lethal) · 策动团减", "[D3] The Fixer (Magical Raidwide / Lethal) - Tactician (party mit)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 喋血 (Raidwide/Magical/Lethal) · 策动团减", "[D3] Slaughtershed (Magical Raidwide / Lethal) - Tactician (party mit)")
            .UseCommand("mit.party.tactician")
            .RetryUntilWindowEnd()
            .Confirm("tactician", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("追猎重击 (P2末尾击退) · 亲疏自行防击退", "P2 Raptor Knuckles (Physical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb")
            .Confirm("arms-length", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryUseDismantle(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame))
            return false;
        if (FrameQuery.Action(in frame, DismantleKey) is
            { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsOffCooldown: true })
            ctx.InvokeCommand("mit.party.dismantle");
        return true;
    }
}
