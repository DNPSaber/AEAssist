using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 对象层支撑：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // 提交前的 live 校验用：从世界的三处记录（玩家 / 实体表 / 队伍表）里现查，不缓存字段副本。
    //
    // 本地玩家那一支不能少：`ActionTargetResolver` 把 `ActionTarget.Self` 解析成
    // `frame.Player.ObjectId`，而世界的玩家记录是独立的一份——场景没把玩家放进实体表时，
    // "给自己上 buff"会被判成"目标已死亡或不可选中"。只看实体表与队伍表时，
    // `WorldObjectReader.TryRead` 的玩家支与这里是同一个问题两条路两个答案。
    public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity)
    {
        if (!_sourceLost)
        {
            if (objectId == _player.ObjectId)
            {
                // 分类口径同 `MemApiCombatFrameSnapshotSource`（PartyMember/Friendly），DataId 同 `WorldObjectReader`（`(uint)player.Job`），避免实时校验与帧实体分区不一致。
                entity = new EntitySnapshot(
                    _player.ObjectId,
                    DataId: (uint)_player.Job,
                    IsPartyMember(objectId) ? CombatEntityCategory.PartyMember : CombatEntityCategory.Friendly,
                    _player.PositionYalms,
                    HitboxRadiusYalms: _player.HitboxRadiusYalms,
                    _player.FacingRadians,
                    IsMoving: null,
                    IsCasting: CastingActionId != 0,
                    CastActionId: CastingActionId == 0 ? null : CastingActionId,
                    CastRemainingMs: CastRemainingMs,
                    IsTargetable: !_player.IsDead,
                    IsHostile: false,
                    IsDead: _player.IsDead,
                    InCombat: null,
                    CurrentHp: _player.CurrentHp,
                    MaxHp: _player.MaxHp,
                    CurrentMp: _player.CurrentMp,
                    MaxMp: _player.MaxMp,
                    CurrentTargetObjectId: _currentTarget.ObjectId)
                {
                    ObjectKind = EntityObjectKind.Player,
                    CastTotalMs = CastTotalMs
                };
                return true;
            }

            for (var index = 0; index < _entityCount; index++)
            {
                if (_entities[index].Snapshot.ObjectId == objectId)
                {
                    entity = WithOmnidirectional(WithEntityObjectKind(_entities[index]));
                    return true;
                }
            }

            for (var index = 0; index < _partyCount; index++)
            {
                if (_party[index].ObjectId != objectId)
                    continue;
                var member = _party[index];
                entity = new EntitySnapshot(member.ObjectId, 0, CombatEntityCategory.PartyMember, member.PositionYalms, member.HitboxRadiusYalms, member.FacingRadians, null, member.IsCasting, member.CastActionId, member.CastRemainingMs, member.IsTargetable, false, member.IsDead, null, member.CurrentHp, member.MaxHp, member.CurrentMp, member.MaxMp, null)
                {
                    ObjectKind = member.IsNpcBuddy ? EntityObjectKind.BattleNpc : EntityObjectKind.Player
                };
                return true;
            }
        }

        entity = default;
        return false;
    }

    private static EntitySnapshot WithEntityObjectKind(in SimEntity entity) =>
        entity.Snapshot.ObjectKind is null && entity.ObjectKind is { } simKind
            ? entity.Snapshot with { ObjectKind = ToEntityObjectKind(simKind) }
            : entity.Snapshot;

    private static EntityObjectKind ToEntityObjectKind(SimObjectKind kind) => kind switch
    {
        SimObjectKind.Pc => EntityObjectKind.Player,
        SimObjectKind.BattleNpc => EntityObjectKind.BattleNpc,
        SimObjectKind.EventNpc => EntityObjectKind.EventNpc,
        SimObjectKind.Treasure => EntityObjectKind.Treasure,
        SimObjectKind.Aetheryte => EntityObjectKind.Aetheryte,
        SimObjectKind.GatheringPoint => EntityObjectKind.GatheringPoint,
        SimObjectKind.EventObj => EntityObjectKind.EventObj,
        SimObjectKind.Mount => EntityObjectKind.MountType,
        SimObjectKind.Companion => EntityObjectKind.Companion,
        SimObjectKind.Retainer => EntityObjectKind.Retainer,
        SimObjectKind.Area => EntityObjectKind.Area,
        SimObjectKind.Housing => EntityObjectKind.Housing,
        SimObjectKind.Cutscene => EntityObjectKind.Cutscene,
        SimObjectKind.CardStand => EntityObjectKind.CardStand,
        SimObjectKind.Ornament => EntityObjectKind.Ornament,
        _ => EntityObjectKind.Unknown
    };

    private EntitySnapshot WithOmnidirectional(in EntitySnapshot snapshot) =>
        snapshot.IsOmnidirectional is null && TryReadOmnidirectional(snapshot.DataId, out var omnidirectional)
            ? snapshot with { IsOmnidirectional = omnidirectional }
            : snapshot;

    private bool IsPartyMember(ulong objectId)
    {
        for (var index = 0; index < _partyCount; index++)
        {
            if (_party[index].ObjectId == objectId)
                return true;
        }

        return false;
    }
}

