using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Fate;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using GameObjectId = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectId;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using VisibilityFlags = FFXIVClientStructs.FFXIV.Client.Game.Object.VisibilityFlags;

namespace AEAssist4.Framework.MemApi;

// 战斗帧快照源适配器（把 MemApi 数据组装为 CombatFrame 的原始采样面）。
[Service(typeof(ICombatFrameSnapshotSource))]
internal sealed class MemApiCombatFrameSnapshotSource(
    IClientState clientState,
    IPlayerState playerState,
    IObjectTable objectTable,
    IPartyList partyList,
    ITargetManager targetManager,
    ICondition condition,
    IMemApiJobGauge jobGauges,
    IMemApiCountdown countdown,
    IMemApiDuty duty,
    IMemApiAction actions,
    IMemApiCombat combat,
    IMemApiTarget target,
    IPotionItemResolver potions,
    IClock clock,
    IMemApiData data,
    Configuration? configuration = null,
    IMemApiCombatEventCapture? eventCapture = null,
    NativeDutyHelpers.EntityIdReader? dutyHelperIdReader = null) : ICombatFrameSnapshotSource, IDisposable
{
    private const ushort DiffEventOrdinal = 3;
    private const long CastFinishRemainingThresholdMs = 500;
    private const long CancelledCastMemoryMs = 5_000;
    private const int MaxPendingDiffEvents = 512;

    private readonly IMemApiCombatEventCapture? _eventCapture = eventCapture;
    private bool _eventCaptureStarted;
    private bool _wasLoggedIn;
    private bool _engagedBossThisFrame;
    private bool _dungeonBossActive;
    private uint _territoryId;
    private ulong _runtimeSessionId;
    private ulong _lastPlayerVelocityId;
    private Vector3 _lastPlayerVelocityPos;
    private long _lastPlayerVelocityMs;
    private Vector3? _lastPlayerVelocity;
    // 避免同一帧反复查询 IMemApiCombat 时的接口虚调用与重复读 LocalPlayer。
    private readonly MemApiCombat? _nativeCombat = combat as MemApiCombat;
    // 单帧内由 TryCopyEntities 顺手收集的实体与映射，供同一帧内 ToSnapshot/TryCopyParty/TryCopyStatuses 复用，
    // 消费完或新帧开始即清空，绝不跨帧持留游戏对象引用。
    private readonly List<IGameObject> _frameObjects = new(256);
    private readonly List<IBattleChara> _frameBattleCharas = new(64);
    private readonly Dictionary<ulong, uint> _gameObjectToEntityId = new(256);
    private readonly Dictionary<uint, IBattleChara> _entityIdToBattleChara = new(64);
    private Dictionary<ulong, TrackedCastState> _previousCasts = new(64);
    private Dictionary<ulong, TrackedCastState> _currentCasts = new(64);
    private readonly Dictionary<(ulong ActorId, uint ActionId), long> _recentCancelledCasts = new(16);
    private Dictionary<StatusTrackKey, uint> _previousStatuses = new(256);
    private Dictionary<StatusTrackKey, uint> _currentStatuses = new(256);
    private readonly List<CombatEvent> _pendingDiffEvents = new(64);
    private readonly CombatEvent[] _captureScratch = new CombatEvent[MemApiCombatEventCapture.RingCapacity];
    private readonly CombatEvent[] _mergeScratch = new CombatEvent[1 + MemApiCombatEventCapture.RingCapacity + MaxPendingDiffEvents];
    private readonly List<(ulong ActorId, uint ActionId)> _expiredCancelledKeys = new(16);
    private ulong _nextDiffSequence = 1;
    private bool _diffOverflowed;
    private bool _copiedPendingAction;
    private int _copiedCaptureCount;
    private int _copiedDiffCount;
    private bool _battleCharasCaptured;
    private bool _skipHeavyWhenIdle;
    private bool _trustActiveSampling;

    private readonly record struct TrackedCastState(
        uint ActionId,
        long RemainingMs,
        ulong? TargetObjectId,
        System.Numerics.Vector3? CastLocation);

    private readonly record struct StatusTrackKey(ulong ActorId, uint StatusId, ulong SourceId);

    private static readonly Comparison<CombatEvent> EventComparison = CompareEvents;

    private static int CompareEvents(CombatEvent left, CombatEvent right)
    {
        var cmp = left.ObservedAtMs.CompareTo(right.ObservedAtMs);
        if (cmp != 0)
            return cmp;
        cmp = left.SourceOrdinal.CompareTo(right.SourceOrdinal);
        return cmp != 0 ? cmp : left.SourceSequence.CompareTo(right.SourceSequence);
    }

    internal void SetIdleSampling(bool skipHeavy) => _skipHeavyWhenIdle = skipHeavy;

    /// <summary>抑制脱战空闲降频采样（副本自动化或机制求解器运行期保持实体与队伍帧连续）。</summary>
    internal void SetTrustActiveSampling(bool active) => _trustActiveSampling = active;

    private bool ShouldSkipHeavySampling() =>
        !_trustActiveSampling && _skipHeavyWhenIdle && !condition[ConditionFlag.InCombat] && !countdown.IsActive();

    // 战斗帧时间轴唯一来源：插件级单调时钟（毫秒），避免自开机计时的九位数难以阅读。
    public long MonotonicTimeMs => clock.ElapsedMs;

    public CombatFrameHeader ReadHeader(long sampledAtMs)
    {
        ClearFrameCaches();
        _engagedBossThisFrame = false;
        if (clientState.IsLoggedIn != _wasLoggedIn)
        {
            _wasLoggedIn = clientState.IsLoggedIn;
            _runtimeSessionId++;
            _dungeonBossActive = false;
            _userTargetInitialized = false;
            ResetEdgeTrackingState();
        }

        var territoryId = clientState.TerritoryType;
        if (territoryId != _territoryId)
        {
            _territoryId = territoryId;
            _dungeonBossActive = false;
            _userTargetInitialized = false;
            ResetEdgeTrackingState();
        }
        return new CombatFrameHeader(sampledAtMs, territoryId, _runtimeSessionId);
    }

    // combat.IsMoving() 不可读时返回 null，保留未知态而非压成 false（false 意味着可放技能）。
    public PlayerSnapshot? ReadPlayer()
    {
        var player = objectTable.LocalPlayer;
        if (player is null)
            return null;
        var cast = NativeBattleCast.Read(player.Address);
        var jobId = ToJobId(player.ClassJob.RowId);
        var isMoving = combat.IsMoving();
        var nowMs = clock is not null ? clock.ElapsedMs : 0L;
        var velocity = SamplePlayerVelocity(player.EntityId, player.Position, nowMs, isMoving);
        return new PlayerSnapshot(player.EntityId, jobId, player.Level, player.Position, player.Rotation,
            player.CurrentHp, player.MaxHp, player.CurrentMp, player.MaxMp, isMoving, cast?.IsCasting,
            CastingActionId(cast), CastRemainingMs(cast, local: true),
            player.CurrentHp == 0, condition[ConditionFlag.InCombat], targetManager.Target?.EntityId)
        {
            Role = ToJobRole(jobId, MemApiCombat.ReadClassJobRole(player.ClassJob)),
            HitboxRadiusYalms = player.HitboxRadius,
            VelocityYalmsPerSecond = velocity,
            Combo = actions.ReadCombo(),
            ShieldPercent = player.ShieldPercentage
        };
    }

    private Vector3? SamplePlayerVelocity(ulong entityId, Vector3 position, long nowMs, bool? isMoving)
    {
        if (isMoving != true)
        {
            _lastPlayerVelocityId = entityId;
            _lastPlayerVelocityPos = position;
            _lastPlayerVelocityMs = nowMs;
            _lastPlayerVelocity = Vector3.Zero;
            return Vector3.Zero;
        }

        if (_lastPlayerVelocityId == entityId && nowMs >= _lastPlayerVelocityMs)
        {
            var dtMs = nowMs - _lastPlayerVelocityMs;
            if (dtMs is >= 20 and <= 500)
            {
                var dtSec = dtMs / 1000f;
                var vel = (position - _lastPlayerVelocityPos) / dtSec;
                var horizSpeedSq = vel.X * vel.X + vel.Z * vel.Z;
                _lastPlayerVelocity = float.IsFinite(horizSpeedSq) && horizSpeedSq <= 20f * 20f
                    ? new Vector3(vel.X, 0f, vel.Z)
                    : Vector3.Zero;
                _lastPlayerVelocityPos = position;
                _lastPlayerVelocityMs = nowMs;
            }
            else if (dtMs > 500)
            {
                _lastPlayerVelocityPos = position;
                _lastPlayerVelocityMs = nowMs;
                _lastPlayerVelocity = null;
            }

            return _lastPlayerVelocity;
        }

        _lastPlayerVelocityId = entityId;
        _lastPlayerVelocityPos = position;
        _lastPlayerVelocityMs = nowMs;
        _lastPlayerVelocity = null;
        return null;
    }

    public bool TryReadCurrentTarget(out CurrentTargetSnapshot target)
    {
        if (!clientState.IsLoggedIn || objectTable.LocalPlayer == null) { target = default; return false; }
        target = new CurrentTargetSnapshot(targetManager.Target?.EntityId);
        return true;
    }

    public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
    {
        ClearFrameCaches();
        if (ShouldSkipHeavySampling())
        {
            _previousCasts.Clear();
            count = 0;
            return true;
        }

        var nowMs = clock is not null ? clock.ElapsedMs : 0L;
        var localPlayer = objectTable.LocalPlayer;
        var localPlayerId = localPlayer?.EntityId;
        var localPlayerMaxHp = localPlayer?.MaxHp ?? 0;
        // 帧头一次性把本地玩家与小队成员 EntityId 抄到栈上，避免在实体循环里反复读 LocalPlayer 与 O(N*P) 扫 partyList。
        Span<ulong> partyIds = stackalloc ulong[16];
        var partyCount = CollectPartyIds(localPlayerId, partyIds);
        var activePartyIds = partyIds[..partyCount];
        var targetMarkers = ReadTargetMarkers();
        try
        {
            foreach (var gameObject in objectTable)
            {
                if (gameObject == null)
                    continue;
                _frameObjects.Add(gameObject);
                var entityId = gameObject.EntityId;
                if (gameObject is IBattleChara battleChara)
                {
                    _frameBattleCharas.Add(battleChara);
                    if (entityId is > 0 and not 0xE0000000)
                        _entityIdToBattleChara[entityId] = battleChara;
                }
                var gameObjectId = gameObject.GameObjectId;
                if (gameObjectId != 0 && entityId is > 0 and not 0xE0000000)
                    _gameObjectToEntityId[gameObjectId] = entityId;
            }

            count = _frameObjects.Count;
            var copyCount = Math.Min(count, destination.Length);
            var isPvp = duty?.IsPvP() == true;
            _currentCasts.Clear();
            for (var index = 0; index < copyCount; index++)
            {
                var obj = _frameObjects[index];
                var snapshot = ToSnapshot(obj, localPlayerId, localPlayerMaxHp, targetMarkers, activePartyIds, useFrameMap: true, isPvp);
                destination[index] = snapshot;
                // 暂不可选时攻击探针可能失败，此时也接受战斗 NPC 的原生敌对标志。
                if (snapshot is { IsBoss: true, IsDummy: false, InCombat: true, IsDead: false }
                    && obj is IBattleChara { ObjectKind: ObjectKind.BattleNpc } npc
                    && (snapshot.IsHostile == true || (npc.StatusFlags & StatusFlags.Hostile) != 0))
                    _engagedBossThisFrame = true;

                // 不可选中的非玩家 BattleNpc（隐形机制助手/场外龙/分身等）可能因攻击探针失败被分类为 Friendly，
                // 但非小队所有的读条仍须纳入敌方读条差分，避免 DiffEnemyCasts 与机制感知全盲。
                var isHostileOrHelperBattleNpc = snapshot.Category == CombatEntityCategory.Hostile
                    || (snapshot.Category != CombatEntityCategory.PartyMember
                        && obj.ObjectKind == ObjectKind.BattleNpc
                        && (!obj.IsTargetable
                            || (obj is IBattleChara battleNpc && (battleNpc.StatusFlags & StatusFlags.Hostile) != 0))
                        && !ContainsPartyMember(activePartyIds, obj.OwnerId));

                if (isHostileOrHelperBattleNpc
                    && snapshot.ObjectId is > 0 and not 0xE0000000
                    && snapshot.IsCasting == true
                    && snapshot.CastActionId is > 0 and var castActionId)
                {
                    _currentCasts[snapshot.ObjectId] = new TrackedCastState(
                        castActionId,
                        snapshot.CastRemainingMs ?? 0,
                        snapshot.CastTargetObjectId,
                        snapshot.CastLocation);
                }
            }

            DiffEnemyCasts(nowMs);
            _battleCharasCaptured = true;
            return true;
        }
        finally
        {
            _frameObjects.Clear();
        }
    }

    public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity)
    {
        if (objectId is > 0 and <= uint.MaxValue && objectTable.SearchByEntityId((uint)objectId) is { } gameObject)
        {
            var localPlayer = objectTable.LocalPlayer;
            var localPlayerId = localPlayer?.EntityId;
            var localPlayerMaxHp = localPlayer?.MaxHp ?? 0;
            Span<ulong> partyIds = stackalloc ulong[16];
            var partyCount = CollectPartyIds(localPlayerId, partyIds);
            entity = ToSnapshot(gameObject, localPlayerId, localPlayerMaxHp, ReadTargetMarkers(), partyIds[..partyCount], useFrameMap: false, isPvp: duty?.IsPvP() == true);
            return true;
        }

        entity = default;
        return false;
    }

    public bool TryReadOwnedObjectPosition(uint dataId, out System.Numerics.Vector3 position)
    {
        if (dataId != 0
            && objectTable.LocalPlayer is { EntityId: > 0 and not 0xE0000000 and var localPlayerId })
        {
            foreach (var gameObject in objectTable)
            {
                if (gameObject != null && gameObject.BaseId == dataId && gameObject.OwnerId == localPlayerId)
                {
                    position = gameObject.Position;
                    return true;
                }
            }
        }

        position = default;
        return false;
    }

    public bool TryReadEntityName(ulong objectId, out string? name)
    {
        if (objectId is > 0 and <= uint.MaxValue
            && objectTable.SearchByEntityId((uint)objectId) is { } gameObject)
        {
            var text = gameObject.Name.TextValue;
            if (!string.IsNullOrWhiteSpace(text))
            {
                name = text;
                return true;
            }
        }

        name = null;
        return false;
    }

    public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
    {
        count = 0;
        if (ShouldSkipHeavySampling())
            return true;

        var localPlayer = objectTable.LocalPlayer;
        var localPlayerId = localPlayer?.EntityId;
        Span<ulong> partyIds = stackalloc ulong[16];
        const int maxPartySize = 8;
        var length = partyList.Length;
        if (length > maxPartySize)
            return false;

        var occupiedSlots = 0;
        for (var index = 0; index < length; index++)
        {
            var member = partyList[index];
            if (member is not { EntityId: > 0 and not 0xE0000000 and var id })
                continue;
            occupiedSlots |= 1 << index;
            partyIds[count] = id;
            if (count < destination.Length)
            {
                var character = _battleCharasCaptured
                    ? (_entityIdToBattleChara.TryGetValue(id, out var battle) ? battle : null)
                    : member.GameObject as ICharacter;
                destination[count] = ToPartyMember((byte)(index + 1), id, character, id == localPlayerId);
            }
            count++;
        }

        // 单人时以玩家自身作为 1 号小队成员兜底，保证 PartySlot 目标可用（所以槽位是从 1 数起的）。
        if (count == 0 && localPlayerId is > 0 and not 0xE0000000 and var selfId)
        {
            occupiedSlots = 1;
            partyIds[0] = selfId;
            if (!destination.IsEmpty)
                destination[0] = ToPartyMember(1, selfId, localPlayer, local: true);
            count = 1;
        }

        var firstBuddy = count;
        count = AppendBattleBuddies(partyIds, count);
        if (count > destination.Length)
            return true;
        if (count > maxPartySize)
            return false;

        // 保留真人队员的槽位。队尾放不下全部亲信时，按顺序使用空槽。
        var nextIndex = Math.Max(length, firstBuddy);
        if (nextIndex + count - firstBuddy > maxPartySize)
            nextIndex = 0;
        for (var i = firstBuddy; i < count; i++)
        {
            while ((occupiedSlots & (1 << nextIndex)) != 0)
                nextIndex++;
            var id = (uint)partyIds[i];
            var character = _battleCharasCaptured
                ? (_entityIdToBattleChara.TryGetValue(id, out var battle) ? battle : null)
                : objectTable.SearchByEntityId(id) as ICharacter;
            destination[i] = ToPartyMember((byte)(nextIndex + 1), id, character, local: false, isNpcBuddy: true);
            nextIndex++;
        }

        return true;
    }

    private static PartyMemberSnapshot ToPartyMember(byte slot, uint id, ICharacter? character, bool local, bool isNpcBuddy = false)
    {
        // 读条事实在 IBattleChara 上，位置/朝向/hitbox/职业在 ICharacter 上，两边都从同一个对象读。
        var cast = character is IBattleChara battle ? NativeBattleCast.Read(battle.Address) : null;
        var classJob = character?.ClassJob;
        var currentHp = character?.CurrentHp;
        var jobId = classJob is { } job ? ToJobId(job.RowId) : null;
        return new PartyMemberSnapshot(slot, id, jobId,
            character?.Level, currentHp, character?.MaxHp, character?.CurrentMp, character?.MaxMp, currentHp == 0)
        {
            Role = classJob is { } row ? ToJobRole(jobId, MemApiCombat.ReadClassJobRole(row)) : null,
            PositionYalms = character?.Position,
            FacingRadians = character?.Rotation,
            HitboxRadiusYalms = character?.HitboxRadius,
            IsCasting = cast?.IsCasting,
            CastActionId = CastingActionId(cast),
            CastRemainingMs = CastRemainingMs(cast, local),
            IsTargetable = character?.IsTargetable,
            ShieldPercent = character?.ShieldPercentage,
            IsNpcBuddy = isNpcBuddy
        };
    }

    public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
    {
        count = 0;
        if (ShouldSkipHeavySampling())
        {
            _frameBattleCharas.Clear();
            _entityIdToBattleChara.Clear();
            _battleCharasCaptured = false;
            _previousStatuses.Clear();
            return true;
        }

        var nowMs = clock is not null ? clock.ElapsedMs : 0L;
        _currentStatuses.Clear();
        if (_battleCharasCaptured)
        {
            try
            {
                for (var index = 0; index < _frameBattleCharas.Count; index++)
                    CopyCharacterStatuses(_frameBattleCharas[index], destination, ref count);
            }
            finally
            {
                _frameBattleCharas.Clear();
                _entityIdToBattleChara.Clear();
                _battleCharasCaptured = false;
            }
            DiffStatuses(nowMs);
            return true;
        }

        foreach (var gameObject in objectTable)
        {
            if (gameObject is IBattleChara character)
                CopyCharacterStatuses(character, destination, ref count);
        }
        DiffStatuses(nowMs);
        return true;
    }

    private void CopyCharacterStatuses(IBattleChara character, Span<StatusSnapshot> destination, ref int count)
    {
        if (!NativeBattleStatuses.TryRead(character.Address, out var manager))
            return;

        var actorId = character.EntityId;
        foreach (ref readonly var status in manager.Status)
        {
            if (status.StatusId == 0) continue;
            var sourceId = status.SourceObject.ObjectId;
            var sanitizedSource = sourceId == 0xE0000000 ? 0u : sourceId;
            var stacks = (byte)Math.Min(status.Param, byte.MaxValue);
            var trackKey = new StatusTrackKey(actorId, status.StatusId, sanitizedSource);
            if (!_currentStatuses.TryGetValue(trackKey, out var existingStacks) || stacks > existingStacks)
                _currentStatuses[trackKey] = stacks;

            if (count < destination.Length)
            {
                // 可驱散是游戏 Status 表的属性，同一 StatusId 的表值不会变，按 id 记一份：
                // 不记就等于每帧对每条状态查一次表（状态表容量是 512）。读不到表值时报 null。
                if (!_dispellableByStatus.TryGetValue(status.StatusId, out var canDispel))
                {
                    canDispel = data.GetStatusCanDispel(status.StatusId);
                    _dispellableByStatus[status.StatusId] = canDispel;
                }
                destination[count] = new StatusSnapshot(actorId, status.StatusId,
                    sanitizedSource == 0 ? null : sanitizedSource,
                    float.IsFinite(status.RemainingTime) && MathF.Abs(status.RemainingTime) < long.MaxValue / 1000f
                        ? (long)(MathF.Abs(status.RemainingTime) * 1000f) : 0L,
                    stacks)
                {
                    CanDispel = canDispel,
                    ExtraParam = status.Param
                };
            }
            count++;
        }
    }

    // 本来源在事件批里的固定序号位。序号本身由游戏维护，这里只标记"这批事件来自玩家动作序号"。
    private const ushort ActionSequenceEventOrdinal = 1;

    // 已观测到、但还没被投递出去的动作事件。
    private CombatEvent? _pendingAction;

    // "序号推进了但反查不出动作"的累计次数与它的限流门控。计数器是给人读的：`total` 直接进警告行。
    private long _identityMissCount;
    private LogChangeGate _identityMissGate;

    // 同一类少报每 3 秒最多留一行（后面压掉多少条写在 `suppressed` 里）。
    private const int IdentityMissLogPeriodMs = 3_000;

    internal long IdentityMissCount => _identityMissCount;

    // 玩家动作事件来源：游戏的动作序号推进即"这个窗口里确实用掉了一个动作"。
    // 序号是游戏自己维护的真实观测，不是宿主合成出来的——所以这里可以报 Complete/空批，
    // 而不是像没有来源时那样报 Unavailable。
    public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
    {
        if (!_eventCaptureStarted && _eventCapture is not null)
        {
            _eventCaptureStarted = true;
            _eventCapture.Start();
        }

        ActionSequenceRead? actionRead = null;
        if (actions is not null)
        {
            var read = actions.ReadActionSequence();
            if (!read.Available)
            {
                loss = new(EventLossKind.Unavailable, "ActionManagerUnavailable");
                return 0;
            }
            actionRead = read;
        }

        var captureCount = 0;
        var captureOverflowed = false;
        if (_eventCapture is not null)
        {
            captureCount = _eventCapture.CopyPendingEvents(_captureScratch, out captureOverflowed);
            for (var i = 0; i < captureCount; i++)
            {
                ref readonly var ev = ref _captureScratch[i];
                if (ev.Kind == CombatEventKind.CastCancelled && ev.ActorObjectId != 0)
                    _recentCancelledCasts[(ev.ActorObjectId, ev.ActionId)] = ev.ObservedAtMs;
            }
        }

        if (actionRead is { Advanced: true } advancedRead)
        {
            var localPlayerId = objectTable?.LocalPlayer?.EntityId;
            // 序号推进但反查不出动作 ID 时不产事件，但需限流留痕以区分"游戏未执行"与"执行了但未识别"。
            // 注意 reason=NoGroupChanged 亦可能源于 ACR 停摆期间玩家手动或原生触发动作；自动攻击（7/8）不引发复唱组变化，属正常现象。
            if (advancedRead.ActionId == 0)
            {
                if (!HasLocalAutoAttackEffect(_captureScratch.AsSpan(0, captureCount), localPlayerId))
                {
                    _identityMissCount++;
                    var nowMs = clock is not null ? clock.ElapsedMs : windowEndMs;
                    if (_identityMissGate.ShouldLog(0, nowMs, IdentityMissLogPeriodMs, out var suppressed))
                        CoreLogger.Warning($"Action identity miss: sequence={advancedRead.Sequence} total={_identityMissCount} suppressed={suppressed} reason=NoGroupChanged");
                }
            }
            else if (localPlayerId is { } playerId)
            {
                _pendingAction = new CombatEvent(CombatEventKind.RequestAccepted, playerId, advancedRead.ActionId,
                    windowEndMs, ActionSequenceEventOrdinal, advancedRead.Sequence);
            }
        }

        var total = 0;
        if (_pendingAction is { } pendingAction)
            _mergeScratch[total++] = pendingAction;
        for (var i = 0; i < captureCount; i++)
            _mergeScratch[total++] = _captureScratch[i];
        for (var i = 0; i < _pendingDiffEvents.Count && total < _mergeScratch.Length; i++)
            _mergeScratch[total++] = _pendingDiffEvents[i];

        if (total > 1)
            _mergeScratch.AsSpan(0, total).Sort(EventComparison);

        var copied = Math.Min(total, destination.Length);
        _copiedPendingAction = false;
        _copiedCaptureCount = 0;
        _copiedDiffCount = 0;
        for (var i = 0; i < copied; i++)
        {
            var ev = _mergeScratch[i];
            destination[i] = ev;
            switch (ev.SourceOrdinal)
            {
                case ActionSequenceEventOrdinal:
                    _copiedPendingAction = true;
                    break;
                case MemApiCombatEventCapture.CaptureSourceOrdinal:
                    _copiedCaptureCount++;
                    break;
                case DiffEventOrdinal:
                    _copiedDiffCount++;
                    break;
            }
        }

        if (captureOverflowed)
            loss = new(EventLossKind.Partial, "RingBufferOverflow");
        else if (_diffOverflowed)
            loss = new(EventLossKind.Partial, "DiffBufferOverflow");
        else if (total > destination.Length)
            loss = new(EventLossKind.Partial, "DestinationTruncated");
        else
            loss = new(EventLossKind.Complete, null);

        return copied;
    }

    // 帧确实发布出去才清：CopyEvents 在本帧被判定跳帧之前就会跑，若那时就消费掉，
    // 一次来源抖动就永久丢掉一次动作确认。
    public void OnPublished()
    {
        if (_copiedPendingAction)
            _pendingAction = null;
        if (_copiedCaptureCount > 0)
            _eventCapture?.AdvancePublished(_copiedCaptureCount);
        if (_copiedDiffCount > 0)
        {
            var removeCount = Math.Min(_copiedDiffCount, _pendingDiffEvents.Count);
            _pendingDiffEvents.RemoveRange(0, removeCount);
            _diffOverflowed = false;
        }
        _copiedPendingAction = false;
        _copiedCaptureCount = 0;
        _copiedDiffCount = 0;
        ClearFrameCaches();
    }

    private static bool HasLocalAutoAttackEffect(ReadOnlySpan<CombatEvent> captured, uint? localPlayerId)
    {
        if (localPlayerId is not { } playerId || playerId == 0)
            return false;
        for (var i = 0; i < captured.Length; i++)
        {
            ref readonly var ev = ref captured[i];
            if (ev.Kind == CombatEventKind.ActionEffect
                && ev.ActorObjectId == playerId
                && ev.ActionId is 7 or 8)
                return true;
        }
        return false;
    }

    public void Dispose()
    {
        if (_eventCaptureStarted)
        {
            _eventCaptureStarted = false;
            _eventCapture?.Stop();
        }
        ResetEdgeTrackingState();
        ClearFrameCaches();
    }

    private void ResetEdgeTrackingState()
    {
        _previousCasts.Clear();
        _currentCasts.Clear();
        _recentCancelledCasts.Clear();
        _previousStatuses.Clear();
        _currentStatuses.Clear();
        _pendingDiffEvents.Clear();
        _diffOverflowed = false;
        _copiedPendingAction = false;
        _copiedCaptureCount = 0;
        _copiedDiffCount = 0;
        _lastPlayerVelocityId = 0;
        _lastPlayerVelocity = null;
        _combatStartedAtMs = null;
        if (_eventCapture is MemApiCombatEventCapture capture)
            capture.ClearLastCasts();
    }

    private void DiffEnemyCasts(long nowMs)
    {
        PruneExpiredCancelledCasts(nowMs);

        foreach (var (actorId, current) in _currentCasts)
        {
            if (!_previousCasts.TryGetValue(actorId, out var prev))
            {
                EnqueueDiffEvent(new CombatEvent(
                    CombatEventKind.CastStarted, actorId, current.ActionId, nowMs,
                    DiffEventOrdinal, _nextDiffSequence++, current.TargetObjectId)
                {
                    EffectPositionYalms = current.CastLocation
                });
            }
            else if (prev.ActionId != current.ActionId)
            {
                EmitDisappearedCast(actorId, prev, nowMs);
                EnqueueDiffEvent(new CombatEvent(
                    CombatEventKind.CastStarted, actorId, current.ActionId, nowMs,
                    DiffEventOrdinal, _nextDiffSequence++, current.TargetObjectId)
                {
                    EffectPositionYalms = current.CastLocation
                });
            }
        }

        foreach (var (actorId, prev) in _previousCasts)
        {
            if (!_currentCasts.ContainsKey(actorId))
                EmitDisappearedCast(actorId, prev, nowMs);
        }

        (_previousCasts, _currentCasts) = (_currentCasts, _previousCasts);
        _currentCasts.Clear();
    }

    private void EmitDisappearedCast(ulong actorId, in TrackedCastState prev, long nowMs)
    {
        if (_recentCancelledCasts.Remove((actorId, prev.ActionId)))
            return;

        var kind = prev.RemainingMs <= CastFinishRemainingThresholdMs
            ? CombatEventKind.CastFinished
            : CombatEventKind.CastCancelled;
        EnqueueDiffEvent(new CombatEvent(
            kind, actorId, prev.ActionId, nowMs,
            DiffEventOrdinal, _nextDiffSequence++, prev.TargetObjectId));
    }

    private void PruneExpiredCancelledCasts(long nowMs)
    {
        if (_recentCancelledCasts.Count == 0)
            return;

        _expiredCancelledKeys.Clear();
        foreach (var (key, observedAtMs) in _recentCancelledCasts)
        {
            if (nowMs - observedAtMs > CancelledCastMemoryMs)
                _expiredCancelledKeys.Add(key);
        }
        for (var i = 0; i < _expiredCancelledKeys.Count; i++)
            _recentCancelledCasts.Remove(_expiredCancelledKeys[i]);
        _expiredCancelledKeys.Clear();
    }

    private void DiffStatuses(long nowMs)
    {
        foreach (var (key, stacks) in _currentStatuses)
        {
            if (!_previousStatuses.TryGetValue(key, out var prevStacks) || stacks > prevStacks)
            {
                // 保留无施法者/环境状态（SourceId == 0）的 0 语义，不再改写为宿主目标 ActorId，
                // 避免本地玩家踩场地毒池等环境 DoT 在遥测中被误判为友方自施加而丢弃。
                EnqueueDiffEvent(new CombatEvent(
                    CombatEventKind.StatusApplied, key.SourceId, key.StatusId, nowMs,
                    DiffEventOrdinal, _nextDiffSequence++, TargetObjectId: key.ActorId, AuxiliaryValue: stacks));
            }
        }

        foreach (var (key, _) in _previousStatuses)
        {
            if (!_currentStatuses.ContainsKey(key))
            {
                EnqueueDiffEvent(new CombatEvent(
                    CombatEventKind.StatusRemoved, key.SourceId, key.StatusId, nowMs,
                    DiffEventOrdinal, _nextDiffSequence++, TargetObjectId: key.ActorId));
            }
        }

        (_previousStatuses, _currentStatuses) = (_currentStatuses, _previousStatuses);
        _currentStatuses.Clear();
    }

    private void EnqueueDiffEvent(in CombatEvent ev)
    {
        if (_pendingDiffEvents.Count >= MaxPendingDiffEvents)
        {
            _pendingDiffEvents.RemoveAt(0);
            _diffOverflowed = true;
        }
        _pendingDiffEvents.Add(ev);
    }

    private void ClearFrameCaches()
    {
        _frameObjects.Clear();
        _frameBattleCharas.Clear();
        _gameObjectToEntityId.Clear();
        _entityIdToBattleChara.Clear();
        _battleCharasCaptured = false;
    }

    // 按当前职业装一份量谱载荷；分发与映射在 JobGaugeMapping（纯函数，能拿假来源测）。
    // 没有量谱分区的职业与读取失败都返回 false——帧照发，只是量谱缺失。
    public bool TryReadGauge(out JobGaugePayload gauge)
    {
        gauge = default;
        if (objectTable.LocalPlayer is not { } player) return false;
        if (ToJobId(player.ClassJob.RowId) is not { } job) return false;
        return JobGaugeMapping.TryBuild(job, jobGauges, out gauge);
    }

    public bool TryReadEncounter(out EncounterSnapshot encounter)
    {
        if (!clientState.IsLoggedIn) { encounter = default; return false; }
        long? countdownMs = null;
        if (countdown.IsActive())
        {
            var remaining = countdown.TimeRemaining();
            if (float.IsFinite(remaining) && remaining >= 0) countdownMs = (long)(remaining * 1000);
        }
        var info = duty.DutyInfo();
        var inCombat = condition[ConditionFlag.InCombat];
        // 从客户端玩家状态读实际同步结果，也覆盖不走副本匹配表的同步（如 FATE）。
        bool? isLevelSynced = playerState.IsLoaded ? playerState.IsLevelSynced : null;
        var effectiveLevel = isLevelSynced == true ? playerState.EffectiveLevel : 0;
        byte? syncLevel = effectiveLevel is > 0 and <= byte.MaxValue ? (byte)effectiveLevel : null;
        var betweenAreas = condition[ConditionFlag.BetweenAreas];
        bool? isDungeon = info is { ContentType.IsValid: true } content ? content.ContentType.RowId == DungeonContentType : null;
        var bossBattle = ResolveBossBattle(isDungeon, duty.InBossBattle(), inCombat, betweenAreas || condition[ConditionFlag.BetweenAreas51],
            ref _dungeonBossActive, _engagedBossThisFrame);
        encounter = new EncounterSnapshot(inCombat, CombatElapsedMs(inCombat), countdownMs, clientState.TerritoryType,
            info?.RowId, duty.IsOver() ? DutyState.Complete : duty.IsBoundByDuty() ? DutyState.InProgress : DutyState.None,
            duty.GetWeatherId(), duty.IsPvP(), duty.IsHighEndDuty(), isLevelSynced, syncLevel)
        {
            // BoundByDuty 不能区分迷宫拉怪与首领；其他副本仍沿用原判定。
            InBossBattle = bossBattle,
            InMission = duty.InMission(),
            InDeepDungeon = duty.InDeepDungeon(),
            // 宿主自己就用它 gate 整条执行链；作者拿到它才能解释"这帧为什么什么都没发生"。
            IsBetweenAreas = betweenAreas,
            IsDutyStarted = duty.IsDutyStarted(),
            IsDungeon = isDungeon,
            ActiveFateId = !betweenAreas && !condition[ConditionFlag.BetweenAreas51]
                ? ReadActiveFateId() : null
        };
        return true;
    }

    // 首领转阶段可从实体表消失；同一场战斗保留已确认的首领状态。
    internal static bool ResolveBossBattle(bool? isDungeon, bool dutyBattle, bool inCombat, bool betweenAreas,
        ref bool dungeonBossActive, bool engagedBoss)
    {
        dungeonBossActive = inCombat && !betweenAreas && (dungeonBossActive || engagedBoss);
        return isDungeon == true ? dungeonBossActive : dutyBattle;
    }

    // 国服 ContentType 表的迷宫挑战行。
    private const uint DungeonContentType = 2;

    private long? _combatStartedAtMs;

    // 战斗已持续：进入战斗的那一刻记一笔（宿主视角），离开战斗清掉。
    // 恒 null 的代价是 PlanActivationPolicy.CombatStart 那条起手路径在生产上永不触发、
    // 时间轴的 CombatElapsedMs 条件永远读到 Unknown。
    private long? CombatElapsedMs(bool inCombat)
    {
        if (!inCombat) { _combatStartedAtMs = null; return null; }
        _combatStartedAtMs ??= MonotonicTimeMs;
        return Math.Max(0, MonotonicTimeMs - _combatStartedAtMs.Value);
    }

    // StatusId → 可驱散。表值随 id 固定，缓存只在遇到新 id 时插入，稳态零分配。
    private readonly Dictionary<uint, bool?> _dispellableByStatus = new();

    public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
    {
        count = 0;
        var localPlayer = objectTable.LocalPlayer;
        if (!clientState.IsLoggedIn || localPlayer == null || entries.Length > destination.Length) return false;
        if (ShouldSkipHeavySampling())
        {
            foreach (var entry in entries)
                destination[count++] = new ActionStateSnapshot(entry.Key, Availability.Unavailable, entry.CanonicalId, null, null, null, null, null, null, null, null, null, null, null, null, null);
            return true;
        }
        // 对通用敌对探测未命中的手选战斗 NPC，仍按具体技能补查目标兼容性。
        IBattleChara? fallbackTarget = null;
        if (targetManager?.Target is IBattleChara { ObjectKind: ObjectKind.BattleNpc, IsTargetable: true, CurrentHp: > 0 } currentTarget)
        {
            Span<ulong> partyIds = stackalloc ulong[16];
            var partyCount = CollectPartyIds(localPlayer.EntityId, partyIds);
            if (GetCategory(currentTarget, IsDummy(currentTarget) == true, partyIds[..partyCount], isPvp: false) == CombatEntityCategory.Friendly)
                fallbackTarget = currentTarget;
        }
        var playerJob = ToJobId(localPlayer.ClassJob.RowId);
        var animationLockMs = (long)Math.Max(0, actions.AnimationLock);
        var nativeActions = actions as MemApiAction;
        var effectiveLevel = nativeActions?.GetEffectivePlayerLevel() ?? 0;
        foreach (var entry in entries)
        {
            // 物品/药水（Kind 2/3）：动作表查不到它们，但它们有两个真事实——背包持有与道具复唱。
            // 两者都发出来，作者侧才能问"药水能不能喝"，宿主也才能在提交前分岔。
            if (entry.Kind is 2 or 3)
            {
                // 药水条目声明的 CanonicalId 为 0 时，具体物品由宿主按玩家职业与用户配置解析
                // （作者只声明"我要吃爆发药"，不知道也不该知道是哪瓶）。每帧解析而不是加载期就算好，
                // 用户在设置里换药立刻生效。解析不出就是 0 —— 下面的 ResolvedId 报 null，
                // 作者侧 ActionReady 自然为 false，失败结果是"不吃药"而不是"吃错药"。
                var itemId = entry.CanonicalId;
                if (itemId == 0)
                    itemId = potions.ResolveForJob(playerJob) ?? 0u;
                itemId = actions.ResolveUsableItemId(itemId);
                var item = actions.ReadItemState(itemId);
                destination[count++] = new ActionStateSnapshot(
                    ActionKey: entry.Key,
                    Availability: Availability.Available,
                    CanonicalId: entry.CanonicalId,
                    ResolvedId: itemId == 0 ? null : itemId,
                    IsUnlocked: item.Owned,
                    IsUsable: item.RecastRemainingMs <= 0,
                    CooldownDurationMs: (long)item.RecastTotalMs,
                    CooldownRemainingMs: (long)item.RecastRemainingMs,
                    CurrentCharges: null,
                    MaximumCharges: null,
                    NextChargeRemainingMs: null,
                    CastTimeMs: null,
                    AnimationLockMs: null,
                    RecastGroup: null,
                    RangeYalms: null,
                    TargetCompatibility: (ActionTargetCompatibility)entry.TargetCompatibility);
                continue;
            }
            // 虚拟动作（Kind 4）没有对应的游戏实体，条目保留键与规范 id，其余事实全部为空。
            if (entry.Kind == 4)
            {
                destination[count++] = new ActionStateSnapshot(entry.Key, Availability.Unavailable, entry.CanonicalId, null, null, null, null, null, null, null, null, null, null, null, null, null);
                continue;
            }

            if (nativeActions is not null)
            {
                var sampled = nativeActions.SampleActionState(entry, effectiveLevel, animationLockMs, out var nativeResolved, out var nativeUnlocked);
                if (fallbackTarget is { } nativeCandidate && nativeUnlocked && nativeResolved != 0
                    && entry.TargetCompatibility == (byte)ActionTargetCompatibility.Hostile
                    && target.CanUseActionOn(nativeCandidate, nativeResolved))
                {
                    sampled = sampled with { NativeAcceptedTargetObjectId = nativeCandidate.EntityId };
                }
                destination[count++] = sampled;
                continue;
            }

            var resolved = entry.RequiresReplacementResolution ? actions.CheckActionChange(entry.CanonicalId) : entry.CanonicalId;
            // 三个冷却事实各答一个问题，不要互相顶替：
            //   总时长 = 按一次要等多久（多充能技能是单层时长）
            //   剩余   = 还要多久才能按（手里有层时是 0）
            //   下一层 = 再攒一层要多久（满层时是 0）
            var duration = actions.GetRecastTime(resolved).TotalMilliseconds;
            var remaining = actions.GetCooldownMs(resolved);
            var nextCharge = actions.GetNextChargeMs(resolved);
            var maximum = actions.MaxCharges(resolved);
            var current = actions.CurrentCharges(resolved);
            // 原生状态可能先报复唱或其他限制，等级同步后仍须按解析出的动作核对等级。
            var unlocked = actions.IsUnlocked(resolved) && actions.IsLevelEnough(resolved);
            // GCD 的可用性包括能立刻进入原生队列。复唱、充能及 off-cooldown 仍按实况发布。
            var usable = unlocked && (actions.IsReady(resolved)
                || (entry.Kind == (byte)ContractActionKind.Gcd
                    && entry.TargetCompatibility != (byte)ActionTargetCompatibility.Ground
                    && actions.CanQueueGcd(resolved, remaining)));
            destination[count++] = new ActionStateSnapshot(entry.Key, Availability.Available, entry.CanonicalId, resolved,
                unlocked, usable, MemApiAction.ToCooldownMs(duration), MemApiAction.ToCooldownMs(remaining),
                (byte)Math.Clamp(current, 0u, byte.MaxValue), (byte)Math.Clamp(maximum, 0, byte.MaxValue),
                MemApiAction.ToCooldownMs(nextCharge), actions.GetCastTimeMs(resolved), animationLockMs, actions.RecastGroup(resolved),
                actions.GetActionRange(resolved), (ActionTargetCompatibility)entry.TargetCompatibility,
                IsOffCooldown: actions.IsActionOffCooldown(resolved), IsResourceSufficient: actions.IsResourceSufficient(resolved))
            {
                NativeAcceptedTargetObjectId = fallbackTarget is { } candidate && unlocked && resolved != 0
                    && entry.TargetCompatibility == (byte)ActionTargetCompatibility.Hostile
                    && target.CanUseActionOn(candidate, resolved)
                    ? candidate.EntityId : null
            };
        }
        return true;
    }

    private bool _userTargetInitialized;
    private ulong _lastUserTargetId;

    public void OnProgrammaticTargetSelected(ulong objectId)
    {
        _lastUserTargetId = objectId;
        _userTargetInitialized = true;
    }

    // 仅在玩家主动切换目标时上报一次，避免把宿主临时切目标误记为玩家目标。
    public bool TryReadUserTargetObservation(out UserTargetObservation observation)
    {
        observation = default;
        if (!clientState.IsLoggedIn || objectTable.LocalPlayer is not { } localPlayer)
            return false;

        var target = targetManager.Target;
        var objectId = target?.EntityId ?? 0;
        // 首次观测只播种不上报：插件刚加载（或刚切区域重建来源）时已经选着的目标，
        // 不是"玩家刚刚选中"。与 MemApiAction.ReadActionSequence 的播种语义一致。
        if (!_userTargetInitialized)
        {
            _userTargetInitialized = true;
            _lastUserTargetId = objectId;
            return false;
        }

        if (objectId == _lastUserTargetId)
            return false;
        _lastUserTargetId = objectId;
        if (target is null)
            return false;

        Span<ulong> partyIds = stackalloc ulong[16];
        var partyCount = CollectPartyIds(localPlayer.EntityId, partyIds);
        observation = new UserTargetObservation(
            TargetObservationOrigin.User,
            objectId,
            GetCategory(target, IsDummy(target as IBattleChara) == true, partyIds[..partyCount], duty?.IsPvP() == true),
            MonotonicTimeMs,
            target.BaseId);
        return true;
    }

    // 敌对列表这张表只有 `UIState.Hater` 能回答（Dalamud 侧没有等价 API）。它固定 32 槽、每项只有
    // EntityId 与仇恨值：可选中/距离/血量在实体表里，视线只能由提交时的 `CheckActionRange` 回答，
    // 所以这里只搬原始事实，不在这里下任何"能不能打"的结论（见 `MemApi/AGENTS.md` 的窄口子先例）。
    public bool SupportsEnemyList => true;

    public unsafe bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count)
    {
        count = 0;
        // 未登录时列表必然为空：这是真实答案，不是读失败。
        if (!clientState.IsLoggedIn || ShouldSkipHeavySampling())
            return true;

        UIState* ui;
        try
        {
            ui = UIState.Instance();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        if (ui == null)
            return false;

        var haters = ui->Hater.Haters;
        var total = Math.Min(haters.Length, Math.Max(0, ui->Hater.HaterCount));
        for (var index = 0; index < total; index++)
        {
            var entityId = haters[index].EntityId;
            if (entityId == 0)
                continue;
            // 容量不够按来源故障处理：发布侧会整帧跳过，绝不发半张表（"集合为空即确实为空"的反面）。
            if (count >= destination.Length)
                return false;
            // 敌人列表的读数按每只怪分别归一化，100 表示本地玩家当前是一仇。
            var enmity = haters[index].Enmity;
            destination[count++] = new EnemyListEntry(entityId, enmity)
            {
                HasTopEnmity = enmity is >= 0 and <= 100 ? enmity == 100 : null
            };
        }

        return true;
    }

    private EntitySnapshot ToSnapshot(IGameObject gameObject, uint? localPlayerId, uint localPlayerMaxHp,
        ReadOnlySpan<GameObjectId> targetMarkers, ReadOnlySpan<ulong> partyIds, bool useFrameMap, bool isPvp)
    {
        var battleChara = gameObject as IBattleChara;
        var player = gameObject as IPlayerCharacter;
        var playerJobId = player is null ? null : ToJobId(player.ClassJob.RowId);
        var cast = battleChara is not null ? NativeBattleCast.Read(gameObject.Address) : null;
        var flags = battleChara?.StatusFlags ?? StatusFlags.None;
        var isDummy = IsDummy(battleChara);
        var category = GetCategory(gameObject, isDummy == true, partyIds, isPvp);
        var sampleTargetActivity = category == CombatEntityCategory.Hostile && gameObject.ObjectKind == ObjectKind.BattleNpc;
        var markerTargetId = !targetMarkers.IsEmpty
            && (gameObject.ObjectKind == ObjectKind.BattleNpc || (isPvp && category == CombatEntityCategory.Hostile))
            ? gameObject.GameObjectId : 0;
        byte? eventState = null;
        int? renderFlags = null;
        byte? modelState = null;
        byte? animState1 = null;
        byte? animState2 = null;
        if (_trustActiveSampling)
        {
            ReadTrustNativeFields(
                gameObject.Address,
                isCharacter: gameObject is ICharacter,
                out eventState,
                out renderFlags,
                out modelState,
                out animState1,
                out animState2);
        }
        else if (gameObject.ObjectKind == ObjectKind.EventObj)
        {
            // 实时 EventObj 毒池/机关即使未开启 Trust 采样也需读取单字节 EventState，
            // 否则池化退场的 EventObj（EventState == 7）会始终退化为 0 导致地面毒区永不清退。
            eventState = ReadEventState(gameObject.Address);
        }
        if (cast is not { IsCasting: true } && _eventCapture is MemApiCombatEventCapture castCapture)
            castCapture.RemoveLastCast(gameObject.EntityId);
        return new EntitySnapshot(gameObject.EntityId, gameObject.BaseId, category,
            gameObject.Position, gameObject.HitboxRadius, gameObject.Rotation,
            IsMoving: null, IsCasting: cast?.IsCasting, CastActionId: CastingActionId(cast),
            CastRemainingMs: CastRemainingMs(cast, gameObject.EntityId == localPlayerId),
            IsTargetable: gameObject.IsTargetable, IsHostile: category == CombatEntityCategory.Hostile,
            IsDead: battleChara is { CurrentHp: 0 },
            InCombat: battleChara is null ? null : (flags & StatusFlags.InCombat) != 0,
            CurrentHp: battleChara?.CurrentHp, MaxHp: battleChara?.MaxHp, CurrentMp: battleChara?.CurrentMp, MaxMp: battleChara?.MaxMp,
            CurrentTargetObjectId: useFrameMap
                ? ResolveEntityIdFromMap(gameObject.TargetObjectId)
                : gameObject.TargetObject?.EntityId,
            IsDummy: isDummy)
        {
            // 训练假人之外的另一类"该不该投资源"的判断。非角色对象没有这个概念，报 null 而不是 false。
            IsBoss = battleChara is null ? null
                : (_nativeCombat is not null ? _nativeCombat.IsBoss(battleChara, localPlayerMaxHp) : combat.IsBoss(battleChara)),
            // 护盾是角色才有的；非角色报 null（ShieldPercent 对非角色返回 0，那个 0 是"没有这个字段"而不是"没盾"）。
            ShieldPercent = gameObject is ICharacter ? target.ShieldPercent(gameObject) : null,
            IsPlayerCharacter = player is not null,
            BattleNpcNameId = gameObject.ObjectKind == ObjectKind.BattleNpc ? battleChara?.NameId : null,
            IsAllianceMember = player is not null && (flags & StatusFlags.AllianceMember) != 0,
            Role = player is null ? null : ToJobRole(playerJobId, MemApiCombat.ReadClassJobRole(player.ClassJob)),
            IsCastInterruptible = cast is { IsCasting: true } currentCast ? currentCast.Interruptible : null,
            CastTargetObjectId = ResolveCastTarget(cast, useFrameMap),
            CastLocation = ReadCastLocation(gameObject.EntityId, cast),
            CastRotation = ReadCastRotation(gameObject.Address, gameObject.EntityId, cast, isCharacter: gameObject is ICharacter),
            ObjectKind = ToEntityObjectKind(gameObject.ObjectKind),
            OwnerObjectId = gameObject.OwnerId is > 0 and not 0xE0000000 and var ownerId ? ownerId : null,
            EventState = eventState,
            ModelState = modelState,
            AnimState1 = animState1,
            AnimState2 = animState2,
            RenderFlags = renderFlags,
            CastTotalMs = CastTotalMs(cast),
            FateId = sampleTargetActivity ? ReadFateId(gameObject.Address) : null,
            IsHuntMark = sampleTargetActivity && battleChara is not null && isDummy != true
                ? data.IsHuntMark(gameObject.BaseId, battleChara.NameId) : null,
            IsOmnidirectional = sampleTargetActivity && battleChara is not null && gameObject.BaseId != 0
                ? data.IsOmnidirectional(gameObject.BaseId) : null,
            IsTreasureHuntEnemy = sampleTargetActivity
                ? ReadTreasureHuntMarker(gameObject.Address) : null,
            AttackMarkerNumber = NativeTargetMarkers.AttackNumberOf(targetMarkers, markerTargetId),
            HasIgnoreMarker = NativeTargetMarkers.HasIgnoreMarker(targetMarkers, markerTargetId)
        };
    }

    private ReadOnlySpan<GameObjectId> ReadTargetMarkers() =>
        configuration?.TargetSelector is { } settings
            ? NativeTargetMarkers.Read(settings.PrioritizeAttackMarkers, settings.ExcludeIgnoreMarkedTargets) : default;

    private static unsafe ushort? ReadActiveFateId()
    {
        // 未解析的 SDK 地址或尚未创建的管理器均没有可用的 FATE 数据。
        if (FateManager.StaticAddressPointers.ppInstance == null)
            return null;
        var manager = FateManager.Instance();
        if (manager == null)
            return null;

        var fate = manager->CurrentFate;
        return fate != null && fate->FateId > 0 && fate->State is FateState.Running or FateState.Ending
            ? fate->FateId : null;
    }

    private static unsafe ushort? ReadFateId(nint address)
    {
        if (address == 0)
            return null;

        ushort rawFateId = 0;
        return NativeCaptureMemory.TryCopy(
            (ushort*)((byte*)address + NativeTrustOffsets.FateId),
            MemoryMarshal.CreateSpan(ref rawFateId, 1))
            ? rawFateId
            : null;
    }

    // 野外藏宝图敌人的姓名板宝箱图标。
    private const uint TreasureHuntEnemyIconId = 60094;

    private static unsafe bool? ReadTreasureHuntMarker(nint address)
    {
        if (address == 0)
            return null;

        uint rawIconId = 0;
        return NativeCaptureMemory.TryCopy(
            (uint*)((byte*)address + NativeTrustOffsets.NamePlateIconId),
            MemoryMarshal.CreateSpan(ref rawIconId, 1))
            ? rawIconId == TreasureHuntEnemyIconId
            : null;
    }

    // 读取原生 GameObject.EventState；经进程内有界复制防止离线模拟或无效指针触发硬件异常。
    private static unsafe byte? ReadEventState(nint address)
    {
        if (address == 0)
            return null;

        byte rawEventState = 0;
        return NativeCaptureMemory.TryCopy(
            (byte*)address + NativeTrustOffsets.EventState,
            MemoryMarshal.CreateSpan(ref rawEventState, 1))
            ? rawEventState
            : null;
    }

    // 仅在 Trust 活跃采样期间读取原生对象状态/模型姿态/动画与渲染标志，全部经进程内有界复制并尽量合并连续区间以减少 ReadProcessMemory 次数。
    // 字段偏移在类型加载期基于 FFXIVClientStructs 真实字段布局一次计算，避免运行时解引用无效基址触发硬件异常。
    private static unsafe void ReadTrustNativeFields(
        nint address,
        bool isCharacter,
        out byte? eventState,
        out int? renderFlags,
        out byte? modelState,
        out byte? animState1,
        out byte? animState2)
    {
        eventState = null;
        renderFlags = null;
        modelState = null;
        animState1 = null;
        animState2 = null;

        if (address == 0)
            return;

        var basePtr = (byte*)address;
        if (NativeTrustOffsets.ObjectSpanSize <= 256)
        {
            Span<byte> objSlice = stackalloc byte[(int)NativeTrustOffsets.ObjectSpanSize];
            if (NativeCaptureMemory.TryCopy(basePtr + NativeTrustOffsets.ObjectSpanStart, objSlice))
            {
                eventState = objSlice[(int)(NativeTrustOffsets.EventState - NativeTrustOffsets.ObjectSpanStart)];
                var rawFlags = MemoryMarshal.Read<VisibilityFlags>(
                    objSlice[(int)(NativeTrustOffsets.RenderFlags - NativeTrustOffsets.ObjectSpanStart)..]);
                renderFlags = unchecked((int)(ulong)rawFlags);
            }
        }
        else
        {
            eventState = ReadEventState(address);
            VisibilityFlags rawRenderFlags = default;
            if (NativeCaptureMemory.TryCopy((VisibilityFlags*)(basePtr + NativeTrustOffsets.RenderFlags), MemoryMarshal.CreateSpan(ref rawRenderFlags, 1)))
                renderFlags = unchecked((int)(ulong)rawRenderFlags);
        }

        if (!isCharacter)
            return;

        if (NativeTrustOffsets.TimelineSpanSize <= 256)
        {
            Span<byte> timelineSlice = stackalloc byte[(int)NativeTrustOffsets.TimelineSpanSize];
            if (NativeCaptureMemory.TryCopy(basePtr + NativeTrustOffsets.TimelineSpanStart, timelineSlice))
            {
                modelState = timelineSlice[(int)(NativeTrustOffsets.ModelState - NativeTrustOffsets.TimelineSpanStart)];
                var animOffset = (int)(NativeTrustOffsets.AnimState - NativeTrustOffsets.TimelineSpanStart);
                animState1 = timelineSlice[animOffset];
                animState2 = timelineSlice[animOffset + 1];
            }
        }
        else
        {
            byte rawModelState = 0;
            if (NativeCaptureMemory.TryCopy(basePtr + NativeTrustOffsets.ModelState, MemoryMarshal.CreateSpan(ref rawModelState, 1)))
                modelState = rawModelState;

            Span<byte> animStates = stackalloc byte[2];
            if (NativeCaptureMemory.TryCopy(basePtr + NativeTrustOffsets.AnimState, animStates))
            {
                animState1 = animStates[0];
                animState2 = animStates[1];
            }
        }
    }

    private static unsafe class NativeTrustOffsets
    {
        public static readonly nuint EventState;
        public static readonly nuint RenderFlags;
        public static readonly nuint FateId;
        public static readonly nuint NamePlateIconId;
        public static readonly nuint ModelState;
        public static readonly nuint AnimState;
        public static readonly nuint CastRotation;
        public static readonly nuint ObjectSpanStart;
        public static readonly nuint ObjectSpanSize;
        public static readonly nuint TimelineSpanStart;
        public static readonly nuint TimelineSpanSize;

        static NativeTrustOffsets()
        {
            NativeGameObject obj = default;
            EventState = (nuint)((byte*)&obj.EventState - (byte*)&obj);
            RenderFlags = (nuint)((byte*)&obj.RenderFlags - (byte*)&obj);
            FateId = (nuint)((byte*)&obj.FateId - (byte*)&obj);
            NamePlateIconId = (nuint)((byte*)&obj.NamePlateIconId - (byte*)&obj);

            var objMin = Math.Min(EventState, RenderFlags);
            var objMax = Math.Max(EventState + 1, RenderFlags + (nuint)sizeof(VisibilityFlags));
            ObjectSpanStart = objMin;
            ObjectSpanSize = objMax - objMin;

            Character chara = default;
            ModelState = (nuint)((byte*)&chara.Timeline.ModelState - (byte*)&chara);
            AnimState = (nuint)((byte*)Unsafe.AsPointer(ref MemoryMarshal.GetReference(chara.Timeline.AnimationState)) - (byte*)&chara);
            CastRotation = (nuint)((byte*)&chara.CastRotation - (byte*)&chara);

            var tlMin = Math.Min(ModelState, AnimState);
            var tlMax = Math.Max(ModelState + 1, AnimState + 2);
            TimelineSpanStart = tlMin;
            TimelineSpanSize = tlMax - tlMin;
        }
    }

    private static EntityObjectKind ToEntityObjectKind(ObjectKind kind) => kind switch
    {
        ObjectKind.Pc => EntityObjectKind.Player,
        ObjectKind.BattleNpc => EntityObjectKind.BattleNpc,
        ObjectKind.EventNpc => EntityObjectKind.EventNpc,
        ObjectKind.Treasure => EntityObjectKind.Treasure,
        ObjectKind.Aetheryte => EntityObjectKind.Aetheryte,
        ObjectKind.GatheringPoint => EntityObjectKind.GatheringPoint,
        ObjectKind.EventObj => EntityObjectKind.EventObj,
        ObjectKind.Mount => EntityObjectKind.MountType,
        ObjectKind.Companion => EntityObjectKind.Companion,
        ObjectKind.Retainer => EntityObjectKind.Retainer,
        ObjectKind.AreaObject => EntityObjectKind.Area,
        ObjectKind.HousingEventObject => EntityObjectKind.Housing,
        ObjectKind.Cutscene => EntityObjectKind.Cutscene,
        ObjectKind.CardStand => EntityObjectKind.CardStand,
        ObjectKind.Ornament => EntityObjectKind.Ornament,
        _ => EntityObjectKind.Unknown
    };

    private ulong? ResolveEntityIdFromMap(ulong gameObjectId)
    {
        if (gameObjectId is 0 or 0xE0000000)
            return null;
        return _gameObjectToEntityId.TryGetValue(gameObjectId, out var entityId) ? entityId : null;
    }

    private ulong? ResolveCastTarget(in CastInfo? cast, bool useFrameMap)
    {
        // Dalamud 给的是 GameObjectId，战斗帧中的 ObjectId 用的是 EntityId。
        if (cast is not { IsCasting: true } value || (ulong)value.TargetId is 0 or 0xE0000000)
            return null;
        if (useFrameMap)
            return ResolveEntityIdFromMap(value.TargetId);
        return objectTable.SearchById(value.TargetId) is { EntityId: > 0 and not 0xE0000000 and var entityId }
            ? entityId : null;
    }

    // 非本地角色额外加 0.3s（游戏上报的 NPC 读条剩余固定短约 0.3s），玩家自身不加以免偏移滑步窗口。
    private static uint? CastingActionId(in CastInfo? cast) => cast is { IsCasting: true } value ? value.ActionId : null;

    private System.Numerics.Vector3? ReadCastLocation(ulong entityId, in CastInfo? cast)
    {
        if (cast is not { IsCasting: true } value)
            return null;
        if (_eventCapture is MemApiCombatEventCapture capture
            && capture.TryGetLastCastLocation(entityId, value.ActionId, out var packetLoc))
            return packetLoc;
        System.Numerics.Vector3 location = value.TargetLocation;
        return float.IsFinite(location.X)
            && float.IsFinite(location.Y)
            && float.IsFinite(location.Z)
            && location.LengthSquared() > 1e-4f
            ? location
            : null;
    }

    private unsafe float? ReadCastRotation(nint address, ulong entityId, in CastInfo? cast, bool isCharacter)
    {
        if (cast is not { IsCasting: true } value)
            return null;
        // FFXIV 敌方/Helper 读条朝向由服务端写入 Character.CastRotation（+0x231C），CastInfo.Rotation 对 NPC 常为 0。
        if (isCharacter && address != 0)
        {
            float charCastRot = 0f;
            if (NativeCaptureMemory.TryCopy(
                    (float*)((byte*)address + NativeTrustOffsets.CastRotation),
                    MemoryMarshal.CreateSpan(ref charCastRot, 1))
                && float.IsFinite(charCastRot))
            {
                if (MathF.Abs(charCastRot) > 1e-6f)
                    return charCastRot;
                if (float.IsFinite(value.Rotation) && MathF.Abs(value.Rotation) > 1e-6f)
                    return value.Rotation;
                if (_eventCapture is MemApiCombatEventCapture rotCapture
                    && rotCapture.TryGetLastCastRotation(entityId, value.ActionId, out var packetRot))
                    return packetRot;
                return charCastRot;
            }
        }
        if (_eventCapture is MemApiCombatEventCapture fallbackCapture
            && fallbackCapture.TryGetLastCastRotation(entityId, value.ActionId, out var fallbackRot))
            return fallbackRot;
        return float.IsFinite(value.Rotation) ? value.Rotation : null;
    }

    private static long? CastRemainingMs(in CastInfo? cast, bool local)
    {
        if (cast is not { IsCasting: true } value) return null;
        var remaining = value.TotalCastTime - value.CurrentCastTime;
        if (!float.IsFinite(remaining)) return null;
        if (!local)
            remaining += NpcCastFinishDelaySeconds;
        return (long)Math.Max(0f, remaining * 1000f);
    }

    private static long? CastTotalMs(in CastInfo? cast)
    {
        if (cast is not { IsCasting: true } value)
            return null;
        return float.IsFinite(value.TotalCastTime) && value.TotalCastTime >= 0f
            ? (long)(value.TotalCastTime * 1000f)
            : null;
    }

    // NPC 读条上报偏差（秒）。取自 BossMod 的硬编码值，本机没有独立复测过。
    private const float NpcCastFinishDelaySeconds = 0.3f;

    // 训练假人。不是角色的对象没有这个概念，报 null 而不是 false。判据本体（连同 NameId 541）
    // 在 `MemApiCombat.IsDummy`——这里只决定"要不要问"，不再自己重写那一条。
    private bool? IsDummy(IBattleChara? chara) => chara is null ? null : combat.IsDummy(chara);

    // ClassJob RowId → JobId；未知 RowId 归一为 null。
    private static JobId? ToJobId(uint rowId) => Enum.IsDefined((JobId)rowId) ? (JobId)rowId : null;

    // 职业身份 → JobRole，优先于表值：游戏的 ClassJob.Role 把远程物理与法系都记为 3，单看表值分不出两者。
    // 职业未知时回退到表值：0 是"非战斗职业"（能工巧匠/采集），是真实事实所以报 None 而不是 null；
    // 表外（游戏新增的档位）报 null 表示未知，不猜成某一档。
    internal static JobRole? ToJobRole(JobId? jobId, byte? classJobRole)
    {
        var fromJob = JobRoleFacts.RoleOf(jobId);
        if (fromJob != JobRole.None)
            return fromJob;
        return classJobRole is { } role && role <= (byte)JobRole.MagicDps ? (JobRole)role : null;
    }

    private CombatEntityCategory GetCategory(IGameObject gameObject, bool isDummy, ReadOnlySpan<ulong> partyIds, bool isPvp)
    {
        if (ContainsPartyMember(partyIds, gameObject.EntityId))
            return CombatEntityCategory.PartyMember;

        // 战斗 NPC 由客户端的技能目标兼容性分类，训练假人单独保留。
        // 不可选中/辅助施法者保持 Friendly 以免污染选敌与目标列表，其读条事件已在本文件帧采集循环中保留给 DiffEnemyCasts。
        if (gameObject.ObjectKind == ObjectKind.BattleNpc)
            return isDummy || target.CanAttackBattleNpc(gameObject)
                ? CombatEntityCategory.Hostile
                : CombatEntityCategory.Friendly;

        // PvP 场景由客户端原生技能目标兼容性区分敌方玩家与同联盟友军；PvE 不对玩家做探针。
        if (isPvp && gameObject.ObjectKind == ObjectKind.Pc)
            return target.CanAttackPlayer(gameObject)
                ? CombatEntityCategory.Hostile
                : CombatEntityCategory.Friendly;

        return CombatEntityCategory.Friendly;
    }

    private int CollectPartyIds(uint? localPlayerId, Span<ulong> destination)
    {
        var count = 0;
        if (localPlayerId is > 0 and not 0xE0000000 and var selfId && count < destination.Length)
            destination[count++] = selfId;

        if (partyList is null)
            return AppendBattleBuddies(destination, count);

        var length = partyList.Length;
        for (var index = 0; index < length && count < destination.Length; index++)
        {
            var entityId = partyList[index]?.EntityId ?? 0;
            if (entityId is not (0 or 0xE0000000) && entityId != localPlayerId)
                destination[count++] = entityId;
        }
        return AppendBattleBuddies(destination, count);
    }

    // 亲信、剧情辅助器与冒险者小队队员在原生 DutyHelperInfo 中（最多 7 槽），宠物与陆行鸟不计入小队。
    private int AppendBattleBuddies(Span<ulong> destination, int count)
    {
        if (clientState is { IsLoggedIn: false })
            return count;

        Span<uint> helperIds = stackalloc uint[NativeDutyHelpers.MaxSlots];
        var length = dutyHelperIdReader is not null
            ? dutyHelperIdReader(helperIds)
            : NativeDutyHelpers.CopyEntityIds(helperIds);
        if (length > helperIds.Length)
            length = helperIds.Length;
        for (var index = 0; index < length && count < destination.Length; index++)
        {
            var id = helperIds[index];
            if (id is not (0 or 0xE0000000) && !ContainsPartyMember(destination[..count], id))
                destination[count++] = id;
        }
        return count;
    }

    private static bool ContainsPartyMember(ReadOnlySpan<ulong> partyIds, ulong objectId)
    {
        for (var index = 0; index < partyIds.Length; index++)
            if (partyIds[index] == objectId)
                return true;
        return false;
    }
}
