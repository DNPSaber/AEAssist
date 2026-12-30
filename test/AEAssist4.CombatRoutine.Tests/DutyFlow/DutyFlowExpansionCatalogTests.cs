using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>DutyFlow 资料片分组目录的等级回退、Lumina 覆盖、去重、排序、过滤与检索行为测试。</summary>
public sealed class DutyFlowExpansionCatalogTests
{
    private sealed class FakeMemApiData : IMemApiData
    {
        public Dictionary<uint, byte> ExVersions { get; } = [];
        public Dictionary<uint, string> CfcNames { get; } = [];
        public Dictionary<uint, string> TerritoryNames { get; } = [];
        public IReadOnlyList<DawnDutyInfo> DawnDuties { get; set; } = [];
        public int GetDawnSupportedDutiesCalls { get; private set; }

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
        public string? GetContentFinderConditionName(uint contentFinderConditionId) =>
            CfcNames.TryGetValue(contentFinderConditionId, out var name) ? name : null;
        public string? GetTerritoryDutyName(uint territoryId) =>
            TerritoryNames.TryGetValue(territoryId, out var name) ? name : null;
        public byte? GetTerritoryExVersion(uint territoryId) =>
            ExVersions.TryGetValue(territoryId, out var ex) ? ex : null;
        public IReadOnlyList<DawnDutyInfo> GetDawnSupportedDuties()
        {
            GetDawnSupportedDutiesCalls++;
            return DawnDuties;
        }
    }

    private static DutyFlowExpansionCatalog.LabelFormatter CreateFormatter() => new()
    {
        FormatHeader = static (ex, count) => $"EXP-{ex} ({count})",
        FormatModeTags = static doc =>
        {
            var parts = new List<string>(3);
            if (doc.SupportsDutySupport)
                parts.Add("S");
            if (doc.SupportsTrust)
                parts.Add("T");
            if (doc.SupportsDutyFinder)
                parts.Add("F");
            return parts.Count > 0 ? string.Join('/', parts) : "-";
        },
        NoFlowTag = "NoFlow",
    };

    private static DutyFlowDocument MakeFlow(
        uint territoryId,
        uint cfcId,
        string key,
        string displayName,
        int minLevel,
        bool support = true,
        bool trust = false,
        bool finder = true) => new()
    {
        TerritoryId = territoryId,
        ContentFinderConditionId = cfcId,
        DutyKey = key,
        DisplayName = displayName,
        MinLevel = minLevel,
        SupportsDutySupport = support,
        SupportsTrust = trust,
        SupportsDutyFinder = finder,
    };

    [Theory]
    [InlineData(1, 0)]
    [InlineData(28, 0)]
    [InlineData(50, 0)]
    [InlineData(51, 1)]
    [InlineData(60, 1)]
    [InlineData(61, 2)]
    [InlineData(70, 2)]
    [InlineData(71, 3)]
    [InlineData(80, 3)]
    [InlineData(81, 4)]
    [InlineData(90, 4)]
    [InlineData(91, 5)]
    [InlineData(100, 5)]
    public void ResolveExpansionFromMinLevelCoversAllSixExpansions(int minLevel, byte expected)
    {
        Assert.Equal(expected, DutyFlowExpansionCatalog.ResolveExpansionFromMinLevel(minLevel));
    }

    [Fact]
    public void ResolveExpansionPrefersLuminaExVersionOverMinLevelFallback()
    {
        var data = new FakeMemApiData();
        data.ExVersions[500] = 0;
        data.ExVersions[600] = 4;

        // Lumina 返回 0（2.0）时必须覆盖 MinLevel=95 的回退结果 5。
        Assert.Equal((byte)0, DutyFlowExpansionCatalog.ResolveExpansion(500, 95, data));
        // Lumina 返回 4（6.0）时必须覆盖 MinLevel=30 的回退结果 0。
        Assert.Equal((byte)4, DutyFlowExpansionCatalog.ResolveExpansion(600, 30, data));
        // 未提供 Lumina 数据时回退至 MinLevel。
        Assert.Equal((byte)3, DutyFlowExpansionCatalog.ResolveExpansion(700, 75, data));
    }

