using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using Dalamud.Game.DutyState;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 机制系统性防回归测试：覆盖 <see cref="EncounterHost"/> 切换未知副本或重载目录时清空脚本状态、
/// <see cref="AutoHazardSensor"/> 过滤无预警全屏 AoE 并保留有预警大圆与普通 AoE、
/// <see cref="EncounterPerceptionPipeline"/> 无界场地全屏 AutoCast 圆形 AoE 过滤（含 0089 黑魔端到端复现）、
/// 以及 <see cref="DutyDataCatalog"/> 资产完整性（含 ex75 / TerritoryId 1362）。
/// </summary>
public sealed class MechanicsUnboundedAndHostStateRegressionTests : IDisposable
{
    private const ulong PlayerId = 268637223UL;
    private const ulong BossId = 1073748261UL;
    private const uint AidMeteorain = 50049u;
    private const uint AidNaughtGrowsCircle = 49977u;
    private const uint AidSmallCircle = 49900u;

    private readonly string _tempRoot;
    private readonly string _scriptCacheDir;

    public MechanicsUnboundedAndHostStateRegressionTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "ae4-mech-unbounded-host-" + Guid.NewGuid().ToString("N"));
        _scriptCacheDir = Path.Combine(Path.GetTempPath(), "ae4-mech-unbounded-cache-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempRoot);
        Directory.CreateDirectory(_scriptCacheDir);
    }

    public void Dispose()
    {
        TryDeleteDir(_tempRoot);
        TryDeleteDir(_scriptCacheDir);
    }

    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class StubGeometryData(params (uint Id, ActionGeometryInfo Info)[] entries) : IMemApiData
    {
        private readonly Dictionary<uint, ActionGeometryInfo> _map = entries.ToDictionary(e => e.Id, e => e.Info);
        public string? GetActionName(uint actionId) => null;
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro)
        {
            name = string.Empty;
            description = string.Empty;
            macro = string.Empty;
            return false;
        }
        public string? GetItemName(uint itemId) => null;
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => [];
        public bool TryGetActionGeometry(uint actionId, out ActionGeometryInfo info) => _map.TryGetValue(actionId, out info);
    }

    [Fact]
    public void EncounterHost_SwitchingToUnknownTerritoryOrReloadCatalog_ResetsScriptStateAndError()
    {
        const uint knownTerritoryId = 9951u;
        const uint unknownTerritoryId = 99999u;
        const string dutyKey = "host_state_probe";

        var scriptDir = Path.Combine(_tempRoot, "scripts", dutyKey);
        Directory.CreateDirectory(scriptDir);
        Directory.CreateDirectory(Path.Combine(_tempRoot, "global", "duties"));
        File.WriteAllText(
            Path.Combine(_tempRoot, "global", "duties", "manifest.json"),
            JsonSerializer.Serialize(new DutyManifest
            {
                DutiesFile = "global/duties/metadata.json",
                Entries =
                [
                    new DutyManifestEntry
                    {
                        DutyKey = dutyKey,
                        TerritoryId = knownTerritoryId,
                        HasCustomScript = true,
                        ScriptDirectory = $"scripts/{dutyKey}"
                    }
                ]
            }));
        File.WriteAllText(
            Path.Combine(_tempRoot, "global", "duties", "metadata.json"),
            JsonSerializer.Serialize(new DutiesMetadataDocument
            {
                Duties =
                [
                    new DutyMetadataEntry
                    {
                        DutyKey = dutyKey,
                        TerritoryId = knownTerritoryId,
                        Name = "Host State Probe",
                        DefaultArena = new ArenaBoundsDto { Shape = ArenaShape.Circle, CenterX = 100f, CenterZ = 100f, HalfWidthOrRadius = 20f }
                    }
                ]
            }));
        File.WriteAllText(
            Path.Combine(scriptDir, "ProbeScript.cs"),
            """
            using System.Numerics;
            using AEAssist4.Mechanics;

            public sealed class ProbeScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "host_state_probe";
                public uint TerritoryId => 9951u;
                public ProbeScript() : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f)) { }
                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
            }
            """);

        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.CustomDutiesDirectory = _tempRoot;

        using var host = new EncounterHost(config, computeClock: new ZeroClock(), scriptCacheDirectoryOverride: _scriptCacheDir);
        Assert.True(host.PrewarmTerritoryForReplay(knownTerritoryId, TimeSpan.FromSeconds(15)));

        var loadedInfo = host.GetDebugInfo();
        Assert.True(loadedInfo.HasScript);
        Assert.Equal(EncounterScriptState.Loaded, loadedInfo.ScriptState);

        // 切换至未收录副本：必须立即清除 Loaded 与错误摘要。
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(1.0f);
        var unknownFrame = MakeFrame(1_000L, unknownTerritoryId, new Vector3(100f, 0f, 100f), castActionId: null);
        Assert.False(host.EvaluateFrame(in unknownFrame, 1.0f, runtimeSessionId: 2L, sink));

        var unknownInfo = host.GetDebugInfo();
        Assert.False(unknownInfo.HasScript);
        Assert.Equal(EncounterScriptState.None, unknownInfo.ScriptState);
        Assert.Equal(string.Empty, unknownInfo.ScriptErrorSummary);

        // 重新加载已知副本后再 ReloadCatalog：同样必须回到 None + 空错误。
        Assert.True(host.PrewarmTerritoryForReplay(knownTerritoryId, TimeSpan.FromSeconds(15)));
        Assert.Equal(EncounterScriptState.Loaded, host.GetDebugInfo().ScriptState);

        host.ReloadCatalog();
        var reloadedInfo = host.GetDebugInfo();
        Assert.False(reloadedInfo.HasScript);
        Assert.Equal(EncounterScriptState.None, reloadedInfo.ScriptState);
        Assert.Equal(string.Empty, reloadedInfo.ScriptErrorSummary);
    }

    [Fact]
    public void AutoHazardSensor_DropsUnmarkedFullArenaRaidwide_PreservesOmenCircleAndNormalPointBlank()
    {
        var data = new StubGeometryData(
            (AidMeteorain, new ActionGeometryInfo(CastType: 2, EffectRange: 40, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)),
            (AidNaughtGrowsCircle, new ActionGeometryInfo(CastType: 2, EffectRange: 40, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 1)),
            (AidSmallCircle, new ActionGeometryInfo(CastType: 2, EffectRange: 12, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: 0)));

        var sensor = new AutoHazardSensor(data);
        var hazards = new HazardPrimitive[8];
        var meta = new HazardMetadata[8];

        var meteorainFrame = MakeFrame(1_000L, 1362u, new Vector3(100.6f, 0f, 114.1f), AidMeteorain);
        var meteorainCount = sensor.SenseHazards(in meteorainFrame, hazards, meta, nowSec: 1.0f);
        Assert.Equal(0, meteorainCount);

        var naughtGrowsFrame = MakeFrame(2_000L, 1362u, new Vector3(100.6f, 0f, 114.1f), AidNaughtGrowsCircle);
        var naughtGrowsCount = sensor.SenseHazards(in naughtGrowsFrame, hazards, meta, nowSec: 2.0f);
        Assert.Equal(1, naughtGrowsCount);
        Assert.Equal(AidNaughtGrowsCircle, meta[0].ActionId);
        Assert.Equal(40f, hazards[0].Param1);

        var smallFrame = MakeFrame(3_000L, 1362u, new Vector3(100.6f, 0f, 114.1f), AidSmallCircle);
        var smallCount = sensor.SenseHazards(in smallFrame, hazards, meta, nowSec: 3.0f);
        Assert.Equal(1, smallCount);
        Assert.Equal(AidSmallCircle, meta[0].ActionId);
        Assert.Equal(12f, hazards[0].Param1);
    }

    [Fact]
    public void EncounterPerceptionPipeline_AndCoordinator_Repro0089UnboundedMeteorain_DoesNotHijackMovement()
    {
        var unbounded = ArenaBounds.CreateUnbounded();
        var bigAuto = HazardPrimitive.CreateCircle(new Vector2(100f, 104f), 40f, 1f, 4f, id: 1u);
        var normalAuto = HazardPrimitive.CreateCircle(new Vector2(100f, 104f), 12f, 1f, 4f, id: 2u);
        var bigScript = HazardPrimitive.CreateCircle(new Vector2(100f, 104f), 40f, 1f, 4f, id: 3u);

        // 保留原有语义：IsUnavoidableFullArenaAutoCircle 对无界场地仍返回 false。
        Assert.False(EncounterPerceptionPipeline.IsUnavoidableFullArenaAutoCircle(
            in bigAuto, new HazardMetadata(AidMeteorain, 0u, HazardSourceKind.AutoCast), in unbounded));
        // 新辅助函数专管无界场地 ≥35y 的 AutoCast 全屏圆。
        Assert.True(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in bigAuto, new HazardMetadata(AidMeteorain, 0u, HazardSourceKind.AutoCast), in unbounded));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in normalAuto, new HazardMetadata(AidSmallCircle, 0u, HazardSourceKind.AutoCast), in unbounded));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in bigScript, new HazardMetadata(AidNaughtGrowsCircle, 0u, HazardSourceKind.Script), in unbounded));
        Assert.False(EncounterPerceptionPipeline.IsUnsafeUnboundedAutoRaidwideCircle(
            in bigAuto, new HazardMetadata(AidMeteorain, 0u, HazardSourceKind.AutoCast), ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f)));

        // 端到端复现 0089 黑魔：无脚本（Unbounded）+ Boss (100,104) 读条 50049（r=40），玩家 (100.6,114.1)。
        // 分别覆盖 OmenId=0（AutoHazardSensor 层即拦截）与 OmenId=1（穿透传感器后由 EncounterPerceptionPipeline 无界过滤拦截）。
        var config = new Configuration();
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AutoApproachTargetInCombat = false;
        config.Mechanics.AutoSprintEnabled = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.Mechanics.CustomDutiesDirectory = _tempRoot;

        foreach (var omenId in new ushort[] { 0, 1 })
        {
            var data = new StubGeometryData(
                (AidMeteorain, new ActionGeometryInfo(CastType: 2, EffectRange: 40, XAxisModifier: 0, Range: 0, TargetArea: false, OmenId: omenId)));
            var clock = new ZeroClock();
            using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: _scriptCacheDir);
            using var dispatcher = new MechanicsSolveDispatcher(config, clock);
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(data),
                dispatcher,
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker());

            var frame = MakeFrame(1_000L, territoryId: 0u, playerPos: new Vector3(100.6f, 0f, 114.1f), castActionId: AidMeteorain);
            coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

            Assert.False(coordinator.LastTakeoverActive);
            Assert.False(coordinator.LatestMicroRequest.IsActive);
            Assert.Null(coordinator.LastSprintRequest);
        }
    }

    [Fact]
    public void DutyDataCatalog_ResolvesEx75AndEveryCustomScriptManifestEntryByTerritoryId()
    {
        var packRoot = Path.Combine(FindRepoRoot(), "data", "packs", "_official");
        var catalog = new DutyDataCatalog();
        var report = catalog.LoadFromDirectory(packRoot);
        Assert.True(report.IsSuccess, $"DutyDataCatalog load errors: {string.Join("; ", report.Errors)}");
        Assert.NotNull(catalog.Manifest);

        Assert.True(catalog.TryGetByTerritoryId(1362u, out var ex75));
        Assert.Equal("ex75", ex75.DutyKey);
        Assert.True(ex75.HasCustomScript);
        Assert.NotNull(ex75.Metadata.DefaultArena);
        Assert.Equal(ArenaShape.Circle, ex75.Metadata.DefaultArena!.Shape);
        Assert.Equal(20f, ex75.Metadata.DefaultArena.HalfWidthOrRadius);

        foreach (var entry in catalog.Manifest!.Entries)
        {
            if (!entry.HasCustomScript)
                continue;

            Assert.True(
                catalog.TryGetByTerritoryId(entry.TerritoryId, out var resolved),
                $"Custom script duty '{entry.DutyKey}' (TerritoryId={entry.TerritoryId}) failed to resolve by TerritoryId.");
            Assert.Equal(entry.DutyKey, resolved.DutyKey, ignoreCase: true);
        }
    }

    private static CombatFrame MakeFrame(long sampledAtMs, uint territoryId, Vector3 playerPos, uint? castActionId)
    {
        var boss = new EntitySnapshot(
            BossId, 0x4DC1u, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 104f), 4f, 0f,
            false, castActionId.HasValue, castActionId, castActionId.HasValue ? 3_000L : null,
            true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };

        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, territoryId, 1UL),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = territoryId,
                DutyState = DutyState.InProgress,
                InCombat = true,
                InBossBattle = true,
                IsDutyStarted = true,
                IsPvp = false
            },
            Player = new PlayerSnapshot(
                PlayerId, JobId.BlackMage, 100, playerPos, MathF.PI,
                100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: true, IsDead: false)
            {
                Role = JobRole.MagicDps,
                HitboxRadiusYalms = 0.5f,
                CurrentTargetObjectId = BossId
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Entities = new[] { boss },
            ActionStates = Array.Empty<ActionStateSnapshot>()
        };
    }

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

    private static void TryDeleteDir(string path)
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
}
