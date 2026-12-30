using System.Globalization;
using System.Text;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本选择器资料片分组与检索目录：按 Lumina <c>ExVersion</c>（缺失时按最低等级回退）排序分组，
/// 在条件变更时重建缓存列表，保证 UI 绘制热路径零分配。
/// </summary>
public sealed class DutyFlowExpansionCatalog
{
    /// <summary>视图行类别：资料片分组标题、有流程副本或无流程支持副本。</summary>
    public enum RowKind : byte
    {
        /// <summary>资料片分组标题行。</summary>
        Header,

        /// <summary>有流程文件的可选副本行。</summary>
        Flow,

        /// <summary>仅来自 DawnContent 的无流程禁用副本行。</summary>
        DawnNoFlow,
    }

    /// <summary>缓存后的副本选择器显示行。</summary>
    public readonly struct SelectorRow
    {
        /// <summary>行类别。</summary>
        public readonly RowKind Kind;

        /// <summary>资料片版本编号（0=2.0，1=3.0，…，5=7.0）。</summary>
        public readonly byte ExVersion;

        /// <summary>副本地图 TerritoryId（分组标题为 0）。</summary>
        public readonly uint TerritoryId;

        /// <summary>任务搜索器 ContentFinderConditionId（分组标题为 0）。</summary>
        public readonly uint ContentFinderConditionId;

        /// <summary>最低进入等级（分组标题为 0）。</summary>
        public readonly int MinLevel;

        /// <summary>对应流程文档（仅 <see cref="RowKind.Flow"/> 非空）。</summary>
        public readonly DutyFlowDocument? Flow;

        /// <summary>解析后的副本显示名称。</summary>
        public readonly string Name;

        /// <summary>配置来源标识（内置为 <c>builtin</c>，其余为仓库/内容包/自定义来源；标题与无流程行为空串）。</summary>
        public readonly string SourceId;

        /// <summary>预格式化的 ImGui 显示与 ID 文本（含 <c>##</c> 后缀）。</summary>
        public readonly string Label;

        /// <summary>预格式化的候选列表快捷开关按钮 ID（仅 <see cref="RowKind.Flow"/> 非空，热路径零分配）。</summary>
        public readonly string CandidateButtonId;

        internal SelectorRow(
            RowKind kind,
            byte exVersion,
            uint territoryId,
            uint contentFinderConditionId,
            int minLevel,
            DutyFlowDocument? flow,
            string name,
            string sourceId,
            string label,
            string candidateButtonId)
        {
            Kind = kind;
            ExVersion = exVersion;
            TerritoryId = territoryId;
            ContentFinderConditionId = contentFinderConditionId;
            MinLevel = minLevel;
            Flow = flow;
            Name = name;
            SourceId = sourceId;
            Label = label;
            CandidateButtonId = candidateButtonId;
        }
    }

    /// <summary>供目录生成本地化行文案的回调集合。</summary>
    public readonly struct LabelFormatter
    {
        /// <summary>生成资料片分组标题（参数：资料片版本编号、组内可见副本数量）。</summary>
        public required Func<byte, int, string> FormatHeader { get; init; }

        /// <summary>生成流程入口模式标签文本（例如「辅助/常规」）。</summary>
        public required Func<DutyFlowDocument, string> FormatModeTags { get; init; }

        /// <summary>「无流程」状态标签文本。</summary>
        public required string NoFlowTag { get; init; }
    }

    private readonly struct CatalogEntry
    {
        public readonly bool IsFlow;
        public readonly byte ExVersion;
        public readonly uint TerritoryId;
        public readonly uint ContentFinderConditionId;
        public readonly int MinLevel;
        public readonly DutyFlowDocument? Flow;
        public readonly string Name;
        public readonly string DutyKey;
        public readonly string LevelToken;
        public readonly string SourceId;
        public readonly string DisplayLabel;
        public readonly string CandidateButtonId;

        public CatalogEntry(
            bool isFlow,
            byte exVersion,
            uint territoryId,
            uint contentFinderConditionId,
            int minLevel,
            DutyFlowDocument? flow,
            string name,
            string dutyKey,
            string levelToken,
            string sourceId,
            string displayLabel,
            string candidateButtonId)
        {
            IsFlow = isFlow;
            ExVersion = exVersion;
            TerritoryId = territoryId;
            ContentFinderConditionId = contentFinderConditionId;
            MinLevel = minLevel;
            Flow = flow;
            Name = name;
            DutyKey = dutyKey;
            LevelToken = levelToken;
            SourceId = sourceId;
            DisplayLabel = displayLabel;
            CandidateButtonId = candidateButtonId;
        }
    }

    private readonly List<CatalogEntry> _allEntries = [];
    private readonly List<SelectorRow> _rows = [];
    private readonly HashSet<uint> _seenTerritories = [];
    private readonly StringBuilder _labelBuilder = new(128);

