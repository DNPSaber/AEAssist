using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>Samples party and hostile tracks and publishes bounded world snapshots.</summary>
public sealed partial class TriEngineReplayRunner
{
    private sealed partial class ReplaySession
    {
        private readonly HashSet<ulong> _activePriorityAdds = new();
        private readonly HashSet<ulong> _currentTickPriorityAdds = new();
        private readonly List<ulong> _endedPriorityAddsBuf = new(8);

        private Dictionary<long, long[]> _helperActivityByActor = null!;

        private readonly List<SimEntity> _simEntities = new(16);
        private readonly List<ulong> _enemyListIds = new(MaxReplayHostileInCombat);
        private readonly List<PartyMemberSnapshot> _simParty = new(8);
        private readonly Dictionary<ulong, Vector2> _allyLiveXZ = new(8);
        private readonly Vector2[] _allyPosBuf = new Vector2[8];
        private readonly ulong[] _allyIdBuf = new ulong[8];
        private readonly int[] _allySlotBuf = new int[8];
        private readonly PartyPosition[] _allyPartyPosBuf = new PartyPosition[8];
        private readonly SlotDebugEntry[] _slotDebugBuf = new SlotDebugEntry[8];

        private List<(
                        ReplayActorTrack Track,
                        Vector2 PositionXZ,
                        float Facing,
                        bool Moving,
                        bool AliveAndTargetable,
                        bool Dead,
                        bool IsCasting,
                        uint CastActionId,
                        long CastEndAtMs,
                        long CastTotalMs,
                        Vector2? CastLocationXZ,
                        float? CastRotationRad,
                        ulong? CastTargetObjectId,
                        bool IsHostile,
                        bool InCombat,
                        int Tier)> _sampledWorldTracks = null!;

