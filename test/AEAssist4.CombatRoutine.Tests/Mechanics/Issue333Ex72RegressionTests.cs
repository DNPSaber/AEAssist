using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// Issue #333 极神泽莲尼亚（ex72 / Territory 1271）学者 H2 实战坐标复现回归测试：
/// 覆盖 1) 远近刀（EscelonsFall）径向距离排位避险与补位、2) 玫瑰点名（Emblazon/BanishIII）与荆棘头标、
/// 3) 第一个月环点名踩塔（Shock + Towers1）出塔前防乱跑、4) 连续转圈刀（AlexandrianThunderII）跨 15 步外圈躲玫瑰地板、
/// 5) 全部玫瑰地板（Bloom 1-4）持续激活与换轮清理、6) 地板点名/扇形塔（Emblazon + DonutSectorTowers）进塔分配。
/// </summary>
public sealed class Issue333Ex72RegressionTests
{
    private const uint OidBoss = 0x47C6u;
    private const ulong BossId = 1073743131UL;

    private const ulong SelfId = 268566687UL; // SCH / H2
    private const ulong MtId = 268608617UL;
    private const ulong StId = 268567525UL;
    private const ulong H1Id = 268564128UL;
    private const ulong D1Id = 268548269UL;
    private const ulong D2Id = 268561786UL;
    private const ulong D3Id = 268579052UL;
    private const ulong D4Id = 268591277UL;

