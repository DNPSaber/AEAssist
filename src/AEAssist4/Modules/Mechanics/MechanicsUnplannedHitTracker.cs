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
public sealed class MechanicsUnplannedHitTracker
{
    /// <summary>Maximum recent records stored in memory.</summary>
    public const int RingCapacity = 16;

    private const int MaxSourceTracks = 8;
    private const int RecentCastCapacity = 64;
    private const int RecentSpreadHitCapacity = 8;
    private const long SpreadOverlapWindowMs = 300L;
    private const int RecentParentHitCapacity = 16;
    private const long DelayedDebuffWindowMs = 1_500L;
    private const uint StatusCutsceneDownForTheCount = 2408u;
    private const int MaxLoggedHazards = 8;
    private const int MaxLoggedPlayerStatuses = 8;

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
        public KinematicsSpec Gaze;
    }

    private readonly IMemApiData? _data;
    private readonly UnplannedHitRecord[] _recent = new UnplannedHitRecord[RingCapacity];
    private readonly SourceSeqEntry[] _sourceSeqs = new SourceSeqEntry[MaxSourceTracks];
    private readonly RecentCastEntry[] _recentCasts = new RecentCastEntry[RecentCastCapacity];
    private readonly RecentSpreadHit[] _recentSpreadHits = new RecentSpreadHit[RecentSpreadHitCapacity];
    private readonly RecentParentHit[] _recentParentHits = new RecentParentHit[RecentParentHitCapacity];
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

    /// <summary>
    /// Inspects frame events for unexpected player hits (including <c>Unavoidable</c> tier and status-only mechanic failures),
    /// while ignoring non-cast basic auto-attacks.
    /// </summary>
    public void ObserveFrame(in CombatFrame frame, bool playerThoughtSafe, string? mechanicHint = null, bool isUnavoidable = false)
    {
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.IsCasting == true && e.CastActionId is > 0u and var castAid)
                RecordObservedCast(in e, castAid, observedAtMs: 0L);
        }

        var recordHits = playerThoughtSafe || isUnavoidable;
        var playerId = frame.Player.ObjectId;
        var hint = string.IsNullOrEmpty(mechanicHint) ? "solver_reported_safe" : mechanicHint;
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

            if (!recordHits)
                continue;

            var hitsLocalPlayer = ev.TargetObjectId == playerId || ev.TargetsLocalPlayer;
            if (!hitsLocalPlayer)
                continue;

            if (ev.Kind == CombatEventKind.ActionEffect)
            {
                var hasCastTelegraph = TryGetObservedCast(ev.ActorObjectId, ev.ActionId, out var cast);
                if (ev.AuxiliaryValue == 0u)
                {
                    if (!hasCastTelegraph || IsPartyOrFriendlyOwnedEntity(ev.ActorObjectId, in frame)
                        || IsAvoidedGaze(in frame, in ev, in cast.Gaze))
                        continue;
                }
                else if (!hasCastTelegraph && IsBasicAutoAttack(ev.ActionId))
                {
                    continue;
                }

                var evTimeMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frame.Header.SampledAtMs;
                RecordRecentParentHit(evTimeMs, ev.ActorObjectId, ev.ActionId, wasExpected: false);
                RecordHit(
                    in frame,
                    ev.ActionId,
                    ev.ActorObjectId,
                    ev.AuxiliaryValue,
                    ev.AuxiliaryValue == 0u ? $"{hint},status_only" : hint);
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

                var evTimeMs = ev.ObservedAtMs > 0L ? ev.ObservedAtMs : frame.Header.SampledAtMs;
                var statusHint = TryFindCorrelatedParentHit(evTimeMs, ev.ActorObjectId, out var parentHit, out _)
                    ? (parentHit.WasExpected ? null : $"{hint},followup_status_of_hit")
                    : $"{hint},status_applied";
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

    /// <summary>
    /// 携带完整当帧求解与场地上下文的受击复盘采样：
    /// 常规帧保持零堆分配，且无论求解器判定安全、不可避免还是移动未到位均会记录真实机制命中并自动归类 <c>coverage</c>。
    /// </summary>
    public void ObserveFrame(in CombatFrame frame, in UnplannedHitContext context)
    {
        // 技能效果到达前，CastFinished 可能已经清掉凝视组件。
        foreach (ref readonly var gaze in context.ActiveGazes)
        {
            if (gaze.Kind != KinematicsKind.Gaze || gaze.ActionId == 0 || gaze.SourceEntityId == 0)
                continue;
            ref var entry = ref _recentCasts[FindOrAllocateCastSlot(gaze.SourceEntityId, gaze.ActionId)];
            entry.SourceEntityId = gaze.SourceEntityId;
            entry.ActionId = gaze.ActionId;
            entry.Gaze = gaze;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.IsCasting == true && e.CastActionId is > 0u and var castAid)
                RecordObservedCast(in e, castAid, observedAtMs: 0L);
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

            var hitsLocalPlayer = ev.TargetObjectId == playerId || ev.TargetsLocalPlayer;
            if (!hitsLocalPlayer)
                continue;

            if (ev.Kind == CombatEventKind.ActionEffect)
            {
                var hasCastTelegraph = TryGetObservedCast(ev.ActorObjectId, ev.ActionId, out var cast);
                if (ev.AuxiliaryValue == 0u)
                {
                    if (!hasCastTelegraph || IsPartyOrFriendlyOwnedEntity(ev.ActorObjectId, in frame)
                        || IsAvoidedGaze(in frame, in ev, in cast.Gaze))
                        continue;
                }
                else if (!hasCastTelegraph && IsBasicAutoAttack(ev.ActionId))
                {
                    continue;
                }

                var hitKind = ev.AuxiliaryValue == 0u ? "status_only" : "damage";
                var hint = ev.AuxiliaryValue == 0u ? $"{baseHint},status_only" : baseHint;
                var sameFrameSpreadHits = ev.AuxiliaryValue > 0u && IsKnownPartySpreadAction(in context, in frame, ev.ActionId)
                    ? CountSameFramePlayerActionHits(events, ev.ActionId, playerId)
                    : 1;
                RecordHitForensic(in frame, in context, in ev, hitKind, ev.AuxiliaryValue, hasCastTelegraph, hint, sameFrameSpreadHits);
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

                var hasCastTelegraph = HasObservedCast(ev.ActorObjectId, ev.ActionId);
                RecordHitForensic(in frame, in context, in ev, "status_applied", 0L, hasCastTelegraph, $"{baseHint},status_applied", sameFrameSpreadHits: 1);
            }
        }
    }

    private static bool IsAvoidedGaze(in CombatFrame frame, in CombatEvent ev, in KinematicsSpec gaze)
    {
        // 零伤害效果本身无法证明凝视命中，负面状态由 StatusApplied 单独记录。
        if (gaze.Kind != KinematicsKind.Gaze || gaze.SourceEntityId != ev.ActorObjectId
            || gaze.ActionId != ev.ActionId || !float.IsFinite(gaze.EndSec)
            || MathF.Abs(ev.ObservedAtMs / 1000f - gaze.EndSec) > 0.5f
            || frame.Player.PositionYalms is not { } pos
            || frame.Player.FacingRadians is not { } facing || !float.IsFinite(facing))
            return false;

        var playerXZ = new Vector2(pos.X, pos.Z);
        var distanceSq = Vector2.DistanceSquared(gaze.OriginXZ, playerXZ);
        if (!float.IsFinite(distanceSq) || distanceSq <= 1e-6f)
            return false;

        Span<ForbiddenFacingArc> arc = stackalloc ForbiddenFacingArc[1];
        CombatObjectiveBuilder.BuildGazeForbiddenArcs(new ReadOnlySpan<KinematicsSpec>(in gaze), playerXZ, arc);
        return MathF.Abs(MechanicsMath.AngleDelta(arc[0].CenterAngleRad, facing)) > arc[0].HalfAngleRad;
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
        if (isStatusApplied && TryFindCorrelatedParentHit(evTimeMs, sourceEntityId, out var parentHit, out parentDeltaMs))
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
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true);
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
                RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true);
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
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: true);
            return;
        }

        if (!isStatusApplied)
            RecordRecentParentHit(evTimeMs, sourceEntityId, actionId, wasExpected: false);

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
        var hasCachedCast = TryGetObservedCast(sourceEntityId, actionId, out var cachedCast);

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

    private static bool IsKnownPartySpreadAction(in UnplannedHitContext context, in CombatFrame frame, uint actionId)
    {
        if (actionId == 0u || context.KnownSpreadActionIds.IsEmpty)
            return false;

        var owners = context.KnownSpreadOwnerIds;
        var hasOwners = owners.Length == context.KnownSpreadActionIds.Length;
        for (var i = 0; i < context.KnownSpreadActionIds.Length; i++)
        {
            if (context.KnownSpreadActionIds[i] != actionId)
                continue;
            if (!hasOwners)
                return true;
            var ownerId = owners[i];
            if (ownerId != 0UL && (ownerId == frame.Player.ObjectId || IsPartyEntity(ownerId, in frame)))
                return true;
        }

        return false;
    }

    private static int CountSameFramePlayerActionHits(ReadOnlySpan<CombatEvent> events, uint actionId, ulong playerId)
    {
        var count = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.ActionEffect
                && e.ActionId == actionId
                && e.AuxiliaryValue > 0u
                && (e.TargetObjectId == playerId || e.TargetsLocalPlayer))
            {
                count++;
            }
        }

        return count;
    }

    private bool HasPriorRecentSpreadHit(uint actionId, ulong sourceEntityId, long nowMs)
    {
        for (var i = 0; i < _recentSpreadHits.Length; i++)
        {
            ref readonly var entry = ref _recentSpreadHits[i];
            if (entry.ActionId != actionId)
                continue;
            var dt = nowMs - entry.ObservedAtMs;
            if (dt >= 0L && dt <= SpreadOverlapWindowMs && (entry.SourceEntityId != sourceEntityId || dt > 0L))
                return true;
        }

        return false;
    }

    private void RecordRecentSpreadHit(uint actionId, ulong sourceEntityId, long nowMs)
    {
        _recentSpreadHits[_recentSpreadHitWriteIndex] = new RecentSpreadHit
        {
            ActionId = actionId,
            ObservedAtMs = nowMs,
            SourceEntityId = sourceEntityId
        };
        _recentSpreadHitWriteIndex = (_recentSpreadHitWriteIndex + 1) % _recentSpreadHits.Length;
    }

    private void RecordRecentParentHit(long observedAtMs, ulong sourceEntityId, uint actionId, bool wasExpected)
    {
        if (sourceEntityId == 0UL || actionId == 0u)
            return;

        _recentParentHits[_recentParentHitWriteIndex] = new RecentParentHit
        {
            ObservedAtMs = observedAtMs,
            SourceEntityId = sourceEntityId,
            ActionId = actionId,
            WasExpected = wasExpected
        };
        _recentParentHitWriteIndex = (_recentParentHitWriteIndex + 1) % _recentParentHits.Length;
        if (_recentParentHitCount < _recentParentHits.Length)
            _recentParentHitCount++;
    }

    private bool TryFindCorrelatedParentHit(long observedAtMs, ulong sourceEntityId, out RecentParentHit parent, out long deltaMs)
    {
        parent = default;
        deltaMs = 0L;
        if (sourceEntityId == 0UL || _recentParentHitCount == 0)
            return false;

        var found = false;
        var bestDelta = long.MaxValue;
        for (var i = 0; i < _recentParentHitCount; i++)
        {
            ref readonly var entry = ref _recentParentHits[i];
            if (entry.SourceEntityId != sourceEntityId)
                continue;
            var dt = observedAtMs - entry.ObservedAtMs;
            if (dt >= 0L && dt <= DelayedDebuffWindowMs && dt < bestDelta)
            {
                bestDelta = dt;
                parent = entry;
                deltaMs = dt;
                found = true;
            }
        }

        return found;
    }

    private string ClassifyCoverage(
        in UnplannedHitContext context,
        uint actionId,
        Vector2 playerXZ,
        bool hasCastTelegraph,
        out int matchingHazardCount,
        out float nearestHazardSdf)
    {
        matchingHazardCount = 0;
        nearestHazardSdf = float.PositiveInfinity;

        var hazards = context.ActiveHazards;
        var metas = context.ActiveHazardMeta;
        var count = hazards.Length;
        var metaCount = metas.Length;

        var foundScript = false;
        var bestScriptSdf = float.PositiveInfinity;
        var foundAuto = false;
        var bestAutoSdf = float.PositiveInfinity;

        for (var i = 0; i < count; i++)
        {
            var sdf = hazards[i].SignedDistanceAt(playerXZ, context.NowSec);
            if (float.IsFinite(sdf) && sdf < nearestHazardSdf)
                nearestHazardSdf = sdf;

            if (i >= metaCount || metas[i].ActionId != actionId)
                continue;

            matchingHazardCount++;
            var source = metas[i].Source;
            if (source is HazardSourceKind.Script or HazardSourceKind.Declarative)
            {
                foundScript = true;
                if (float.IsFinite(sdf) && sdf < bestScriptSdf)
                    bestScriptSdf = sdf;
            }
            else
            {
                foundAuto = true;
                if (float.IsFinite(sdf) && sdf < bestAutoSdf)
                    bestAutoSdf = sdf;
            }
        }

        if (foundScript)
            return bestScriptSdf <= 0f ? "script_active_hit_inside" : "script_active_hit_outside";
        if (foundAuto)
            return bestAutoSdf <= 0f ? "auto_active_hit_inside" : "auto_active_hit_outside";
        if (ContainsActionId(context.EngineOwnedActionIds, actionId))
            return "script_owned_not_active";
        return hasCastTelegraph ? "untracked_has_cast" : "untracked_no_cast";
    }

    private List<CombatLogField>? BuildPlayerStatusItems(in CombatFrame frame)
    {
        var statuses = frame.Statuses.Span;
        if (statuses.IsEmpty)
            return null;

        var playerId = frame.Player.ObjectId;
        List<CombatLogField>? items = null;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var s = ref statuses[i];
            if (s.TargetObjectId != playerId)
                continue;

            items ??= new List<CombatLogField>(MaxLoggedPlayerStatuses);
            var fields = new List<CombatLogField>(5)
            {
                CombatLogField.Int("id", s.StatusId),
            };
            var name = _data?.GetStatusName(s.StatusId);
            if (!string.IsNullOrWhiteSpace(name))
                fields.Add(CombatLogField.Str("name", name));
            if (s.RemainingMs is { } remMs)
                fields.Add(CombatLogField.Int("remMs", remMs));
            if (s.Stacks is { } stacks && stacks > 0)
                fields.Add(CombatLogField.Int("stacks", stacks));
            if (s.ExtraParam is { } param && param != 0)
                fields.Add(CombatLogField.Int("param", param));

            items.Add(CombatLogField.ItemObj(fields));
            if (items.Count >= MaxLoggedPlayerStatuses)
                break;
        }

        return items;
    }

    private List<CombatLogField>? BuildCastFields(
        uint actionId,
        string hitKind,
        bool hasLiveSource,
        in EntitySnapshot liveSource,
        bool hasCachedCast,
        in RecentCastEntry cachedCast)
    {
        List<CombatLogField>? fields = null;
        Vector3? castLoc = hasLiveSource && liveSource.CastActionId == actionId && liveSource.CastLocation is { } lc && IsFiniteVec3(lc)
            ? lc
            : (hasCachedCast && cachedCast.HasCastLoc && IsFiniteVec3(cachedCast.CastLoc) ? cachedCast.CastLoc : null);
        if (castLoc is { } cp)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Float("castX", Round3(cp.X)));
            fields.Add(CombatLogField.Float("castY", Round3(cp.Y)));
            fields.Add(CombatLogField.Float("castZ", Round3(cp.Z)));
        }

        float? castRot = hasLiveSource && liveSource.CastActionId == actionId && liveSource.CastRotation is { } lr && float.IsFinite(lr)
            ? lr
            : (hasCachedCast && cachedCast.HasCastRot && float.IsFinite(cachedCast.CastRot) ? cachedCast.CastRot : null);
        if (castRot is { } cr)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Float("castRot", Round3(cr)));
        }

        if (hasCachedCast && cachedCast.CastStartMs > 0L)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Int("castStartMs", cachedCast.CastStartMs));
        }

        long castTotalMs = hasLiveSource && liveSource.CastActionId == actionId && liveSource.CastTotalMs is > 0L and var lt
            ? lt
            : (hasCachedCast ? cachedCast.CastTotalMs : 0L);
        if (castTotalMs > 0L)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Int("castTotalMs", castTotalMs));
        }

        if (hitKind != "status_applied" && actionId != 0u && _data is not null && _data.TryGetActionGeometry(actionId, out var geom))
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Int("castType", geom.CastType));
            fields.Add(CombatLogField.Int("effectRange", geom.EffectRange));
            fields.Add(CombatLogField.Int("xAxis", geom.XAxisModifier));
            fields.Add(CombatLogField.Int("omenId", geom.OmenId));
            fields.Add(CombatLogField.Bool("targetArea", geom.TargetArea));
        }

        return fields;
    }

    private static List<CombatLogField> BuildSolverFields(
        in UnplannedHitContext context,
        Vector2 playerXZ,
        float nearestHazardSdf)
    {
        var fields = new List<CombatLogField>(14)
        {
            CombatLogField.Str("tier", context.SolverTier.ToString()),
            CombatLogField.Bool("needsMove", context.NeedsMove),
        };
        if (float.IsFinite(context.TargetPointXZ.X) && float.IsFinite(context.TargetPointXZ.Y))
        {
            fields.Add(CombatLogField.Float("targetX", Round3(context.TargetPointXZ.X)));
            fields.Add(CombatLogField.Float("targetZ", Round3(context.TargetPointXZ.Y)));
            var dist = Vector2.Distance(playerXZ, context.TargetPointXZ);
            if (float.IsFinite(dist))
                fields.Add(CombatLogField.Float("distToTarget", Round3(dist)));
        }
        if (float.IsFinite(context.SafetyMarginYalms))
            fields.Add(CombatLogField.Float("safetyMargin", Round3(context.SafetyMarginYalms)));
        if (float.IsFinite(nearestHazardSdf))
            fields.Add(CombatLogField.Float("nearestHazardSdf", Round3(nearestHazardSdf)));
        fields.Add(CombatLogField.Bool("controlMovement", context.ControlMovement));
        fields.Add(CombatLogField.Bool("takeoverActive", context.TakeoverActive));
        if (!string.IsNullOrEmpty(context.TakeoverReason))
            fields.Add(CombatLogField.Str("takeoverReason", context.TakeoverReason));
        if (!string.IsNullOrEmpty(context.MovementOwner))
            fields.Add(CombatLogField.Str("movementOwner", context.MovementOwner));
        fields.Add(CombatLogField.Bool("stillnessEnforced", context.StillnessEnforced));
        fields.Add(CombatLogField.Bool("holdCasts", context.HoldCasts));
        return fields;
    }

    /// <summary>构建场地边界的结构化日志字段（<c>trust.context</c> / <c>trust.hit.unplanned</c> 共用）。</summary>
    internal static List<CombatLogField> BuildArenaFields(in ArenaBounds arena)
    {
        var fields = new List<CombatLogField>(7)
        {
            CombatLogField.Str("kind", arena.Kind.ToString()),
        };
        if (!arena.IsUnbounded)
        {
            if (float.IsFinite(arena.Center.X))
                fields.Add(CombatLogField.Float("cx", Round3(arena.Center.X)));
            if (float.IsFinite(arena.Center.Y))
                fields.Add(CombatLogField.Float("cz", Round3(arena.Center.Y)));
            if (float.IsFinite(arena.Param1))
                fields.Add(CombatLogField.Float("p1", Round3(arena.Param1)));
            if (float.IsFinite(arena.Param2))
                fields.Add(CombatLogField.Float("p2", Round3(arena.Param2)));
            if (float.IsFinite(arena.RotationRadians))
                fields.Add(CombatLogField.Float("rot", Round3(arena.RotationRadians)));
            var holeCount = arena.Kind == ArenaBoundsKind.Composite && arena.Holes.Length > 1
                ? arena.Holes.Length - 1
                : 0;
            if (holeCount > 0)
                fields.Add(CombatLogField.Int("holes", holeCount));
        }

        return fields;
    }

    private static List<CombatLogField>? BuildHazardItems(in UnplannedHitContext context, uint actionId, Vector2 playerXZ)
    {
        var hazards = context.ActiveHazards;
        var metas = context.ActiveHazardMeta;
        var count = hazards.Length;
        if (count == 0)
            return null;

        var used = new bool[count];
        var items = new List<CombatLogField>(Math.Min(count, MaxLoggedHazards));

        // 优先挑选与受击 ActionId 匹配的危险原语（按 SDF 升序），其余名额补最近的其他危险。
        for (var pass = 0; pass < 2 && items.Count < MaxLoggedHazards; pass++)
        {
            var matchOnly = pass == 0;
            while (items.Count < MaxLoggedHazards)
            {
                var bestIdx = -1;
                var bestSdf = float.PositiveInfinity;
                for (var i = 0; i < count; i++)
                {
                    if (used[i])
                        continue;

                    var isMatch = i < metas.Length && metas[i].ActionId == actionId;
                    if (matchOnly && !isMatch)
                        continue;

                    var sdf = hazards[i].SignedDistanceAt(playerXZ, context.NowSec);
                    var key = float.IsFinite(sdf) ? sdf : float.MaxValue;
                    if (bestIdx < 0 || key < bestSdf)
                    {
                        bestIdx = i;
                        bestSdf = key;
                    }
                }

                if (bestIdx < 0)
                    break;

                used[bestIdx] = true;
                ref readonly var h = ref hazards[bestIdx];
                var meta = bestIdx < metas.Length ? metas[bestIdx] : default;
                var sdfVal = h.SignedDistanceAt(playerXZ, context.NowSec);
                var fields = new List<CombatLogField>(13)
                {
                    CombatLogField.Int("id", h.Id),
                    CombatLogField.Int("actionId", meta.ActionId),
                    CombatLogField.Int("ruleId", meta.RuleId),
                    CombatLogField.Str("source", meta.Source.ToString()),
                    CombatLogField.Str("kind", h.Kind.ToString()),
                };
                if (float.IsFinite(h.Origin.X))
                    fields.Add(CombatLogField.Float("ox", Round3(h.Origin.X)));
                if (float.IsFinite(h.Origin.Y))
                    fields.Add(CombatLogField.Float("oz", Round3(h.Origin.Y)));
                if (float.IsFinite(h.FacingRadians))
                    fields.Add(CombatLogField.Float("rot", Round3(h.FacingRadians)));
                if (float.IsFinite(h.Param1))
                    fields.Add(CombatLogField.Float("p1", Round3(h.Param1)));
                if (float.IsFinite(h.Param2))
                    fields.Add(CombatLogField.Float("p2", Round3(h.Param2)));
                if (float.IsFinite(h.Param3))
                    fields.Add(CombatLogField.Float("p3", Round3(h.Param3)));
                var remSec = h.EndSec - context.NowSec;
                if (float.IsFinite(remSec))
                    fields.Add(CombatLogField.Float("remSec", Round3(MathF.Max(0f, remSec))));
                if (float.IsFinite(sdfVal))
                    fields.Add(CombatLogField.Float("sdf", Round3(sdfVal)));

                items.Add(CombatLogField.ItemObj(fields));
            }
        }

        return items;
    }

    private void RecordObservedCast(in EntitySnapshot entity, uint actionId, long observedAtMs)
    {
        var idx = FindOrAllocateCastSlot(entity.ObjectId, actionId);
        ref var entry = ref _recentCasts[idx];
        entry.SourceEntityId = entity.ObjectId;
        entry.ActionId = actionId;
        if (entity.DataId > 0u)
            entry.SourceDataId = entity.DataId;
        if (entity.BattleNpcNameId is > 0u and var bnpcNameId)
            entry.SourceBnpcNameId = bnpcNameId;
        if (entity.PositionYalms is { } pos && IsFiniteVec3(pos))
        {
            entry.HasSourcePos = true;
            entry.SourcePos = pos;
        }
        if (entity.FacingRadians is { } rot && float.IsFinite(rot))
        {
            entry.HasSourceRot = true;
            entry.SourceRot = rot;
        }
        if (entity.HitboxRadiusYalms is { } hitbox && float.IsFinite(hitbox))
        {
            entry.HasSourceHitbox = true;
            entry.SourceHitbox = hitbox;
        }
        if (entity.CastActionId == actionId)
        {
            if (entity.CastLocation is { } castLoc && IsFiniteVec3(castLoc))
            {
                entry.HasCastLoc = true;
                entry.CastLoc = castLoc;
            }
            if (entity.CastRotation is { } castRot && float.IsFinite(castRot))
            {
                entry.HasCastRot = true;
                entry.CastRot = castRot;
            }
            if (entity.CastTotalMs is > 0L and var totalMs)
                entry.CastTotalMs = totalMs;
        }
        if (observedAtMs > 0L && entry.CastStartMs == 0L)
            entry.CastStartMs = observedAtMs;
    }

    private void RecordObservedCastFromEvent(in CombatFrame frame, ulong sourceEntityId, uint actionId, long observedAtMs)
    {
        if (TryFindEntity(in frame, sourceEntityId, out var entity))
        {
            RecordObservedCast(in entity, actionId, observedAtMs);
            return;
        }

        var idx = FindOrAllocateCastSlot(sourceEntityId, actionId);
        ref var entry = ref _recentCasts[idx];
        entry.SourceEntityId = sourceEntityId;
        entry.ActionId = actionId;
        if (observedAtMs > 0L)
            entry.CastStartMs = observedAtMs;
    }

    private int FindOrAllocateCastSlot(ulong sourceEntityId, uint actionId)
    {
        for (var i = 0; i < _recentCastCount; i++)
        {
            if (_recentCasts[i].SourceEntityId == sourceEntityId && _recentCasts[i].ActionId == actionId)
                return i;
        }

        var idx = _recentCastWriteIndex;
        _recentCasts[idx] = default;
        _recentCastWriteIndex = (_recentCastWriteIndex + 1) % RecentCastCapacity;
        if (_recentCastCount < RecentCastCapacity)
            _recentCastCount++;
        return idx;
    }

    private bool HasObservedCast(ulong sourceEntityId, uint actionId)
        => TryGetObservedCast(sourceEntityId, actionId, out _);

    private bool TryGetObservedCast(ulong sourceEntityId, uint actionId, out RecentCastEntry entry)
    {
        if (actionId == 0u)
        {
            entry = default;
            return false;
        }

        for (var i = 0; i < _recentCastCount; i++)
        {
            if (_recentCasts[i].ActionId == actionId
                && (_recentCasts[i].SourceEntityId == sourceEntityId || sourceEntityId == 0UL))
            {
                entry = _recentCasts[i];
                return true;
            }
        }

        entry = default;
        return false;
    }

    private static bool TryFindEntity(in CombatFrame frame, ulong objectId, out EntitySnapshot entity)
    {
        if (objectId != 0UL)
        {
            var entities = frame.Entities.Span;
            for (var i = 0; i < entities.Length; i++)
            {
                if (entities[i].ObjectId == objectId)
                {
                    entity = entities[i];
                    return true;
                }
            }
        }

        entity = default;
        return false;
    }

    private static bool ContainsActionId(ReadOnlySpan<uint> actionIds, uint actionId)
    {
        if (actionId == 0u)
            return false;

        for (var i = 0; i < actionIds.Length; i++)
        {
            if (actionIds[i] == actionId)
                return true;
        }

        return false;
    }

    private static bool IsFiniteVec3(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static double Round3(float v) => Math.Round(v, 3);

    private bool IsBasicAutoAttack(uint actionId)
    {
        // FFXIV 通用物理/魔法自动攻击 ID（与具体首领无关）。
        if (actionId is 7u or 8u or 870u or 871u or 872u or 873u)
            return true;

        if (_data is not null && actionId != 0u && _data.TryGetActionGeometry(actionId, out var geom))
            return geom.CastType == 1 && !geom.TargetArea && geom.OmenId == 0 && geom.EffectRange <= 3;

        return false;
    }

    private static bool IsPartyOrFriendlyOwnedEntity(ulong objectId, in CombatFrame frame)
    {
        if (objectId == 0UL)
            return false;
        if (objectId == frame.Player.ObjectId || IsPartyEntity(objectId, in frame))
            return true;
        if (TryFindEntity(in frame, objectId, out var src))
        {
            if (src.Category == CombatEntityCategory.PartyMember)
                return true;
            if (src.OwnerObjectId is > 0UL and var ownerId
                && (ownerId == frame.Player.ObjectId || IsPartyEntity(ownerId, in frame)))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsBeneficialStatus(uint statusId) =>
        _data is not null && statusId != 0u && _data.GetStatusCategory(statusId) == 1;

    private static bool IsPartyEntity(ulong objectId, in CombatFrame frame)
    {
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }
        return false;
    }

    private bool TryAdvanceSourceSeq(ushort ordinal, ulong sequence)
    {
        var freeIndex = -1;
        for (var i = 0; i < _sourceSeqs.Length; i++)
        {
            if (_sourceSeqs[i].Used)
            {
                if (_sourceSeqs[i].Ordinal == ordinal)
                {
                    if (sequence != 0 && sequence <= _sourceSeqs[i].LastSeq)
                        return false;
                    if (sequence > _sourceSeqs[i].LastSeq)
                        _sourceSeqs[i].LastSeq = sequence;
                    return true;
                }
            }
            else if (freeIndex < 0)
            {
                freeIndex = i;
            }
        }

        if (freeIndex >= 0)
        {
            _sourceSeqs[freeIndex] = new SourceSeqEntry
            {
                Ordinal = ordinal,
                LastSeq = sequence,
                Used = true
            };
        }

        return true;
    }
}
