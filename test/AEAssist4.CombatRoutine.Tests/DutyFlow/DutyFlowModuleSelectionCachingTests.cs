using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>
/// 回归测试（Issue #324）：切到副本流程栏时不得触发食物全表扫描与全背包逐物品查询，
/// 官方内容包 flow 应直接指向真实包内文件（零临时目录复制），且重复切页复用已缓存的预览目录。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class DutyFlowModuleSelectionCachingTests
{
    private const uint OfficialTerritoryId = 1062u;
    private const uint OfficialConditionId = 27u;

    private sealed class CountingMemApiData(IMemApiData inner) : IMemApiData
    {
        public int GetFoodItemsCalls { get; private set; }
        public int TryGetFoodItemCalls { get; private set; }
        public Dictionary<uint, FoodItemInfo> FoodById { get; } = [];
        public bool UseDirectFoodLookup { get; set; }

        public string? GetActionName(uint actionId) => inner.GetActionName(actionId);
        public bool TryGetActionText(uint actionId, out string name, out string description, out string macro) =>
            inner.TryGetActionText(actionId, out name, out description, out macro);
        public string? GetItemName(uint itemId) => inner.GetItemName(itemId);
        public IReadOnlyList<PotionItemInfo> GetPotionItems() => inner.GetPotionItems();

        public IReadOnlyList<FoodItemInfo> GetFoodItems()
        {
            GetFoodItemsCalls++;
            return inner.GetFoodItems();
        }

        public FoodItemInfo? TryGetFoodItem(uint itemId)
        {
            TryGetFoodItemCalls++;
            if (UseDirectFoodLookup)
                return FoodById.TryGetValue(itemId, out var info) ? info : null;
            return inner.TryGetFoodItem(itemId);
        }
    }

    private sealed class CountingMemApiAction(IMemApiAction inner) : IMemApiAction
    {
        public int ReadItemStateCalls { get; private set; }
        public int TryCollectOwnedCalls { get; private set; }
        public bool SupportsInventoryCollect { get; set; }
        public HashSet<uint> OwnedIds { get; } = [];

        public float AnimationLock => inner.AnimationLock;
        public uint? SkillSpeed => inner.SkillSpeed;
        public uint? SpellSpeed => inner.SpellSpeed;
        public uint? CriticalHit => inner.CriticalHit;
        public uint? DirectHit => inner.DirectHit;
        public uint? Determination => inner.Determination;
        public bool IsUnlocked(uint spellId) => inner.IsUnlocked(spellId);
        public bool IsReady(uint spellId) => inner.IsReady(spellId);
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => inner.AreUseConditionsMet(spellId, targetSelf);
        public bool IsLevelEnough(uint spellId) => inner.IsLevelEnough(spellId);
        public bool IsActionOffCooldown(uint spellId) => inner.IsActionOffCooldown(spellId);
        public bool IsResourceSufficient(uint spellId) => inner.IsResourceSufficient(spellId);
        public float GetGCDDurationMs() => inner.GetGCDDurationMs();
        public float GetRemainingGCDMs() => inner.GetRemainingGCDMs();
        public float GetCooldownMs(uint spellId) => inner.GetCooldownMs(spellId);
        public float GetNextChargeMs(uint spellId) => inner.GetNextChargeMs(spellId);
        public TimeSpan GetRecastTime(uint spellId) => inner.GetRecastTime(spellId);
        public uint CurrentCharges(uint spellId) => inner.CurrentCharges(spellId);
        public int MaxCharges(uint spellId) => inner.MaxCharges(spellId);
        public uint CheckActionChange(uint spellId) => inner.CheckActionChange(spellId);
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget target) => inner.CheckActionRange(spellId, target);
        public float GetActionRange(uint spellId) => inner.GetActionRange(spellId);
        public ushort? RecastGroup(uint spellId) => inner.RecastGroup(spellId);
        public uint CurrentCastingActionId() => inner.CurrentCastingActionId();
        public long GetCastTimeMs(uint spellId) => inner.GetCastTimeMs(spellId);
        public ActionSequenceRead ReadActionSequence() => inner.ReadActionSequence();
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target) =>
            inner.TryUseAction(actionId, actionKind, target);

        public ItemStateRead ReadItemState(uint itemId)
        {
            ReadItemStateCalls++;
            return inner.ReadItemState(itemId);
        }

        public bool TryCollectOwnedInventoryItemIds(ISet<uint> destination)
        {
            TryCollectOwnedCalls++;
            if (!SupportsInventoryCollect)
                return false;
            destination.Clear();
            foreach (var id in OwnedIds)
                destination.Add(id);
            return true;
        }
    }

    private static (string OfficialPackDir, RuntimePathLayout Layout) CreateOfficialPackFixture(string tempRoot)
    {
        var installDir = Path.Combine(tempRoot, "installedPlugins", "AEAssist4", "1.7.0.0");
        var configDir = Path.Combine(tempRoot, "pluginConfigs", "AEAssist4");
        Directory.CreateDirectory(configDir);

        var officialPackDir = Path.Combine(installDir, "Packs", "_official");
        var officialFlowRel = "duties/d26snowcloak/flow.json";
        var officialFlowJson = """
            {
              "schemaVersion": 1,
              "territoryId": 1062,
              "contentFinderConditionId": 27,
              "dutyKey": "d26snowcloak",
              "displayName": "Official Snowcloak",
              "minLevel": 50,
              "partySize": 4,
              "nodes": [
                { "id": "official_pull", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 } }
              ]
            }
            """;
        var flowSha256 = ContentPackTestFixtures.WriteFile(officialPackDir, officialFlowRel, officialFlowJson);
        ContentPackTestFixtures.WritePackV2(officialPackDir, "_official", "official", "_official",
        [
            ContentPackTestFixtures.Entry("d26snowcloak", ContentPackRoles.Flow, "default", "bundle", officialFlowRel, flowSha256, e =>
            {
                e["territoryId"] = OfficialTerritoryId;
                e["cfcId"] = OfficialConditionId;
            }),
        ]);

        return (officialPackDir, RuntimePathLayout.Resolve(installDir, configDir));
    }

    private static void WriteCustomFlow(string dir, uint territoryId, string dutyKey, string displayName)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, $"{territoryId}.flow.json"),
            $$"""
            {
              "schemaVersion": 1,
              "territoryId": {{territoryId}},
              "contentFinderConditionId": 1,
              "dutyKey": "{{dutyKey}}",
              "displayName": "{{displayName}}",
              "minLevel": 50,
              "partySize": 4,
              "nodes": [
                { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 } }
              ]
            }
            """);
    }

    [Fact]
    public void OnSelectedSkipsFoodScanUsesRealPackPathAndReusesPreviewCatalog()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-mod-cache-").FullName;
        try
        {
            var (officialPackDir, layout) = CreateOfficialPackFixture(tempRoot);
            var world = new SimulatedCombatWorld();
            world.SetHeader(OfficialTerritoryId, 1);
            world.SetPlayer(world.Player with { Level = 50, PositionYalms = new Vector3(1f, 1f, 0f) });
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            services.AddSingleton(config);
            services.AddSingleton(layout);
            using var provider = services.BuildServiceProvider();

            var dataProxy = new CountingMemApiData(provider.GetRequiredService<IMemApiData>());
            var actionProxy = new CountingMemApiAction(provider.GetRequiredService<IMemApiAction>());
            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var module = new DutyFlowModule(
                config,
                host.PluginInterface,
                dutyService,
                provider.GetRequiredService<MovementArbiter>(),
                dataProxy,
                actionProxy,
                provider.GetRequiredService<IMemApiIcon>(),
                provider.GetRequiredService<IMemApiTextures>(),
                provider.GetRequiredService<IClock>());

            module.OnSelected();
            Assert.True(dutyService.WaitForPendingPreviewFlows());
            var versionAfterFirst = dutyService.PreviewCatalogVersion;
            Assert.False(dutyService.IsPreviewFlowsLoading);
            var meta = dutyService.GetActiveDocumentMeta();
            Assert.NotNull(meta);
            var expectedRealPath = Path.GetFullPath(Path.Combine(officialPackDir, "duties", "d26snowcloak", "flow.json"));
            Assert.Equal(expectedRealPath, meta.Value.FilePath);
            Assert.DoesNotContain("ae4-flow-overlay-", meta.Value.FilePath, StringComparison.OrdinalIgnoreCase);

            // 连续多次切页不应触发食物表全表扫描、逐物品背包查询或后台重载，也不应递增预览目录版本号。
            module.OnSelected();
            module.OnSelected();
            Assert.False(dutyService.IsPreviewFlowsLoading);
            Assert.Equal(0, dataProxy.GetFoodItemsCalls);
            Assert.Equal(0, actionProxy.ReadItemStateCalls);
            Assert.Equal(0, actionProxy.TryCollectOwnedCalls);
            Assert.Equal(versionAfterFirst, dutyService.PreviewCatalogVersion);

            // 切换 CustomFlowsDirectory 后再次切页应异步切换到新目录。
            var customDir = Path.Combine(tempRoot, "custom-flows");
            WriteCustomFlow(customDir, 9998u, "custom_duty", "Custom Duty");
            config.DutyFlow.CustomFlowsDirectory = customDir;

            module.OnSelected();
            Assert.True(dutyService.WaitForPendingPreviewFlows());
            var switched = Assert.Single(dutyService.GetCachedAvailableFlows());
            Assert.Equal(9998u, switched.TerritoryId);
            Assert.Equal("Custom Duty", switched.DisplayName);
            Assert.True(dutyService.PreviewCatalogVersion > versionAfterFirst);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData(45u, 3, true)]  // 矿泉水、低地葡萄等经验食材
    [InlineData(45u, 0, false)] // 没有经验加成的食材
    [InlineData(46u, 4, true)]  // 柑橘气泡水
    [InlineData(46u, 0, true)]  // 读不到加成时仍保留食品
    [InlineData(63u, 3, false)] // 其他类别不能仅凭加成值进入列表
    public void FoodPickerKeepsMealsAndIncludesOnlyExpGrantingIngredients(uint category, byte bonus, bool expected)
    {
        Assert.Equal(expected, MemApiData.IsSelectableFood(category, bonus));
    }

    [Fact]
    public void RefreshOwnedFoodsUsesSinglePassInventoryCollectWithoutFullFoodSheetScan()
    {
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-food-collect-").FullName;
        try
        {
            var (_, layout) = CreateOfficialPackFixture(tempRoot);
            var world = new SimulatedCombatWorld();
            world.SetHeader(OfficialTerritoryId, 1);
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            services.AddSingleton(config);
            services.AddSingleton(layout);
            using var provider = services.BuildServiceProvider();

            var dataProxy = new CountingMemApiData(provider.GetRequiredService<IMemApiData>())
            {
                UseDirectFoodLookup = true,
            };
            dataProxy.FoodById[5001u] = new FoodItemInfo(5001u, "Low Food", 640);
            dataProxy.FoodById[5002u] = new FoodItemInfo(5002u, "High Food", 770);

            var actionProxy = new CountingMemApiAction(provider.GetRequiredService<IMemApiAction>())
            {
                SupportsInventoryCollect = true,
            };
            actionProxy.OwnedIds.Add(5001u);
            actionProxy.OwnedIds.Add(5002u);
            actionProxy.OwnedIds.Add(9999u); // 非食物物品

            var module = new DutyFlowModule(
                config,
                host.PluginInterface,
                provider.GetRequiredService<DutyFlowService>(),
                provider.GetRequiredService<MovementArbiter>(),
                dataProxy,
                actionProxy,
                provider.GetRequiredService<IMemApiIcon>(),
                provider.GetRequiredService<IMemApiTextures>(),
                provider.GetRequiredService<IClock>());

            // 触发内部 RefreshOwnedFoods 路径（模拟展开食物下拉框）。
            var refreshMethod = typeof(DutyFlowModule).GetMethod(
                "RefreshOwnedFoods",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(refreshMethod);
            refreshMethod.Invoke(module, null);

            Assert.Equal(1, actionProxy.TryCollectOwnedCalls);
            Assert.Equal(0, actionProxy.ReadItemStateCalls);
            Assert.Equal(0, dataProxy.GetFoodItemsCalls);
            Assert.Equal(3, dataProxy.TryGetFoodItemCalls);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void EnteringFlowDutyLoadsOnlySingleTerritoryFlowWhileUiRefreshLoadsFullCatalog()
    {
        var repoRoot = ContentAuditFixtures.FindRepoRoot();
        var officialPacksDir = Path.Combine(repoRoot, "data", "packs");
        var officialPackDir = Path.Combine(officialPacksDir, "_official");
        var tempRoot = Directory.CreateTempSubdirectory("ae4-df-lazy-single-").FullName;
        try
        {
            var layout = new RuntimePathLayout(
                RuntimeRoot: tempRoot,
                CoreDirectory: AppContext.BaseDirectory,
                ResourcesDirectory: tempRoot,
                AcrRootDirectory: Path.Combine(tempRoot, "ACR"),
                TimelineSkillsDirectory: Path.Combine(tempRoot, "TimelineSkills"),
                LogDirectory: Path.Combine(tempRoot, "Log"),
                PacksDirectory: Path.Combine(tempRoot, "Packs"),
                BundledAcrRootDirectory: null,
                ToolsDirectory: null,
                DataRootDirectory: tempRoot,
                BundledPacksDirectory: officialPacksDir);

            ContentPackLocator.InvalidateCache();
            Assert.True(ContentPackLocator.TryCreate(officialPackDir, out var resolver));
            Assert.Equal(0, resolver.LoadedDutyIndexCount);
            Assert.Equal(0, resolver.LoadedBucketCount);
            Assert.Equal(0, resolver.LoadedJobShardCount);

            var world = new SimulatedCombatWorld();
            world.SetHeader(1036u, 1); // Sastasha (ARR flow duty)
            world.SetPlayer(world.Player with { Level = 18, PositionYalms = new Vector3(1f, 1f, 0f) });
            using var host = new MockDalamudHost(world);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, world);

            var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
            services.AddSingleton(config);
            services.AddSingleton(layout);
            using var provider = services.BuildServiceProvider();

            var dutyService = provider.GetRequiredService<DutyFlowService>();
            var runtimeCatalog = provider.GetRequiredService<DutyFlowCatalog>();

            // 1) 进本触发 3D 路点预览（Sastasha 1036）：仅按 territoryId 惰性加载 1 份流程、≤1 个 L1 桶、0 个 L2 职业分片。
            Assert.True(dutyService.TryGetVisualNodes(1036u, out var sastashaNodes, out var isDraft));
            Assert.False(isDraft);
            Assert.NotEmpty(sastashaNodes);
            var previewAfterSingle = dutyService.GetCachedAvailableFlows();
            var singleDoc = Assert.Single(previewAfterSingle);
            Assert.Equal(1036u, singleDoc.TerritoryId);
            Assert.Equal("d01sastasha", singleDoc.DutyKey);
            Assert.Equal(0, resolver.LoadedDutyIndexCount);
            Assert.Equal(1, resolver.LoadedBucketCount);
            Assert.Equal(0, resolver.LoadedJobShardCount);

            // 2) 非流程区域（129 利姆萨·罗敏萨）：不加载任何额外 L1 桶或 L2 分片。
            Assert.False(dutyService.TryGetVisualNodes(129u, out var townNodes, out _));
            Assert.Empty(townNodes);
            Assert.Equal(1, resolver.LoadedBucketCount);
            Assert.Equal(0, resolver.LoadedJobShardCount);

            // 3) 指定副本模式启动循环（SpecificDuty = 1036）：主运行目录仅加载单份流程，绝不拉起全量 76 份或任何 L2 分片。
            var runPlan = config.DutyFlow.GetActiveRunPlan();
            runPlan.SelectionMode = DutySelectionMode.SpecificDuty;
            runPlan.TargetTerritoryId = 1036u;
            runPlan.TargetConditionId = 4u;
            dutyService.StartCycle();
            var runtimeSingle = Assert.Single(runtimeCatalog.Documents);
            Assert.Equal(1036u, runtimeSingle.TerritoryId);
            Assert.Equal(1, resolver.LoadedBucketCount);
            Assert.Equal(0, resolver.LoadedJobShardCount);
            dutyService.StopCycle();

            // 4) UI 显式刷新可用流程列表：按需物化全部 76 份流程，且仍不加载任何 L2 职业轴分片。
            var allFlows = dutyService.GetAvailableFlows();
            Assert.Equal(76, allFlows.Count);
            Assert.Equal(0, resolver.LoadedJobShardCount);
            Assert.False(Directory.Exists(Path.Combine(tempRoot, "Packs")));
        }
        finally
        {
            ContentPackLocator.InvalidateCache();
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }
}
