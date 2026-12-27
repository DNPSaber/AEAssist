using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using GameObjectId = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObjectId;
using NativeCharacter = FFXIVClientStructs.FFXIV.Client.Game.Character.Character;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace AEAssist4.NativeLayout.Tests;

// 验证原生战斗事件采集器（环形缓冲窥视/提交/溢出）、ActorControl/NpcYell/TimelineSync 解码与快照源边沿差分。
public sealed unsafe class CombatEventCaptureTests
{
    [Fact]
    public void RingBufferPeekCommitPreservesEventsAcrossSkippedFramesAndFlagsOverflow()
    {
        var capture = CreateCapture(out var clock);
        clock.ElapsedMs = 100;
        capture.Enqueue(CombatEventKind.Headmarker, 10, 139, 100, targetObjectId: 1);
        capture.Enqueue(CombatEventKind.Tether, 10, 84, 105, targetObjectId: 2);
        capture.Enqueue(CombatEventKind.MapEffect, 0, 0x00020001u, 110, auxiliaryValue: 12);

        Span<CombatEvent> buffer = new CombatEvent[16];
        var count = capture.CopyPendingEvents(buffer, out var overflowed);
        Assert.Equal(3, count);
        Assert.False(overflowed);
        Assert.Equal(MemApiCombatEventCapture.CaptureSourceOrdinal, buffer[0].SourceOrdinal);
        Assert.Equal(1UL, buffer[0].SourceSequence);
        Assert.Equal(2UL, buffer[1].SourceSequence);
        Assert.Equal(3UL, buffer[2].SourceSequence);

        // 模拟跳帧（未调用 AdvancePublished）：追加新事件后，前 3 条必须依然保留。
        capture.Enqueue(CombatEventKind.NpcYell, 10, 501, 120);
        count = capture.CopyPendingEvents(buffer, out overflowed);
        Assert.Equal(4, count);
        Assert.False(overflowed);

        // 部分提交（例如目标缓冲只能容纳 2 条）：只推进前 2 条，其余保留到下一帧。
        capture.AdvancePublished(2);
        count = capture.CopyPendingEvents(buffer, out overflowed);
        Assert.Equal(2, count);
        Assert.Equal(3UL, buffer[0].SourceSequence);
        Assert.Equal(4UL, buffer[1].SourceSequence);

        capture.AdvancePublished(2);
        count = capture.CopyPendingEvents(buffer, out overflowed);
        Assert.Equal(0, count);

        // 环形缓冲溢出（容量 512，写入 515 条）：丢弃最旧 3 条并标记 overflowed。
        for (var i = 0; i < MemApiCombatEventCapture.RingCapacity + 3; i++)
            capture.Enqueue(CombatEventKind.PlayActionTimeline, 20, (uint)(100 + i), 200 + i);

        var large = new CombatEvent[MemApiCombatEventCapture.RingCapacity];
        count = capture.CopyPendingEvents(large, out overflowed);
        Assert.Equal(MemApiCombatEventCapture.RingCapacity, count);
        Assert.True(overflowed);
        // 序号从前面已用 4 条继续递增：总计写入 4 + 515 = 519，保留最后 512 条即 8..519。
        Assert.Equal(8UL, large[0].SourceSequence);
        Assert.Equal(519UL, large[^1].SourceSequence);

        capture.AdvancePublished(count);
        Assert.Equal(0, capture.CopyPendingEvents(large, out overflowed));
        Assert.False(overflowed);
    }

    [Fact]
    public void SnapshotSourceCopyEventsRetainsAcrossFrameSkipReportsOverflowAndSortsDeterministically()
    {
        var capture = CreateCapture(out var clock);
        clock.ElapsedMs = 100;
        var nextRead = new ActionSequenceRead(true, true, 10, 777);
        var source = CreateSnapshotSource(clock, localPlayer: Player(1), capture: capture, readActionSequence: () => nextRead);

        // 帧 1：同时出现动作序列（序号位 1）、采集事件（序号位 2）。
        capture.Enqueue(CombatEventKind.Headmarker, 50, 139, 100, targetObjectId: 1);
        capture.Enqueue(CombatEventKind.DirectorUpdate, 50, 0x40000001u, 90, auxiliaryValue: 2);

        Span<CombatEvent> batch = new CombatEvent[16];
        var count = source.CopyEvents(0, 100, batch, out var loss);
        Assert.Equal(3, count);
        Assert.Equal(EventLossKind.Complete, loss.Kind);
        // 排序：(ObservedAtMs, SourceOrdinal, SourceSequence)
        Assert.Equal(CombatEventKind.DirectorUpdate, batch[0].Kind);
        Assert.Equal(90, batch[0].ObservedAtMs);
        Assert.Equal(CombatEventKind.RequestAccepted, batch[1].Kind);
        Assert.Equal((ushort)1, batch[1].SourceOrdinal);
        Assert.Equal(CombatEventKind.Headmarker, batch[2].Kind);
        Assert.Equal((ushort)2, batch[2].SourceOrdinal);

        // 模拟跳帧（未调 OnPublished）：再次 CopyEvents 不丢事件且保留已观测到的动作序列与采集事件。
        nextRead = new ActionSequenceRead(true, false, 10, 0);
        var skippedCount = source.CopyEvents(100, 116, batch, out loss);
        Assert.Equal(3, skippedCount);

        // 真正发布后，游标提交，再次 CopyEvents 为空。
        source.OnPublished();
        var afterPublish = source.CopyEvents(100, 116, batch, out loss);
        Assert.Equal(0, afterPublish);
        Assert.Equal(EventLossKind.Complete, loss.Kind);

        // 环形缓冲溢出传播到 EventLoss.Partial("RingBufferOverflow")。
        for (var i = 0; i < MemApiCombatEventCapture.RingCapacity + 2; i++)
            capture.Enqueue(CombatEventKind.MapEffect, 0, (uint)i, 200 + i, auxiliaryValue: 1);

        var truncatedDest = new CombatEvent[32];
        count = source.CopyEvents(116, 800, truncatedDest, out loss);
        Assert.Equal(32, count);
        Assert.Equal(EventLossKind.Partial, loss.Kind);
        Assert.Equal("RingBufferOverflow", loss.Reason);

        source.OnPublished();
        // 剩余事件仍在，但目标缓冲小于剩余数时报 DestinationTruncated。
        count = source.CopyEvents(800, 816, truncatedDest, out loss);
        Assert.Equal(32, count);
        Assert.Equal(EventLossKind.Partial, loss.Kind);
        Assert.Equal("DestinationTruncated", loss.Reason);
    }

