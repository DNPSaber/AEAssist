using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 预分配零分配实体状态跟踪器与事件派发器（容量 256，状态容量 512 防满编 8 人截断，
/// 减去首帧基准时间戳以消除长会话 float32 精度衰减）。
/// </summary>
public sealed class EncounterWorldTracker
{
    /// <summary>单帧最大追踪实体数。</summary>
    public const int MaxTrackedEntities = 256;

    /// <summary>单帧最大小队成员数。</summary>
    public const int MaxPartyMembers = 8;

    /// <summary>单帧最大状态效果数（512，防止满编 8 人高难团本状态截断）。</summary>
    public const int MaxStatuses = 512;

    /// <summary>会话内最大活跃连线追踪数。</summary>
    public const int MaxActiveTethers = 32;

    private struct ActiveTetherSlot
    {
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public uint TetherId;
        public float CreatedAtSec;
    }

    private struct TrackedSlot
    {
        public ulong EntityId;
        public uint LastSeenGeneration;
        public EncounterActor Actor;
        public bool HasDispatchedCast;
        public uint DispatchedCastActionId;
        public uint SynthesizedAt;
    }

    private struct DispatchedCastKey
    {
        public ulong EntityId;
        public uint ActionId;
    }

    private struct TrackedStatusSlot
    {
        public ulong TargetEntityId;
        public uint StatusId;
        public ulong SourceEntityId;
        public ushort ExtraParam;
        public byte Stacks;
        public uint LastSeenGeneration;
    }

    private struct DispatchedStatusKey
    {
        public ulong TargetEntityId;
        public uint StatusId;
    }

    private readonly TrackedSlot[] _tracked = new TrackedSlot[MaxTrackedEntities];
    private readonly TrackedStatusSlot[] _trackedStatuses = new TrackedStatusSlot[MaxStatuses];
    private readonly ActiveTetherSlot[] _activeTethers = new ActiveTetherSlot[MaxActiveTethers];
    private readonly DispatchedStatusKey[] _dispatchedStatusGains = new DispatchedStatusKey[64];
    private readonly DispatchedCastKey[] _dispatchedCastEvents = new DispatchedCastKey[64];
    private readonly int[] _pendingCastSynthesisIndices = new int[64];
    private readonly EncounterActor[] _actorsScratch = new EncounterActor[MaxTrackedEntities];
    private readonly EncounterActor[] _partyScratch = new EncounterActor[MaxPartyMembers];
    private readonly EncounterStatus[] _statusesScratch = new EncounterStatus[MaxStatuses];
    private readonly EncounterRunState _fallbackRunState = new();
    private readonly PartyPositionResolver _partyPositionResolver;
    private LiveWaymarkBuffer8 _liveWaymarks;
    private TargetSignBuffer17 _targetSigns;

    private PartyRosterSnapshot _lastPartyRoster;
    private int _trackedCount;
    private int _trackedStatusCount;
    private int _activeTetherCount;
    private int _dispatchedStatusGainCount;
    private int _dispatchedCastEventCount;
    private int _pendingCastSynthesisCount;
    private int _lastActorCount;
    private int _lastPartyCount;
    private int _lastStatusCount;
    private uint _generation;
    private long _sessionOriginMs;
    private bool _hasSessionOrigin;
    private float _lastFrameSec;
    private bool _hasLastFrame;
    private uint _lastTerritoryId;
    private bool _hasLastTerritory;

    /// <summary>构造实体状态跟踪器。</summary>
    public EncounterWorldTracker(PartyPositionResolver? partyPositionResolver = null)
    {
        _partyPositionResolver = partyPositionResolver ?? new PartyPositionResolver();
    }

    /// <summary>最近一帧的 8 人确定性站位名册。</summary>
    public PartyRosterSnapshot LastPartyRoster => _lastPartyRoster;
    /// <summary>当前追踪的实体槽位数。</summary>
    public int TrackedCount => _trackedCount;
    /// <summary>当前活跃连线表条目数。</summary>
    public int ActiveTetherCount => _activeTetherCount;
    /// <summary>最近一帧状态缓冲是否发生截断。</summary>
    public bool LastStatusOverflowed { get; private set; }
    /// <summary>最近一帧实体缓冲是否发生截断。</summary>
    public bool LastEntityOverflowed { get; private set; }
    /// <summary>会话首帧基准毫秒时间戳（0 表示尚未初始化）。</summary>
    public long SessionOriginMs => _sessionOriginMs;
    /// <summary>最近一帧场内实体切片。</summary>
    public ReadOnlySpan<EncounterActor> LastActors => _actorsScratch.AsSpan(0, _lastActorCount);
    /// <summary>最近一帧小队成员切片。</summary>
    public ReadOnlySpan<EncounterActor> LastParty => _partyScratch.AsSpan(0, _lastPartyCount);
    /// <summary>当前缓存的 8 槽场地实时标点快照（零堆分配）。</summary>
    public LiveWaymarkBuffer8 LiveWaymarks => _liveWaymarks;
    /// <summary>当前缓存的 17 槽目标头顶标记快照（零堆分配）。</summary>
    public TargetSignBuffer17 TargetSigns => _targetSigns;

    /// <summary>设置指定槽位（0..7）的实时场地标点。</summary>
    public void SetWaymark(int slot, Vector3 positionYalms, bool isActive = true)
    {
        if ((uint)slot >= EncounterWorldView.WaymarkSlotCount)
            return;
        _liveWaymarks[slot] = new LiveWaymarkEntry { PositionYalms = positionYalms, IsActive = isActive };
    }

    /// <summary>清除指定槽位（0..7）的实时场地标点。</summary>
    public void ClearWaymark(int slot)
    {
        if ((uint)slot >= EncounterWorldView.WaymarkSlotCount)
            return;
        _liveWaymarks[slot] = default;
    }

