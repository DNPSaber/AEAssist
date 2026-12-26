using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.DutyState;
using Xunit;
using MechanicsIComputeClock = AEAssist4.Mechanics.IComputeClock;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 日志排查（T952/T1324/T1326/T1361）感知与可观测性回归测试：
/// 覆盖无界自动大圆 30y/12y 阈值恢复、Omen 短名 _dXXXX 月环正则收敛、
/// 小队间预告连线过滤与机制未激活单次 trust.context 原因记录。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class LogTriagePerceptionRegressionTests : IDisposable
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong Ally1Id = 1073749628UL;
    private const ulong Ally2Id = 1073749629UL;
    private const ulong BossId = 1073749638UL;

    private readonly string _tempDir;

    public LogTriagePerceptionRegressionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-log-triage-perception-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class TestClock : IClock, MechanicsIComputeClock
    {
        public long ElapsedMs { get; set; } = 1_000L;

        public long ElapsedMicroseconds
        {
            get => ElapsedMs * 1_000L;
            set => ElapsedMs = value / 1_000L;
        }

        public DateTimeOffset UtcNow => new(2026, 12, 26, 17, 0, 0, TimeSpan.Zero);
    }

    private static IMemApiData CreateEmptyGeometryData() =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            if (method.Name == nameof(IMemApiData.TryGetActionGeometry) && args is { Length: 2 })
            {
                args[1] = default(ActionGeometryInfo);
                return false;
            }
            return DispatchProxyStub.Default(method.ReturnType);
        });

    private static List<JsonElement> ReadJsonlRecords(string path)
    {
        var list = new List<JsonElement>();
        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var doc = JsonDocument.Parse(line);
            list.Add(doc.RootElement.Clone());
        }
        return list;
    }

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeEntity(ulong id, CombatEntityCategory category, Vector3 pos, bool isBoss = false) =>
        new(id, isBoss ? 12345u : 0u, category, pos, isBoss ? 5f : 0.5f, 0f, false, false, null, null,
            true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
        {
            IsBoss = isBoss,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private string BeginFight(CombatLogSession session, TestClock clock, uint territoryId = 952u)
    {
        var info = new CombatLogStartInfo(
            TerritoryId: territoryId,
            ContentId: 783u,
            DutyName: "TowerOfZot",
            JobId: "BlackMage",
            JobCode: "BLM",
            RotationKey: "ai.blm",
            RotationName: "BlackMageAI",
            RuntimeSessionId: 1L,
            Trigger: CombatStartTrigger.InCombat,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: false,
            CoreVersion: "1.7.0-test",
            StartedAtMonoMs: clock.ElapsedMs);
        session.BeginFight(in info);
        return session.ActiveFilePath!;
    }

    [Fact]
    public void EncounterPerceptionPipeline_UnboundedAutoRaidwideFilter_Keeps24To29yAndReachable12yEdges()
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        var autoMeta = new HazardMetadata(46053u, 0u, HazardSourceKind.AutoCast);
        var scriptMeta = new HazardMetadata(46053u, 0u, HazardSourceKind.Script);

        var circle24 = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 24f, 1f, 5f, id: 1u);
        var circle28 = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 28f, 1f, 5f, id: 2u);
        var circle30 = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 30f, 1f, 5f, id: 3u);

        // 24y~29y dodgeable circles on unbounded arenas are retained.
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle24, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle28, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));

        // 30y circle is kept when distToEdge <= 12y, filtered when deeper inside.
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(119f, 100f)));
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(112.3f, 113.0f)));
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));

        // Scripted hazards and bounded arenas are never filtered by the unbounded auto rule.
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in scriptMeta, in unbounded, hasPlayerPos: true, new Vector2(100f, 100f)));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in circle30, in autoMeta, ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f), hasPlayerPos: true, new Vector2(100f, 100f)));
    }

    [Theory]
    [InlineData("m0820_d3010_01k1", 10f / 30f)]
    [InlineData("m0820_d1005_a1", 5f / 10f)]
    [InlineData("gl_dnt_6005ar2", 5f / 60f)]
    public void OmenGeometryParser_ShortDRegex_AcceptsValidDonuts(string omenPath, float expectedRatio)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(expectedRatio, info.DonutInnerRatio, precision: 4);
    }

    [Theory]
    [InlineData("m0820_d_3010_01k1")]
    [InlineData("m0820_d0402_01k1")]
    [InlineData("m0820_d1201_01k1")]
    [InlineData("m0820_d2502_01k1")]
    [InlineData("d3010_test")]
    public void OmenGeometryParser_ShortDRegex_RejectsAmbiguousSuffixes(string omenPath)
    {
        var info = OmenGeometryParser.Parse(omenPath);
        Assert.True(info.HasOmenPath);
        Assert.Equal(0f, info.DonutInnerRatio);
    }

    [Fact]
    public void AutoHazardSensor_SkipsPartyToPartyPreviewTethers_WhileKeepingBossToAllyTethers()
    {
        var sensor = new AutoHazardSensor(CreateEmptyGeometryData());
        var playerPos = new Vector3(100f, 0f, 100f);
        var ally1Pos = new Vector3(95f, 0f, 95f);
        var ally2Pos = new Vector3(105f, 0f, 105f);
        var bossPos = new Vector3(100f, 0f, 88f);

        var party = new[]
        {
            MakePartyMember(0, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(1, Ally1Id, ally1Pos, JobId.Warrior, JobRole.Tank),
            MakePartyMember(2, Ally2Id, ally2Pos, JobId.WhiteMage, JobRole.Healer)
        };
        var entities = new[]
        {
            MakeEntity(BossId, CombatEntityCategory.Hostile, bossPos, isBoss: true),
            MakeEntity(Ally1Id, CombatEntityCategory.PartyMember, ally1Pos),
            MakeEntity(Ally2Id, CombatEntityCategory.PartyMember, ally2Pos)
        };

        var framePreview = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 1361u, 1UL),
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true),
            Entities = entities,
            Party = party,
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Tether, Ally1Id, 405u, 10_000L, SourceOrdinal: 2, SourceSequence: 1, TargetObjectId: Ally2Id) })
        };

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = new HazardMetadata[8];
        Assert.Equal(0, sensor.SenseHazards(in framePreview, dest, meta, nowSec: 10.0f));
        Assert.Equal(0, sensor.TrackedEventHazardCount);

        var frameBossToAlly = framePreview with
        {
            Header = new CombatFrameHeader(11_000L, 1361u, 1UL),
            Events = new CombatEventBatch(10_984L, 11_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Tether, BossId, 405u, 11_000L, SourceOrdinal: 2, SourceSequence: 2, TargetObjectId: Ally1Id) })
        };

        Assert.Equal(1, sensor.SenseHazards(in frameBossToAlly, dest, meta, nowSec: 11.0f));
        Assert.Equal(HazardKind.Capsule, dest[0].Kind);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dest[0].Certainty);
        Assert.Equal(Ally1Id, dest[0].OwnerEntityId);
    }

    [Fact]
    public void MechanicsCoordinator_LogsInactiveTrustContextOncePerFightAndOnFlagChange()
    {
        var clock = new TestClock();
        var data = CreateEmptyGeometryData();
        var config = new Configuration
        {
            Mechanics = new MechanicsSettings
            {
                Enabled = false,
                ControlMovement = false,
                AsyncSolverEnabled = false,
                Radar = new RadarUiSettings { Enabled = false, ShowWorld3DOverlay = false }
            }
        };

        using var host = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            host,
            new AutoHazardSensor(data),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker(data));

        using var session = new CombatLogSession(_tempDir, "1.7.0-test", clock);
        CombatLog.SetCurrent(session);

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000L, 952u, 1UL),
            Encounter = SimulatedCombatWorld.DefaultEncounter with
            {
                TerritoryId = 952u,
                CombatElapsedMs = 1_000L,
                InCombat = true,
                IsPvp = false,
                DutyState = DutyState.InProgress
            },
            Player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true)
        };

        // Fight 1: disabled -> emits exactly one Inactive:disabled trust.context even across repeated frames.
        var path1 = BeginFight(session, clock);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        // Toggle Enabled=true with all output channels off -> emits one Inactive:no_output_channel edge.
        config.Mechanics.Enabled = true;
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        session.EndFight(CombatEndReason.CombatEnded);

        var ctx1 = ReadJsonlRecords(path1)
            .Where(r => r.GetProperty("ev").GetString() == "trust.context")
            .ToArray();
        Assert.Equal(2, ctx1.Length);
        Assert.Equal("Inactive:disabled", ctx1[0].GetProperty("d").GetProperty("scriptState").GetString());
        Assert.Equal("Inactive:no_output_channel", ctx1[1].GetProperty("d").GetProperty("scriptState").GetString());

        // Fight 2: still inactive -> emits once for the new fight file.
        clock.ElapsedMs = 5_000L;
        var path2 = BeginFight(session, clock);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        session.EndFight(CombatEndReason.CombatEnded);

        var ctx2 = ReadJsonlRecords(path2)
            .Where(r => r.GetProperty("ev").GetString() == "trust.context")
            .ToArray();
        Assert.Single(ctx2);
        Assert.Equal("Inactive:no_output_channel", ctx2[0].GetProperty("d").GetProperty("scriptState").GetString());
    }
}