    [Fact]
    public void SnapshotSourceDiffsEnemyCastStartFinishCancelAndSuppressesDuplicateCancel()
    {
        var clock = new FakeClock { ElapsedMs = 1000 };
        var capture = CreateCapture(out _);
        var castVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &PresentCastInfo };
        var bossNative = new CharacterWithCast
        {
            Character = new() { VirtualTable = &castVtable },
            Cast = new()
            {
                IsCasting = true,
                ActionId = 3001,
                TargetId = new() { Id = 1UL },
                CurrentCastTime = 0.0f,
                TotalCastTime = 2.0f
            }
        };
        var player = Player(1);
        var boss = BattleNpc(20, 9999, StatusFlags.Hostile | StatusFlags.InCombat, (nint)(&bossNative));
        var entitiesBuffer = new EntitySnapshot[8];
        var eventsBuffer = new CombatEvent[16];

        var source = CreateSnapshotSource(clock, [player, boss], localPlayer: player, attackableId: 20, capture: capture);

        // 1) 起读：CastStarted (SourceOrdinal = 3)
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        var eventCount = source.CopyEvents(984, 1000, eventsBuffer, out var loss);
        Assert.Equal(1, eventCount);
        Assert.Equal(EventLossKind.Complete, loss.Kind);
        Assert.Equal(CombatEventKind.CastStarted, eventsBuffer[0].Kind);
        Assert.Equal(20UL, eventsBuffer[0].ActorObjectId);
        Assert.Equal(3001u, eventsBuffer[0].ActionId);
        Assert.Equal(1UL, eventsBuffer[0].TargetObjectId);
        Assert.Equal((ushort)3, eventsBuffer[0].SourceOrdinal);
        source.OnPublished();

        // 2) 读条剩余 <= 500ms（1.9s / 2.0s + 0.3s 补偿 = 400ms <= 500ms）不重复发事件
        clock.ElapsedMs = 1900;
        bossNative.Cast.CurrentCastTime = 1.9f;
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        Assert.Equal(0, source.CopyEvents(1000, 1900, eventsBuffer, out _));
        source.OnPublished();

        // 3) 读条消失且此前剩余 <= 500ms -> CastFinished
        clock.ElapsedMs = 2000;
        bossNative.Cast.IsCasting = false;
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        eventCount = source.CopyEvents(1900, 2000, eventsBuffer, out _);
        Assert.Equal(1, eventCount);
        Assert.Equal(CombatEventKind.CastFinished, eventsBuffer[0].Kind);
        Assert.Equal(20UL, eventsBuffer[0].ActorObjectId);
        Assert.Equal(3001u, eventsBuffer[0].ActionId);
        source.OnPublished();

        // 4) 第二次读条在剩余 > 500ms 时突然消失且未收到 ActorControl(15) -> CastCancelled
        clock.ElapsedMs = 3000;
        bossNative.Cast = new() { IsCasting = true, ActionId = 3002, CurrentCastTime = 0.0f, TotalCastTime = 3.0f };
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        Assert.Equal(1, source.CopyEvents(2000, 3000, eventsBuffer, out _));
        Assert.Equal(CombatEventKind.CastStarted, eventsBuffer[0].Kind);
        source.OnPublished();

        clock.ElapsedMs = 3500;
        bossNative.Cast.IsCasting = false;
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        eventCount = source.CopyEvents(3000, 3500, eventsBuffer, out _);
        Assert.Equal(1, eventCount);
        Assert.Equal(CombatEventKind.CastCancelled, eventsBuffer[0].Kind);
        Assert.Equal(3002u, eventsBuffer[0].ActionId);
        source.OnPublished();

        // 5) 第三次读条在剩余 > 500ms 时收到 ActorControl(15) 取消，再消失 -> 只保留 capture 的 CastCancelled，不重复发出
        clock.ElapsedMs = 4000;
        bossNative.Cast = new() { IsCasting = true, ActionId = 3003, CurrentCastTime = 0.0f, TotalCastTime = 3.0f };
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        Assert.Equal(1, source.CopyEvents(3500, 4000, eventsBuffer, out _));
        source.OnPublished();

        clock.ElapsedMs = 4100;
        capture.Enqueue(CombatEventKind.CastCancelled, 20, 3003, 4050);
        // 按 CombatFramePublisher 顺序先 CopyEvents 再 TryCopyEntities
        eventCount = source.CopyEvents(4000, 4100, eventsBuffer, out _);
        Assert.Equal(1, eventCount);
        Assert.Equal(CombatEventKind.CastCancelled, eventsBuffer[0].Kind);
        Assert.Equal((ushort)2, eventsBuffer[0].SourceOrdinal);
        bossNative.Cast.IsCasting = false;
        Assert.True(source.TryCopyEntities(entitiesBuffer, out _));
        source.OnPublished();

