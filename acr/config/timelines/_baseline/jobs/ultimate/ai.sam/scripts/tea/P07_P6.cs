using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.Samurai;

public sealed class P07_P6Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p6");

        plan.HoldBurstWindow("p6", 6_670, 77_913);
        plan.AllowBurstWindow("p6", 77_913, 92_913);
        plan.AllowBurstWindow("p6", 134_579, 142_579);
        plan.AllowBurstWindow("p6", 197_913, 212_913);
        plan.AllowBurstWindow("p6", 317_913, 332_913);
        plan.AllowBurstWindow("p6", 374_579, 382_579);

        plan.OnMechanic("p6_18579_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚1（高伤魔法死刑交天眼通）", "P6 Ordained Capital Punishment (Magical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_19083_5", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 物理平A（覆盖死刑后物理平A交牵制）", "P6 Attack (Physical Tankbuster / Low) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18530_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 连带神判2（未来观测β高伤AOE开天眼通自保）", "P6 Plaint of Solidarity (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu");

        plan.OnMechanic("p6_18579_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 加重诛罚2（致命魔法死刑交天眼通）", "P6 Ordained Capital Punishment (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_18580_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 株连1（大审判致命全团AOE交天眼通）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p6_19083_9", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 物理平A2（交牵制覆盖坦克平A）", "P6 Attack (Physical Tankbuster / Low) - Feint if targetable [3 hits]")
            .Run(TryFeintIfTargetable);

        plan.OnMechanic("p6_18580_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P6 株连2（大审判致命全团AOE交天眼通）", "P6 Irresistible Grace (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryFeintIfTargetable(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, FeintKey) is not { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true }
            || !FrameQuery.TryCurrentEntity(frame, out var target)
            || TargetSelection.Admit(frame, target.ObjectId) != TargetAdmission.Admitted
            || target.IsHostile != true
            || (FrameQuery.HitboxDistanceYalms(frame.Player, target) is { } distance && distance > 10f))
        {
            return;
        }

        ctx.InvokeCommand("mit.party.feint");
    }
}
