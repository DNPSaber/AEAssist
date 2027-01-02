using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 活跃连线表自动回填与回调本地玩家上下文（<see cref="EncounterModule.LocalPlayerEntityId"/>）单元测试。
/// </summary>
public sealed class TetherAndSensorPolicyTests
{
    private const ulong LocalPlayerId = 0x1000_0001UL;
    private const ulong Ally1Id = 0x1000_0002UL;
    private const ulong Ally2Id = 0x1000_0003UL;
    private const ulong BossId = 0x4000_0001UL;
    private const uint TerritoryA = 1200u;
    private const uint TerritoryB = 1201u;

    private sealed class TetherAndContextModule : EncounterModule
    {
        public RecorderComponent Recorder { get; private set; } = null!;

        public TetherAndContextModule()
            : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
        {
            OnInitializeComponents();
        }

        protected override void OnInitializeComponents()
        {
            Recorder = ActivatePersistentComponent(new RecorderComponent(this));
        }
    }

    private sealed class RecorderComponent(EncounterModule module) : EncounterComponent(module)
    {
        public List<(ulong SourceId, ulong TargetId, uint TetherId, float NowSec)> Tethered { get; } = [];
        public List<(ulong SourceId, ulong TargetId, uint TetherId, float NowSec)> Untethered { get; } = [];
        public List<(string Callback, ulong SeenLocalId, bool IsTargetLocal)> ContextSnapshots { get; } = [];