        clock.ElapsedMs = 4116;
        Assert.Equal(0, source.CopyEvents(4100, 4116, eventsBuffer, out _));
    }

    [Fact]
    public void SnapshotSourceDiffsStatusAddedStackIncreasedAndRemoved()
    {
        var clock = new FakeClock { ElapsedMs = 100 };
        var statusVtable = new NativeCharacter.CharacterVirtualTable { GetStatusManager = &PresentStatusManager };
        var bossNative = new CharacterWithStatuses { Character = new() { VirtualTable = &statusVtable } };
        bossNative.Statuses.Status[0] = new()
        {
            StatusId = 2001,
            Param = 1,
            RemainingTime = 15f,
            SourceObject = new() { Id = 0x100000007UL }
        };
        var boss = BattleNpc(20, 9999, StatusFlags.Hostile, (nint)(&bossNative));
        var source = CreateSnapshotSource(clock, [boss], attackableId: 20);
        var statusesBuffer = new StatusSnapshot[8];
        var eventsBuffer = new CombatEvent[8];

        // 1) 状态初次出现 -> StatusApplied (AuxiliaryValue = 1)
        Assert.True(source.TryCopyStatuses(statusesBuffer, out var statusCount));
        Assert.Equal(1, statusCount);
        var eventCount = source.CopyEvents(0, 100, eventsBuffer, out _);
        Assert.Equal(1, eventCount);
        Assert.Equal(CombatEventKind.StatusApplied, eventsBuffer[0].Kind);
        Assert.Equal(7UL, eventsBuffer[0].ActorObjectId);
        Assert.Equal(2001u, eventsBuffer[0].ActionId);
        Assert.Equal(20UL, eventsBuffer[0].TargetObjectId);
        Assert.Equal(1u, eventsBuffer[0].AuxiliaryValue);
        source.OnPublished();

        // 2) 层数未变 -> 无事件
        clock.ElapsedMs = 150;
        Assert.True(source.TryCopyStatuses(statusesBuffer, out _));
        Assert.Equal(0, source.CopyEvents(100, 150, eventsBuffer, out _));
        source.OnPublished();

        // 3) 层数从 1 增至 3 -> StatusApplied (AuxiliaryValue = 3)
        clock.ElapsedMs = 200;
        bossNative.Statuses.Status[0].Param = 3;
        Assert.True(source.TryCopyStatuses(statusesBuffer, out _));
        eventCount = source.CopyEvents(150, 200, eventsBuffer, out _);
        Assert.Equal(1, eventCount);
        Assert.Equal(CombatEventKind.StatusApplied, eventsBuffer[0].Kind);
        Assert.Equal(3u, eventsBuffer[0].AuxiliaryValue);
        source.OnPublished();

        // 4) 状态移除 -> StatusRemoved
        clock.ElapsedMs = 250;
        bossNative.Statuses.Status[0] = default;
        Assert.True(source.TryCopyStatuses(statusesBuffer, out statusCount));
        Assert.Equal(0, statusCount);
        eventCount = source.CopyEvents(200, 250, eventsBuffer, out _);
        Assert.Equal(1, eventCount);
        Assert.Equal(CombatEventKind.StatusRemoved, eventsBuffer[0].Kind);
        Assert.Equal(7UL, eventsBuffer[0].ActorObjectId);
        Assert.Equal(2001u, eventsBuffer[0].ActionId);
        Assert.Equal(20UL, eventsBuffer[0].TargetObjectId);
    }

    [Fact]
    public void SnapshotSourcePreservesZeroActorForEnvironmentalStatusesOnLocalPlayer()
    {
        var clock = new FakeClock { ElapsedMs = 100 };
        var statusVtable = new NativeCharacter.CharacterVirtualTable { GetStatusManager = &PresentStatusManager };
        var playerNative = new CharacterWithStatuses { Character = new() { VirtualTable = &statusVtable } };
        const uint localPlayerId = 42;
        const uint partyHealerId = 9;
        // 槽位 0：场地毒池环境 DoT（SourceObject = 0）
        playerNative.Statuses.Status[0] = new()
        {
            StatusId = 3001,
            Param = 1,
            RemainingTime = 12f,
            SourceObject = new() { Id = 0UL }
        };
        // 槽位 1：无效对象哨兵（SourceObject = 0xE0000000）的环境状态
        playerNative.Statuses.Status[1] = new()
        {
            StatusId = 3002,
            Param = 1,
            RemainingTime = 10f,
            SourceObject = new() { Id = 0xE000_0000UL }
        };
        // 槽位 2：友方治疗施加的常规增益（SourceObject = partyHealerId）
        playerNative.Statuses.Status[2] = new()
        {
            StatusId = 158,
            Param = 1,
            RemainingTime = 15f,
            SourceObject = new() { Id = 0x1_0000_0000UL | partyHealerId }
        };

        var player = Player(localPlayerId, (nint)(&playerNative));
        var source = CreateSnapshotSource(clock, [player], localPlayer: player);
        var statusesBuffer = new StatusSnapshot[8];
        var eventsBuffer = new CombatEvent[8];

        // 1) 施加边沿：环境状态保留 ActorObjectId == 0UL 且 TargetObjectId == localPlayerId；友方增益保留真实来源 ID。
        Assert.True(source.TryCopyStatuses(statusesBuffer, out var statusCount));
        Assert.Equal(3, statusCount);
        var eventCount = source.CopyEvents(0, 100, eventsBuffer, out _);
        Assert.Equal(3, eventCount);
        var applied = eventsBuffer[..eventCount].ToArray();

        Assert.Contains(applied, e => e.Kind == CombatEventKind.StatusApplied
            && e.ActionId == 3001u
            && e.ActorObjectId == 0UL
            && e.TargetObjectId == localPlayerId
            && e.AuxiliaryValue == 1u);
        Assert.Contains(applied, e => e.Kind == CombatEventKind.StatusApplied
            && e.ActionId == 3002u
            && e.ActorObjectId == 0UL
            && e.TargetObjectId == localPlayerId
            && e.AuxiliaryValue == 1u);
        Assert.Contains(applied, e => e.Kind == CombatEventKind.StatusApplied
            && e.ActionId == 158u
            && e.ActorObjectId == partyHealerId
            && e.TargetObjectId == localPlayerId);
        source.OnPublished();

        // 2) 移出毒池并移除状态：StatusRemoved 同样保留 ActorObjectId == 0UL 且 TargetObjectId == localPlayerId。
        clock.ElapsedMs = 200;
        playerNative.Statuses.Status[0] = default;
        playerNative.Statuses.Status[1] = default;
        Assert.True(source.TryCopyStatuses(statusesBuffer, out statusCount));
        Assert.Equal(1, statusCount);
        eventCount = source.CopyEvents(100, 200, eventsBuffer, out _);
        Assert.Equal(2, eventCount);
        var removed = eventsBuffer[..eventCount].ToArray();

        Assert.Contains(removed, e => e.Kind == CombatEventKind.StatusRemoved
            && e.ActionId == 3001u
            && e.ActorObjectId == 0UL
            && e.TargetObjectId == localPlayerId);
        Assert.Contains(removed, e => e.Kind == CombatEventKind.StatusRemoved
            && e.ActionId == 3002u
            && e.ActorObjectId == 0UL
            && e.TargetObjectId == localPlayerId);
    }

    [Fact]
    public void SnapshotSourceCopiesEventObjEntitiesAndReadsNativeEventStateWithoutTrustSampling()
    {
        var clock = new FakeClock { ElapsedMs = 500 };
        var activePuddleNative = new NativeGameObject { EventState = 0 };
        var despawnedPuddleNative = new NativeGameObject { EventState = 7 };

        const uint voidzoneOid = 0x1E9E3Cu;
        var activePuddle = EventObj(0xE000_0000u, voidzoneOid, new Vector3(10f, 0f, -5f), (nint)(&activePuddleNative));
        var despawnedPuddle = EventObj(0xE000_0000u, voidzoneOid, new Vector3(-8f, 0f, 4f), (nint)(&despawnedPuddleNative));
        var offlinePuddle = EventObj(0xE000_0000u, voidzoneOid, Vector3.Zero, address: 0);
        var invalidAddrPuddle = EventObj(0xE000_0000u, voidzoneOid, Vector3.One, address: 0x1234);
        var npc = BattleNpc(20, 9999, StatusFlags.Hostile, address: 0);

        // 默认不启用 SetTrustActiveSampling(true)，模拟常规战斗全帧采样路径。
        var source = CreateSnapshotSource(clock, [activePuddle, despawnedPuddle, offlinePuddle, invalidAddrPuddle, npc], localPlayer: Player(1), attackableId: 20);
        var entities = new EntitySnapshot[8];

        Assert.True(source.TryCopyEntities(entities, out var count));
        Assert.Equal(5, count);

        Assert.Equal(EntityObjectKind.EventObj, entities[0].ObjectKind);
        Assert.Equal(voidzoneOid, entities[0].DataId);
        Assert.Equal((byte)0, entities[0].EventState);

        Assert.Equal(EntityObjectKind.EventObj, entities[1].ObjectKind);
        Assert.Equal(voidzoneOid, entities[1].DataId);
        Assert.Equal((byte)7, entities[1].EventState);

        // 离线空地址与无效指针安全降级为 null，不抛出异常。
        Assert.Equal(EntityObjectKind.EventObj, entities[2].ObjectKind);
        Assert.Null(entities[2].EventState);
        Assert.Equal(EntityObjectKind.EventObj, entities[3].ObjectKind);
        Assert.Null(entities[3].EventState);

        // 非 EventObj 实体在未启用 Trust 采样时保持不额外读取原生 EventState。
        Assert.Equal(EntityObjectKind.BattleNpc, entities[4].ObjectKind);
        Assert.Null(entities[4].EventState);

        // 原生 EventState 由 0 变为 7 后，下一帧实时反映退场状态。
        activePuddleNative.EventState = 7;
        Assert.True(source.TryCopyEntities(entities, out count));
        Assert.Equal(5, count);
        Assert.Equal((byte)7, entities[0].EventState);
    }

    [Theory]
    [InlineData(15u, 0u, 0u, 3210u, CombatEventKind.CastCancelled, 3210u, null, 0u)]
    [InlineData(34u, 139u, 77u, 0u, CombatEventKind.Headmarker, 139u, 77UL, 0u)]
    [InlineData(34u, 140u, 0xE0000000u, 0u, CombatEventKind.Headmarker, 140u, 20UL, 0u)]
    [InlineData(35u, 0u, 84u, 99u, CombatEventKind.Tether, 84u, 99UL, 0u)]
    [InlineData(35u, 0u, 85u, 0xE0000000u, CombatEventKind.Tether, 85u, null, 0u)]
    [InlineData(47u, 0u, 84u, 0u, CombatEventKind.TetherBroken, 84u, null, 0u)]
    [InlineData(109u, 0x800375A1u, 0x40000001u, 55u, CombatEventKind.DirectorUpdate, 0x40000001u, null, 55u)]
    [InlineData(407u, 0x10000123u, 0u, 0u, CombatEventKind.PlayActionTimeline, 0x0123u, null, 0u)]
    [InlineData(409u, 0x10000004u, 0u, 0u, CombatEventKind.EventObjectState, 4u, null, 0u)]
    [InlineData(413u, 0x0003u, 0x0007u, 0u, CombatEventKind.EventObjectAnimation, 0x00030007u, null, 0u)]
    [InlineData(413u, 0x10004u, 0x20010u, 0u, CombatEventKind.EventObjectAnimation, 0x00040010u, null, 0u)]
    [InlineData(413u, 0x0004u, 0x0020u, 0u, CombatEventKind.EventObjectAnimation, 0x00040020u, null, 0u)]
    public void TryDecodeActorControlMapsAllSupportedCategories(
        uint category,
        uint p1,
        uint p2,
        uint p3,
        CombatEventKind expectedKind,
        uint expectedActionId,
        ulong? expectedTarget,
        uint expectedAux)
    {
        Assert.True(MemApiCombatEventCapture.TryDecodeActorControl(
            actorId: 20, category, p1, p2, p3,
            out var kind, out var actionId, out var target, out var aux));
        Assert.Equal(expectedKind, kind);
        Assert.Equal(expectedActionId, actionId);
        Assert.Equal(expectedTarget, target);
        Assert.Equal(expectedAux, aux);
    }

    [Fact]
    public void DecodersHandleNpcYellTimelineSyncMapEffectAndMultiMapEffectAndSimulatorMocks()
    {
        Assert.False(MemApiCombatEventCapture.TryDecodeActorControl(20, 410, 4, 0x20, 0, out _, out _, out _, out _));
        Assert.False(MemApiCombatEventCapture.TryDecodeActorControl(20, 9999, 1, 2, 3, out _, out _, out _, out _));

        // NpcYell: SourceID at +0 (ulong), Message at +0xC (ushort)
        Span<byte> yellPacket = stackalloc byte[0x10];
        BinaryPrimitives.WriteUInt64LittleEndian(yellPacket, 0x40001234UL);
        BinaryPrimitives.WriteUInt16LittleEndian(yellPacket[0x0C..], 7788);
        fixed (byte* yellPtr = yellPacket)
        {
            Assert.True(MemApiCombatEventCapture.TryDecodeNpcYell((nint)yellPtr, out var sourceId, out var message));
            Assert.Equal(0x40001234UL, sourceId);
            Assert.Equal((ushort)7788, message);
        }

        // PlayActionTimelineSync: loop 0..9, stop at 0xE0000000
        var sync = new MemApiCombatEventCapture.PlayActionTimelineSyncPacket();
        sync.ObjectIds[0] = 101;
        sync.ActionTimelines[0] = 456;
        sync.ObjectIds[1] = 102;
        sync.ActionTimelines[1] = 789;
        sync.ObjectIds[2] = 0xE0000000UL;
        sync.ObjectIds[3] = 103;
        sync.ActionTimelines[3] = 999;

        Span<(ulong ActorId, ushort TimelineId)> decodedSync = stackalloc (ulong, ushort)[10];
        var syncCount = MemApiCombatEventCapture.TryDecodePlayActionTimelineSync((nint)(&sync), decodedSync);
        Assert.Equal(2, syncCount);
        Assert.Equal((101UL, (ushort)456), decodedSync[0]);
        Assert.Equal((102UL, (ushort)789), decodedSync[1]);

        // MapEffect
        MemApiCombatEventCapture.DecodeMapEffect(12, 0x0001, 0x0002, out var mapActionId, out var mapAux);
        Assert.Equal(0x00020001u, mapActionId);
        Assert.Equal(12u, mapAux);

        // MultiMapEffect (capacity 4)
        Span<byte> multiPkt = stackalloc byte[4 + 4 * 5];
        multiPkt[0] = 2;
        BinaryPrimitives.WriteUInt32LittleEndian(multiPkt[4..], 0x00020001u);
        BinaryPrimitives.WriteUInt32LittleEndian(multiPkt[8..], 0x00080004u);
        multiPkt[20] = 5;
        multiPkt[21] = 9;
        Span<(byte Index, uint State)> multiEntries = stackalloc (byte, uint)[4];
        fixed (byte* multiPtr = multiPkt)
        {
            var multiCount = MemApiCombatEventCapture.TryDecodeMultiMapEffect(multiPtr, 4, multiEntries);
            Assert.Equal(2, multiCount);
            Assert.Equal(((byte)5, 0x00020001u), multiEntries[0]);
            Assert.Equal(((byte)9, 0x00080004u), multiEntries[1]);
        }

        // SimulatorEnvironment 注册 MockMemApiCombatEventCapture
        Assert.Contains(SimulatorEnvironment.Ledger, entry =>
            entry.Service == typeof(IMemApiCombatEventCapture)
            && entry.Verdict == AdapterVerdict.SubstitutedForSimulator);
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        using var provider = services.BuildServiceProvider();
        var resolved = provider.GetRequiredService<IMemApiCombatEventCapture>();
        resolved.Start();
        Assert.Equal(0, resolved.CopyPendingEvents(Span<CombatEvent>.Empty, out var ov));
        Assert.False(ov);
        resolved.Stop();
    }

    [Fact]
    public void SnapshotSourceSuppressesIdentityMissWarningWhenCaptureHasLocalAutoAttack()
    {
        var capture = CreateCapture(out var clock);
        clock.ElapsedMs = 100;
        var nextRead = new ActionSequenceRead(true, true, 10, 0);
        var player = Player(1);
        var source = CreateSnapshotSource(clock, localPlayer: player, capture: capture, readActionSequence: () => nextRead);
        Span<CombatEvent> batch = new CombatEvent[16];

        // 自动攻击 7 / 8 命中本玩家时，Sequence 推进且 ActionId == 0 属正常现象，不计入 identityMiss。
        capture.Enqueue(CombatEventKind.ActionEffect, player.EntityId, 7, 100, targetObjectId: 20);
        Assert.Equal(1, source.CopyEvents(0, 100, batch, out _));
        Assert.Equal(0, source.IdentityMissCount);
        source.OnPublished();

        clock.ElapsedMs = 200;
        nextRead = new ActionSequenceRead(true, true, 11, 0);
        capture.Enqueue(CombatEventKind.ActionEffect, player.EntityId, 8, 200, targetObjectId: 20);
        Assert.Equal(1, source.CopyEvents(100, 200, batch, out _));
        Assert.Equal(0, source.IdentityMissCount);
        source.OnPublished();

        // 若采集到的 ActionId=7 属于其他角色或非 7/8 技能，仍应正常计入 identityMiss。
        clock.ElapsedMs = 300;
        nextRead = new ActionSequenceRead(true, true, 12, 0);
        capture.Enqueue(CombatEventKind.ActionEffect, 99, 7, 300, targetObjectId: 20);
        Assert.Equal(1, source.CopyEvents(200, 300, batch, out _));
        Assert.Equal(1, source.IdentityMissCount);
    }

    [Fact]
    public void TryDecodeActionEffectCapturesPositionAndScansAllTargetsForLocalPlayer()
    {
        var header = new ActionEffectHandler.Header
        {
            ActionType = (byte)ActionType.Action,
            ActionId = 40235,
            NumTargets = 4,
        };
        var pos = new Vector3(105.5f, 0.0f, 92.25f);
        Span<GameObjectId> targets = stackalloc GameObjectId[4];
        targets[0] = new GameObjectId { Id = 1001UL };
        targets[1] = new GameObjectId { Id = 1002UL };
        targets[2] = new GameObjectId { Id = 42UL };
        targets[3] = new GameObjectId { Id = 1004UL };

        fixed (GameObjectId* targetPtr = targets)
        {
            Assert.True(MemApiCombatEventCapture.TryDecodeActionEffect(
                source: 500,
                position: &pos,
                header: &header,
                targets: targetPtr,
                localPlayerObjectId: 42UL,
                out var actionId,
                out var firstTarget,
                out var effectPos,
                out var targetsLocalPlayer));

            Assert.Equal(40235u, actionId);
            Assert.Equal(1001UL, firstTarget);
            Assert.Equal(pos, effectPos);
            Assert.True(targetsLocalPlayer);

            // 本地玩家不在任何目标槽时 TargetsLocalPlayer 为 false，且位置指针为空时 EffectPositionYalms 为 null。
            Assert.True(MemApiCombatEventCapture.TryDecodeActionEffect(
                source: 500,
                position: null,
                header: &header,
                targets: targetPtr,
                localPlayerObjectId: 999UL,
                out _,
                out var firstTarget2,
                out var effectPos2,
                out var targetsLocalPlayer2));

            Assert.Equal(1001UL, firstTarget2);
            Assert.Null(effectPos2);
            Assert.False(targetsLocalPlayer2);
        }
    }

    [Theory]
    [InlineData(1002UL, 1002UL)]
    [InlineData(0x1_0000_03EBUL, 0x1_0000_03EBUL)]
    [InlineData(0xE000_0000UL, 0UL)]
    [InlineData(0UL, 0UL)]
    [InlineData(1003UL, 0UL)]
    public void LocalActionEffectTargetsRemainReadableAfterPublicationUntilOverwrittenOrStopped(
        ulong rawAnimationTargetId, ulong expectedAnimationTargetId)
    {
        using var capture = CreateCapture(out var clock, Player(42));
        capture.Start();
        clock.ElapsedMs = 100;
        var header = new ActionEffectHandler.Header
        {
            ActionType = (byte)ActionType.Action,
            ActionId = 24397,
            NumTargets = 4,
            AnimationTargetId = new GameObjectId { Id = rawAnimationTargetId },
        };
        GameObjectId* targets = stackalloc GameObjectId[4];
        targets[0] = new GameObjectId { Id = 1001 };
        targets[1] = new GameObjectId { Id = 0xE000_0000 };
        targets[2] = new GameObjectId { Id = 1002 };
        targets[3] = new GameObjectId { Id = 0x1_0000_03EBUL };
        capture.OnActionEffect(42, null, null, &header, null, targets);
        capture.OnActionEffect(43, null, null, &header, null, targets);
        header.NumTargets = 2;
        capture.OnActionEffect(42, null, null, &header, null, targets);

        Span<CombatEvent> events = new CombatEvent[3];
        Assert.Equal(3, capture.CopyPendingEvents(events, out _));
        var effect = events[0];
        Assert.Equal(1001UL, effect.TargetObjectId);
        AssertNoActionEffectTargets(capture, events[1]);
        AssertNoActionEffectTargets(capture, events[2]);

        capture.AdvancePublished(events.Length);
        Assert.Equal(new ulong[] { 1001, 1002, 0x1_0000_03EB }, capture.GetActionEffectTargets(effect, out var animationTargetId).ToArray());
        Assert.Equal(expectedAnimationTargetId, animationTargetId);
        AssertNoActionEffectTargets(capture, effect with { ActorObjectId = 43 });
        AssertNoActionEffectTargets(capture, effect with { ActionId = 24395 });
        AssertNoActionEffectTargets(capture, effect with { ObservedAtMs = 101 });
        AssertNoActionEffectTargets(capture, effect with { SourceOrdinal = 1 });
        AssertNoActionEffectTargets(capture, effect with { Kind = CombatEventKind.RequestAccepted });
        AssertNoActionEffectTargets(capture, effect with { TargetObjectId = 1002 });

        for (var index = 0; index < MemApiCombatEventCapture.RingCapacity; index++)
            capture.Enqueue(CombatEventKind.Headmarker, 43, 7, clock.ElapsedMs);
        AssertNoActionEffectTargets(capture, effect);

        header.NumTargets = 4;
        capture.OnActionEffect(42, null, null, &header, null, targets);
        var ring = new CombatEvent[MemApiCombatEventCapture.RingCapacity];
        Assert.Equal(ring.Length, capture.CopyPendingEvents(ring, out var overflowed));
        Assert.True(overflowed);
        var latest = ring[^1];
        Assert.Equal(new ulong[] { 1001, 1002, 0x1_0000_03EB }, capture.GetActionEffectTargets(latest, out animationTargetId).ToArray());
        Assert.Equal(expectedAnimationTargetId, animationTargetId);
        capture.Stop();
        AssertNoActionEffectTargets(capture, latest);
    }

    [Fact]
    public void TryDecodeActorControlCase109UsesP1AsResolvedDirectorActorId()
    {
        Assert.True(MemApiCombatEventCapture.TryDecodeActorControl(
            actorId: 0x1000_0001u,
            category: 109,
            p1: 0x8003_7570u,
            p2: 0x4000_0001u,
            p3: 0x0000_0002u,
            out var resolvedActorId,
            out var kind,
            out var actionId,
            out _,
            out var aux));

        Assert.Equal(CombatEventKind.DirectorUpdate, kind);
        Assert.Equal(0x8003_7570u, resolvedActorId);
        Assert.Equal(0x4000_0001u, actionId);
        Assert.Equal(0x0000_0002u, aux);

        // When p1 is zero, falls back to actorId.
        Assert.True(MemApiCombatEventCapture.TryDecodeActorControl(
            actorId: 0x1234u,
            category: 109,
            p1: 0u,
            p2: 10u,
            p3: 20u,
            out var fallbackActorId,
            out _,
            out _,
            out _,
            out _));
        Assert.Equal(0x1234u, fallbackActorId);
    }

    [Fact]
    public void TryDecodeActionEffectDamageDecodesStandardAndLargeDamageForLocalPlayer()
    {
        var header = new ActionEffectHandler.Header
        {
            ActionType = (byte)ActionType.Action,
            ActionId = 30001,
            NumTargets = 2
        };
        GameObjectId* targets = stackalloc GameObjectId[2];
        targets[0] = new GameObjectId { Id = 1001UL };
        targets[1] = new GameObjectId { Id = 42UL };

        ActionEffectHandler.TargetEffects* effects = stackalloc ActionEffectHandler.TargetEffects[2];
        // Other target took 5000 damage.
        effects[0].Effects[0] = new ActionEffectHandler.Effect
        {
            Type = 3, // DamageEffect
            Value = 5000
        };
        // Local player (42) took large damage: (2 << 16) | 12345 = 143417, plus blocked hit 1000 = 144417.
        effects[1].Effects[0] = new ActionEffectHandler.Effect
        {
            Type = 3, // DamageEffect
            Param3 = 2,
            Param4 = 0x40, // LargeDamageFlag
            Value = 12345
        };
        effects[1].Effects[1] = new ActionEffectHandler.Effect
        {
            Type = 5, // BlockedDamageEffect
            Value = 1000
        };

        var damage = MemApiCombatEventCapture.TryDecodeActionEffectDamage(
            &header, effects, targets, localPlayerObjectId: 42UL, firstTargetObjectId: 1001UL);

        Assert.Equal(144_417u, damage);
    }

    [Fact]
    public void TryDecodeActorCastDecodesCoordinatesAndAngleAndIgnoresAllZeroCoords()
    {
        var packet = new MemApiCombatEventCapture.ActorCastPacket
        {
            SpellId = 45302,
            ActionType = 1,
            ActionId = 45302,
            CastTime = 6.0f,
            // East (+pi/2): (rot / 65535) * 2pi - pi = pi/2 => rot = 0.75 * 65535 = 49151
            Rotation = 49151,
            // (281, 0, -640) mapped from [-1000, +1000] to [0, 65535]
            PosX = (ushort)MathF.Round((281f + 1000f) * 65535f / 2000f),
            PosY = (ushort)MathF.Round((0f + 1000f) * 65535f / 2000f),
            PosZ = (ushort)MathF.Round((-640f + 1000f) * 65535f / 2000f),
        };

        Assert.True(MemApiCombatEventCapture.TryDecodeActorCast(
            (nint)(&packet), out var actionId, out var spellId, out var loc, out var hasLoc, out var rotRad));
        Assert.Equal(45302u, actionId);
        Assert.Equal((ushort)45302, spellId);
        Assert.True(hasLoc);
        Assert.InRange(loc.X, 280.95f, 281.05f);
        Assert.InRange(loc.Y, -0.05f, 0.05f);
        Assert.InRange(loc.Z, -640.05f, -639.95f);
        Assert.InRange(rotRad, (MathF.PI / 2f) - 0.002f, (MathF.PI / 2f) + 0.002f);

        // All-zero raw coordinates must not decode to (-1000, -1000, -1000).
        packet.PosX = 0;
        packet.PosY = 0;
        packet.PosZ = 0;
        Assert.True(MemApiCombatEventCapture.TryDecodeActorCast(
            (nint)(&packet), out _, out _, out _, out hasLoc, out _));
        Assert.False(hasLoc);
    }

    [Fact]
    public void SnapshotSourceReadsCharacterCastRotationAndActorCastPacketLocationForNpcAndClearsOnFinish()
    {
        var clock = new FakeClock { ElapsedMs = 1000 };
        var capture = CreateCapture(out _);
        var castVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &PresentCastInfo };
        var helperNative = new CharacterWithCast
        {
            Character = new()
            {
                VirtualTable = &castVtable,
                CastRotation = MathF.PI / 2f,
            },
            Cast = new()
            {
                IsCasting = true,
                ActionId = 45297,
                TargetId = new() { Id = 20UL },
                CurrentCastTime = 0.2f,
                TotalCastTime = 5.5f,
                // Mirrors FFXIV NPC/Helper memory: CastInfo.Rotation and TargetLocation remain 0 for self-targeted AoEs.
                Rotation = 0f,
                TargetLocation = default,
            }
        };

        var packetCastLoc = new Vector3(235f, 0f, -617f);
        capture.RememberActorCast(20UL, 45297u, packetCastLoc, hasLocation: true, rotationRad: MathF.PI / 2f, observedAtMs: 1000L, spellId: 45297);

        var helper = BattleNpc(20, 19046, StatusFlags.None, (nint)(&helperNative));
        var entitiesBuffer = new EntitySnapshot[8];
        var source = CreateSnapshotSource(clock, [helper], capture: capture);

        Assert.True(source.TryCopyEntities(entitiesBuffer, out var count));
        Assert.Equal(1, count);
        Assert.NotNull(entitiesBuffer[0].CastRotation);
        Assert.InRange(entitiesBuffer[0].CastRotation!.Value, (MathF.PI / 2f) - 0.001f, (MathF.PI / 2f) + 0.001f);
        Assert.NotNull(entitiesBuffer[0].CastLocation);
        Assert.Equal(packetCastLoc, entitiesBuffer[0].CastLocation!.Value);

        // Once the cast finishes, cached ActorCast packet data for this actor must be cleared.
        clock.ElapsedMs = 6500;
        helperNative.Cast.IsCasting = false;
        Assert.True(source.TryCopyEntities(entitiesBuffer, out count));
        Assert.Equal(1, count);
        Assert.Null(entitiesBuffer[0].CastLocation);
        Assert.Null(entitiesBuffer[0].CastRotation);
        Assert.False(capture.TryGetLastCastLocation(20UL, 45297u, out _));
    }

    [Fact]
    public void SnapshotSourceDoesNotReuseCachedActorCastLocationOrRotationAcrossDifferentActionIds()
    {
        var clock = new FakeClock { ElapsedMs = 1000 };
        var capture = CreateCapture(out _);
        var castVtable = new NativeCharacter.CharacterVirtualTable { GetCastInfo = &PresentCastInfo };
        var newTargetLoc = new Vector3(271f, 0f, -640f);
        var helperNative = new CharacterWithCast
        {
            Character = new()
            {
                VirtualTable = &castVtable,
                CastRotation = 0f,
            },
            Cast = new()
            {
                IsCasting = true,
                ActionId = 45302,
                TargetId = new() { Id = 20UL },
                CurrentCastTime = 0.1f,
                TotalCastTime = 6.0f,
                Rotation = 0f,
                TargetLocation = default,
            }
        };

        var oldPacketLoc = new Vector3(281f, 0f, -640f);
        capture.RememberActorCast(20UL, 45302u, oldPacketLoc, hasLocation: true, rotationRad: MathF.PI / 2f, observedAtMs: 1000L, spellId: 45302);

        var helper = BattleNpc(20, 19046, StatusFlags.None, (nint)(&helperNative));
        var entitiesBuffer = new EntitySnapshot[8];
        var source = CreateSnapshotSource(clock, [helper], capture: capture);

        // First cast (45302) matches cached packet location and fallback rotation.
        Assert.True(source.TryCopyEntities(entitiesBuffer, out var count));
        Assert.Equal(1, count);
        Assert.Equal(oldPacketLoc, entitiesBuffer[0].CastLocation);
        Assert.InRange(entitiesBuffer[0].CastRotation!.Value, (MathF.PI / 2f) - 0.001f, (MathF.PI / 2f) + 0.001f);

        // Actor immediately switches to a different ActionId (45304) without an intervening IsCasting=false frame
        // and without a fresh ActorCast packet: stale 45302 location/rotation must NOT bleed into 45304.
        clock.ElapsedMs = 7000;
        helperNative.Cast.ActionId = 45304;
        helperNative.Cast.TargetLocation = newTargetLoc;
        Assert.True(source.TryCopyEntities(entitiesBuffer, out count));
        Assert.Equal(1, count);
        Assert.Equal(newTargetLoc, entitiesBuffer[0].CastLocation);
        Assert.Null(entitiesBuffer[0].CastRotation);
        var current = entitiesBuffer[0] with { FacingRadians = -0.75f };
        Assert.Equal(-0.75f, new AEAssist4.Mechanics.EncounterActor(in current).CastRotationRad);
        Assert.False(capture.TryGetLastCastLocation(20UL, 45304u, out _));
        Assert.False(capture.TryGetLastCastRotation(20UL, 45304u, out _));
    }

    private static void AssertNoActionEffectTargets(MemApiCombatEventCapture capture, in CombatEvent effect)
    {
        Assert.True(capture.GetActionEffectTargets(effect, out var animationTargetId).IsEmpty);
        Assert.Equal(0UL, animationTargetId);
    }

    private static MemApiCombatEventCapture CreateCapture(out FakeClock clock, IPlayerCharacter? localPlayer = null)
    {
        clock = new FakeClock();
        var interop = DispatchProxyStub.Create<IGameInteropProvider>((_, _) => throw new NotSupportedException());
        var objects = DispatchProxyStub.Create<IObjectTable>((method, _) =>
            method.Name == "get_LocalPlayer" ? localPlayer : DispatchProxyStub.Default(method.ReturnType));
        return new MemApiCombatEventCapture(interop, objects, clock);
    }

    private static MemApiCombatFrameSnapshotSource CreateSnapshotSource(
        FakeClock clock,
        IGameObject[]? objects = null,
        IPlayerCharacter? localPlayer = null,
        uint? attackableId = null,
        IMemApiCombatEventCapture? capture = null,
        Func<ActionSequenceRead>? readActionSequence = null)
    {
        objects ??= [];
        var table = DispatchProxyStub.Create<IObjectTable>((method, args) => method.Name switch
        {
            "GetEnumerator" => ((IEnumerable<IGameObject>)objects).GetEnumerator(),
            "get_LocalPlayer" => localPlayer,
            "SearchByEntityId" => objects.FirstOrDefault(obj => obj.EntityId == (uint)args![0]!),
            "SearchById" => objects.FirstOrDefault(obj => obj.GameObjectId == (ulong)args![0]!),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var party = DispatchProxyStub.Create<IPartyList>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var combat = DispatchProxyStub.Create<IMemApiCombat>((_, _) => false);
        var target = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name == nameof(IMemApiTarget.CanAttackBattleNpc)
            ? args?[0] is IGameObject actor && actor.EntityId == attackableId : DispatchProxyStub.Default(method.ReturnType));
        var data = DispatchProxyStub.Create<IMemApiData>((_, _) => (bool?)null);
        IMemApiAction? actions = readActionSequence is not null
            ? DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name == nameof(IMemApiAction.ReadActionSequence)
                ? readActionSequence() : DispatchProxyStub.Default(method.ReturnType))
            : null;

        return new MemApiCombatFrameSnapshotSource(
            clientState: null!, playerState: null!, objectTable: table, partyList: party, targetManager: null!,
            condition: null!, jobGauges: null!, countdown: null!, duty: null!, actions: actions!, combat: combat,
            target: target, potions: null!, clock: clock, data: data, eventCapture: capture);
    }

    private static IPlayerCharacter Player(uint id, nint address = 0) =>
        DispatchProxyStub.Create<IPlayerCharacter>((method, _) => method.Name switch
        {
            "get_Address" => address,
            "get_EntityId" => id,
            "get_GameObjectId" => (ulong)id,
            "get_ObjectKind" => ObjectKind.Pc,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static IGameObject EventObj(uint id, uint dataId, Vector3 position, nint address) =>
        DispatchProxyStub.Create<IGameObject>((method, _) => method.Name switch
        {
            "get_Address" => address,
            "get_EntityId" => id,
            "get_GameObjectId" => (ulong)id,
            "get_BaseId" => dataId,
            "get_Position" => position,
            "get_ObjectKind" => ObjectKind.EventObj,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static IBattleNpc BattleNpc(uint id, uint dataId, StatusFlags flags, nint address) =>
        DispatchProxyStub.Create<IBattleNpc>((method, _) => method.Name switch
        {
            "get_Address" => address,
            "get_EntityId" => id,
            "get_GameObjectId" => (ulong)id,
            "get_BaseId" => dataId,
            "get_ObjectKind" => ObjectKind.BattleNpc,
            "get_IsTargetable" => true,
            "get_CurrentHp" => 10_000u,
            "get_MaxHp" => 10_000u,
            "get_StatusFlags" => flags,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    [UnmanagedCallersOnly]
    private static unsafe CastInfo* PresentCastInfo(NativeCharacter* character) => &((CharacterWithCast*)character)->Cast;

    [UnmanagedCallersOnly]
    private static unsafe StatusManager* PresentStatusManager(NativeCharacter* character) => &((CharacterWithStatuses*)character)->Statuses;

    private struct CharacterWithCast
    {
        public NativeCharacter Character;
        public CastInfo Cast;
    }

    private struct CharacterWithStatuses
    {
        public NativeCharacter Character;
        public StatusManager Statuses;
    }

    private sealed class FakeClock : IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }
}
