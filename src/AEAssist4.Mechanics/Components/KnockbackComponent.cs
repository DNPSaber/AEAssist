using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 增强型击退/吸引（KnockbackComponent）组件（零堆分配）：
/// 支持径向击退、吸引、定向击退、左右分裂定向击退（<c>SplitLeftRight</c>）及安全墙提示。
/// </summary>
public sealed class KnockbackComponent : EncounterComponent
{
    private readonly Knockback _inner;
    private readonly bool _hasSafeWall;
    private readonly float _safeWallDirectionRad;

    /// <summary>构造增强型击退组件。</summary>
    public KnockbackComponent(
        EncounterModule module,
        uint actionId,
        float distanceYalms,
        bool isRadial = true,
        bool ignoreImmunity = false,
        bool isDrawIn = false,
        float? fixedDirectionRad = null,
        bool isSplitLeftRight = false,
        bool hasSafeWall = false,
        float safeWallDirectionRad = 0f,
        Vector2? fixedOriginXZ = null)
        : base(module)
    {
        _inner = new Knockback(module, actionId, distanceYalms, isRadial, ignoreImmunity, isDrawIn, fixedDirectionRad, isSplitLeftRight, fixedOriginXZ);
        _hasSafeWall = hasSafeWall;
        _safeWallDirectionRad = safeWallDirectionRad;
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId => _inner.ActionId;
    /// <summary>是否为左右分裂定向击退。</summary>
    public bool IsSplitLeftRight => _inner.IsSplitLeftRight;
    /// <summary>是否声明了安全墙方向。</summary>
    public bool HasSafeWall => _hasSafeWall;
    /// <summary>安全墙参考朝向弧度。</summary>
    public float SafeWallDirectionRad => _safeWallDirectionRad;

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
