using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// T1300（护锁刃龙狩猎战 t06arkveld）与姐妹极神（ex_mh）真实日志坐标复现回归测试：
/// 覆盖 Incident #3 旋转激光扫射（501/45048/43875）、Incident #4/#5 扫场直线（43880/43881/43882）、
/// Incident #6/#7 三段冲锋与分波同心环（43841–43847）、Incident #8 职能过滤双塔与内缩踩塔余量（43853/43854/43856），
/// 以及姐妹本 ex_mh ClamorousChase OnEventIcon targetEntityId 归属修复。
/// </summary>
public sealed class T06ArkveldMechanicsReplayTests
{
    private const ulong BossId = 1073759985UL;
    private const uint OidBoss = 0x48E2u;
    private const ulong MtId = 268572582UL;
    private const ulong SelfStId = 268637223UL;
    private const ulong H1Id = 268621898UL;
    private const ulong H2Id = 268695362UL;
    private const ulong D1Id = 268710393UL;
    private const ulong D2Id = 268607326UL;
    private const ulong D3Id = 268568797UL;
    private const ulong D4Id = 268657676UL;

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

    private static EncounterScriptLoadResult LoadScript(string dutyKey, string fileName, out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_{dutyKey}_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", dutyKey, "scripts", fileName);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"{dutyKey} script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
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

    private static EncounterActor MakeActor(ulong id, uint dataId, Vector2 pos, float facingRad = 0f) =>
        new()
        {
            EntityId = id,
            DataId = dataId,
            IsHostile = true,
            PositionYalms = new Vector3(pos.X, 0f, pos.Y),
            FacingRad = facingRad
        };

    private static EncounterActor[] BuildGnbStParty(
        Vector2 selfStPos,
        Vector2 mtPos,
        Vector2 h1Pos,
        Vector2 h2Pos,
        Vector2 d1Pos,
        Vector2 d2Pos,
        Vector2 d3Pos,
        Vector2 d4Pos) =>
    [
        new EncounterActor { EntityId = MtId, PartySlot = 0, PartyPosition = PartyPosition.MT, Role = JobRole.Tank, PositionYalms = new Vector3(mtPos.X, 0f, mtPos.Y) },
        new EncounterActor { EntityId = SelfStId, PartySlot = 1, PartyPosition = PartyPosition.ST, Role = JobRole.Tank, IsLocalPlayer = true, PositionYalms = new Vector3(selfStPos.X, 0f, selfStPos.Y) },
        new EncounterActor { EntityId = H1Id, PartySlot = 2, PartyPosition = PartyPosition.H1, Role = JobRole.Healer, PositionYalms = new Vector3(h1Pos.X, 0f, h1Pos.Y) },
        new EncounterActor { EntityId = H2Id, PartySlot = 3, PartyPosition = PartyPosition.H2, Role = JobRole.Healer, PositionYalms = new Vector3(h2Pos.X, 0f, h2Pos.Y) },
        new EncounterActor { EntityId = D1Id, PartySlot = 4, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d1Pos.X, 0f, d1Pos.Y) },
        new EncounterActor { EntityId = D2Id, PartySlot = 5, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps, PositionYalms = new Vector3(d2Pos.X, 0f, d2Pos.Y) },
        new EncounterActor { EntityId = D3Id, PartySlot = 6, PartyPosition = PartyPosition.D3, Role = JobRole.RangedDps, PositionYalms = new Vector3(d3Pos.X, 0f, d3Pos.Y) },
        new EncounterActor { EntityId = D4Id, PartySlot = 7, PartyPosition = PartyPosition.D4, Role = JobRole.MagicDps, PositionYalms = new Vector3(d4Pos.X, 0f, d4Pos.Y) }
    ];