        private void SampleParty(ref Frame frame)
        {
            // 将自身与队友同步至 simEntities（Category=PartyMember），否则 Self（魔泉/星灵移位/黑魔纹/三连/疾跑）与以太步会因 TargetMissing 被拦截。
            _simEntities.Add(new SimEntity(
                new EntitySnapshot(
                    ObjectId: _selfObjectId,
                    DataId: 0u,
                    Category: CombatEntityCategory.PartyMember,
                    PositionYalms: _playerPos,
                    HitboxRadiusYalms: _world.Player.HitboxRadiusYalms,
                    FacingRadians: _playerFacing,
                    IsMoving: _world.Player.IsMoving,
                    IsCasting: _world.CurrentCastingActionId() != 0,
                    CastActionId: _world.CurrentCastingActionId() is var sc && sc != 0 ? sc : null,
                    CastRemainingMs: _world.CastRemainingMs,
                    IsTargetable: !_world.Player.IsDead,
                    IsHostile: false,
                    IsDead: _world.Player.IsDead,
                    InCombat: true,
                    CurrentHp: _world.Player.CurrentHp,
                    MaxHp: _world.Player.MaxHp,
                    CurrentMp: _world.Player.CurrentMp,
                    MaxMp: _world.Player.MaxMp,
                    CurrentTargetObjectId: _world.CurrentTargetObjectId)
                {
                    ObjectKind = EntityObjectKind.Player,
                },
                _selfTrack?.Name ?? "Player"));

            _simParty.Add(new PartyMemberSnapshot(
                Slot: 1,
                ObjectId: _selfObjectId,
                JobId: _subJob,
                Level: 100,
                CurrentHp: _world.Player.CurrentHp,
                MaxHp: _world.Player.MaxHp,
                CurrentMp: _world.Player.CurrentMp,
                MaxMp: _world.Player.MaxMp,
                IsDead: _world.Player.IsDead)
            {
                Role = _subRole,
                PositionYalms = _playerPos,
                FacingRadians = _playerFacing,
                HitboxRadiusYalms = _world.Player.HitboxRadiusYalms,
                IsTargetable = true,
                ResolvedPartyPosition = _subPos,
            });

            byte partySlot = 2;
            foreach (var ally in _allyTracks)
            {
                var sampleMs = frame.ElapsedMs;
                if (_options.Perturbation is { DelayAllySec: > 0f } p
                    && (!p.DelayAllyPosition.HasValue || p.DelayAllyPosition == ally.PartyPosition))
                {
                    sampleMs = Math.Max(0L, frame.ElapsedMs - (long)MathF.Round(p.DelayAllySec * 1000f));
                }

                SparseTrajectoryReconstructor.SamplePoseClamped(ally, sampleMs, out var axz, out var afacing, out var aMoving, out _, out _);
                if (_options.Perturbation is { WrongSlotAllyPos: { } wrongPos } wp
                    && ally.PartyPosition == wrongPos
                    && frame.ElapsedMs >= wp.WrongSlotStartMs
                    && (wp.WrongSlotEndMs <= 0L || frame.ElapsedMs <= wp.WrongSlotEndMs))
                {
                    axz = wp.WrongSlotOverrideXZ ?? frame.GhostXZ;
                    aMoving = false;
                }

                var dead = ally.DeathAtMs.HasValue && frame.ElapsedMs >= ally.DeathAtMs.Value;
                if (_options.Perturbation is { KillAllyAtMs: { } kMs } kp && kp.KillAllyPosition == ally.PartyPosition && frame.ElapsedMs >= kMs)
                    dead = true;

                _allyLiveXZ[ally.ObjectId] = axz;
                _lastKnownActorPosXZ[ally.ObjectId] = axz;
                _lastKnownActorFacing[ally.ObjectId] = afacing;
                _simEntities.Add(new SimEntity(
                    new EntitySnapshot(
                        ObjectId: ally.ObjectId,
                        DataId: 0u,
                        Category: CombatEntityCategory.PartyMember,
                        PositionYalms: new Vector3(axz.X, 0f, axz.Y),
                        HitboxRadiusYalms: ally.HitboxRadiusYalms,
                        FacingRadians: afacing,
                        IsMoving: !dead && aMoving,
                        IsCasting: false,
                        CastActionId: null,
                        CastRemainingMs: null,
                        IsTargetable: !dead,
                        IsHostile: false,
                        IsDead: dead,
                        InCombat: true,
                        CurrentHp: dead ? 0u : ally.MaxHp,
                        MaxHp: ally.MaxHp,
                        CurrentMp: 10_000u,
                        MaxMp: 10_000u,
                        CurrentTargetObjectId: null)
                    {
                        ObjectKind = EntityObjectKind.Player,
                    },
                    ally.Name));
                if (partySlot <= 8)
                {
                    _simParty.Add(new PartyMemberSnapshot(
                        Slot: partySlot++,
                        ObjectId: ally.ObjectId,
                        JobId: ally.JobId,
                        Level: 100,
                        CurrentHp: dead ? 0u : ally.MaxHp,
                        MaxHp: ally.MaxHp,
                        CurrentMp: 10_000u,
                        MaxMp: 10_000u,
                        IsDead: dead)
                    {
                        Role = ally.Role,
                        PositionYalms = new Vector3(axz.X, 0f, axz.Y),
                        FacingRadians = afacing,
                        HitboxRadiusYalms = ally.HitboxRadiusYalms,
                        IsTargetable = !dead,
                        ResolvedPartyPosition = ally.PartyPosition,
                    });
                }

                frame.TraceActors?.Add(new ReplayActorFramePose(ally.ActorId, "Player", ally.PartyPosition.ToString(), axz.X, axz.Y, afacing, !dead));
            }

            // 与 EncounterWorldTracker.BuildPartySlice 严格对齐的 0-based 小队槽位与职能位快照。
            frame.AllyAliveCount = 0;
            frame.SelfWorldSlot = 0;
            var worldPartySlot = 0;
            for (var pi = 0; pi < _simParty.Count && worldPartySlot < 8; pi++)
            {
                var member = _simParty[pi];
                if (member.ObjectId == 0UL)
                    continue;

                var slotIdx = worldPartySlot++;
                if (member.ObjectId == _selfObjectId)
                {
                    frame.SelfWorldSlot = slotIdx;
                    continue;
                }

                if (member.IsDead != true && member.PositionYalms is { } mPos && frame.AllyAliveCount < _allyPosBuf.Length)
                {
                    _allyPosBuf[frame.AllyAliveCount] = new Vector2(mPos.X, mPos.Z);
                    _allyIdBuf[frame.AllyAliveCount] = member.ObjectId;
                    _allySlotBuf[frame.AllyAliveCount] = slotIdx;
                    _allyPartyPosBuf[frame.AllyAliveCount] = member.ResolvedPartyPosition;
                    frame.AllyAliveCount++;
                }
            }

            if (_hellsGate.Active && frame.ElapsedMs >= _hellsGate.ExpiresAtMs)
                _hellsGate.Active = false;

            if (_hellsGate.Active && _simEntities.Count < MaxReplaySimEntities)
            {
                _simEntities.Add(new SimEntity(
                    new EntitySnapshot(
                        ObjectId: HellsGateVirtualObjectId,
                        DataId: JobMobilityProfile.HellsGateAnchorDataId,
                        Category: CombatEntityCategory.Friendly,
                        PositionYalms: new Vector3(_hellsGate.CenterXZ.X, 0f, _hellsGate.CenterXZ.Y),
                        HitboxRadiusYalms: 0.5f,
                        FacingRadians: 0f,
                        IsMoving: false,
                        IsCasting: false,
                        CastActionId: null,
                        CastRemainingMs: null,
                        IsTargetable: false,
                        IsHostile: false,
                        IsDead: false,
                        InCombat: false,
                        CurrentHp: null,
                        MaxHp: null,
                        CurrentMp: null,
                        MaxMp: null,
                        CurrentTargetObjectId: null)
                    {
                        ObjectKind = EntityObjectKind.EventObj,
                        OwnerObjectId = _selfObjectId,
                    },
                    "Hell's Gate"));
            }

            if (_leyLines.Active && _simEntities.Count < MaxReplaySimEntities)
            {
                _simEntities.Add(new SimEntity(
                    new EntitySnapshot(
                        ObjectId: LeyLinesVirtualObjectId,
                        DataId: LeyLinesDataId,
                        Category: CombatEntityCategory.Friendly,
                        PositionYalms: new Vector3(_leyLines.CenterXZ.X, 0f, _leyLines.CenterXZ.Y),
                        HitboxRadiusYalms: LeyLinesRadiusYalms,
                        FacingRadians: 0f,
                        IsMoving: false,
                        IsCasting: false,
                        CastActionId: null,
                        CastRemainingMs: null,
                        IsTargetable: false,
                        IsHostile: false,
                        IsDead: false,
                        InCombat: false,
                        CurrentHp: null,
                        MaxHp: null,
                        CurrentMp: null,
                        MaxMp: null,
                        CurrentTargetObjectId: null)
                    {
                        ObjectKind = EntityObjectKind.EventObj,
                        OwnerObjectId = _selfObjectId,
                    },
                    "Ley Lines"));
            }
        }

