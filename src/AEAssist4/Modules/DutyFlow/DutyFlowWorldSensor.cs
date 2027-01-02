using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Movement;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using LuminaStatus = Lumina.Excel.Sheets.Status;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 把宿主统一的 <see cref="CombatFrame"/> 投影为副本流程所需的队伍、敌人与副本状态。
/// 与避险、循环使用同一份帧，不自行扫描实体或另行判断副本状态；未启用时不复制任何数据。
/// </summary>
public sealed class DutyFlowWorldSensor : ICombatFrameConsumer
{
    private const int MaxParty = 8;
    private const int MaxEnemies = 128;
    private const int MaxTrackedBossObjects = 16;
    // Status 表“进食”的行号。
    private const uint WellFedStatusId = 48;

    private readonly Configuration _configuration;
    private readonly DutyFlowRecorder? _recorder;
    private readonly IMemApiAura? _auras;
    private readonly IMemApiDutyControl? _dutyControl;
    private readonly ICondition? _condition;
    private readonly IDataManager? _dataManager;
    private readonly DutyFlowActor[] _party = new DutyFlowActor[MaxParty];
    private readonly DutyFlowActor[] _enemies = new DutyFlowActor[MaxEnemies];
    private readonly HashSet<ulong> _trackedBossObjectIds = [];
    // StatusId -> 是否锁定控制或移动（仅按需缓存 Lumina Status 表结果，稳态零分配）。
    private readonly Dictionary<uint, bool> _controlLockStatusCache = new(32);
    private int _partyCount;
    private int _enemyCount;
    private uint _trackedBossTerritoryId;
    private DutyFlowWorldState _state;
    private bool _hasUnreadFrame;

    /// <summary>构造副本流程感知。</summary>
    public DutyFlowWorldSensor(
        Configuration configuration,
        DutyFlowRecorder? recorder = null,
        IMemApiAura? auras = null,
        IMemApiDutyControl? dutyControl = null,
        ICondition? condition = null,
        IDataManager? dataManager = null)
    {
        _configuration = configuration;
        _recorder = recorder;
        _auras = auras;
        _dutyControl = dutyControl;
        _condition = condition;
        _dataManager = dataManager;
    }

    /// <summary>当前流程首领节点正在跟踪的 <c>PrimaryBossDataId</c>（0 表示无），防止首领短暂转阶段不可选中时被误过滤。</summary>
    public uint TrackedPrimaryBossDataId { get; set; }

    /// <inheritdoc />
    public bool RequiresFullFrameSampling => _configuration.DutyFlow.Enabled || (_recorder?.IsRecording ?? false);

    /// <summary>当帧队伍成员，含玩家自身与 NPC 队友。</summary>
    public ReadOnlyMemory<DutyFlowActor> Party => _party.AsMemory(0, _partyCount);

    /// <summary>当帧敌对实体，含已死亡但仍在场的敌人。</summary>
    public ReadOnlySpan<DutyFlowActor> Enemies => _enemies.AsSpan(0, _enemyCount);

    /// <summary>取走当帧世界状态；没有新帧（切图、未登录或采样失败）时返回 false，调用方应跳过本帧。</summary>
    public bool TryTakeFrame(out DutyFlowWorldState state)
    {
        state = _state;
        var available = _hasUnreadFrame;
        _hasUnreadFrame = false;
        return available;
    }

    /// <inheritdoc />
    public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        if (!RequiresFullFrameSampling || frame.Player.PositionYalms is not { } playerPosition)
        {
            OnFrameUnavailable();
            return;
        }

        var encounter = frame.Encounter;
        var isOver = encounter.DutyState == DutyState.Complete;
        var inDuty = encounter.IsDutyStarted is not null || encounter.DutyState is DutyState.InProgress or DutyState.Complete;
        if (!inDuty || (frame.Header.TerritoryId != 0u && _trackedBossTerritoryId != 0u && frame.Header.TerritoryId != _trackedBossTerritoryId))
            _trackedBossObjectIds.Clear();
        _trackedBossTerritoryId = frame.Header.TerritoryId;

