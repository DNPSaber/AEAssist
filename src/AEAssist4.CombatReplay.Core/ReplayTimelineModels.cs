using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>统一回放时间线的输入来源类型。</summary>
public enum ReplayInputSourceKind : byte
{
    /// <summary>来自 FFLogs 缓存 JSON（及可选增补文件）。</summary>
    FflogsBundle = 0,

    /// <summary>来自本地或回放导出的 <c>combat-log-v1</c> JSONL。</summary>
    CombatLogV1 = 1,
}

/// <summary>回放实体角色类别。</summary>
public enum ReplayEntityKind : byte
{
    /// <summary>小队玩家。</summary>
    Player = 0,

    /// <summary>主要 Boss。</summary>
    Boss = 1,

    /// <summary>不可选中辅助施法实体。</summary>
    Helper = 2,

    /// <summary>场地事件物件（如拘束器、塔、地面装置）。</summary>
    EventObj = 3,
}

/// <summary>统一时间线事件类型。</summary>
public enum ReplayTimelineEventKind : byte
{
    /// <summary>开始读条。</summary>
    CastStarted = 0,

    /// <summary>动作结算。</summary>
    ActionEffect = 1,

    /// <summary>获得状态。</summary>
    StatusApplied = 2,

    /// <summary>失去状态。</summary>
    StatusRemoved = 3,

    /// <summary>头顶标记。</summary>
    Headmarker = 4,

    /// <summary>实体连线。</summary>
    Tether = 5,

    /// <summary>NPC 台词。</summary>
    NpcYell = 6,

    /// <summary>场地 MapEffect 状态切换。</summary>
    MapEffect = 7,

    /// <summary>场地物件或实体生成。</summary>
    EventObjSpawn = 8,

    /// <summary>场地物件或实体销毁。</summary>
    EventObjDespawn = 9,

    /// <summary>动作时间轴播发（PlayActionTimeline）。</summary>
    PlayActionTimeline = 10,

    /// <summary>天气切换。</summary>
    WeatherChanged = 11,

    /// <summary>可选中状态变更。</summary>
    TargetabilityChanged = 12,

    /// <summary>伤害结算记录。</summary>
    Damage = 13,

    /// <summary>实体阵亡。</summary>
    Death = 14,

    /// <summary>实体连线断开。</summary>
    TetherBroken = 15,

    /// <summary>读条完成。</summary>
    CastFinished = 16,

    /// <summary>读条取消或被打断。</summary>
    CastCancelled = 17,

    /// <summary>场地物件状态变更（EventObjectState / EState）。</summary>
    EventObjectState = 18,

    /// <summary>场地物件动画（EventObjectAnimation / EAnim）。</summary>
    EventObjectAnimation = 19,

    /// <summary>事件特效（EventVfx）。</summary>
    EventVfx = 20,

    /// <summary>副本导演状态更新（DirectorUpdate）。</summary>
    DirectorUpdate = 21,

    /// <summary>旧版场地 MapEffect 切换（LegacyMapEffect）。</summary>
    LegacyMapEffect = 22,
}

/// <summary>单个实体在某一时刻的位置与朝向采样点。</summary>
public readonly record struct ReplayActorWaypoint(
    long AtMs,
    float X,
    float Z,
    float FacingRad,
    bool IsTargetable = true,
    long? CurrentHp = null,
    uint RenderFlags = 0u,
    uint BattleNpcNameId = 0u);

/// <summary>统一时间线中的单个实体轨道（支持线性插值）。</summary>
public sealed class ReplayActorTrack
{
    /// <summary>原始日志中的 Actor ID。</summary>
    public long ActorId { get; init; }

    /// <summary>映射至模拟世界的唯一 ObjectId。</summary>
    public ulong ObjectId { get; init; }

    /// <summary>游戏内 DataId（玩家为 0）。</summary>
    public uint DataId { get; init; }

    /// <summary>游戏内渲染标志位（<c>RenderFlags</c>，默认 0）。</summary>
    public uint RenderFlags { get; init; }