    private static SlotMemberState[] BuildSlotMembersForSt(EncounterActor[] party)
    {
        var members = new SlotMemberState[party.Length];
        // 将本机玩家（slot 1 ST）置于索引 0，与 CombatObjectiveBuilder.FillSlotMembers 对齐。
        var self = party[1];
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
        var write = 1;
        for (var i = 0; i < party.Length; i++)
        {
            if (i == 1)
                continue;
            var p = party[i];
            members[write++] = new SlotMemberState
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

    private static EncounterMechanicSink StepAndEmit(
        EncounterModule module,
        in EncounterActor boss,
        EncounterActor[] party,
        int selfSlot,
        float nowSec)
    {
        var view = new EncounterWorldView
        {
            NowSec = nowSec,
            Player = party[selfSlot],
            PlayerSlot = selfSlot,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = party,
            Actors = [boss, .. party],
            Arena = module.CurrentBounds,
            RunState = module.RunState
        };
        module.Update(in view);
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec);
        module.Emit(in view, sink);
        return sink;
    }

    [Fact]
    public void Incident3_RotatingLaserSweep_MovesPlayerBehindBeamAndAvoidsAllFourLethalTicks()
    {
        // 复现 20261229_165307_T1300_GNB_0001.jsonl Incident #3（216.059s..226.829s）：
        // Headmarker 501 + 45048(rot=0.718) -> 19 跳无读条 43875 顺时针扫射，玩家在 (100.232, 89.016)。
        using var loaded = LoadScript("t06arkveld", "T06arkveldEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeActor(BossId, OidBoss, new Vector2(99.992f, 79.973f));
            var helper = MakeActor(1073760010UL, 9020u, new Vector2(100f, 80f), facingRad: 0.718f);
            var playerPos = new Vector2(100.232f, 89.016f);
            var party = BuildGnbStParty(
                selfStPos: playerPos,
                mtPos: new Vector2(108.5f, 83.2f),
                h1Pos: new Vector2(109.1f, 82.4f),
                h2Pos: new Vector2(108.0f, 84.5f),
                d1Pos: new Vector2(109.8f, 83.8f),
                d2Pos: new Vector2(107.9f, 81.9f),
                d3Pos: new Vector2(110.1f, 84.9f),
                d4Pos: new Vector2(108.7f, 84.0f));

            module.DispatchEventIcon(in boss, 501u, BossId, 216.059f);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 45046u,
                HasLocation = true,
                LocationXZ = new Vector2(99.992f, 79.973f),
                RotationRad = 0.718f,
                StartSec = 216.071f,
                EndSec = 224.047f
            }, 216.071f);
            module.DispatchCastStarted(in helper, new ActorCastInfo
            {
                ActionId = 45048u,
                HasLocation = true,
                LocationXZ = new Vector2(99.992f, 79.973f),
                RotationRad = 0.718f,
                StartSec = 216.139f,
                EndSec = 224.080f
            }, 216.139f);

            var sinkEarly = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 221.0f);
            var ownedActions = sinkEarly.EngineOwnedActionIds.ToArray();
            var ownedIcons = sinkEarly.EngineOwnedHeadmarkerIds.ToArray();
            Assert.Contains(45046u, ownedActions);
            Assert.Contains(45048u, ownedActions);
            Assert.Contains(43875u, ownedActions);
            Assert.Contains(501u, ownedIcons);
            Assert.Contains(502u, ownedIcons);
            Assert.Contains(101u, ownedIcons);
            Assert.True(sinkEarly.Hazards.Length >= 5, "Laser component must emit initial beam plus active sweep lookahead.");

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var player = SolverPlayerState.Standing(playerPos, moveSpeedYalmsPerSec: 6f);
            var cfg = SolverConfig.Default;
            var resEarly = solver.Solve(
                ws, in domain, sinkEarly.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in player, nowSec: 221.0f, in cfg, sinkEarly.FutureHazards);

            Assert.NotEqual(SolveTier.Unavoidable, resEarly.Tier);
            Assert.NotEqual(SolveTier.L0Stay, resEarly.Tier);

            // 校验求解目标点同时避开实战致死的 4 跳 43875 激光（rot = 0.337, 0.240, 0.133, 0.035）。
            float[] lethalRots = [0.337f, 0.240f, 0.133f, 0.035f];
            foreach (var rot in lethalRots)
            {
                var lethalBeam = HazardPrimitive.CreateRect(
                    new Vector2(100f, 80f), rot, 60f, 3f, 0f, 225.0f, 227.0f, HazardCertainty.DeterministicStatic);
                Assert.True(
                    lethalBeam.SignedDistance(resEarly.TargetPoint) > 0f,
                    $"Planned point {resEarly.TargetPoint} must be outside lethal 43875 beam (rot={rot}).");
            }

