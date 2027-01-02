using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Movement;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本流程上下文构建器：集中负责每帧采集世界状态、队伍/敌人/可交互物件快照、
/// 冷启动 <see cref="DutyFlowWorldSensor.ShouldIncludeColdStartBattleNpc"/> 环境 NPC 过滤、
/// SetPos 高空拉取天花板探测与 Navex/仲裁器反馈映射，构建零分配的 <see cref="DutyFlowContext"/>。
/// </summary>
internal sealed class DutyFlowContextBuilder
{
    private const int MaxNearbyBuffer = 256;
    // 主城里事件 NPC 密集且不按距离排序，容量过小会漏掉修理 NPC。
    private const int MaxInteractables = 128;
    private const float InteractableScanRangeYalms = 60f;
    private const uint DungeonShortcutDataId = 2000700u;

    private readonly Configuration _configuration;
    private readonly DutyFlowEngine _flowEngine;
    private readonly DutyFlowWorldSensor _world;
    private readonly IMemApiDuty _duty;
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IMemApiAura _auras;
    private readonly IMemApiWorldInteraction _worldInteraction;
    private readonly IMemApiNpcRepair _npcRepair;
    private readonly IMemApiEventDialog _dialog;
    private readonly IObjectTable? _objectTable;
    private readonly MovementArbiter? _movementArbiter;
    private readonly MacroNavexController? _navex;
    private readonly IMemApiCollision? _collision;

    private readonly DutyFlowActor[] _nearbyBuffer = new DutyFlowActor[MaxNearbyBuffer];
    private readonly WorldInteractableSnapshot[] _interactScratch = new WorldInteractableSnapshot[MaxInteractables];

    private bool _hasSetPosPullCeilingCache;
    private uint _setPosPullCeilingCacheTerritoryId;
    private Vector3 _setPosPullCeilingCacheTarget;
    private float? _setPosPullCeilingCacheY;

    /// <summary>构造副本流程上下文构建器。</summary>
    public DutyFlowContextBuilder(
        Configuration configuration,
        DutyFlowEngine flowEngine,
        DutyFlowWorldSensor world,
        IMemApiDuty duty,
        IMemApiDutyControl dutyControl,
        IMemApiAura auras,
        IMemApiWorldInteraction worldInteraction,
        IMemApiNpcRepair npcRepair,
        IMemApiEventDialog dialog,
        IObjectTable? objectTable,
        MovementArbiter? movementArbiter,
        MacroNavexController? navex,
        IMemApiCollision? collision)
    {
        _configuration = configuration;
        _flowEngine = flowEngine;
        _world = world;
        _duty = duty;
        _dutyControl = dutyControl;
        _auras = auras;
        _worldInteraction = worldInteraction;
        _npcRepair = npcRepair;
        _dialog = dialog;
        _objectTable = objectTable;
        _movementArbiter = movementArbiter;
        _navex = navex;
        _collision = collision;
    }

    /// <summary>返回当前帧复用缓冲区（供录制器读取附近物件快照，零分配）。</summary>
    public ReadOnlySpan<DutyFlowActor> GetNearbySlice(int count) =>
        _nearbyBuffer.AsSpan(0, Math.Clamp(count, 0, _nearbyBuffer.Length));

