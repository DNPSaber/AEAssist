using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>危险原语几何形状类型（包含真实多边形与击退逆像）。</summary>
public enum HazardKind : byte
{
    /// <summary>圆形危险区。</summary>
    Circle = 0,
    /// <summary>月环危险区。</summary>
    Donut = 1,
    /// <summary>定向扇形危险区。</summary>
    Cone = 2,
    /// <summary>定向环形扇区危险区。</summary>
    DonutSector = 3,
    /// <summary>定向矩形。</summary>
    Rect = 4,
    /// <summary>十字形危险区。</summary>
    Cross = 5,
    /// <summary>线段胶囊危险区。</summary>
    Capsule = 6,
    /// <summary>击退解析逆像危险区。</summary>
    KnockbackPreImage = 7,
    /// <summary>真实多边形危险区（最多 8 顶点，精确射线/距离 SDF，不降级为外接圆）。</summary>
    Polygon = 8
}

/// <summary>击退解析逆像子模式编码。</summary>
public enum KnockbackPreImageMode : byte
{
    /// <summary>圆形场地内径向击退。</summary>
    RadialInCircle = 0,
    /// <summary>圆形场地内定向击退。</summary>
    DirectionalInCircle = 1,
    /// <summary>矩形场地内定向击退。</summary>
    DirectionalInRect = 2,
    /// <summary>矩形场地内径向击退。</summary>
    RadialInRect = 3
}

