using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Mechanics;

/// <summary>Compact diagnostic record for an unplanned local player hit.</summary>
public readonly record struct UnplannedHitRecord(
    long SampledAtMs,
    uint ActionId,
    ulong SourceEntityId,
    long Damage,
    float PlayerX,
    float PlayerZ,
    string Hint);

/// <summary>当帧机制受击复盘上下文（栈上值类型，常规帧零堆分配）。</summary>
public readonly ref struct UnplannedHitContext
{
    /// <summary>当帧单调时钟秒数。</summary>
    public float NowSec { get; init; }
    /// <summary>求解器是否判定玩家当前位置安全。</summary>
    public bool PlayerThoughtSafe { get; init; }
    /// <summary>求解器是否处于不可避免层。</summary>
    public bool IsUnavoidable { get; init; }
    /// <summary>求解器是否请求移动。</summary>
    public bool NeedsMove { get; init; }
    /// <summary>是否开启自动移动接管。</summary>
    public bool ControlMovement { get; init; }
    /// <summary>旧版提示标签。</summary>
    public string? MechanicHint { get; init; }
    /// <summary>当前副本键名。</summary>
    public string? DutyKey { get; init; }
    /// <summary>当前活跃机制模块名。</summary>
    public string? ActiveModule { get; init; }
    /// <summary>脚本加载状态名。</summary>
    public string? ScriptState { get; init; }
    /// <summary>当前阶段 ID。</summary>
    public string? StageId { get; init; }
    /// <summary>求解器层级。</summary>
    public SolveTier SolverTier { get; init; }
    /// <summary>求解器目标点 XZ。</summary>
    public Vector2 TargetPointXZ { get; init; }
    /// <summary>安全边距（yalms）。</summary>
    public float SafetyMarginYalms { get; init; }
    /// <summary>当帧是否激活移动接管。</summary>
    public bool TakeoverActive { get; init; }
    /// <summary>当帧接管原因。</summary>
    public string? TakeoverReason { get; init; }
    /// <summary>当帧移动仲裁所有者。</summary>
    public string? MovementOwner { get; init; }
    /// <summary>是否强制静止保护中。</summary>
    public bool StillnessEnforced { get; init; }
    /// <summary>是否要求停手断读条。</summary>
    public bool HoldCasts { get; init; }
    /// <summary>当前有效场地边界。</summary>
    public ArenaBounds Arena { get; init; }
    /// <summary>当前帧合并后的活跃危险原语。</summary>
    public ReadOnlySpan<HazardPrimitive> ActiveHazards { get; init; }
    /// <summary>与活跃危险原语成对的元数据。</summary>
    public ReadOnlySpan<HazardMetadata> ActiveHazardMeta { get; init; }
    /// <summary>已换算到战斗帧时钟的凝视读条。</summary>
    public ReadOnlySpan<KinematicsSpec> ActiveGazes { get; init; }
    /// <summary>脚本/引擎已声明归属的 ActionId 列表。</summary>
    public ReadOnlySpan<uint> EngineOwnedActionIds { get; init; }
    /// <summary>脚本/引擎已声明全屏伤害（Raidwide）的 ActionId 列表。</summary>
    public ReadOnlySpan<uint> KnownRaidwideActionIds { get; init; }
    /// <summary>脚本/引擎已声明实体系圆圈（用于结合小队成员归属识别分散圈）的 ActionId 列表。</summary>
    public ReadOnlySpan<uint> KnownSpreadActionIds { get; init; }
    /// <summary>与 <see cref="KnownSpreadActionIds"/> 一一对应的归属实体 ID 列表（缺省为空时视作全列表均为小队分散圈）。</summary>
    public ReadOnlySpan<ulong> KnownSpreadOwnerIds { get; init; }
    /// <summary>近期通过危险提交管线注册的可躲避伤害技能 ActionId 列表（避免在活跃分摊窗内误吞并发可躲避 AoE 吃伤）。</summary>
    public ReadOnlySpan<uint> RecentAvoidableHazardActionIds { get; init; }
    /// <summary>当前或刚结算完是否处于脚本声明的分摊/直线分摊/必踩塔承伤窗口内。</summary>
    public bool ExpectedSoakActive { get; init; }
}

/// <summary>
/// Tracks unplanned local player damage events on edge, retains a fixed-size ring buffer
/// for the debug UI / RPC endpoint, and records structured <c>trust.hit.unplanned</c> entries
/// into <see cref="CombatLog"/> for post-pull review.
/// </summary>
public sealed partial class MechanicsUnplannedHitTracker
{
    /// <summary>Maximum recent records stored in memory.</summary>
    public const int RingCapacity = 16;