            // 推进至 45048 结束 + 前两跳无读条 43875（224.582s rot=0.532, 225.012s rot=0.435），验证扫射期持续输出危险：
            // 1) 已在 221s 提前躲至光束后方的 resEarly.TargetPoint 在 225.05s 依然完全安全；
            // 2) 仍在扫射前方且距 k=1 尚有 0.85s 逃生余量的 (100, 92) 能主动逃离而不退化为 L0Stay/Unavoidable。
            module.DispatchEventCast(in helper, new ActorCastInfo { ActionId = 45048u, RotationRad = 0.718f }, 224.080f);
            module.DispatchCastFinished(in helper, new ActorCastInfo { ActionId = 45048u, RotationRad = 0.718f }, 224.092f);
            module.DispatchEventCast(in helper, new ActorCastInfo { ActionId = 43875u, RotationRad = 0.532f }, 224.582f);
            module.DispatchEventCast(in helper, new ActorCastInfo { ActionId = 43875u, RotationRad = 0.435f }, 225.012f);

            var sinkMid = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 225.05f);
            Assert.Contains(sinkMid.HazardMeta.ToArray(), m => m.ActionId == 43875u);
            Assert.All(sinkMid.Hazards.ToArray(), h => Assert.True(
                h.SignedDistance(resEarly.TargetPoint) > 0f,
                $"Early escape spot {resEarly.TargetPoint} must stay clear during active 43875 sweep."));

            var midEscapablePlayer = SolverPlayerState.Standing(new Vector2(100f, 92f), moveSpeedYalmsPerSec: 6f);
            var resMid = solver.Solve(
                ws, in domain, sinkMid.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in midEscapablePlayer, nowSec: 225.05f, in cfg, sinkMid.FutureHazards);
            Assert.NotEqual(SolveTier.L0Stay, resMid.Tier);
            Assert.NotEqual(SolveTier.Unavoidable, resMid.Tier);
            Assert.All(sinkMid.Hazards.ToArray(), h => Assert.True(
                h.SignedDistance(resMid.TargetPoint) >= -0.05f,
                $"Mid-sweep escape target {resMid.TargetPoint} must be clear of active 43875 sweep steps."));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Incidents4And5_Curtain2CenterAndSweepingLines_AnchorsAtCastPosAndPredictsAheadOfShortCasts()
    {
        // 复现 Incident #4（286.740s 43880 castPos=(99.992,119.982) vs actorPos=(100,100)，玩家在 (97.622,109.071)）
        // 与 Incident #5（301.246s MapEffect 524292 折返 -> 307.015s 0.7s 短读条 43881，玩家在 (108.582,113.163)）。
        using var loaded = LoadScript("t06arkveld", "T06arkveldEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeActor(BossId, OidBoss, new Vector2(99.992f, 119.982f), facingRad: 3.141f);
            var helperCenter = MakeActor(1073760010UL, 9020u, new Vector2(100f, 100f), facingRad: -3.141f);
            var playerPos4 = new Vector2(97.622f, 109.071f);
            var party = BuildGnbStParty(
                selfStPos: playerPos4,
                mtPos: new Vector2(93.5f, 108f),
                h1Pos: new Vector2(92.0f, 105f),
                h2Pos: new Vector2(105.5f, 105f),
                d1Pos: new Vector2(94.1f, 110f),
                d2Pos: new Vector2(106.1f, 108f),
                d3Pos: new Vector2(91.5f, 102f),
                d4Pos: new Vector2(106.0f, 103f));

            module.DispatchCastStarted(in helperCenter, new ActorCastInfo
            {
                ActionId = 43880u,
                HasLocation = true,
                LocationXZ = new Vector2(99.992f, 119.982f),
                RotationRad = -3.141f,
                StartSec = 286.740f,
                EndSec = 289.940f // 故意喂名义 castTotalMs=3200，验证不提前 300ms 过期
            }, 286.740f);

            // 在 290.20s（超过 289.94s 名义终点但早于 290.228s 真实 ActionEffect），43880 仍须覆盖 (97.622, 109.071)。
            var sink4 = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 290.20f);
            var rect43880 = Assert.Single(sink4.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);
            Assert.True(rect43880.Origin.Y > 115f, $"43880 must anchor at castPos Z~119.98, got {rect43880.Origin}.");
            Assert.True(rect43880.SignedDistance(playerPos4) < 0f, "Player at (97.622, 109.071) must be inside 43880 rect.");

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var cfg = SolverConfig.Default;
            var p4 = SolverPlayerState.Standing(playerPos4, 6f);
            var res4 = solver.Solve(ws, in domain, sink4.Hazards, GoalSpec.None(), in p4, nowSec: 288.6f, in cfg);
            Assert.True(rect43880.SignedDistance(res4.TargetPoint) >= 0f, $"Solver target {res4.TargetPoint} must exit 43880 center lane.");

            // 推进到 43880 结算、301.246s MapEffect 524292 折返、301.289s 43882 折返波、304.384s ±14 波结算。
            module.DispatchEventCast(in helperCenter, new ActorCastInfo { ActionId = 43880u, RotationRad = -3.141f }, 290.228f);
            module.DispatchCastFinished(in helperCenter, new ActorCastInfo { ActionId = 43880u, RotationRad = -3.141f }, 290.240f);

            var bounceFx = new MapEffectEvent { Index = 2, State = 524292u, ObservedAtSec = 301.246f };
            module.DispatchMapEffect(in bounceFx);

            var helperEast = MakeActor(1073760010UL, 9020u, new Vector2(114f, 100f), facingRad: -3.141f);
            var helperWest = MakeActor(1073760009UL, 9020u, new Vector2(86f, 100f), facingRad: -3.141f);
            module.DispatchCastStarted(in helperEast, new ActorCastInfo
            {
                ActionId = 43881u, HasLocation = true, LocationXZ = new Vector2(114f, 119.982f),
                RotationRad = -3.141f, StartSec = 304.384f, EndSec = 305.084f
            }, 304.384f);
            module.DispatchCastStarted(in helperWest, new ActorCastInfo
            {
                ActionId = 43881u, HasLocation = true, LocationXZ = new Vector2(85.985f, 119.982f),
                RotationRad = -3.141f, StartSec = 304.384f, EndSec = 305.084f
            }, 304.384f);
            module.DispatchEventCast(in helperEast, new ActorCastInfo { ActionId = 43881u, RotationRad = -3.141f }, 305.360f);
            module.DispatchEventCast(in helperWest, new ActorCastInfo { ActionId = 43881u, RotationRad = -3.141f }, 305.360f);

            // 306.5s：在 307.015s 真实 0.7s 短读条开始前 0.5s，前瞻波必须已提前覆盖 X=110 车道上的 (108.582, 113.163)！
            var playerPos5 = new Vector2(108.582f, 113.163f);
            party[1] = party[1] with { PositionYalms = new Vector3(playerPos5.X, 0f, playerPos5.Y) };
            var sinkPre5 = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 306.5f);
            Assert.Contains(sinkPre5.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.SignedDistance(playerPos5) < 0f);

            // 307.015s 真实 43881 开始，校验 307.98s（临近 307.995s 真实命中，超过 700ms 名义读条）仍保持活跃且锚定在 castPos Z=119.982。
            var helper5 = MakeActor(1073760010UL, 9020u, new Vector2(110f, 100f), facingRad: -3.141f);
            module.DispatchCastStarted(in helper5, new ActorCastInfo
            {
                ActionId = 43881u, HasLocation = true, LocationXZ = new Vector2(110.002f, 119.982f),
                RotationRad = -3.141f, StartSec = 307.015f, EndSec = 307.715f
            }, 307.015f);

            var sink5 = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 307.98f);
            Assert.Contains(sink5.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.Origin.Y > 115f && h.SignedDistance(playerPos5) < 0f);
            var p5 = SolverPlayerState.Standing(playerPos5, 6f);
            var res5 = solver.Solve(ws, in domain, sink5.Hazards, GoalSpec.None(), in p5, nowSec: 307.1f, in cfg);
            Assert.All(sink5.Hazards.ToArray(), h => Assert.True(h.SignedDistance(res5.TargetPoint) >= -0.05f));
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Incidents6And7_TripleChargeRushAndStagedConcentricRings_AvoidsCharge3AndRetainsDetonatingRings()
    {
        // 复现 Incident #6（319.821s..329.953s 三段冲锋 + 12 同心环）与 Incident #7（333.345s 43847+43845 双重命中）。
        using var loaded = LoadScript("t06arkveld", "T06arkveldEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeActor(BossId, OidBoss, new Vector2(99.992f, 79.973f));
            var safeNorthPocket = new Vector2(107.66f, 83.43f);
            var party = BuildGnbStParty(
                selfStPos: safeNorthPocket,
                mtPos: new Vector2(107.2f, 83.0f),
                h1Pos: new Vector2(108.1f, 83.8f),
                h2Pos: new Vector2(106.5f, 84.1f),
                d1Pos: new Vector2(109.0f, 84.5f),
                d2Pos: new Vector2(107.8f, 82.8f),
                d3Pos: new Vector2(110.2f, 85.0f),
                d4Pos: new Vector2(108.4f, 83.2f));

            // Leg 1 (319.821s): (100,80) -> (100,114)
            var hRush1 = MakeActor(1073760008UL, 9020u, new Vector2(100f, 80f));
            module.DispatchCastStarted(in hRush1, new ActorCastInfo
            {
                ActionId = 43841u, HasLocation = true, LocationXZ = new Vector2(99.992f, 113.97f), StartSec = 319.821f, EndSec = 322.297f
            }, 319.821f);
            module.DispatchCastStarted(in boss, new ActorCastInfo
            {
                ActionId = 43842u, HasLocation = true, LocationXZ = new Vector2(99.992f, 113.97f), StartSec = 319.821f, EndSec = 325.797f
            }, 319.821f);
            DispatchConcentricSet(module, 1073760006UL, 1073760005UL, 1073760004UL, 1073760003UL, new Vector2(99.992f, 113.97f), 319.821f);

            // Leg 2 (321.867s): (100,114) -> (88,92)
            var hRush2 = MakeActor(1073760002UL, 9020u, new Vector2(100f, 114f));
            module.DispatchCastStarted(in hRush2, new ActorCastInfo
            {
                ActionId = 43841u, HasLocation = true, LocationXZ = new Vector2(87.999f, 91.997f), StartSec = 321.867f, EndSec = 324.342f
            }, 321.867f);
            DispatchConcentricSet(module, 1073760000UL, 1073759999UL, 1073759998UL, 1073759997UL, new Vector2(87.999f, 91.997f), 321.867f);

            // Leg 3 (323.862s): (88,92) -> (112,92)
            var hRush3 = MakeActor(1073760008UL, 9020u, new Vector2(88f, 92f));
            module.DispatchCastStarted(in hRush3, new ActorCastInfo
            {
                ActionId = 43841u, HasLocation = true, LocationXZ = new Vector2(111.986f, 91.997f), StartSec = 323.862f, EndSec = 326.341f
            }, 323.862f);
            DispatchConcentricSet(module, 1073759995UL, 1073759994UL, 1073759993UL, 1073759992UL, new Vector2(111.986f, 91.997f), 323.862f);

            // Leg 1 冲锋、Leg 1 首环与 Leg 2 冲锋依次结算（325.785s / 327.294s / 327.912s）。
            var leg1Ring1 = MakeActor(1073760006UL, 9020u, new Vector2(100f, 114f));
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43842u }, 325.785f);
            module.DispatchEventCast(in leg1Ring1, new ActorCastInfo { ActionId = 43844u }, 327.294f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43843u }, 327.912f);

            // Incident #6 验证（t=328.6s）：Leg 3 冲锋必须是活跃 Rect，且同心环分波（不把 11 个未来环全塞进 SubmitHazard）。
            var sink6 = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 328.6f);
            Assert.Contains(sink6.HazardMeta.ToArray(), m => m.ActionId == 43843u);
            Assert.Contains(sink6.Hazards.ToArray(), h => h.Kind == HazardKind.Rect && h.SignedDistance(new Vector2(98.48f, 93.81f)) < 0f);
            Assert.True(sink6.Hazards.Length <= 5, $"Staged rings + Charge 3 should stay compact, got {sink6.Hazards.Length} active hazards.");
            Assert.True(sink6.FutureHazards.Length >= 2, "Subsequent concentric ring waves should be emitted to FutureHazards.");

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var cfg = SolverConfig.Default;
            var p6 = SolverPlayerState.Standing(safeNorthPocket, 6f);
            var res6 = solver.Solve(
                ws, in domain, sink6.Hazards, HardConstraintBuffer.Empty, CombatValueField.None,
                in p6, nowSec: 328.6f, in cfg, sink6.FutureHazards);
            var charge3Rect = Assert.Single(sink6.Hazards.ToArray(), h => h.Kind == HazardKind.Rect);
            Assert.True(charge3Rect.SignedDistance(res6.TargetPoint) >= 0f, $"Solver must not run into Charge 3: target={res6.TargetPoint}.");

            // 推进至 333.25s（Incident #7：名义 castTotalMs 已过，但真实 333.345s ActionEffect 尚未抵达）。
            var leg2Ring1 = MakeActor(1073760000UL, 9020u, new Vector2(88f, 92f));
            var leg1Ring2 = MakeActor(1073760005UL, 9020u, new Vector2(100f, 114f));
            var leg1Ring3 = MakeActor(1073760004UL, 9020u, new Vector2(100f, 114f));
            var leg3Ring1 = MakeActor(1073759995UL, 9020u, new Vector2(112f, 92f));
            var leg2Ring2 = MakeActor(1073759999UL, 9020u, new Vector2(88f, 92f));
            module.DispatchEventCast(in leg2Ring1, new ActorCastInfo { ActionId = 43844u }, 329.347f);
            module.DispatchEventCast(in leg1Ring2, new ActorCastInfo { ActionId = 43845u }, 329.347f);
            module.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 43843u }, 329.953f);
            module.DispatchEventCast(in leg1Ring3, new ActorCastInfo { ActionId = 43846u }, 331.295f);
            module.DispatchEventCast(in leg3Ring1, new ActorCastInfo { ActionId = 43844u }, 331.317f);
            module.DispatchEventCast(in leg2Ring2, new ActorCastInfo { ActionId = 43845u }, 331.317f);

            var hitPos7 = new Vector2(99.04f, 88.27f);
            party[1] = party[1] with { PositionYalms = new Vector3(hitPos7.X, 0f, hitPos7.Y) };
            var sink7 = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 333.25f);
            var activeAt7 = sink7.Hazards.ToArray();
            var metaAt7 = sink7.HazardMeta.ToArray();
            Assert.Contains(metaAt7, m => m.ActionId == 43847u);
            Assert.Contains(metaAt7, m => m.ActionId == 43845u);
            Assert.Contains(activeAt7, h => h.Kind == HazardKind.Donut && h.SignedDistance(hitPos7) < 0f);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Incident8_DualTowersRoleFilteredWithPuddleGating_GnbTankTargetsOnlyTankTowerWithInnerMargin()
    {
        // 复现 Incident #8（384.053s..397.004s）：
        // 2x 43854 坦克塔（r=4）+ 4x 43853 职能塔（r=2）+ 43856 诱导水圈，GNB(ST) 站在距塔心 3.998y 处。
        using var loaded = LoadScript("t06arkveld", "T06arkveldEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeActor(BossId, OidBoss, new Vector2(99.992f, 99.992f));
            var razorEdgePos = new Vector2(98.739f, 92.329f); // d = 3.998y from tank tower (101.976, 89.982)
            var party = BuildGnbStParty(
                selfStPos: razorEdgePos,
                mtPos: new Vector2(96.5f, 111.0f),
                h1Pos: new Vector2(107.8f, 107.5f),
                h2Pos: new Vector2(109.5f, 98.2f),
                d1Pos: new Vector2(90.2f, 92.1f),
                d2Pos: new Vector2(88.3f, 103.8f),
                d3Pos: new Vector2(100.0f, 102.0f),
                d4Pos: new Vector2(101.0f, 95.0f));

            // 384.053s 刷出 2 座坦克塔（43854）与 4 座非坦塔（43853）。
            (ulong id, uint aid, Vector2 pos)[] towers =
            [
                (1073760009UL, 43854u, new Vector2(95.995f, 111.986f)),
                (1073760010UL, 43854u, new Vector2(101.976f, 89.982f)),
                (1073760007UL, 43853u, new Vector2(107.988f, 107.988f)),
                (1073760008UL, 43853u, new Vector2(109.972f, 97.978f)),
                (1073760005UL, 43853u, new Vector2(89.982f, 91.997f)),
                (1073760006UL, 43853u, new Vector2(87.999f, 103.990f))
            ];
            foreach (var (id, aid, pos) in towers)
            {
                var actor = MakeActor(id, 9020u, pos);
                module.DispatchCastStarted(in actor, new ActorCastInfo
                {
                    ActionId = aid, HasLocation = true, LocationXZ = pos, StartSec = 384.053f, EndSec = 397.028f
                }, 384.053f);
            }

            // 0. Pre-Wave 1 (385.0s, +0.95s after towers spawn): soaking must ALREADY be blocked so players do not rush towers early,
            //    and temporary bait fences must not pollute 43854 into RecentAvoidableHazardActionIds.
            var sinkPreBait = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 385.0f);
            Assert.Empty(sinkPreBait.SlotAssignments.ToArray());
            Assert.DoesNotContain(43854u, sinkPreBait.RecentAvoidableHazardActionIds.ToArray());
            Assert.Contains(sinkPreBait.HazardMeta.ToArray(), m => m.ActionId == 43856u);

            var solver = new HybridAvoidanceSolver();
            var ws = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(module.CurrentBounds.ToArenaBounds());
            var cfg = SolverConfig.Default;
            var prePlayer = SolverPlayerState.Standing(new Vector2(100.0f, 99.0f), 6f);
            var resPreBait = solver.Solve(ws, in domain, sinkPreBait.Hazards, HardConstraintBuffer.Empty, CombatValueField.None, in prePlayer, 385.0f, in cfg);
            Assert.NotEqual(SolveTier.Unavoidable, resPreBait.Tier);
            Assert.True(Vector2.Distance(resPreBait.TargetPoint, new Vector2(101.976f, 89.982f)) > 4.5f,
                $"Tank must not rush onto tank tower before Wave 1 puddle bait: target={resPreBait.TargetPoint}.");

            // 1. Wave 1 水圈（387.040s）开始时暂时屏蔽踩塔并输出 43856 危险圈。
            var puddle1 = MakeActor(1073760002UL, 9020u, new Vector2(96.208f, 99.504f));
            module.DispatchCastStarted(in puddle1, new ActorCastInfo
            {
                ActionId = 43856u, HasLocation = true, LocationXZ = new Vector2(96.208f, 99.504f), StartSec = 387.040f, EndSec = 391.022f
            }, 387.040f);
            var sinkBaiting = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 387.5f);
            Assert.Empty(sinkBaiting.SlotAssignments.ToArray());
            Assert.Contains(sinkBaiting.HazardMeta.ToArray(), m => m.ActionId == 43856u);

            // 2. Wave 2 水圈（390.142s）落定后恢复统一槽位分配，且绝不出现双塔组件 Goal/Slot 冲突。
            var puddle2 = MakeActor(1073760000UL, 9020u, new Vector2(102.556f, 88.518f));
            module.DispatchCastStarted(in puddle2, new ActorCastInfo
            {
                ActionId = 43856u, HasLocation = true, LocationXZ = new Vector2(102.556f, 88.518f), StartSec = 390.142f, EndSec = 394.116f
            }, 390.142f);
            module.DispatchEventCast(in puddle1, new ActorCastInfo { ActionId = 43856u }, 391.022f);
            module.DispatchEventCast(in puddle2, new ActorCastInfo { ActionId = 43856u }, 394.116f);

            var sinkSoak = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 394.563f);
            Assert.False(sinkSoak.HasGoal, "Unified tower component must use a single SlotAssignmentSpec without competing GoalHintSpec.");
            var spec = Assert.Single(sinkSoak.SlotAssignments.ToArray());
            Assert.Equal((byte)6, spec.SlotCount);
            Assert.True(spec.IsSingleSoakerTowerSet);

            // GNB (slot 1, Tank) 被禁止踩所有 43853 职能塔，仅允许踩 43854 坦克塔且带安全内缩余量（< 3.998y）。
            Assert.False(spec.Slots[0].ForbiddenPartyMask.Has(1));
            Assert.False(spec.Slots[1].ForbiddenPartyMask.Has(1));
            Assert.True(spec.Slots[1].CoreRadiusYalms < 3.95f, $"Tank tower core radius must enforce inner soak margin (<3.95y), got {spec.Slots[1].CoreRadiusYalms}.");
            for (var s = 2; s < 6; s++)
                Assert.True(spec.Slots[s].ForbiddenPartyMask.Has(1), $"Tank slot 1 must be forbidden from party tower slot {s}.");

            var slotSolver = new CombinatorialSlotSolver();
            var sr = slotSolver.Solve(in spec, DutyStrategyRuntime.Default, BuildSlotMembersForSt(party), 394.563f);
            Assert.True(sr.SelfSlotIndex is 0 or 1, $"GNB tank must only be assigned a 43854 tank tower, got slot {sr.SelfSlotIndex}.");
            Assert.Equal(1, sr.SelfSlotIndex);
            Assert.True(Vector2.Distance(sr.SelfAnchorXZ, new Vector2(101.976f, 89.982f)) < 0.05f);
            Assert.True(
                Vector2.Distance(razorEdgePos, sr.SelfAnchorXZ) > spec.Slots[1].CoreRadiusYalms,
                "Standing at d=3.998y razor edge must remain outside CoreRadiusYalms so solver steps firmly inside.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void ExMhClamorousChase_OnEventIcon_ResolvesTargetEntityIdWhenActorIsBoss()
    {
        // 回归验证姐妹本 ex_mh ClamorousChaseComponent.OnEventIcon（Symptom 1.13）：
        // 当 actor 为 Boss（PartySlot=-1）且 targetEntityId 为本机玩家时，仍能正确分配 1 号顺位点 (82.5, 100)（默认 diamond_cw 安全内缩半径 17.5y）。
        using var loaded = LoadScript("ex_mh", "ExMhEncounterScript.cs", out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var boss = MakeActor(BossId, OidBoss, new Vector2(100f, 100f));
            var party = BuildGnbStParty(
                selfStPos: new Vector2(100f, 105f),
                mtPos: new Vector2(100f, 95f),
                h1Pos: new Vector2(95f, 100f),
                h2Pos: new Vector2(105f, 100f),
                d1Pos: new Vector2(96f, 104f),
                d2Pos: new Vector2(104f, 104f),
                d3Pos: new Vector2(96f, 96f),
                d4Pos: new Vector2(104f, 96f));

            // AidClamorousChaseVisual1 = 43958u (CCW), Icon1 = 404u -> spot (82.5, 100) at default 17.5y diamond radius.
            module.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 43958u, StartSec = 10f, EndSec = 15f }, 10f);
            module.DispatchEventIcon(in boss, 404u, SelfStId, 10.5f);

            var sink = StepAndEmit(module, in boss, party, selfSlot: 1, nowSec: 11f);
            Assert.True(sink.HasGoal, "ClamorousChase must emit a goal when OnEventIcon carries targetEntityId on a boss-sourced event.");
            Assert.True(Vector2.Distance(sink.Goal.TargetPosition, new Vector2(82.5f, 100f)) < 0.1f, $"Expected CCW #1 spot (82.5, 100), got {sink.Goal.TargetPosition}.");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    private static void DispatchConcentricSet(
        EncounterModule module,
        ulong id1,
        ulong id2,
        ulong id3,
        ulong id4,
        Vector2 center,
        float startSec)
    {
        var a1 = MakeActor(id1, 9020u, center);
        var a2 = MakeActor(id2, 9020u, center);
        var a3 = MakeActor(id3, 9020u, center);
        var a4 = MakeActor(id4, 9020u, center);
        // 故意按名义 castTotalMs（7.2/9.2/11.2/13.2s）发事件，验证组件保活至真实 ActionEffect（+0.3s）不早退。
        module.DispatchCastStarted(in a1, new ActorCastInfo { ActionId = 43844u, HasLocation = true, LocationXZ = center, StartSec = startSec, EndSec = startSec + 7.2f }, startSec);
        module.DispatchCastStarted(in a2, new ActorCastInfo { ActionId = 43845u, HasLocation = true, LocationXZ = center, StartSec = startSec, EndSec = startSec + 9.2f }, startSec);
        module.DispatchCastStarted(in a3, new ActorCastInfo { ActionId = 43846u, HasLocation = true, LocationXZ = center, StartSec = startSec, EndSec = startSec + 11.2f }, startSec);
        module.DispatchCastStarted(in a4, new ActorCastInfo { ActionId = 43847u, HasLocation = true, LocationXZ = center, StartSec = startSec, EndSec = startSec + 13.2f }, startSec);
    }
}