/// <summary>
/// 零分配值类型危险原语。复用 Contracts 1-Lipschitz SDF 内核并支持真实 <see cref="HazardKind.Polygon"/>。
/// </summary>
public readonly struct HazardPrimitive
{
    /// <summary>原语稳定标识。</summary>
    public uint Id { get; init; }

    /// <summary>几何形状类别。</summary>
    public HazardKind Kind { get; init; }

    /// <summary>危险归属确定性层级。</summary>
    public HazardCertainty Certainty { get; init; }

    /// <summary>形状原点（X, Z）。</summary>
    public Vector2 Origin { get; init; }

    /// <summary>辅助二维参数（胶囊终点 / 击退场地中心）。</summary>
    public Vector2 SecondaryPoint { get; init; }

    /// <summary>朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float FacingRadians { get; init; }

    /// <summary>主尺寸：半径 / 外径 / 前向长度 / 击退距离。</summary>
    public float Param1 { get; init; }

    /// <summary>次尺寸：内径 / 半角弧度 / 半宽 / 场地有效半径或半宽。</summary>
    public float Param2 { get; init; }

    /// <summary>第三尺寸：矩形后向长度 / 场地有效半长。</summary>
    public float Param3 { get; init; }

    /// <summary>多边形顶点内联缓冲（仅 <see cref="HazardKind.Polygon"/> 有效）。</summary>
    public Vector2Buffer8 PolygonVertices { get; init; }

    /// <summary>多边形有效顶点数（0..8）。</summary>
    public byte VertexCount { get; init; }

    /// <summary>击退逆像子模式。</summary>
    public KnockbackPreImageMode KnockbackMode { get; init; }

    /// <summary>危险生效起始时刻（秒）。</summary>
    public float StartSec { get; init; }

    /// <summary>危险生效结束时刻（秒）。</summary>
    public float EndSec { get; init; }

    /// <summary>是否处于移动或旋转状态。</summary>
    public bool IsMovingOrRotating { get; init; }

    /// <summary>运动参考基准时刻（秒）。</summary>
    public float MotionRefSec { get; init; }

    /// <summary>线速度（yalms/s）。</summary>
    public Vector2 LinearVelocity { get; init; }

    /// <summary>角速度（rad/s）。</summary>
    public float AngularVelocityRadPerSec { get; init; }

    /// <summary>引导者或归属实体 ID。</summary>
    public ulong OwnerEntityId { get; init; }

    /// <summary>危险权重。</summary>
    public float DangerWeight { get; init; }

    /// <summary>危险原语的遍历状态免疫/易伤与岛屿作用域条件。</summary>
    public HazardStateCondition StateCondition { get; init; }

    /// <summary>创建圆形危险原语。</summary>
    public static HazardPrimitive CreateCircle(
        Vector2 origin, float radiusYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMoving = false, Vector2 linearVelocity = default, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Circle, Certainty = certainty, Origin = origin,
            Param1 = MathF.Max(0f, radiusYalms), StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMoving || linearVelocity.LengthSquared() > 1e-8f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建月环危险原语。</summary>
    public static HazardPrimitive CreateDonut(
        Vector2 origin, float innerRadiusYalms, float outerRadiusYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMoving = false, Vector2 linearVelocity = default, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Donut, Certainty = certainty, Origin = origin,
            Param1 = MathF.Max(0f, outerRadiusYalms),
            Param2 = Math.Clamp(innerRadiusYalms, 0f, MathF.Max(0f, outerRadiusYalms)),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMoving || linearVelocity.LengthSquared() > 1e-8f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建定向扇形危险原语。</summary>
    public static HazardPrimitive CreateCone(
        Vector2 origin, float facingRadians, float radiusYalms, float halfAngleRadians, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Cone, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, radiusYalms), Param2 = Math.Clamp(halfAngleRadians, 0f, MathF.PI),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建定向环形扇区危险原语。</summary>
    public static HazardPrimitive CreateDonutSector(
        Vector2 origin, float facingRadians, float innerRadiusYalms, float outerRadiusYalms, float halfAngleRadians,
        float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.DonutSector, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, outerRadiusYalms),
            Param2 = Math.Clamp(innerRadiusYalms, 0f, MathF.Max(0f, outerRadiusYalms)),
            Param3 = Math.Clamp(halfAngleRadians, 0f, MathF.PI),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建定向矩形危险原语。</summary>
    public static HazardPrimitive CreateRect(
        Vector2 origin, float facingRadians, float lengthYalms, float halfWidthYalms, float backLengthYalms,
        float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, Vector2 linearVelocity = default,
        float angularVelocityRadPerSec = 0f, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Rect, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, lengthYalms), Param2 = MathF.Max(0f, halfWidthYalms), Param3 = MathF.Max(0f, backLengthYalms),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || linearVelocity.LengthSquared() > 1e-8f || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建十字形危险原语。</summary>
    public static HazardPrimitive CreateCross(
        Vector2 origin, float facingRadians, float armLengthYalms, float halfWidthYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, float angularVelocityRadPerSec = 0f, float motionRefSec = 0f,
        Vector2 linearVelocity = default) =>
        new()
        {
            Id = id, Kind = HazardKind.Cross, Certainty = certainty, Origin = origin, FacingRadians = facingRadians,
            Param1 = MathF.Max(0f, armLengthYalms), Param2 = MathF.Max(0f, halfWidthYalms),
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || linearVelocity.LengthSquared() > 1e-8f || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建线段胶囊危险原语。</summary>
    public static HazardPrimitive CreateCapsule(
        Vector2 start, Vector2 end, float halfWidthYalms, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMoving = false, Vector2 linearVelocity = default, float motionRefSec = 0f) =>
        new()
        {
            Id = id, Kind = HazardKind.Capsule, Certainty = certainty, Origin = start, SecondaryPoint = end,
            Param1 = MathF.Max(0f, halfWidthYalms), StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMoving || linearVelocity.LengthSquared() > 1e-8f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };

    /// <summary>创建真实多边形危险原语（保留顶点缓冲，精确判定）。</summary>
    public static HazardPrimitive CreatePolygon(
        ReadOnlySpan<Vector2> vertices, float startSec, float endSec,
        HazardCertainty certainty = HazardCertainty.DeterministicStatic,
        ulong ownerEntityId = 0, uint id = 0, float dangerWeight = 1f,
        bool isMovingOrRotating = false, Vector2 linearVelocity = default,
        float angularVelocityRadPerSec = 0f, float motionRefSec = 0f)
    {
        var buffer = default(Vector2Buffer8);
        var count = Math.Min(vertices.Length, 8);
        var centroid = Vector2.Zero;
        for (var i = 0; i < count; i++)
        {
            buffer[i] = vertices[i];
            centroid += vertices[i];
        }
        if (count > 0)
            centroid /= count;
        var boundingR = PolygonGeometry.ComputeBoundingRadius(centroid, vertices[..count]);

        return new HazardPrimitive
        {
            Id = id, Kind = HazardKind.Polygon, Certainty = certainty, Origin = centroid,
            Param1 = boundingR, PolygonVertices = buffer, VertexCount = (byte)count,
            StartSec = startSec, EndSec = endSec,
            IsMovingOrRotating = isMovingOrRotating || linearVelocity.LengthSquared() > 1e-8f || MathF.Abs(angularVelocityRadPerSec) > 1e-6f,
            MotionRefSec = motionRefSec, LinearVelocity = linearVelocity, AngularVelocityRadPerSec = angularVelocityRadPerSec,
            OwnerEntityId = ownerEntityId, DangerWeight = dangerWeight
        };
    }

    /// <summary>创建击退解析逆像危险原语。</summary>
    public static HazardPrimitive CreateKnockbackPreImage(
        KnockbackPreImageMode mode, Vector2 originOrPushDir, Vector2 arenaCenter,
        float pushDistanceYalms, float arenaEffectiveParam1, float arenaEffectiveParam2,
        float arenaRotationRadians, float startSec, float endSec, uint id = 0, float dangerWeight = 2f) =>
        new()
        {
            Id = id, Kind = HazardKind.KnockbackPreImage, Certainty = HazardCertainty.DeterministicStatic,
            KnockbackMode = mode, Origin = originOrPushDir, SecondaryPoint = arenaCenter,
            FacingRadians = arenaRotationRadians,
            Param1 = mode is KnockbackPreImageMode.RadialInCircle or KnockbackPreImageMode.RadialInRect
                ? pushDistanceYalms
                : MathF.Max(0f, pushDistanceYalms),
            Param2 = MathF.Max(0f, arenaEffectiveParam1),
            Param3 = MathF.Max(0f, arenaEffectiveParam2),
            StartSec = startSec, EndSec = endSec, DangerWeight = dangerWeight
        };

    /// <summary>返回升级为指定确定性层级后的副本。</summary>
    public HazardPrimitive WithCertainty(HazardCertainty certainty) => this with { Certainty = certainty };

    /// <summary>返回按 <paramref name="timeSec"/> 平移/旋转后的瞬时原语快照。</summary>
    public HazardPrimitive AtTime(float timeSec)
    {
        if (!IsMovingOrRotating)
            return this;

        var dt = timeSec - MotionRefSec;
        if (MathF.Abs(dt) < 1e-6f)
            return this;

        var offset = LinearVelocity * dt;
        var dAngle = AngularVelocityRadPerSec * dt;
        var newOrigin = Origin + offset;
        var newPoly = PolygonVertices;
        if (Kind == HazardKind.Polygon && VertexCount > 0)
        {
            var count = Math.Min((int)VertexCount, 8);
            if (MathF.Abs(dAngle) > 1e-6f)
            {
                // 游戏朝向约定 (sin f, cos f)：顺时针增加弧度对应 (x*cos + z*sin, -x*sin + z*cos)。
                var (sin, cos) = MathF.SinCos(dAngle);
                for (var i = 0; i < count; i++)
                {
                    var rel = newPoly[i] - Origin;
                    var rot = new Vector2((rel.X * cos) + (rel.Y * sin), (-rel.X * sin) + (rel.Y * cos));
                    newPoly[i] = newOrigin + rot;
                }
            }
            else if (offset.LengthSquared() > 0f)
            {
                for (var i = 0; i < count; i++)
                    newPoly[i] += offset;
            }
        }

        return this with
        {
            Origin = newOrigin,
            SecondaryPoint = Kind == HazardKind.Capsule ? SecondaryPoint + offset : SecondaryPoint,
            FacingRadians = FacingRadians + dAngle,
            PolygonVertices = newPoly,
            MotionRefSec = timeSec
        };
    }

    /// <summary>精确有符号距离（负 = 危险区内，正 = 安全区外）。</summary>
    public float SignedDistance(Vector2 p)
    {
        var p3 = new Vector3(p.X, 0f, p.Y);
        var o3 = new Vector3(Origin.X, 0f, Origin.Y);
        return Kind switch
        {
            HazardKind.Circle => new AoeCircle(o3, Param1).Distance(p3),
            HazardKind.Donut => new AoeDonut(o3, Param2, Param1).Distance(p3),
            HazardKind.Cone => new AoeCone(o3, FacingRadians, Param1, Param2).Distance(p3),
            HazardKind.DonutSector => new AoeDonutSector(o3, FacingRadians, Param2, Param1, Param3).Distance(p3),
            HazardKind.Rect => new AoeRect(o3, FacingRadians, Param1, Param2, Param3).Distance(p3),
            HazardKind.Cross => new AoeCross(o3, FacingRadians, Param1, Param2).Distance(p3),
            HazardKind.Capsule => new AoeCapsule(o3, new Vector3(SecondaryPoint.X, 0f, SecondaryPoint.Y), Param1).Distance(p3),
            HazardKind.KnockbackPreImage => SignedDistanceKnockbackPreImage(p),
            HazardKind.Polygon => SignedDistancePolygon(p),
            _ => float.PositiveInfinity
        };
    }

    private float SignedDistancePolygon(Vector2 p)
    {
        var count = Math.Min(VertexCount, (byte)8);
        var buf = PolygonVertices;
        Span<Vector2> verts = stackalloc Vector2[count];
        for (var i = 0; i < count; i++) verts[i] = buf[i];
        return PolygonGeometry.SignedDistanceOutside(p, verts);
    }

    /// <summary>计算给定时刻的有符号距离。</summary>
    public float SignedDistanceAt(Vector2 p, float timeSec) =>
        IsMovingOrRotating ? AtTime(timeSec).SignedDistance(p) : SignedDistance(p);

    /// <summary>将点沿最短解析路径推到危险原语外侧。</summary>
    public Vector2 ProjectOutside(Vector2 p, float margin)
    {
        if (SignedDistance(p) >= margin)
            return p;

        Span<Vector2> candidates = stackalloc Vector2[8];
        var count = EmitEscapeProjections(p, margin, candidates);
        if (count == 0)
            return p;

        var best = candidates[0];
        var bestDistSq = float.PositiveInfinity;
        for (var i = 0; i < count; i++)
        {
            var c = candidates[i];
            if (SignedDistance(c) < margin - 1e-3f)
                continue;
            var dSq = Vector2.DistanceSquared(p, c);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = c;
            }
        }
        return float.IsFinite(bestDistSq) ? best : candidates[0];
    }

    /// <summary>枚举从 <paramref name="p"/> 逃离该原语的解析候选投影点。</summary>
    public int EmitEscapeProjections(Vector2 p, float margin, Span<Vector2> dest)
    {
        var count = 0;
        var m = MathF.Max(0f, margin);
        switch (Kind)
        {
            case HazardKind.Circle:
            {
                var delta = p - Origin;
                var len = delta.Length();
                var dir = len > 1e-6f ? delta / len : new Vector2(1f, 0f);
                AddIfRoom(dest, ref count, Origin + (dir * (Param1 + m)));
                break;
            }
            case HazardKind.Donut:
            {
                var delta = p - Origin;
                var len = delta.Length();
                var dir = len > 1e-6f ? delta / len : new Vector2(1f, 0f);
                if (Param2 > m + 0.05f)
                    AddIfRoom(dest, ref count, Origin + (dir * MathF.Max(0f, Param2 - m)));
                else if (Param2 > m)
                    AddIfRoom(dest, ref count, Origin);
                AddIfRoom(dest, ref count, Origin + (dir * (Param1 + m)));
                break;
            }
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            {
                var halfAngle = Kind == HazardKind.Cone ? Param2 : Param3;
                var innerR = Kind == HazardKind.DonutSector ? Param2 : 0f;
                var outerR = Param1;
                ToLocal(Origin, FacingRadians, p, out var fwd, out var side);
                var (edgeSin, edgeCos) = MathF.SinCos(halfAngle);
                for (var sign = -1; sign <= 1; sign += 2)
                {
                    var s = side * sign;
                    var t = Math.Clamp((s * edgeSin) + (fwd * edgeCos), innerR, outerR);
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, (t * edgeCos) - (edgeSin * m), ((t * edgeSin) + (edgeCos * m)) * sign));
                }
                var delta = p - Origin;
                var len = delta.Length();
                var radialDir = len > 1e-6f ? delta / len : DirectionFromFacing(FacingRadians);
                AddIfRoom(dest, ref count, Origin + (radialDir * (outerR + m)));
                if (innerR > m + 0.05f)
                    AddIfRoom(dest, ref count, Origin + (radialDir * MathF.Max(0f, innerR - m)));
                else if (Kind == HazardKind.Cone)
                    AddIfRoom(dest, ref count, Origin - (DirectionFromFacing(FacingRadians) * (m + 0.1f)));
                break;
            }
            case HazardKind.Rect:
            {
                ToLocal(Origin, FacingRadians, p, out var fwd, out var side);
                var hw = Param2 + m;
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, -hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, Param1 + m, side));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -(Param3 + m), side));
                break;
            }
            case HazardKind.Cross:
            {
                ToLocal(Origin, FacingRadians, p, out var fwd, out var side);
                var hw = Param2 + m;
                var len = Param1 + m;
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, hw, hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, hw, -hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -hw, hw));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -hw, -hw));
                if (MathF.Abs(fwd) > hw)
                {
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, hw));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, -hw));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd >= 0f ? len : -len, side));
                }
                else if (MathF.Abs(side) > hw)
                {
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, hw, side));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -hw, side));
                    AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, fwd, side >= 0f ? len : -len));
                }
                break;
            }
            case HazardKind.Capsule:
            {
                var ab = SecondaryPoint - Origin;
                var lenSq = ab.LengthSquared();
                var t = lenSq > 1e-6f ? Math.Clamp(Vector2.Dot(p - Origin, ab) / lenSq, 0f, 1f) : 0f;
                var closest = Origin + (ab * t);
                var delta = p - closest;
                var dLen = delta.Length();
                if (dLen > 1e-6f)
                    AddIfRoom(dest, ref count, closest + ((delta / dLen) * (Param1 + m)));
                else
                {
                    var abLen = MathF.Sqrt(lenSq);
                    var normal = abLen > 1e-6f ? new Vector2(-ab.Y / abLen, ab.X / abLen) : new Vector2(1f, 0f);
                    AddIfRoom(dest, ref count, closest + (normal * (Param1 + m)));
                    AddIfRoom(dest, ref count, closest - (normal * (Param1 + m)));
                }
                break;
            }
            case HazardKind.Polygon:
            {
                var vc = Math.Min(VertexCount, (byte)8);
                var buf = PolygonVertices;
                Span<Vector2> verts = stackalloc Vector2[vc];
                for (var i = 0; i < vc; i++) verts[i] = buf[i];
                AddIfRoom(dest, ref count, PolygonGeometry.ProjectOutside(p, verts, m));
                break;
            }
            case HazardKind.KnockbackPreImage:
                AddIfRoom(dest, ref count, ProjectIntoKnockbackSafePreImage(p, m));
                break;
        }
        return count;
    }

    /// <summary>向候选缓冲注入解析特征点。</summary>
    public int EmitAnalyticalFeaturePoints(Vector2 referencePos, float safetyMargin, Span<Vector2> dest)
    {
        var count = 0;
        switch (Kind)
        {
            case HazardKind.Donut when Param2 > safetyMargin:
            {
                var innerSafeR = MathF.Max(0f, Param2 - safetyMargin);
                AddIfRoom(dest, ref count, Origin);
                if (innerSafeR > 0.25f)
                {
                    var delta = referencePos - Origin;
                    var len = delta.Length();
                    var toPlayer = len > 1e-5f ? delta / len : new Vector2(1f, 0f);
                    var perp = new Vector2(-toPlayer.Y, toPlayer.X);
                    var probeR = innerSafeR * 0.9f;
                    AddIfRoom(dest, ref count, Origin + (toPlayer * probeR));
                    AddIfRoom(dest, ref count, Origin - (toPlayer * probeR));
                    AddIfRoom(dest, ref count, Origin + (perp * probeR));
                    AddIfRoom(dest, ref count, Origin - (perp * probeR));
                }
                break;
            }
            case HazardKind.DonutSector when Param2 > safetyMargin:
                AddIfRoom(dest, ref count, Origin);
                AddIfRoom(dest, ref count, Origin - (DirectionFromFacing(FacingRadians) * (safetyMargin + 0.5f)));
                break;
            case HazardKind.Cross:
            {
                var c = Param2 + safetyMargin;
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, c, c));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, c, -c));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -c, c));
                AddIfRoom(dest, ref count, FromLocal(Origin, FacingRadians, -c, -c));
                break;
            }
            case HazardKind.Polygon:
            {
                var vc = Math.Min(VertexCount, (byte)8);
                var buf = PolygonVertices;
                Span<Vector2> verts = stackalloc Vector2[vc];
                for (var i = 0; i < vc; i++) verts[i] = buf[i];
                AddIfRoom(dest, ref count, PolygonGeometry.ProjectOutside(referencePos, verts, safetyMargin));
                break;
            }
            case HazardKind.KnockbackPreImage:
                AddIfRoom(dest, ref count, ProjectIntoKnockbackSafePreImage(referencePos, safetyMargin));
                break;
        }
        return count;
    }

    /// <summary>计算原语的保守轴对齐包围盒。</summary>
    public void ComputeAabb(out Vector2 min, out Vector2 max, float expandMargin = 0f)
    {
        ComputeInstantAabb(out min, out max, expandMargin);
        if (IsMovingOrRotating && EndSec > StartSec)
        {
            var startSnap = AtTime(StartSec);
            var endSnap = AtTime(EndSec);
            startSnap.ComputeInstantAabb(out var sMin, out var sMax, expandMargin);
            endSnap.ComputeInstantAabb(out var eMin, out var eMax, expandMargin);
            min = Vector2.Min(min, Vector2.Min(sMin, eMin));
            max = Vector2.Max(max, Vector2.Max(sMax, eMax));
            if (MathF.Abs(AngularVelocityRadPerSec) > 1e-4f)
            {
                var r = GetBoundingRadius() + expandMargin;
                min = Vector2.Min(min, Vector2.Min(startSnap.Origin, endSnap.Origin) - new Vector2(r, r));
                max = Vector2.Max(max, Vector2.Max(startSnap.Origin, endSnap.Origin) + new Vector2(r, r));
            }
        }
    }

    /// <summary>获取外接近似半径。</summary>
    public float GetBoundingRadius() =>
        Kind switch
        {
            HazardKind.Circle or HazardKind.Donut or HazardKind.Cone or HazardKind.DonutSector or HazardKind.Polygon => Param1,
            HazardKind.Rect => MathF.Sqrt((MathF.Max(Param1, Param3) * MathF.Max(Param1, Param3)) + (Param2 * Param2)),
            HazardKind.Cross => MathF.Sqrt((Param1 * Param1) + (Param2 * Param2)),
            HazardKind.Capsule => (Vector2.Distance(Origin, SecondaryPoint) * 0.5f) + Param1,
            HazardKind.KnockbackPreImage => Param2 + MathF.Abs(Param1),
            _ => 0f
        };

    /// <summary>获取几何中心。</summary>
    public Vector2 GetNominalCenter() =>
        Kind switch
        {
            HazardKind.Capsule => (Origin + SecondaryPoint) * 0.5f,
            HazardKind.Rect => Origin + (DirectionFromFacing(FacingRadians) * ((Param1 - Param3) * 0.5f)),
            HazardKind.KnockbackPreImage => SecondaryPoint,
            _ => Origin
        };

    /// <summary>游戏朝向弧度转二维单位前向向量。</summary>
    public static Vector2 DirectionFromFacing(float facingRadians) => MechanicsMath.DirectionFromFacing(facingRadians);

    private void ComputeInstantAabb(out Vector2 min, out Vector2 max, float expandMargin)
    {
        switch (Kind)
        {
            case HazardKind.Circle:
            case HazardKind.Donut:
            case HazardKind.Cone:
            case HazardKind.DonutSector:
            {
                var r = Param1 + expandMargin;
                min = Origin - new Vector2(r, r);
                max = Origin + new Vector2(r, r);
                break;
            }
            case HazardKind.Rect:
            {
                var c0 = FromLocal(Origin, FacingRadians, Param1, Param2);
                var c1 = FromLocal(Origin, FacingRadians, Param1, -Param2);
                var c2 = FromLocal(Origin, FacingRadians, -Param3, Param2);
                var c3 = FromLocal(Origin, FacingRadians, -Param3, -Param2);
                min = Vector2.Min(Vector2.Min(c0, c1), Vector2.Min(c2, c3)) - new Vector2(expandMargin, expandMargin);
                max = Vector2.Max(Vector2.Max(c0, c1), Vector2.Max(c2, c3)) + new Vector2(expandMargin, expandMargin);
                break;
            }
            case HazardKind.Cross:
            {
                var r = MathF.Sqrt((Param1 * Param1) + (Param2 * Param2)) + expandMargin;
                min = Origin - new Vector2(r, r);
                max = Origin + new Vector2(r, r);
                break;
            }
            case HazardKind.Capsule:
            {
                var r = Param1 + expandMargin;
                min = Vector2.Min(Origin, SecondaryPoint) - new Vector2(r, r);
                max = Vector2.Max(Origin, SecondaryPoint) + new Vector2(r, r);
                break;
            }
            case HazardKind.Polygon:
            {
                var vc = Math.Min(VertexCount, (byte)8);
                var buf = PolygonVertices;
                Span<Vector2> verts = stackalloc Vector2[vc];
                for (var i = 0; i < vc; i++) verts[i] = buf[i];
                PolygonGeometry.ComputeAabb(verts, out min, out max, expandMargin);
                break;
            }
            case HazardKind.KnockbackPreImage:
            {
                var r = MathF.Max(Param2, Param3) + MathF.Abs(Param1) + expandMargin + 2f;
                min = SecondaryPoint - new Vector2(r, r);
                max = SecondaryPoint + new Vector2(r, r);
                break;
            }
            default:
                min = Origin;
                max = Origin;
                break;
        }
    }

    private float SignedDistanceKnockbackPreImage(Vector2 p) =>
        KnockbackMode switch
        {
            KnockbackPreImageMode.DirectionalInCircle => Param2 - Vector2.Distance(p + (Origin * Param1), SecondaryPoint),
            KnockbackPreImageMode.DirectionalInRect => -new AoeRect(
                new Vector3(SecondaryPoint.X, 0f, SecondaryPoint.Y), FacingRadians, Param3, Param2, Param3)
                .Distance(new Vector3((p + (Origin * Param1)).X, 0f, (p + (Origin * Param1)).Y)),
            KnockbackPreImageMode.RadialInCircle => EvaluateRadialKnockbackPreImageSdf(
                p, Origin, Param1, ArenaBounds.CreateCircle(SecondaryPoint, Param2, playerEdgeInsetYalms: 0f)),
            KnockbackPreImageMode.RadialInRect => EvaluateRadialKnockbackPreImageSdf(
                p, Origin, Param1, ArenaBounds.CreateRect(SecondaryPoint, Param2, Param3, FacingRadians, playerEdgeInsetYalms: 0f)),
            _ => float.PositiveInfinity
        };

    private Vector2 ProjectIntoKnockbackSafePreImage(Vector2 p, float margin)
    {
        switch (KnockbackMode)
        {
            case KnockbackPreImageMode.DirectionalInCircle:
            {
                var safeCenter = SecondaryPoint - (Origin * Param1);
                var safeR = MathF.Max(0f, Param2 - margin);
                var delta = p - safeCenter;
                var len = delta.Length();
                return len <= safeR ? p : (len < 1e-6f ? safeCenter : safeCenter + (delta * (safeR / len)));
            }
            case KnockbackPreImageMode.DirectionalInRect:
            {
                var safeCenter = SecondaryPoint - (Origin * Param1);
                var arena = ArenaBounds.CreateRect(safeCenter, Param2, Param3, FacingRadians, playerEdgeInsetYalms: 0f);
                return arena.ClampInside(p, applyPlayerInset: false, extraMargin: margin);
            }
            case KnockbackPreImageMode.RadialInCircle:
            case KnockbackPreImageMode.RadialInRect:
            {
                var arena = KnockbackMode == KnockbackPreImageMode.RadialInCircle
                    ? ArenaBounds.CreateCircle(SecondaryPoint, Param2, playerEdgeInsetYalms: 0f)
                    : ArenaBounds.CreateRect(SecondaryPoint, Param2, Param3, FacingRadians, playerEdgeInsetYalms: 0f);
                var delta = p - Origin;
                var len = delta.Length();
                if (Param1 < 0f)
                {
                    var pullDist = -Param1;
                    var landing = len <= pullDist || len < 1e-5f ? Origin : p - ((delta / len) * pullDist);
                    return arena.SignedDistanceInside(landing, applyPlayerInset: false, extraMargin: margin) >= 0f
                        ? arena.ClampInside(p, applyPlayerInset: false, extraMargin: margin)
                        : arena.ClampInside(SecondaryPoint, applyPlayerInset: false, extraMargin: margin);
                }
                var dir = len > 1e-5f ? delta / len : new Vector2(0f, 1f);
                if (!arena.TryRaycastExit(Origin, dir, Param2 + Param3 + Param1 + 10f, out var exitDist, out _, applyPlayerInset: false, extraMargin: margin))
                    return Origin;
                var maxLaunchDist = MathF.Max(0f, exitDist - Param1);
                return len <= maxLaunchDist ? p : Origin + (dir * maxLaunchDist);
            }
            default:
                return p;
        }
    }

    internal static float ComputeRaycastMaxDistance(in ArenaBounds arena, Vector2 sourceOrigin, float pushDist)
    {
        var diag = 200f;
        if (arena.TryComputeAabb(out var min, out var max))
            diag = MathF.Max(diag, Vector2.Distance(min, max));
        var distToCenter = Vector2.Distance(sourceOrigin, arena.Center);
        var total = diag + (float.IsFinite(distToCenter) ? distToCenter : 0f) + MathF.Abs(float.IsFinite(pushDist) ? pushDist : 0f) + 10f;
        return float.IsFinite(total) ? total : 200f;
    }

    internal static float EvaluateRadialKnockbackPreImageSdf(Vector2 p, Vector2 sourceOrigin, float pushDist, in ArenaBounds effectiveArena)
    {
        if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(sourceOrigin.X) || !float.IsFinite(sourceOrigin.Y) || !float.IsFinite(pushDist))
            return float.NegativeInfinity;

        var delta = p - sourceOrigin;
        var distFromOrigin = delta.Length();
        if (pushDist < 0f)
        {
            var pullDist = -pushDist;
            var landing = distFromOrigin <= pullDist || distFromOrigin < 1e-5f
                ? sourceOrigin
                : p - ((delta / distFromOrigin) * pullDist);
            return effectiveArena.SignedDistanceInside(landing, applyPlayerInset: false);
        }
        var maxRayDist = ComputeRaycastMaxDistance(in effectiveArena, sourceOrigin, pushDist);
        if (distFromOrigin < 1e-5f)
        {
            var worst = float.PositiveInfinity;
            Span<Vector2> dirs = [new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0f, -1f)];
            for (var i = 0; i < dirs.Length; i++)
            {
                if (effectiveArena.TryRaycastExit(sourceOrigin, dirs[i], maxRayDist, out var exitD, out _, applyPlayerInset: false))
                    worst = MathF.Min(worst, exitD - pushDist);
            }
            return float.IsFinite(worst) ? worst : -pushDist;
        }

        var dir = delta / distFromOrigin;
        if (!effectiveArena.TryRaycastExit(sourceOrigin, dir, maxRayDist, out var exitDist, out _, applyPlayerInset: false))
            return effectiveArena.SignedDistanceInside(p + (dir * pushDist), applyPlayerInset: false);
        return (exitDist - pushDist) - distFromOrigin;
    }

    private static void ToLocal(Vector2 origin, float facing, Vector2 point, out float forward, out float side)
    {
        var dx = point.X - origin.X;
        var dz = point.Y - origin.Y;
        var (sin, cos) = MathF.SinCos(facing);
        forward = (dx * sin) + (dz * cos);
        side = (dx * cos) - (dz * sin);
    }

    private static Vector2 FromLocal(Vector2 origin, float facing, float forward, float side)
    {
        var (sin, cos) = MathF.SinCos(facing);
        return new Vector2(origin.X + (forward * sin) + (side * cos), origin.Y + (forward * cos) - (side * sin));
    }

    private static void AddIfRoom(Span<Vector2> dest, ref int count, Vector2 pt)
    {
        if (count < dest.Length && float.IsFinite(pt.X) && float.IsFinite(pt.Y))
            dest[count++] = pt;
    }
}