        var locoFlags = _auras?.ReadLocomotionFlags() ?? PlayerLocomotionFlags.None;
        var isBetweenAreas = encounter.IsBetweenAreas == true
            || (locoFlags & PlayerLocomotionFlags.IsBetweenAreas) != 0
            || (_condition is not null && NativeReadinessGuard.IsBetweenAreas(_condition));
        var isDead = frame.Player.IsDead == true;
        var isActionReplacingTransformed = HasActionReplacingTransformation(in frame);
        var isControlSuspended = isBetweenAreas
            || isDead
            || (_dutyControl?.IsInCutscene() == true)
            || locoFlags.HasSpecialJumping()
            || HasControlSuspendedCondition(_condition, locoFlags)
            || HasControlSuspendedStatus(in frame);

        var food = ReadConsumables(in frame, out var spiritbond, out var companyExp);
        _state = new DutyFlowWorldState(
            TerritoryId: frame.Header.TerritoryId,
            // 客户端在通关与团灭时都会清掉“已开始”，因此是否在副本内只看绑定状态。
            InDuty: inDuty,
            IsDutyStarted: encounter.IsDutyStarted == true && !isOver,
            IsDutyOver: isOver,
            InCombat: encounter.InCombat == true,
            IsDead: isDead,
            IsCasting: frame.Player.IsCasting == true,
            PlayerId: frame.Player.ObjectId,
            PlayerLevel: frame.Player.Level ?? 0,
            PlayerJobId: (byte)(frame.Player.JobId ?? 0),
            PlayerRole: ToRole(frame.Player.JobId, frame.Player.Role),
            PlayerPosition: playerPosition,
            FoodRemainingSec: food,
            HasSpiritbondBuff: spiritbond,
            HasCompanyExpBuff: companyExp,
            EncounterInBossBattle: encounter.InBossBattle == true,
            CurrentTargetObjectId: frame.CurrentTarget.ObjectId ?? 0UL,
            IsPlayerControlSuspended: isControlSuspended,
            IsBetweenAreas: isBetweenAreas,
            IsActionReplacingTransformed: isActionReplacingTransformed);