    /// <summary>清空全部 8 槽场地实时标点。</summary>
    public void ClearWaymarks() => _liveWaymarks = default;

    /// <summary>设置指定目标头顶标记槽位（0..16）当前绑定的对象 ID。</summary>
    public void SetTargetSign(int signIndex, ulong objectId)
    {
        if ((uint)signIndex >= EncounterWorldView.TargetSignSlotCount)
            return;
        _targetSigns[signIndex] = objectId;
    }

    /// <summary>清除指定目标头顶标记槽位（0..16）。</summary>
    public void ClearTargetSign(int signIndex) => SetTargetSign(signIndex, 0UL);

    /// <summary>清空全部 17 槽目标头顶标记。</summary>
    public void ClearTargetSigns() => _targetSigns = default;

    /// <summary>清空全部追踪表、时间基准与缓冲。</summary>
    public void Reset()
    {
        Array.Clear(_tracked, 0, _trackedCount);
        _trackedCount = 0;
        Array.Clear(_trackedStatuses, 0, _trackedStatusCount);
        _trackedStatusCount = 0;
        Array.Clear(_activeTethers, 0, _activeTetherCount);
        _activeTetherCount = 0;
        _dispatchedStatusGainCount = 0;
        _dispatchedCastEventCount = 0;
        _pendingCastSynthesisCount = 0;
        _lastActorCount = 0;
        _lastPartyCount = 0;
        _lastStatusCount = 0;
        _generation = 0u;
        _sessionOriginMs = 0L;
        _hasSessionOrigin = false;
        _lastFrameSec = 0f;
        _hasLastFrame = false;
        _lastTerritoryId = 0u;
        _hasLastTerritory = false;
        LastStatusOverflowed = false;
        _lastPartyRoster = default;
        _liveWaymarks = default;
        _targetSigns = default;
        _fallbackRunState.ResetRun();
    }

    /// <summary>处理单帧战斗快照并组装零分配 <see cref="EncounterWorldView"/>。</summary>
    public EncounterWorldView ProcessFrame(
        in CombatFrame frame,
        EncounterModule? activeModule,
        uint primaryBossDataId = 0u,
        PartyPositionOverrideTable? partyOverrides = null,
        bool isAntiKnockbackPlanned = false)
    {
        var territoryId = frame.Header.TerritoryId;
        if (_hasLastTerritory && territoryId != _lastTerritoryId)
        {
            Array.Clear(_activeTethers, 0, _activeTetherCount);
            _activeTetherCount = 0;
        }
        _lastTerritoryId = territoryId;
        _hasLastTerritory = true;

        var sampledMs = frame.Header.SampledAtMs;
        if (!_hasSessionOrigin)
        {
            _sessionOriginMs = sampledMs;
            _hasSessionOrigin = true;
        }

        var nowSec = MathF.Max(0f, (sampledMs - _sessionOriginMs) * 0.001f);
        var deltaSec = _hasLastFrame ? Math.Clamp(nowSec - _lastFrameSec, 0f, 1.0f) : 0f;
        _lastFrameSec = nowSec;
        _hasLastFrame = true;
        if (++_generation == 0u)
            _generation = 1u;

        var roster = _partyPositionResolver.Resolve(in frame, partyOverrides);
        _lastPartyRoster = roster;

        var playerSnap = frame.Player;
        var selfId = playerSnap.ObjectId;
        var playerActor = EncounterActor.FromPlayer(in playerSnap, partySlot: 0);
        if (roster.SelfPosition != PartyPosition.None && playerActor.PartyPosition != roster.SelfPosition)
            playerActor = playerActor with { PartyPosition = roster.SelfPosition };

        var partyCount = BuildPartySlice(in frame, in playerActor, in roster, selfId, out var playerSlot);
        if (playerSlot >= 0)
            playerActor = playerActor with { PartySlot = playerSlot };
        _lastPartyCount = partyCount;
        activeModule?.SetLocalPlayerEntityId(playerActor.EntityId);

        var statuses = frame.Statuses.Span;
        LastStatusOverflowed = statuses.Length > MaxStatuses;
        var statusCount = Math.Min(statuses.Length, MaxStatuses);
        for (var i = 0; i < statusCount; i++)
            _statusesScratch[i] = EncounterStatus.FromSnapshot(in statuses[i]);
        _lastStatusCount = statusCount;

        var entities = frame.Entities.Span;
        LastEntityOverflowed = entities.Length > MaxTrackedEntities;
        var targetId = frame.CurrentTarget.ObjectId ?? frame.Player.CurrentTargetObjectId ?? 0UL;
        var actorCount = 0;
        var hasPrimaryBoss = false;
        var primaryBossScore = 0;
        EncounterActor primaryBoss = default;
        var markId = (activeModule as HuntEncounterModule)?.ObjectId ?? 0;
        _dispatchedCastEventCount = 0;
        _pendingCastSynthesisCount = 0;

        for (var i = 0; i < entities.Length && actorCount < MaxTrackedEntities; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == 0UL && (entity.ObjectKind != EntityObjectKind.EventObj || entity.DataId == 0u))
                continue;

            ResolvePartyMeta(entity.ObjectId, partyCount, out var pSlot, out var pPos, out var isBuddy);
            var actor = new EncounterActor(in entity, partySlot: pSlot, partyPosition: pPos, isNpcBuddy: isBuddy);
            if (selfId != 0UL && actor.EntityId == selfId)
                actor = actor with { IsLocalPlayer = true };
            var actorIndex = actorCount;
            _actorsScratch[actorCount++] = actor;

            var bossScore = 0;
            if (markId != 0)
                bossScore = actor.EntityId == markId && !actor.IsDead ? 3 : 0;
            else if (primaryBossDataId != 0u && actor.DataId == primaryBossDataId && !actor.IsDead)
                bossScore = 3;
            else if (entity.IsBoss == true && !actor.IsDead)
                bossScore = 2;
            else if (targetId != 0UL && actor.EntityId == targetId && actor.IsHostile && !actor.IsDead)
                bossScore = 1;

            if (bossScore > primaryBossScore)
            {
                primaryBossScore = bossScore;
                primaryBoss = actor;
                hasPrimaryBoss = true;
            }

            if (actor.EntityId is not 0UL and not 0xE0000000UL)
                DiffAndTrackEntity(in actor, actorIndex, activeModule, nowSec);
        }
        _lastActorCount = actorCount;

