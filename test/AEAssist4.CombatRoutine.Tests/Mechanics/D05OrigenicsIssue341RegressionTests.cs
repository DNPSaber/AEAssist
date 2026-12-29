using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// GitHub Issue #341 回归测试（d05origenics 魂魄工厂创生设施）：
/// 覆盖 Boss 1 嚣张跋扈/念力波动时序、Boss 2 虚像/辅助技能抑制与 Surge 安全墙逆像穿透求解器、
/// Boss 3 念动排斥 4 象限局部作用范围与 Rush 冲锋队列重同步/多目标去重。
/// </summary>
public sealed class D05OrigenicsIssue341RegressionTests
{
    private static readonly Vector2 Boss1Center = new(-88f, -180f);
    private static readonly Vector2 Boss2Center = new(-172f, -142f);
    private static readonly Vector2 Boss3Center = new(190f, 0f);

    [Fact]
    public void D052DeceiverSuppressesFakeAndHelperActionIds()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileOrigenics(cache.Path);
        var runState = new EncounterRunState();
        var boss = MakeActor(1073753264UL, 0x4170u, Boss2Center);
        var module = ActivateBoss(loaded, in boss, runState, nowSec: 1f);
        var sink = new EncounterMechanicSink();

        Emit(module, sink, runState, in boss, nowSec: 1f);

