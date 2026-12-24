using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Modules;
using AEAssist4.Movement;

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
    private readonly DutyFlowActor[] _party = new DutyFlowActor[MaxParty];
    private readonly DutyFlowActor[] _enemies = new DutyFlowActor[MaxEnemies];
    private readonly HashSet<ulong> _trackedBossObjectIds = [];
    private int _partyCount;
    private int _enemyCount;
    private uint _trackedBossTerritoryId;
    private DutyFlowWorldState _state;
    private bool _hasUnreadFrame;

    /// <summary>构造副本流程感知。</summary>
    public DutyFlowWorldSensor(Configuration configuration, DutyFlowRecorder? recorder = null)
    {
        _configuration = configuration;
        _recorder = recorder;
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

        _state = new DutyFlowWorldState(
            TerritoryId: frame.Header.TerritoryId,
            // 客户端在通关与团灭时都会清掉“已开始”，因此是否在副本内只看绑定状态。
            InDuty: inDuty,
            IsDutyStarted: encounter.IsDutyStarted == true && !isOver,
            IsDutyOver: isOver,
            InCombat: encounter.InCombat == true,
            IsDead: frame.Player.IsDead == true,
            IsCasting: frame.Player.IsCasting == true,
            PlayerId: frame.Player.ObjectId,
            PlayerLevel: frame.Player.Level ?? 0,
            PlayerRole: ToRole(frame.Player.JobId, frame.Player.Role),
            PlayerPosition: playerPosition,
            FoodRemainingSec: ReadFoodRemainingSec(in frame),
            EncounterInBossBattle: encounter.InBossBattle == true,
            CurrentTargetObjectId: frame.CurrentTarget.ObjectId ?? 0UL);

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

    private static float? ReadFoodRemainingSec(in CombatFrame frame)
    {
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            // 读不到剩余时间时按足够长处理，不重复进食。
            if (status.StatusId == WellFedStatusId && status.TargetObjectId == frame.Player.ObjectId)
                return status.RemainingMs is { } remaining ? remaining / 1000f : float.MaxValue;
        }

        return null;
    }

    private void CopyParty(in CombatFrame frame)
    {
        _partyCount = 0;
        var entities = frame.Entities.Span;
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
                Role = ToRole(member.JobId, member.Role),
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

            var matchesTrackedBossDataId = !isOwnedByParty && trackedBossDataId != 0u && entity.DataId == trackedBossDataId;
            if (!isOwnedByParty && (entity.IsBoss == true || matchesTrackedBossDataId) && entity.ObjectId != 0UL)
            {
                if (_trackedBossObjectIds.Count < MaxTrackedBossObjects)
                    _trackedBossObjectIds.Add(entity.ObjectId);
            }

            var isTrackedBoss = !isOwnedByParty
                && (entity.IsBoss == true
                    || matchesTrackedBossDataId
                    || (entity.ObjectId != 0UL && _trackedBossObjectIds.Contains(entity.ObjectId)));

            // 敌人倒下后或首领转阶段不可选中时会被归为友方；尸体、当前跟踪首领与非友方归属的交战中 BattleNpc 均须保留。
            var isHostileCategory = entity.Category == CombatEntityCategory.Hostile;
            var isCorpse = entity is { IsDead: true, ObjectKind: EntityObjectKind.BattleNpc };
            var isUntargetableBossOrCombatNpc = isTrackedBoss || (!isOwnedByParty && entity.InCombat == true);
            if (!isHostileCategory && !isCorpse && !isUntargetableBossOrCombatNpc)
                continue;

            var isHostile = (entity.IsHostile != false && (isHostileCategory || entity.IsTargetable != false))
                || (!isOwnedByParty && entity.IsDead != true && (isTrackedBoss || entity.InCombat == true));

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