    private bool _dirty = true;
    private IReadOnlyList<DutyFlowDocument>? _lastFlowsRef;
    private int _lastFlowsCount = -1;
    private IReadOnlyList<DawnDutyInfo>? _lastDawnRef;
    private int _lastDawnCount = -1;
    private bool _lastIncludedDawn;
    private string _lastSourceId = string.Empty;
    private byte? _lastFilterExpansion;
    private bool _lastFilterOnlyWithFlow;
    private bool _lastFilterMatchEntryMode;
    private DutyEntryMode _lastEntryMode;
    private string _lastSearch = string.Empty;
    private string _lastLanguageKey = string.Empty;
    private int _matchingDutyCount;

    /// <summary>当前过滤与分组后的可见行集合（稳态下零分配复用）。</summary>
    public IReadOnlyList<SelectorRow> Rows => _rows;

    /// <summary>当前过滤条件命中的副本总数（不含分组标题行）。</summary>
    public int MatchingDutyCount => _matchingDutyCount;

    /// <summary>标记底层数据源已更新，下次调用 <see cref="EnsureUpToDate"/> 时强制重建。</summary>
    public void Invalidate() => _dirty = true;

    /// <summary>按最低等级将副本映射到资料片版本编号（0=2.0，1=3.0，2=4.0，3=5.0，4=6.0，5=7.0）。</summary>
    public static byte ResolveExpansionFromMinLevel(int minLevel) => minLevel switch
    {
        <= 50 => 0,
        <= 60 => 1,
        <= 70 => 2,
        <= 80 => 3,
        <= 90 => 4,
        _ => 5,
    };

    /// <summary>优先读取 Lumina <c>TerritoryType.ExVersion</c>，缺失时按 <paramref name="minLevel"/> 回退。</summary>
    public static byte ResolveExpansion(uint territoryId, int minLevel, IMemApiData data)
        => data.GetTerritoryExVersion(territoryId) ?? ResolveExpansionFromMinLevel(minLevel);

    /// <summary>判断流程文档是否支持指定入口模式。</summary>
    public static bool SupportsMode(DutyFlowDocument doc, DutyEntryMode mode) => mode switch
    {
        DutyEntryMode.Trust => doc.SupportsTrust,
        DutyEntryMode.DutySupport => doc.SupportsDutySupport,
        DutyEntryMode.DutyFinder => doc.SupportsDutyFinder,
        _ => true,
    };

    /// <summary>
    /// 若数据源、筛选条件、搜索词或语言发生变化，则重建缓存行并返回 true；否则零分配直接返回 false。
    /// </summary>
    public bool EnsureUpToDate(
        IReadOnlyList<DutyFlowDocument> flows,
        IMemApiData data,
        byte? filterExpansion,
        bool filterOnlyWithFlow,
        bool filterMatchEntryMode,
        DutyEntryMode entryMode,
        string search,
        string languageKey,
        in LabelFormatter formatter)
        => EnsureUpToDate(
            flows,
            data,
            filterExpansion,
            filterOnlyWithFlow,
            filterMatchEntryMode,
            entryMode,
            search,
            languageKey,
            in formatter,
            sourceId: string.Empty,
            allowDawnFallback: true);

    /// <summary>
    /// 按指定配置来源更新并缓存副本选择行：支持内置与外部配置标签页隔离，稳态下零分配返回 false。
    /// </summary>
    public bool EnsureUpToDate(
        IReadOnlyList<DutyFlowDocument> flows,
        IMemApiData data,
        byte? filterExpansion,
        bool filterOnlyWithFlow,
        bool filterMatchEntryMode,
        DutyEntryMode entryMode,
        string search,
        string languageKey,
        in LabelFormatter formatter,
        string sourceId,
        bool allowDawnFallback)
    {
        var includeDawn = allowDawnFallback && !filterOnlyWithFlow;
        var dawnDuties = includeDawn ? data.GetDawnSupportedDuties() : Array.Empty<DawnDutyInfo>();
        var normalizedSearch = search ?? string.Empty;
        var normalizedLang = languageKey ?? string.Empty;
        var normalizedSourceId = string.IsNullOrWhiteSpace(sourceId) ? string.Empty : sourceId.Trim();

        var sourceChanged = _dirty
            || _lastIncludedDawn != includeDawn
            || !ReferenceEquals(_lastFlowsRef, flows)
            || _lastFlowsCount != flows.Count
            || !ReferenceEquals(_lastDawnRef, dawnDuties)
            || _lastDawnCount != dawnDuties.Count
            || !string.Equals(_lastSourceId, normalizedSourceId, StringComparison.Ordinal)
            || !string.Equals(_lastLanguageKey, normalizedLang, StringComparison.Ordinal);

        var filterChanged = sourceChanged
            || _lastFilterExpansion != filterExpansion
            || _lastFilterOnlyWithFlow != filterOnlyWithFlow
            || _lastFilterMatchEntryMode != filterMatchEntryMode
            || _lastEntryMode != entryMode
            || !string.Equals(_lastSearch, normalizedSearch, StringComparison.Ordinal);

        if (!filterChanged)
            return false;

        if (sourceChanged)
        {
            RebuildAllEntries(flows, dawnDuties, data, normalizedSourceId, in formatter);
            _dirty = false;
            _lastFlowsRef = flows;
            _lastFlowsCount = flows.Count;
            _lastDawnRef = dawnDuties;
            _lastDawnCount = dawnDuties.Count;
            _lastIncludedDawn = includeDawn;
            _lastSourceId = normalizedSourceId;
            _lastLanguageKey = normalizedLang;
        }

        RebuildRows(filterExpansion, filterOnlyWithFlow, filterMatchEntryMode, entryMode, normalizedSearch, in formatter);
        _lastFilterExpansion = filterExpansion;
        _lastFilterOnlyWithFlow = filterOnlyWithFlow;
        _lastFilterMatchEntryMode = filterMatchEntryMode;
        _lastEntryMode = entryMode;
        _lastSearch = normalizedSearch;
        return true;
    }