        var owned = sink.EngineOwnedActionIds.ToArray();
        // 假身齐射 (36373)、假炮塔预兆/激光 (36426/38807) 与急进电涌辅助全场矩形 (39736) 必须全部认领抑制。
        Assert.Contains(36373u, owned);
        Assert.Contains(36426u, owned);
        Assert.Contains(38807u, owned);
        Assert.Contains(39736u, owned);
        // 真实技能仍保持认领。
        Assert.Contains(36372u, owned);
        Assert.Contains(36365u, owned);
        Assert.Contains(36366u, owned);
        Assert.Contains(36367u, owned);
    }

    [Fact]
    public void D052SurgeSafeWallsSurviveToHazardPrimitiveSoaAndSolver()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileOrigenics(cache.Path);
        var runState = new EncounterRunState();
        var boss = MakeActor(1073753264UL, 0x4170u, Boss2Center);
        var module = ActivateBoss(loaded, in boss, runState, nowSec: 10f);
        var sink = new EncounterMechanicSink();

        // 缩圈 + MapEffect 0x1C 安全墙（0175 日志 87705ms）。
        var shrink = new MapEffectEvent { Index = 0x12, State = 0x00020001u, ObservedAtSec = 10.81f };
        module.DispatchMapEffect(in shrink);
        var walls = new MapEffectEvent { Index = 0x1C, State = 0x00020001u, ObservedAtSec = 87.705f };
        module.DispatchMapEffect(in walls);

        var kbCast = new ActorCastInfo
        {
            ActionId = 36367u,
            HasLocation = true,
            LocationXZ = new Vector2(-172.015f, -162.005f),
            RotationRad = 0f,
            StartSec = 100.787f,
            EndSec = 108.487f
        };
        module.DispatchCastStarted(in boss, in kbCast, 100.787f);
        Emit(module, sink, runState, in boss, 102.0f);

        Assert.Single(sink.Knockbacks.ToArray());
        var kbSpec = sink.Knockbacks[0];
        Assert.True(kbSpec.IsSplitLeftRight);
        Assert.Equal(4, kbSpec.SafeWallCount);

        var arena = module.CurrentBounds.ToArenaBounds();
        var preImage = kbSpec.ToKnockbackPreImage();
        var prim = preImage.ToHazardPrimitive(in arena, id: 0x4B42_0000u);
        Assert.Equal(4, prim.KnockbackExtras.SafeWallCount);

        // 验证 HazardGeometrySoa 往返无损保留扩展物理约束。
        var soa = new HazardGeometrySoa(16);
        soa.CopyFrom(new ReadOnlySpan<HazardPrimitive>([prim]));
        var roundTrip = soa.ReadPrimitive(0);
        Assert.Equal(4, roundTrip.KnockbackExtras.SafeWallCount);

        // 0x1C: West(-152..-162), West(-132..-142), East(-142..-152), East(-122..-132)
        Assert.True(roundTrip.SignedDistance(new Vector2(-174f, -157f)) > 0f, "West safe-wall lane must be safe.");
        Assert.True(roundTrip.SignedDistance(new Vector2(-174f, -147f)) < 0f, "West gap must be unsafe.");
        Assert.True(roundTrip.SignedDistance(new Vector2(-168f, -147f)) > 0f, "East safe-wall lane must be safe.");

        // 求解器从西侧缺口出发（位于 6s 视界内：108.487 - 104.0 = 4.487s）应能稳定规划至安全墙起跳带而非 Unavoidable。
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(arena);
        var player = SolverPlayerState.Standing(new Vector2(-174f, -147f), moveSpeedYalmsPerSec: 6f);
        var cfg = SolverConfig.Default;
        var res = solver.Solve(ws, in domain, [roundTrip], GoalSpec.None(), in player, nowSec: 104.0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(roundTrip.SignedDistance(res.TargetPoint) >= 0f, $"Planned point {res.TargetPoint} must land safely on a wall.");
        Assert.Equal(
            KnockbackLandingSafety.Safe,
            KnockbackPreImage.EvaluateLandingSafety(in preImage, res.TargetPoint, in arena, ReadOnlySpan<HazardPrimitive>.Empty, 104.0f, out _, out _));
    }

    [Fact]
    public void D053AmbroseKnockbacksUseLocalizedScopeShapesAndAvoidWallOvershoot()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileOrigenics(cache.Path);
        var runState = new EncounterRunState();
        var boss = MakeActor(1073753735UL, 0x417Du, Boss3Center);
        var module = ActivateBoss(loaded, in boss, runState, nowSec: 11f);
        var sink = new EncounterMechanicSink();

        var shrink = new MapEffectEvent { Index = 0x28, State = 0x00020001u, ObservedAtSec = 11.139f };
        module.DispatchMapEffect(in shrink);

        // 0179 KB2 波次真实 4 个矩形（87393ms，tot=6700ms）。
        (ulong id, uint aid, Vector2 pos, float rot)[] casts =
        [
            (1073753796UL, 36433u, new Vector2(197.375f, 19.821f), -MathF.PI),
            (1073753798UL, 36433u, new Vector2(182.574f, -19.852f), 0f),
            (1073753795UL, 36434u, new Vector2(190.082f, 9.842f), -MathF.PI * 0.5f),
            (1073753797UL, 36434u, new Vector2(189.899f, -9.873f), MathF.PI * 0.5f)
        ];
        foreach (var (id, aid, pos, rot) in casts)
        {
            var helper = MakeActor(id, 9020u, pos);
            var cast = new ActorCastInfo
            {
                ActionId = aid,
                HasLocation = true,
                LocationXZ = pos,
                RotationRad = rot,
                StartSec = 87.393f,
                EndSec = 94.093f
            };
            module.DispatchCastStarted(in helper, in cast, 87.393f);
        }

        Emit(module, sink, runState, in boss, 88.0f);
        var kbs = sink.Knockbacks.ToArray();
        Assert.Equal(4, kbs.Length);
        Assert.All(kbs, k =>
        {
            Assert.False(k.StopAtWall);
            Assert.True(k.ScopeShape.HasValue);
        });

        var arena = module.CurrentBounds.ToArenaBounds();
        var prims = kbs.Select((k, idx) => k.ToKnockbackPreImage().ToHazardPrimitive(in arena, id: (uint)(0x4B42_0000 + idx))).ToArray();

        // NW 36433 安全点（VPR 186.34, -6.71 -> +13.29）对全部 4 个逆像均为安全。
        var npcSafePt = new Vector2(186.34f, -6.71f);
        Assert.All(prims, p => Assert.True(p.SignedDistance(npcSafePt) >= 0f));

        // SW 36434 内（186.17, +1.58）会被 -X 推穿 x=175 墙体，必须判为危险。
        var playerBadPt = new Vector2(186.17f, 1.58f);
        Assert.Contains(prims, p => p.SignedDistance(playerBadPt) < 0f);

        // 36433 +Z 盒子内过于靠南（186.17, -0.10）会被推到 +19.90（超过 z=19.5），必须判为危险（不可被 StopAtWall 误钳制）。
        var overshootPt = new Vector2(186.17f, -0.10f);
        Assert.Contains(prims, p => p.SignedDistance(overshootPt) < 0f);

        // 求解器从 SW 36434 内出发应规划至所有 4 个击退逆像均安全的区域。
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var domain = WalkableDomain.FromArena(arena);
        var player = SolverPlayerState.Standing(playerBadPt, moveSpeedYalmsPerSec: 6f);
        var cfg = SolverConfig.Default;
        var res = solver.Solve(ws, in domain, prims, GoalSpec.None(), in player, nowSec: 88.0f, in cfg);

        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.All(prims, p => Assert.True(p.SignedDistance(res.TargetPoint) >= 0f, $"Target {res.TargetPoint} unsafe for KB {p.Id}."));
    }

    [Fact]
    public void D053AmbroseChargeQueueMatchesStaggerTimingAndDedupsMultiTargetEventCasts()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileOrigenics(cache.Path);
        var runState = new EncounterRunState();
        var boss = MakeActor(1073753735UL, 0x417Du, Boss3Center);
        var module = ActivateBoss(loaded, in boss, runState, nowSec: 115f);
        var sink = new EncounterMechanicSink();

        (ulong id, float start, Vector2 src, Vector2 dst)[] charges =
        [
            (1073753752UL, 116.067f, new Vector2(190f, 19.5f), new Vector2(209.979f, 14.115f)),
            (1073753751UL, 116.849f, new Vector2(209.995f, 14.142f), new Vector2(170.001f, 3.403f)),
            (1073753750UL, 117.622f, new Vector2(170.005f, 3.427f), new Vector2(209.979f, -7.309f))
        ];
        foreach (var (id, start, src, dst) in charges)
        {
            var helper = MakeActor(id, 9020u, src);
            var cast = new ActorCastInfo
            {
                ActionId = 38953u,
                HasLocation = true,
                LocationXZ = dst,
                StartSec = start,
                EndSec = start + 2.2f
            };
            module.DispatchCastStarted(in helper, in cast, start);
        }

        Emit(module, sink, runState, in boss, 121.0f);
        var hazards = sink.Hazards.ToArray();
        Assert.Equal(3, hazards.Length);
        // 实测 116.067 + 2.2 + 5.3 = 123.567（日志首个 38954 在 123.583s）。
        Assert.InRange(hazards[0].EndSec, 123.9f, 124.2f);
        Assert.InRange(hazards[1].EndSec - hazards[0].EndSec, 0.7f, 0.9f);
        Assert.NotEmpty(sink.FutureHazards.ToArray());

        // 同波次多目标结算 38954（间隔 < 0.15s）只弹出 1 项。
        var evCast = new ActorCastInfo { ActionId = 38954u, StartSec = 123.583f, EndSec = 123.583f };
        module.DispatchEventCast(in boss, in evCast, 123.583f);
        module.DispatchEventCast(in boss, in evCast, 123.610f);
        Emit(module, sink, runState, in boss, 123.62f);
        Assert.Equal(2, sink.Hazards.ToArray().Length);

        // 下一波 38954（124.508s）正常再弹出 1 项。
        module.DispatchEventCast(in boss, in evCast, 124.508f);
        Emit(module, sink, runState, in boss, 124.52f);
        Assert.Single(sink.Hazards.ToArray());
    }

    [Fact]
    public void D051HerpekarisWrithingRiotAndLineStackCoverActualResolveWindows()
    {
        using var cache = new TemporaryDirectory();
        using var loaded = CompileOrigenics(cache.Path);
        var runState = new EncounterRunState();
        var boss = MakeActor(1073752808UL, 0x4185u, Boss1Center);
        var helper = MakeActor(1073752840UL, 9020u, Boss1Center);
        var module = ActivateBoss(loaded, in boss, runState, nowSec: 50f);
        var sink = new EncounterMechanicSink();

        // 0172 真实时序：36463 (tot=8.7s) + 36465/36466/36467 -> 36469 在 59.933s。
        var master = new ActorCastInfo { ActionId = 36463u, StartSec = 50.714f, EndSec = 59.414f };
        module.DispatchCastStarted(in boss, in master, 50.714f);
        var t1 = new ActorCastInfo { ActionId = 36465u, HasLocation = true, LocationXZ = Boss1Center, RotationRad = 1.833f, StartSec = 50.714f, EndSec = 52.414f };
        var t2 = new ActorCastInfo { ActionId = 36466u, HasLocation = true, LocationXZ = Boss1Center, RotationRad = -1.833f, StartSec = 53.745f, EndSec = 55.445f };
        var t3 = new ActorCastInfo { ActionId = 36467u, HasLocation = true, LocationXZ = Boss1Center, RotationRad = 0f, StartSec = 56.817f, EndSec = 58.517f };
        module.DispatchCastStarted(in helper, in t1, 50.714f);
        module.DispatchCastStarted(in helper, in t2, 53.745f);
        module.DispatchCastStarted(in helper, in t3, 56.817f);
        module.DispatchCastFinished(in boss, in master, 59.682f);

        // 旧硬编码 delay=7.3f 在 59.514s 已过期；修复后在 59.900s 仍须活跃。
        Emit(module, sink, runState, in boss, 59.900f);
        Assert.Contains(sink.HazardMeta.ToArray(), m => m.ActionId == 36469u);

        // 同波次重复 ActionEffect 36469 不应连弹两项。
        var sweep1 = new ActorCastInfo { ActionId = 36469u, StartSec = 59.933f, EndSec = 59.933f };
        module.DispatchEventCast(in boss, in sweep1, 59.933f);
        module.DispatchEventCast(in boss, in sweep1, 59.960f);
        Emit(module, sink, runState, in boss, 60.0f);
        var metaAfterPop = sink.HazardMeta.ToArray();
        Assert.Contains(metaAfterPop, m => m.ActionId == 36470u);
        Assert.Contains(metaAfterPop, m => m.ActionId == 36471u);

        // LineStack 36474 (114.466s instant marker) -> 36473 CastStarted (114.486s, tot=5.2s) -> CastCancelled (119.923s) -> ActionEffect (120.102s).
        var marker = new ActorCastInfo { ActionId = 36474u, TargetEntityId = 268566687UL, StartSec = 114.466f, EndSec = 114.466f };
        var lineStackCast = new ActorCastInfo { ActionId = 36473u, TargetEntityId = 268566687UL, StartSec = 114.486f, EndSec = 119.686f };
        module.DispatchEventCast(in helper, in marker, 114.466f);
        module.DispatchCastStarted(in boss, in lineStackCast, 114.486f);
        Emit(module, sink, runState, in boss, 120.102f);
        Assert.Contains(36474u, sink.EngineOwnedActionIds.ToArray());
        Assert.True(sink.IsExpectedSoakActive(120.102f));
        Assert.Equal(268566687UL, sink.ActiveStackGoalTargetId);
    }

    private static EncounterScriptLoadResult CompileOrigenics(string cacheDirectory)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AEAssist4.sln")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        var script = Path.Combine(directory!.FullName, "data", "packs", "_official", "duties", "d05origenics", "scripts", "D05OrigenicsEncounterScript.cs");
        var result = new EncounterScriptCompiler().CompileFromFiles([script], cacheDirectory);
        Assert.True(result.Succeeded, result.ErrorSummary);
        return result;
    }

    private static EncounterModule ActivateBoss(
        EncounterScriptLoadResult loaded,
        in EncounterActor boss,
        EncounterRunState runState,
        float nowSec)
    {
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = new EncounterActor { EntityId = 268566687UL, IsLocalPlayer = true, IsPlayer = true, PartySlot = 0, PositionYalms = boss.PositionYalms },
            Actors = [boss],
            Arena = ArenaBoundsSpec.Unbounded(),
            RunState = runState
        };
        var module = script.SyncActiveBoss(in world);
        Assert.NotNull(module);
        return module!;
    }

    private static EncounterActor MakeActor(ulong entityId, uint dataId, Vector2 posXZ) => new()
    {
        EntityId = entityId,
        DataId = dataId,
        PositionYalms = new Vector3(posXZ.X, 0f, posXZ.Y),
        IsHostile = true,
        IsTargetable = true
    };

    private static void Emit(
        EncounterModule module,
        EncounterMechanicSink sink,
        EncounterRunState runState,
        in EncounterActor boss,
        float nowSec)
    {
        var world = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = new EncounterActor { EntityId = 268566687UL, IsLocalPlayer = true, IsPlayer = true, PartySlot = 0, PositionYalms = boss.PositionYalms },
            Actors = [boss],
            Arena = module.CurrentBounds,
            RunState = runState
        };
        module.Update(in world);
        sink.BeginFrame(nowSec);
        module.Emit(in world, sink);
    }
}
