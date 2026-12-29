using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>深层迷宫（DD）陷阱类别。</summary>
public enum DeepDungeonTrapKind : byte
{
    /// <summary>未知或通用陷阱。</summary>
    Unknown = 0,
    /// <summary>地雷（爆炸伤害）。</summary>
    Landmine = 1,
    /// <summary>诱饵（召唤怪物）。</summary>
    Luring = 2,
    /// <summary>青蛙/变身。</summary>
    Enfeebling = 3,
    /// <summary>阻碍（沉默/止步）。</summary>
    Impeding = 4,
    /// <summary>爆炸陷阱。</summary>
    Explosion = 5,
}

/// <summary>深层迷宫非首领层单条小怪危险动作规则。</summary>
public readonly record struct DeepDungeonMobRule(
    uint ActionId,
    bool IsGaze = false,
    bool RequiresInterrupt = false,
    bool RequiresStun = false,
    bool IsDonut = false,
    float InnerRadiusYalms = 0f,
    float OuterRadiusYalms = 0f,
    bool RequiresLineOfSight = false,
    bool IsKnockback = false,
    float KnockbackDistanceYalms = 0f);

/// <summary>已揭露陷阱或 PalacePal 预测陷阱位置条目。</summary>
public readonly record struct DeepDungeonTrapEntry(
    uint Id,
    Vector2 PositionXZ,
    float RadiusYalms,
    DeepDungeonTrapKind Kind,
    bool IsPalacePalPrediction = false);

/// <summary>
/// 深层迷宫（死宫/天宫/正统/朝圣等）非首领楼层轻量机制提供器（零 Dalamud 依赖、零堆分配）：
/// 统一处理凝视、需打断/眩晕读条、月环、需视线遮挡（LoS）、击退、已显露陷阱与 PalacePal 陷阱危险区。
/// Wave 4 可直接从 <c>data/packs/_official/global/deepdungeon/</c> JSON 装载规则表。
/// </summary>
public sealed class DeepDungeonFloorMechanicProvider
{
    private const float DefaultTrapRadiusYalms = 2.0f;
    private const float DefaultPredictedTrapRadiusYalms = 1.75f;
    private const float GazeHalfAngleRad = MathF.PI * 0.25f;
    private const byte DespawnedTrapEventState = 7;

    private readonly List<DeepDungeonMobRule> _mobRules = [];
    private readonly List<DeepDungeonTrapEntry> _traps = [];
    private readonly List<uint> _revealedTrapOids = [];

    /// <summary>当前已加载的小怪危险动作规则数量。</summary>
    public int MobRuleCount => _mobRules.Count;

    /// <summary>当前已登记的陷阱（含已显露与 PalacePal 预测）数量。</summary>
    public int TrapCount => _traps.Count;

    /// <summary>当前已加载的已显露陷阱 EventObj DataId 数量。</summary>
    public int RevealedTrapOidCount => _revealedTrapOids.Count;

    /// <summary>是否存在任意可发射的深层迷宫小怪或陷阱规则。</summary>
    public bool HasAnyRules => _mobRules.Count > 0 || _traps.Count > 0 || _revealedTrapOids.Count > 0;

    /// <summary>清空全部规则与陷阱状态（切层/离本时调用）。</summary>
    public void Reset()
    {
        _mobRules.Clear();
        _traps.Clear();
        _revealedTrapOids.Clear();
    }

    /// <summary>清空并批量替换楼层小怪规则表。</summary>
    public void LoadMobRules(ReadOnlySpan<DeepDungeonMobRule> rules)
    {
        _mobRules.Clear();
        for (var i = 0; i < rules.Length; i++)
            _mobRules.Add(rules[i]);
    }

    /// <summary>清空并批量替换深层迷宫已显露陷阱 EventObj DataId 白名单。</summary>
    public void LoadRevealedTrapOids(ReadOnlySpan<uint> trapOids)
    {
        _revealedTrapOids.Clear();
        for (var i = 0; i < trapOids.Length; i++)
        {
            var oid = trapOids[i];
            if (oid != 0u && !ContainsRevealedTrapOid(oid))
                _revealedTrapOids.Add(oid);
        }
    }

    /// <summary>登记或更新一条已显露或 PalacePal 预测陷阱。</summary>
    public void UpsertTrap(in DeepDungeonTrapEntry trap)
    {
        for (var i = 0; i < _traps.Count; i++)
        {
            if (_traps[i].Id == trap.Id)
            {
                _traps[i] = trap;
                return;
            }
        }
        _traps.Add(trap);
    }

    /// <summary>清空陷阱列表（换层时调用）。</summary>
    public void ClearTraps() => _traps.Clear();