    [Fact]
    public void OrdersByExpansionMinLevelAndTerritoryIdAndDeduplicatesFlowsOverDawn()
    {
        var data = new FakeMemApiData
        {
            DawnDuties =
            [
                new DawnDutyInfo(101, 1002, "Dawn Duplicate Of Flow", 50),
                new DawnDutyInfo(102, 1004, "Dawn HW Duty", 53),
                new DawnDutyInfo(103, 1004, "Dawn Duplicate Territory", 53),
                new DawnDutyInfo(104, 1001, "Dawn Low ARR", 15),
            ],
        };
        data.CfcNames[200] = "Lumina Flow Name";

        var flows = new[]
        {
            MakeFlow(1003, 200, "dt_key", "Fallback Name", 100),
            MakeFlow(1002, 201, "arr_b", "ARR B", 50),
            MakeFlow(1002, 202, "arr_dup", "ARR Dup", 16),
            MakeFlow(1000, 203, "arr_a", "ARR A", 50),
        };

        var catalog = new DutyFlowExpansionCatalog();
        var formatter = CreateFormatter();
        var rebuilt = catalog.EnsureUpToDate(
            flows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: false,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter);

        Assert.True(rebuilt);
        Assert.Equal(5, catalog.MatchingDutyCount);
        Assert.Equal(
            [
                (DutyFlowExpansionCatalog.RowKind.Header, (byte)0, 0u, "EXP-0 (3)"),
                (DutyFlowExpansionCatalog.RowKind.DawnNoFlow, (byte)0, 1001u, "[Lv.15] Dawn Low ARR [NoFlow]##dawn-104"),
                (DutyFlowExpansionCatalog.RowKind.Flow, (byte)0, 1000u, "[Lv.50] ARR A [S/F]##flow-1000"),
                (DutyFlowExpansionCatalog.RowKind.Flow, (byte)0, 1002u, "[Lv.50] ARR B [S/F]##flow-1002"),
                (DutyFlowExpansionCatalog.RowKind.Header, (byte)1, 0u, "EXP-1 (1)"),
                (DutyFlowExpansionCatalog.RowKind.DawnNoFlow, (byte)1, 1004u, "[Lv.53] Dawn HW Duty [NoFlow]##dawn-102"),
                (DutyFlowExpansionCatalog.RowKind.Header, (byte)5, 0u, "EXP-5 (1)"),
                (DutyFlowExpansionCatalog.RowKind.Flow, (byte)5, 1003u, "[Lv.100] Lumina Flow Name [S/F]##flow-1003"),
            ],
            catalog.Rows.Select(static r => (r.Kind, r.ExVersion, r.TerritoryId, r.Label)).ToArray());

        // 稳态重复调用不重建。
        Assert.False(catalog.EnsureUpToDate(
            flows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: false,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter));
    }

    [Fact]
    public void FiltersByExpansionEntryModeFlowOnlyAndSearch()
    {
        var data = new FakeMemApiData
        {
            DawnDuties =
            [
                new DawnDutyInfo(301, 2001, "Holminster Dawn", 71),
            ],
        };
        var flows = new[]
        {
            MakeFlow(1040, 6, "sastasha", "Sastasha", 28, support: true, trust: false, finder: true),
            MakeFlow(837, 676, "holminster", "Holminster Switch", 71, support: true, trust: true, finder: true),
            MakeFlow(1193, 980, "vanguard", "Vanguard", 97, support: false, trust: true, finder: true),
        };

        var catalog = new DutyFlowExpansionCatalog();
        var formatter = CreateFormatter();

        // 指定资料片时隐藏分组标题，仅显示该资料片条目。
        catalog.EnsureUpToDate(flows, data, 3, filterOnlyWithFlow: false, filterMatchEntryMode: true, DutyEntryMode.Trust, string.Empty, "en", in formatter);
        Assert.All(catalog.Rows, static r => Assert.NotEqual(DutyFlowExpansionCatalog.RowKind.Header, r.Kind));
        Assert.Equal([837u, 2001u], catalog.Rows.Select(static r => r.TerritoryId).ToArray());

        // 仅显示有流程文件时隐藏 DawnNoFlow；按 Trust 过滤排除 Sastasha。
        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: true, DutyEntryMode.Trust, string.Empty, "en", in formatter);
        Assert.Equal([837u, 1193u], catalog.Rows.Where(static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow).Select(static r => r.TerritoryId).ToArray());