    private const int MaxSourceTracks = 8;
    private const int RecentCastCapacity = 64;
    private const long EarlyCancelRemainingMarginMs = 250L;
    private const long CancelledCastGraceMs = 350L;
    private const long StaleCastGraceMs = 3_000L;
    private const long DefaultCastTimeoutMs = 10_000L;
    private const int RecentSpreadHitCapacity = 8;
    private const long SpreadOverlapWindowMs = 300L;
    private const int RecentParentHitCapacity = 16;
    private const long DelayedDebuffWindowMs = 1_500L;
    private const int RecentKnockbackCapacity = 4;
    private const float RecentKnockbackGraceSec = 1.0f;
    private const float KnockbackHitLeadWindowSec = 1.25f;
    private const float PrevFrameHazardMaxAgeSec = 0.15f;
    private const uint StatusCutsceneDownForTheCount = 2408u;
    private const int MaxLoggedHazards = 8;
    private const int MaxLoggedPlayerStatuses = 8;

    private struct RecentKnockbackPreImage
    {
        public uint HazardId;
        public uint ActionId;
        public float EndSec;
        public float LastSeenSec;
        public float LastPlayerSdf;
        public bool Used;
    }

    private struct RecentSpreadHit
    {
        public uint ActionId;
        public long ObservedAtMs;
        public ulong SourceEntityId;
    }

    private struct RecentParentHit
    {
        public long ObservedAtMs;
        public ulong SourceEntityId;
        public uint ActionId;
        public bool WasExpected;
        public bool SourceIsBoss;
    }

    private struct SourceSeqEntry
    {
        public ushort Ordinal;
        public ulong LastSeq;
        public bool Used;
    }

    private struct RecentCastEntry
    {
        public ulong SourceEntityId;
        public uint ActionId;
        public uint SourceDataId;
        public uint SourceBnpcNameId;
        public bool HasSourcePos;
        public Vector3 SourcePos;
        public bool HasSourceRot;
        public float SourceRot;
        public bool HasSourceHitbox;
        public float SourceHitbox;
        public bool HasCastLoc;
        public Vector3 CastLoc;
        public bool HasCastRot;
        public float CastRot;
        public long CastStartMs;
        public long CastTotalMs;
        public long LastObservedMs;
        public long CancelledAtMs;
        public KinematicsSpec Gaze;
        public bool HasGazeSnapshot;
        public Vector2 GazeSnapshotPlayerXZ;
        public float GazeSnapshotFacingRad;
        public float GazeSnapshotSec;
    }

    private readonly IMemApiData? _data;
    private readonly UnplannedHitRecord[] _recent = new UnplannedHitRecord[RingCapacity];
    private readonly SourceSeqEntry[] _sourceSeqs = new SourceSeqEntry[MaxSourceTracks];
    private readonly RecentCastEntry[] _recentCasts = new RecentCastEntry[RecentCastCapacity];
    private readonly RecentSpreadHit[] _recentSpreadHits = new RecentSpreadHit[RecentSpreadHitCapacity];
    private readonly RecentParentHit[] _recentParentHits = new RecentParentHit[RecentParentHitCapacity];
    private readonly RecentKnockbackPreImage[] _recentKnockbacks = new RecentKnockbackPreImage[RecentKnockbackCapacity];
    private readonly HazardPrimitive[] _prevFrameHazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _prevFrameHazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private int _prevFrameHazardCount;
    private float _prevFrameNowSec = float.NegativeInfinity;
    private int _recentSpreadHitWriteIndex;
    private int _recentParentHitWriteIndex;
    private int _recentParentHitCount;
    private int _recentCastWriteIndex;
    private int _recentCastCount;
    private int _writeIndex;
    private int _count;
    private int _totalCount;

    /// <summary>构造意外受击追踪器（可选注入 <see cref="IMemApiData"/> 用于识别非咏唱普通攻击）。</summary>
    public MechanicsUnplannedHitTracker(IMemApiData? data = null)
    {
        _data = data;
    }

    /// <summary>Total unplanned hits observed since startup or last history clear.</summary>
    public int TotalHitCount => _totalCount;

    /// <summary>Number of entries currently held in the ring buffer.</summary>
    public int RecentCount => _count;

    /// <summary>Resets per-source event sequence cursors and cast cache on zone change or wipe (keeps recent ring history for post-pull review).</summary>
    public void Reset()
    {
        Array.Clear(_sourceSeqs);
        Array.Clear(_recentCasts);
        Array.Clear(_recentSpreadHits);
        Array.Clear(_recentParentHits);
        Array.Clear(_recentKnockbacks);
        Array.Clear(_prevFrameHazards);
        Array.Clear(_prevFrameHazardMeta);
        _prevFrameHazardCount = 0;
        _prevFrameNowSec = float.NegativeInfinity;
        _recentSpreadHitWriteIndex = 0;
        _recentParentHitWriteIndex = 0;
        _recentParentHitCount = 0;
        _recentCastWriteIndex = 0;
        _recentCastCount = 0;
    }