    /// <summary>将本层已知小怪读条规则与陷阱危险区发射至 <paramref name="sink"/>。</summary>
    public int Emit(in CombatFrame frame, float nowSec, IMechanicSink sink)
    {
        var emitted = 0;
        var playerXZ = frame.Player.PositionYalms is { } pp ? new Vector2(pp.X, pp.Z) : Vector2.Zero;

        // 1. 陷阱危险区（已显露陷阱 + PalacePal 预测点位）。
        for (var i = 0; i < _traps.Count; i++)
        {
            var trap = _traps[i];
            var radius = trap.RadiusYalms > 0.25f
                ? trap.RadiusYalms
                : (trap.IsPalacePalPrediction ? DefaultPredictedTrapRadiusYalms : DefaultTrapRadiusYalms);
            var weight = trap.IsPalacePalPrediction ? 0.6f : 1.0f;
            sink.SubmitHazard(HazardSpec.Circle(
                trap.PositionXZ,
                radius,
                nowSec,
                nowSec + 1.0f,
                certainty: HazardCertainty.DeterministicStatic,
                id: unchecked(0xDD70_0000u ^ trap.Id),
                dangerWeight: weight));
            emitted++;
        }

        // 2. 实时已显露陷阱 EventObj 与小怪读条机制（凝视/打断/眩晕/月环/LoS/击退）。
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (_revealedTrapOids.Count > 0
                && e.ObjectKind == EntityObjectKind.EventObj
                && e.DataId != 0u
                && e.EventState != DespawnedTrapEventState
                && e.PositionYalms is { } trapPos
                && float.IsFinite(trapPos.X)
                && float.IsFinite(trapPos.Z)
                && ContainsRevealedTrapOid(e.DataId))
            {
                var trapId = unchecked(0xDD71_0000u ^ (uint)(e.ObjectId ^ (e.ObjectId >> 32)) ^ (e.DataId * 16777619u));
                sink.SubmitHazard(HazardSpec.Circle(
                    new Vector2(trapPos.X, trapPos.Z),
                    DefaultTrapRadiusYalms,
                    nowSec,
                    nowSec + 1.0f,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: trapId,
                    dangerWeight: 1.0f));
                emitted++;
                continue;
            }

            if (e.IsHostile != true || e.IsDead == true || e.IsCasting != true || e.CastActionId is not { } actionId || actionId == 0u)
                continue;

            if (!TryGetMobRule(actionId, out var rule))
                continue;

            var remSec = e.CastRemainingMs is { } remMs && remMs > 0 ? remMs / 1000f : 1.5f;
            var endSec = nowSec + remSec;
            var startSec = nowSec + MathF.Max(0f, remSec - 0.35f);
            var originXZ = e.PositionYalms is { } ep ? new Vector2(ep.X, ep.Z) : Vector2.Zero;

            if (rule.RequiresInterrupt)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Interrupt,
                    ActionOrStatusId = actionId,
                    TargetEntityId = e.ObjectId,
                    TriggerAtSec = endSec
                });
                emitted++;
            }

            if (rule.IsGaze && e.PositionYalms is not null)
            {
                var toCaster = originXZ - playerXZ;
                var angle = toCaster.LengthSquared() > 1e-6f ? MathF.Atan2(toCaster.X, toCaster.Y) : (e.CastRotation ?? e.FacingRadians ?? 0f);
                sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
                {
                    CenterAngleRad = MechanicsMath.WrapAngleRad(angle),
                    HalfAngleRad = GazeHalfAngleRad,
                    ActivateAtSec = startSec,
                    ExpireAtSec = endSec + 0.25f,
                    IsReturnStun = false
                });
                emitted++;
            }

            if (rule.IsDonut && e.PositionYalms is not null && rule.OuterRadiusYalms > rule.InnerRadiusYalms)
            {
                sink.RegisterOwnedActionId(actionId);
                sink.SubmitHazard(HazardSpec.Donut(
                    originXZ,
                    MathF.Max(0f, rule.InnerRadiusYalms),
                    rule.OuterRadiusYalms,
                    startSec,
                    endSec,
                    ownerEntityId: e.ObjectId,
                    id: actionId,
                    actionId: actionId));
                emitted++;
            }

            if (rule.IsKnockback && rule.KnockbackDistanceYalms > 0f && e.PositionYalms is not null)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    ActionId = actionId,
                    SourceEntityId = e.ObjectId,
                    OriginXZ = originXZ,
                    DistanceYalms = rule.KnockbackDistanceYalms,
                    StartSec = startSec,
                    EndSec = endSec,
                    IsRadial = true,
                    ImmuneCanNegate = true
                });
                emitted++;
            }

            if ((rule.RequiresLineOfSight || rule.RequiresStun) && e.PositionYalms is not null && !rule.IsDonut && !rule.IsGaze)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = actionId,
                    PosXZ = originXZ,
                    RadiusYalms = 2.0f,
                    ExpiresAtSec = endSec
                });
                emitted++;
            }
        }

        return emitted;
    }

    private bool TryGetMobRule(uint actionId, out DeepDungeonMobRule rule)
    {
        for (var i = 0; i < _mobRules.Count; i++)
        {
            if (_mobRules[i].ActionId == actionId)
            {
                rule = _mobRules[i];
                return true;
            }
        }
        rule = default;
        return false;
    }

    private bool ContainsRevealedTrapOid(uint dataId)
    {
        for (var i = 0; i < _revealedTrapOids.Count; i++)
        {
            if (_revealedTrapOids[i] == dataId)
                return true;
        }
        return false;
    }
}