        SweepDestroyedEntities(activeModule, nowSec);

        _dispatchedStatusGainCount = 0;
        if (activeModule is not null)
        {
            var eventsSpan = frame.Events.Events.Span;
            var joiningHunt = markId != 0 && hasPrimaryBoss && _generation <= 2;
            if (joiningHunt && _generation == 1)
                RestoreHuntStatuses(activeModule, in primaryBoss, in playerActor, eventsSpan, statusCount, nowSec);
            for (var i = 0; i < eventsSpan.Length; i++)
            {
                ref readonly var ev = ref eventsSpan[i];
                if (joiningHunt && ev.Kind == CombatEventKind.StatusApplied
                    && IsRestoredHuntStatus(in ev, markId, selfId, eventsSpan[..i]))
                    continue;
                DispatchCombatEvent(in ev, activeModule, in playerActor, actorCount, partyCount, statusCount, nowSec);
            }

            SynthesizePendingMidCasts(activeModule, nowSec);
        }

        // 检测已存在状态的原位 ExtraParam 变更（如海德林 2273 在 0x1B5/0x1B4 间切换，上游仅按 byte 叠层递增发 StatusApplied 会漏报）。
        DiffTrackedStatuses(activeModule, in playerActor, actorCount, partyCount, statusCount, nowSec);