        CopyParty(in frame);
        CopyEnemies(in frame);
        _hasUnreadFrame = true;
    }

    /// <inheritdoc />
    public void OnFrameUnavailable()
    {
        _hasUnreadFrame = false;
        _partyCount = 0;
        _enemyCount = 0;
    }

    private static bool HasControlSuspendedCondition(ICondition? condition, PlayerLocomotionFlags locoFlags)
    {
        if (condition is null)
            return (locoFlags & PlayerLocomotionFlags.IsOccupied) != 0;

        // 严格排除正常副本/常规移动位（BoundByDuty*、InDeepDungeon、NormalConditions、Jumping、Swimming、Diving、Mounted 等），
        // 仅识别外部控制、强制位移、跳板腾空、过场/剧情占用、乘客坐骑、失能与状态异常位。
        return condition[ConditionFlag.Unconscious]
            || condition[ConditionFlag.BeingMoved]
            || condition[ConditionFlag.Jumping61]
            || NativeReadinessGuard.IsBetweenAreas(condition)
            || condition[ConditionFlag.UsingChocoboTaxi]
            || condition[ConditionFlag.RidingPillion]
            || condition[ConditionFlag.MountImmobile]
            || condition[ConditionFlag.Mounting]
            || condition[ConditionFlag.Mounting71]
            || condition[ConditionFlag.MountOrOrnamentTransition]
            || condition[ConditionFlag.WatchingCutscene]
            || condition[ConditionFlag.WatchingCutscene78]
            || condition[ConditionFlag.OccupiedInCutSceneEvent]
            || condition[ConditionFlag.OccupiedInQuestEvent]
            || condition[ConditionFlag.OccupiedInEvent]
            || condition[ConditionFlag.Occupied]
            || condition[ConditionFlag.Occupied30]
            || condition[ConditionFlag.Occupied33]
            || condition[ConditionFlag.Occupied38]
            || condition[ConditionFlag.Occupied39]
            || condition[ConditionFlag.OccupiedSummoningBell]
            || condition[ConditionFlag.InThisState89]
            || condition[ConditionFlag.MeldingMateria]
            || condition[ConditionFlag.DutyRecorderPlayback]
            || condition[ConditionFlag.LoggingOut]
            || condition[ConditionFlag.SufferingStatusAffliction]
            || condition[ConditionFlag.SufferingStatusAffliction2]
            || condition[ConditionFlag.SufferingStatusAffliction63]
            || condition[ConditionFlag.SufferingStatusAffliction72]
            || condition[ConditionFlag.SufferingStatusAffliction73];
    }

    private static bool HasActionReplacingTransformation(in CombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0UL)
            return false;

        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != playerId || status.StatusId == 0u || !FrameQuery.IsStatusActive(in status))
                continue;

            if (TransformationStatusCatalog.IsTransformationStatus(status.StatusId))
                return true;
        }

        return false;
    }

    private bool HasControlSuspendedStatus(in CombatFrame frame)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0UL)
            return false;

        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != playerId || status.StatusId == 0u || !FrameQuery.IsStatusActive(in status))
                continue;

            if (IsKnownExternalControlStatus(status.StatusId) || IsLuminaControlLockedStatus(status.StatusId))
                return true;
        }

        return false;
    }

    private bool IsLuminaControlLockedStatus(uint statusId)
    {
        if (_dataManager is null)
            return false;

        if (_controlLockStatusCache.TryGetValue(statusId, out var cached))
            return cached;

        if (_dataManager.GameData?.GetExcelSheet<LuminaStatus>() is not { } sheet)
            return false;

        var locked = sheet.TryGetRow(statusId, out var row) && (row.LockControl || row.LockMovement);
        _controlLockStatusCache[statusId] = locked;
        return locked;
    }

    /// <summary>
    /// 兜底识别常见外部控制与非自主位移状态（含滑冰、强制移动、方向错乱、眩晕、睡眠、定身、冰冻、石化、恐惧、拘束、击退）。
    /// 其中滑冰（Thin Ice）与方向错乱（Misdirection）在 Status 表中未必置位 LockControl/LockMovement，须显式覆盖。
    /// </summary>
    internal static bool IsKnownExternalControlStatus(uint statusId) => statusId switch
    {
        // Stun（眩晕）
        2u or 149u or 201u or 1343u or 2656u or 2953u or 4163u => true,
        // Sleep（睡眠）
        3u or 151u or 926u or 1348u or 2990u => true,
        // Bind（止步/定身）
        13u or 280u or 564u or 1345u or 2518u => true,
        // Confused / Terror / Hysteria / Seduced（混乱/恐惧/魅惑）
        11u or 66u or 296u or 991u or 1284u or 2499u => true,
        // Petrification（石化）
        610u or 1511u or 2957u => true,
        // Deep Freeze / Frozen（冻结/冰冻）
        487u or 1150u or 1254u or 1731u or 2658u or 3219u or 3519u or 4150u => true,
        // Down for the Count / Fetters（击倒/拘束）
        292u or 667u or 769u or 774u or 783u or 1399u or 1849u or 2103u or 2408u or 2543u or 3261u => true,
        // Thin Ice（滑冰）
        911u or 1050u => true,
        // Forced March（强制移动）
        1257u or 1258u or 1259u or 1260u or 2161u or 2162u or 2163u or 2164u or 3629u or 3719u => true,
        // Temporary Misdirection（方向错乱）
        1422u or 2936u or 3694u or 3909u => true,
        // Knockback / Sliding（击退/强制滑动）
        484u or 1268u or 1963u => true,
        _ => false
    };

    private static float? ReadConsumables(in CombatFrame frame, out bool spiritbond, out bool companyExp)
    {
        float? food = null;
        spiritbond = companyExp = false;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.TargetObjectId != frame.Player.ObjectId) continue;
            // 读不到剩余时间时按足够长处理，不重复进食。
            if (status.StatusId == WellFedStatusId)
                food = status.RemainingMs is { } remaining ? remaining / 1000f : float.MaxValue;
            // 不覆盖已生效的药效、军用指南或部队同类增益。
            spiritbond |= status.StatusId is 49 or 1083 or 361;
            companyExp |= status.StatusId is 1080 or 365;
        }

        return food;
    }

    private void CopyParty(in CombatFrame frame)
    {
        _partyCount = 0;
        var entities = frame.Entities.Span;
        var inferredNpcTankId = CombatPositioningController.ResolveInferredNpcTankObjectId(
            frame.Party.Span,
            frame.Player.ObjectId,
            CombatPositioningController.ResolveEffectiveRole(frame.Player.JobId, frame.Player.Role));
        foreach (var member in frame.Party.Span)
        {
            if (_partyCount >= _party.Length)
                break;
            // 不在附近的成员没有坐标，既不能等待集合，也不能据此判断距离。
            if (member.PositionYalms is not { } position)
                continue;

            var isSelf = member.ObjectId == frame.Player.ObjectId;
            var memberInCombat = isSelf && frame.Encounter.InCombat == true;
            var memberTargetId = isSelf ? (frame.CurrentTarget.ObjectId ?? 0UL) : 0UL;
            if (!isSelf && member.ObjectId != 0UL)
            {
                for (var i = 0; i < entities.Length; i++)
                {
                    if (entities[i].ObjectId != member.ObjectId)
                        continue;
                    memberInCombat = entities[i].InCombat == true;
                    memberTargetId = entities[i].CurrentTargetObjectId ?? 0UL;
                    break;
                }
            }

            _party[_partyCount++] = new DutyFlowActor
            {
                GameObjectId = member.ObjectId,
                Kind = isSelf ? DutyFlowActorKind.Player : DutyFlowActorKind.PartyMember,
                Role = inferredNpcTankId != 0UL && member.ObjectId == inferredNpcTankId
                    ? DutyFlowRoleCategory.Tank
                    : ToRole(member.JobId, member.Role),
                Position = position,
                HpRatio = Ratio(member.CurrentHp, member.MaxHp),
                MpRatio = Ratio(member.CurrentMp, member.MaxMp),
                IsDead = member.IsDead == true,
                IsNpcBuddy = member.IsNpcBuddy,
                InCombat = memberInCombat,
                HitboxRadiusYalms = member.HitboxRadiusYalms ?? 0f,
                CurrentTargetObjectId = memberTargetId
            };
        }
    }

    private void CopyEnemies(in CombatFrame frame)
    {
        _enemyCount = 0;
        var trackedBossDataId = TrackedPrimaryBossDataId;
        foreach (var entity in frame.Entities.Span)
        {
            if (_enemyCount >= _enemies.Length)
                break;
            if (entity.Category == CombatEntityCategory.PartyMember
                || entity.ObjectKind is not (null or EntityObjectKind.BattleNpc)
                || entity.PositionYalms is not { } position)
            {
                continue;
            }

            var isOwnedByParty = entity.OwnerObjectId is > 0UL and not 0xE000_0000UL
                && IsPartyOrPlayerObjectId(in frame, entity.OwnerObjectId.Value);
            var isTargetingParty = entity.CurrentTargetObjectId is > 0UL
                && IsPartyOrPlayerObjectId(in frame, entity.CurrentTargetObjectId.Value);

            var isHostileCategory = entity.Category == CombatEntityCategory.Hostile;
            var isHostileOrInCombat = isHostileCategory
                || entity.IsHostile == true
                || (!isOwnedByParty && entity.InCombat == true && (entity.IsBoss == true || isTargetingParty));
            var matchesTrackedBossDataId = !isOwnedByParty && trackedBossDataId != 0u && entity.DataId == trackedBossDataId;
            if (!isOwnedByParty && (matchesTrackedBossDataId || (entity.IsBoss == true && isHostileOrInCombat)) && entity.ObjectId != 0UL)
            {
                if (_trackedBossObjectIds.Count < MaxTrackedBossObjects)
                    _trackedBossObjectIds.Add(entity.ObjectId);
            }

            var isTrackedBoss = !isOwnedByParty
                && (matchesTrackedBossDataId
                    || (entity.IsBoss == true && isHostileOrInCombat)
                    || (entity.ObjectId != 0UL && _trackedBossObjectIds.Contains(entity.ObjectId)));

            // 敌人倒下后或首领转阶段不可选中时会被归为友方；尸体、当前跟踪首领与正攻击小队的不可选中交战 BattleNpc 须保留，忽略背景互殴演出 NPC。
            var isCorpse = entity is { IsDead: true, ObjectKind: EntityObjectKind.BattleNpc };
            var isUntargetableBossOrCombatNpc = isTrackedBoss || (!isOwnedByParty && entity.InCombat == true && isTargetingParty);
            if (!isHostileCategory && !isCorpse && !isUntargetableBossOrCombatNpc)
                continue;

            var isHostile = (entity.IsHostile != false && (isHostileCategory || entity.IsTargetable != false))
                || (!isOwnedByParty && entity.IsDead != true && (isTrackedBoss || (entity.InCombat == true && isTargetingParty)));

            _enemies[_enemyCount++] = new DutyFlowActor
            {
                GameObjectId = entity.ObjectId,
                DataId = entity.DataId,
                Kind = DutyFlowActorKind.Enemy,
                Position = position,
                HpRatio = Ratio(entity.CurrentHp, entity.MaxHp),
                MpRatio = 1f,
                IsDead = entity.IsDead == true,
                IsHostile = isHostile,
                InCombat = entity.InCombat == true,
                HitboxRadiusYalms = entity.HitboxRadiusYalms ?? 0f,
                IsBoss = isTrackedBoss,
                CurrentTargetObjectId = entity.CurrentTargetObjectId ?? 0UL
            };
        }
    }

    /// <summary>冷启尚无缓存帧时，判定直扫对象表得到的 BattleNpc 是否应纳入周围实体（与 <see cref="CopyEnemies"/> 过滤口径一致，排除背景互殴演出 NPC）。</summary>
    internal static bool ShouldIncludeColdStartBattleNpc(
        bool isOwnedByParty,
        bool isHostileFlag,
        bool inCombat,
        bool isDead,
        bool isTargetable,
        bool isTargetingParty,
        bool matchesTrackedBoss,
        out bool effectiveHostile)
    {
        if (isOwnedByParty)
        {
            effectiveHostile = false;
            return false;
        }

        var include = isHostileFlag || isDead || matchesTrackedBoss || (inCombat && isTargetingParty);
        if (!include)
        {
            effectiveHostile = false;
            return false;
        }

        effectiveHostile = (isHostileFlag && isTargetable)
            || (!isDead && (matchesTrackedBoss || (inCombat && isTargetingParty)));
        return true;
    }

    private static bool IsPartyOrPlayerObjectId(in CombatFrame frame, ulong objectId)
    {
        if (objectId == frame.Player.ObjectId)
            return true;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == objectId)
                return true;
        }

        return false;
    }

    private static float Ratio(uint? current, uint? max) =>
        current is { } value && max is > 0u ? (float)value / max.Value : 1f;

    private static DutyFlowRoleCategory ToRole(JobId? jobId, JobRole? role) =>
        CombatPositioningController.ResolveEffectiveRole(jobId, role) switch
        {
            JobRole.Tank => DutyFlowRoleCategory.Tank,
            JobRole.MeleeDps => DutyFlowRoleCategory.Melee,
            JobRole.RangedDps => DutyFlowRoleCategory.Ranged,
            JobRole.Healer => DutyFlowRoleCategory.Healer,
            JobRole.MagicDps => DutyFlowRoleCategory.Caster,
            _ => DutyFlowRoleCategory.None
        };
}
