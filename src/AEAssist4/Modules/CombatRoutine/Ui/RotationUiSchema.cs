using System.Collections.ObjectModel;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Ui;

// 声明面（schema）：RotationUiService 的无状态 static partial（校验、冻结、窗格合成、依赖求值与首次 reconcile）。
public sealed partial class RotationUiService
{
    internal static void ValidateDefinition(RotationUi definition, IReadOnlySet<string> commands)
    {
        var all = definition.Controls.Concat(definition.Settings).ToArray();
        if (all.Any(x => string.IsNullOrWhiteSpace(x.Key) || string.IsNullOrWhiteSpace(x.LabelKey) || (x.ShortLabelKey is not null && string.IsNullOrWhiteSpace(x.ShortLabelKey))) || all.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != all.Length || all.Any(x => !ValidateComponent(x))) throw new ArgumentException("Invalid authoring UI schema.", nameof(definition));
        if (definition.Changelog.Any(c => string.IsNullOrWhiteSpace(c.Version) || string.IsNullOrWhiteSpace(c.Date) || string.IsNullOrWhiteSpace(c.TitleKey) || c.ItemKeys.Any(string.IsNullOrWhiteSpace)))
            throw new ArgumentException("Invalid rotation UI changelog.", nameof(definition));
        var requests = definition.PriorityRequests.Select(x => x.SourceKey).ToHashSet(StringComparer.Ordinal);
        // 绑定能指向的目标名：命令（外部触发 ACR 代码）、mutation（声明式偏好）、请求模板（声明式动作）。
        // 没有 plan——外部名字写不进 plan key，plan 只能由 ACR 自己的代码按 key 请求。
        var mutations = definition.Mutations.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        // 预设也是绑定能指向的目标名：按钮/热键按预设键引用它，派发时逐个应用它引用的 mutation。
        var presets = definition.Presets.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        if (definition.SchemaVersion <= 0 || requests.Count != definition.PriorityRequests.Count || HasDependencyCycle(all) || definition.Settings.Any(x => x.Kind == UiControlKind.Button) || InvalidHotkeys(definition, commands, mutations, requests, presets) || definition.Hotkeys.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != definition.Hotkeys.Count || InvalidButtonBindings(definition, commands, mutations, requests, presets) || InvalidPresets(definition) || InvalidMutations(definition, all) || definition.Mutations.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != definition.Mutations.Count) throw new ArgumentException("Invalid UI binding.", nameof(definition));
        // 窗格单独校验、单独报错：错误消息里要带上出问题的键（作者要能一次改对），
        // 而上面那批"形状不对"共用一句话就够了。
        ValidatePanes(definition);
    }

