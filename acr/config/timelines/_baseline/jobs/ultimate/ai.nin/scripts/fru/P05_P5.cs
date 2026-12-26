using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Ninja;

public sealed class P05_P5Script : ITimelineJobScript
{
    private const uint MudraStatusId = 496u;
    private const uint TenChiJinStatusId = 1186u;
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 0, 8_217);
        plan.AllowBurstWindow("p5", 113_217, 128_217);
        plan.AllowBurstWindow("p5", 143_552, 151_552);
        plan.AllowBurstWindow("p5", 203_552, 211_552);
        plan.AllowBurstWindow("p5", 233_217, 248_217);
        plan.AllowBurstWindow("p5", 263_552, 271_552);
        plan.AllowBurstWindow("p5", 323_552, 331_552);
        plan.AllowBurstWindow("p5", 353_217, 363_552);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 光尘之剑（Physical/Raidwide/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 光尘之剑（Physical/Raidwide/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 光尘之剑（Physical/Raidwide/Lethal）· 残影", "[D1] P5 Fulgent Blade (Physical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 光尘之剑（Physical/Raidwide/Lethal）· 残影", "[D2] P5 Fulgent Blade (Physical Raidwide / Lethal) - Shade Shift")
            .Poll(TryUseShadeShift);

        plan.OnMechanic("p5_40315_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P5 光与暗的孤翼（Physical/TankBuster/Lethal）· 牵制 · 错峰牵制(物理)", "[D2] P5 Wings Dark and Light (Physical TankBuster / Lethal) - Feint - staggered Feint (Physical)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p5_40306_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P5 光尘之剑（Physical/Raidwide/Lethal）· 牵制 · 错峰牵制(物理)", "[D1] P5 Fulgent Blade (Physical Raidwide / Lethal) - Feint - staggered Feint (Physical)")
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