        private void SampleEnemies(ref Frame frame)
        {
            frame.PrimaryBoss = null;
            frame.PrimaryBossTargetable = false;
            ReplayActorTrack? primaryHostile = null;
            frame.BossPosXZ = null;
            frame.BossHitbox = 4.0f;

            _sampledWorldTracks.Clear();
            foreach (var wt in _worldTracks)
            {
                var effectiveSpawn = _dynamicSpawnedAt.TryGetValue(wt.ActorId, out var ds) ? Math.Min(wt.SpawnAtMs, ds) : wt.SpawnAtMs;
                var effectiveDespawn = _dynamicDespawnedAt.TryGetValue(wt.ActorId, out var dd) ? (long?)dd : wt.DespawnAtMs;
                if (effectiveSpawn > frame.ElapsedMs || (effectiveDespawn.HasValue && frame.ElapsedMs > effectiveDespawn.Value))
                    continue;

                SparseTrajectoryReconstructor.SamplePoseClamped(wt, frame.ElapsedMs, out var wxz, out var wfacing, out var wMoving, out var wTargetable, out _);
                _lastKnownActorPosXZ[wt.ObjectId] = wxz;
                _lastKnownActorFacing[wt.ObjectId] = wfacing;
                var dead = wt.DeathAtMs.HasValue && frame.ElapsedMs >= wt.DeathAtMs.Value;
                var aliveAndTargetable = wTargetable && !dead;
                if (wt.Kind == ReplayEntityKind.Boss)
                {
                    if (frame.PrimaryBoss is null || (aliveAndTargetable && !frame.PrimaryBossTargetable))
                    {
                        frame.PrimaryBoss = wt;
                        frame.PrimaryBossTargetable = aliveAndTargetable;
                        frame.BossPosXZ = wxz;
                        frame.BossHitbox = wt.HitboxRadiusYalms;
                    }
                }
                else if (wt.Kind != ReplayEntityKind.EventObj && aliveAndTargetable && primaryHostile is null)
                {
                    primaryHostile = wt;
                }

                var isCasting = false;
                ActiveCastEntry castInfo = default;
                if (_activeCasts.TryGetValue(wt.ObjectId, out var activeCastList))
                {
                    for (var ci = 0; ci < activeCastList.Count; ci++)
                    {
                        if (activeCastList[ci].EndAtMs > frame.ElapsedMs)
                        {
                            castInfo = activeCastList[ci];
                            isCasting = true;
                            break;
                        }
                    }
                }
                var isHostile = wt.Kind != ReplayEntityKind.EventObj && !wt.IsFriendlyNpc;
                var inCombat = wt.Kind == ReplayEntityKind.Boss
                    ? (aliveAndTargetable || isCasting)
                    : (isHostile && (aliveAndTargetable || isCasting));
                var tier = wt.Kind == ReplayEntityKind.Boss && inCombat
                    ? 0
                    : (isHostile && inCombat ? 1 : 2);

                _sampledWorldTracks.Add((
                    wt,
                    wxz,
                    wfacing,
                    wMoving,
                    aliveAndTargetable,
                    dead,
                    isCasting,
                    isCasting ? castInfo.ActionId : 0u,
                    isCasting ? castInfo.EndAtMs : 0L,
                    isCasting ? castInfo.TotalMs : 0L,
                    isCasting ? castInfo.LocationXZ : null,
                    isCasting ? castInfo.RotationRad : null,
                    isCasting ? castInfo.TargetObjectId : null,
                    isHostile,
                    inCombat,
                    tier));

                frame.TraceActors?.Add(new ReplayActorFramePose(wt.ActorId, wt.Kind.ToString(), wt.Name, wxz.X, wxz.Y, wfacing, aliveAndTargetable));
            }

            // 安全上限裁剪：优先级 self + allies + leyLines > 目标可选/施法 Boss > 目标可选/施法 Hostile > 其他 worldTracks。
            _currentTickPriorityAdds.Clear();
            for (var i = 0; i < _sampledWorldTracks.Count; i++)
            {
                var item = _sampledWorldTracks[i];
                if (item.IsHostile && item.Track.Kind != ReplayEntityKind.Boss && item.AliveAndTargetable)
                {
                    _currentTickPriorityAdds.Add(item.Track.ObjectId);
                    if (_activePriorityAdds.Add(item.Track.ObjectId))
                        _fourAxis.RecordPriorityTargetBecameAttackable(item.Track.ObjectId, frame.ElapsedMs, item.Track.Name);
                }
            }

            if (_activePriorityAdds.Count > 0)
            {
                _endedPriorityAddsBuf.Clear();
                foreach (var prevId in _activePriorityAdds)
                {
                    if (!_currentTickPriorityAdds.Contains(prevId))
                        _endedPriorityAddsBuf.Add(prevId);
                }

                for (var i = 0; i < _endedPriorityAddsBuf.Count; i++)
                {
                    var endedId = _endedPriorityAddsBuf[i];
                    _activePriorityAdds.Remove(endedId);
                    _fourAxis.RecordPriorityTargetEnded(endedId, frame.ElapsedMs);
                }
            }

            var hostileInCombatCount = 0;
            for (var tier = 0; tier <= 2 && _simEntities.Count < MaxReplaySimEntities; tier++)
            {
                for (var i = 0; i < _sampledWorldTracks.Count && _simEntities.Count < MaxReplaySimEntities; i++)
                {
                    var item = _sampledWorldTracks[i];
                    if (item.Tier != tier)
                        continue;
                    if (item.IsHostile && item.InCombat && hostileInCombatCount >= MaxReplayHostileInCombat)
                        continue;

                    if (item.IsHostile && item.InCombat)
                        hostileInCombatCount++;

                    var wt = item.Track;
                    int? helperRenderFlags = wt.Kind == ReplayEntityKind.Helper
                        && _helperActivityByActor.TryGetValue(wt.ActorId, out var activityTimes)
                        ? ResolveHelperRenderFlags(wt.Kind, item.AliveAndTargetable, item.IsCasting, activityTimes, frame.ElapsedMs)
                        : ResolveHelperRenderFlags(wt.Kind, item.AliveAndTargetable, item.IsCasting, [], frame.ElapsedMs);
                    SampleActorMeta(wt, frame.ElapsedMs, out var sampledRenderFlags, out var sampledBnpcNameId);
                    int? effectiveRenderFlags = sampledRenderFlags != 0u
                        ? unchecked((int)sampledRenderFlags)
                        : helperRenderFlags;
                    uint? effectiveBnpcNameId = sampledBnpcNameId != 0u
                        ? sampledBnpcNameId
                        : (wt.BattleNpcNameId != 0u ? wt.BattleNpcNameId : null);

                    _simEntities.Add(new SimEntity(
                        new EntitySnapshot(
                            ObjectId: wt.ObjectId,
                            DataId: wt.DataId,
                            Category: (wt.Kind == ReplayEntityKind.EventObj || wt.IsFriendlyNpc) ? CombatEntityCategory.Friendly : CombatEntityCategory.Hostile,
                            PositionYalms: new Vector3(item.PositionXZ.X, 0f, item.PositionXZ.Y),
                            HitboxRadiusYalms: wt.HitboxRadiusYalms,
                            FacingRadians: item.Facing,
                            IsMoving: item.Moving,
                            IsCasting: item.IsCasting,
                            CastActionId: item.IsCasting ? item.CastActionId : null,
                            CastRemainingMs: item.IsCasting ? Math.Max(0L, item.CastEndAtMs - frame.ElapsedMs) : null,
                            IsTargetable: item.AliveAndTargetable,
                            IsHostile: item.IsHostile,
                            IsDead: item.Dead,
                            InCombat: item.InCombat,
                            CurrentHp: item.Dead ? 0u : wt.MaxHp,
                            MaxHp: wt.MaxHp,
                            CurrentMp: null,
                            MaxMp: null,
                            CurrentTargetObjectId: null)
                        {
                            IsBoss = wt.Kind == ReplayEntityKind.Boss,
                            ObjectKind = wt.Kind == ReplayEntityKind.EventObj ? EntityObjectKind.EventObj : EntityObjectKind.BattleNpc,
                            RenderFlags = effectiveRenderFlags,
                            BattleNpcNameId = effectiveBnpcNameId,
                            CastLocation = item.IsCasting && item.CastLocationXZ is { } cl
                                ? new Vector3(cl.X, 0f, cl.Y)
                                : null,
                            CastRotation = item.IsCasting ? item.CastRotationRad : null,
                            CastTotalMs = item.IsCasting ? item.CastTotalMs : null,
                            CastTargetObjectId = item.IsCasting ? item.CastTargetObjectId : null,
                        },
                        wt.Name));

                    if (_activeCasts.TryGetValue(wt.ObjectId, out var wtCasts) && wtCasts.Count > 1)
                    {
                        for (var ci = 1; ci < wtCasts.Count && _simEntities.Count < MaxReplaySimEntities && hostileInCombatCount < MaxReplayHostileInCombat; ci++)
                        {
                            var extra = wtCasts[ci];
                            if (extra.EndAtMs <= frame.ElapsedMs)
                                continue;
                            var extraPosXZ = extra.LocationXZ ?? item.PositionXZ;
                            var extraObjId = 0x6000_0000UL | ((wt.ObjectId & 0xFFFFUL) << 16) | (extra.CastSeq & 0xFFFFUL);
                            hostileInCombatCount++;
                            _simEntities.Add(new SimEntity(
                                new EntitySnapshot(
                                    ObjectId: extraObjId,
                                    DataId: wt.DataId,
                                    Category: CombatEntityCategory.Hostile,
                                    PositionYalms: new Vector3(extraPosXZ.X, 0f, extraPosXZ.Y),
                                    HitboxRadiusYalms: wt.HitboxRadiusYalms,
                                    FacingRadians: extra.RotationRad ?? item.Facing,
                                    IsMoving: false,
                                    IsCasting: true,
                                    CastActionId: extra.ActionId,
                                    CastRemainingMs: Math.Max(0L, extra.EndAtMs - frame.ElapsedMs),
                                    IsTargetable: false,
                                    IsHostile: true,
                                    IsDead: false,
                                    InCombat: true,
                                    CurrentHp: wt.MaxHp,
                                    MaxHp: wt.MaxHp,
                                    CurrentMp: null,
                                    MaxMp: null,
                                    CurrentTargetObjectId: null)
                                {
                                    IsBoss = false,
                                    ObjectKind = EntityObjectKind.BattleNpc,
                                    CastLocation = extra.LocationXZ is { } ecl
                                        ? new Vector3(ecl.X, 0f, ecl.Y)
                                        : null,
                                    CastRotation = extra.RotationRad,
                                    CastTotalMs = extra.TotalMs,
                                    CastTargetObjectId = extra.TargetObjectId,
                                },
                                wt.Name));
                        }
                    }
                }
            }

            _world.SetEntities(CollectionsMarshal.AsSpan(_simEntities));
            _enemyListIds.Clear();
            for (var i = 0; i < _simEntities.Count && _enemyListIds.Count < MaxReplayHostileInCombat; i++)
            {
                var snap = _simEntities[i].Snapshot;
                if (snap.IsHostile == true && snap.IsDead != true && snap.InCombat == true)
                    _enemyListIds.Add(snap.ObjectId);
            }
            // 显式写入敌对列表（仅包含战斗中且存活的敌方实体），防止 >64 个非战斗辅助克隆体溢出 CombatFramePublisher 默认容量导致整场跳帧。
            _world.SetEnemyList(CollectionsMarshal.AsSpan(_enemyListIds));
            _world.SetParty(CollectionsMarshal.AsSpan(_simParty));

            // 仅在当前目标为空或已失活/不可选中时才回填目标，尊重 TargetSelectorService / 时间轴 RequestTarget / LazyTurret。
            var currentTargetValid = false;
            if (_world.CurrentTargetObjectId is { } curTargetId && curTargetId != 0UL)
            {
                for (var i = 0; i < _simEntities.Count; i++)
                {
                    var snap = _simEntities[i].Snapshot;
                    if (snap.ObjectId == curTargetId)
                    {
                        currentTargetValid = snap.IsTargetable == true && snap.IsDead != true && snap.IsHostile == true;
                        break;
                    }
                }
            }

            if (!currentTargetValid)
            {
                var fallbackTarget = (frame.PrimaryBoss is not null && frame.PrimaryBossTargetable)
                    ? frame.PrimaryBoss.ObjectId
                    : primaryHostile?.ObjectId;
                _world.SetCurrentTarget(fallbackTarget);
            }

            // 同步队友团辅状态到 SimulatedCombatWorld（目标易伤施于 Boss，友方团辅施于玩家）。
            var primaryTargetObjId = (frame.PrimaryBoss is not null && frame.PrimaryBossTargetable
                ? frame.PrimaryBoss.ObjectId
                : primaryHostile?.ObjectId) ?? frame.PrimaryBoss?.ObjectId ?? 0UL;
            foreach (var wb in _filteredRaidBuffs)
            {
                var shouldBeActive = frame.ElapsedMs >= wb.StartMs && frame.ElapsedMs <= wb.EndMs;
                if (wb.IsTargetDebuff)
                {
                    if (primaryTargetObjId == 0UL)
                        continue;
                    var key = (primaryTargetObjId, wb.StatusId);
                    if (shouldBeActive && _activeRaidBuffKeys.Add(key))
                        _world.ApplyNpcStatus(primaryTargetObjId, wb.StatusId, (ulong)Math.Max(1L, wb.SourceActorId), Math.Max(500L, wb.EndMs - frame.ElapsedMs), 1);
                    else if (!shouldBeActive && _activeRaidBuffKeys.Remove(key))
                        _world.RemoveNpcStatus(primaryTargetObjId, wb.StatusId);
                }
                else
                {
                    var key = (_selfObjectId, wb.StatusId);
                    if (shouldBeActive && _activeRaidBuffKeys.Add(key))
                        _world.ApplyPlayerStatus(wb.StatusId, Math.Max(500L, wb.EndMs - frame.ElapsedMs), 1);
                    else if (!shouldBeActive && _activeRaidBuffKeys.Remove(key))
                        _world.RemovePlayerStatus(wb.StatusId);
                }
            }
        }
    }