    private void RebuildAllEntries(
        IReadOnlyList<DutyFlowDocument> flows,
        IReadOnlyList<DawnDutyInfo> dawnDuties,
        IMemApiData data,
        string sourceId,
        in LabelFormatter formatter)
    {
        _allEntries.Clear();
        _seenTerritories.Clear();
        var useScopedSuffix = !string.IsNullOrEmpty(sourceId)
            && !string.Equals(sourceId, DutyFlowSourceGroup.BuiltInSourceId, StringComparison.OrdinalIgnoreCase);

        for (var i = 0; i < flows.Count; i++)
        {
            var doc = flows[i];
            if (!_seenTerritories.Add(doc.TerritoryId))
                continue;

            var name = data.GetContentFinderConditionName(doc.ContentFinderConditionId)
                ?? data.GetTerritoryDutyName(doc.TerritoryId)
                ?? (string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DutyKey : doc.DisplayName);
            var exVersion = ResolveExpansion(doc.TerritoryId, doc.MinLevel, data);
            var levelToken = string.Create(CultureInfo.InvariantCulture, $"Lv.{doc.MinLevel}");
            var tags = formatter.FormatModeTags(doc);
            var label = BuildFlowLabel(levelToken, name, tags, doc.TerritoryId, sourceId, useScopedSuffix);
            var candidateBtnId = BuildCandidateButtonId(doc.TerritoryId, sourceId, useScopedSuffix);

            _allEntries.Add(new CatalogEntry(
                isFlow: true,
                exVersion,
                doc.TerritoryId,
                doc.ContentFinderConditionId,
                doc.MinLevel,
                doc,
                name,
                doc.DutyKey ?? string.Empty,
                levelToken,
                sourceId,
                label,
                candidateBtnId));
        }

        for (var i = 0; i < dawnDuties.Count; i++)
        {
            var duty = dawnDuties[i];
            if (!_seenTerritories.Add(duty.TerritoryId))
                continue;

            var exVersion = ResolveExpansion(duty.TerritoryId, duty.MinLevel, data);
            var levelToken = string.Create(CultureInfo.InvariantCulture, $"Lv.{duty.MinLevel}");
            var label = BuildDawnLabel(levelToken, duty.Name, formatter.NoFlowTag, duty.ContentFinderConditionId);

            _allEntries.Add(new CatalogEntry(
                isFlow: false,
                exVersion,
                duty.TerritoryId,
                duty.ContentFinderConditionId,
                duty.MinLevel,
                flow: null,
                duty.Name,
                dutyKey: string.Empty,
                levelToken,
                sourceId: string.Empty,
                label,
                candidateButtonId: string.Empty));
        }

        _allEntries.Sort(static (left, right) =>
        {
            var exp = left.ExVersion.CompareTo(right.ExVersion);
            if (exp != 0)
                return exp;
            var lvl = left.MinLevel.CompareTo(right.MinLevel);
            return lvl != 0 ? lvl : left.TerritoryId.CompareTo(right.TerritoryId);
        });
    }

    private void RebuildRows(
        byte? filterExpansion,
        bool filterOnlyWithFlow,
        bool filterMatchEntryMode,
        DutyEntryMode entryMode,
        string search,
        in LabelFormatter formatter)
    {
        _rows.Clear();
        _matchingDutyCount = 0;

        var trimmedSearch = search.AsSpan().Trim();
        var hasSearch = !trimmedSearch.IsEmpty;
        var emitHeaders = !filterExpansion.HasValue;

        var hasOpenGroup = false;
        byte openGroupExVersion = 0;
        var openGroupHeaderIndex = -1;
        var openGroupCount = 0;
        var allSpan = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_allEntries);

