using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatRoutine;

/// <summary>位移技能在 BossModReborn 安全检查中的分类。</summary>
internal enum MovementActionKind : byte
{
    TargetDash = 0,
    BackdashFromTarget = 1,
    FixedDash = 2,
    ObjectTeleport = 3,
    GroundTeleport = 4,
}

/// <summary>单个 PvE 位移技能的静态安全判定元数据；AllowManualClipGcd 标记手动按下时允许卡 GCD 立即释放的面向位移技能。</summary>
internal readonly record struct MovementActionSpec(
    uint ActionId,
    JobId Job,
    MovementActionKind Kind,
    float RangeYalms = 0f,
    bool Backwards = false,
    uint OwnedObjectDataId = 0,
    bool DealsDamage = false,
    bool AllowManualClipGcd = false);

/// <summary>全职业 PvE 位移技能目录与落点计算辅助（零堆分配）。</summary>
internal static class MovementActionCatalog
{
    private const uint LeyLinesDataId = JobStationCatalog.LeyLinesAnchorDataId;
    private const uint HellsGateDataId = 0x4C3;

    private static readonly MovementActionSpec[] PaladinSpecs =
    [
        new(16461, JobId.Paladin, MovementActionKind.TargetDash, DealsDamage: true),
    ];

    private static readonly MovementActionSpec[] WarriorSpecs =
    [
        new(7386, JobId.Warrior, MovementActionKind.TargetDash, DealsDamage: true),
        new(25753, JobId.Warrior, MovementActionKind.TargetDash, RangeYalms: 20f, DealsDamage: true),
    ];

    private static readonly MovementActionSpec[] DarkKnightSpecs =
    [
        new(36926, JobId.DarkKnight, MovementActionKind.TargetDash),
    ];

    private static readonly MovementActionSpec[] GunbreakerSpecs =
    [
        new(36934, JobId.Gunbreaker, MovementActionKind.TargetDash),
    ];

    private static readonly MovementActionSpec[] MonkSpecs =
    [
        new(25762, JobId.Monk, MovementActionKind.TargetDash),
    ];

    private static readonly MovementActionSpec[] DragoonSpecs =
    [
        new(96, JobId.Dragoon, MovementActionKind.TargetDash, DealsDamage: true),
        new(16480, JobId.Dragoon, MovementActionKind.TargetDash, DealsDamage: true),
        new(36951, JobId.Dragoon, MovementActionKind.TargetDash),
        new(94, JobId.Dragoon, MovementActionKind.FixedDash, RangeYalms: 15f, Backwards: true, AllowManualClipGcd: true),
    ];

    private static readonly MovementActionSpec[] NinjaSpecs =
    [
        new(25777, JobId.Ninja, MovementActionKind.TargetDash, DealsDamage: true),
        new(2262, JobId.Ninja, MovementActionKind.GroundTeleport),
    ];

    private static readonly MovementActionSpec[] SamuraiSpecs =
    [
        new(7492, JobId.Samurai, MovementActionKind.TargetDash, DealsDamage: true),
        new(7493, JobId.Samurai, MovementActionKind.BackdashFromTarget, RangeYalms: 10f, DealsDamage: true),
    ];

    private static readonly MovementActionSpec[] ReaperSpecs =
    [
        new(24401, JobId.Reaper, MovementActionKind.FixedDash, RangeYalms: 15f, Backwards: false, AllowManualClipGcd: true),
        new(24402, JobId.Reaper, MovementActionKind.FixedDash, RangeYalms: 15f, Backwards: true, AllowManualClipGcd: true),
        new(24403, JobId.Reaper, MovementActionKind.ObjectTeleport, OwnedObjectDataId: HellsGateDataId),
    ];

    private static readonly MovementActionSpec[] ViperSpecs =
    [
        new(34646, JobId.Viper, MovementActionKind.TargetDash),
    ];

    private static readonly MovementActionSpec[] BardSpecs =
    [
        new(112, JobId.Bard, MovementActionKind.BackdashFromTarget, RangeYalms: 10f),
    ];

    private static readonly MovementActionSpec[] DancerSpecs =
    [
        new(16010, JobId.Dancer, MovementActionKind.FixedDash, RangeYalms: 10f, Backwards: false, AllowManualClipGcd: true),
    ];

    private static readonly MovementActionSpec[] WhiteMageSpecs =
    [
        new(37008, JobId.WhiteMage, MovementActionKind.FixedDash, RangeYalms: 15f, AllowManualClipGcd: true),
    ];

