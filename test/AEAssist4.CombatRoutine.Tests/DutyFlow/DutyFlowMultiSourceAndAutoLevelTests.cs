using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>多来源分组（内置 vs 第三方仓库 vs 自定义）、按来源精确加载流程与脚本、以及自动升级候选列表宿主集成测试。</summary>
public sealed class DutyFlowMultiSourceAndAutoLevelTests : IDisposable
{
    private const string ExternalSourceUrl = "https://gateway.example.com/repos/external-flows/trust-repo.json";
    private readonly string _tempRoot = Directory.CreateTempSubdirectory("ae4-df-multisrc-").FullName;
    private readonly SimulatedCombatWorld _world = new();
    private readonly MockDalamudHost _host;
    private readonly ServiceProvider _provider;
    private readonly Configuration _configuration;
    private readonly DutyFlowService _duty;
    private readonly DutyFlowRepositoryService _repoService;
    private readonly DutyFlowScriptHost _scriptHost;
    private readonly MockMemApiDutyControl _control;
    private readonly string _builtInDutiesDir;
    private readonly string _reposRootDir;

    public DutyFlowMultiSourceAndAutoLevelTests()
    {
        var installDir = Path.Combine(_tempRoot, "install");
        var dataDir = Path.Combine(_tempRoot, "data");
        _builtInDutiesDir = Path.Combine(installDir, "Packs", "_official", "duties");
        _reposRootDir = Path.Combine(dataDir, "DutyFlowRepos");
        Directory.CreateDirectory(_builtInDutiesDir);
        Directory.CreateDirectory(_reposRootDir);

        // 内置官方流程（d06haukke, T=1040, CFC=6, Lv28，附内置版脚本）
        WriteDutyFlow(_builtInDutiesDir, "d06haukke", territoryId: 1040u, cfcId: 6u, minLevel: 28, displayName: "BuiltIn-Haukke", requiresTp: false, scriptKey: "haukke_test");
        WriteFlowScript(Path.Combine(_builtInDutiesDir, "d06haukke", "flow-script.cs"), "haukke_test", marker: "builtin_step");

        // 内置官方流程（d01holminster, T=837, CFC=676, Lv71）
        WriteDutyFlow(_builtInDutiesDir, "d01holminster", territoryId: 837u, cfcId: 676u, minLevel: 71, displayName: "BuiltIn-Holminster", requiresTp: false);

        // 第三方同一仓库下的 2 个已安装包（同 SourceUrl -> 应合并为 1 个仓库 Tab 分组）
        WriteInstalledRepoPackage(
            _reposRootDir,
            packageId: "arr-2x-ext",
            displayName: "2.x External",
            sourceUrl: ExternalSourceUrl,
            dutyKey: "d06haukke",
            territoryId: 1040u,
            cfcId: 6u,
            minLevel: 28,
            flowDisplayName: "ExternalTP-Haukke",
            requiresTp: true,
            scriptKey: "haukke_test",
            scriptMarker: "repo_step");

        WriteInstalledRepoPackage(
            _reposRootDir,
            packageId: "shb-5x-ext",
            displayName: "5.x External",
            sourceUrl: ExternalSourceUrl,
            dutyKey: "d01holminster",
            territoryId: 837u,
            cfcId: 676u,
            minLevel: 71,
            flowDisplayName: "ExternalTP-Holminster",
            requiresTp: true);

        _host = new MockDalamudHost(_world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(_host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, _world);

        var layout = RuntimePathLayout.Resolve(installDir, dataDir);
        services.AddSingleton(layout);

        _configuration = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        _configuration.DutyFlow.RepositorySources.Add(new DutyFlowRepositorySourceEntry
        {
            Url = ExternalSourceUrl,
            Label = "External Flows",
            Enabled = true
        });
        services.AddSingleton(_configuration);

        _provider = services.BuildServiceProvider();
        _repoService = _provider.GetRequiredService<DutyFlowRepositoryService>();
        _scriptHost = _provider.GetRequiredService<DutyFlowScriptHost>();
        _duty = _provider.GetRequiredService<DutyFlowService>();
        _control = (MockMemApiDutyControl)_provider.GetRequiredService<IMemApiDutyControl>();

        _world.SetPlayer(_world.Player with { Level = 72, PositionYalms = new Vector3(0f, 1f, 0f) });
        _world.SetHeader(132u, 1);
        _world.SetEncounter(default(EncounterSnapshot) with { InCombat = false, IsPvp = false, DutyState = DutyState.None });
    }

    [Theory]
    [InlineData("builtin", "BuiltIn-Haukke")]
    [InlineData("pkg:arr-2x-ext", "ExternalTP-Haukke")]
    [InlineData("repo:" + ExternalSourceUrl, "ExternalTP-Haukke")]
    [InlineData("repo:" + ExternalSourceUrl, "ExternalTP-Haukke", "old-haukke")]
    [InlineData("builtin", "BuiltIn-Haukke", "d06haukke", 0)]
    [InlineData("builtin", "", "d06haukke", 676)]
    [InlineData("pkg:removed", "")]
    public void ColdStartUsesOnlyPinnedSourceBeforeOpeningThePreview(
        string source, string expected, string savedKey = "d06haukke", int flowCondition = 6)
    {
        if (flowCondition != 6)
            WriteDutyFlow(_builtInDutiesDir, "d06haukke", 1040u, (uint)flowCondition, 28, "BuiltIn-Haukke", false);
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.EntryMode = DutyEntryMode.DutySupport;
        plan.TargetSourceId = source;
        plan.TargetTerritoryId = 1040u;
        plan.TargetConditionId = 6u;
        plan.TargetDutyKey = savedKey;
        _control.MockAverageItemLevel = 400;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        var routine = _provider.GetRequiredService<AEAssist4.CombatRoutine.CombatRoutineService>();
        var hotkeys = _provider.GetRequiredService<AEAssist4.CombatRoutine.CombatRoutineHotkeys>();
        var timeline = _provider.GetRequiredService<AEAssist4.CombatRoutine.TimelineInterpreter>();
        var dispatcher = _provider.GetRequiredService<AEAssist4.CombatRoutine.Ui.IBindingDispatcher>();
        _duty.StartCycle();
        for (var i = 0; i < 3; i++)
        {
            _world.Advance(100);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
            ((AEAssist4.Framework.Lifecycle.IFrameworkUpdate)_duty).OnFrameworkUpdate();
        }
        Assert.Equal(expected, _duty.GetDebugSnapshot().SelectedDisplayName ?? "");
        if (expected.Length == 0)
            Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Equal(0, _duty.SourceCatalogVersion);
    }

    [Fact]
    public void SourceGroupsKeepBuiltInAndGroupedRepoDistinctWithoutOverwriting()
    {
        _duty.GetAvailableFlows(forceReload: true);
        var groups = _duty.GetSourceGroups();

        // 2 个分组：builtin（2 份内置）+ 1 个合并后的外部仓库分组（含 2 个资料片包共 2 份流程）
        Assert.Equal(2, groups.Count);
        Assert.Equal(DutyFlowSourceGroup.BuiltInSourceId, groups[0].SourceId);
        Assert.Equal(DutyFlowSourceKind.BuiltIn, groups[0].SourceKind);
        Assert.Equal(2, groups[0].Flows.Count);

        Assert.StartsWith("repo:", groups[1].SourceId, StringComparison.Ordinal);
        Assert.Equal(DutyFlowSourceKind.Repository, groups[1].SourceKind);
        Assert.Equal("External Flows", groups[1].DisplayName);
        Assert.Equal(2, groups[1].Flows.Count);

        var builtInHaukke = _duty.TryGetFlowFromSource(DutyFlowSourceGroup.BuiltInSourceId, 1040u);
        var repoHaukke = _duty.TryGetFlowFromSource(groups[1].SourceId, 1040u);
        Assert.NotNull(builtInHaukke);
        Assert.NotNull(repoHaukke);
        Assert.Equal("BuiltIn-Haukke", builtInHaukke!.DisplayName);
        Assert.False(builtInHaukke.RequiresDirectTeleport);
        Assert.Equal("ExternalTP-Haukke", repoHaukke!.DisplayName);
        Assert.True(repoHaukke.RequiresDirectTeleport);
    }

    [Fact]
    public void PinnedSourceExecutionResolvesExactFlowAndScriptForBuiltInVsRepo()
    {
        _duty.GetAvailableFlows(forceReload: true);
        var repoGroupId = _duty.GetSourceGroups()[1].SourceId;
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = 1040u;
        plan.TargetConditionId = 6u;
        plan.TargetDutyKey = "d06haukke";

        // 1. 选定 builtin -> 即使仓库包已启用，仍加载内置版流程与内置版 flow-script.cs。
        plan.TargetSourceId = DutyFlowSourceGroup.BuiltInSourceId;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.Navex;
        _duty.StartCycle();
        Assert.True(_scriptHost.TryResolve("haukke_test", "d06haukke", 1040u, out var builtInScript, out _));
        Assert.NotNull(builtInScript);
        var builtInStep = builtInScript!.TickStep(new DutyFlowScriptContext { StepKey = "probe" });
        Assert.Equal("builtin_step", builtInStep.SkipToNodeId);
        _duty.StopCycle();

        // 2. 选定 repo -> 加载仓库版流程与仓库版 flow-script.cs。
        plan.TargetSourceId = repoGroupId;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        _duty.StartCycle();
        Assert.True(_scriptHost.TryResolve("haukke_test", "d06haukke", 1040u, out var repoScript, out _));
        Assert.NotNull(repoScript);
        var repoStep = repoScript!.TickStep(new DutyFlowScriptContext { StepKey = "probe" });
        Assert.Equal("repo_step", repoStep.SkipToNodeId);
        _duty.StopCycle();
    }

    [Fact]
    public void EvaluateAutoLevelCandidatesHonorsItemLevelUnlockAndSetPosMode()
    {
        _duty.GetAvailableFlows(forceReload: true);
        var repoGroupId = _duty.GetSourceGroups()[1].SourceId;

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.DutySupport;
        plan.SelectionMode = DutySelectionMode.AutoLevelCandidates;
        plan.AutoLevelTargetLevel = 80;
        plan.AutoLevelCandidates =
        [
            new DutyFlowAutoLevelCandidate { SourceId = repoGroupId, TerritoryId = 837u, ContentFinderConditionId = 676u, DutyKey = "d01holminster" },
            new DutyFlowAutoLevelCandidate { SourceId = DutyFlowSourceGroup.BuiltInSourceId, TerritoryId = 837u, ContentFinderConditionId = 676u, DutyKey = "d01holminster" },
            new DutyFlowAutoLevelCandidate { SourceId = DutyFlowSourceGroup.BuiltInSourceId, TerritoryId = 1040u, ContentFinderConditionId = 6u, DutyKey = "d06haukke" },
        ];

        _control.MockAverageItemLevel = 350;
        _control.DutyItemLevelRequirements[676u] = 370;
        _control.DutyItemLevelRequirements[6u] = 0;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.Navex;

        // 1. iLvl 350 < 370 且未开 SetPos -> repo 837 报 DirectTeleportRequired，builtin 837 报 ItemLevelTooLow，选中 builtin 1040。
        var eval1 = _duty.EvaluateAutoLevelCandidates(plan, out var lv1, out var ilvl1);
        Assert.Equal(72, lv1);
        Assert.Equal(350, ilvl1);
        Assert.Equal(DutyFlowCandidateBlockReason.DirectTeleportRequired, eval1[0].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.ItemLevelTooLow, eval1[1].BlockReason);
        Assert.True(eval1[2].IsSelected);

        // 2. 装等升至 400 且开启 SetPos -> repo 837（列表靠前）在同等级同装等下优先胜出！
        _control.MockAverageItemLevel = 400;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        var eval2 = _duty.EvaluateAutoLevelCandidates(plan, out _, out var ilvl2);
        Assert.Equal(400, ilvl2);
        Assert.True(eval2[0].IsSelected);
        Assert.Equal(repoGroupId, eval2[0].Spec.SourceId);

        // 3. 若 676 未解锁 -> 两个 837 均报 NotUnlocked，自动回落选中 builtin 1040。
        _control.LockedDuties.Add(676u);
        var eval3 = _duty.EvaluateAutoLevelCandidates(plan, out _, out _);
        Assert.Equal(DutyFlowCandidateBlockReason.NotUnlocked, eval3[0].BlockReason);
        Assert.Equal(DutyFlowCandidateBlockReason.NotUnlocked, eval3[1].BlockReason);
        Assert.True(eval3[2].IsSelected);
    }

    [Fact]
    public void InDutyStartCycleAndReloadAndResumePreservePinnedTargetSourceId()
    {
        _duty.GetAvailableFlows(forceReload: true);
        var repoGroupId = _duty.GetSourceGroups()[1].SourceId;
        var routine = _provider.GetRequiredService<AEAssist4.CombatRoutine.CombatRoutineService>();
        var hotkeys = _provider.GetRequiredService<AEAssist4.CombatRoutine.CombatRoutineHotkeys>();
        var timeline = _provider.GetRequiredService<AEAssist4.CombatRoutine.TimelineInterpreter>();
        var dispatcher = _provider.GetRequiredService<AEAssist4.CombatRoutine.Ui.IBindingDispatcher>();

        void StepFrame(long dtMs = 100)
        {
            _world.Advance(dtMs);
            routine.ProcessFrame(hotkeys, timeline, dispatcher);
            ((AEAssist4.Framework.Lifecycle.IFrameworkUpdate)_duty).OnFrameworkUpdate();
        }

        // 模拟玩家已身处 1040 副本内（同时存在内置流程与更高覆盖优先级的外部仓库 TP 流程）。
        _world.SetHeader(1040u, 1);
        _world.SetPlayer(_world.Player with { Level = 72, PositionYalms = new Vector3(0f, 1f, 0f) });
        _world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = false,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = 1040u;
        plan.TargetConditionId = 6u;
        plan.TargetDutyKey = "d06haukke";

        // 1. 固定选择 Built-in 来源在副本内 StartCycle + ReloadAndResume：
        //    必须始终保持 BuiltIn-Haukke（RequiresDirectTeleport=false）与内置脚本，绝不静默切到外部仓库流程！
        plan.TargetSourceId = DutyFlowSourceGroup.BuiltInSourceId;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.Navex;
        _duty.StartCycle();
        for (var i = 0; i < 3; i++)
            StepFrame();

        Assert.Equal("BuiltIn-Haukke", _duty.GetDebugSnapshot().SelectedDisplayName);
        Assert.False(_duty.ActiveDocumentRequiresDirectTeleport);
        Assert.True(_scriptHost.TryResolve("haukke_test", "d06haukke", 1040u, out var builtInStartScript, out _));
        Assert.Equal("builtin_step", builtInStartScript!.TickStep(new DutyFlowScriptContext { StepKey = "probe" }).SkipToNodeId);

        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.ByOriginalNodeId, 0, out var reloadBuiltInMsg), reloadBuiltInMsg);
        StepFrame();
        Assert.Equal("BuiltIn-Haukke", _duty.GetDebugSnapshot().SelectedDisplayName);
        Assert.False(_duty.ActiveDocumentRequiresDirectTeleport);
        Assert.True(_scriptHost.TryResolve("haukke_test", "d06haukke", 1040u, out var builtInReloadScript, out _));
        Assert.Equal("builtin_step", builtInReloadScript!.TickStep(new DutyFlowScriptContext { StepKey = "probe" }).SkipToNodeId);

