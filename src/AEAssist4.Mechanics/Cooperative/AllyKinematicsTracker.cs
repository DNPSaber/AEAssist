using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>队友异常状态标记。</summary>
[Flags]
public enum AllyStatusFlags : byte
{
    /// <summary>正常可行动。</summary>
    None = 0,
    /// <summary>阵亡。</summary>
    Dead = 1 << 0,
    /// <summary>眩晕。</summary>
    Stunned = 1 << 1,
    /// <summary>冰冻/无法行动。</summary>
    Frozen = 1 << 2,
    /// <summary>倒地/击倒。</summary>
    Downed = 1 << 3,
    /// <summary>任意失能状态。</summary>
    Incapacitated = Dead | Stunned | Frozen | Downed
}

/// <summary>单帧输入的队友快照。</summary>
public readonly struct AllySnapshot
{
    /// <summary>实体唯一标识。</summary>
    public ulong EntityId { get; init; }
    /// <summary>当前世界坐标（X, Z）。</summary>
    public Vector2 Position { get; init; }
    /// <summary>朝向弧度。</summary>
    public float FacingRadians { get; init; }
    /// <summary>职能类别。</summary>
    public JobRole Role { get; init; }
    /// <summary>是否为亲信/辅助 NPC。</summary>
    public bool IsNpcBuddy { get; init; }
    /// <summary>是否正在读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>异常状态标记。</summary>
    public AllyStatusFlags StatusFlags { get; init; }
}

/// <summary>队友滑动窗口运动学观测结果。</summary>
public readonly struct AllyKinematics
{
    /// <summary>实体唯一标识。</summary>
    public ulong EntityId { get; init; }
    /// <summary>最新观测位置。</summary>
    public Vector2 Position { get; init; }
    /// <summary>平滑速度向量（yalms/s）。</summary>
    public Vector2 Velocity { get; init; }
    /// <summary>标量移动速率。</summary>
    public float Speed { get; init; }
    /// <summary>相对 Boss 的绕行角速度（rad/s）。</summary>
    public float AngularVelocityAroundBoss { get; init; }
    /// <summary>异常状态标记。</summary>
    public AllyStatusFlags StatusFlags { get; init; }
    /// <summary>职能类别。</summary>
    public JobRole Role { get; init; }
    /// <summary>是否正在读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>是否已失能。</summary>
    public bool IsIncapacitated => (StatusFlags & AllyStatusFlags.Incapacitated) != 0;
    /// <summary>是否拥有足够窗口采样。</summary>
    public bool HasValidVelocity { get; init; }
}

/// <summary>零分配 8 人队友运动学滑动窗口追踪器（0.3s ~ 0.5s 窗口）。</summary>
public sealed class AllyKinematicsTracker
{
    /// <summary>最大追踪队友槽位数。</summary>
    public const int MaxTrackedAllies = 8;
    /// <summary>每槽位环缓冲容量。</summary>
    public const int SamplesPerAlly = 16;

    private readonly TrackedAllySlot[] _slots = new TrackedAllySlot[MaxTrackedAllies];
    private readonly SamplePoint[] _samples = new SamplePoint[MaxTrackedAllies * SamplesPerAlly];
    private readonly float _windowSec;

    /// <summary>初始化追踪器。</summary>
    public AllyKinematicsTracker(float windowSec = 0.4f) =>
        _windowSec = float.IsFinite(windowSec) ? Math.Clamp(windowSec, 0.3f, 0.5f) : 0.4f;

    /// <summary>滑动窗口时长（秒）。</summary>
    public float WindowSec => _windowSec;

    /// <summary>当前处于活跃追踪态的队友数量。</summary>
    public int TrackedCount
    {
        get
        {
            var count = 0;
            for (var s = 0; s < MaxTrackedAllies; s++)
            {
                if (_slots[s].Active)
                    count++;
            }
            return count;
        }
    }

    /// <summary>清空全部采样。</summary>
    public void Reset() { Array.Clear(_slots); Array.Clear(_samples); }