    /// <summary>游戏内 BattleNpcNameId（默认 0）。</summary>
    public uint BattleNpcNameId { get; init; }

    /// <summary>实体名称（ASCII）。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>实体类别。</summary>
    public ReplayEntityKind Kind { get; init; }

    /// <summary>玩家职业 ID（非玩家为默认值 0）。</summary>
    public JobId JobId { get; init; }

    /// <summary>玩家职能角色。</summary>
    public JobRole Role { get; init; } = JobRole.None;

    /// <summary>小队位置（非玩家为 None）。</summary>
    public PartyPosition PartyPosition { get; init; } = PartyPosition.None;

    /// <summary>目标圈半径（yalms）。</summary>
    public float HitboxRadiusYalms { get; init; } = 0.5f;

    /// <summary>最大血量。</summary>
    public uint MaxHp { get; init; } = 100_000u;

    /// <summary>Explicit combat-log maximum, excluding simulation defaults.</summary>
    public uint? RecordedMaxHp { get; init; }

    /// <summary>初始可选中状态。</summary>
    public bool InitialTargetable { get; init; } = true;

    /// <summary>是否为仅承受敌方伤害或接受玩家治疗/增益的友好剧情 NPC（排除出敌对优先转火目标）。</summary>
    public bool IsFriendlyNpc { get; init; }

    /// <summary>实体出现时刻（相对开战毫秒）。</summary>
    public long SpawnAtMs { get; init; }

    /// <summary>是否在开战时刻已被显式声明为在场（augment initialEntities / 日志开战快照）。</summary>
    public bool PresentAtStart { get; init; }

    /// <summary>实体销毁时刻（相对开战毫秒，null 表示持续至战斗结束）。</summary>
    public long? DespawnAtMs { get; init; }

    /// <summary>日志记录的自然阵亡时刻（相对开战毫秒，null 表示未阵亡）。</summary>
    public long? DeathAtMs { get; init; }

    /// <summary>按时间升序排列的位置采样轨道。</summary>
    public IReadOnlyList<ReplayActorWaypoint> Waypoints { get; init; } = [];

    public bool IsHostile() => (Kind is ReplayEntityKind.Boss or ReplayEntityKind.Helper) && !IsFriendlyNpc;

    /// <summary>判断该实体在时刻 <paramref name="atMs"/> 是否处于存活并已刷新状态。</summary>
    public bool IsPresentAt(long atMs) =>
        atMs >= SpawnAtMs && (!DespawnAtMs.HasValue || atMs < DespawnAtMs.Value);

    /// <summary>按线性插值采样实体在 <paramref name="atMs"/> 时刻的平面坐标与朝向。</summary>
    public void SamplePoseAt(long atMs, out Vector2 posXZ, out float facingRad, out bool isMoving, out bool isTargetable)
    {
        if (Waypoints.Count == 0)
        {
            posXZ = Vector2.Zero;
            facingRad = 0f;
            isMoving = false;
            isTargetable = InitialTargetable;
            return;
        }

        if (atMs <= Waypoints[0].AtMs || Waypoints.Count == 1)
        {
            var first = Waypoints[0];
            posXZ = new Vector2(FiniteOrZero(first.X), FiniteOrZero(first.Z));
            facingRad = FiniteOrZero(first.FacingRad);
            isMoving = false;
            isTargetable = first.IsTargetable;
            return;
        }

        var last = Waypoints[^1];
        if (atMs >= last.AtMs)
        {
            posXZ = new Vector2(FiniteOrZero(last.X), FiniteOrZero(last.Z));
            facingRad = FiniteOrZero(last.FacingRad);
            isMoving = false;
            isTargetable = last.IsTargetable;
            return;
        }

        var lo = 0;
        var hi = Waypoints.Count - 1;
        while (lo + 1 < hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (Waypoints[mid].AtMs <= atMs)
                lo = mid;
            else
                hi = mid;
        }

        var a = Waypoints[lo];
        var b = Waypoints[hi];
        var span = Math.Max(1.0, (double)b.AtMs - a.AtMs);
        var t = (float)Math.Clamp(((double)atMs - a.AtMs) / span, 0.0, 1.0);
        var ax = new Vector2(FiniteOrZero(a.X), FiniteOrZero(a.Z));
        var bx = new Vector2(FiniteOrZero(b.X), FiniteOrZero(b.Z));
        posXZ = Vector2.Lerp(ax, bx, t);
        var delta = bx - ax;
        isMoving = delta.LengthSquared() > 0.0025f;
        facingRad = isMoving ? MathF.Atan2(delta.X, delta.Y) : FiniteOrZero(a.FacingRad);
        isTargetable = a.IsTargetable;
    }

