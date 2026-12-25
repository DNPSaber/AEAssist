using System.Numerics;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>技能位移类型。</summary>
public enum DisplacementKind : byte
{
    /// <summary>非位移技能。</summary>
    None = 0,

    /// <summary>向目标突进（贴近至目标圈边缘）。</summary>
    GapCloseToTarget = 1,

    /// <summary>沿玩家朝向后跳（脱离危险或回拉）。</summary>
    BackstepFromFacing = 2,

    /// <summary>沿玩家朝向前冲（如舞者滑步）。</summary>
    DashForward = 3,

    /// <summary>向指定队友突进（如以太步，停在队友身边 0.35y）。</summary>
    GapCloseToAlly = 4,

    /// <summary>瞬移回黑魔纹中心（如魔纹步）。</summary>
    TeleportToLeyLines = 5,

    /// <summary>将当前黑魔纹重新定位于脚下（如移星/再绘）。</summary>
    RelocateLeyLines = 6,

    /// <summary>瞬移返回己方场地锚点（如镰刀回归地狱之门；无锚点坐标时保持原地不动）。</summary>
    TeleportToAnchor = 7,

    /// <summary>向指定地面坐标位移（如忍者缩地，受最大射程钳制）。</summary>
    GroundTarget = 8,

    /// <summary>向敌方目标或友方队友突进（如武僧雷鸣脚、蝰蛇蛇行、贤者神翼）。</summary>
    GapCloseToEnemyOrAlly = 9,
}

/// <summary>技能位移几何规约。</summary>
public readonly record struct ActionDisplacementSpec(
    uint ActionId,
    string Name,
    DisplacementKind Kind,
    float DistanceYalms);

/// <summary>
/// 全职业突进/后跳/位移技能目录：
/// 用于在三引擎闭环仿真中将 ACR 提交的位移技能实时回写为替身坐标变化，
/// 暴露“乱交突进进 AOE”或“后跳出圈/掉崖”的真实耦合缺陷。
/// </summary>
public static class ActionDisplacementCatalog
{
    private static readonly ActionDisplacementSpec[] Specs =
    [
        // Tanks (7.x authoritative IDs aligned with AEAssist4.Jobs & JobMobilityProfile)
        new(16461u, "Intervene", DisplacementKind.GapCloseToTarget, 20f),
        new(7386u, "Onslaught", DisplacementKind.GapCloseToTarget, 20f),
        new(36926u, "Shadowstride", DisplacementKind.GapCloseToTarget, 20f),
        new(36934u, "Trajectory", DisplacementKind.GapCloseToTarget, 20f),
        // Melee
        new(25762u, "Thunderclap", DisplacementKind.GapCloseToEnemyOrAlly, 20f),
        new(94u, "Elusive Jump", DisplacementKind.BackstepFromFacing, 15f),
        new(36951u, "Winged Glide", DisplacementKind.GapCloseToTarget, 20f),
        new(96u, "Dragonfire Dive", DisplacementKind.GapCloseToTarget, 20f),
        new(16480u, "Stardiver", DisplacementKind.GapCloseToTarget, 20f),
        new(2262u, "Shukuchi", DisplacementKind.GroundTarget, 20f),
        new(25777u, "Forked Raiju", DisplacementKind.GapCloseToTarget, 20f),
        new(7492u, "Gyoten", DisplacementKind.GapCloseToTarget, 20f),
        new(7493u, "Yaten", DisplacementKind.BackstepFromFacing, 10f),
        new(24401u, "Hell's Ingress", DisplacementKind.DashForward, 15f),
        new(24402u, "Hell's Egress", DisplacementKind.BackstepFromFacing, 15f),
        new(24403u, "Regress", DisplacementKind.TeleportToAnchor, 30f),
        new(34646u, "Slither", DisplacementKind.GapCloseToEnemyOrAlly, 20f),
        // Physical Ranged
        new(112u, "Repelling Shot", DisplacementKind.BackstepFromFacing, 10f),
        new(16010u, "En Avant", DisplacementKind.DashForward, 10f),
        // Casters & Healers
        new(37008u, "Aetherial Shift", DisplacementKind.DashForward, 15f),
        new(7506u, "Corps-a-corps", DisplacementKind.GapCloseToTarget, 25f),
        new(7515u, "Displacement", DisplacementKind.BackstepFromFacing, 15f),
        new(155u, "Aetherial Manipulation", DisplacementKind.GapCloseToAlly, 25f),
        new(7419u, "Between the Lines", DisplacementKind.TeleportToLeyLines, 25f),
        new(36988u, "Retrace", DisplacementKind.RelocateLeyLines, 0f),
        new(25835u, "Crimson Cyclone", DisplacementKind.GapCloseToTarget, 25f),
        new(34684u, "Smudge", DisplacementKind.DashForward, 15f),
        new(24295u, "Icarus", DisplacementKind.GapCloseToEnemyOrAlly, 25f),
        // Limited
        new(11401u, "Loom", DisplacementKind.DashForward, 15f),
        new(18325u, "J Kick", DisplacementKind.GapCloseToTarget, 25f),
    ];

