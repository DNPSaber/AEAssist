using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// GitHub Issue #343 回归测试（un5 神龙幻巧战，Territory 1372）：
/// 覆盖火焰链头标 97 认领抑制、断线包 TetherId=0/TargetId=0 正确清除 15y 锁链圈、
/// 龙尾标点 126 按 SW->NW->NE 顺序指路与快照后立即过期、死亡轮回连线提示清理，
/// 以及闪电/P2 头标 targetEntityId 解析与诊断 actionId 修正。
/// </summary>
public sealed class Un5ShinryuIssue343RegressionTests
{
    private const ulong SelfId = 0x10019FECUL;
    private const ulong PartnerId = 0x1001B931UL;
    private const ulong Dps1Id = 0x1002675AUL;
    private const ulong Tank1Id = 0x1001AA58UL;
    private const ulong BossId = 0x40000CFCUL;
    private const uint OidBoss = 0x4DDEu;
    private const uint AidTailSlap1 = 50238u;
    private const uint AidLevinboltVisual = 50246u;
    private const uint AidLevinbolt = 50247u;
    private const uint AidAkhMorn = 50255u;
    private const uint AidMeteorImpact = 50241u;
    private const uint SidBurningChains = 769u;
    private const uint IconCocoonSpread = 57u;
    private const uint IconAtomicRay = 93u;
    private const uint IconBurningChains = 97u;
    private const uint IconTailMarker = 126u;
    private const uint TetherBurningChains = 9u;
    private const uint TetherAkhMorn = 22u;

    private static readonly Vector2 BossPos = new(30f, 0f);

    [Fact]
    public void Un5RegistersBurningChainsHeadmarker97()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileUn5(cache.Path);
        var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        var runState = new EncounterRunState();
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss();
        var player = MakePlayer(SelfId, new Vector2(9.0f, 1.3f), JobRole.MeleeDps, partySlot: 0);
        var partner = MakePlayer(PartnerId, new Vector2(7.8f, 0.0f), JobRole.RangedDps, partySlot: 1);

        Emit(module, sink, runState, in boss, in player, [player, partner, boss], nowSec: 31.23f);

        var ownedIcons = sink.EngineOwnedHeadmarkerIds.ToArray();
        Assert.Contains(IconBurningChains, ownedIcons);
        Assert.Contains(IconTailMarker, ownedIcons);
        Assert.Contains(40u, ownedIcons);
        Assert.Contains(IconCocoonSpread, ownedIcons);
        Assert.Contains(IconAtomicRay, ownedIcons);