        // 2. 不先调用 StopCycle()，直接把运行计划 TargetSourceId 切到外部仓库来源并再次 StartCycle() + ReloadAndResume()：
        //    不得被上一轮残留的 _cycle.SelectedSourceId/_lastBoundSelectedSourceId（builtin）覆盖，必须立刻生效为 ExternalTP-Haukke！
        plan.TargetSourceId = repoGroupId;
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        _duty.StartCycle();
        for (var i = 0; i < 3; i++)
            StepFrame();

        Assert.Equal("ExternalTP-Haukke", _duty.GetDebugSnapshot().SelectedDisplayName);
        Assert.True(_duty.ActiveDocumentRequiresDirectTeleport);
        Assert.True(_scriptHost.TryResolve("haukke_test", "d06haukke", 1040u, out var repoStartScript, out _));
        Assert.Equal("repo_step", repoStartScript!.TickStep(new DutyFlowScriptContext { StepKey = "probe" }).SkipToNodeId);

        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.ByOriginalNodeId, 0, out var reloadRepoMsg), reloadRepoMsg);
        StepFrame();
        Assert.Equal("ExternalTP-Haukke", _duty.GetDebugSnapshot().SelectedDisplayName);
        Assert.True(_duty.ActiveDocumentRequiresDirectTeleport);
        Assert.True(_scriptHost.TryResolve("haukke_test", "d06haukke", 1040u, out var repoReloadScript, out _));
        Assert.Equal("repo_step", repoReloadScript!.TickStep(new DutyFlowScriptContext { StepKey = "probe" }).SkipToNodeId);
        _duty.StopCycle();
    }

    [Fact]
    public void AutoLevelingModeRunsUntilLevelCapIgnoringFreeModeTargetRunCount()
    {
        _duty.GetAvailableFlows(forceReload: true);
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.AutoByLevel;
        plan.AutoLevelTargetLevel = DutyRunPlan.DefaultMaxLevel;
        plan.TargetRunCount = 1; // 自由模式默认 1 次，不得限制自动升级模式

        _duty.StartCycle();
        Assert.Equal(0, _duty.GetDebugSnapshot().TargetRuns);
        _duty.StopCycle();

        // 切回自由模式后应严格遵循 TargetRunCount
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = 1040u;
        plan.TargetConditionId = 6u;
        plan.TargetDutyKey = "d06haukke";
        plan.TargetRunCount = 5;
        _duty.StartCycle();
        Assert.Equal(5, _duty.GetDebugSnapshot().TargetRuns);
        _duty.StopCycle();
    }

    [Fact]
    public void PreviewAutoLevelNextMatchRespectsCapAndLiveLevel()
    {
        _duty.GetAvailableFlows(forceReload: true);
        _control.LevelingDungeons.Add(6u);
        _control.LevelingDungeons.Add(676u);

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.AutoByLevel;
        plan.AutoLevelTargetLevel = DutyRunPlan.DefaultMaxLevel;
        plan.AutoLevelCandidates.Clear();
        // 1) 外部 TP 仓库覆写了 837/1040 且当前为 Navex -> 提示需要 SetPos，不误匹配不可执行的 TP 流程
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.Navex;
        _world.SetPlayer(_world.Player with { Level = 72 });
        var docNavex = _duty.PreviewAutoLevelNextMatch(plan, out var lvNavex, out _, out _, out var capNavex, out var needsSetPos);
        Assert.Equal(72, lvNavex);
        Assert.False(capNavex);
        Assert.True(needsSetPos);
        Assert.Null(docNavex);

        // 2) 切换为 SetPos 后，Lv 72 立即预览匹配 Lv 71 霍尔敏斯特
        _configuration.DutyFlow.MovementMode = DutyFlowMovementMode.SetPos;
        var doc72 = _duty.PreviewAutoLevelNextMatch(plan, out var lv72, out _, out _, out var cap72, out var needsSetPosAfter);
        Assert.Equal(72, lv72);
        Assert.False(cap72);
        Assert.False(needsSetPosAfter);
        Assert.NotNull(doc72);
        Assert.Equal(837u, doc72!.TerritoryId);

        // 3) Lv 100 -> 已达满级上限
        _world.SetPlayer(_world.Player with { Level = 100 });
        var doc100 = _duty.PreviewAutoLevelNextMatch(plan, out var lv100, out _, out _, out var cap100, out _);
        Assert.Equal(100, lv100);
        Assert.True(cap100);
        Assert.Null(doc100);
    }

    [Fact]
    public void SourceGroupResolvesFriendlySlugWhenRepositorySourceHasRawUrlLabel()
    {
        const string rawRepoUrl = "https://34-96-201-240.sslip.io:8443/repos/dutyflow-pro/trust-repo.json";

        // 模拟旧配置将完整原始 URL 持久化为 Label 且尚未探查清单的场景
        _configuration.DutyFlow.RepositorySources.Add(new DutyFlowRepositorySourceEntry
        {
            Url = rawRepoUrl,
            Label = rawRepoUrl,
            Enabled = true,
        });

        WriteInstalledRepoPackage(
            _reposRootDir,
            packageId: "dutyflow-pro-pack",
            displayName: "DutyFlow Pro Pack",
            sourceUrl: rawRepoUrl,
            dutyKey: "d06haukke",
            territoryId: 1040u,
            cfcId: 6u,
            minLevel: 28,
            flowDisplayName: "Pro-Haukke",
            requiresTp: true);

        _repoService.RefreshInstalledSnapshot();
        _duty.GetAvailableFlows(forceReload: true);

        var groups = _duty.GetSourceGroups();
        var proGroup = Assert.Single(groups, g => string.Equals(g.SourceId, $"repo:{rawRepoUrl}", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("dutyflow-pro", proGroup.DisplayName);
    }

    [Fact]
    public async Task SourceGroupDoesNotLetFallbackSnapshotLabelOverrideManifestName()
    {
        const string repoUrl = "https://34-96-201-240.sslip.io:8443/repos/dutyflow-pro/trust-repo.json";
        var ct = TestContext.Current.CancellationToken;

        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-fallback-label-").FullName;
        try
        {
            var installDir = Path.Combine(tempRoot, "install");
            var dataDir = Path.Combine(tempRoot, "data");
            var builtInDir = Path.Combine(installDir, "Packs", "_official", "duties");
            var reposDir = Path.Combine(dataDir, "DutyFlowRepos");
            Directory.CreateDirectory(builtInDir);
            Directory.CreateDirectory(reposDir);

            WriteInstalledRepoPackage(
                reposDir,
                packageId: "dutyflow-pro-fallback-pack",
                displayName: "DutyFlow Pro Fallback Pack",
                sourceUrl: repoUrl,
                dutyKey: "d06haukke",
                territoryId: 1040u,
                cfcId: 6u,
                minLevel: 28,
                flowDisplayName: "Pro-Haukke",
                requiresTp: true);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            var entry = new DutyFlowRepositorySourceEntry
            {
                Url = repoUrl,
                Label = "dutyflow-pro",
                Enabled = true,
            };
            config.DutyFlow.RepositorySources.Add(entry);

            var world = new SimulatedCombatWorld();
            var host = new MockDalamudHost(world);
            var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""
                    {
                      "schemaVersion": 1,
                      "name": "DutyFlow Pro Official",
                      "packages": [{
                        "packageId": "dutyflow-pro-fallback-pack",
                        "version": "1.1.0",
                        "downloadUrl": "pkg.zip",
                        "sha256": "{{new string('a', 64)}}"
                      }]
                    }
                    """, Encoding.UTF8, "application/json"),
            });

            using var repoService = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler);
            await repoService.ProbeSourceAsync(repoUrl, ct);

            // 快照中 src.Label 仍保留旧短名 "dutyflow-pro"，同时清单已探查到 "DutyFlow Pro Official"。
            var probed = Assert.Single(repoService.Snapshot.Sources);
            Assert.Equal("dutyflow-pro", probed.Label);
            Assert.Equal("DutyFlow Pro Official", probed.Manifest?.Name);

            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);
            services.AddSingleton(RuntimePathLayout.Resolve(installDir, dataDir));
            services.AddSingleton(config);
            services.AddSingleton(repoService);

            using var provider = services.BuildServiceProvider();
            var duty = provider.GetRequiredService<DutyFlowService>();

            // 用户并未设置自定义备注（清空 entry.Label）：不得用快照中回退生成的 src.Label 压过 Manifest.Name。
            entry.Label = string.Empty;
            duty.GetAvailableFlows(forceReload: true);
            var manifestGroup = Assert.Single(duty.GetSourceGroups(), g => string.Equals(g.SourceId, $"repo:{repoUrl}", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("DutyFlow Pro Official", manifestGroup.DisplayName);

            // 用户设置了真实自定义备注时，自定义备注仍应优先于 Manifest.Name。
            entry.Label = "My Custom Flows";
            duty.GetAvailableFlows(forceReload: true);
            var customGroup = Assert.Single(duty.GetSourceGroups(), g => string.Equals(g.SourceId, $"repo:{repoUrl}", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("My Custom Flows", customGroup.DisplayName);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    public void Dispose()
    {
        _duty.StopCycle();
        _provider.Dispose();
        try { Directory.Delete(_tempRoot, recursive: true); } catch { }
    }

    private static void WriteDutyFlow(
        string dutiesRoot,
        string dutyKey,
        uint territoryId,
        uint cfcId,
        int minLevel,
        string displayName,
        bool requiresTp,
        string? scriptKey = null)
    {
        var dir = Path.Combine(dutiesRoot, dutyKey);
        Directory.CreateDirectory(dir);
        var doc = new DutyFlowDocument
        {
            TerritoryId = territoryId,
            ContentFinderConditionId = cfcId,
            DutyKey = dutyKey,
            DisplayName = displayName,
            MinLevel = minLevel,
            PartySize = 4,
            SupportsTrust = true,
            SupportsDutySupport = true,
            SupportsDutyFinder = true,
            RequiresDirectTeleport = requiresTp,
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 1f, 0f) },
                .. (scriptKey is not null
                    ? new[] { new DutyFlowNode { Id = "s1", Kind = DutyFlowNodeKind.Script, Position = new DutyFlowVector3(15f, 1f, 0f), ScriptKey = scriptKey, ScriptStep = "probe" } }
                    : Array.Empty<DutyFlowNode>())
            ]
        };
        File.WriteAllText(Path.Combine(dir, "flow.json"), JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument));
    }

    private static void WriteFlowScript(string path, string scriptKey, string marker)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $$"""
            public sealed class TestSourceScript : IDutyFlowScript
            {
                public string ScriptKey => "{{scriptKey}}";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.SkipTo("{{marker}}");
            }
            """);
    }

    private static void WriteInstalledRepoPackage(
        string reposRoot,
        string packageId,
        string displayName,
        string sourceUrl,
        string dutyKey,
        uint territoryId,
        uint cfcId,
        int minLevel,
        string flowDisplayName,
        bool requiresTp,
        string? scriptKey = null,
        string? scriptMarker = null)
    {
        var pkgDir = Path.Combine(reposRoot, packageId);
        var dutiesDir = Path.Combine(pkgDir, "duties");
        WriteDutyFlow(dutiesDir, dutyKey, territoryId, cfcId, minLevel, flowDisplayName, requiresTp, scriptKey);
        var scripts = new List<DutyFlowInstalledScriptEntry>();
        var scriptKeys = new List<string>();
        if (scriptKey is not null && scriptMarker is not null)
        {
            WriteFlowScript(Path.Combine(dutiesDir, dutyKey, "flow-script.cs"), scriptKey, scriptMarker);
            scripts.Add(new DutyFlowInstalledScriptEntry(scriptKey, dutyKey, $"duties/{dutyKey}/flow-script.cs"));
            scriptKeys.Add(scriptKey);
        }

        var meta = new DutyFlowInstalledMetadata(
            PackageId: packageId,
            DisplayName: displayName,
            Version: "1.1.0",
            SourceUrl: sourceUrl,
            Sha256: new string('a', 64),
            ContainsScripts: scripts.Count > 0,
            InstalledAtUtc: DateTimeOffset.UtcNow,
            Flows: [new DutyFlowInstalledFlowEntry(territoryId, dutyKey, cfcId, $"duties/{dutyKey}/flow.json", flowDisplayName)],
            Scripts: scripts,
            ScriptKeys: scriptKeys);
        File.WriteAllText(
            Path.Combine(pkgDir, DutyFlowPackageInstaller.SourceMetadataFileName),
            JsonSerializer.Serialize(meta, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
    }
}