    /// <summary>计算 Helper 实体的回放渲染标志：不可选中且未施法且活动窗外返回隐藏标志 <c>0x800</c>。</summary>
    public static int? ResolveHelperRenderFlags(
        ReplayEntityKind kind,
        bool aliveAndTargetable,
        bool isCasting,
        long[] sortedActivityTimestamps,
        long elapsedMs)
    {
        if (kind != ReplayEntityKind.Helper || aliveAndTargetable || isCasting)
            return null;

        return HasTimestampInWindow(sortedActivityTimestamps, elapsedMs - 12_000L, elapsedMs + 2_000L)
            ? null
            : 0x800;
    }

    private static bool IsKnockbackPreImageHazard(in HazardPrimitive primitive, uint ruleId) =>
        primitive.Kind == HazardKind.KnockbackPreImage || (ruleId & 0xFFFF_0000u) == 0x4B42_0000u;

    /// <summary>构建每个 Helper 实体的有序活动时间戳索引（轨迹点 + 读条/结算事件），用于休眠可见性判定。</summary>
    private static Dictionary<long, long[]> BuildHelperActivityIndex(
        IReadOnlyList<ReplayActorTrack> worldTracks,
        IReadOnlyList<ReplayTimelineEvent> events)
    {
        var temp = new Dictionary<long, List<long>>();
        for (var i = 0; i < worldTracks.Count; i++)
        {
            var track = worldTracks[i];
            if (track.Kind != ReplayEntityKind.Helper)
                continue;

            var list = new List<long>(track.Waypoints.Count);
            for (var w = 0; w < track.Waypoints.Count; w++)
                list.Add(track.Waypoints[w].AtMs);
            temp[track.ActorId] = list;
        }

        if (temp.Count == 0)
            return new Dictionary<long, long[]>();

        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Kind is ReplayTimelineEventKind.CastStarted or ReplayTimelineEventKind.ActionEffect
                && temp.TryGetValue(ev.SourceActorId, out var list))
            {
                list.Add(ev.AtMs);
            }
        }

        var result = new Dictionary<long, long[]>(temp.Count);
        foreach (var kv in temp)
        {
            var list = kv.Value;
            if (list.Count == 0)
            {
                result[kv.Key] = [];
                continue;
            }

            list.Sort();
            var arr = list.ToArray();
            result[kv.Key] = arr;
        }

        return result;
    }

    private static bool HasTimestampInWindow(long[] sortedTimestamps, long minMs, long maxMs)
    {
        if (sortedTimestamps.Length == 0 || minMs > maxMs)
            return false;

        var idx = Array.BinarySearch(sortedTimestamps, minMs);
        if (idx >= 0)
            return true;

        var insert = ~idx;
        return insert < sortedTimestamps.Length && sortedTimestamps[insert] <= maxMs;
    }

    private static bool TryResolveSimEntityTarget(
        List<SimEntity> simEntities,
        ulong targetObjectId,
        out Vector2 posXZ,
        out float hitboxRadius)
    {
        posXZ = default;
        hitboxRadius = 0f;
        if (targetObjectId == 0UL)
            return false;

        for (var i = 0; i < simEntities.Count; i++)
        {
            var snap = simEntities[i].Snapshot;
            if (snap.ObjectId == targetObjectId && snap.PositionYalms is { } pos3D)
            {
                posXZ = new Vector2(pos3D.X, pos3D.Z);
                hitboxRadius = snap.HitboxRadiusYalms ?? 0f;
                return true;
            }
        }

        return false;
    }

    private static void SampleActorMeta(ReplayActorTrack track, long atMs, out uint renderFlags, out uint battleNpcNameId)
    {
        renderFlags = track.RenderFlags;
        battleNpcNameId = track.BattleNpcNameId;
        var wps = track.Waypoints;
        if (wps.Count == 0)
            return;

        ReplayActorWaypoint wp;
        if (atMs <= wps[0].AtMs || wps.Count == 1)
        {
            wp = wps[0];
        }
        else if (atMs >= wps[^1].AtMs)
        {
            wp = wps[^1];
        }
        else
        {
            var lo = 0;
            var hi = wps.Count - 1;
            while (lo + 1 < hi)
            {
                var mid = lo + ((hi - lo) >> 1);
                if (wps[mid].AtMs <= atMs)
                    lo = mid;
                else
                    hi = mid;
            }
            wp = wps[lo];
        }

        if (wp.RenderFlags != 0u)
            renderFlags = wp.RenderFlags;
        if (wp.BattleNpcNameId != 0u)
            battleNpcNameId = wp.BattleNpcNameId;
    }
}