    // 浮层窗格同步校验：在 CreateSession 同步拒绝非法键、未知种类或错位引用。
    private static void ValidatePanes(RotationUi definition)
    {
        if (definition.Panes.Count == 0)
            return;

        var controls = definition.Controls.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var hotkeys = definition.Hotkeys.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        var paneKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pane in definition.Panes)
        {
            // 空白 key 也算不唯一的一种：它既进不了布局存档，也当不了 ImGui 窗口 ID。
            if (string.IsNullOrWhiteSpace(pane.Key))
                throw new ArgumentException("Overlay pane key is required.", nameof(definition));
            if (!paneKeys.Add(pane.Key))
                throw new ArgumentException($"Overlay pane key is declared twice: {pane.Key}", nameof(definition));
            // 新枚举值忘了在这里加一支时不能静默放行（下面两个分支只覆盖已定义的两个值）。
            if (!Enum.IsDefined(pane.Kind))
                throw new ArgumentException($"Overlay pane has an unknown kind: {pane.Key}", nameof(definition));

            var itemKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var itemKey in pane.ItemKeys)
            {
                // 同一格里出现两次的键就是两个一样的按钮：点哪个都一样，用户以为其中一个坏了。
                if (!itemKeys.Add(itemKey))
                    throw new ArgumentException($"Overlay pane lists the same item twice: {pane.Key} -> {itemKey}", nameof(definition));
                // 先判"串了列表"再判"键不存在"：一条真热键被写进开关窗，与一个谁都不认识的键，
                // 是两种不同的作者错误，修法不同（前者换类别，后者补声明），所以不合并成一句。
                if (pane.Kind == OverlayPaneKind.Controls)
                {
                    if (hotkeys.Contains(itemKey))
                        throw new ArgumentException($"Overlay pane is a controls pane but lists a hotkey: {pane.Key} -> {itemKey}", nameof(definition));
                    if (!controls.Contains(itemKey))
                        throw new ArgumentException($"Overlay pane references an unknown control: {pane.Key} -> {itemKey}", nameof(definition));
                }
                else
                {
                    if (controls.Contains(itemKey))
                        throw new ArgumentException($"Overlay pane is a hotkeys pane but lists a control: {pane.Key} -> {itemKey}", nameof(definition));
                    if (!hotkeys.Contains(itemKey))
                        throw new ArgumentException($"Overlay pane references an unknown hotkey: {pane.Key} -> {itemKey}", nameof(definition));
                }
            }
            var hiddenKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var hiddenKey in pane.DefaultHiddenKeys)
            {
                if (!hiddenKeys.Add(hiddenKey))
                    throw new ArgumentException($"Overlay pane lists the same default-hidden item twice: {pane.Key} -> {hiddenKey}", nameof(definition));
                if (!itemKeys.Contains(hiddenKey))
                    throw new ArgumentException($"Overlay pane default-hidden item is not in ItemKeys: {pane.Key} -> {hiddenKey}", nameof(definition));
            }
        }
    }

    // 合成窗格的固定键。作者声明了窗格就用作者那份；没声明时宿主补两个，所以"没声明窗格的 ACR
    // 也立刻有浮层可用"（这是宿主侧兜底，不是 ABI 承诺）。这两个名字会进布局存档，**不许跟着界面文案改**。
    internal const string SynthesizedControlsPaneKey = "controls";
    internal const string SynthesizedHotkeysPaneKey = "hotkeys";

    // 默认窗格只收作者的布尔开关和热键。框架开关追加到每个 ACR 的主 Controls 窗。
    // 自定义窗格中优先复用标准键，其次用第一个 Controls 窗。保留布局使用的原窗格键。
    internal static IReadOnlyList<OverlayPane> BuildOverlayPanes(RotationUi ui)
    {
        var frameworkKeys = FrameworkCombatToggle.All.Select(toggle => toggle.OverlayKey(ui.Controls, ui.Hotkeys)).ToArray();
        var defaultHiddenFrameworkKeys = FrameworkCombatToggle.All
            .Where(toggle => toggle.DefaultHidden)
            .Select(toggle => toggle.OverlayKey(ui.Controls, ui.Hotkeys))
            .ToArray();
        if (ui.Panes.Count == 0)
        {
            var toggleKeys = ui.Controls.Where(x => x.Kind == UiControlKind.Toggle).Select(x => x.Key).ToArray();
            return Array.AsReadOnly(new[]
            {
                new OverlayPane(
                    SynthesizedControlsPaneKey,
                    string.Empty,
                    OverlayPaneKind.Controls,
                    Array.AsReadOnly(toggleKeys.Concat(frameworkKeys).ToArray()))
                {
                    DefaultHiddenKeys = Array.AsReadOnly(toggleKeys.Concat(defaultHiddenFrameworkKeys).Distinct(StringComparer.Ordinal).ToArray()),
                },
                new OverlayPane(
                    SynthesizedHotkeysPaneKey,
                    string.Empty,
                    OverlayPaneKind.Hotkeys,
                    Array.AsReadOnly(ui.Hotkeys.Select(x => x.Key).ToArray())),
            });
        }

        var panes = ui.Panes.ToList();
        var controlsIndex = panes.FindIndex(pane => pane.Kind == OverlayPaneKind.Controls && pane.Key == SynthesizedControlsPaneKey);
        if (controlsIndex < 0)
            controlsIndex = panes.FindIndex(pane => pane.Kind == OverlayPaneKind.Controls);
        if (controlsIndex >= 0)
        {
            var controls = panes[controlsIndex];
            panes[controlsIndex] = new OverlayPane(controls.Key, controls.TitleKey, controls.Kind,
                Array.AsReadOnly(controls.ItemKeys.Concat(frameworkKeys).ToArray()), controls.DefaultPerRow)
            {
                DefaultHiddenKeys = Array.AsReadOnly(controls.DefaultHiddenKeys.Concat(defaultHiddenFrameworkKeys).Distinct(StringComparer.Ordinal).ToArray()),
            };
        }
        else
        {
            var key = SynthesizedControlsPaneKey;
            for (var suffix = 1; panes.Exists(pane => pane.Key == key); suffix++)
                key = $"{SynthesizedControlsPaneKey}.{suffix}";
            panes.Add(new OverlayPane(key, string.Empty, OverlayPaneKind.Controls, Array.AsReadOnly(frameworkKeys))
            {
                DefaultHiddenKeys = Array.AsReadOnly(defaultHiddenFrameworkKeys),
            });
        }
        return panes.AsReadOnly();
    }
    private static bool Resolve(Binding binding, IReadOnlySet<string> commands, IReadOnlySet<string> mutations, IReadOnlySet<string> requests, IReadOnlySet<string> presets)
        => !string.IsNullOrWhiteSpace(binding.Name) && binding.Kind switch
        {
            BindingKind.Command => commands.Contains(binding.Name)
                || FrameworkHostCommands.IsCommand(binding.Name),
            BindingKind.Mutation => mutations.Contains(binding.Name)
                || FrameworkBurst.IsMutation(binding.Name)
                || FrameworkInterrupt.IsMutation(binding.Name)
                || FrameworkAoe.IsMutation(binding.Name),
            BindingKind.Preset => presets.Contains(binding.Name),
            BindingKind.PriorityRequest => requests.Contains(binding.Name),
            // 未知档一律 false：新枚举值忘了在这里加一支，就会在 CreateSession 抛而不是静默放行。
            _ => false
        };
    private static bool InvalidHotkeys(RotationUi definition, IReadOnlySet<string> commands, IReadOnlySet<string> mutations, IReadOnlySet<string> requests, IReadOnlySet<string> presets)
    {
        return definition.Hotkeys.Any(x =>
            string.IsNullOrWhiteSpace(x.Key) || string.IsNullOrWhiteSpace(x.LabelKey)
            || x.DefaultChord.KeyCode <= 0 || !Enum.IsDefined(x.ConsumePolicy)
            || x.RepeatDelayMs < 0 || x.RepeatDelayMs > 60_000
            || x.RepeatIntervalMs < 0 || x.RepeatIntervalMs > 60_000
            || InvalidIconFile(x.IconFile)
            || !Resolve(x.Binding, commands, mutations, requests, presets));
    }
    private static readonly System.Buffers.SearchValues<char> InvalidIconPathChars = System.Buffers.SearchValues.Create(Path.GetInvalidPathChars());

    // 图标路径只允许 `Resources/` 下的相对路径：绝对路径（含 Windows/POSIX 前缀）、盘符/URI、空字符与 `..` 路径段都会在声明阶段拒绝。
    // 允许文件名本身包含 `..`（如 `icon..v2.png`），仅拒绝真正的父目录段。
    private static bool InvalidIconFile(string? iconFile)
    {
        if (string.IsNullOrEmpty(iconFile))
            return false;

        if (iconFile[0] is '/' or '\\'
            || iconFile.Contains(':', StringComparison.Ordinal)
            || iconFile.Contains('\0', StringComparison.Ordinal)
            || iconFile.AsSpan().IndexOfAny(InvalidIconPathChars) >= 0
            || Path.IsPathRooted(iconFile))
            return true;

        var span = iconFile.AsSpan();
        while (!span.IsEmpty)
        {
            var sep = span.IndexOfAny('/', '\\');
            var segment = sep < 0 ? span : span[..sep];
            if (segment.SequenceEqual(".."))
                return true;
            if (sep < 0)
                break;
            span = span[(sep + 1)..];
        }

        return false;
    }
    private static bool InvalidButtonBindings(RotationUi definition, IReadOnlySet<string> commands, IReadOnlySet<string> mutations, IReadOnlySet<string> requests, IReadOnlySet<string> presets)
    {
        return definition.Controls.Where(x => x.Kind == UiControlKind.Button)
            .Any(x => x.Binding is null || !Resolve(x.Binding.Value, commands, mutations, requests, presets));
    }
    // 预设引用的是 mutation 键，而 mutation 又指着一个已声明的控件——两跳都必须真的落得上。
    // 少查一跳的症状是"按下去安静地少改几个设置"，而声明面与界面都不会报错。
    private static bool InvalidPresets(RotationUi definition)
    {
        var mutations = definition.Mutations.Select(x => x.Key).ToHashSet(StringComparer.Ordinal);
        return definition.Presets.Any(preset =>
            string.IsNullOrWhiteSpace(preset.Key)
            || preset.MutationKeys.Count == 0
            || preset.MutationKeys.Any(key => !mutations.Contains(key)))
            || definition.Presets.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() != definition.Presets.Count;
    }
    private static bool InvalidMutations(RotationUi definition, UiControl[] all)
    {
        return definition.Mutations.Any(x =>
            string.IsNullOrWhiteSpace(x.Key)
            || !all.Any(c => c.Key == x.SettingKey && ValidateValue(c, x.Value)));
    }
    private static bool ValidateComponent(UiControl definition) => Enum.IsDefined(definition.Kind) && definition.Step >= 0 && (definition.Kind == UiControlKind.Button ? definition.Binding is not null && definition.Options.Count == 0 : ValidateValue(definition, definition.DefaultValue));
    internal static bool ValidateValue(UiControl d, SettingValue value) => d.Kind switch { UiControlKind.Toggle => value.Kind == SettingValueKind.Bool && d.Options.Count == 0, UiControlKind.Select => value.Kind == SettingValueKind.OptionKey && ValidOptions(d) && d.Options.Any(x => x.Key == value.Text), UiControlKind.Slider => value.Kind == SettingValueKind.FiniteDouble && ValidBounds(d, value.Number), UiControlKind.Integer => value.Kind == SettingValueKind.Int64 && ValidBounds(d, value.Integer), UiControlKind.Text => value.Kind == SettingValueKind.Text && d.Options.Count == 0, UiControlKind.OrderedUniqueList => value.Kind == SettingValueKind.OrderedUniqueList && value.Items is { } items && d.Capacity > 0 && items.Count <= d.Capacity && items.Distinct(StringComparer.Ordinal).Count() == items.Count && items.All(item => d.Options.Any(x => x.Key == item)), UiControlKind.StructuredList => value.Kind == SettingValueKind.CustomOpenerSteps && value.OpenerSteps is { } steps && d.Capacity > 0 && steps.Count <= d.Capacity && steps.Select(x => x.StepKey).Distinct(StringComparer.Ordinal).Count() == steps.Count && steps.All(x => d.Options.Any(o => o.Key == x.ActionKey)), _ => false };
    private static bool ValidOptions(UiControl d) => d.Options.Count > 0 && d.Options.All(x => !string.IsNullOrWhiteSpace(x.Key) && !string.IsNullOrWhiteSpace(x.LabelKey)) && d.Options.Select(x => x.Key).Distinct(StringComparer.Ordinal).Count() == d.Options.Count;
    private static bool ValidBounds(UiControl d, double value) => d.Options.Count == 0 && double.IsFinite(d.Minimum) && double.IsFinite(d.Maximum) && double.IsFinite(d.Step) && d.Minimum <= d.Maximum && d.Minimum <= value && value <= d.Maximum;
    private static SettingValueKind ExpectedKind(UiControlKind kind) => kind switch { UiControlKind.Toggle => SettingValueKind.Bool, UiControlKind.Select => SettingValueKind.OptionKey, UiControlKind.Slider => SettingValueKind.FiniteDouble, UiControlKind.Text => SettingValueKind.Text, UiControlKind.Integer => SettingValueKind.Int64, UiControlKind.OrderedUniqueList => SettingValueKind.OrderedUniqueList, UiControlKind.StructuredList => SettingValueKind.CustomOpenerSteps, _ => default };
    private static RotationUi Freeze(RotationUi value) => new(Array.AsReadOnly(value.Controls.Select(Freeze).ToArray()), Array.AsReadOnly(value.Settings.Select(Freeze).ToArray()), Array.AsReadOnly(value.Hotkeys.Select(Freeze).ToArray()), Array.AsReadOnly(value.Mutations.ToArray()), Array.AsReadOnly(value.PriorityRequests.ToArray()), value.SchemaVersion)
    {
        // 具名 init 属性须在对象初始化器中显式复制，避免冻结后丢失。
        Presets = Array.AsReadOnly(value.Presets.Select(Freeze).ToArray()),
        Panes = Array.AsReadOnly(value.Panes.Select(Freeze).ToArray()),
        Changelog = Array.AsReadOnly(value.Changelog.Select(Freeze).ToArray()),
    };
    private static NamedSettingPreset Freeze(NamedSettingPreset x) => new(x.Key, Array.AsReadOnly(x.MutationKeys.ToArray()));
    private static RotationChangelogEntry Freeze(RotationChangelogEntry x) => new(x.Version, x.Date, x.TitleKey, Array.AsReadOnly(x.ItemKeys.ToArray()));
    // 窗格本身也要逐字段抄：`ItemKeys` 是集合，不抄就会把作者那份（可变的）列表直接带进会话画的副本里。
    private static OverlayPane Freeze(OverlayPane x) => new(x.Key, x.TitleKey, x.Kind, Array.AsReadOnly(x.ItemKeys.ToArray()), x.DefaultPerRow)
    {
        DefaultHiddenKeys = Array.AsReadOnly(x.DefaultHiddenKeys.ToArray()),
    };

    // 热键同样逐字段抄：`Conditions` 是集合，不抄就会把作者那份（可变的）列表直接带进会话画的副本里。
    // `IconFile` 是具名 init 属性，只能写在对象初始化器里（漏抄的症状是"自定义图标永远不出现"，
    // 而声明面测试仍然全绿——与 `DescriptionKey` / `Panes` 是同一个坑）。
    private static RotationHotkey Freeze(RotationHotkey x) => new(x.Key, x.LabelKey, x.DefaultChord, x.Binding, x.DefaultEnabled, x.Priority, x.ConsumePolicy, x.RepeatDelayMs, x.RepeatIntervalMs, Array.AsReadOnly(x.Conditions.ToArray()), x.IconId, x.CombatOnly)
    {
        IconFile = x.IconFile,
        IconActionId = x.IconActionId,
    };

    private static UiControl Freeze(UiControl x) => new(x.Key, x.LabelKey, x.Kind, x.DefaultValue, Array.AsReadOnly(x.Options.ToArray()), x.Minimum, x.Maximum, x.Step, x.Binding, Array.AsReadOnly(x.Dependencies.ToArray()), x.Capacity)
    {
        // 新加的 init 字段必须在这里出现一次：它是会话里 Definition 的唯一来源，
        // 漏一行界面上就永远看不到，而声明面的测试仍然全绿。
        DescriptionKey = x.DescriptionKey,
        SectionKey = x.SectionKey,
        DiscardUnknownListOptionsOnLoad = x.DiscardUnknownListOptionsOnLoad,
        ShortLabelKey = x.ShortLabelKey,
    };
    private static bool DependenciesMatch(IReadOnlyList<UiDependency> dependencies, IReadOnlyDictionary<string, SettingValue> controls, IReadOnlyDictionary<string, SettingValue> settings)
    {
        // 索引循环而不是 `All`：`IReadOnlyList` 上的 LINQ 会把 `List` 的结构化枚举器装箱，而这条路径每帧每个候选都要走。
        for (var i = 0; i < dependencies.Count; i++)
        {
            var dependency = dependencies[i];
            if (!(controls.TryGetValue(dependency.SettingKey, out var value) || settings.TryGetValue(dependency.SettingKey, out value)))
                return false;
            if ((dependency.Operator == UiDependencyOperator.Equals) != Equal(value, dependency.Value))
                return false;
        }

        return true;
    }
    private static bool Equal(SettingValue x, SettingValue y) => x.Kind == y.Kind && x.Bool == y.Bool && x.Text == y.Text && x.Number.Equals(y.Number) && x.Integer == y.Integer && (x.Items ?? []).SequenceEqual(y.Items ?? [], StringComparer.Ordinal) && (x.OpenerSteps ?? []).SequenceEqual(y.OpenerSteps ?? []);

    // ─────────────────────────── 渲染缓存与实例级诊断/拒绝提示状态 ───────────────────────────

    private const int MissingLabelDiagnosticCapacity = 32;
    private const long RejectionDisplayDurationMs = 2_500;
    private readonly HashSet<string> _missingLabelKeys = new(StringComparer.Ordinal);
    private readonly Queue<string> _missingLabelOrder = new();
    private RejectionNotice? _lastRejection;

    private readonly record struct RejectionNotice(
        PackageSessionKey SessionKey,
        string ControlKey,
        string MessageKey,
        long ExpiresAtMs);

    internal void RecordRejectionNotice(PackageSessionKey sessionKey, string controlKey, string messageKey, long nowMs)
        => _lastRejection = new(sessionKey, controlKey, messageKey, nowMs + RejectionDisplayDurationMs);

    internal string? GetActiveRejectionMessageKey(PackageSessionKey sessionKey, string controlKey, long nowMs)
    {
        if (_lastRejection is not { } notice)
            return null;
        if (notice.SessionKey != sessionKey || !string.Equals(notice.ControlKey, controlKey, StringComparison.Ordinal))
            return null;
        return nowMs < notice.ExpiresAtMs ? notice.MessageKey : null;
    }

    internal void ClearRejectionNotice() => _lastRejection = null;

    internal bool TryRecordMissingLabel(string key)
    {
        if (!_missingLabelKeys.Add(key))
            return false;
        if (_missingLabelOrder.Count == MissingLabelDiagnosticCapacity)
            _missingLabelKeys.Remove(_missingLabelOrder.Dequeue());
        _missingLabelOrder.Enqueue(key);
        return true;
    }

    internal static RotationUiService? TryGetOwnerService(IRotationUiSession? ui) => (ui as Session)?.OwnerService;

    internal static IReadOnlyDictionary<string, IReadOnlyList<string>> GetCachedControlChords(IRotationUiSession ui, bool settings)
    {
        if (settings)
            return ReadOnlyDictionary<string, IReadOnlyList<string>>.Empty;
        if (ui is Session session)
            return session.GetControlChords();
        return HotkeyBindingIndex.ChordsByControl(ui.Definition, key => HotkeyFormatter.Format(ui.ReadHotkey(key).Chord));
    }

    internal static IReadOnlyList<UiSection> GetCachedSections(IRotationUiSession ui, IReadOnlyList<UiControl> definitions)
    {
        if (ui is Session session)
            return session.GetSections(definitions);
        return UiSections.Group(definitions);
    }

    private sealed partial class Session
    {
        internal RotationUiService? OwnerService => _ownerService;
        private IReadOnlyList<UiSection>? _cachedControlSections;
        private IReadOnlyList<UiSection>? _cachedSettingSections;
        private long _cachedChordVersion = -1;
        private IReadOnlyDictionary<string, IReadOnlyList<string>>? _cachedChordsByControl;

        internal IReadOnlyDictionary<string, IReadOnlyList<string>> GetControlChords()
        {
            if (_cachedChordsByControl is null || _cachedChordVersion != _declarationVersion)
            {
                _cachedChordsByControl = HotkeyBindingIndex.ChordsByControl(
                    Definition,
                    key => HotkeyFormatter.Format(ReadHotkey(key).Chord));
                _cachedChordVersion = _declarationVersion;
            }
            return _cachedChordsByControl;
        }

        internal IReadOnlyList<UiSection> GetSections(IReadOnlyList<UiControl> definitions)
        {
            if (ReferenceEquals(definitions, Definition.Controls))
                return _cachedControlSections ??= UiSections.Group(definitions);
            if (ReferenceEquals(definitions, Definition.Settings))
                return _cachedSettingSections ??= UiSections.Group(definitions);
            return UiSections.Group(definitions);
        }
    }
    private static bool HasDependencyCycle(IReadOnlyList<UiControl> all)
    {
        var map = all.ToDictionary(x => x.Key, x => x.Dependencies.Select(d => d.SettingKey).ToArray(), StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal); var done = new HashSet<string>(StringComparer.Ordinal);
        bool Visit(string key) { if (done.Contains(key)) return false; if (!visiting.Add(key)) return true; if (!map.TryGetValue(key, out var deps) || deps.Any(d => !map.ContainsKey(d) || Visit(d))) return true; visiting.Remove(key); done.Add(key); return false; }
        return map.Keys.Any(Visit);
    }

    // 首次 reconcile 的取值规则：把"磁盘上那份"按声明逐键收敛成会话里的那份值。
    // 值按 kind 校验不通过就退回控件自己的默认值——`AuthoringMigrationDiagnostic` 判据的
    // "是否回退默认"就是这个分支。
    //
    // 这行代码读的是声明面 + 落盘值，没有一处碰会话状态，所以归属跟着 schema 走。
    private static Dictionary<string, SettingValue> Reconcile(IReadOnlyList<UiControl> schema, IReadOnlyDictionary<string, StoredValue> stored) => schema.Where(x => x.Kind != UiControlKind.Button).ToDictionary(x => x.Key, x => TryRestoreValue(x, stored.GetValueOrDefault(x.Key), out var value) ? value : x.DefaultValue, StringComparer.Ordinal);

    private static bool TryRestoreValue(UiControl definition, StoredValue? stored, out SettingValue value)
    {
        value = default;
        if (stored is null || !stored.TryValue(out value))
            return false;

        if (definition is { Kind: UiControlKind.OrderedUniqueList, DiscardUnknownListOptionsOnLoad: true }
            && value.Kind == SettingValueKind.OrderedUniqueList && value.Items is { } items)
            value = SettingValue.FromOrderedUniqueList(items.Where(item => definition.Options.Any(option => option.Key == item)).ToArray());

        return ValidateValue(definition, value);
    }
}