        for (var i = 0; i < allSpan.Length; i++)
        {
            ref readonly var entry = ref allSpan[i];

            if (filterExpansion.HasValue && entry.ExVersion != filterExpansion.Value)
                continue;

            if (!entry.IsFlow)
            {
                if (filterOnlyWithFlow)
                    continue;
            }
            else if (filterMatchEntryMode && entry.Flow is not null && !SupportsMode(entry.Flow, entryMode))
            {
                continue;
            }

            if (hasSearch && !MatchesSearch(in entry, trimmedSearch))
                continue;

            if (emitHeaders && (!hasOpenGroup || openGroupExVersion != entry.ExVersion))
            {
                if (hasOpenGroup && openGroupHeaderIndex >= 0)
                    UpdateHeaderRow(openGroupHeaderIndex, openGroupExVersion, openGroupCount, in formatter);

                hasOpenGroup = true;
                openGroupExVersion = entry.ExVersion;
                openGroupHeaderIndex = _rows.Count;
                openGroupCount = 0;
                _rows.Add(new SelectorRow(RowKind.Header, entry.ExVersion, 0u, 0u, 0, null, string.Empty, string.Empty, string.Empty, string.Empty));
            }

            _rows.Add(new SelectorRow(
                entry.IsFlow ? RowKind.Flow : RowKind.DawnNoFlow,
                entry.ExVersion,
                entry.TerritoryId,
                entry.ContentFinderConditionId,
                entry.MinLevel,
                entry.Flow,
                entry.Name,
                entry.SourceId,
                entry.DisplayLabel,
                entry.CandidateButtonId));
            openGroupCount++;
            _matchingDutyCount++;
        }

        if (emitHeaders && hasOpenGroup && openGroupHeaderIndex >= 0)
            UpdateHeaderRow(openGroupHeaderIndex, openGroupExVersion, openGroupCount, in formatter);
    }

    private void UpdateHeaderRow(int headerIndex, byte exVersion, int count, in LabelFormatter formatter)
    {
        var headerText = formatter.FormatHeader(exVersion, count);
        _rows[headerIndex] = new SelectorRow(
            RowKind.Header,
            exVersion,
            0u,
            0u,
            0,
            null,
            headerText,
            string.Empty,
            headerText,
            string.Empty);
    }

    private static bool MatchesSearch(in CatalogEntry entry, ReadOnlySpan<char> query)
    {
        if (entry.Name.AsSpan().Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        if (entry.DutyKey.Length > 0 && entry.DutyKey.AsSpan().Contains(query, StringComparison.OrdinalIgnoreCase))
            return true;
        return entry.LevelToken.AsSpan().Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private string BuildFlowLabel(string levelToken, string name, string modeTags, uint territoryId, string sourceId, bool useScopedSuffix)
    {
        _labelBuilder.Clear();
        _labelBuilder.Append('[').Append(levelToken).Append("] ").Append(name);
        if (modeTags.Length > 0)
            _labelBuilder.Append(" [").Append(modeTags).Append(']');
        _labelBuilder.Append("##flow-").Append(territoryId.ToString(CultureInfo.InvariantCulture));
        if (useScopedSuffix)
        {
            _labelBuilder.Append('-');
            AppendSanitizedIdSegment(_labelBuilder, sourceId);
        }
        return _labelBuilder.ToString();
    }

    private string BuildCandidateButtonId(uint territoryId, string sourceId, bool useScopedSuffix)
    {
        _labelBuilder.Clear();
        _labelBuilder.Append("##df-cand-").Append(territoryId.ToString(CultureInfo.InvariantCulture));
        if (useScopedSuffix)
        {
            _labelBuilder.Append('-');
            AppendSanitizedIdSegment(_labelBuilder, sourceId);
        }
        return _labelBuilder.ToString();
    }

    private static void AppendSanitizedIdSegment(StringBuilder sb, string raw)
    {
        for (var i = 0; i < raw.Length; i++)
        {
            var ch = raw[i];
            sb.Append(ch == '#' ? '_' : ch);
        }
    }

    private string BuildDawnLabel(string levelToken, string name, string noFlowTag, uint cfcId)
    {
        _labelBuilder.Clear();
        _labelBuilder.Append('[').Append(levelToken).Append("] ").Append(name);
        _labelBuilder.Append(" [").Append(noFlowTag).Append(']');
        _labelBuilder.Append("##dawn-").Append(cfcId.ToString(CultureInfo.InvariantCulture));
        return _labelBuilder.ToString();
    }
}