    private static readonly Vector2 Center = new(100f, 100f);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadEx72Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex72_i333_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "ex72", "scripts", "Ex72EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex72 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static (DutyStrategiesDocument Strat, DutyWaymarksDocument Waymarks) AttachEx72Strategies(EncounterModule module)
    {
        var root = FindRepoRoot();
        var stratPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex72", "strategies.json");
        var wmPath = Path.Combine(root, "data", "packs", "_official", "duties", "ex72", "waymarks.json");
        var stratDoc = JsonSerializer.Deserialize(File.ReadAllText(stratPath), MechanicsJsonContext.Default.DutyStrategiesDocument);
        var wmDoc = JsonSerializer.Deserialize(File.ReadAllText(wmPath), MechanicsJsonContext.Default.DutyWaymarksDocument);
        Assert.NotNull(stratDoc);
        Assert.NotNull(wmDoc);
        module.AttachExternalStrategyCatalog(new DutyStrategyCatalog(stratDoc!.Strategies), wmDoc);
        return (stratDoc, wmDoc!);
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 忽略临时目录清理瞬态错误。
        }
    }

    private static EncounterActor CreateBoss() => new()
    {
        EntityId = BossId,
        DataId = OidBoss,
        IsHostile = true,
        PositionYalms = new Vector3(100f, 0f, 100f)
    };

    private static EncounterActor[] BuildIssue333Party(
        Vector2 selfPos,
        Vector2 mtPos,
        Vector2 stPos,
        Vector2 h1Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d3Pos,
        Vector2 d4Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = StId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, PositionYalms = new Vector3(stPos.X, 0f, stPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = SelfId, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, IsLocalPlayer = true, PositionYalms = new Vector3(selfPos.X, 0f, selfPos.Y) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(d3Pos.X, 0f, d3Pos.Y) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(d4Pos.X, 0f, d4Pos.Y) }
    ];

    private static SlotMemberState[] BuildSlotMembers(EncounterActor[] party, int selfIdx = 3)
    {
        var members = new SlotMemberState[party.Length];
        var self = party[selfIdx];
        members[0] = new SlotMemberState
        {
            EntityId = self.EntityId,
            PartySlotIndex = self.PartySlot,
            PartyPosition = self.PartyPosition,
            Role = self.Role,
            PositionXZ = self.PosXZ,
            IsAlive = true,
            MoveSpeedYalmsPerSec = 6f,
            IsSelf = true
        };
        var k = 1;
        for (var i = 0; i < party.Length; i++)
        {
            if (i == selfIdx)
                continue;
            var p = party[i];
            members[k++] = new SlotMemberState
            {
                EntityId = p.EntityId,
                PartySlotIndex = p.PartySlot,
                PartyPosition = p.PartyPosition,
                Role = p.Role,
                PositionXZ = p.PosXZ,
                IsAlive = true,
                MoveSpeedYalmsPerSec = 6f,
                IsSelf = false
            };
        }
        return members;
    }

    private static EncounterWorldView BuildView(
        EncounterModule module,
        EncounterActor boss,
        EncounterActor[] party,
        EncounterActor[] actors,
        float nowSec,
        EncounterStatus[]? statuses = null,
        int selfIdx = 3) => new()
    {
        NowSec = nowSec,
        Player = party[selfIdx],
        PlayerSlot = party[selfIdx].PartySlot,
        PrimaryBoss = boss,
        HasPrimaryBoss = true,
        Party = party,
        Actors = actors,
        Statuses = statuses ?? [],
        Arena = module.CurrentBounds,
        RunState = module.RunState
    };

    private static EncounterActor[] BuildActors(EncounterActor boss, EncounterActor[] party) => [boss, .. party];

    private static EncounterMechanicSink RunEmit(EncounterModule module, in EncounterWorldView view)
    {
        module.Update(in view);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(view.NowSec);
        module.Emit(in view, sink);
        return sink;
    }

    private static SolverResult SolveFromSink(in EncounterWorldView view, EncounterMechanicSink sink, ArenaBounds arena)
    {
        var hazards = new HazardPrimitive[sink.Hazards.Length];
        sink.Hazards.CopyTo(hazards);
        var goal = sink.HasGoal && sink.GoalIsMandatory ? sink.Goal : GoalSpec.None();
        var domain = WalkableDomain.FromArena(arena);
        var workspace = new SolverWorkspace();
        var player = SolverPlayerState.Standing(view.Player.PosXZ, 6f);
        var config = SolverConfig.Default;
        var solver = new HybridAvoidanceSolver();
        return solver.Solve(workspace, in domain, hazards, in goal, in player, view.NowSec, in config);
    }

    [Fact]
    public void Symptom1_EscelonsFall_RadialAvoidanceWhenVuln_MandatoryBaitWhenOtherGroupVuln_AndNoPrematureEmit()
    {
        // 复现 20261229_080827_T1271_SCH_0045 EscelonsFall #2 (t=296.05s..313.1s)：Near, Near, Far, Far。
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(104.0f, 97.5f), // r=4.78 (Wave 1 第4近)
                mtPos: new Vector2(98.3f, 96.9f),    // r=3.55
                stPos: new Vector2(101.4f, 96.7f),   // r=3.59
                h1Pos: new Vector2(95.3f, 99.1f),    // r=4.76
                d1Pos: new Vector2(100.7f, 105.2f),  // r=5.22
                d2Pos: new Vector2(100.6f, 105.3f),  // r=5.30
                d3Pos: new Vector2(100.6f, 105.6f),  // r=5.64
                d4Pos: new Vector2(100.6f, 105.4f)); // r=5.47

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43181u, EndSec = 309.05f }, 296.05f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = 2970u, ExtraParam = 0x2F6, RemainingSec = 2f }, 296.98f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = 2970u, ExtraParam = 0x2F6, RemainingSec = 2f }, 300.00f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = 2970u, ExtraParam = 0x2F7, RemainingSec = 2f }, 303.07f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = 2970u, ExtraParam = 0x2F7, RemainingSec = 2f }, 306.06f);

            var actors = BuildActors(boss, party);
            var circleArena = ArenaBounds.CreateCircle(Center, 16f);

            // (a) 距离第一波判定仍超过 3.6s 时不得提前发圈，避免污染同步进行的 Shock/Banish II。
            var earlyView = BuildView(module, boss, party, actors, 300.5f);
            var earlySink = RunEmit(module, in earlyView);
            Assert.Equal(0, earlySink.Hazards.Length);

            // (b) 第一波 Near 于 309.97s 命中，H2/MT/ST/H1 获得 5s 斩击耐性降低（3130）；第二波仍为 Near（313.07s）。
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43183u }, 309.97f);
            EncounterStatus[] wave2Statuses =
            [
                new EncounterStatus { TargetEntityId = SelfId, StatusId = 3130u, RemainingSec = 4.9f },
                new EncounterStatus { TargetEntityId = MtId, StatusId = 3130u, RemainingSec = 4.9f },
                new EncounterStatus { TargetEntityId = StId, StatusId = 3130u, RemainingSec = 4.9f },
                new EncounterStatus { TargetEntityId = H1Id, StatusId = 3130u, RemainingSec = 4.9f }
            ];
            var wave2View = BuildView(module, boss, party, actors, 310.10f, wave2Statuses);
            var wave2Sink = RunEmit(module, in wave2View);

            // 必须发射静态径向内圆危险区把携带 3130 的本机玩家推到 4 名非易伤队友外侧，且绝不发 SelfOwnedDynamic 扇形。
            var hasRadialCircle = false;
            for (var i = 0; i < wave2Sink.Hazards.Length; i++)
            {
                var h = wave2Sink.Hazards[i];
                Assert.NotEqual(HazardCertainty.SelfOwnedDynamic, h.Certainty);
                if (h.Kind == HazardKind.Circle && h.Certainty == HazardCertainty.DeterministicStatic)
                    hasRadialCircle = true;
            }
            Assert.True(hasRadialCircle, "Near wave with Slash Res Down must emit a DeterministicStatic Circle to push self out of the 4 nearest.");

            var wave2Solved = SolveFromSink(in wave2View, wave2Sink, circleArena);
            Assert.True(wave2Solved.NeedsMove, "Solver must move self radially outward when carrying Slash Res Down on a Near wave.");
            var wave2TargetR = Vector2.Distance(wave2Solved.TargetPoint, Center);
            Assert.True(wave2TargetR > 6.5f, $"Expected outward target radius > 6.5y, got {wave2TargetR:F2}y.");

            // (c) 第二波 Near 于 313.08s 命中 4 名 DPS；第三波为 Far（316.18s）。
            // 此时本机 3130 剩余 1.8s（会在 316.18s 前消退！），而 4 名 DPS 刚拿到 4.9s 3130：本机应主动切到远端补位。
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43183u }, 313.08f);
            var wave3Party = BuildIssue333Party(
                selfPos: new Vector2(104.0f, 97.8f), // 假设本机此时在近端 r=4.56
                mtPos: new Vector2(96.7f, 93.3f),
                stPos: new Vector2(101.9f, 93.8f),
                h1Pos: new Vector2(91.8f, 97.5f),
                d1Pos: new Vector2(104.8f, 101.6f),
                d2Pos: new Vector2(102.3f, 103.4f),
                d3Pos: new Vector2(96.0f, 101.6f),
                d4Pos: new Vector2(98.5f, 103.6f));
            var wave3Actors = BuildActors(boss, wave3Party);
            EncounterStatus[] wave3Statuses =
            [
                new EncounterStatus { TargetEntityId = SelfId, StatusId = 3130u, RemainingSec = 1.8f }, // 第三波前会消退
                new EncounterStatus { TargetEntityId = D1Id, StatusId = 3130u, RemainingSec = 4.9f },
                new EncounterStatus { TargetEntityId = D2Id, StatusId = 3130u, RemainingSec = 4.9f },
                new EncounterStatus { TargetEntityId = D3Id, StatusId = 3130u, RemainingSec = 4.9f },
                new EncounterStatus { TargetEntityId = D4Id, StatusId = 3130u, RemainingSec = 4.9f }
            ];
            var wave3View = BuildView(module, boss, wave3Party, wave3Actors, 313.20f, wave3Statuses);
            var wave3Sink = RunEmit(module, in wave3View);
            Assert.True(wave3Sink.HasGoal && wave3Sink.GoalIsMandatory, "Non-vuln self on Far wave while other 4 carry 3130 must get mandatory Far bait anchor.");
            Assert.True(Vector2.Distance(wave3Sink.Goal.TargetPosition, Center) >= 7.0f, "Far bait anchor must sit outside the vuln allies.");

            // (d) 若本机携带有效 3130 面对 Far 波，必须发射静态月环危险区把本机拉回内圈。
            EncounterStatus[] wave3SelfVuln =
            [
                new EncounterStatus { TargetEntityId = SelfId, StatusId = 3130u, RemainingSec = 4.9f }
            ];
            var farAvoidParty = BuildIssue333Party(
                selfPos: new Vector2(108.5f, 96.0f), // r=9.4 (远端)
                mtPos: new Vector2(93.0f, 96.0f),
                stPos: new Vector2(107.0f, 104.0f),
                h1Pos: new Vector2(93.0f, 104.0f),
                d1Pos: new Vector2(106.0f, 106.0f),
                d2Pos: new Vector2(102.0f, 103.0f),
                d3Pos: new Vector2(98.0f, 103.0f),
                d4Pos: new Vector2(98.0f, 97.0f));
            var farAvoidActors = BuildActors(boss, farAvoidParty);
            var farAvoidView = BuildView(module, boss, farAvoidParty, farAvoidActors, 313.20f, wave3SelfVuln);
            var farAvoidSink = RunEmit(module, in farAvoidView);
            var hasRadialDonut = false;
            for (var i = 0; i < farAvoidSink.Hazards.Length; i++)
            {
                if (farAvoidSink.Hazards[i].Kind == HazardKind.Donut && farAvoidSink.Hazards[i].Certainty == HazardCertainty.DeterministicStatic)
                    hasRadialDonut = true;
            }
            Assert.True(hasRadialDonut, "Far wave with Slash Res Down must emit a DeterministicStatic Donut to pull self inward.");
            var farSolved = SolveFromSink(in farAvoidView, farAvoidSink, circleArena);
            Assert.True(Vector2.Distance(farSolved.TargetPoint, Center) < 6.5f, "Solver must pull self inward when carrying Slash Res Down on a Far wave.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptom3_ShockAndTowers1_NoScatterBeforeTowersSpawn_AndAssignsTowerCleanly()
    {
        // 复现 20261229_080827_T1271_SCH_0045 t=22.637s..29.0s：全员中场集合拿到 580/581 头标，24.91s 才刷 4 座塔。
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(106.6f, 99.7f),
                mtPos: new Vector2(100.0f, 95.0f),
                stPos: new Vector2(105.0f, 95.0f),
                h1Pos: new Vector2(93.0f, 108.0f),
                d1Pos: new Vector2(105.0f, 105.0f),
                d2Pos: new Vector2(105.0f, 105.0f),
                d3Pos: new Vector2(99.0f, 105.0f),
                d4Pos: new Vector2(94.0f, 103.0f));

            // 4 个月环 580（含本机）+ 4 个圆 581。
            module.DispatchEventIcon(in party[0], 580u, MtId, 22.64f);
            module.DispatchEventIcon(in party[1], 580u, StId, 22.64f);
            module.DispatchEventIcon(in party[2], 580u, H1Id, 22.64f);
            module.DispatchEventIcon(in party[3], 580u, SelfId, 22.64f);
            module.DispatchEventIcon(in party[4], 581u, D1Id, 22.64f);
            module.DispatchEventIcon(in party[5], 581u, D2Id, 22.64f);
            module.DispatchEventIcon(in party[6], 581u, D3Id, 22.64f);
            module.DispatchEventIcon(in party[7], 581u, D4Id, 22.64f);

            var actors = BuildActors(boss, party);
            var circleArena = ArenaBounds.CreateCircle(Center, 16f);

            // (a) 22.65s 与 24.30s（刷塔前）：绝不能提前把 7 个队友圆/月环发射成危险区导致跨场 16y 乱跑。
            var preTowerView = BuildView(module, boss, party, actors, 22.65f);
            var preTowerSink = RunEmit(module, in preTowerView);
            Assert.Equal(0, preTowerSink.Hazards.Length);
            var preTowerSolved = SolveFromSink(in preTowerView, preTowerSink, circleArena);
            Assert.False(preTowerSolved.NeedsMove, "Must stay calm before towers spawn instead of running 16y across the arena.");

            // (b) 24.91s 4 座塔出现：本机（580）应被分配进东南塔 (108, 105)，且 581 队友被禁踩。
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43226u, LocationXZ = new Vector2(108f, 105f), EndSec = 31.86f }, 24.91f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43226u, LocationXZ = new Vector2(108f, 95f), EndSec = 31.86f }, 24.91f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43226u, LocationXZ = new Vector2(92f, 105f), EndSec = 31.86f }, 24.91f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43226u, LocationXZ = new Vector2(92f, 95f), EndSec = 31.86f }, 24.91f);

            var towerSpawnView = BuildView(module, boss, party, actors, 25.00f);
            var towerSpawnSink = RunEmit(module, in towerSpawnView);
            Assert.Equal(0, towerSpawnSink.Hazards.Length);
            Assert.Equal(1, towerSpawnSink.SlotAssignments.Length);
            Assert.Equal(72240u, towerSpawnSink.SlotAssignments[0].RuleId);

            var members = BuildSlotMembers(party);
            var slotSolver = new CombinatorialSlotSolver();
            var towerSpec = towerSpawnSink.SlotAssignments[0];
            var assign = slotSolver.Solve(in towerSpec, DutyStrategyRuntime.Default, members, towerSpawnView.NowSec);
            Assert.True(assign.SelfSlotIndex >= 0);
            Assert.True(Vector2.Distance(assign.SelfAnchorXZ, new Vector2(108f, 105f)) < 0.1f);

            // (c) 28.00s（锁定前 2.64s，进入最后 3.2s 微调窗）：应正常发射 7 个队友诱饵危险区。
            var lateView = BuildView(module, boss, party, actors, 28.00f);
            var lateSink = RunEmit(module, in lateView);
            Assert.Equal(7, lateSink.Hazards.Length);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptoms4And5_Bloom1RotatingThunderII_RoseTilesStayActiveAcrossAll15Steps_AndSolverMovesToOuterRing()
    {
        // 复现 Bloom 1 连续转圈刀 (t=160.5s..182.8s)：玫瑰地板在 15 步转圈全程持续生效，迫使求解器切到外圈避开内圈玫瑰地板。
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(94.6f, 95.7f), // r=6.9, 角度 -129deg（位于内圈瓦片 6：WNW）
                mtPos: new Vector2(90.0f, 92.0f),
                stPos: new Vector2(90.0f, 94.0f),
                h1Pos: new Vector2(91.0f, 91.0f),
                d1Pos: new Vector2(92.0f, 90.0f),
                d2Pos: new Vector2(93.0f, 89.0f),
                d3Pos: new Vector2(89.0f, 96.0f),
                d4Pos: new Vector2(89.0f, 97.0f));

            // 中心挖洞 + 激活内圈玫瑰瓦片 5, 6, 7（0x09, 0x0A, 0x0B）与外圈玫瑰瓦片 0, 1（0x0C, 0x0D）。
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00020001u, ObservedAtSec = 160.54f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x09, State = 0x00400100u, ObservedAtSec = 160.54f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0A, State = 0x00400100u, ObservedAtSec = 160.54f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0B, State = 0x00400100u, ObservedAtSec = 160.54f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0C, State = 0x00400100u, ObservedAtSec = 160.54f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0D, State = 0x00400100u, ObservedAtSec = 160.54f });

            // Icon 168 (CCW) + 3 个 43199 初次读条（162.90s -> 168.56s）。
            module.DispatchEventIcon(in boss, 168u, BossId, 162.76f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43199u, RotationRad = 1.963f, EndSec = 168.56f }, 162.90f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43199u, RotationRad = -2.225f, EndSec = 168.56f }, 162.90f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43199u, RotationRad = -0.131f, EndSec = 168.56f }, 162.90f);

            // 推进首步 + 8 次 43064 旋转（共 9 步，t=176.86s，远超旧版 168.56 + 0.5s 过期时刻！）。
            for (var step = 0; step < 9; step++)
            {
                var aid = step == 0 ? 43199u : 43064u;
                var ts = 168.56f + step * 1.0f;
                for (var c = 0; c < 3; c++)
                    module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = aid }, ts);
            }

            var actors = BuildActors(boss, party);
            var view = BuildView(module, boss, party, actors, 176.86f);
            var sink = RunEmit(module, in view);

            // 3 个当前旋转扇形 + 5 个活跃玫瑰地板（3 内 + 2 外）= 8 个当前危险区；外加 +1/+2 步共 6 个前瞻旋转扇形。
            var roseTileHazards = 0;
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 43194u)
                {
                    roseTileHazards++;
                    Assert.True(sink.Hazards[i].StartSec <= view.NowSec + 0.01f, "Active rose tiles during rotation must be immediately dangerous.");
                }
            }
            Assert.Equal(5, roseTileHazards);
            Assert.Equal(6, sink.FutureHazards.Length);

            // 玩家位于内圈玫瑰地板 6 内 (94.6, 95.7, r=6.9)：求解器必须把玩家带到外圈安全区 (r > 8.1y)。
            var solved = SolveFromSink(in view, sink, ArenaBounds.CreateCircle(Center, 16f));
            Assert.True(solved.NeedsMove, "Solver must move player out of the active inner rose tile during rotating Thunder II.");
            var targetR = Vector2.Distance(solved.TargetPoint, Center);
            Assert.True(targetR > 8.1f, $"Expected solver to move into outer ring (r > 8.1y) to dodge inner rose tiles, got r={targetR:F2}y at {solved.TargetPoint}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptom5_Bloom2ThunderSlashAndThunderIV_RoseTilesStayActiveThroughLastSlash_AndClearOnBloomEnd()
    {
        // 复现 Bloom 2 (t=206.9s..222.5s)：外圈瓦片 1 激活时，(108.3, 99.7) 在 43450 圈外但踩在玫瑰地板上必须判危；
        // 且 43216 最后一刀持续到 220.92s，0x01/0x00080004 必须清空玫瑰地板防止串轮污染。
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(108.3f, 99.7f), // r=8.31, angle=+92deg -> 外圈瓦片 1 (ENE: 90..135deg)
                mtPos: new Vector2(100f, 94f),
                stPos: new Vector2(100f, 106f),
                h1Pos: new Vector2(94f, 100f),
                d1Pos: new Vector2(95f, 95f),
                d2Pos: new Vector2(95f, 105f),
                d3Pos: new Vector2(105f, 105f),
                d4Pos: new Vector2(105f, 95f));

            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00020001u, ObservedAtSec = 206.91f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0D, State = 0x00400100u, ObservedAtSec = 206.91f }); // 外圈瓦片 1

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43451u, LocationXZ = Center, EndSec = 215.86f }, 209.30f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43450u, LocationXZ = Center, EndSec = 218.92f }, 212.31f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43216u, LocationXZ = Center, RotationRad = -2.09f, EndSec = 220.92f }, 214.28f);

            var actors = BuildActors(boss, party);

            // (a) 215.60s：重叠 43450/43216 绝不可把最早命中时刻推迟到 218.92s；此时外圈瓦片 1 已到快照窗口且命中 (108.3, 99.7)。
            var view1 = BuildView(module, boss, party, actors, 215.60f);
            var sink1 = RunEmit(module, in view1);
            var outerTileHit = false;
            for (var i = 0; i < sink1.Hazards.Length; i++)
            {
                if (sink1.HazardMeta[i].ActionId == 43194u && sink1.Hazards[i].Kind == HazardKind.DonutSector)
                {
                    Assert.True(sink1.Hazards[i].StartSec <= 215.60f + 0.01f);
                    Assert.True(sink1.Hazards[i].SignedDistance(new Vector2(108.3f, 99.7f)) < 0f);
                    outerTileHit = true;
                }
            }
            Assert.True(outerTileHit, "Active outer tile 1 must mark (108.3, 99.7) as dangerous.");

            // (b) 220.50s（43450 已结束，最后一刀 43216 仍在读条）：玫瑰地板仍应生效。
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 43451u }, 215.88f);
            module.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 43450u }, 218.94f);
            var view2 = BuildView(module, boss, party, actors, 220.50f);
            var sink2 = RunEmit(module, in view2);
            var stillActive = false;
            for (var i = 0; i < sink2.Hazards.Length; i++)
            {
                if (sink2.HazardMeta[i].ActionId == 43194u)
                    stillActive = true;
            }
            Assert.True(stillActive, "Rose tiles must stay active until the final Thunder Slash (43216) finishes.");

            // (c) 222.42s 场地复原 (0x01 / 0x00080004)：必须清空全部玫瑰地板状态。
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00080004u, ObservedAtSec = 222.42f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43238u, LocationXZ = new Vector2(105f, 104f), EndSec = 230f }, 223.0f);
            var viewAfter = BuildView(module, boss, party, actors, 229.8f);
            var sinkAfter = RunEmit(module, in viewAfter);
            for (var i = 0; i < sinkAfter.Hazards.Length; i++)
                Assert.NotEqual(43194u, sinkAfter.HazardMeta[i].ActionId);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Symptoms2And6_Bloom3And4_EmblazonAndDonutTowers_ThornyVineOwned_AndBanishIIITiming()
    {
        // 连续复现 Bloom 3 (t=241..268s) 与 Bloom 4 (t=341..368s)：验证玫瑰点名、地板踩塔、不跨轮串污染、荆棘头标 12 归属与 597 放逐时机。
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(105.1f, 108.2f),
                mtPos: new Vector2(96.0f, 95.0f),
                stPos: new Vector2(103.0f, 106.0f),
                h1Pos: new Vector2(96.0f, 106.0f),
                d1Pos: new Vector2(107.0f, 101.0f),
                d2Pos: new Vector2(102.0f, 105.0f),
                d3Pos: new Vector2(101.0f, 91.0f),
                d4Pos: new Vector2(97.0f, 107.0f));

            var actors = BuildActors(boss, party);

            // 验证注册表包含 Icon 12（防止 AutoHazardSensor 在 359.91s 误发 5 个分散圈）与 43240。
            var regView = BuildView(module, boss, party, actors, 0f);
            var regSink = RunEmit(module, in regView);
            Assert.True(regSink.EngineOwnedHeadmarkerIds.Contains(12u), "IconThornyVine (12) must be owned so AutoHazardSensor does not scatter players before tethers.");
            Assert.True(regSink.ContainsOwnedActionId(43240u), "AidAlexandrianBanishIIIVisual (43240) must be owned.");

            // ---- Bloom 3：内圈激活瓦片 0(0x04) & 6(0x0A)，外圈 4 座塔 1(0x15), 3(0x17), 5(0x19), 7(0x1B) ----
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00020001u, ObservedAtSec = 241.52f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00400100u, ObservedAtSec = 241.52f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0A, State = 0x00400100u, ObservedAtSec = 241.52f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x15, State = 0x00020001u, ObservedAtSec = 253.86f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x17, State = 0x00020001u, ObservedAtSec = 253.86f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x19, State = 0x00020001u, ObservedAtSec = 253.86f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x1B, State = 0x00020001u, ObservedAtSec = 253.86f });
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43201u, EndSec = 266.91f }, 253.97f);

            // 4 名玫瑰点名 592（MT/ST/H1/H2=SELF）。
            module.DispatchEventIcon(in party[0], 592u, MtId, 255.95f);
            module.DispatchEventIcon(in party[1], 592u, StId, 255.95f);
            module.DispatchEventIcon(in party[2], 592u, H1Id, 255.95f);
            module.DispatchEventIcon(in party[3], 592u, SelfId, 255.95f);

            var bloom3View = BuildView(module, boss, party, actors, 256.10f);
            var bloom3Sink = RunEmit(module, in bloom3View);

            // 被 592 点名的本机必须拿到 Emblazon (72500) 4 个内圈塔槽位（瓦片 2,3,4,7，核心半径 1.4y），且不参与外圈塔 (72550)。
            Assert.Equal(1, bloom3Sink.SlotAssignments.Length);
            Assert.Equal(72500u, bloom3Sink.SlotAssignments[0].RuleId);
            Assert.Equal(4, bloom3Sink.SlotAssignments[0].SlotCount);
            Assert.Equal(1.4f, bloom3Sink.SlotAssignments[0].Slots[0].CoreRadiusYalms, precision: 2);
            var slotSolver = new CombinatorialSlotSolver();
            var b3Spec = bloom3Sink.SlotAssignments[0];
            var b3Assign = slotSolver.Solve(in b3Spec, DutyStrategyRuntime.Default, BuildSlotMembers(party), bloom3View.NowSec);
            Assert.True(b3Assign.SelfSlotIndex >= 0);
            Assert.InRange(Vector2.Distance(b3Assign.SelfAnchorXZ, Center), 4.8f, 5.2f);

            // 同帧视角切到未被 592 点名的 D1：必须拿到 DonutSectorTowers (72550) 外圈塔槽位（r=12y，且时间重同步至 266.91s）。
            var d1View = BuildView(module, boss, party, actors, 256.10f, selfIdx: 4);
            var d1Sink = RunEmit(module, in d1View);
            Assert.Equal(1, d1Sink.SlotAssignments.Length);
            Assert.Equal(72550u, d1Sink.SlotAssignments[0].RuleId);
            Assert.Equal(266.91f, d1Sink.SlotAssignments[0].ResolveAtSec, precision: 2);
            var d1Spec = d1Sink.SlotAssignments[0];
            var d1Assign = slotSolver.Solve(in d1Spec, DutyStrategyRuntime.Default, BuildSlotMembers(party, selfIdx: 4), d1View.NowSec);
            Assert.True(d1Assign.SelfSlotIndex >= 0);
            Assert.InRange(Vector2.Distance(d1Assign.SelfAnchorXZ, Center), 11.8f, 12.2f);

            // 模拟 Bloom 3 结算产生 4 块内圈玫瑰（0x06,0x07,0x08,0x0B）后场地复原（0x01/0x00080004）。
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43040u }, 262.59f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x06, State = 0x00800040u, ObservedAtSec = 263.12f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x07, State = 0x00800040u, ObservedAtSec = 263.12f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x08, State = 0x00800040u, ObservedAtSec = 263.12f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0B, State = 0x00800040u, ObservedAtSec = 263.12f });
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43201u }, 266.89f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00080004u, ObservedAtSec = 268.04f });

            // ---- Bloom 4：12 块玫瑰激活（瓦片 1..6 内外圈），仅北侧 4 块（瓦片 7 & 0 内外圈）安全 ----
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43194u, EndSec = 341.45f }, 337.84f);
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00020001u, ObservedAtSec = 341.63f });
            for (byte tile = 1; tile <= 6; tile++)
            {
                module.DispatchMapEffect(new MapEffectEvent { Index = (byte)(0x04 + tile), State = 0x00400100u, ObservedAtSec = 341.63f });
                module.DispatchMapEffect(new MapEffectEvent { Index = (byte)(0x0C + tile), State = 0x00400100u, ObservedAtSec = 341.63f });
            }
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43238u, LocationXZ = new Vector2(105f, 104f), EndSec = 355.13f }, 347.66f);
            module.DispatchEventIcon(in party[0], 592u, MtId, 347.75f);
            module.DispatchEventIcon(in party[3], 592u, SelfId, 347.75f);
            module.DispatchEventIcon(in party[2], 592u, H1Id, 347.75f);
            module.DispatchEventIcon(in party[4], 592u, D1Id, 347.75f);

            var bloom4View = BuildView(module, boss, party, actors, 348.00f);
            var bloom4Sink = RunEmit(module, in bloom4View);
            Assert.Equal(1, bloom4Sink.SlotAssignments.Length);
            Assert.Equal(72500u, bloom4Sink.SlotAssignments[0].RuleId);
            // 所有 4 个槽位都必须位于北半场（Z < 96，即瓦片 7 NNW 与瓦片 0 NNE），绝不是串轮污染的东侧瓦片！
            for (var i = 0; i < 4; i++)
                Assert.True(bloom4Sink.SlotAssignments[0].Slots[i].AnchorXZ.Y < 96f, $"Bloom 4 wedge slot {i} should be in North wedge (Z < 96), got {bloom4Sink.SlotAssignments[0].Slots[i].AnchorXZ}.");

            // ---- AlexandrianBanishIII (Icon 597 + 43240)：须持续到 368.00s 且给点名者发硬锚点 ----
            module.DispatchEventIcon(in party[3], 597u, SelfId, 363.12f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43240u, EndSec = 367.29f }, 363.22f);
            var banishView = BuildView(module, boss, party, actors, 367.90f); // 超过旧版 363.12+4.1+0.5=367.72s 过期线！
            var banishSink = RunEmit(module, in banishView);
            Assert.True(banishSink.HasGoal && banishSink.GoalIsMandatory, "Banish III (597) target must keep a mandatory anchor onto the longest rose chain until 43241 resolves.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P1_EscelonsFallWave1_MandatoryAndStrategyDriven_ThFirstVsDpsFirst()
    {
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var ecs = Assert.IsAssignableFrom<EcsEncounterModule>(module);
            AttachEx72Strategies(module);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(104.0f, 97.5f),
                mtPos: new Vector2(98.3f, 96.9f),
                stPos: new Vector2(101.4f, 96.7f),
                h1Pos: new Vector2(95.3f, 99.1f),
                d1Pos: new Vector2(100.7f, 104.0f),
                d2Pos: new Vector2(100.6f, 104.2f),
                d3Pos: new Vector2(100.6f, 105.6f),
                d4Pos: new Vector2(100.6f, 105.4f));
            var actors = BuildActors(boss, party);

            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43181u, EndSec = 309.0f }, 296.0f);
            module.DispatchStatusGain(in boss, new ActorStatusEvent { StatusId = 2970u, ExtraParam = 0x2F6, RemainingSec = 2f }, 297.0f); // Near

            // Default (th_first): Support (H2, selfIdx=3) gets mandatory Near bait (r <= 5y); Melee DPS (D1, selfIdx=4) gets mandatory Far avoid (r >= 8y).
            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });
            var thSupportView = BuildView(module, boss, party, actors, 307.5f, selfIdx: 3);
            var thSupportSink = RunEmit(module, in thSupportView);
            Assert.True(thSupportSink.HasGoal && thSupportSink.GoalIsMandatory);
            Assert.True(Vector2.Distance(thSupportSink.Goal.TargetPosition, Center) <= 5.0f);

            var thMeleeView = BuildView(module, boss, party, actors, 307.5f, selfIdx: 4);
            var thMeleeSink = RunEmit(module, in thMeleeView);
            Assert.True(thMeleeSink.HasGoal && thMeleeSink.GoalIsMandatory, "Melee DPS must receive a mandatory far anchor on TH-first Near Wave 1.");
            Assert.True(Vector2.Distance(thMeleeSink.Goal.TargetPosition, Center) >= 8.0f);

            // cn_moogle (dps_first): Melee DPS (D1) gets mandatory Near bait (r <= 5y); Support (H2) gets mandatory Far avoid (r >= 8y).
            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var dpsMeleeView = BuildView(module, boss, party, actors, 307.5f, selfIdx: 4);
            var dpsMeleeSink = RunEmit(module, in dpsMeleeView);
            Assert.True(dpsMeleeSink.HasGoal && dpsMeleeSink.GoalIsMandatory);
            Assert.True(Vector2.Distance(dpsMeleeSink.Goal.TargetPosition, Center) <= 5.0f);

            var dpsSupportView = BuildView(module, boss, party, actors, 307.5f, selfIdx: 3);
            var dpsSupportSink = RunEmit(module, in dpsSupportView);
            Assert.True(dpsSupportSink.HasGoal && dpsSupportSink.GoalIsMandatory);
            Assert.True(Vector2.Distance(dpsSupportSink.Goal.TargetPosition, Center) >= 8.0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P1_StockBreak_ResolvesIconTarget_SkipsSelfGoal_AndSetsIsPartyStack()
    {
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(104f, 100f),
                mtPos: new Vector2(96f, 100f),
                stPos: new Vector2(100f, 96f),
                h1Pos: new Vector2(100f, 104f),
                d1Pos: new Vector2(104f, 104f),
                d2Pos: new Vector2(96f, 104f),
                d3Pos: new Vector2(96f, 96f),
                d4Pos: new Vector2(104f, 96f));
            var actors = BuildActors(boss, party);

            // 1. StockBreak (Icon 590) on MT via boss actor -> H2 gets mandatory IsPartyStack goal on MT (confirmed after 0.2s window).
            module.DispatchEventIcon(in boss, 590u, MtId, 50.0f);
            var allySink = new EncounterMechanicSink();
            var allyView1 = BuildView(module, boss, party, actors, 50.1f);
            module.Update(in allyView1);
            allySink.BeginFrame(allyView1.NowSec);
            module.Emit(in allyView1, allySink);
            Assert.True(allySink.HasGoal && allySink.GoalIsMandatory);
            Assert.Equal(MtId, allySink.Goal.TargetEntityId);
            Assert.True(allySink.HasPartyStackSubmission, "StockBreak 8-man stack must submit IsPartyStack = true.");

            var allyView2 = BuildView(module, boss, party, actors, 50.35f);
            module.Update(in allyView2);
            allySink.BeginFrame(allyView2.NowSec);
            module.Emit(in allyView2, allySink);
            Assert.True(allySink.Goal.IsPartyStack, "StockBreak 8-man stack must confirm Goal.IsPartyStack = true after confirmation window.");

            // 2. StockBreak on local player (SelfId) -> must NOT emit self-stack goal.
            module.DispatchEventIcon(in boss, 590u, SelfId, 60.0f);
            var selfView = BuildView(module, boss, party, actors, 61.0f);
            var selfSink = RunEmit(module, in selfView);
            Assert.False(selfSink.HasGoal, "StockBreak target must not emit a self-stack goal.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P1_AlexandrianThunderII_DynamicSafeStartFromActualConesAndRoseTiles()
    {
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(100f, 105f),
                mtPos: new Vector2(100f, 95f),
                stPos: new Vector2(105f, 100f),
                h1Pos: new Vector2(95f, 100f),
                d1Pos: new Vector2(104f, 104f),
                d2Pos: new Vector2(96f, 104f),
                d3Pos: new Vector2(96f, 96f),
                d4Pos: new Vector2(104f, 96f));
            var actors = BuildActors(boss, party);

            // Activate rose tiles on BOTH inner & outer of old hardcoded tiles 2 (0x06/0x0E) and 7 (0x0B/0x13).
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00020001u, ObservedAtSec = 160f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x06, State = 0x00400100u, ObservedAtSec = 160f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0E, State = 0x00400100u, ObservedAtSec = 160f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0B, State = 0x00400100u, ObservedAtSec = 160f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x13, State = 0x00400100u, ObservedAtSec = 160f });

            // CW rotation + 3 actual cones directly hitting tile 2 (67.5 deg), 187.5 deg, -52.5 deg.
            const float deg = MathF.PI / 180f;
            float[] coneAngles = [67.5f * deg, -172.5f * deg, -52.5f * deg];
            module.DispatchEventIcon(in boss, 167u, BossId, 162.0f);
            foreach (var ang in coneAngles)
                module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43199u, RotationRad = ang, EndSec = 167.7f }, 162.1f);

            var view = BuildView(module, boss, party, actors, 163.0f);
            var sink = RunEmit(module, in view);
            Assert.True(sink.HasGoal);
            var startPos = sink.Goal.TargetPosition;
            var startAngle = MechanicsMath.FacingBetween(Center, startPos);

            // Must be clear of all 3 actual cones (> 22.5 deg) AND not on rose tiles 2 or 7.
            foreach (var ang in coneAngles)
            {
                var diff = startAngle - ang;
                while (diff > MathF.PI) diff -= MathF.Tau;
                while (diff < -MathF.PI) diff += MathF.Tau;
                Assert.True(MathF.Abs(diff) > 22.5f * deg, $"Dynamic Thunder II start {startPos} must avoid actual cone angle {ang:F2}.");
            }
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (sink.HazardMeta[i].ActionId == 43194u)
                    Assert.True(sink.Hazards[i].SignedDistance(startPos) >= -0.05f, "Dynamic Thunder II start must not stand on an active rose tile.");
            }
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2P1P2_ThunderIIISpreadRoseAvoidance_TowerSoakerBounds_OwnedIds_AndSimpleAoeDurations()
    {
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var ecs = Assert.IsAssignableFrom<EcsEncounterModule>(module);
            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(105f, 95f),
                mtPos: new Vector2(100f, 94f),
                stPos: new Vector2(100f, 106f),
                h1Pos: new Vector2(94f, 100f),
                d1Pos: new Vector2(105f, 105f),
                d2Pos: new Vector2(95f, 105f),
                d3Pos: new Vector2(95f, 95f),
                d4Pos: new Vector2(106f, 100f));
            var actors = BuildActors(boss, party);

            // 1. All 5 SimpleAoe calls have explicit CN Lumina defaultDurationSec
            var durs = new Dictionary<uint, float>();
            foreach (var a in ecs.Blueprint.Actions)
                durs[a.ActionId] = a.DefaultDurationSec;
            Assert.Equal(6.7f, durs[43216u], precision: 2);
            Assert.Equal(7.5f, durs[43238u], precision: 2);
            Assert.Equal(6.0f, durs[43184u], precision: 2);
            Assert.Equal(6.0f, durs[43185u], precision: 2);
            Assert.Equal(7.7f, durs[43234u], precision: 2);

            // 2. Owned IDs include 43189, 43167, 43190, Icon 596
            var regView = BuildView(module, boss, party, actors, 1f);
            var regSink = RunEmit(module, in regView);
            Assert.True(regSink.ContainsOwnedActionId(43189u));
            Assert.True(regSink.ContainsOwnedActionId(43167u));
            Assert.True(regSink.ContainsOwnedActionId(43190u));
            Assert.True(regSink.EngineOwnedHeadmarkerIds.Contains(596u));

            // 3. Thunder III spread (Icon 596 + 43236) avoids active rose tiles
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x01, State = 0x00020001u, ObservedAtSec = 240f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x04, State = 0x00400100u, ObservedAtSec = 240f }); // Inner tile 0
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0C, State = 0x00400100u, ObservedAtSec = 240f }); // Outer tile 0
            module.DispatchEventIcon(in boss, 596u, SelfId, 242f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43236u, TargetEntityId = SelfId, EndSec = 247f }, 242.1f);
            var t3View = BuildView(module, boss, party, actors, 243f);
            var t3Sink = RunEmit(module, in t3View);
            Assert.True(t3Sink.HasGoal && t3Sink.GoalIsMandatory);
            for (var i = 0; i < t3Sink.Hazards.Length; i++)
            {
                if (t3Sink.HazardMeta[i].ActionId == 43194u)
                    Assert.True(t3Sink.Hazards[i].SignedDistance(t3Sink.Goal.TargetPosition) >= -0.05f, "Thunder III spread anchor must stay off active rose tiles.");
            }

            // 4. Emblazon (72500) & DonutSectorTowers (72550) enforce MinSoakers=1, MaxSoakers=1
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x0A, State = 0x00400100u, ObservedAtSec = 241f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x15, State = 0x00020001u, ObservedAtSec = 250f });
            module.DispatchMapEffect(new MapEffectEvent { Index = 0x17, State = 0x00020001u, ObservedAtSec = 250f });
            module.DispatchEventIcon(in boss, 592u, SelfId, 251f);
            var embView = BuildView(module, boss, party, actors, 252f);
            var embSink = RunEmit(module, in embView);
            Assert.True(embSink.SlotAssignments.Length >= 1);
            Assert.Equal(72500u, embSink.SlotAssignments[0].RuleId);
            Assert.Equal(1, embSink.SlotAssignments[0].Slots[0].MinSoakers);
            Assert.Equal(1, embSink.SlotAssignments[0].Slots[0].MaxSoakers);

            var donutView = BuildView(module, boss, party, actors, 252f, selfIdx: 4);
            var donutSink = RunEmit(module, in donutView);
            Assert.True(donutSink.SlotAssignments.Length >= 1);
            Assert.Equal(72550u, donutSink.SlotAssignments[0].RuleId);
            Assert.Equal(1, donutSink.SlotAssignments[0].Slots[0].MinSoakers);
            Assert.Equal(1, donutSink.SlotAssignments[0].Slots[0].MaxSoakers);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Wave2Strategies_Ex72StrategiesAndWaymarks_ValidSchema_AndRuntimeOptions()
    {
        using var loaded = LoadEx72Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var (stratDoc, wmDoc) = AttachEx72Strategies(module);

            Assert.Equal("ex72", stratDoc.DutyKey);
            Assert.Equal(1031u, wmDoc.MapId);
            Assert.Equal(3, stratDoc.Strategies.Count);
            Assert.Equal(3, wmDoc.Presets.Count);

            foreach (var p in stratDoc.Strategies)
            {
                Assert.Equal(8, p.RolePriorityOrder.Count);
                Assert.Equal(8, p.RolePriorityOrder.Distinct().Count());
                var preset = wmDoc.Presets.First(w => string.Equals(w.StrategyId, p.StrategyId, StringComparison.OrdinalIgnoreCase));
                Assert.Equal(1031u, preset.MapId);
                foreach (var cue in p.Choreography)
                {
                    foreach (var assign in cue.Assignments)
                    {
                        if (assign.Anchor is not null && string.Equals(assign.Anchor.Frame, "Waymark", StringComparison.OrdinalIgnoreCase))
                            Assert.True(preset.Marks.ContainsKey(assign.Anchor.Waymark!), $"Missing waymark {assign.Anchor.Waymark} in preset {p.StrategyId}.");
                    }
                }
            }

            var boss = CreateBoss();
            var party = BuildIssue333Party(
                selfPos: new Vector2(105f, 100f),
                mtPos: new Vector2(95f, 95f),
                stPos: new Vector2(105f, 95f),
                h1Pos: new Vector2(95f, 105f),
                d1Pos: new Vector2(94f, 100f),
                d2Pos: new Vector2(106f, 102f),
                d3Pos: new Vector2(94f, 98f),
                d4Pos: new Vector2(106f, 98f));
            var actors = BuildActors(boss, party);

            // BlessedBarricade towers: default (support_west) vs cn_moogle (g1_west)
            var ecs = Assert.IsAssignableFrom<EcsEncounterModule>(module);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43068u, LocationXZ = new Vector2(92f, 100f), EndSec = 110f }, 104f);
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43068u, LocationXZ = new Vector2(108f, 100f), EndSec = 110f }, 104f);

            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });
            var defView = BuildView(module, boss, party, actors, 105f);
            var defSink = RunEmit(module, in defView);
            Assert.Equal(PartyGroupHelper.SupportsMask, defSink.SlotAssignments[0].Slots[0].AllowedPositions);

            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var cnView = BuildView(module, boss, party, actors, 105f);
            var cnSink = RunEmit(module, in cnView);
            Assert.Equal(ChoreographyParsing.Group1Mask, cnSink.SlotAssignments[0].Slots[0].AllowedPositions);

            // Banish II partner pairs: default (SupportMelee: H2+D4) vs cn_moogle (ClockAdjacent: H2+D2)
            module.DispatchEventIcon(in boss, 93u, D1Id, 130f);
            module.DispatchEventIcon(in boss, 93u, D2Id, 130f);
            module.DispatchEventIcon(in boss, 93u, D3Id, 130f);
            module.DispatchEventIcon(in boss, 93u, D4Id, 130f);

            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "default" });
            var b2DefView = BuildView(module, boss, party, actors, 131f);
            var b2DefSink = RunEmit(module, in b2DefView);
            var b2DefRule = b2DefSink.SlotAssignments[0];
            Assert.Equal(43218u, b2DefRule.RuleId);
            Assert.Equal(PartyPositionMask.H2 | PartyPositionMask.D4, b2DefRule.Slots[3].AllowedPositions);

            ecs.ApplyStrategy(new DutyStrategySelection { StrategyId = "cn_moogle" });
            var b2CnView = BuildView(module, boss, party, actors, 131f);
            var b2CnSink = RunEmit(module, in b2CnView);
            var b2CnRule = b2CnSink.SlotAssignments[0];
            Assert.Equal(PartyPositionMask.H2 | PartyPositionMask.D2, b2CnRule.Slots[1].AllowedPositions);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
