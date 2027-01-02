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

/// <summary>MemApiCombatFrameSnapshotSource 实体采样、读条朝向/落点与原生字段读取分部。</summary>
internal sealed partial class MemApiCombatFrameSnapshotSource
{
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
            _lastTargetSigns = ReadAllTargetSignsSnapshot();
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
            CastRemainingMs: CastRemainingMs(cast),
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
            EffectiveResolveRemainingMs = EffectiveResolveRemainingMs(cast, gameObject.EntityId == localPlayerId),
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

    // 借用原生 MarkingController 的全部 17 个标记槽位并映射回战斗帧 EntityId（零堆分配）。
    private unsafe TargetSignSnapshot ReadAllTargetSignsSnapshot()
    {
        if (clientState is not { IsLoggedIn: true })
            return default;

        var controller = MarkingController.StaticAddressPointers.pInstance;
        if (controller == null)
            return default;

        var markers = controller->Markers;
        var limit = Math.Min(markers.Length, TargetSignSnapshot.MaxSlots);
        TargetSignBuffer targets = default;
        uint activeMask = 0;
        for (var i = 0; i < limit; i++)
        {
            var gameObjectId = markers[i].Id;
            if (gameObjectId is 0 or 0xE0000000)
                continue;
            var entityId = _gameObjectToEntityId.TryGetValue(gameObjectId, out var mapped)
                ? mapped
                : (gameObjectId <= uint.MaxValue ? (uint)gameObjectId : 0u);
            if (entityId == 0u)
                continue;
            targets[i] = entityId;
            activeMask |= 1u << i;
        }

        return new TargetSignSnapshot(targets, activeMask);
    }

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
        var rawTargetId = (ulong)value.TargetId;
        if (useFrameMap)
        {
            if (ResolveEntityIdFromMap(value.TargetId) is { } mappedId)
                return mappedId;
            if (rawTargetId <= uint.MaxValue && _entityIdToBattleChara.ContainsKey((uint)rawTargetId))
                return rawTargetId;
            return null;
        }
        if (objectTable.SearchById(value.TargetId) is { EntityId: > 0 and not 0xE0000000 and var entityId })
            return entityId;
        if (rawTargetId <= uint.MaxValue
            && objectTable.SearchByEntityId((uint)rawTargetId) is { EntityId: > 0 and not 0xE0000000 and var fallbackId })
            return fallbackId;
        return null;
    }

    // CastRemainingMs 仅返回读条本体剩余（TotalCastTime - CurrentCastTime）；非本地 NPC 的 +0.3s 判定尾延迟由 EffectiveResolveRemainingMs 单独承载。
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
                return null;
            }
        }
        if (float.IsFinite(value.Rotation) && MathF.Abs(value.Rotation) > 1e-6f)
            return value.Rotation;
        if (_eventCapture is MemApiCombatEventCapture fallbackCapture
            && fallbackCapture.TryGetLastCastRotation(entityId, value.ActionId, out var fallbackRot))
            return fallbackRot;
        return null;
    }

    private static long? CastRemainingMs(in CastInfo? cast)
    {
        if (cast is not { IsCasting: true } value) return null;
        var remaining = value.TotalCastTime - value.CurrentCastTime;
        if (!float.IsFinite(remaining)) return null;
        return (long)Math.Max(0f, remaining * 1000f);
    }

    private static long? EffectiveResolveRemainingMs(in CastInfo? cast, bool local)
    {
        if (local || cast is not { IsCasting: true } value) return null;
        var remaining = value.TotalCastTime - value.CurrentCastTime;
        if (!float.IsFinite(remaining)) return null;
        return (long)Math.Max(0f, (remaining + NpcCastFinishDelaySeconds) * 1000f);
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
