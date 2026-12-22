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
        // Tanks
        new(16461u, "Intervene", DisplacementKind.GapCloseToTarget, 20f),
        new(7386u, "Onslaught", DisplacementKind.GapCloseToTarget, 20f),
        new(36924u, "Shadowstride", DisplacementKind.GapCloseToTarget, 20f),
        new(36934u, "Trajectory", DisplacementKind.GapCloseToTarget, 20f),
        // Melee
        new(25762u, "Thunderclap", DisplacementKind.GapCloseToTarget, 20f),
        new(164u, "Elusive Jump", DisplacementKind.BackstepFromFacing, 15f),
        new(25777u, "Winged Glide", DisplacementKind.GapCloseToTarget, 20f),
        new(2248u, "Shukuchi", DisplacementKind.DashForward, 15f),
        new(7492u, "Gyoten", DisplacementKind.GapCloseToTarget, 20f),
        new(7493u, "Yaten", DisplacementKind.BackstepFromFacing, 10f),
        new(24401u, "Hell's Ingress", DisplacementKind.DashForward, 15f),
        new(24402u, "Hell's Egress", DisplacementKind.BackstepFromFacing, 15f),
        new(34646u, "Slither", DisplacementKind.GapCloseToTarget, 20f),
        // Physical Ranged
        new(112u, "Repelling Shot", DisplacementKind.BackstepFromFacing, 10f),
        new(16010u, "En Avant", DisplacementKind.DashForward, 10f),
        // Casters & Healers
        new(7506u, "Corps-a-corps", DisplacementKind.GapCloseToTarget, 25f),
        new(7515u, "Displacement", DisplacementKind.BackstepFromFacing, 15f),
        new(155u, "Aetherial Manipulation", DisplacementKind.GapCloseToTarget, 25f),
        new(34684u, "Smudge", DisplacementKind.DashForward, 15f),
        new(24315u, "Icarus", DisplacementKind.GapCloseToTarget, 25f),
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
            {
                var fwd = new Vector2(MathF.Sin(playerFacingRad), MathF.Cos(playerFacingRad));
                return playerXZ + fwd * spec.DistanceYalms;
            }
            default:
                return playerXZ;
        }
    }
}