        public override void OnActorCreated(in EncounterActor actor, float nowSec) =>
            ContextSnapshots.Add((nameof(OnActorCreated), LocalPlayerEntityId, IsLocalPlayer(actor.EntityId)));

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            ContextSnapshots.Add((nameof(OnCastStarted), LocalPlayerEntityId, IsLocalPlayer(cast.TargetEntityId)));

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) =>
            ContextSnapshots.Add((nameof(OnEventIcon), LocalPlayerEntityId, IsLocalPlayer(targetEntityId)));

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            Tethered.Add((source.EntityId, tether.TargetEntityId, tether.TetherId, nowSec));
            ContextSnapshots.Add((nameof(OnTethered), LocalPlayerEntityId, IsLocalPlayer(tether.TargetEntityId)));
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            Untethered.Add((source.EntityId, tether.TargetEntityId, tether.TetherId, nowSec));
            ContextSnapshots.Add((nameof(OnUntethered), LocalPlayerEntityId, IsLocalPlayer(tether.TargetEntityId)));
        }
    }

    private static CombatFrame MakeFrame(
        long sampledAtMs,
        uint territoryId,
        CombatEvent[] events,
        EntitySnapshot[]? entities = null,
        ulong playerId = LocalPlayerId)
    {
        var player = new PlayerSnapshot(
            playerId,
            JobId.BlackMage,
            100,
            new Vector3(0f, 0f, 5f),
            0f,
            100_000u,
            100_000u,
            10_000u,
            10_000u,
            InCombat: true);

        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Player = player,
            Entities = entities ??
            [
                new EntitySnapshot(BossId, 9001u, CombatEntityCategory.Hostile, Vector3.Zero, 3f, 0f,
                    false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null),
                new EntitySnapshot(Ally1Id, 0u, CombatEntityCategory.PartyMember, new Vector3(4f, 0f, 0f), 0.5f, 0f,
                    false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null),
                new EntitySnapshot(Ally2Id, 0u, CombatEntityCategory.PartyMember, new Vector3(-4f, 0f, 0f), 0.5f, 0f,
                    false, false, null, null, true, false, false, true, 100_000u, 100_000u, 10_000u, 10_000u, null),
            ],
            Events = new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
        };
    }

    [Fact]
    public void TetherBrokenBackfillsMissingTetherIdTargetIdOrBothFromActiveTable()
    {
        var tracker = new EncounterWorldTracker();
        var module = new TetherAndContextModule();

        var f1 = MakeFrame(1_000L, TerritoryA,
        [
            new(CombatEventKind.Tether, BossId, 57u, 1_000L, 1, 1, TargetObjectId: Ally1Id),
            new(CombatEventKind.Tether, BossId, 84u, 1_500L, 1, 2, TargetObjectId: Ally2Id),
        ]);
        tracker.ProcessFrame(in f1, module);
        Assert.Equal(2, tracker.ActiveTetherCount);

        // 缺失 TetherId（仅提供 Source + Target）。
        var f2 = MakeFrame(2_000L, TerritoryA,
        [
            new(CombatEventKind.TetherBroken, BossId, 0u, 2_000L, 1, 3, TargetObjectId: Ally1Id),
        ]);
        tracker.ProcessFrame(in f2, module);
        Assert.Single(module.Recorder.Untethered);
        Assert.Equal((BossId, Ally1Id, 57u), (module.Recorder.Untethered[0].SourceId, module.Recorder.Untethered[0].TargetId, module.Recorder.Untethered[0].TetherId));
        Assert.Equal(1, tracker.ActiveTetherCount);

        // 重新建链后缺失 TargetObjectId（仅提供 Source + TetherId）。
        var f3 = MakeFrame(2_500L, TerritoryA,
        [
            new(CombatEventKind.Tether, BossId, 17u, 2_500L, 1, 4, TargetObjectId: Ally1Id),
            new(CombatEventKind.TetherBroken, BossId, 84u, 2_600L, 1, 5, TargetObjectId: null),
        ]);
        tracker.ProcessFrame(in f3, module);
        Assert.Equal(2, module.Recorder.Untethered.Count);
        Assert.Equal((BossId, Ally2Id, 84u), (module.Recorder.Untethered[1].SourceId, module.Recorder.Untethered[1].TargetId, module.Recorder.Untethered[1].TetherId));
        Assert.Equal(1, tracker.ActiveTetherCount);

        // 缺失 TetherId 与 TargetObjectId -> 回填最新条目（17u / Ally1Id）。
        var f4 = MakeFrame(3_000L, TerritoryA,
        [
            new(CombatEventKind.Tether, BossId, 99u, 2_900L, 1, 6, TargetObjectId: Ally2Id),
            new(CombatEventKind.TetherBroken, BossId, 0u, 3_000L, 1, 7, TargetObjectId: 0UL),
        ]);
        tracker.ProcessFrame(in f4, module);
        Assert.Equal(3, module.Recorder.Untethered.Count);
        Assert.Equal((BossId, Ally2Id, 99u), (module.Recorder.Untethered[2].SourceId, module.Recorder.Untethered[2].TargetId, module.Recorder.Untethered[2].TetherId));
        Assert.Equal(1, tracker.ActiveTetherCount);
    }

    [Fact]
    public void ActiveTetherTableClearsOnResetAndTerritoryChangeAndEvictsOldestAtCapacity()
    {
        var tracker = new EncounterWorldTracker();
        var module = new TetherAndContextModule();

        // 超过 MaxActiveTethers（32）时淘汰最旧条目并保留最新条目。
        var events = new CombatEvent[EncounterWorldTracker.MaxActiveTethers + 2];
        for (var i = 0; i < events.Length; i++)
            events[i] = new CombatEvent(CombatEventKind.Tether, BossId, (uint)(100 + i), 1_000L + i * 10L, 1, (ulong)(i + 1), TargetObjectId: Ally1Id + (ulong)i);

        var fFill = MakeFrame(2_000L, TerritoryA, events);
        tracker.ProcessFrame(in fFill, module);
        Assert.Equal(EncounterWorldTracker.MaxActiveTethers, tracker.ActiveTetherCount);

        // 最新条目应可被回填。
        var lastTetherId = (uint)(100 + events.Length - 1);
        var lastTargetId = Ally1Id + (ulong)(events.Length - 1);
        var fBreakLatest = MakeFrame(2_100L, TerritoryA,
        [
            new(CombatEventKind.TetherBroken, BossId, 0u, 2_100L, 1, 99, TargetObjectId: null),
        ]);
        tracker.ProcessFrame(in fBreakLatest, module);
        Assert.Equal((BossId, lastTargetId, lastTetherId), (module.Recorder.Untethered[0].SourceId, module.Recorder.Untethered[0].TargetId, module.Recorder.Untethered[0].TetherId));

        // 切换 TerritoryId 清空活跃连线表。
        var fZoneChange = MakeFrame(2_200L, TerritoryB, []);
        tracker.ProcessFrame(in fZoneChange, module);
        Assert.Equal(0, tracker.ActiveTetherCount);

        // Reset() 清空活跃连线表。
        var fNewTether = MakeFrame(2_300L, TerritoryB,
        [
            new(CombatEventKind.Tether, BossId, 42u, 2_300L, 1, 100, TargetObjectId: Ally1Id),
        ]);
        tracker.ProcessFrame(in fNewTether, module);
        Assert.Equal(1, tracker.ActiveTetherCount);
        tracker.Reset();
        Assert.Equal(0, tracker.ActiveTetherCount);
    }

    [Fact]
    public void UpsertRefreshesExistingTetherTimestampSoItBecomesLatest()
    {
        var tracker = new EncounterWorldTracker();
        var module = new TetherAndContextModule();

        var f1 = MakeFrame(1_000L, TerritoryA,
        [
            new(CombatEventKind.Tether, BossId, 10u, 1_000L, 1, 1, TargetObjectId: Ally1Id),
            new(CombatEventKind.Tether, BossId, 20u, 1_500L, 1, 2, TargetObjectId: Ally2Id),
            new(CombatEventKind.Tether, BossId, 10u, 1_800L, 1, 3, TargetObjectId: Ally1Id),
        ]);
        tracker.ProcessFrame(in f1, module);
        Assert.Equal(2, tracker.ActiveTetherCount);

        var f2 = MakeFrame(2_000L, TerritoryA,
        [
            new(CombatEventKind.TetherBroken, BossId, 0u, 2_000L, 1, 4, TargetObjectId: null),
        ]);
        tracker.ProcessFrame(in f2, module);
        Assert.Equal((BossId, Ally1Id, 10u), (module.Recorder.Untethered[0].SourceId, module.Recorder.Untethered[0].TargetId, module.Recorder.Untethered[0].TetherId));
    }

    [Fact]
    public void LocalPlayerEntityIdIsSetBeforeAllEventDispatchesAndClearedOnResetRun()
    {
        var tracker = new EncounterWorldTracker();
        var module = new TetherAndContextModule();

        Assert.Equal(0UL, module.LocalPlayerEntityId);
        Assert.False(module.IsLocalPlayer(0UL));
        Assert.False(module.IsLocalPlayer(LocalPlayerId));

        var frame = MakeFrame(1_000L, TerritoryA,
        [
            new(CombatEventKind.CastStarted, BossId, 1234u, 1_000L, 1, 1, TargetObjectId: LocalPlayerId),
            new(CombatEventKind.Headmarker, BossId, 218u, 1_000L, 1, 2, TargetObjectId: LocalPlayerId),
            new(CombatEventKind.Tether, BossId, 57u, 1_000L, 1, 3, TargetObjectId: LocalPlayerId),
            new(CombatEventKind.TetherBroken, BossId, 0u, 1_050L, 1, 4, TargetObjectId: null),
        ]);
        tracker.ProcessFrame(in frame, module);

        Assert.Equal(LocalPlayerId, module.LocalPlayerEntityId);
        Assert.True(module.IsLocalPlayer(LocalPlayerId));
        Assert.False(module.IsLocalPlayer(Ally1Id));
        Assert.False(module.IsLocalPlayer(0UL));

        // 全部事件回调（含首帧 OnActorCreated）都必须已看到 LocalPlayerEntityId。
        Assert.NotEmpty(module.Recorder.ContextSnapshots);
        Assert.All(module.Recorder.ContextSnapshots, snap => Assert.Equal(LocalPlayerId, snap.SeenLocalId));
        Assert.Contains(module.Recorder.ContextSnapshots, s => s.Callback == nameof(EncounterComponent.OnActorCreated) && !s.IsTargetLocal);
        Assert.Contains(module.Recorder.ContextSnapshots, s => s.Callback == nameof(EncounterComponent.OnCastStarted) && s.IsTargetLocal);
        Assert.Contains(module.Recorder.ContextSnapshots, s => s.Callback == nameof(EncounterComponent.OnEventIcon) && s.IsTargetLocal);
        Assert.Contains(module.Recorder.ContextSnapshots, s => s.Callback == nameof(EncounterComponent.OnTethered) && s.IsTargetLocal);
        Assert.Contains(module.Recorder.ContextSnapshots, s => s.Callback == nameof(EncounterComponent.OnUntethered) && s.IsTargetLocal);

        module.ResetRun();
        Assert.Equal(0UL, module.LocalPlayerEntityId);
        Assert.False(module.IsLocalPlayer(LocalPlayerId));
        Assert.False(module.IsLocalPlayer(0UL));
    }
}