    /// <summary>使用当前帧小队快照更新运动学。</summary>
    public void Update(ReadOnlySpan<AllySnapshot> allies, Vector2 bossOrigin, float nowSec)
    {
        for (var s = 0; s < MaxTrackedAllies; s++)
            if (_slots[s].Active && (nowSec - _slots[s].LastUpdateSec) > 2.0f) _slots[s].Active = false;

        for (var i = 0; i < allies.Length; i++)
        {
            ref readonly var ally = ref allies[i];
            if (ally.EntityId == 0) continue;
            var slotIdx = FindOrAllocateSlot(ally.EntityId, nowSec);
            if (slotIdx < 0) continue;

            ref var slot = ref _slots[slotIdx];
            var baseOffset = slotIdx * SamplesPerAlly;
            if (slot.SampleCount > 0 && nowSec < slot.LastUpdateSec - 1e-4f) { slot.SampleCount = 0; slot.Head = 0; }

            if (slot.SampleCount > 0 && MathF.Abs(nowSec - slot.LastUpdateSec) < 1e-5f)
            {
                var prevIdx = (slot.Head - 1 + SamplesPerAlly) % SamplesPerAlly;
                _samples[baseOffset + prevIdx] = new SamplePoint(nowSec, ally.Position);
            }
            else
            {
                _samples[baseOffset + slot.Head] = new SamplePoint(nowSec, ally.Position);
                slot.Head = (slot.Head + 1) % SamplesPerAlly;
                if (slot.SampleCount < SamplesPerAlly) slot.SampleCount++;
            }

            slot.LastUpdateSec = nowSec;
            slot.LatestSnapshot = ally;
            RecomputeKinematics(ref slot, baseOffset, bossOrigin, nowSec);
        }
    }

    /// <summary>查询队友实时运动学状态。</summary>
    public bool TryGetKinematics(ulong entityId, out AllyKinematics kinematics)
    {
        for (var s = 0; s < MaxTrackedAllies; s++)
        {
            if (_slots[s].Active && _slots[s].EntityId == entityId)
            {
                kinematics = _slots[s].Kinematics;
                return true;
            }
        }
        kinematics = default;
        return false;
    }

    /// <summary>将当前活跃追踪的队友运动学快照拷贝至调用方栈缓冲区（零堆分配），返回写入数量。</summary>
    public int CopyActiveKinematics(Span<AllyKinematics> destination)
    {
        var count = 0;
        for (var s = 0; s < MaxTrackedAllies && count < destination.Length; s++)
        {
            if (_slots[s].Active)
                destination[count++] = _slots[s].Kinematics;
        }
        return count;
    }

    /// <summary>按平滑速度外推队友位置。</summary>
    public bool TryPredictPosition(ulong entityId, float dtSec, out Vector2 predictedPos)
    {
        if (!TryGetKinematics(entityId, out var kin)) { predictedPos = Vector2.Zero; return false; }
        predictedPos = kin.IsIncapacitated ? kin.Position : kin.Position + (kin.Velocity * MathF.Max(0f, dtSec));
        return true;
    }

    /// <summary>外推动态原语在 <paramref name="dtSec"/> 秒后的几何快照。</summary>
    public HazardPrimitive PredictHazard(in HazardPrimitive hazard, in AllyKinematics owner, float dtSec)
    {
        if (owner.IsIncapacitated || !owner.HasValidVelocity || dtSec <= 1e-5f) return hazard;
        var futureOwnerPos = owner.Position + (owner.Velocity * dtSec);
        if (hazard.Kind is HazardKind.Cone or HazardKind.DonutSector or HazardKind.Rect &&
            Vector2.DistanceSquared(hazard.Origin, owner.Position) > 0.25f)
        {
            var toFuture = futureOwnerPos - hazard.Origin;
            return toFuture.LengthSquared() > 1e-5f
                ? hazard with { FacingRadians = MathF.Atan2(toFuture.X, toFuture.Y) }
                : hazard with { FacingRadians = hazard.FacingRadians + (owner.AngularVelocityAroundBoss * dtSec) };
        }
        var delta = futureOwnerPos - owner.Position;
        if (hazard.Kind == HazardKind.Capsule)
        {
            // 若起点更靠近队友（或两侧距老板更远），仅平移归属队友的端点，保持固定端不动（MECH-044）。
            var dStart = Vector2.DistanceSquared(hazard.Origin, owner.Position);
            var dEnd = Vector2.DistanceSquared(hazard.SecondaryPoint, owner.Position);
            return dStart <= dEnd
                ? hazard with { Origin = hazard.Origin + delta }
                : hazard with { SecondaryPoint = hazard.SecondaryPoint + delta };
        }
        if (hazard.Kind == HazardKind.Polygon && hazard.VertexCount > 0)
        {
            var poly = hazard.PolygonVertices;
            var vc = Math.Min((int)hazard.VertexCount, 8);
            for (var i = 0; i < vc; i++)
                poly[i] += delta;
            return hazard with { Origin = hazard.Origin + delta, PolygonVertices = poly };
        }
        return hazard with { Origin = hazard.Origin + delta };
    }