    private static float FiniteOrZero(float value) => float.IsFinite(value) ? value : 0f;
}

/// <summary>Recorded cast geometry for visual playback only.</summary>
public sealed record ReplayCastGeometry(
    uint ActionId,
    string Shape,
    float X,
    float Z,
    float Param1,
    float Param2,
    float FacingRad,
    long ExpiresAtMs,
    long SourceActorId = 0L);

/// <summary>统一时间线中的单条离散事件。</summary>
public sealed record ReplayTimelineEvent
{
    /// <summary>稳定事件序号。</summary>
    public int Sequence { get; init; }

    /// <summary>事件发生时刻（相对开战毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>事件类别。</summary>
    public ReplayTimelineEventKind Kind { get; init; }

    /// <summary>来源 Actor ID。</summary>
    public long SourceActorId { get; init; }

    /// <summary>目标 Actor ID（可选）。</summary>
    public long? TargetActorId { get; init; }

    /// <summary>来源实体 DataId。</summary>
    public uint SourceDataId { get; init; }

    /// <summary>动作 ID / 状态 ID / 头标 ID / 连线 ID / 台词 ID。</summary>
    public uint ActionId { get; init; }

    /// <summary>附加数值（层数 / 天气 ID / 可选中开关等）。</summary>
    public uint AuxValue { get; init; }

    /// <summary>状态附加参数（如 Status.Param，用于方向或点名子状态）。</summary>
    public ushort ExtraParam { get; init; }

    /// <summary>事件效果 X 坐标（可选）。</summary>
    public float? X { get; init; }

    /// <summary>事件效果 Z 坐标（可选）。</summary>
    public float? Z { get; init; }

    /// <summary>事件朝向（弧度，可选）。</summary>
    public float? FacingRad { get; init; }

    /// <summary>读条总时长（毫秒，可选）。</summary>
    public long? CastDurationMs { get; init; }

    /// <summary>Optional recorded geometry, independent of combat adjudication.</summary>
    public ReplayCastGeometry? CastGeometry { get; init; }

    /// <summary>状态持续时长（毫秒，可选）。</summary>
    public long? DurationMs { get; init; }

    /// <summary>MapEffect 索引。</summary>
    public byte MapEffectIndex { get; init; }

    /// <summary>MapEffect 状态。</summary>
    public uint MapEffectState { get; init; }

    /// <summary>是否明确标记为不可规避。</summary>
    public bool IsUnavoidable { get; init; }

    /// <summary>伤害量（Damage 事件有效）。</summary>
    public long Amount { get; init; }

    /// <summary>来源当前血量（日志提供时随事件携带，供离线阶段血量触发消费）。</summary>
    public long? SourceHp { get; init; }

    /// <summary>来源最大血量（日志提供时随事件携带）。</summary>
    public long? SourceMaxHp { get; init; }

    /// <summary>目标当前血量（日志提供时随事件携带）。</summary>
    public long? TargetHp { get; init; }

    /// <summary>目标最大血量（日志提供时随事件携带）。</summary>
    public long? TargetMaxHp { get; init; }

    /// <summary>事件名称或标签（ASCII）。</summary>
    public string? Label { get; init; }
}

/// <summary>真机 <c>combat-log-v1</c> 中记录的单条实况决策事件（走位计划、站位槽分配/重绑定、阶段迁移与未规划受击）。</summary>
public sealed record ReplayRecordedLiveDecision(
    long ElapsedMs,
    string EventKind,
    float? TargetX,
    float? TargetZ,
    int? SlotIndex,
    string? PhaseName,
    uint? ActionId,
    string? Reason);

