using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P02_P2Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 17_047, 25_047);
        plan.AllowBurstWindow("p2", 77_047, 92_047);
        plan.HoldBurstWindow("p2", 179_036, 204_787);
        plan.AllowBurstWindow("p2", 204_787, 219_787);
        plan.AllowBurstWindow("p2", 257_047, 265_047);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 四剑斩（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P2 Quadruple Slap (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P2 光之失控（Magical/Raidwide/Lethal）· 残影", "[D1] P2 Light Rampant (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P2 光之失控（Magical/Raidwide/Lethal）· 残影", "[D2] P2 Light Rampant (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId)
            || frame.HasPlayerStatus(TenChiJinStatusId)
            || !FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
        {
            return false;
        }

        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryUseShadeShift(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPlayerStatus(MudraStatusId) || frame.HasPlayerStatus(TenChiJinStatusId))
            return false;

        ctx.InvokeCommand("mit.self.shade_shift");
        return true;
    }
}