    /// <summary>计算队友运动对玩家处 SDF 的清理速率。</summary>
    public float ComputeClearingRate(in HazardPrimitive hazard, ulong ownerEntityId, Vector2 selfPos)
    {
        if (!TryGetKinematics(ownerEntityId, out var owner) || owner.IsIncapacitated || !owner.HasValidVelocity) return 0f;
        const float dt = 0.05f;
        var sdfNow = hazard.SignedDistance(selfPos);
        var sdfFuture = PredictHazard(in hazard, in owner, dt).SignedDistance(selfPos);
        return float.IsFinite(sdfNow) && float.IsFinite(sdfFuture) ? (sdfFuture - sdfNow) / dt : 0f;
    }

    /// <summary>判断到结算时刻玩家是否将被队友自然清空。</summary>
    public bool PredictWillClear(in HazardPrimitive hazard, ulong ownerEntityId, Vector2 selfPos, float remainingSec, float safetyMargin)
    {
        if (!TryGetKinematics(ownerEntityId, out var owner) || owner.IsIncapacitated || !owner.HasValidVelocity) return false;
        if (remainingSec <= 0f) return hazard.SignedDistance(selfPos) >= safetyMargin;
        return PredictHazard(in hazard, in owner, remainingSec).SignedDistance(selfPos) >= safetyMargin;
    }

    private int FindOrAllocateSlot(ulong entityId, float nowSec)
    {
        var freeIdx = -1; var oldestIdx = 0; var oldestTime = float.PositiveInfinity;
        for (var s = 0; s < MaxTrackedAllies; s++)
        {
            if (_slots[s].Active)
            {
                if (_slots[s].EntityId == entityId) return s;
                if (_slots[s].LastUpdateSec < oldestTime) { oldestTime = _slots[s].LastUpdateSec; oldestIdx = s; }
            }
            else if (freeIdx < 0) freeIdx = s;
        }
        var chosen = freeIdx >= 0 ? freeIdx : oldestIdx;
        _slots[chosen] = new TrackedAllySlot { Active = true, EntityId = entityId, LastUpdateSec = nowSec };
        return chosen;
    }

    private void RecomputeKinematics(ref TrackedAllySlot slot, int baseOffset, Vector2 bossOrigin, float nowSec)
    {
        var latestIdx = (slot.Head - 1 + SamplesPerAlly) % SamplesPerAlly;
        var latest = _samples[baseOffset + latestIdx];
        var oldest = latest;
        var foundEarlier = false;
        var minTime = nowSec - _windowSec;

        for (var i = 1; i < slot.SampleCount; i++)
        {
            var pt = _samples[baseOffset + ((latestIdx - i + SamplesPerAlly) % SamplesPerAlly)];
            if (pt.TimeSec < minTime)
            {
                if (!foundEarlier && (nowSec - pt.TimeSec) <= _windowSec * 2f) { oldest = pt; foundEarlier = true; }
                break;
            }
            oldest = pt;
            foundEarlier = true;
        }

        var dt = latest.TimeSec - oldest.TimeSec;
        var velocity = Vector2.Zero; var speed = 0f; var omega = 0f;
        var hasValid = foundEarlier && dt >= 0.02f;
        if (hasValid)
        {
            velocity = (latest.Position - oldest.Position) / dt;
            speed = velocity.Length();
            var prevRel = oldest.Position - bossOrigin;
            var curRel = latest.Position - bossOrigin;
            if (prevRel.LengthSquared() > 0.04f && curRel.LengthSquared() > 0.04f &&
                Geometry.TryShortestTurn(MathF.Atan2(prevRel.X, prevRel.Y), MathF.Atan2(curRel.X, curRel.Y), out var dAngle))
                omega = dAngle / dt;
        }

        slot.Kinematics = new AllyKinematics
        {
            EntityId = slot.EntityId, Position = latest.Position, Velocity = velocity, Speed = speed,
            AngularVelocityAroundBoss = omega, StatusFlags = slot.LatestSnapshot.StatusFlags,
            Role = slot.LatestSnapshot.Role, IsCasting = slot.LatestSnapshot.IsCasting, HasValidVelocity = hasValid
        };
    }

    private struct TrackedAllySlot
    {
        public bool Active;
        public ulong EntityId;
        public float LastUpdateSec;
        public int SampleCount;
        public int Head;
        public AllySnapshot LatestSnapshot;
        public AllyKinematics Kinematics;
    }

    private readonly record struct SamplePoint(float TimeSec, Vector2 Position);
}