/// <summary>统一的战斗回放时间线中间表示（同时承接 FFLogs 缓存与 <c>combat-log-v1</c> JSONL）。</summary>
public sealed class ReplayFightTimeline
{
    /// <summary>输入来源类型。</summary>
    public ReplayInputSourceKind SourceKind { get; init; }

    /// <summary>战斗唯一标识（如 <c>REPORT_1</c>）。</summary>
    public string FightKey { get; init; } = string.Empty;

    /// <summary>FFLogs 报告代码（combat-log 输入时可为空或日志文件名）。</summary>
    public string ReportCode { get; init; } = string.Empty;

    /// <summary>战斗编号。</summary>
    public int FightId { get; init; }

    /// <summary>FFLogs EncounterId。</summary>
    public int EncounterId { get; init; }

    /// <summary>游戏区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>可选机制模块键名提示。</summary>
    public string? ModuleKeyHint { get; init; }

    /// <summary>副本名称（ASCII）。</summary>
    public string? DutyName { get; init; }

    /// <summary>整场回放持续时长（毫秒）。</summary>
    public long DurationMs { get; init; }

    /// <summary>初始天气 ID。</summary>
    public byte InitialWeatherId { get; init; } = 1;

    /// <summary>全部参战实体与场地物件轨道。</summary>
    public IReadOnlyList<ReplayActorTrack> Actors { get; init; } = [];

    /// <summary>按时间升序排列的离散事件流。</summary>
    public IReadOnlyList<ReplayTimelineEvent> Events { get; init; } = [];

    /// <summary>按技能 ID 索引的显式受击几何规则。</summary>
    public IReadOnlyDictionary<uint, ReplayActionHitRule> HitRules { get; init; } =
        new Dictionary<uint, ReplayActionHitRule>();

    /// <summary>真机 <c>combat-log-v1</c> 中记录的实况决策事件流（<c>trust.*</c>）。</summary>
    public IReadOnlyList<ReplayRecordedLiveDecision> RecordedLiveDecisions { get; init; } = [];

    /// <summary>Phase boundaries measured from pull, excluding the initial phase.</summary>
    public IReadOnlyList<long> RecordedPhaseStartMs { get; init; } = [];

    public IEnumerable<ReplayTimelineEvent> HostileEvents()
    {
        var known = Actors.ToDictionary(a => a.ActorId, a => a.IsHostile());
        return Events.Where(e => known.GetValueOrDefault(e.SourceActorId, e.SourceDataId != 0));
    }

    public IReadOnlyList<ReplayCastWindow> BuildHostileCastTrack()
    {
        var casts = new List<ReplayCastWindow>();
        var pending = new Dictionary<(long, uint), int>();
        foreach (var e in HostileEvents().OrderBy(e => e.AtMs).ThenBy(e => e.Sequence))
        {
            if (e.Kind is not (ReplayTimelineEventKind.CastStarted or ReplayTimelineEventKind.CastCancelled
                or ReplayTimelineEventKind.CastFinished or ReplayTimelineEventKind.ActionEffect))
                continue;

            var key = (e.SourceActorId, e.ActionId);
            if (pending.Remove(key, out var index))
            {
                var cast = casts[index];
                casts[index] = cast with { EndMs = Math.Min(e.AtMs, cast.EndMs) };
            }

            if (e.Kind != ReplayTimelineEventKind.CastStarted)
                continue;
            var end = e.CastGeometry?.ExpiresAtMs ?? e.AtMs + Math.Clamp(e.CastDurationMs ?? 0L, 1L, 120_000L);
            if (end <= e.AtMs)
                continue;
            pending[key] = casts.Count;
            casts.Add(new ReplayCastWindow(e, end));
        }
        return casts;
    }
}

/// <summary>A hostile cast with its observed or predicted end time.</summary>
public readonly record struct ReplayCastWindow(ReplayTimelineEvent Event, long EndMs);
