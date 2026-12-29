using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 究极神兵破坏作战（T1048 / t_w1d5_1048）、无脚本通用分摊与亲信讨伐战（T995/T1200）回归测试：
/// 覆盖 Issue #323 Fight #3 实测坐标（29019 突击加农炮 + 29014 集束雷射自身分摊向剧情辅助 NPC 集合）、
/// Aetheroplasm 撞球（最近未认领单球 + 0.5y 接触半径 + 29016 预期承伤 / 29017 失败告警）、
/// 头标 140/218/62 归属抑制、P1 29003 去重与 28999/29003/29021 衰减全屏降噪、以及 AutoHazardSensor 自身分摊聚拢。
/// </summary>
public sealed class TW1d51048EncounterScriptRegressionTests
{
    private const uint TerritoryT1048 = 1048u;
    private const uint TerritoryT995 = 995u;
    private const uint TerritoryT1200 = 1200u;

    private const uint UltimaP1DataId = 0x38FBu;
    private const uint UltimaP2DataId = 0x3900u;
    private const uint HelperDataId = 9020u;
    private const uint OrbDataId = 0x3902u;
    private const uint HydaelynDataId = 0x34EAu;
    private const uint ZoraalJaP2DataId = 0x42B4u;

    private const ulong LocalPlayerId = 269173517UL;
    private const ulong Npc1Id = 1073831793UL;
    private const ulong Npc2Id = 1073831792UL;
    private const ulong Npc3Id = 1073831791UL;
    private const ulong BossId = 1073832915UL;
    private const ulong HelperId = 1073832925UL;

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
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_t1048_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", dutyKey, "scripts", fileName);
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Script compile failed ({fileName}): {loaded.ErrorSummary}");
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
            // Ignore transient temp cleanup failures.
        }
    }

    private static IMemApiData CreateEmptyActionGeometryData() =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 })
            {
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static PlayerSnapshot MakeVprPlayer(Vector3 pos) =>
        new(LocalPlayerId, JobId.Viper, 50, pos, 0f, 3346u, 3346u, 10_000u, 10_000u, InCombat: true)
        {
            Role = JobRole.MeleeDps
        };

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role, bool isNpcBuddy) =>
        new(slot, id, job, 50, 3000u, 3000u, 10_000u, 10_000u, false)
        {
            Role = role,
            PositionYalms = pos,
            FacingRadians = 0f,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
            IsNpcBuddy = isNpcBuddy
        };

    private static EntitySnapshot MakeBoss(ulong id, uint dataId, Vector3 pos, float rot = 0f, uint? castActionId = null, long? castRemMs = null, long? castTotalMs = null, Vector3? castLoc = null, ulong? castTargetId = null) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 5f, rot, castActionId.HasValue, false, castActionId, castRemMs,
            true, true, false, true, 200_000u, 200_000u, 0u, 0u, Npc1Id)
        {
            IsBoss = true,
            CastTotalMs = castTotalMs,
            CastLocation = castLoc,
            CastRotation = rot,
            CastTargetObjectId = castTargetId
        };

    private static EntitySnapshot MakeAllyEntity(ulong id, Vector3 pos, JobRole role = JobRole.Healer) =>
        new(id, 0u, CombatEntityCategory.PartyMember, pos, 0.5f, 0f, false, false, null, null,
            true, false, false, true, 3000u, 3000u, 0u, 0u, 0UL)
        {
            Role = role
        };

    private static EntitySnapshot MakeOrb(ulong id, Vector3 pos, float facingRad = 1.0f) =>
        new(id, OrbDataId, CombatEntityCategory.Hostile, pos, 1f, facingRad, false, false, null, null,
            false, true, false, true, 100u, 100u, 0u, 0u, 0UL);

    [Fact]
    public void T1048P2_Fight3SelfStackWithAssaultCannon_MovesToDutySupportNpcsBeforeResolve()
    {
        using var loaded = LoadScript("t_w1d5_1048", "TW1d51048EncounterScript.cs", out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            // Exact Fight #3 t=143.00s..149.85s coordinates.
            var playerPos = new Vector2(-713.8f, 465.2f);
            var npc1Pos = new Vector3(-705.5f, -185.5f, 479.0f);
            var npc2Pos = new Vector3(-703.4f, -185.5f, 481.5f);
            var npc3Pos = new Vector3(-704.5f, -185.5f, 478.5f);
            var boss = MakeBoss(BossId, UltimaP2DataId, new Vector3(-710.2f, -185.7f, 472.8f));

            // 10 Assault Cannon (29019) emitters from Fight #3 t=143.00s (3.7s cast -> ends 146.70s).
            (ulong Id, float X, float Z, float Rot)[] cannons =
            [
                (1073833243UL, -718f, 480f, MathF.PI),
                (1073833241UL, -710f, 480f, MathF.PI),
                (1073833236UL, -690f, 480f, 0f),
                (1073833238UL, -698f, 480f, 0f),
                (1073833242UL, -714f, 480f, 0f),
                (1073833240UL, -706f, 480f, 0f),
                (1073833244UL, -722f, 480f, 0f),
                (1073833239UL, -702f, 480f, MathF.PI),
                (1073833237UL, -694f, 480f, MathF.PI),
                (1073833235UL, -686f, 480f, MathF.PI),
            ];

            var party = new[]
            {
                MakePartyMember(1, LocalPlayerId, new Vector3(playerPos.X, -185.5f, playerPos.Y), JobId.Viper, JobRole.MeleeDps, isNpcBuddy: false),
                MakePartyMember(2, Npc1Id, npc1Pos, JobId.Gladiator, JobRole.Tank, isNpcBuddy: true),
                MakePartyMember(3, Npc2Id, npc2Pos, JobId.Conjurer, JobRole.Healer, isNpcBuddy: true),
                MakePartyMember(4, Npc3Id, npc3Pos, JobId.Archer, JobRole.RangedDps, isNpcBuddy: true)
            };

            // Frame 1 (t=143.00s): 29019 Assault Cannon casts start.
            var startEvents = new List<CombatEvent>(10);
            ulong seq = 1;
            var entities1 = new List<EntitySnapshot> { boss };
            foreach (var c in cannons)
            {
                var pos = new Vector3(c.X, -185.7f, c.Z);
                entities1.Add(MakeBoss(c.Id, HelperDataId, pos, c.Rot, 29019u, 3700L, 3700L, pos));
                startEvents.Add(new CombatEvent(CombatEventKind.CastStarted, c.Id, 29019u, 143_000L, 1, seq++)
                {
                    EffectPositionYalms = pos
                });
            }
            var f1 = new CombatFrame
            {
                Header = new CombatFrameHeader(143_000L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(new Vector3(playerPos.X, -185.5f, playerPos.Y)),
                Party = party,
                Entities = entities1.ToArray(),
                Events = new CombatEventBatch(142_984L, 143_000L, new EventLoss(EventLossKind.Complete, null), startEvents.ToArray())
            };
            multi.SyncActiveBoss(in f1);
            var mod = multi.ActiveBossModule!;
            var w1 = tracker.ProcessFrame(in f1, mod);
            sink.BeginFrame(w1.NowSec);
            mod.Update(in w1);
            mod.Emit(in w1, sink);
            Assert.Equal(10, sink.Hazards.Length);

            // Frame 2 (t=144.80s): 29014 Laser Focus self-stack starts (4.7s cast -> ends 149.85s).
            var helperPos = new Vector3(-704f, -185.7f, 460f);
            var stackHelper = MakeBoss(HelperId, HelperDataId, helperPos, 0f, 29014u, 5050L, 5050L,
                new Vector3(playerPos.X, -185.5f, playerPos.Y), LocalPlayerId);
            entities1.Add(stackHelper);
            var f2 = new CombatFrame
            {
                Header = new CombatFrameHeader(144_800L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(new Vector3(playerPos.X, -185.5f, playerPos.Y)),
                Party = party,
                Entities = entities1.ToArray(),
                Events = new CombatEventBatch(144_784L, 144_800L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, 62u, 144_790L, 1, seq++, TargetObjectId: LocalPlayerId),
                    new CombatEvent(CombatEventKind.CastStarted, HelperId, 29014u, 144_800L, 1, seq++, TargetObjectId: LocalPlayerId)
                    {
                        EffectPositionYalms = new Vector3(playerPos.X, -185.5f, playerPos.Y)
                    }
                })
            };
            var w2 = tracker.ProcessFrame(in f2, mod);
            sink.BeginFrame(w2.NowSec);
            mod.Update(in w2);
            mod.Emit(in w2, sink);

            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
            Assert.Equal(LocalPlayerId, sink.ActiveStackGoalTargetId);
            Assert.True(sink.IsExpectedSoakActive(w2.NowSec));

            var expectedCentroid = (new Vector2(npc1Pos.X, npc1Pos.Z) + new Vector2(npc2Pos.X, npc2Pos.Z) + new Vector2(npc3Pos.X, npc3Pos.Z)) / 3f;
            Assert.True(Vector2.Distance(expectedCentroid, sink.Goal.TargetPosition) < 0.1f,
                $"Expected gather target near NPC centroid {expectedCentroid}, got {sink.Goal.TargetPosition}");

            // Simulate walking via HybridAvoidanceSolver from t=144.80s to t=149.70s (before 149.85s resolve).
            var solver = new HybridAvoidanceSolver();
            var workspace = new SolverWorkspace();
            var domain = WalkableDomain.FromArena(sink.ArenaBounds);
            var config = SolverConfig.Default with { ExtraSafetyClearanceYalms = 0f };
            var curPos = playerPos;
            const float stepSec = 0.10f;
            const float speed = 6.0f;

            for (var step = 0; step < 48; step++)
            {
                var tMs = 144_800L + (long)(step * stepSec * 1000f);
                var cannonsActive = tMs < 146_700L;

                var stepEntities = new List<EntitySnapshot> { boss, stackHelper };
                var stepEvents = new List<CombatEvent>();
                if (cannonsActive)
                {
                    foreach (var c in cannons)
                    {
                        var pos = new Vector3(c.X, -185.7f, c.Z);
                        stepEntities.Add(MakeBoss(c.Id, HelperDataId, pos, c.Rot, 29019u, 146_700L - tMs, 3700L, pos));
                    }
                }
                else if (step == 19)
                {
                    foreach (var c in cannons)
                        stepEvents.Add(new CombatEvent(CombatEventKind.CastFinished, c.Id, 29019u, tMs, 1, seq++));
                }

                var fStep = new CombatFrame
                {
                    Header = new CombatFrameHeader(tMs, TerritoryT1048, 1UL),
                    Player = MakeVprPlayer(new Vector3(curPos.X, -185.5f, curPos.Y)),
                    Party = party,
                    Entities = stepEntities.ToArray(),
                    Events = new CombatEventBatch(tMs - 16L, tMs, new EventLoss(EventLossKind.Complete, null), stepEvents.ToArray())
                };
                var wStep = tracker.ProcessFrame(in fStep, mod);
                sink.BeginFrame(wStep.NowSec);
                mod.Update(in wStep);
                mod.Emit(in wStep, sink);

                var playerState = SolverPlayerState.Standing(curPos, speed);
                var goal = sink.Goal;
                var res = solver.Solve(workspace, in domain, sink.Hazards, in goal, in playerState, wStep.NowSec, in config);
                if (res.PlanNeedsMove)
                {
                    var delta = res.NextWaypoint - curPos;
                    var len = delta.Length();
                    if (len > 1e-4f)
                        curPos += (delta / len) * MathF.Min(len, speed * stepSec);
                }
            }

            // Before 149.85s resolve, player MUST have arrived inside 6y stack radius of ALL 3 Duty Support NPCs!
            Assert.True(Vector2.Distance(curPos, new Vector2(npc1Pos.X, npc1Pos.Z)) < 6.0f, $"Missed NPC1: dist={Vector2.Distance(curPos, new Vector2(npc1Pos.X, npc1Pos.Z)):F2}y");
            Assert.True(Vector2.Distance(curPos, new Vector2(npc2Pos.X, npc2Pos.Z)) < 6.0f, $"Missed NPC2: dist={Vector2.Distance(curPos, new Vector2(npc2Pos.X, npc2Pos.Z)):F2}y");
            Assert.True(Vector2.Distance(curPos, new Vector2(npc3Pos.X, npc3Pos.Z)) < 6.0f, $"Missed NPC3: dist={Vector2.Distance(curPos, new Vector2(npc3Pos.X, npc3Pos.Z)):F2}y");
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1048P2_AetheroplasmSoak_PicksSingleNearestUnclaimedOrbWithTightRadiusAndExpected29016Soak()
    {
        using var loaded = LoadScript("t_w1d5_1048", "TW1d51048EncounterScript.cs", out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            var playerPos = new Vector3(-710f, -185.5f, 487f);
            var npcClaimingSw = new Vector3(-716.8f, -185.5f, 492.5f); // Right next to SW orb (-717, 493).
            var boss = MakeBoss(BossId, UltimaP2DataId, new Vector3(-704f, -185.7f, 480f));

            // 3 orbs: SW (-717, 493, claimed by NPC), NW (-716, 469, unclaimed closer), NE (-691, 467, unclaimed farther).
            var orbSw = MakeOrb(1073833077UL, new Vector3(-717f, -185.5f, 493f));
            var orbNw = MakeOrb(1073833079UL, new Vector3(-716f, -185.5f, 469f));
            var orbNe = MakeOrb(1073833080UL, new Vector3(-691f, -185.5f, 467f));

            var party = new[]
            {
                MakePartyMember(1, LocalPlayerId, playerPos, JobId.Viper, JobRole.MeleeDps, isNpcBuddy: false),
                MakePartyMember(2, Npc1Id, npcClaimingSw, JobId.Gladiator, JobRole.Tank, isNpcBuddy: true)
            };

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(65_000L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(playerPos),
                Party = party,
                Entities = new[] { boss, orbSw, orbNw, orbNe },
                Events = new CombatEventBatch(64_984L, 65_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
            };

            multi.SyncActiveBoss(in frame);
            var mod = multi.ActiveBossModule!;
            var w = tracker.ProcessFrame(in frame, mod);
            sink.BeginFrame(w.NowSec);
            mod.Update(in w);
            mod.Emit(in w, sink);

            Assert.True(sink.HasGoal);
            Assert.True(sink.GoalIsMandatory);
            Assert.Equal(GoalHintKind.SoakDisk, sink.LastGoalHintKind);
            // Must choose unclaimed closer NW orb (-716, 469), NOT the last orb in array NE (-691, 467) and NOT NPC-claimed SW orb.
            Assert.Equal(new Vector2(-716f, 469f), sink.Goal.TargetPosition);
            Assert.True(sink.Goal.MaxRangeYalms <= 0.55f, $"Expected tight contact soak radius <= 0.55y, got {sink.Goal.MaxRangeYalms:F2}y");
            Assert.Contains(29016u, sink.EngineOwnedActionIds.ToArray());
            Assert.Contains(29016u, sink.KnownRaidwideActionIds.ToArray());
            Assert.DoesNotContain(29017u, sink.EngineOwnedActionIds.ToArray());
            Assert.DoesNotContain(29017u, sink.KnownRaidwideActionIds.ToArray());

            // Verify MechanicsUnplannedHitTracker suppresses expected 29016 soak damage while still alerting on 29017 explosion.
            var hitTracker = new MechanicsUnplannedHitTracker();
            var ctx = new UnplannedHitContext
            {
                NowSec = w.NowSec,
                PlayerThoughtSafe = true,
                ControlMovement = true,
                ActiveHazards = sink.Hazards,
                ActiveHazardMeta = sink.HazardMeta,
                EngineOwnedActionIds = sink.EngineOwnedActionIds,
                KnownRaidwideActionIds = sink.KnownRaidwideActionIds,
                RecentAvoidableHazardActionIds = sink.RecentAvoidableHazardActionIds,
                ExpectedSoakActive = sink.IsExpectedSoakActive(w.NowSec),
                Arena = sink.ArenaBounds
            };

            var fHit29016 = frame with
            {
                Events = new CombatEventBatch(64_984L, 65_000L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.ActionEffect, orbNw.ObjectId, 29016u, 65_000L, 1, 1,
                        TargetObjectId: LocalPlayerId, AuxiliaryValue: 206u) { TargetsLocalPlayer = true }
                })
            };
            hitTracker.ObserveFrame(in fHit29016, in ctx);
            Assert.Equal(0, hitTracker.TotalHitCount);

            var fHit29017 = frame with
            {
                Header = new CombatFrameHeader(66_000L, TerritoryT1048, 1UL),
                Events = new CombatEventBatch(65_984L, 66_000L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.ActionEffect, orbNe.ObjectId, 29017u, 66_000L, 1, 2,
                        TargetObjectId: LocalPlayerId, AuxiliaryValue: 914u) { TargetsLocalPlayer = true }
                })
            };
            hitTracker.ObserveFrame(in fHit29017, ctx with { NowSec = w.NowSec + 1f });
            Assert.Equal(1, hitTracker.TotalHitCount);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1048P2_Headmarkers140_218_62_SuppressedInAutoHazardSensor()
    {
        using var loaded = LoadScript("t_w1d5_1048", "TW1d51048EncounterScript.cs", out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();
            var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());

            var playerPos = new Vector3(-704.7f, -185.5f, 480.2f);
            var tankPos = new Vector3(-705.5f, -185.5f, 479.0f);
            var boss = MakeBoss(BossId, UltimaP2DataId, new Vector3(-704f, -185.7f, 480f));
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(200_442L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(playerPos),
                Party = new[]
                {
                    MakePartyMember(1, LocalPlayerId, playerPos, JobId.Viper, JobRole.MeleeDps, isNpcBuddy: false),
                    MakePartyMember(2, Npc1Id, tankPos, JobId.Gladiator, JobRole.Tank, isNpcBuddy: true)
                },
                Entities = new[] { boss, MakeAllyEntity(Npc1Id, tankPos, JobRole.Tank) },
                Events = new CombatEventBatch(200_426L, 200_442L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.Headmarker, Npc1Id, 140u, 200_442L, 1, 1, TargetObjectId: Npc1Id),
                    new CombatEvent(CombatEventKind.Headmarker, Npc1Id, 218u, 200_442L, 1, 2, TargetObjectId: Npc1Id),
                    new CombatEvent(CombatEventKind.Headmarker, Npc1Id, 62u, 200_442L, 1, 3, TargetObjectId: Npc1Id)
                })
            };

            multi.SyncActiveBoss(in frame);
            var mod = multi.ActiveBossModule!;
            var w = tracker.ProcessFrame(in frame, mod);
            sink.BeginFrame(w.NowSec);
            mod.Update(in w);
            mod.Emit(in w, sink);

            Assert.Contains(140u, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Contains(218u, sink.EngineOwnedHeadmarkerIds.ToArray());
            Assert.Contains(62u, sink.EngineOwnedHeadmarkerIds.ToArray());

            Span<HazardPrimitive> dest = new HazardPrimitive[16];
            Span<HazardMetadata> meta = new HazardMetadata[16];
            var sensed = sensor.SenseHazards(
                in frame, dest, meta, nowSec: w.NowSec,
                engineOwnedActionIds: sink.EngineOwnedActionIds,
                engineOwnedHeadmarkerIds: sink.EngineOwnedHeadmarkerIds,
                engineOwnedTetherIds: sink.EngineOwnedTetherIds);
            Assert.Equal(0, sensed);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void T1048P1AndP2_GeocrushVulcanBurstAndExplosion_SuppressOutsideFalloffAndAvoidDuplicateVulcanDonut()
    {
        using var loaded = LoadScript("t_w1d5_1048", "TW1d51048EncounterScript.cs", out var cacheDir);
        try
        {
            var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var sink = new EncounterMechanicSink();

            // 1. P1 Vulcan Burst (29003): only Knockback, NO redundant Donut hazard, and 29003 in KnownRaidwideActionIds.
            var bossP1 = MakeBoss(BossId, UltimaP1DataId, new Vector3(-772f, -400f, -600f));
            var ifrit = MakeBoss(1073791379UL, 14591u, new Vector3(-772f, -400f, -600f), 0f, 29003u, 3700L, 3700L);
            var fVulcan = new CombatFrame
            {
                Header = new CombatFrameHeader(281_137L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(new Vector3(-773.1f, -400f, -599.6f)),
                Entities = new[] { bossP1, ifrit },
                Events = new CombatEventBatch(281_121L, 281_137L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, ifrit.ObjectId, 29003u, 281_137L, 1, 1)
                    {
                        EffectPositionYalms = new Vector3(-772f, -400f, -600f)
                    }
                })
            };
            multi.SyncActiveBoss(in fVulcan);
            var p1Mod = multi.ActiveBossModule!;
            var wV = tracker.ProcessFrame(in fVulcan, p1Mod);
            sink.BeginFrame(wV.NowSec);
            p1Mod.Update(in wV);
            p1Mod.Emit(in wV, sink);

            Assert.Equal(0, sink.Hazards.Length);
            Assert.Equal(1, sink.Knockbacks.Length);
            Assert.Equal(29003u, sink.Knockbacks[0].ActionId);
            Assert.Contains(29003u, sink.KnownRaidwideActionIds.ToArray());
            Assert.DoesNotContain(29003u, sink.RecentAvoidableHazardActionIds.ToArray());

            // 2. P1 Geocrush (28999): lethal 25y Circle kept + KnownRaidwideActionIds populated -> outside suppressed, inside alerted!
            var titan = MakeBoss(1073809688UL, 14589u, new Vector3(-757f, -400f, -600f), 0f, 28999u, 4700L, 4700L, new Vector3(-757f, -400f, -600f));
            var fGeo = new CombatFrame
            {
                Header = new CombatFrameHeader(286_000L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(new Vector3(-787.6f, -400f, -608.3f)), // 31.7y from (-757, -600) -> outside 25y core!
                Entities = new[] { bossP1, titan },
                Events = new CombatEventBatch(285_984L, 286_000L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, titan.ObjectId, 28999u, 286_000L, 1, 2)
                    {
                        EffectPositionYalms = new Vector3(-757f, -400f, -600f)
                    }
                })
            };
            var wG = tracker.ProcessFrame(in fGeo, p1Mod);
            sink.BeginFrame(wG.NowSec);
            p1Mod.Update(in wG);
            p1Mod.Emit(in wG, sink);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Contains(28999u, sink.KnownRaidwideActionIds.ToArray());

            var hitTracker = new MechanicsUnplannedHitTracker();
            var ctxOutside = new UnplannedHitContext
            {
                NowSec = wG.NowSec + 4.4f,
                PlayerThoughtSafe = true,
                ControlMovement = true,
                ActiveHazards = sink.Hazards,
                ActiveHazardMeta = sink.HazardMeta,
                EngineOwnedActionIds = sink.EngineOwnedActionIds,
                KnownRaidwideActionIds = sink.KnownRaidwideActionIds,
                RecentAvoidableHazardActionIds = sink.RecentAvoidableHazardActionIds,
                Arena = sink.ArenaBounds
            };

            var fGeoOutHit = fGeo with
            {
                Header = new CombatFrameHeader(290_400L, TerritoryT1048, 1UL),
                Events = new CombatEventBatch(290_384L, 290_400L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.ActionEffect, titan.ObjectId, 28999u, 290_400L, 1, 3,
                        TargetObjectId: LocalPlayerId, AuxiliaryValue: 605u) { TargetsLocalPlayer = true }
                })
            };
            hitTracker.ObserveFrame(in fGeoOutHit, in ctxOutside);
            Assert.Equal(0, hitTracker.TotalHitCount);

            // Standing inside the 25y Geocrush core MUST still record an unplanned hit!
            var fGeoInHit = fGeoOutHit with
            {
                Header = new CombatFrameHeader(290_450L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(new Vector3(-765f, -400f, -600f)), // 8y from (-757, -600) -> INSIDE 25y core!
                Events = new CombatEventBatch(290_434L, 290_450L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.ActionEffect, titan.ObjectId, 28999u, 290_450L, 1, 4,
                        TargetObjectId: LocalPlayerId, AuxiliaryValue: 2900u) { TargetsLocalPlayer = true }
                })
            };
            hitTracker.ObserveFrame(in fGeoInHit, in ctxOutside);
            Assert.Equal(1, hitTracker.TotalHitCount);

            // 3. P2 Explosion (29021): lethal 16y Circle kept + KnownRaidwideActionIds populated.
            var bossP2 = MakeBoss(BossId + 1UL, UltimaP2DataId, new Vector3(-704f, -185.7f, 480f));
            var expHelper = MakeBoss(HelperId, HelperDataId, new Vector3(-704f, -185.7f, 460f), 0f, 29021u, 6700L, 6700L, new Vector3(-704f, -185.7f, 460f));
            var fExp = new CombatFrame
            {
                Header = new CombatFrameHeader(300_000L, TerritoryT1048, 1UL),
                Player = MakeVprPlayer(new Vector3(-704f, -185.5f, 480f)), // 20y from (-704, 460) -> outside 16y core!
                Entities = new[] { bossP2, expHelper },
                Events = new CombatEventBatch(299_984L, 300_000L, new EventLoss(EventLossKind.Complete, null), new[]
                {
                    new CombatEvent(CombatEventKind.CastStarted, expHelper.ObjectId, 29021u, 300_000L, 1, 5)
                    {
                        EffectPositionYalms = new Vector3(-704f, -185.7f, 460f)
                    }
                })
            };
            multi.SyncActiveBoss(in fExp);
            var p2Mod = multi.ActiveBossModule!;
            var wE = tracker.ProcessFrame(in fExp, p2Mod);
            sink.BeginFrame(wE.NowSec);
            p2Mod.Update(in wE);
            p2Mod.Emit(in wE, sink);

            Assert.Equal(1, sink.Hazards.Length);
            Assert.Contains(29021u, sink.KnownRaidwideActionIds.ToArray());
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void AutoHazardSensor_SelfUniversalStackWithDutySupportNpcs_GathersToNpcCentroidAndPreservesSelfTargetId()
    {
        var sensor = new AutoHazardSensor(CreateEmptyActionGeometryData());
        var sink = new EncounterMechanicSink();

        var playerPos = new Vector3(-713.8f, 0f, 465.2f);
        var npc1Pos = new Vector3(-705.5f, 0f, 479.0f);
        var npc2Pos = new Vector3(-703.4f, 0f, 481.5f);
        var npc3Pos = new Vector3(-704.5f, 0f, 478.5f);

        var party = new[]
        {
            MakePartyMember(1, LocalPlayerId, playerPos, JobId.Viper, JobRole.MeleeDps, isNpcBuddy: false),
            MakePartyMember(2, Npc1Id, npc1Pos, JobId.Gladiator, JobRole.Tank, isNpcBuddy: true),
            MakePartyMember(3, Npc2Id, npc2Pos, JobId.Conjurer, JobRole.Healer, isNpcBuddy: true),
            MakePartyMember(4, Npc3Id, npc3Pos, JobId.Archer, JobRole.RangedDps, isNpcBuddy: true)
        };

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 9999u, 1UL),
            Player = MakeVprPlayer(playerPos),
            Party = party,
            Entities = new[] { MakeAllyEntity(Npc1Id, npc1Pos, JobRole.Tank), MakeAllyEntity(Npc2Id, npc2Pos), MakeAllyEntity(Npc3Id, npc3Pos, JobRole.RangedDps) },
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null), new[]
            {
                new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, 62u, 10_000L, 1, 1, TargetObjectId: LocalPlayerId)
            })
        };

        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];
        Assert.Equal(0, sensor.SenseHazards(in frame, hazards, meta, nowSec: 10.0f));
        Assert.True(sensor.TryBuildAutoStackGoal(in frame, nowSec: 10.0f, out var goal));

        var expectedCentroid = (new Vector2(npc1Pos.X, npc1Pos.Z) + new Vector2(npc2Pos.X, npc2Pos.Z) + new Vector2(npc3Pos.X, npc3Pos.Z)) / 3f;
        Assert.Equal(GoalHintKind.StackOnAlly, goal.Kind);
        Assert.Equal(LocalPlayerId, goal.TargetEntityId);
        Assert.True(Vector2.Distance(expectedCentroid, goal.TargetXZ) < 0.05f,
            $"Expected AutoHazardSensor self-stack goal at NPC centroid {expectedCentroid}, got {goal.TargetXZ}");

        sink.BeginFrame(10.0f);
        sink.SubmitGoal(in goal);
        Assert.Equal(LocalPlayerId, sink.ActiveStackGoalTargetId);

        // Concurrent 2-carrier (self + Npc1) where all other NPCs are inside Npc1's circle must NOT send self onto Npc1.
        var fDual = frame with
        {
            Header = new CombatFrameHeader(10_200L, 9999u, 1UL),
            Events = new CombatEventBatch(10_184L, 10_200L, new EventLoss(EventLossKind.Complete, null), new[]
            {
                new CombatEvent(CombatEventKind.Headmarker, Npc1Id, 62u, 10_200L, 1, 2, TargetObjectId: Npc1Id)
            })
        };
        Assert.Equal(0, sensor.SenseHazards(in fDual, hazards, meta, nowSec: 10.2f));
        Assert.False(sensor.TryBuildAutoStackGoal(in fDual, nowSec: 10.2f, out _));
    }

    [Fact]
    public void TrustTrials_TK5fa995EchoesAndTX6fa1200DutysEdge_SelfTargetWithNpcBuddiesEmitsGatherGoalWhilePreservingSelfTargetId()
    {
        // 1. T995 Hydaelyn Echoes (305u): self targeted with Trust NPC buddies at center.
        using (var t995 = LoadScript("t_k5fa_995", "TK5fa995EncounterScript.cs", out var cache995))
        {
            try
            {
                var mod = Assert.IsAssignableFrom<EncounterModule>(t995.Script);
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();

                var selfPos = new Vector3(114f, 0f, 100f);
                var npc1Pos = new Vector3(100f, 0f, 104f);
                var npc2Pos = new Vector3(101f, 0f, 105f);
                var f = new CombatFrame
                {
                    Header = new CombatFrameHeader(445_460L, TerritoryT995, 1UL),
                    Player = MakeVprPlayer(selfPos),
                    Party = new[]
                    {
                        MakePartyMember(1, LocalPlayerId, selfPos, JobId.Viper, JobRole.MeleeDps, isNpcBuddy: false),
                        MakePartyMember(2, Npc1Id, npc1Pos, JobId.Paladin, JobRole.Tank, isNpcBuddy: true),
                        MakePartyMember(3, Npc2Id, npc2Pos, JobId.WhiteMage, JobRole.Healer, isNpcBuddy: true)
                    },
                    Entities = new[] { MakeBoss(BossId, HydaelynDataId, new Vector3(100f, 0f, 100f)) },
                    Events = new CombatEventBatch(445_444L, 445_460L, new EventLoss(EventLossKind.Complete, null), new[]
                    {
                        new CombatEvent(CombatEventKind.Headmarker, LocalPlayerId, 305u, 445_460L, 1, 1, TargetObjectId: LocalPlayerId)
                    })
                };

                var w = tracker.ProcessFrame(in f, mod);
                sink.BeginFrame(w.NowSec);
                mod.Update(in w);
                mod.Emit(in w, sink);

                Assert.True(sink.HasGoal);
                Assert.Equal(GoalHintKind.StackOnAlly, sink.LastGoalHintKind);
                Assert.True(Vector2.Distance(new Vector2(100.5f, 104.5f), sink.Goal.TargetPosition) < 0.05f);
                Assert.Equal(LocalPlayerId, sink.ActiveStackGoalTargetId);
                Assert.True(sink.IsExpectedSoakActive(w.NowSec));
            }
            finally
            {
                TryDeleteTempDir(cache995);
            }
        }

        // 2. T1200 Zoraal Ja Duty's Edge (35567u): self targeted with Trust NPC buddies.
        using (var t1200 = LoadScript("t_x6fa_1200", "TX6fa1200EncounterScript.cs", out var cache1200))
        {
            try
            {
                var multi = Assert.IsAssignableFrom<MultiBossEncounterScript>(t1200.Script);
                var tracker = new EncounterWorldTracker();
                var sink = new EncounterMechanicSink();

                var selfPos = new Vector3(112f, 0f, 100f);
                var npc1Pos = new Vector3(100f, 0f, 108f);
                var npc2Pos = new Vector3(100f, 0f, 109f);
                var boss = MakeBoss(BossId, ZoraalJaP2DataId, new Vector3(100f, 0f, 100f));
                var f = new CombatFrame
                {
                    Header = new CombatFrameHeader(200_000L, TerritoryT1200, 1UL),
                    Player = MakeVprPlayer(selfPos),
                    Party = new[]
                    {
                        MakePartyMember(1, LocalPlayerId, selfPos, JobId.Viper, JobRole.MeleeDps, isNpcBuddy: false),
                        MakePartyMember(2, Npc1Id, npc1Pos, JobId.Paladin, JobRole.Tank, isNpcBuddy: true),
                        MakePartyMember(3, Npc2Id, npc2Pos, JobId.WhiteMage, JobRole.Healer, isNpcBuddy: true)
                    },
                    Entities = new[] { boss },
                    Events = new CombatEventBatch(199_984L, 200_000L, new EventLoss(EventLossKind.Complete, null), new[]
                    {
                        new CombatEvent(CombatEventKind.ActionEffect, BossId, 35567u, 200_000L, 2, 1, TargetObjectId: LocalPlayerId)
                    })
                };

                multi.SyncActiveBoss(in f);
                var mod = multi.ActiveBossModule!;
                var w = tracker.ProcessFrame(in f, mod);
                sink.BeginFrame(w.NowSec);
                mod.Update(in w);
                mod.Emit(in w, sink);

                Assert.True(sink.HasGoal);
                Assert.Equal(GoalHintKind.LineStack, sink.LastGoalHintKind);
                Assert.Equal(LocalPlayerId, sink.ActiveStackGoalTargetId);
                Assert.True(sink.IsExpectedSoakActive(w.NowSec));
            }
            finally
            {
                TryDeleteTempDir(cache1200);
            }
        }
    }
}