    /// <summary>Clears the in-memory ring buffer and total counter (e.g. from the debug UI button).</summary>
    public void ClearHistory()
    {
        Array.Clear(_recent);
        _writeIndex = 0;
        _count = 0;
        _totalCount = 0;
    }

    /// <summary>Copies recent unplanned hits newest-first into <paramref name="destination"/> (zero allocation).</summary>
    public int CopyRecent(Span<UnplannedHitRecord> destination)
    {
        var n = Math.Min(_count, destination.Length);
        for (var i = 0; i < n; i++)
        {
            var idx = (_writeIndex - 1 - i + RingCapacity) % RingCapacity;
            destination[i] = _recent[idx];
        }

        return n;
    }

    private const float GameGazeHalfAngleRad = MathF.PI * 0.25f;
    private const float GazeArcLatencyToleranceRad = 5f * (MathF.PI / 180f);
    private const double GazeEventMinOffsetSec = -0.5;
    private const double GazeEventMaxOffsetSec = 1.5;

    /// <summary>
    /// Inspects frame events for unexpected player hits (including <c>Unavoidable</c> tier and status-only mechanic failures),
    /// while ignoring non-cast basic auto-attacks.
    /// </summary>
    public void ObserveFrame(in CombatFrame frame, bool playerThoughtSafe, string? mechanicHint = null, bool isUnavoidable = false)
    {
        var context = new UnplannedHitContext
        {
            NowSec = frame.Header.SampledAtMs / 1000f,
            PlayerThoughtSafe = playerThoughtSafe,
            IsUnavoidable = isUnavoidable,
            MechanicHint = mechanicHint
        };
        ObserveFrameCore(in frame, in context, recordHits: playerThoughtSafe || isUnavoidable, forensic: false);
    }

    /// <summary>
    /// 携带完整当帧求解与场地上下文的受击复盘采样：
    /// 常规帧保持零堆分配，且无论求解器判定安全、不可避免还是移动未到位均会记录真实机制命中并自动归类 <c>coverage</c>。
    /// </summary>
    public void ObserveFrame(in CombatFrame frame, in UnplannedHitContext context) =>
        ObserveFrameCore(in frame, in context, recordHits: true, forensic: true);