        // 关闭入口模式匹配后全部流程恢复可见。
        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: false, DutyEntryMode.Trust, string.Empty, "en", in formatter);
        Assert.Equal(3, catalog.MatchingDutyCount);

        // 搜索名称（不区分大小写）、dutyKey 与等级。
        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: false, DutyEntryMode.DutySupport, "HOLMINSTER", "en", in formatter);
        Assert.Equal([837u], catalog.Rows.Where(static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow).Select(static r => r.TerritoryId).ToArray());

        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: false, DutyEntryMode.DutySupport, "vanguard", "en", in formatter);
        Assert.Equal([1193u], catalog.Rows.Where(static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow).Select(static r => r.TerritoryId).ToArray());

        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: false, DutyEntryMode.DutySupport, "28", "en", in formatter);
        Assert.Equal([1040u], catalog.Rows.Where(static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow).Select(static r => r.TerritoryId).ToArray());

        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: false, DutyEntryMode.DutySupport, "lv.97", "en", in formatter);
        Assert.Equal([1193u], catalog.Rows.Where(static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow).Select(static r => r.TerritoryId).ToArray());

        catalog.EnsureUpToDate(flows, data, null, filterOnlyWithFlow: true, filterMatchEntryMode: false, DutyEntryMode.DutySupport, "no-such-duty", "en", in formatter);
        Assert.Empty(catalog.Rows);
        Assert.Equal(0, catalog.MatchingDutyCount);
    }

    [Fact]
    public void SkipsDawnSheetLookupWhenOnlyShowingFlowsAndLoadsLazilyWhenDisabled()
    {
        var data = new FakeMemApiData
        {
            DawnDuties =
            [
                new DawnDutyInfo(301, 2001, "Holminster Dawn", 71),
            ],
        };
        var flows = new[]
        {
            MakeFlow(1040, 6, "sastasha", "Sastasha", 28, support: true, trust: false, finder: true),
        };

        var catalog = new DutyFlowExpansionCatalog();
        var formatter = CreateFormatter();

        Assert.True(catalog.EnsureUpToDate(
            flows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: true,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter));
        Assert.Equal(0, data.GetDawnSupportedDutiesCalls);
        Assert.Single(catalog.Rows, static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow);

        // 取消「仅显示有流程文件」后应按需拉取 DawnContent 并显示无流程副本行。
        Assert.True(catalog.EnsureUpToDate(
            flows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: false,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter));
        Assert.Equal(1, data.GetDawnSupportedDutiesCalls);
        Assert.Contains(catalog.Rows, static r => r.Kind == DutyFlowExpansionCatalog.RowKind.DawnNoFlow && r.TerritoryId == 2001u);
    }

    [Fact]
    public void SourceScopingSeparatesIdsDisablesDawnFallbackForExtraSourcesAndInvalidatesOnSwitch()
    {
        var data = new FakeMemApiData
        {
            DawnDuties =
            [
                new DawnDutyInfo(301, 2001, "Holminster Dawn", 71),
            ],
        };
        var builtInFlows = new[]
        {
            MakeFlow(1040, 6, "haukke", "BuiltIn Haukke", 28),
        };
        var repoFlows = new[]
        {
            MakeFlow(1040, 6, "haukke", "Pro Haukke", 28),
        };

        var catalog = new DutyFlowExpansionCatalog();
        var formatter = CreateFormatter();

        // 1. 内置分组保留兼容 ID（##flow-1040 / ##df-cand-1040），并允许显示 DawnNoFlow。
        Assert.True(catalog.EnsureUpToDate(
            builtInFlows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: false,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter,
            sourceId: DutyFlowSourceGroup.BuiltInSourceId,
            allowDawnFallback: true));
        var builtInRow = Assert.Single(catalog.Rows, static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow);
        Assert.Equal(DutyFlowSourceGroup.BuiltInSourceId, builtInRow.SourceId);
        Assert.Equal("[Lv.28] BuiltIn Haukke [S/F]##flow-1040", builtInRow.Label);
        Assert.Equal("##df-cand-1040", builtInRow.CandidateButtonId);
        Assert.Contains(catalog.Rows, static r => r.Kind == DutyFlowExpansionCatalog.RowKind.DawnNoFlow);

        // 2. 切到第三方仓库分组时触发重建，附加来源后缀 ID 且禁用 DawnNoFlow 回退。
        Assert.True(catalog.EnsureUpToDate(
            repoFlows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: false,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter,
            sourceId: "repo:pro#v1",
            allowDawnFallback: false));
        var repoRow = Assert.Single(catalog.Rows, static r => r.Kind == DutyFlowExpansionCatalog.RowKind.Flow);
        Assert.Equal("repo:pro#v1", repoRow.SourceId);
        Assert.Equal("[Lv.28] Pro Haukke [S/F]##flow-1040-repo:pro_v1", repoRow.Label);
        Assert.Equal("##df-cand-1040-repo:pro_v1", repoRow.CandidateButtonId);
        Assert.DoesNotContain(catalog.Rows, static r => r.Kind == DutyFlowExpansionCatalog.RowKind.DawnNoFlow);

        // 3. 同来源重复调用零分配跳过重建。
        Assert.False(catalog.EnsureUpToDate(
            repoFlows,
            data,
            filterExpansion: null,
            filterOnlyWithFlow: false,
            filterMatchEntryMode: false,
            DutyEntryMode.DutySupport,
            search: string.Empty,
            languageKey: "en",
            in formatter,
            sourceId: "repo:pro#v1",
            allowDawnFallback: false));
    }

    [Fact]
    public void AutoLevelCandidateIndexDistinguishesSameTerritoryAcrossSources()
    {
        var plan = new AEAssist4.Config.DutyRunPlan
        {
            AutoLevelCandidates =
            [
                new AEAssist4.Config.DutyFlowAutoLevelCandidate { SourceId = DutyFlowSourceGroup.BuiltInSourceId, TerritoryId = 1040u, DutyKey = "haukke" },
                new AEAssist4.Config.DutyFlowAutoLevelCandidate { SourceId = "repo:pro", TerritoryId = 1040u, DutyKey = "haukke" },
            ],
        };

        Assert.Equal(0, DutyFlowModule.FindAutoLevelCandidateIndex(plan, DutyFlowSourceGroup.BuiltInSourceId, 1040u, "haukke"));
        Assert.Equal(1, DutyFlowModule.FindAutoLevelCandidateIndex(plan, "repo:pro", 1040u, "haukke"));
        Assert.False(DutyFlowModule.IsAutoLevelCandidate(plan, DutyFlowSourceGroup.CustomSourceId, 1040u, "haukke"));
    }
}
