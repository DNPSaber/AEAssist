using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 机制库零分配数学与确定性哈希工具集。
/// 坐标系沿用 FFXIV XZ 平面约定：<c>Vector2(X, Z)</c>，北向为 <c>(0, -1)</c>，东向为 <c>(+1, 0)</c>，
/// 朝向弧度 <c>f</c> 对应单位前向向量 <c>(sin f, cos f)</c>。
/// </summary>
public static class MechanicsMath
{
    /// <summary>两倍圆周率常量。</summary>
    public const float TwoPi = MathF.PI * 2f;

    /// <summary>默认正北单位向量（FFXIV XZ 平面中 -Z 为正北）。</summary>
    public static Vector2 TrueNorthXZ => new(0f, -1f);

    /// <summary>计算字符串的确定性 64 位 FNV-1a 哈希（跨进程稳定，零堆分配）。</summary>
    public static ulong Fnv1a64(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0UL;
        return Fnv1a64(text.AsSpan());
    }

    /// <summary>计算字符切片的确定性 64 位 FNV-1a 哈希（零堆分配）。</summary>
    public static ulong Fnv1a64(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
            return 0UL;

        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var hash = offsetBasis;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            hash ^= (byte)(c & 0xFF);
            hash *= prime;
            hash ^= (byte)(c >> 8);
            hash *= prime;
        }
        return hash == 0UL ? 1UL : hash;
    }

    /// <summary>由游戏朝向弧度 <paramref name="facingRad"/> 计算 XZ 平面单位前向向量 <c>(sin f, cos f)</c>。</summary>
    public static Vector2 DirectionFromFacing(float facingRad)
    {
        var (sin, cos) = MathF.SinCos(facingRad);
        return new Vector2(sin, cos);
    }

    /// <summary>由 XZ 平面方向向量计算游戏朝向弧度（零向量返回 0）。</summary>
    public static float FacingFromDirection(Vector2 dirXZ)
    {
        if (dirXZ.LengthSquared() <= 1e-10f)
            return 0f;
        return MathF.Atan2(dirXZ.X, dirXZ.Y);
    }

    /// <summary>计算从 <paramref name="fromXZ"/> 指向 <paramref name="toXZ"/> 的游戏朝向弧度。</summary>
    public static float FacingBetween(Vector2 fromXZ, Vector2 toXZ) =>
        FacingFromDirection(toXZ - fromXZ);

    /// <summary>将三维世界坐标投影为 XZ 平面二维坐标。</summary>
    public static Vector2 ToXZ(Vector3 pos) => new(pos.X, pos.Z);

    /// <summary>将角度规整至 <c>(-π, π]</c> 区间。</summary>
    public static float NormalizeSignedAngle(float rad)
    {
        var a = rad % TwoPi;
        if (a > MathF.PI)
            a -= TwoPi;
        else if (a <= -MathF.PI)
            a += TwoPi;
        return a;
    }

    /// <summary>将角度规整至 <c>[0, 2π)</c> 区间。</summary>
    public static float NormalizePositiveAngle(float rad)
    {
        var a = rad % TwoPi;
        if (a < 0f)
            a += TwoPi;
        return a >= TwoPi ? 0f : a;
    }

    /// <summary>将弧度规范化至 <c>[-π, π)</c> 区间。</summary>
    public static float WrapAngleRad(float angleRad)
    {
        var wrapped = (angleRad + MathF.PI) % TwoPi;
        if (wrapped < 0f)
            wrapped += TwoPi;
        return wrapped - MathF.PI;
    }

    /// <summary>计算两个朝向角之间的有符号最短差值（结果落在 <c>(-π, π]</c>）。</summary>
    public static float AngleDelta(float fromRad, float toRad) =>
        NormalizeSignedAngle(toRad - fromRad);

    /// <summary>安全归一化 XZ 平面向量；接近零向量或非有限值时返回 <paramref name="fallback"/>。</summary>
    public static Vector2 NormalizeOrDefault(Vector2 v, Vector2 fallback)
    {
        var lenSq = v.LengthSquared();
        if (lenSq <= 1e-10f || !float.IsFinite(lenSq))
            return fallback;
        return v / MathF.Sqrt(lenSq);
    }

    /// <summary>
    /// 计算点 <paramref name="pointXZ"/> 围绕中心 <paramref name="centerXZ"/> 相对于基准北向 <paramref name="refNorthDirXZ"/>
    /// 的顺时针极角（落在 <c>[0, 2π)</c>，顺时针递增：北 → 东 → 南 → 西）。
    /// </summary>
    public static float ClockwiseAngleAround(Vector2 centerXZ, Vector2 refNorthDirXZ, Vector2 pointXZ)
    {
        var north = NormalizeOrDefault(refNorthDirXZ, TrueNorthXZ);
        var east = new Vector2(-north.Y, north.X);
        var rel = pointXZ - centerXZ;
        if (rel.LengthSquared() <= 1e-10f)
            return 0f;

        var forwardDot = Vector2.Dot(rel, north);
        var rightDot = Vector2.Dot(rel, east);
        return NormalizePositiveAngle(MathF.Atan2(rightDot, forwardDot));
    }
}