    private static readonly MovementActionSpec[] BlackMageSpecs =
    [
        new(155, JobId.BlackMage, MovementActionKind.TargetDash),
        new(7419, JobId.BlackMage, MovementActionKind.ObjectTeleport, OwnedObjectDataId: LeyLinesDataId),
    ];

    private static readonly MovementActionSpec[] SummonerSpecs =
    [
        new(25835, JobId.Summoner, MovementActionKind.TargetDash, DealsDamage: true),
    ];

    private static readonly MovementActionSpec[] RedMageSpecs =
    [
        new(7506, JobId.RedMage, MovementActionKind.TargetDash, DealsDamage: true),
        new(7515, JobId.RedMage, MovementActionKind.BackdashFromTarget, RangeYalms: 15f, DealsDamage: true),
    ];

    private static readonly MovementActionSpec[] PictomancerSpecs =
    [
        new(34684, JobId.Pictomancer, MovementActionKind.FixedDash, RangeYalms: 15f, Backwards: false, AllowManualClipGcd: true),
    ];

    private static readonly MovementActionSpec[] SageSpecs =
    [
        new(24295, JobId.Sage, MovementActionKind.TargetDash),
    ];

    private static readonly MovementActionSpec[] BlueMageSpecs =
    [
        new(18325, JobId.BlueMage, MovementActionKind.TargetDash, DealsDamage: true),
        new(11401, JobId.BlueMage, MovementActionKind.GroundTeleport),
        new(11389, JobId.BlueMage, MovementActionKind.TargetDash, RangeYalms: 20f, DealsDamage: true),
    ];

    private static readonly MovementActionSpec[] BeastmasterSpecs =
    [
        new(44893, JobId.Beastmaster, MovementActionKind.TargetDash, RangeYalms: 20f, DealsDamage: true),
        new(44930, JobId.Beastmaster, MovementActionKind.TargetDash, RangeYalms: 25f, DealsDamage: true),
        new(44931, JobId.Beastmaster, MovementActionKind.TargetDash, RangeYalms: 25f, DealsDamage: true),
        new(44932, JobId.Beastmaster, MovementActionKind.TargetDash, RangeYalms: 25f, DealsDamage: true),
    ];

    // 新月岛幻影职业与博兹雅特殊技能位移元数据（ActionId 已核对自 BMR PhantomID.cs / FFXIV 数据）。
    private static readonly MovementActionSpec[] SpecialContentSpecs =
    [
        new(41595, default, MovementActionKind.FixedDash, RangeYalms: 15f, Backwards: false, DealsDamage: true),
        new(41600, default, MovementActionKind.FixedDash, RangeYalms: 15f, Backwards: false, AllowManualClipGcd: true),
        new(49078, default, MovementActionKind.GroundTeleport),
        new(49077, default, MovementActionKind.TargetDash, DealsDamage: true),
        new(22354, default, MovementActionKind.TargetDash, RangeYalms: 20f, DealsDamage: true),
    ];

