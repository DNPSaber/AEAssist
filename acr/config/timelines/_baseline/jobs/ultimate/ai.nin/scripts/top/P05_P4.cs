using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Ninja;

public sealed class P05_P4Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22_555, 30_555);

        plan.OnMechanic("p4_31612_1", TimelineAnchor.Impact, leadMs: 4000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 蓝屏（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D2] P4 Blue Screen (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || !FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }
}