    private static readonly Dictionary<uint, ActionDisplacementSpec> ById =
        Specs.ToDictionary(static s => s.ActionId);

    /// <summary>查询技能是否附带位移效果。</summary>
    public static bool TryGet(uint actionId, out ActionDisplacementSpec spec) =>
        ById.TryGetValue(actionId, out spec);

    /// <summary>计算位移后的 XZ 新坐标。</summary>
    public static Vector2 ApplyDisplacement(
        in ActionDisplacementSpec spec,
        Vector2 playerXZ,
        float playerFacingRad,
        Vector2? targetXZ,
        float targetHitboxRadiusYalms)
    {
        switch (spec.Kind)
        {
            case DisplacementKind.GapCloseToTarget:
            case DisplacementKind.GapCloseToEnemyOrAlly:
            {
                if (!targetXZ.HasValue)
                    return playerXZ;
                var toTarget = targetXZ.Value - playerXZ;
                var dist = toTarget.Length();
                var stopDist = MathF.Max(0.8f, targetHitboxRadiusYalms + 0.5f);
                if (dist <= stopDist + 0.05f)
                    return playerXZ;
                var travel = MathF.Min(spec.DistanceYalms, dist - stopDist);
                return playerXZ + (toTarget / dist) * travel;
            }
            case DisplacementKind.BackstepFromFacing:
            {
                var fwd = new Vector2(MathF.Sin(playerFacingRad), MathF.Cos(playerFacingRad));
                return playerXZ - fwd * spec.DistanceYalms;
            }
            case DisplacementKind.DashForward:
            case DisplacementKind.GroundTarget:
            {
                var fwd = new Vector2(MathF.Sin(playerFacingRad), MathF.Cos(playerFacingRad));
                return playerXZ + fwd * spec.DistanceYalms;
            }
            default:
                return playerXZ;
        }
    }

    /// <summary>计算地面指向位移（如缩地）后的 XZ 新坐标，无有效坐标时回退为朝向前冲。</summary>
    public static Vector2 ApplyGroundTargetDisplacement(
        in ActionDisplacementSpec spec,
        Vector2 playerXZ,
        Vector2? groundTargetXZ,
        float playerFacingRad)
    {
        if (groundTargetXZ is not { } target || !float.IsFinite(target.X) || !float.IsFinite(target.Y))
            return ApplyDisplacement(in spec, playerXZ, playerFacingRad, targetXZ: null, targetHitboxRadiusYalms: 0f);

        var delta = target - playerXZ;
        var dist = delta.Length();
        if (dist <= 0.05f)
            return playerXZ;
        var travel = MathF.Min(spec.DistanceYalms, dist);
        return playerXZ + (delta / dist) * travel;
    }

    /// <summary>计算指向队友或黑魔纹的位移后 XZ 新坐标（保留 <see cref="ApplyDisplacement"/> 供旧调用方使用）。</summary>
    public static Vector2 ApplyAllyOrLeyLinesDisplacement(
        in ActionDisplacementSpec spec,
        Vector2 playerXZ,
        Vector2? allyXZ,
        Vector2? leyLinesCenterXZ)
    {
        switch (spec.Kind)
        {
            case DisplacementKind.GapCloseToAlly:
            {
                if (!allyXZ.HasValue)
                    return playerXZ;
                var toAlly = allyXZ.Value - playerXZ;
                var dist = toAlly.Length();
                const float stopDist = 0.35f;
                if (dist <= stopDist + 0.05f)
                    return playerXZ;
                var travel = MathF.Min(spec.DistanceYalms, dist - stopDist);
                return playerXZ + (toAlly / dist) * travel;
            }
            case DisplacementKind.TeleportToLeyLines:
            case DisplacementKind.TeleportToAnchor:
            {
                if (!leyLinesCenterXZ.HasValue)
                    return playerXZ;
                var toCenter = leyLinesCenterXZ.Value - playerXZ;
                var dist = toCenter.Length();
                if (dist <= spec.DistanceYalms)
                    return leyLinesCenterXZ.Value;
                return playerXZ + (toCenter / dist) * spec.DistanceYalms;
            }
            case DisplacementKind.RelocateLeyLines:
                return playerXZ;
            default:
                return playerXZ;
        }
    }
}