    public static bool TryGet(uint actionId, out MovementActionSpec spec)
    {
        switch (actionId)
        {
            case 16461:
                spec = PaladinSpecs[0];
                return true;
            case 7386:
                spec = WarriorSpecs[0];
                return true;
            case 25753:
                spec = WarriorSpecs[1];
                return true;
            case 36926:
                spec = DarkKnightSpecs[0];
                return true;
            case 36934:
                spec = GunbreakerSpecs[0];
                return true;
            case 25762:
                spec = MonkSpecs[0];
                return true;
            case 96:
                spec = DragoonSpecs[0];
                return true;
            case 16480:
                spec = DragoonSpecs[1];
                return true;
            case 36951:
                spec = DragoonSpecs[2];
                return true;
            case 94:
                spec = DragoonSpecs[3];
                return true;
            case 25777:
                spec = NinjaSpecs[0];
                return true;
            case 2262:
                spec = NinjaSpecs[1];
                return true;
            case 7492:
                spec = SamuraiSpecs[0];
                return true;
            case 7493:
                spec = SamuraiSpecs[1];
                return true;
            case 24401:
                spec = ReaperSpecs[0];
                return true;
            case 24402:
                spec = ReaperSpecs[1];
                return true;
            case 24403:
                spec = ReaperSpecs[2];
                return true;
            case 34646:
                spec = ViperSpecs[0];
                return true;
            case 112:
                spec = BardSpecs[0];
                return true;
            case 16010:
                spec = DancerSpecs[0];
                return true;
            case 155:
                spec = BlackMageSpecs[0];
                return true;
            case 7419:
                spec = BlackMageSpecs[1];
                return true;
            case 25835:
                spec = SummonerSpecs[0];
                return true;
            case 7506:
                spec = RedMageSpecs[0];
                return true;
            case 7515:
                spec = RedMageSpecs[1];
                return true;
            case 34684:
                spec = PictomancerSpecs[0];
                return true;
            case 37008:
                spec = WhiteMageSpecs[0];
                return true;
            case 24295:
                spec = SageSpecs[0];
                return true;
            case 18325:
                spec = BlueMageSpecs[0];
                return true;
            case 11401:
                spec = BlueMageSpecs[1];
                return true;
            case 11389:
                spec = BlueMageSpecs[2];
                return true;
            case 44893:
                spec = BeastmasterSpecs[0];
                return true;
            case 44930:
                spec = BeastmasterSpecs[1];
                return true;
            case 44931:
                spec = BeastmasterSpecs[2];
                return true;
            case 44932:
                spec = BeastmasterSpecs[3];
                return true;
            case 41595:
                spec = SpecialContentSpecs[0];
                return true;
            case 41600:
                spec = SpecialContentSpecs[1];
                return true;
            case 49078:
                spec = SpecialContentSpecs[2];
                return true;
            case 49077:
                spec = SpecialContentSpecs[3];
                return true;
            case 22354:
                spec = SpecialContentSpecs[4];
                return true;
            default:
                spec = default;
                return false;
        }
    }

    public static ReadOnlySpan<MovementActionSpec> ForJob(JobId job) => job switch
    {
        JobId.Paladin => PaladinSpecs,
        JobId.Warrior => WarriorSpecs,
        JobId.DarkKnight => DarkKnightSpecs,
        JobId.Gunbreaker => GunbreakerSpecs,
        JobId.Monk => MonkSpecs,
        JobId.Dragoon => DragoonSpecs,
        JobId.Ninja => NinjaSpecs,
        JobId.Samurai => SamuraiSpecs,
        JobId.Reaper => ReaperSpecs,
        JobId.Viper => ViperSpecs,
        JobId.Bard => BardSpecs,
        JobId.Dancer => DancerSpecs,
        JobId.BlackMage => BlackMageSpecs,
        JobId.Summoner => SummonerSpecs,
        JobId.RedMage => RedMageSpecs,
        JobId.Pictomancer => PictomancerSpecs,
        JobId.WhiteMage => WhiteMageSpecs,
        JobId.Sage => SageSpecs,
        JobId.BlueMage => BlueMageSpecs,
        JobId.Beastmaster => BeastmasterSpecs,
        _ => ReadOnlySpan<MovementActionSpec>.Empty
    };

    public static float DefaultBackdashRange(JobId? job) => job switch
    {
        JobId.Samurai or JobId.Bard => 10f,
        _ => 15f
    };

    public static bool TryGetDefaultFixedDash(JobId? job, out float range, out bool backwards)
    {
        switch (job)
        {
            case JobId.Dragoon:
                range = 15f;
                backwards = true;
                return true;
            case JobId.Dancer:
                range = 10f;
                backwards = false;
                return true;
            case JobId.Reaper:
            case JobId.Pictomancer:
            case JobId.WhiteMage:
            case null:
                range = 15f;
                backwards = false;
                return true;
            default:
                range = 0f;
                backwards = false;
                return false;
        }
    }

    public static bool AreAllJobActionsSkipped(JobId? job, MovementActionKind kind, IReadOnlySet<uint>? skipped)
    {
        if (skipped is null || skipped.Count == 0 || job is not { } jobId)
            return false;

        var specs = ForJob(jobId);
        var matched = false;
        for (var i = 0; i < specs.Length; i++)
        {
            ref readonly var spec = ref specs[i];
            if (spec.Kind != kind)
                continue;
            matched = true;
            if (!skipped.Contains(spec.ActionId))
                return false;
        }
        return matched;
    }

    public static Vector3 ComputeTargetDashDestination(Vector3 playerPos, Vector3 targetPos, float targetHitboxRadius)
    {
        if (targetHitboxRadius <= 0f)
            return targetPos;

        var delta = targetPos - playerPos;
        var distance = delta.Length();
        if (distance > targetHitboxRadius && distance > 0.001f)
            return targetPos - (delta / distance) * targetHitboxRadius;

        return targetPos;
    }