    private void ObserveFrameCore(in CombatFrame frame, in UnplannedHitContext context, bool recordHits, bool forensic)
    {
        // 技能效果到达前，CastFinished 可能已经清掉凝视组件；同时在读条快照时刻锁定玩家朝向与位置。
        foreach (ref readonly var gaze in context.ActiveGazes)
        {
            if (gaze.Kind != KinematicsKind.Gaze || gaze.ActionId == 0 || gaze.SourceEntityId == 0)
                continue;
            ref var entry = ref _recentCasts[FindOrAllocateCastSlot(gaze.SourceEntityId, gaze.ActionId)];
            entry.SourceEntityId = gaze.SourceEntityId;
            entry.ActionId = gaze.ActionId;
            entry.Gaze = gaze;

            if (frame.Player.PositionYalms is { } snapPos
                && frame.Player.FacingRadians is { } snapFacing
                && float.IsFinite(snapFacing))
            {
                var beforeOrAtSnapshot = float.IsFinite(gaze.EndSec) && context.NowSec <= gaze.EndSec;
                if (beforeOrAtSnapshot || !entry.HasGazeSnapshot)
                {
                    entry.HasGazeSnapshot = true;
                    entry.GazeSnapshotPlayerXZ = new Vector2(snapPos.X, snapPos.Z);
                    entry.GazeSnapshotFacingRad = snapFacing;
                    entry.GazeSnapshotSec = context.NowSec;
                }
            }
        }

        ObserveActiveKnockbackPreImages(in frame, in context);

        var frameSampledMs = frame.Header.SampledAtMs;
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.IsCasting == true && e.CastActionId is > 0u and var castAid)
                RecordObservedCast(in e, castAid, observedAtMs: 0L, frameSampledMs);
        }

        var playerId = frame.Player.ObjectId;
        var baseHint = string.IsNullOrEmpty(context.MechanicHint) ? "solver_reported_safe" : context.MechanicHint;
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (!TryAdvanceSourceSeq(ev.SourceOrdinal, ev.SourceSequence))
                continue;

            if (ev.Kind == CombatEventKind.CastStarted && ev.ActionId != 0u)
            {
                RecordObservedCastFromEvent(in frame, ev.ActorObjectId, ev.ActionId, ev.ObservedAtMs);
                continue;
            }

            if (ev.Kind == CombatEventKind.CastCancelled && ev.ActorObjectId != 0UL)
            {
                var cancelMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frameSampledMs;
                HandleObservedCastCancelled(ev.ActorObjectId, ev.ActionId, cancelMs);
                continue;
            }

            if (!recordHits)
                continue;

            var hitsLocalPlayer = ev.TargetObjectId == playerId || ev.TargetsLocalPlayer;
            if (!hitsLocalPlayer)
                continue;

            if (ev.Kind == CombatEventKind.ActionEffect)
            {
                var evTimeMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frameSampledMs;
                var hasCastTelegraph = TryGetObservedCast(ev.ActorObjectId, ev.ActionId, evTimeMs, context.NowSec, out var cast);
                if (ev.AuxiliaryValue == 0u)
                {
                    if (IsPartyOrFriendlyOwnedEntity(ev.ActorObjectId, in frame)
                        || (hasCastTelegraph && IsAvoidedGaze(in frame, in ev, in cast, context.NowSec)))
                        continue;

                    if (!hasCastTelegraph)
                    {
                        if (forensic)
                            TryRecordExpectedZeroDamageParentHit(in frame, in context, in ev, events, playerId, evTimeMs, hasCastTelegraph: false);
                        continue;
                    }

                    // 零伤害命中仅在属于未规避凝视或同帧伴随敌方负面 StatusApplied 时按 status_only 记账；
                    // 盾全吸收且无负面状态（如学者盾全吸距离衰减全屏或自身点名分散）不误报为意外受击，
                    // 但仍须为预期全屏/单发自身分散/预期分摊/安全击退记录父命中，避免 1 帧后抵达的必带负面状态（如 2941）失去父关联误报。
                    if (cast.Gaze.Kind != KinematicsKind.Gaze
                        && !HasSameFrameHostileDetrimentalStatusApplied(events, playerId, in frame))
                    {
                        if (forensic)
                            TryRecordExpectedZeroDamageParentHit(in frame, in context, in ev, events, playerId, evTimeMs, hasCastTelegraph);
                        continue;
                    }
                }
                else if (!hasCastTelegraph && IsBasicAutoAttack(in frame, in context, in ev))
                {
                    continue;
                }

                if (forensic)
                {
                    var hitKind = ev.AuxiliaryValue == 0u ? "status_only" : "damage";
                    var hint = ev.AuxiliaryValue == 0u ? $"{baseHint},status_only" : baseHint;
                    var sameFrameSpreadHits = ev.AuxiliaryValue > 0u && IsKnownPartySpreadAction(in context, in frame, ev.ActionId)
                        ? CountSameFramePlayerActionHits(events, ev.ActionId, playerId)
                        : 1;
                    RecordHitForensic(in frame, in context, in ev, hitKind, ev.AuxiliaryValue, hasCastTelegraph, hint, sameFrameSpreadHits);
                }
                else
                {
                    RecordRecentParentHit(evTimeMs, ev.ActorObjectId, ev.ActionId, wasExpected: false, IsBossEntity(in frame, ev.ActorObjectId));
                    RecordHit(
                        in frame,
                        ev.ActionId,
                        ev.ActorObjectId,
                        ev.AuxiliaryValue,
                        ev.AuxiliaryValue == 0u ? $"{baseHint},status_only" : baseHint);
                }
            }
            else if (ev.Kind == CombatEventKind.StatusApplied)
            {
                if (ev.ActionId == 0u
                    || ev.ActionId == StatusCutsceneDownForTheCount
                    || ev.ActorObjectId == 0UL
                    || IsPartyOrFriendlyOwnedEntity(ev.ActorObjectId, in frame)
                    || IsBeneficialStatus(ev.ActionId))
                {
                    continue;
                }

                var evTimeMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frameSampledMs;
                if (forensic)
                {
                    var hasCastTelegraph = HasObservedCast(ev.ActorObjectId, ev.ActionId, evTimeMs, context.NowSec);
                    RecordHitForensic(in frame, in context, in ev, "status_applied", 0L, hasCastTelegraph, $"{baseHint},status_applied", sameFrameSpreadHits: 1);
                }
                else
                {
                    var statusHint = TryFindCorrelatedParentHit(evTimeMs, ev.ActorObjectId, ev.ActionId, out var parentHit, out _)
                        ? (parentHit.WasExpected ? null : $"{baseHint},followup_status_of_hit")
                        : $"{baseHint},status_applied";
                    if (statusHint is null)
                        continue;

                    RecordHit(
                        in frame,
                        ev.ActionId,
                        ev.ActorObjectId,
                        damage: 0L,
                        statusHint);
                }
            }
        }

        SnapshotPreviousFrameHazards(in context);
    }

    private void SnapshotPreviousFrameHazards(in UnplannedHitContext context)
    {
        var count = Math.Min(context.ActiveHazards.Length, _prevFrameHazards.Length);
        var metaCount = Math.Min(context.ActiveHazardMeta.Length, _prevFrameHazardMeta.Length);
        var usable = Math.Min(count, metaCount);
        if (usable > 0)
        {
            context.ActiveHazards[..usable].CopyTo(_prevFrameHazards);
            context.ActiveHazardMeta[..usable].CopyTo(_prevFrameHazardMeta);
        }
        _prevFrameHazardCount = usable;
        _prevFrameNowSec = context.NowSec;
    }

    private void TryRecordExpectedZeroDamageParentHit(
        in CombatFrame frame,
        in UnplannedHitContext context,
        in CombatEvent ev,
        ReadOnlySpan<CombatEvent> events,
        ulong playerId,
        long evTimeMs,
        bool hasCastTelegraph)
    {
        var actionId = ev.ActionId;
        var sourceEntityId = ev.ActorObjectId;
        var pos = frame.Player.PositionYalms ?? default;
        var playerXZ = new Vector2(pos.X, pos.Z);
        var coverage = ClassifyCoverage(in context, actionId, playerXZ, hasCastTelegraph, out _, out _);
        var hitInsideHazard = string.Equals(coverage, "script_active_hit_inside", StringComparison.Ordinal)
            || string.Equals(coverage, "auto_active_hit_inside", StringComparison.Ordinal);
        if (hitInsideHazard)
            return;

        if (ContainsActionId(context.KnownRaidwideActionIds, actionId))
        {
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
            return;
        }

        if (IsKnownPartySpreadAction(in context, in frame, actionId))
        {
            var nowMs = frame.Header.SampledAtMs;
            var sameFrameSpreadHits = CountSameFramePlayerActionHitsIncludingZeroDamage(events, actionId, playerId);
            var hasPriorRecentSpread = HasPriorRecentSpreadHit(actionId, sourceEntityId, nowMs);
            RecordRecentSpreadHit(actionId, sourceEntityId, nowMs);
            if (sameFrameSpreadHits == 1 && !hasPriorRecentSpread && ev.TargetObjectId == playerId)
                RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
            return;
        }

        if (context.ExpectedSoakActive
            && ContainsActionId(context.EngineOwnedActionIds, actionId)
            && !ContainsActionId(context.RecentAvoidableHazardActionIds, actionId))
        {
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
            return;
        }

        if (ContainsActionId(context.EngineOwnedActionIds, actionId)
            && !ContainsActionId(context.RecentAvoidableHazardActionIds, actionId)
            && IsSafeTrackedKnockbackHit(in context, actionId, playerXZ))
        {
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
        }
    }

    private static bool IsAvoidedGaze(in CombatFrame frame, in CombatEvent ev, in RecentCastEntry cast, float contextNowSec)
    {
        ref readonly var gaze = ref cast.Gaze;
        // 零伤害效果本身无法证明凝视命中，负面状态由 StatusApplied 单独记录。
        if (gaze.Kind != KinematicsKind.Gaze || gaze.SourceEntityId != ev.ActorObjectId
            || gaze.ActionId != ev.ActionId || !float.IsFinite(gaze.EndSec))
            return false;

        // 用 double 计算事件相对 EndSec 的偏差，避免大时间戳转 float32 精度丢失并放宽延迟结算窗口。
        double evTimeSec;
        if (float.IsFinite(contextNowSec) && contextNowSec > 0f)
        {
            var offsetSec = ev.ObservedAtMs > 0L && frame.Header.SampledAtMs > 0L
                ? (ev.ObservedAtMs - frame.Header.SampledAtMs) * 0.001
                : 0.0;
            evTimeSec = contextNowSec + offsetSec;
        }
        else
        {
            var evMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frame.Header.SampledAtMs;
            evTimeSec = evMs * 0.001;
        }

        var deltaSec = evTimeSec - gaze.EndSec;
        if (deltaSec < GazeEventMinOffsetSec || deltaSec > GazeEventMaxOffsetSec)
            return false;

        // 优先使用读条快照前记录的玩家位置与朝向，避免 ActionEffect 延迟帧（凝视已解锁转头）误判。
        Vector2 playerXZ;
        float facing;
        if (cast.HasGazeSnapshot && float.IsFinite(cast.GazeSnapshotFacingRad))
        {
            playerXZ = cast.GazeSnapshotPlayerXZ;
            facing = cast.GazeSnapshotFacingRad;
        }
        else if (frame.Player.PositionYalms is { } pos
            && frame.Player.FacingRadians is { } liveFacing
            && float.IsFinite(liveFacing))
        {
            playerXZ = new Vector2(pos.X, pos.Z);
            facing = liveFacing;
        }
        else
        {
            return false;
        }

        var toOrigin = gaze.OriginXZ - playerXZ;
        var distanceSq = toOrigin.LengthSquared();
        if (!float.IsFinite(distanceSq) || distanceSq <= 1e-6f)
            return false;

        // 使用游戏真实 ±45° 判定弧（附小延迟容差），而非求解器保守 ±72°/±144° 禁向弧。
        var angleToOrigin = MathF.Atan2(toOrigin.X, toOrigin.Y);
        var invertLookAt = gaze.ExtraParam != 0;
        if (invertLookAt)
        {
            var awayAngle = MechanicsMath.WrapAngleRad(angleToOrigin + MathF.PI);
            var safeArcHalf = (MathF.PI - GameGazeHalfAngleRad) + GazeArcLatencyToleranceRad;
            return MathF.Abs(MechanicsMath.AngleDelta(awayAngle, facing)) > safeArcHalf;
        }

        var avoidThreshold = GameGazeHalfAngleRad + GazeArcLatencyToleranceRad;
        return MathF.Abs(MechanicsMath.AngleDelta(angleToOrigin, facing)) > avoidThreshold;
    }

    private bool HasSameFrameHostileDetrimentalStatusApplied(ReadOnlySpan<CombatEvent> events, ulong playerId, in CombatFrame frame)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var other = ref events[i];
            if (other.Kind != CombatEventKind.StatusApplied)
                continue;
            if (other.TargetObjectId != playerId && !other.TargetsLocalPlayer)
                continue;
            if (other.ActionId == 0u
                || other.ActionId == StatusCutsceneDownForTheCount
                || other.ActorObjectId == 0UL
                || IsPartyOrFriendlyOwnedEntity(other.ActorObjectId, in frame)
                || IsBeneficialStatus(other.ActionId))
            {
                continue;
            }
            return true;
        }
        return false;
    }

    private void RecordHit(in CombatFrame frame, uint actionId, ulong sourceEntityId, long damage, string hint)
    {
        var pos = frame.Player.PositionYalms ?? default;
        _recent[_writeIndex] = new UnplannedHitRecord(
            frame.Header.SampledAtMs,
            actionId,
            sourceEntityId,
            damage,
            pos.X,
            pos.Z,
            hint);
        _writeIndex = (_writeIndex + 1) % RingCapacity;
        if (_count < RingCapacity)
            _count++;
        _totalCount++;

        CombatLog.TrustHitUnplanned(
            actionId,
            actionName: null,
            sourceEntityId,
            sourceDataId: 0u,
            damage,
            mechanicHint: hint,
            pos.X,
            pos.Z,
            src: nameof(MechanicsUnplannedHitTracker));
    }

    private void RecordHitForensic(
        in CombatFrame frame,
        in UnplannedHitContext context,
        in CombatEvent ev,
        string hitKind,
        long damage,
        bool hasCastTelegraph,
        string hint,
        int sameFrameSpreadHits = 1)
    {
        var pos = frame.Player.PositionYalms ?? default;
        var playerXZ = new Vector2(pos.X, pos.Z);
        var actionId = ev.ActionId;
        var sourceEntityId = ev.ActorObjectId;
        var evTimeMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frame.Header.SampledAtMs;
        var isStatusApplied = string.Equals(hitKind, "status_applied", StringComparison.Ordinal);

        // 关联延迟附加的同源负面状态（如全屏伤害附加火伤 DoT、吃伤后 +0.6~1.5s 附带受伤加重），避免误计为独立 untracked_no_cast。
        var isFollowupStatus = false;
        uint parentActionId = 0u;
        long parentDeltaMs = 0L;
        if (isStatusApplied && TryFindCorrelatedParentHit(evTimeMs, sourceEntityId, actionId, out var parentHit, out parentDeltaMs))
        {
            if (parentHit.WasExpected)
                return;
            isFollowupStatus = true;
            parentActionId = parentHit.ActionId;
        }

        string coverage;
        int matchingHazardCount;
        float nearestHazardSdf;
        if (isFollowupStatus)
        {
            coverage = "followup_status_of_hit";
            matchingHazardCount = 0;
            nearestHazardSdf = float.PositiveInfinity;
        }
        else
        {
            coverage = ClassifyCoverage(in context, actionId, playerXZ, hasCastTelegraph, out matchingHazardCount, out nearestHazardSdf);
        }
        var hitInsideHazard = string.Equals(coverage, "script_active_hit_inside", StringComparison.Ordinal)
            || string.Equals(coverage, "auto_active_hit_inside", StringComparison.Ordinal);
        // 已声明为全屏伤害（Raidwide）的技能在非危险区内部命中（如普通全屏或线性衰减核心外）属预期承伤，不记为意外受击；
        // 若命中时玩家仍处于该技能活跃危险核内部（*_hit_inside，如 44535 5y 十字高伤核），仍须照常记录防漏报。
        if (!isStatusApplied
            && ContainsActionId(context.KnownRaidwideActionIds, actionId)
            && !hitInsideHazard)
        {
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
            return;
        }

        // 已声明的队友分散技能（SpreadFromIcon/SpreadFromCast）：单发自身点名分散属预期承伤不记误报；
        // 若同帧或 300ms 窗内命中 >=2 次（双圈重叠吃伤）或命中源为非自身队友点名，必须照常告警。
        var isKnownSpread = !isStatusApplied
            && IsKnownPartySpreadAction(in context, in frame, actionId);
        if (isKnownSpread)
        {
            var nowMs = frame.Header.SampledAtMs;
            var hasPriorRecentSpread = HasPriorRecentSpreadHit(actionId, sourceEntityId, nowMs);
            RecordRecentSpreadHit(actionId, sourceEntityId, nowMs);
            var isSingleSelfSpread = sameFrameSpreadHits == 1
                && !hasPriorRecentSpread
                && !hitInsideHazard
                && ev.TargetObjectId == frame.Player.ObjectId;
            if (isSingleSelfSpread)
            {
                RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
                return;
            }
        }
        else if (!isStatusApplied
            && context.ExpectedSoakActive
            && !hitInsideHazard
            && ContainsActionId(context.EngineOwnedActionIds, actionId)
            && !ContainsActionId(context.RecentAvoidableHazardActionIds, actionId))
        {
            // 活跃或刚结算的脚本分摊/直线分摊/必踩塔承伤窗口内，脚本认领且未作为可躲避伤害危险提交的承伤属预期分摊。
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
            return;
        }
        else if (!isStatusApplied
            && !hitInsideHazard
            && ContainsActionId(context.EngineOwnedActionIds, actionId)
            && !ContainsActionId(context.RecentAvoidableHazardActionIds, actionId)
            && IsSafeTrackedKnockbackHit(in context, actionId, playerXZ))
        {
            // 击退预像已追踪且玩家位于安全落点预像内（未触发即死/出界），击退附带的固定伤害属预期承伤。
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true, IsBossEntity(in frame, sourceEntityId));
            return;
        }

        if (!isStatusApplied)
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: false, IsBossEntity(in frame, sourceEntityId));

        _recent[_writeIndex] = new UnplannedHitRecord(
            frame.Header.SampledAtMs,
            actionId,
            sourceEntityId,
            damage,
            pos.X,
            pos.Z,
            hint);
        _writeIndex = (_writeIndex + 1) % RingCapacity;
        if (_count < RingCapacity)
            _count++;
        _totalCount++;

        if (!CombatLog.IsActive)
            return;

        var actionName = hitKind == "status_applied"
            ? _data?.GetStatusName(actionId)
            : _data?.GetActionName(actionId);

        var hasLiveSource = TryFindEntity(in frame, sourceEntityId, out var liveSource);
        var hasCachedCast = TryGetObservedCast(sourceEntityId, actionId, evTimeMs, context.NowSec, out var cachedCast);

        var sourceDataId = hasLiveSource && liveSource.DataId > 0u
            ? liveSource.DataId
            : (hasCachedCast ? cachedCast.SourceDataId : 0u);
        var sourceBnpcNameId = hasLiveSource && liveSource.BattleNpcNameId is > 0u and var liveNameId
            ? liveNameId
            : (hasCachedCast ? cachedCast.SourceBnpcNameId : 0u);
        var sourceName = sourceBnpcNameId > 0u ? _data?.GetBnpcName(sourceBnpcNameId) : null;

        var solverState = !context.ControlMovement
            ? "assist_only"
            : context.IsUnavoidable
                ? "unavoidable"
                : context.PlayerThoughtSafe
                    ? "thought_safe"
                    : "moving_not_arrived";

        var extra = new List<CombatLogField>(36)
        {
            CombatLogField.Str("hitKind", hitKind),
            CombatLogField.Str("coverage", coverage),
            CombatLogField.Str("solverState", solverState),
            string.IsNullOrEmpty(context.DutyKey) ? CombatLogField.Null("dutyKey") : CombatLogField.Str("dutyKey", context.DutyKey),
            string.IsNullOrEmpty(context.ActiveModule) ? CombatLogField.Null("activeModule") : CombatLogField.Str("activeModule", context.ActiveModule),
            string.IsNullOrEmpty(context.ScriptState) ? CombatLogField.Null("scriptState") : CombatLogField.Str("scriptState", context.ScriptState),
            string.IsNullOrEmpty(context.StageId) ? CombatLogField.Null("stageId") : CombatLogField.Str("stageId", context.StageId),
        };

        if (float.IsFinite(pos.Y))
            extra.Add(CombatLogField.Float("playerY", Round3(pos.Y)));
        if (frame.Player.FacingRadians is { } pRot && float.IsFinite(pRot))
            extra.Add(CombatLogField.Float("playerRot", Round3(pRot)));
        if (frame.Player.CurrentHp is { } pHp)
            extra.Add(CombatLogField.Int("playerHp", pHp));
        if (frame.Player.MaxHp is { } pMaxHp)
            extra.Add(CombatLogField.Int("playerMaxHp", pMaxHp));
        if (frame.Player.IsMoving is { } pMoving)
            extra.Add(CombatLogField.Bool("playerMoving", pMoving));
        if (frame.Player.IsCasting is { } pCasting)
            extra.Add(CombatLogField.Bool("playerCasting", pCasting));
        if (frame.Player.IsDead is { } pDead)
            extra.Add(CombatLogField.Bool("playerDead", pDead));

        var statusItems = BuildPlayerStatusItems(in frame);
        if (statusItems is { Count: > 0 })
            extra.Add(CombatLogField.Arr("playerStatuses", statusItems));

        if (sourceBnpcNameId > 0u)
            extra.Add(CombatLogField.Int("sourceBnpcNameId", sourceBnpcNameId));
        if (!string.IsNullOrWhiteSpace(sourceName))
            extra.Add(CombatLogField.Str("sourceName", sourceName));

        Vector3? srcPos = hasLiveSource && liveSource.PositionYalms is { } lp && IsFiniteVec3(lp)
            ? lp
            : (hasCachedCast && cachedCast.HasSourcePos && IsFiniteVec3(cachedCast.SourcePos) ? cachedCast.SourcePos : null);
        if (srcPos is { } sp)
        {
            extra.Add(CombatLogField.Float("srcX", Round3(sp.X)));
            extra.Add(CombatLogField.Float("srcY", Round3(sp.Y)));
            extra.Add(CombatLogField.Float("srcZ", Round3(sp.Z)));
        }

        float? srcRot = hasLiveSource && liveSource.FacingRadians is { } lr && float.IsFinite(lr)
            ? lr
            : (hasCachedCast && cachedCast.HasSourceRot && float.IsFinite(cachedCast.SourceRot) ? cachedCast.SourceRot : null);
        if (srcRot is { } sr)
            extra.Add(CombatLogField.Float("srcRot", Round3(sr)));

        float? srcHitbox = hasLiveSource && liveSource.HitboxRadiusYalms is { } lh && float.IsFinite(lh)
            ? lh
            : (hasCachedCast && cachedCast.HasSourceHitbox && float.IsFinite(cachedCast.SourceHitbox) ? cachedCast.SourceHitbox : null);
        if (srcHitbox is { } sh)
            extra.Add(CombatLogField.Float("srcHitbox", Round3(sh)));

        if (ev.EffectPositionYalms is { } ep && IsFiniteVec3(ep))
        {
            extra.Add(CombatLogField.Float("effectX", Round3(ep.X)));
            extra.Add(CombatLogField.Float("effectY", Round3(ep.Y)));
            extra.Add(CombatLogField.Float("effectZ", Round3(ep.Z)));
        }

        var castFields = BuildCastFields(actionId, hitKind, hasLiveSource, in liveSource, hasCachedCast, in cachedCast);
        if (castFields is { Count: > 0 })
            extra.Add(CombatLogField.Obj("cast", castFields));

        var solverFields = BuildSolverFields(in context, playerXZ, nearestHazardSdf);
        extra.Add(CombatLogField.Obj("solver", solverFields));

        var arena = context.Arena;
        var arenaFields = BuildArenaFields(in arena);
        if (arenaFields is { Count: > 0 })
            extra.Add(CombatLogField.Obj("arena", arenaFields));

        extra.Add(CombatLogField.Int("activeHazardCount", context.ActiveHazards.Length));
        extra.Add(CombatLogField.Int("matchingHazardCount", matchingHazardCount));
        if (isFollowupStatus)
        {
            extra.Add(CombatLogField.Int("parentActionId", parentActionId));
            extra.Add(CombatLogField.Int("parentDeltaMs", parentDeltaMs));
        }

        var hazardItems = BuildHazardItems(in context, actionId, playerXZ);
        if (hazardItems is { Count: > 0 })
            extra.Add(CombatLogField.Arr("hazards", hazardItems));

        CombatLog.TrustHitUnplanned(
            actionId,
            string.IsNullOrWhiteSpace(actionName) ? null : actionName,
            sourceEntityId,
            sourceDataId,
            damage,
            mechanicHint: hint,
            pos.X,
            pos.Z,
            src: nameof(MechanicsUnplannedHitTracker),
            extraFields: extra);
    }
}
