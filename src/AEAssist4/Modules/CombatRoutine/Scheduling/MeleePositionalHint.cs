using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// 只复制本帧绘图所需的值；不向 ImGui 绘制回调传递借用的实体、状态数组或原生相机。
internal readonly record struct MeleePositionalHint(
    WorldProjection Projection, Vector3 Center, float Facing, float Radius,
    byte Desired, bool Aligned, float Progress)
{
    internal const float HalfArc = MathF.PI / 4f;
    internal int SectorCount => Desired == MeleePositionalAdvisor.Flank ? 2 : 1;

    internal float SectorFacing(int index) => Facing + (Desired == MeleePositionalAdvisor.Rear
        ? MathF.PI
        : index == 0 ? MathF.PI / 2f : -MathF.PI / 2f);

    internal static bool TryTarget(in CombatFrame frame, out EntitySnapshot target)
    {
        target = default;
        return frame.CurrentTarget.ObjectId is { } id && id != 0
            && FrameQuery.TryFindEntity(in frame, id, out target)
            && target is { IsTargetable: true, IsHostile: true, IsDead: false }
            && target.PositionYalms is { } center && Geometry.IsFinite(center)
            && target.HitboxRadiusYalms is { } radius && float.IsFinite(radius) && radius >= 0;
    }

    internal static MeleePositionalHint? Capture(in CombatFrame frame, byte desired,
        in ExecutionWindow window, IMemApiWorldProjection? camera)
    {
        // desired 来自本帧的 MeleePositionalAdvisor，已限定近战 DPS；此处再兜底拦截远程职业。
        if (desired is not (MeleePositionalAdvisor.Rear or MeleePositionalAdvisor.Flank)
            || JobRangeFacts.IsRanged(frame.Player.Role ?? JobRole.None)
            || camera is null
            || !TryTarget(in frame, out var target)
            || JobActionPositional.IsTargetOmnidirectional(in frame, in target)
            || target.PositionYalms is not { } center || target.HitboxRadiusYalms is not { } radius
            || target.FacingRadians is not { } facing || !float.IsFinite(facing)
            || frame.Player.PositionYalms is not { } player || !Geometry.IsFinite(player)
            || !camera.TryGetProjection(out var projection))
            return null;

        // X/Z 重合时没有方位角，保留期望身位提示，但不判定为已到位。
        var aligned = false;
        if (Geometry.TryBearing(center, player, out var bearing)
            && Geometry.TryShortestTurn(facing, bearing, out var offset))
        {
            // 与模拟器相同：正面、背面包含边界，侧面不包含边界。
            var angle = MathF.Abs(offset);
            aligned = desired == MeleePositionalAdvisor.Rear
                ? angle >= 3 * HalfArc
                : angle > HalfArc && angle < 3 * HalfArc;
        }

        var progress = window.GcdDurationMs is { } duration && duration > 0 && window.GcdRemainingMs is { } remaining
            ? Math.Clamp(1f - (float)remaining / duration, 0f, 1f)
            : 1f;
        return new MeleePositionalHint(projection, center, facing, radius, desired, aligned, progress);
    }
}