    /// <summary>
    /// 计算目标突进的实际安全落点：对中心位于外场地边界之外的挂墙 Boss（且玩家立于可行走场地内），
    /// 沿玩家到原始落点的线段二分钳制至场地边界内，避免因目标圆心落于场外导致突进被误判不安全；
    /// 场内常规 Boss 与内洞深渊仍保持原始落点判定，不放过场内点名/圆心 AoE 或穿洞跌落。
    /// </summary>
    public static Vector3 ComputeWallSafeTargetDashDestination(
        Vector3 playerPos,
        Vector3 targetPos,
        float targetHitboxRadius,
        in WalkableDomain domain,
        float evalSec)
    {
        var rawDest = ComputeTargetDashDestination(playerPos, targetPos, targetHitboxRadius);
        var outerBounds = domain.Arena.Kind == ArenaBoundsKind.Composite && domain.Arena.Holes.Length > 0
            ? domain.Arena.Holes[0]
            : domain.Arena;
        if (outerBounds.IsUnbounded)
            return rawDest;

        var targetXZ = new Vector2(targetPos.X, targetPos.Z);
        if (outerBounds.ContainsPlayer(targetXZ))
            return rawDest;

        var playerXZ = new Vector2(playerPos.X, playerPos.Z);
        var destXZ = new Vector2(rawDest.X, rawDest.Z);
        if (!domain.ContainsWalkable(playerXZ, evalSec) || domain.ContainsWalkable(destXZ, evalSec))
            return rawDest;

        var lo = 0f;
        var hi = 1f;
        for (var iter = 0; iter < 8; iter++)
        {
            var mid = 0.5f * (lo + hi);
            var probe = Vector2.Lerp(playerXZ, destXZ, mid);
            if (domain.ContainsWalkable(probe, evalSec))
                lo = mid;
            else
                hi = mid;
        }

        var clampedXZ = Vector2.Lerp(playerXZ, destXZ, lo);
        return new Vector3(clampedXZ.X, playerPos.Y, clampedXZ.Y);
    }

    /// <summary>计算固定距离前冲/后跳位移技能（如回避跳跃、地狱入境/出境）的世界空间落点。</summary>
    public static Vector3 ComputeFixedDashDestination(Vector3 playerPos, float facingRadians, float rangeYalms, bool backwards)
    {
        if (!float.IsFinite(facingRadians) || !float.IsFinite(rangeYalms) || rangeYalms <= 0f)
            return playerPos;

        var sign = backwards ? -1f : 1f;
        var dir = new Vector3(MathF.Sin(facingRadians) * sign, 0f, MathF.Cos(facingRadians) * sign);
        return playerPos + (dir * rangeYalms);
    }

    /// <summary>计算远离当前目标的定距后跳技能（如必杀剑·夜天、移步换形、后跃射击）的世界空间落点。</summary>
    public static Vector3 ComputeBackdashFromTargetDestination(
        Vector3 playerPos,
        Vector3 targetPos,
        float rangeYalms,
        float fallbackFacingRadians = 0f)
    {
        if (!float.IsFinite(rangeYalms) || rangeYalms <= 0f)
            return playerPos;

        var delta = new Vector3(playerPos.X - targetPos.X, 0f, playerPos.Z - targetPos.Z);
        var lenSq = delta.LengthSquared();
        if (lenSq > 1e-6f && float.IsFinite(lenSq))
            return playerPos + ((delta / MathF.Sqrt(lenSq)) * rangeYalms);

        return ComputeFixedDashDestination(playerPos, fallbackFacingRadians, rangeYalms, backwards: true);
    }

    /// <summary>按 ActionId 查询对应的全职业位移画像条目（零堆分配，与现有刹车否决目录一一对齐）。</summary>
    public static bool TryGetProfile(uint actionId, out JobMobilityAbilitySpec profile) =>
        JobMobilityProfile.TryGetAbility(actionId, out profile);

    /// <summary>按位移画像判断该技能是否必须校验整条起止线段安全（SlideDash 为 true，Blink 为 false）。</summary>
    public static bool RequiresSegmentPathSafety(uint actionId) =>
        !JobMobilityProfile.TryGetAbility(actionId, out var profile) || profile.RequiresSegmentSafety;
}