    /// <summary>构建单帧 <see cref="DutyFlowContext"/> 快照。</summary>
    public DutyFlowContext Build(
        float nowSec,
        bool inCutscene,
        bool includeActors,
        bool hasWorldState,
        in DutyFlowWorldState lastWorldState,
        bool sawBetweenAreasSinceLastTick,
        bool sawMacroTeleportSinceLastTick)
    {
        var liveTerritoryId = _duty.GetCurrentTerritoryId();
        var useCached = hasWorldState && (liveTerritoryId == 0u || lastWorldState.TerritoryId == liveTerritoryId);
        var world = useCached ? lastWorldState : default;
        var livePlayer = _objectTable?.LocalPlayer;
        var liveDutyOver = _duty.IsOver();
        var inDuty = useCached ? world.InDuty : (_duty.IsBoundByDuty() || liveDutyOver);
        var territoryId = liveTerritoryId != 0u ? liveTerritoryId : world.TerritoryId;
        var playerPos = useCached
            ? world.PlayerPosition
            : (livePlayer is not null ? livePlayer.Position : (hasWorldState ? lastWorldState.PlayerPosition : Vector3.Zero));
        var playerId = useCached ? world.PlayerId : (livePlayer?.GameObjectId ?? 0UL);
        var isDutyOver = useCached ? world.IsDutyOver : liveDutyOver;
        var isDutyStarted = useCached ? world.IsDutyStarted : (_duty.IsDutyStarted() == true && !liveDutyOver);
        var playerRole = useCached ? world.PlayerRole : ResolveLivePlayerRole(livePlayer);

        var macroFeedback = ReadMacroFeedback();
        var inCombat = useCached ? world.InCombat : _auras.IsInCombat();
        var enableSetPosPullNpc = _configuration.DutyFlow.MovementMode == DutyFlowMovementMode.SetPos
            && _configuration.DutyFlow.SetPosPullNpc
            && inDuty;

        return new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = territoryId,
            InDuty = inDuty,
            InCombat = inCombat,
            IsDead = useCached ? world.IsDead : (livePlayer?.IsDead == true),
            IsBetweenAreas = _auras.IsBetweenAreas(),
            SawBetweenAreas = sawBetweenAreasSinceLastTick || _auras.IsBetweenAreas(),
            IsCutscene = inCutscene,
            IsDutyStarted = isDutyStarted,
            IsDutyOver = isDutyOver,
            IsPlayerBusy = (useCached ? world.IsCasting : (livePlayer?.IsCasting == true)) || _auras.IsPlayerOccupied(),
            IsYesNoOpen = inDuty && _dialog.IsOpen(),
            IsRevivePromptOpen = _dutyControl.IsRevivePromptOpen(),
            PlayerRole = playerRole,
            PlayerGameObjectId = playerId,
            PlayerPosition = playerPos,
            EncounterInBossBattle = useCached ? world.EncounterInBossBattle : _duty.InBossBattle(),
            CurrentTargetGameObjectId = useCached ? world.CurrentTargetObjectId : 0UL,
            IsMovementBlockedExternally = macroFeedback.BlockKind == MacroNavigationBlockKind.ExternalPreemption,
            MacroBlockKind = macroFeedback.BlockKind,
            IsMacroNavArrivedShort = macroFeedback.IsArrivedShort,
            MacroNavConsecutiveFailures = macroFeedback.ConsecutiveFailures,
            WasMacroMovingLastFrame = macroFeedback.WasMovingLastFrame,
            WasMacroTeleportedLastFrame = macroFeedback.WasTeleportedLastFrame || sawMacroTeleportSinceLastTick,
            EnableSetPosPullNpc = enableSetPosPullNpc,
            SetPosPullNpcCeilingY = ProbeSetPosPullNpcCeilingY(territoryId, enableSetPosPullNpc, inCombat),
            PartyActors = includeActors ? _world.Party : ReadOnlyMemory<DutyFlowActor>.Empty,
            NearbyActors = includeActors
                ? _nearbyBuffer.AsMemory(0, CollectNearbyActors(hasWorldState))
                : ReadOnlyMemory<DutyFlowActor>.Empty
        };
    }

    /// <summary>合并帧内敌人与附近可交互物件；冷启尚无缓存帧时从对象表补充在场 BattleNpc 防止漏检首领。</summary>
    public int CollectNearbyActors(bool hasWorldState)
    {
        var enemies = _world.Enemies;
        enemies.CopyTo(_nearbyBuffer);
        var count = enemies.Length;

        if (count == 0 && !hasWorldState && _objectTable is not null)
        {
            var localPlayerEntityId = _objectTable.LocalPlayer?.EntityId ?? 0u;
            var localPlayerObjectId = _objectTable.LocalPlayer?.GameObjectId ?? 0UL;
            Span<uint> partyOwnerIds = stackalloc uint[64];
            Span<ulong> partyGameObjectIds = stackalloc ulong[64];
            var partyOwnerCount = 0;
            var partyGameObjectCount = 0;
            if (localPlayerEntityId != 0u)
                partyOwnerIds[partyOwnerCount++] = localPlayerEntityId;
            if (localPlayerObjectId != 0UL)
                partyGameObjectIds[partyGameObjectCount++] = localPlayerObjectId;

            var party = _world.Party.Span;
            foreach (var obj in _objectTable)
            {
                if (partyOwnerCount >= partyOwnerIds.Length && partyGameObjectCount >= partyGameObjectIds.Length)
                    break;
                if (obj.EntityId == 0u || obj.EntityId == localPlayerEntityId)
                    continue;
                var isPartyOwner = obj is IPlayerCharacter;
                if (!isPartyOwner)
                {
                    for (var p = 0; p < party.Length; p++)
                    {
                        if (party[p].GameObjectId == obj.GameObjectId)
                        {
                            isPartyOwner = true;
                            break;
                        }
                    }
                }
                if (!isPartyOwner)
                    continue;
                if (partyOwnerCount < partyOwnerIds.Length)
                    partyOwnerIds[partyOwnerCount++] = obj.EntityId;
                if (obj.GameObjectId != 0UL && partyGameObjectCount < partyGameObjectIds.Length)
                    partyGameObjectIds[partyGameObjectCount++] = obj.GameObjectId;
            }

            foreach (var obj in _objectTable)
            {
                if (count >= _nearbyBuffer.Length)
                    break;
                if (obj is not IBattleChara { ObjectKind: ObjectKind.BattleNpc } npc)
                    continue;

                var isOwnedByParty = npc.OwnerId != 0u
                    && npc.OwnerId != 0xE000_0000u
                    && partyOwnerIds[..partyOwnerCount].Contains(npc.OwnerId);
                var isTargetingParty = npc.TargetObjectId != 0UL
                    && partyGameObjectIds[..partyGameObjectCount].Contains(npc.TargetObjectId);

                var flags = npc.StatusFlags;
                var isHostile = flags.HasFlag(StatusFlags.Hostile);
                var inCombat = flags.HasFlag(StatusFlags.InCombat);
                var matchesTrackedBoss = _world.TrackedPrimaryBossDataId != 0u && npc.BaseId == _world.TrackedPrimaryBossDataId;
                if (!DutyFlowWorldSensor.ShouldIncludeColdStartBattleNpc(
                        isOwnedByParty,
                        isHostile,
                        inCombat,
                        npc.IsDead,
                        npc.IsTargetable,
                        isTargetingParty,
                        matchesTrackedBoss,
                        out var effectiveHostile))
                {
                    continue;
                }

                var hpRatio = npc.MaxHp > 0u ? (float)npc.CurrentHp / npc.MaxHp : 1f;
                _nearbyBuffer[count++] = new DutyFlowActor
                {
                    GameObjectId = npc.GameObjectId,
                    DataId = npc.BaseId,
                    Kind = DutyFlowActorKind.Enemy,
                    Position = npc.Position,
                    HpRatio = hpRatio,
                    MpRatio = 1f,
                    IsDead = npc.IsDead,
                    IsHostile = effectiveHostile,
                    InCombat = inCombat,
                    HitboxRadiusYalms = npc.HitboxRadius,
                    IsBoss = matchesTrackedBoss,
                    CurrentTargetObjectId = npc.TargetObjectId
                };
            }
        }

        var interactCount = _worldInteraction.CopyInteractables(_interactScratch, InteractableScanRangeYalms);
        for (var i = 0; i < interactCount && count < _nearbyBuffer.Length; i++)
        {
            ref readonly var item = ref _interactScratch[i];
            _nearbyBuffer[count++] = new DutyFlowActor
            {
                GameObjectId = item.EntityId,
                DataId = item.DataId,
                Kind = item.Kind switch
                {
                    WorldInteractableKind.Treasure => DutyFlowActorKind.Chest,
                    WorldInteractableKind.EventNpc => DutyFlowActorKind.Npc,
                    WorldInteractableKind.AreaExit => DutyFlowActorKind.Shortcut,
                    WorldInteractableKind.EventObject when item.DataId == DungeonShortcutDataId => DutyFlowActorKind.Shortcut,
                    _ => DutyFlowActorKind.Interactable
                },
                Position = item.PositionYalms,
                HitboxRadiusYalms = item.HitboxRadiusYalms,
                IsInteractable = item.IsInteractable,
                IsRepairNpc = item.Kind == WorldInteractableKind.EventNpc && _npcRepair.IsRepairNpc(item.DataId)
            };
        }

        return count;
    }

    private float? ProbeSetPosPullNpcCeilingY(uint territoryId, bool enableSetPosPullNpc, bool inCombat)
    {
        if (!enableSetPosPullNpc
            || inCombat
            || _flowEngine.IsSetPosPullNpcBypassedByDocument
            || _collision is not { IsAvailable: true }
            || !_flowEngine.TryGetCurrentSetPosPullTarget(out var target))
        {
            return null;
        }

        if (_hasSetPosPullCeilingCache
            && _setPosPullCeilingCacheTerritoryId == territoryId
            && Vector3.DistanceSquared(_setPosPullCeilingCacheTarget, target) <= 0.25f)
        {
            return _setPosPullCeilingCacheY;
        }

        var origin = new Vector3(target.X, target.Y + 1.5f, target.Z);
        float? ceilingY = _collision.TryRaycast(origin, Vector3.UnitY, 65f, out var hit)
            ? hit.Point.Y
            : null;
        _hasSetPosPullCeilingCache = true;
        _setPosPullCeilingCacheTerritoryId = territoryId;
        _setPosPullCeilingCacheTarget = target;
        _setPosPullCeilingCacheY = ceilingY;
        return ceilingY;
    }

    private (MacroNavigationBlockKind BlockKind, bool IsArrivedShort, int ConsecutiveFailures, bool WasMovingLastFrame, bool WasTeleportedLastFrame) ReadMacroFeedback()
    {
        if (_movementArbiter is not null)
        {
            var fb = _movementArbiter.GetMacroFeedback();
            var blockKind = fb.BlockKind switch
            {
                MovementMacroBlockKind.ExternalPreemption => MacroNavigationBlockKind.ExternalPreemption,
                MovementMacroBlockKind.NavexPlanning => MacroNavigationBlockKind.NavexPlanning,
                MovementMacroBlockKind.NavexFailed => MacroNavigationBlockKind.NavexFailed,
                MovementMacroBlockKind.NavexPartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
                _ => MacroNavigationBlockKind.None
            };
            return (blockKind, fb.IsMacroArrivedShort, fb.MacroConsecutiveFailures, fb.WasMacroDrivingMovement, fb.WasMacroTeleported);
        }

        if (_navex is null)
            return (MacroNavigationBlockKind.None, false, 0, false, false);

        var fallbackKind = _navex.Status switch
        {
            MacroNavigationStatus.Planning => MacroNavigationBlockKind.NavexPlanning,
            MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted => MacroNavigationBlockKind.NavexFailed,
            MacroNavigationStatus.PartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
            _ => MacroNavigationBlockKind.None
        };
        return (fallbackKind, _navex.IsArrivedShort, _navex.ConsecutiveFailures, false, false);
    }

    private static DutyFlowRoleCategory ResolveLivePlayerRole(IPlayerCharacter? livePlayer)
    {
        if (livePlayer is null)
            return DutyFlowRoleCategory.None;

        var rowId = livePlayer.ClassJob.RowId;
        var jobId = Enum.IsDefined((JobId)rowId) ? (JobId)rowId : (JobId?)null;
        return CombatPositioningController.ResolveEffectiveRole(jobId, fallbackRole: null) switch
        {
            JobRole.Tank => DutyFlowRoleCategory.Tank,
            JobRole.MeleeDps => DutyFlowRoleCategory.Melee,
            JobRole.RangedDps => DutyFlowRoleCategory.Ranged,
            JobRole.Healer => DutyFlowRoleCategory.Healer,
            JobRole.MagicDps => DutyFlowRoleCategory.Caster,
            _ => DutyFlowRoleCategory.None
        };
    }
}