        return new EncounterWorldView
        {
            NowSec = nowSec,
            DeltaSec = deltaSec,
            TerritoryId = frame.Header.TerritoryId,
            PhaseId = activeModule?.CurrentPhaseId ?? string.Empty,
            PhaseElapsedSec = activeModule?.StateMachine.GetPhaseElapsedSec(nowSec) ?? 0f,
            Player = playerActor,
            PlayerSlot = playerSlot,
            PrimaryBoss = primaryBoss,
            HasPrimaryBoss = hasPrimaryBoss,
            Party = _partyScratch.AsSpan(0, partyCount),
            Actors = _actorsScratch.AsSpan(0, actorCount),
            Statuses = _statusesScratch.AsSpan(0, statusCount),
            Arena = activeModule?.CurrentBounds ?? ArenaBoundsSpec.Unbounded(),
            RunState = activeModule?.RunState ?? _fallbackRunState,
            FieldWaymarks = _liveWaymarks,
            TargetSigns = _targetSigns,
            IsAntiKnockbackPlanned = isAntiKnockbackPlanned
        };
    }

    private float ToRelativeSec(long observedAtMs, float fallbackSec) =>
        observedAtMs > 0L && _hasSessionOrigin
            ? MathF.Max(0f, (observedAtMs - _sessionOriginMs) * 0.001f)
            : fallbackSec;

    private int BuildPartySlice(in CombatFrame frame, in EncounterActor playerActor, in PartyRosterSnapshot roster, ulong selfId, out int playerSlot)
    {
        var count = 0;
        playerSlot = -1;
        var partySpan = frame.Party.Span;
        int tankSeen = 0, healerSeen = 0, meleeSeen = 0;

        for (var i = 0; i < partySpan.Length && count < MaxPartyMembers; i++)
        {
            ref readonly var member = ref partySpan[i];
            if (member.ObjectId == 0UL)
                continue;

            if (member.ObjectId == selfId)
            {
                playerSlot = count;
                _partyScratch[count] = playerActor with { PartySlot = count };
                count++;
                continue;
            }

            var pos = roster.GetPosition(member.ObjectId);
            if (pos == PartyPosition.None)
            {
                pos = member.ResolvedPartyPosition != PartyPosition.None
                    ? member.ResolvedPartyPosition
                    : InferPartyPosition(member.Role ?? JobRole.None, ref tankSeen, ref healerSeen, ref meleeSeen);
            }
            _partyScratch[count] = EncounterActor.FromPartyMember(in member, count, pos);
            count++;
        }

        if (playerSlot < 0 && selfId != 0UL && count < MaxPartyMembers)
        {
            playerSlot = count;
            _partyScratch[count] = playerActor with { PartySlot = count };
            count++;
        }
        return count;
    }

    private void ResolvePartyMeta(ulong entityId, int partyCount, out int partySlot, out PartyPosition partyPosition, out bool isNpcBuddy)
    {
        for (var i = 0; i < partyCount; i++)
        {
            if (_partyScratch[i].EntityId == entityId)
            {
                partySlot = _partyScratch[i].PartySlot;
                partyPosition = _partyScratch[i].PartyPosition;
                isNpcBuddy = _partyScratch[i].IsNpcBuddy;
                return;
            }
        }
        partySlot = -1;
        partyPosition = PartyPosition.None;
        isNpcBuddy = false;
    }

    private void DiffAndTrackEntity(in EncounterActor actor, int actorIndex, EncounterModule? activeModule, float nowSec)
    {
        // 仅对已实际进入读条进度（CastTotalSec 未提供，或 CastRemainingSec 已低于 CastTotalSec）的实体补发 CastStarted，
        // 避免将尚未推进的静态预置快照误判为迟入场读条。
        var isAlreadyMidCast = actor.CastTotalSec <= 0f || actor.CastRemainingSec < actor.CastTotalSec - 0.01f;
        var isMidCast = !actor.IsPlayer
            && actor.Category != CombatEntityCategory.PartyMember
            && actor.IsCasting
            && actor.CastActionId != 0u
            && actor.CastRemainingSec > 0.05f
            && isAlreadyMidCast;

        var idx = FindTrackedIndex(actor.EntityId);
        if (idx < 0)
        {
            var dispatchMidCast = activeModule is not null && isMidCast;
            if (_trackedCount < MaxTrackedEntities)
            {
                _tracked[_trackedCount++] = new TrackedSlot
                {
                    EntityId = actor.EntityId,
                    LastSeenGeneration = _generation,
                    Actor = actor,
                    HasDispatchedCast = dispatchMidCast,
                    DispatchedCastActionId = dispatchMidCast ? actor.CastActionId : 0u
                };
            }
            if (dispatchMidCast && _pendingCastSynthesisCount < _pendingCastSynthesisIndices.Length)
                _pendingCastSynthesisIndices[_pendingCastSynthesisCount++] = actorIndex;
            activeModule?.DispatchActorCreated(in actor, nowSec);
            return;
        }

        ref var slot = ref _tracked[idx];
        var prev = slot.Actor;
        slot.LastSeenGeneration = _generation;
        slot.Actor = actor;
        if (activeModule is null)
            return;

        if (isMidCast)
        {
            if (!slot.HasDispatchedCast || slot.DispatchedCastActionId != actor.CastActionId)
            {
                slot.HasDispatchedCast = true;
                slot.DispatchedCastActionId = actor.CastActionId;
                slot.SynthesizedAt = 0;
                if (_pendingCastSynthesisCount < _pendingCastSynthesisIndices.Length)
                    _pendingCastSynthesisIndices[_pendingCastSynthesisCount++] = actorIndex;
            }
        }
        else if (prev.IsCasting && (!actor.IsCasting || actor.CastActionId == 0u))
        {
            slot.HasDispatchedCast = false;
            slot.DispatchedCastActionId = 0u;
            slot.SynthesizedAt = 0;
        }

        if (!prev.IsDead && actor.IsDead)
        {
            RemoveTethersForEntity(actor.EntityId);
            activeModule.DispatchActorDeath(in actor, nowSec);
        }
        if (!prev.IsTargetable && actor.IsTargetable) activeModule.DispatchActorTargetable(in actor, nowSec);
        else if (prev.IsTargetable && !actor.IsTargetable) activeModule.DispatchActorUntargetable(in actor, nowSec);
        if (prev.RenderFlags != actor.RenderFlags) activeModule.DispatchActorRenderFlagsChanged(in actor, prev.RenderFlags, actor.RenderFlags, nowSec);
        if (prev.ModelState != actor.ModelState) activeModule.DispatchActorModelStateChanged(in actor, prev.ModelState, actor.ModelState, nowSec);
        if (prev.EventState != actor.EventState) activeModule.DispatchActorEventStateChanged(in actor, prev.EventState, actor.EventState, nowSec);
    }

    private void SweepDestroyedEntities(EncounterModule? activeModule, float nowSec)
    {
        var write = 0;
        for (var i = 0; i < _trackedCount; i++)
        {
            ref readonly var slot = ref _tracked[i];
            if (slot.LastSeenGeneration != _generation)
            {
                RemoveTethersForEntity(slot.Actor.EntityId);
                activeModule?.DispatchActorDestroyed(in slot.Actor, nowSec);
                continue;
            }
            if (write != i)
                _tracked[write] = slot;
            write++;
        }
        if (write < _trackedCount)
            Array.Clear(_tracked, write, _trackedCount - write);
        _trackedCount = write;
    }

    private void DispatchCombatEvent(
        in CombatEvent ev, EncounterModule module, in EncounterActor playerActor,
        int actorCount, int partyCount, int statusCount, float nowSec)
    {
        var evSec = ToRelativeSec(ev.ObservedAtMs, nowSec);
        switch (ev.Kind)
        {
            case CombatEventKind.CastStarted:
            {
                var caster = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                var cast = BuildCastInfo(in caster, in ev, evSec, isFinished: false);
                RecordDispatchedCastEvent(ev.ActorObjectId, ev.ActionId);
                if (!TryMarkCastStarted(ev.ActorObjectId, ev.ActionId))
                    break;
                module.DispatchCastStarted(in caster, in cast, evSec);
                break;
            }
            case CombatEventKind.CastFinished:
            {
                var caster = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                var cast = BuildCastInfo(in caster, in ev, evSec, isFinished: true);
                RecordDispatchedCastEvent(ev.ActorObjectId, ev.ActionId);
                ClearTrackedCastDispatched(ev.ActorObjectId, ev.ActionId);
                module.DispatchCastFinished(in caster, in cast, evSec);
                break;
            }
            case CombatEventKind.CastCancelled:
            {
                var caster = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                var cast = BuildCastInfo(in caster, in ev, evSec, isFinished: true);
                RecordDispatchedCastEvent(ev.ActorObjectId, ev.ActionId);
                ClearTrackedCastDispatched(ev.ActorObjectId, ev.ActionId);
                module.DispatchCastCancelled(in caster, in cast, evSec);
                break;
            }
            case CombatEventKind.ActionEffect:
            {
                var caster = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                var locXZ = ev.EffectPositionYalms is { } ep ? new System.Numerics.Vector2(ep.X, ep.Z) : caster.PosXZ;
                var cast = new ActorCastInfo
                {
                    ActionId = ev.ActionId,
                    TargetEntityId = ev.TargetObjectId ?? 0UL,
                    LocationXZ = locXZ,
                    HasLocation = ev.EffectPositionYalms.HasValue,
                    RotationRad = caster.FacingRad,
                    StartSec = evSec,
                    EndSec = evSec
                };
                module.DispatchEventCast(in caster, in cast, evSec);
                break;
            }
            case CombatEventKind.StatusApplied:
            {
                var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
                var target = ResolveActorOrStub(targetId, in playerActor, actorCount, partyCount);
                var status = BuildStatusEvent(targetId, ev.ActorObjectId, ev.ActionId, ev.AuxiliaryValue, statusCount);
                RecordDispatchedStatusGain(targetId, ev.ActionId);
                module.DispatchStatusGain(in target, in status, evSec);
                break;
            }
            case CombatEventKind.StatusRemoved:
            {
                var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
                var target = ResolveActorOrStub(targetId, in playerActor, actorCount, partyCount);
                var status = BuildStatusEvent(targetId, ev.ActorObjectId, ev.ActionId, ev.AuxiliaryValue, statusCount);
                module.DispatchStatusLose(in target, in status, evSec);
                break;
            }
            case CombatEventKind.Headmarker:
            {
                // 契约：Cat 34 中 ev.ActorObjectId 可能是施法首领/小怪（source），targetEntityId 才是权威被点名目标；
                // 保留 actor 为包源实体以兼容 BaitAway/LineStack/SharedTankbuster/WildCharge 等依赖源实体的组件，
                // 业务按目标取槽位必须解析 targetEntityId（而非 actor.PartySlot）。
                var targetId = ev.TargetObjectId is { } tid && tid != 0UL ? tid : ev.ActorObjectId;
                var actor = ResolveActorOrStub(ev.ActorObjectId != 0UL ? ev.ActorObjectId : targetId, in playerActor, actorCount, partyCount);
                module.DispatchEventIcon(in actor, ev.ActionId, targetId, evSec);
                break;
            }
            case CombatEventKind.Tether:
            {
                var targetId = ev.TargetObjectId ?? 0UL;
                UpsertActiveTether(ev.ActorObjectId, targetId, ev.ActionId, evSec);
                var source = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                var tether = new ActorTetherEvent { TargetEntityId = targetId, TetherId = ev.ActionId };
                module.DispatchTethered(in source, in tether, evSec);
                break;
            }
            case CombatEventKind.TetherBroken:
            {
                var targetId = ev.TargetObjectId ?? 0UL;
                var tetherId = ev.ActionId;
                ResolveAndRemoveActiveTether(ev.ActorObjectId, ref targetId, ref tetherId);
                var source = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                var tether = new ActorTetherEvent { TargetEntityId = targetId, TetherId = tetherId };
                module.DispatchUntethered(in source, in tether, evSec);
                break;
            }
            case CombatEventKind.MapEffect:
            {
                var mapEffect = new MapEffectEvent { Index = (byte)(ev.AuxiliaryValue & 0xFFu), State = ev.ActionId, Flags = (ushort)(ev.ActionId & 0xFFFFu), ObservedAtSec = evSec };
                module.DispatchMapEffect(in mapEffect);
                break;
            }
            case CombatEventKind.LegacyMapEffect:
            {
                Span<byte> data = [(byte)(ev.AuxiliaryValue & 0xFFu), (byte)((ev.AuxiliaryValue >> 8) & 0xFFu), (byte)((ev.AuxiliaryValue >> 16) & 0xFFu), (byte)((ev.AuxiliaryValue >> 24) & 0xFFu)];
                module.DispatchLegacyMapEffect((byte)(ev.ActionId & 0xFFu), (byte)((ev.ActionId >> 8) & 0xFFu), data, evSec);
                break;
            }
            case CombatEventKind.DirectorUpdate:
            {
                var du = new DirectorUpdateEvent { DirectorId = unchecked((uint)ev.ActorObjectId), UpdateId = ev.ActionId, Param1 = ev.AuxiliaryValue, ObservedAtSec = evSec };
                if (ev.ActionId is 0x40000005u or 0x80000029u)
                {
                    Array.Clear(_activeTethers, 0, _activeTetherCount);
                    _activeTetherCount = 0;
                }
                module.DispatchDirectorUpdate(in du);
                break;
            }
            case CombatEventKind.PlayActionTimeline:
            {
                var actor = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                module.DispatchActorPlayActionTimeline(in actor, (ushort)(ev.ActionId & 0xFFFFu), evSec);
                break;
            }
            case CombatEventKind.EventObjectState:
            {
                var actor = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                module.DispatchActorEState(in actor, (ushort)(ev.ActionId & 0xFFFFu), evSec);
                break;
            }
            case CombatEventKind.EventObjectAnimation:
            {
                var actor = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                module.DispatchActorEAnim(in actor, (ushort)((ev.ActionId >> 16) & 0xFFFFu), (ushort)(ev.ActionId & 0xFFFFu), evSec);
                break;
            }
            case CombatEventKind.NpcYell:
            {
                var actor = ResolveActorOrStub(ev.ActorObjectId, in playerActor, actorCount, partyCount);
                module.DispatchActorNpcYell(in actor, (ushort)(ev.ActionId & 0xFFFFu), evSec);
                break;
            }
            case CombatEventKind.EventVfx:
            {
                var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
                var actor = ResolveActorOrStub(ev.ActorObjectId != 0UL ? ev.ActorObjectId : targetId, in playerActor, actorCount, partyCount);
                module.DispatchEventVfx(in actor, ev.ActionId, targetId, evSec);
                break;
            }
        }
    }

    private ActorStatusEvent BuildStatusEvent(ulong targetId, ulong sourceId, uint statusId, uint auxiliaryValue, int statusCount)
    {
        var fallbackIdx = -1;
        for (var i = 0; i < statusCount; i++)
        {
            ref readonly var s = ref _statusesScratch[i];
            if (s.TargetEntityId != targetId || s.StatusId != statusId)
                continue;
            if (sourceId != 0UL && s.SourceEntityId == sourceId)
            {
                return new ActorStatusEvent
                {
                    StatusId = statusId,
                    SourceEntityId = s.SourceEntityId,
                    RemainingSec = s.RemainingSec,
                    Stacks = s.Stacks,
                    ExtraParam = s.ExtraParam,
                    CanDispel = s.CanDispel
                };
            }
            if (fallbackIdx < 0)
                fallbackIdx = i;
        }
        if (fallbackIdx >= 0)
        {
            ref readonly var s = ref _statusesScratch[fallbackIdx];
            return new ActorStatusEvent
            {
                StatusId = statusId,
                SourceEntityId = s.SourceEntityId != 0UL ? s.SourceEntityId : sourceId,
                RemainingSec = s.RemainingSec,
                Stacks = s.Stacks,
                ExtraParam = s.ExtraParam,
                CanDispel = s.CanDispel
            };
        }
        return new ActorStatusEvent { StatusId = statusId, SourceEntityId = sourceId, Stacks = (byte)(auxiliaryValue & 0xFFu), ExtraParam = (ushort)(auxiliaryValue & 0xFFFFu) };
    }

    // A hunt can start mid-cast. Seed directional statuses before consuming the first cast.
    private void RestoreHuntStatuses(EncounterModule module, in EncounterActor mark, in EncounterActor player,
        ReadOnlySpan<CombatEvent> events, int statusCount, float nowSec)
    {
        for (var i = 0; i < statusCount; ++i)
        {
            ref readonly var status = ref _statusesScratch[i];
            if (status.TargetEntityId != mark.EntityId && status.TargetEntityId != player.EntityId) continue;
            if (HasRemoval(events, status.TargetEntityId, status.StatusId)) continue;
            RecordDispatchedStatusGain(status.TargetEntityId, status.StatusId);
            var gain = new ActorStatusEvent
            {
                StatusId = status.StatusId, SourceEntityId = status.SourceEntityId, RemainingSec = status.RemainingSec,
                ExtraParam = status.ExtraParam, Stacks = status.Stacks, CanDispel = status.CanDispel
            };
            module.DispatchStatusGain(status.TargetEntityId == mark.EntityId ? mark : player, in gain, nowSec);
        }
    }

    private bool IsRestoredHuntStatus(in CombatEvent ev, ulong markId, ulong selfId, ReadOnlySpan<CombatEvent> earlier)
    {
        var target = ev.TargetObjectId ?? ev.ActorObjectId;
        if (target != selfId && target != markId) return false;
        if (HasRemoval(earlier, target, ev.ActionId)) return false;
        if (_generation == 1) return WasStatusGainDispatched(target, ev.ActionId);
        var index = FindTrackedStatusIndex(target, ev.ActionId, ev.ActorObjectId);
        return index >= 0 && ev.ObservedAtMs >= _sessionOriginMs && ev.AuxiliaryValue <= _trackedStatuses[index].Stacks;
    }

    private static bool HasRemoval(ReadOnlySpan<CombatEvent> events, ulong target, uint status)
    {
        foreach (ref readonly var ev in events)
            if (ev.Kind == CombatEventKind.StatusRemoved && ev.ActionId == status
                && (ev.TargetObjectId ?? ev.ActorObjectId) == target)
                return true;
        return false;
    }

    private static ActorCastInfo BuildCastInfo(in EncounterActor caster, in CombatEvent ev, float evSec, bool isFinished)
    {
        var sameCast = caster.IsCasting && caster.CastActionId == ev.ActionId;
        var hasLoc = ev.EffectPositionYalms.HasValue || (sameCast && caster.HasCastLocation);
        var locXZ = ev.EffectPositionYalms is { } ep
            ? new System.Numerics.Vector2(ep.X, ep.Z)
            : (sameCast ? caster.CastLocationXZ : caster.PosXZ);
        var resolveDurationSec = isFinished
            ? 0f
            : (sameCast && caster.ResolveRemainingSecOrCast > 0f
                ? caster.ResolveRemainingSecOrCast
                : (sameCast && caster.CastTotalSec > 0f ? caster.CastTotalSec : 0f));
        var rawDurationSec = isFinished
            ? 0f
            : (sameCast && caster.CastRemainingSec > 0f
                ? caster.CastRemainingSec
                : (sameCast && caster.EffectiveResolveRemainingSec <= 0f && caster.CastTotalSec > 0f ? caster.CastTotalSec : 0f));
        if (rawDurationSec > resolveDurationSec)
            rawDurationSec = resolveDurationSec;
        return new ActorCastInfo
        {
            ActionId = ev.ActionId,
            TargetEntityId = ev.TargetObjectId ?? (sameCast ? caster.CastTargetId : 0UL),
            LocationXZ = locXZ,
            HasLocation = hasLoc,
            RotationRad = sameCast ? caster.CastRotationRad : caster.FacingRad,
            StartSec = evSec,
            EndSec = resolveDurationSec > 0f ? evSec + resolveDurationSec : 0f,
            RawCastEndSec = rawDurationSec > 0f ? evSec + rawDurationSec : 0f,
            IsInterruptible = sameCast && caster.IsCastInterruptible
        };
    }

    private EncounterActor ResolveActorOrStub(ulong entityId, in EncounterActor playerActor, int actorCount, int partyCount)
    {
        if (entityId == 0UL) return default;
        if (playerActor.EntityId == entityId) return playerActor;
        for (var i = 0; i < actorCount; i++) if (_actorsScratch[i].EntityId == entityId) return _actorsScratch[i];
        for (var i = 0; i < partyCount; i++) if (_partyScratch[i].EntityId == entityId) return _partyScratch[i];
        return new EncounterActor { EntityId = entityId };
    }

    private int FindTrackedIndex(ulong entityId)
    {
        for (var i = 0; i < _trackedCount; i++)
        {
            if (_tracked[i].EntityId == entityId)
                return i;
        }
        return -1;
    }

    private void DiffTrackedStatuses(
        EncounterModule? activeModule,
        in EncounterActor playerActor,
        int actorCount,
        int partyCount,
        int statusCount,
        float nowSec)
    {
        for (var i = 0; i < statusCount; i++)
        {
            ref readonly var s = ref _statusesScratch[i];
            if (s.TargetEntityId == 0UL || s.StatusId == 0u)
                continue;

            var idx = FindTrackedStatusIndex(s.TargetEntityId, s.StatusId, s.SourceEntityId);
            if (idx < 0)
            {
                if (_trackedStatusCount < MaxStatuses)
                {
                    _trackedStatuses[_trackedStatusCount++] = new TrackedStatusSlot
                    {
                        TargetEntityId = s.TargetEntityId,
                        StatusId = s.StatusId,
                        SourceEntityId = s.SourceEntityId,
                        ExtraParam = s.ExtraParam,
                        Stacks = s.Stacks,
                        LastSeenGeneration = _generation
                    };
                }
                continue;
            }

            ref var slot = ref _trackedStatuses[idx];
            var prevExtra = slot.ExtraParam;
            slot.ExtraParam = s.ExtraParam;
            slot.Stacks = s.Stacks;
            slot.LastSeenGeneration = _generation;

            if (activeModule is not null
                && s.ExtraParam != prevExtra
                && !WasStatusGainDispatched(s.TargetEntityId, s.StatusId))
            {
                RecordDispatchedStatusGain(s.TargetEntityId, s.StatusId);
                var target = ResolveActorOrStub(s.TargetEntityId, in playerActor, actorCount, partyCount);
                var statusEvent = new ActorStatusEvent
                {
                    StatusId = s.StatusId,
                    SourceEntityId = s.SourceEntityId,
                    RemainingSec = s.RemainingSec,
                    Stacks = s.Stacks,
                    ExtraParam = s.ExtraParam,
                    CanDispel = s.CanDispel
                };
                activeModule.DispatchStatusGain(in target, in statusEvent, nowSec);
            }
        }

        var write = 0;
        for (var i = 0; i < _trackedStatusCount; i++)
        {
            ref readonly var slot = ref _trackedStatuses[i];
            if (slot.LastSeenGeneration != _generation)
                continue;
            if (write != i)
                _trackedStatuses[write] = slot;
            write++;
        }
        if (write < _trackedStatusCount)
            Array.Clear(_trackedStatuses, write, _trackedStatusCount - write);
        _trackedStatusCount = write;
    }

    private int FindTrackedStatusIndex(ulong targetEntityId, uint statusId, ulong sourceEntityId)
    {
        for (var i = 0; i < _trackedStatusCount; i++)
        {
            ref readonly var slot = ref _trackedStatuses[i];
            if (slot.TargetEntityId == targetEntityId
                && slot.StatusId == statusId
                && slot.SourceEntityId == sourceEntityId)
            {
                return i;
            }
        }
        return -1;
    }

    private void RecordDispatchedStatusGain(ulong targetEntityId, uint statusId)
    {
        if (targetEntityId == 0UL || statusId == 0u)
            return;
        for (var i = 0; i < _dispatchedStatusGainCount; i++)
        {
            if (_dispatchedStatusGains[i].TargetEntityId == targetEntityId
                && _dispatchedStatusGains[i].StatusId == statusId)
            {
                return;
            }
        }
        if (_dispatchedStatusGainCount < _dispatchedStatusGains.Length)
        {
            _dispatchedStatusGains[_dispatchedStatusGainCount++] = new DispatchedStatusKey
            {
                TargetEntityId = targetEntityId,
                StatusId = statusId
            };
        }
    }

    private bool WasStatusGainDispatched(ulong targetEntityId, uint statusId)
    {
        for (var i = 0; i < _dispatchedStatusGainCount; i++)
        {
            if (_dispatchedStatusGains[i].TargetEntityId == targetEntityId
                && _dispatchedStatusGains[i].StatusId == statusId)
            {
                return true;
            }
        }
        return false;
    }

    private void SynthesizePendingMidCasts(EncounterModule activeModule, float nowSec)
    {
        for (var i = 0; i < _pendingCastSynthesisCount; i++)
        {
            ref readonly var actor = ref _actorsScratch[_pendingCastSynthesisIndices[i]];
            if (WasCastEventDispatched(actor.EntityId, actor.CastActionId))
                continue;

            RecordDispatchedCastEvent(actor.EntityId, actor.CastActionId);
            var index = FindTrackedIndex(actor.EntityId);
            if (index >= 0) _tracked[index].SynthesizedAt = _generation;
            var cast = new ActorCastInfo
            {
                ActionId = actor.CastActionId,
                TargetEntityId = actor.CastTargetId,
                LocationXZ = actor.HasCastLocation ? actor.CastLocationXZ : actor.PosXZ,
                HasLocation = actor.HasCastLocation,
                RotationRad = actor.CastRotationRad,
                StartSec = nowSec,
                EndSec = nowSec + actor.ResolveRemainingSecOrCast,
                RawCastEndSec = nowSec + actor.CastRemainingSec,
                IsInterruptible = actor.IsCastInterruptible
            };
            activeModule.DispatchCastStarted(in actor, in cast, nowSec);
        }
    }

    private void RecordDispatchedCastEvent(ulong entityId, uint actionId)
    {
        if (entityId == 0UL || actionId == 0u)
            return;
        for (var i = 0; i < _dispatchedCastEventCount; i++)
        {
            if (_dispatchedCastEvents[i].EntityId == entityId && _dispatchedCastEvents[i].ActionId == actionId)
                return;
        }
        if (_dispatchedCastEventCount < _dispatchedCastEvents.Length)
        {
            _dispatchedCastEvents[_dispatchedCastEventCount++] = new DispatchedCastKey
            {
                EntityId = entityId,
                ActionId = actionId
            };
        }
    }

    private bool WasCastEventDispatched(ulong entityId, uint actionId)
    {
        for (var i = 0; i < _dispatchedCastEventCount; i++)
        {
            if (_dispatchedCastEvents[i].EntityId == entityId && _dispatchedCastEvents[i].ActionId == actionId)
                return true;
        }
        return false;
    }

    private bool TryMarkCastStarted(ulong entityId, uint actionId)
    {
        if (entityId == 0UL || actionId == 0u)
            return true;
        var idx = FindTrackedIndex(entityId);
        if (idx < 0) return true;
        ref var slot = ref _tracked[idx];
        // Snapshot diffs are queued after event sampling and can arrive one frame after synthesis.
        var duplicate = slot.SynthesizedAt != 0 && slot.SynthesizedAt + 1 == _generation
            && slot.DispatchedCastActionId == actionId && slot.Actor.IsCasting && slot.Actor.CastActionId == actionId;
        slot.SynthesizedAt = 0;
        slot.HasDispatchedCast = true;
        slot.DispatchedCastActionId = actionId;
        return !duplicate;
    }

    private void ClearTrackedCastDispatched(ulong entityId, uint actionId)
    {
        if (entityId == 0UL)
            return;
        var idx = FindTrackedIndex(entityId);
        if (idx >= 0 && (actionId == 0u || _tracked[idx].DispatchedCastActionId == actionId))
        {
            _tracked[idx].HasDispatchedCast = false;
            _tracked[idx].DispatchedCastActionId = 0u;
            _tracked[idx].SynthesizedAt = 0;
        }
    }

    private void UpsertActiveTether(ulong sourceEntityId, ulong targetEntityId, uint tetherId, float createdAtSec)
    {
        if (sourceEntityId == 0UL)
            return;

        for (var i = 0; i < _activeTetherCount; i++)
        {
            ref var slot = ref _activeTethers[i];
            if (slot.SourceEntityId == sourceEntityId
                && slot.TargetEntityId == targetEntityId
                && slot.TetherId == tetherId)
            {
                slot.CreatedAtSec = createdAtSec;
                return;
            }
        }

        if (_activeTetherCount < MaxActiveTethers)
        {
            _activeTethers[_activeTetherCount++] = new ActiveTetherSlot
            {
                SourceEntityId = sourceEntityId,
                TargetEntityId = targetEntityId,
                TetherId = tetherId,
                CreatedAtSec = createdAtSec
            };
            return;
        }

        // 表满时淘汰最旧条目并保持插入顺序，确保同时间戳下仍优先匹配最新连线。
        var oldestIdx = 0;
        var oldestSec = _activeTethers[0].CreatedAtSec;
        for (var i = 1; i < _activeTetherCount; i++)
        {
            if (_activeTethers[i].CreatedAtSec < oldestSec)
            {
                oldestSec = _activeTethers[i].CreatedAtSec;
                oldestIdx = i;
            }
        }

        for (var i = oldestIdx; i < _activeTetherCount - 1; i++)
            _activeTethers[i] = _activeTethers[i + 1];
        _activeTethers[_activeTetherCount - 1] = new ActiveTetherSlot
        {
            SourceEntityId = sourceEntityId,
            TargetEntityId = targetEntityId,
            TetherId = tetherId,
            CreatedAtSec = createdAtSec
        };
    }

    private void ResolveAndRemoveActiveTether(ulong sourceEntityId, ref ulong targetEntityId, ref uint tetherId)
    {
        if (sourceEntityId == 0UL || _activeTetherCount == 0)
            return;

        var matchedIdx = -1;
        var bestCreatedAtSec = float.NegativeInfinity;
        for (var i = 0; i < _activeTetherCount; i++)
        {
            ref readonly var slot = ref _activeTethers[i];
            if (slot.SourceEntityId != sourceEntityId)
                continue;
            if (targetEntityId != 0UL && slot.TargetEntityId != targetEntityId)
                continue;
            if (tetherId != 0u && slot.TetherId != tetherId)
                continue;

            if (slot.CreatedAtSec >= bestCreatedAtSec)
            {
                bestCreatedAtSec = slot.CreatedAtSec;
                matchedIdx = i;
            }
        }

        if (matchedIdx < 0)
            return;

        ref readonly var matched = ref _activeTethers[matchedIdx];
        if (targetEntityId == 0UL)
            targetEntityId = matched.TargetEntityId;
        if (tetherId == 0u)
            tetherId = matched.TetherId;

        for (var i = matchedIdx; i < _activeTetherCount - 1; i++)
            _activeTethers[i] = _activeTethers[i + 1];
        _activeTetherCount--;
        _activeTethers[_activeTetherCount] = default;
    }

    private void RemoveTethersForEntity(ulong entityId)
    {
        if (entityId == 0UL || _activeTetherCount == 0)
            return;

        var write = 0;
        for (var i = 0; i < _activeTetherCount; i++)
        {
            ref readonly var slot = ref _activeTethers[i];
            if (slot.SourceEntityId == entityId || slot.TargetEntityId == entityId)
                continue;
            if (write != i)
                _activeTethers[write] = slot;
            write++;
        }
        if (write < _activeTetherCount)
        {
            Array.Clear(_activeTethers, write, _activeTetherCount - write);
            _activeTetherCount = write;
        }
    }

    private static PartyPosition InferPartyPosition(JobRole role, ref int tankSeen, ref int healerSeen, ref int meleeSeen) =>
        role switch
        {
            JobRole.Tank => (tankSeen++ == 0) ? PartyPosition.MT : PartyPosition.ST,
            JobRole.Healer => (healerSeen++ == 0) ? PartyPosition.H1 : PartyPosition.H2,
            JobRole.MeleeDps => (meleeSeen++ == 0) ? PartyPosition.D1 : PartyPosition.D2,
            JobRole.RangedDps => PartyPosition.D3,
            JobRole.MagicDps => PartyPosition.D4,
            _ => PartyPosition.None
        };
}
