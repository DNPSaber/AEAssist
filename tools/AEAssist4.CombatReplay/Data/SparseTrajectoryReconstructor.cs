using System.Numerics;

namespace AEAssist4.CombatReplay.Data;

/// <summary>
/// 稀疏坐标轨迹重建器：
/// 对 FFLogs 等仅在事件发生时附带坐标的轨道进行速度钳位分段线性插值（超出阈值识别为位移/击退/瞬移直接阶跃），
/// 并对朝向角做最短圆弧插值，避免瞬移造成虚假“穿墙滑行”。
/// </summary>
public static class SparseTrajectoryReconstructor
{
    /// <summary>常规玩家平滑移动速度上限（yalms/s，略高于疾跑 7.8y/s）。</summary>
    public const float DefaultMaxSmoothSpeedYalmsPerSec = 8.5f;

    /// <summary>瞬移/击退跳变最小距离阈值（yalms）。</summary>
    public const float DefaultTeleportJumpDistanceYalms = 6.0f;

    /// <summary>按速度钳位与最短圆弧朝向采样指定时刻的实体位姿。</summary>
    public static void SamplePoseClamped(
        ReplayActorTrack track,
        long atMs,
        out Vector2 posXZ,
        out float facingRad,
        out bool isMoving,
        out bool isTargetable,
        out bool isTeleportStep,
        float maxSmoothSpeedYalmsPerSec = DefaultMaxSmoothSpeedYalmsPerSec,
        float teleportJumpDistanceYalms = DefaultTeleportJumpDistanceYalms)
    {
        isTeleportStep = false;
        var waypoints = track.Waypoints;
        if (waypoints.Count == 0)
        {
            posXZ = Vector2.Zero;
            facingRad = 0f;
            isMoving = false;
            isTargetable = track.InitialTargetable;
            return;
        }

        if (atMs <= waypoints[0].AtMs || waypoints.Count == 1)
        {
            var first = waypoints[0];
            posXZ = new Vector2(first.X, first.Z);
            facingRad = first.FacingRad;
            isMoving = false;
            isTargetable = first.IsTargetable;
            return;
        }

        var last = waypoints[^1];
        if (atMs >= last.AtMs)
        {
            posXZ = new Vector2(last.X, last.Z);
            facingRad = last.FacingRad;
            isMoving = false;
            isTargetable = last.IsTargetable;
            return;
        }

        var lo = 0;
        var hi = waypoints.Count - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (waypoints[mid].AtMs <= atMs)
                lo = mid;
            else
                hi = mid;
        }

        var a = waypoints[lo];
        var b = waypoints[hi];
        var spanMs = Math.Max(1L, b.AtMs - a.AtMs);
        var spanSec = spanMs * 0.001f;
        var ax = new Vector2(a.X, a.Z);
        var bx = new Vector2(b.X, b.Z);
        var delta = bx - ax;
        var dist = delta.Length();
        var impliedSpeed = dist / spanSec;

        // 超过速度阈值且位移幅度显著 → 判定为位移技能/击退/拉回瞬移，阶跃保持至终点避免虚假横穿场地。
        if (dist >= teleportJumpDistanceYalms && impliedSpeed > maxSmoothSpeedYalmsPerSec)
        {
            isTeleportStep = true;
            var snapToEnd = (atMs - a.AtMs) >= (spanMs >> 1);
            posXZ = snapToEnd ? bx : ax;
            facingRad = snapToEnd ? b.FacingRad : a.FacingRad;
            isMoving = false;
            isTargetable = snapToEnd ? b.IsTargetable : a.IsTargetable;
            return;
        }

        var t = Math.Clamp((float)(atMs - a.AtMs) / spanMs, 0f, 1f);
        posXZ = Vector2.Lerp(ax, bx, t);
        isMoving = dist > 0.05f;
        facingRad = isMoving ? MathF.Atan2(delta.X, delta.Y) : LerpAngleShortest(a.FacingRad, b.FacingRad, t);
        isTargetable = a.IsTargetable;
    }

    /// <summary>沿最短圆弧线性插值两个弧度角。</summary>
    public static float LerpAngleShortest(float a, float b, float t)
    {
        var diff = MathF.IEEERemainder(b - a, MathF.Tau);
        return a + diff * Math.Clamp(t, 0f, 1f);
    }

    /// <summary>计算单条轨道全程累计移动距离（yalms）。</summary>
    public static double ComputeTotalMoveDistance(ReplayActorTrack track)
    {
        var wps = track.Waypoints;
        if (wps.Count < 2)
            return 0.0;

        double total = 0.0;
        for (var i = 1; i < wps.Count; i++)
        {
            var dx = wps[i].X - wps[i - 1].X;
            var dz = wps[i].Z - wps[i - 1].Z;
            var d = Math.Sqrt(dx * dx + dz * dz);
            if (d >= 0.05 && d <= 100.0)
                total += d;
        }

        return total;
    }
}
