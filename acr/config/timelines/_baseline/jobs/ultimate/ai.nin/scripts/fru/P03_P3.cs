using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3", "p3-end");

        plan.AllowBurstWindow("p3", 53_172, 68_172);
        plan.AllowBurstWindow("p3", 105_432, 113_432);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 残影", "[D1] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 残影", "[D2] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P3 黑色光环（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P3 Black Halo (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p3_40182_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P3 暗夜舞蹈（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D2] P3 Darkest Dance (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);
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