        // Verify AutoHazardSensor suppresses fake 5y spread circles on stacked players when headmarker 97 fires.
        var emptyData = DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 })
            {
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });
        var sensor = new AutoHazardSensor(emptyData);
        var selfPos = new Vector3(9.0f, -380f, 1.3f);
        var partnerPos = new Vector3(7.8f, -380f, 0.0f);
        var entities = new[]
        {
            new EntitySnapshot(PartnerId, 0u, CombatEntityCategory.PartyMember, partnerPos, 0.5f, 0f, false, false, null, null,
                true, false, false, true, 120_000u, 120_000u, 10_000u, 10_000u, null)
            {
                Role = JobRole.RangedDps,
                ObjectKind = EntityObjectKind.Player
            }
        };
        var party = new[]
        {
            new PartyMemberSnapshot(0, SelfId, JobId.Samurai, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                PositionYalms = selfPos,
                IsTargetable = true,
                Role = JobRole.MeleeDps
            },
            new PartyMemberSnapshot(1, PartnerId, JobId.Bard, 100, 120_000u, 120_000u, 10_000u, 10_000u, false)
            {
                PositionYalms = partnerPos,
                IsTargetable = true,
                Role = JobRole.RangedDps
            }
        };
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(31_230L, 1372u, 1UL),
            Player = new PlayerSnapshot(SelfId, JobId.Samurai, 100, selfPos, 0f, 120_000u, 120_000u, 10_000u, 10_000u, InCombat: true)
            {
                Role = JobRole.MeleeDps
            },
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(31_000L, 31_230L, new EventLoss(EventLossKind.Complete, null),
                new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, SelfId, IconBurningChains, 31_230L, 1, 1, TargetObjectId: SelfId),
                    new CombatEvent(CombatEventKind.Headmarker, PartnerId, IconBurningChains, 31_230L, 1, 2, TargetObjectId: PartnerId)
                })
        };
        Span<HazardPrimitive> dest = new HazardPrimitive[16];
        Span<HazardMetadata> meta = new HazardMetadata[16];
        var count = sensor.SenseHazards(
            in frame,
            dest,
            meta,
            nowSec: 31.23f,
            engineOwnedActionIds: sink.EngineOwnedActionIds,
            engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds,
            engineOwnedTetherIds: sink.EngineOwnedTetherIds);
        Assert.Equal(0, count);
    }

    [Fact]
    public void Un5BurningChainsClearsOnTetherBrokenWithZeroTargetId()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileUn5(cache.Path);
        var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        var runState = new EncounterRunState();
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss();
        var player = MakePlayer(SelfId, new Vector2(7.511f, 1.115f), JobRole.MeleeDps, partySlot: 0);
        var partner = MakePlayer(PartnerId, new Vector2(7.797f, 0.046f), JobRole.RangedDps, partySlot: 1);

        // Log t=35.28s: Tether 9 links self -> partner.
        var tether = new ActorTetherEvent { TetherId = TetherBurningChains, TargetEntityId = PartnerId };
        module.DispatchTethered(in player, in tether, 35.28f);
        Emit(module, sink, runState, in boss, in player, [player, partner, boss], nowSec: 36.0f);
        Assert.Single(sink.CoupledBands.ToArray());

        // Log t=37.84s: Live TetherBroken arrives with TetherId=0 and TargetEntityId=0.
        var broken = new ActorTetherEvent { TetherId = 0u, TargetEntityId = 0UL };
        module.DispatchUntethered(in player, in broken, 37.84f);

        // Log t=78.61s & t=94.21s: Ghost 15y circle (rule 50272) must no longer exist.
        var playerAt78 = MakePlayer(SelfId, new Vector2(-2.686f, 6.8f), JobRole.MeleeDps, partySlot: 0);
        var partnerAt78 = MakePlayer(PartnerId, new Vector2(9.11f, -1.511f), JobRole.RangedDps, partySlot: 1);
        Emit(module, sink, runState, in boss, in playerAt78, [playerAt78, partnerAt78, boss], nowSec: 78.61f);
        Assert.Empty(sink.CoupledBands.ToArray());
    }

    [Fact]
    public void Un5BurningChainsClearsOnReverseBreakStatusLoseAndTimeout()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileUn5(cache.Path);
        var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        var runState = new EncounterRunState();
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss();
        var player = MakePlayer(SelfId, new Vector2(7.5f, 1.1f), JobRole.MeleeDps, partySlot: 0);
        var partner = MakePlayer(PartnerId, new Vector2(7.8f, 0.0f), JobRole.RangedDps, partySlot: 1);
        var actors = new[] { player, partner, boss };

        // Case 1: TetherBroken emitted on partner side with TargetEntityId=0.
        var tether = new ActorTetherEvent { TetherId = TetherBurningChains, TargetEntityId = PartnerId };
        var broken = new ActorTetherEvent { TetherId = 0u, TargetEntityId = 0UL };
        module.DispatchTethered(in player, in tether, 35.28f);
        module.DispatchUntethered(in partner, in broken, 37.20f);
        Emit(module, sink, runState, in boss, in player, actors, nowSec: 38.0f);
        Assert.Empty(sink.CoupledBands.ToArray());

        // Case 2: StatusLose(769) clears chain even without TetherBroken.
        module.DispatchTethered(in player, in tether, 168.51f);
        var lostStatus = new ActorStatusEvent { StatusId = SidBurningChains };
        module.DispatchStatusLose(in partner, in lostStatus, 170.28f);
        Emit(module, sink, runState, in boss, in player, actors, nowSec: 171.0f);
        Assert.Empty(sink.CoupledBands.ToArray());

        // Case 3: Safety timeout expires chain after 15s.
        module.DispatchTethered(in player, in tether, 200.0f);
        Emit(module, sink, runState, in boss, in player, actors, nowSec: 205.0f);
        Assert.Single(sink.CoupledBands.ToArray());
        Emit(module, sink, runState, in boss, in player, actors, nowSec: 215.1f);
        Assert.Empty(sink.CoupledBands.ToArray());
    }

    [Fact]
    public void Un5TailMarkerUsesSequentialCornersAndExpiresAtSnapshotEnd()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileUn5(cache.Path);
        var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        var runState = new EncounterRunState();
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss();
        var self = MakePlayer(SelfId, new Vector2(10.0f, 1.4f), JobRole.MeleeDps, partySlot: 0);
        var dps1 = MakePlayer(Dps1Id, new Vector2(5.5f, 0.6f), JobRole.RangedDps, partySlot: 1);
        var tank1 = MakePlayer(Tank1Id, new Vector2(11.2f, -4.8f), JobRole.Tank, partySlot: 2);
        var actors = new[] { self, dps1, tank1, boss };

        // Marker 1 (t=48.42s, non-self DPS): predicts SW corner (-20, +20).
        module.DispatchEventIcon(in boss, IconTailMarker, Dps1Id, 48.42f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 49.0f);
        var h1 = Assert.Single(sink.HazardMeta.ToArray(), m => m.ActionId == AidTailSlap1);
        Assert.Equal(50_238u, h1.ActionId);
        Assert.True(Vector2.Distance(sink.Hazards[0].Origin, new Vector2(-20f, 20f)) < 0.01f);

        // Cleared immediately when TailSlap cast starts (t=63.66s).
        var tailCast = new ActorCastInfo { ActionId = AidTailSlap1, StartSec = 63.66f, EndSec = 66.66f };
        module.DispatchCastStarted(in boss, in tailCast, 63.66f);

        // Marker 2 (t=137.21s, self SAM): guides to NW corner (-20, -20), NOT NE (+20, -20).
        module.DispatchEventIcon(in boss, IconTailMarker, SelfId, 137.21f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 138.0f);
        Assert.True(sink.HasGoal);
        Assert.True(Vector2.Distance(sink.Goal.TargetPosition, new Vector2(-20f, -20f)) < 0.01f);

        // Log t=146.44s & t=148.39s: past snapshot end (137.21 + 9 = 146.21), goal must NOT linger.
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 146.44f);
        Assert.False(sink.HasGoal);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 148.39f);
        Assert.False(sink.HasGoal);

        // Marker 3 (t=232.39s, tank WAR): predicts NE corner (+20, -20).
        module.DispatchEventIcon(in boss, IconTailMarker, Tank1Id, 232.39f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 233.0f);
        Assert.Contains(sink.HazardMeta.ToArray(), m => m.ActionId == AidTailSlap1);
        Assert.True(Vector2.Distance(sink.Hazards[0].Origin, new Vector2(20f, -20f)) < 0.01f);
    }

    [Fact]
    public void Un5AkhMornTetherHintClearsOnCastFinishedAndTimeout()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileUn5(cache.Path);
        var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        var runState = new EncounterRunState();
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss();
        var tank = MakePlayer(Tank1Id, new Vector2(18.8f, -4.4f), JobRole.Tank, partySlot: 1);
        var self = MakePlayer(SelfId, new Vector2(9.3f, 0.9f), JobRole.MeleeDps, partySlot: 0);
        var actors = new[] { self, tank, boss };

        // Log t=182.89s Tether 22 -> t=183.03s CastStarted -> t=183.84s Tether 22 swap -> t=186.9s CastFinished.
        var tether = new ActorTetherEvent { TetherId = TetherAkhMorn, TargetEntityId = SelfId };
        module.DispatchTethered(in tank, in tether, 182.89f);
        var akhMorn = new ActorCastInfo { ActionId = AidAkhMorn, TargetEntityId = Tank1Id, StartSec = 183.03f, EndSec = 186.73f };
        module.DispatchCastStarted(in boss, in akhMorn, 183.03f);
        module.DispatchTethered(in tank, in tether, 183.84f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 184.0f);
        Assert.NotNull(sink.NextTankBusterInSec);

        module.DispatchCastFinished(in boss, in akhMorn, 186.73f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 187.0f);
        Assert.Null(sink.NextTankBusterInSec);

        // Timeout fallback if CastFinished is absent.
        module.DispatchTethered(in tank, in tether, 267.56f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 274.0f);
        Assert.Null(sink.NextTankBusterInSec);
    }

    [Fact]
    public void Un5LevinboltCoversDelayedEffectAndCocoonUsesMeteorActionId()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileUn5(cache.Path);
        var module = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        var runState = new EncounterRunState();
        var sink = new EncounterMechanicSink();
        var boss = MakeBoss();
        var self = MakePlayer(SelfId, new Vector2(-8.2f, -8.6f), JobRole.MeleeDps, partySlot: 0);
        var actors = new[] { self, boss };

        // Log t=140.33s CastStarted 50246 -> t=148.34s CastFinished -> t=148.39s ActionEffect 50247.
        var cast = new ActorCastInfo { ActionId = AidLevinboltVisual, StartSec = 140.33f, EndSec = 148.03f };
        module.DispatchCastStarted(in boss, in cast, 140.33f);
        module.DispatchCastFinished(in boss, in cast, 148.34f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 148.39f);
        Assert.Contains(sink.HazardMeta.ToArray(), m => m.ActionId == AidLevinboltVisual);

        var hit = new ActorCastInfo { ActionId = AidLevinbolt, StartSec = 148.39f, EndSec = 148.39f };
        module.DispatchEventCast(in boss, in hit, 148.39f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 148.45f);
        Assert.DoesNotContain(sink.HazardMeta.ToArray(), m => m.ActionId == AidLevinboltVisual);

        // P2 Cocoon Spread (Icon 57) resolves authoritative targetEntityId and reports AidMeteorImpact.
        module.DispatchEventIcon(in boss, IconCocoonSpread, SelfId, 363.74f);
        Emit(module, sink, runState, in boss, in self, actors, nowSec: 364.0f);
        var meta = Assert.Single(sink.HazardMeta.ToArray());
        Assert.Equal(AidMeteorImpact, meta.ActionId);
    }

    private static EncounterScriptLoadResult CompileUn5(string cacheDirectory)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AEAssist4.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var script = Path.Combine(directory!.FullName, "data", "packs", "_official", "duties", "un5", "scripts", "Un5EncounterScript.cs");
        var result = new EncounterScriptCompiler().CompileFromFiles([script], cacheDirectory);
        Assert.True(result.Succeeded, result.ErrorSummary);
        return result;
    }

    private static EncounterActor MakeBoss() => new()
    {
        EntityId = BossId,
        DataId = OidBoss,
        PositionYalms = new Vector3(BossPos.X, -380f, BossPos.Y),
        IsHostile = true,
        IsTargetable = true,
        HitboxRadius = 22f,
        CurrentHp = 1000u,
        MaxHp = 1000u
    };

    private static EncounterActor MakePlayer(ulong id, Vector2 pos, JobRole role, int partySlot) => new()
    {
        EntityId = id,
        PositionYalms = new Vector3(pos.X, -380f, pos.Y),
        IsPlayer = true,
        IsLocalPlayer = id == SelfId,
        Role = role,
        PartySlot = partySlot,
        CurrentHp = 100_000u,
        MaxHp = 100_000u
    };

    private static void Emit(
        EncounterModule module,
        EncounterMechanicSink sink,
        EncounterRunState runState,
        in EncounterActor boss,
        in EncounterActor self,
        EncounterActor[] actors,
        float nowSec)
    {
        var party = new List<EncounterActor>();
        for (var i = 0; i < actors.Length; i++)
        {
            if (actors[i].IsPlayer)
                party.Add(actors[i]);
        }
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = self,
            PlayerSlot = self.PartySlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party.ToArray(),
            Actors = actors,
            Arena = module.CurrentBounds,
            RunState = runState
        };
        module.Update(in world);
        sink.BeginFrame(nowSec);
        module.Emit(in world, sink);
    }
}
