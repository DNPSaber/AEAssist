using System.Diagnostics.CodeAnalysis;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;

namespace AEAssist4.CombatRoutine.Ui;

// 会话、生命周期与热键求值的表现层门面（按职责拆分为三个 partial 文件）：
//   RotationUiService.cs —— 值类型、服务门面、Session 构造/快照/关闭与热键求值；
//   RotationUiStore.cs   —— 五个持久化文件的读写与恢复；
//   RotationUiSchema.cs  —— 声明校验、冻结、窗格合成、依赖求值与首次 reconcile。
// 设定值读取的结果类别。
public enum SettingReadStatus : byte
{
    /// <summary>找到且 kind 匹配。</summary>
    Found,
    /// <summary>键不存在。</summary>
    UnknownKey,
    /// <summary>键存在但 kind 不匹配。</summary>
    WrongKind
}

// 单次设定值读取的结果（含期望/实际 kind）。
// Kind 是结论；Value 只在 Found 时有意义，Expected/Actual 用来解释 WrongKind。
public readonly record struct SettingRead(
    SettingReadStatus Kind,
    SettingValue Value,
    SettingValueKind Expected,
    SettingValueKind Actual);

// 一个所有者（Owner）+ 发布版本下的设定值不可变快照；Read 做 kind 校验。
public sealed record SettingSnapshot(
    SettingsOwner Owner,
    // 每次 PublishFrame 重发的版本号；同一份快照里控件与设定共用它。
    long PublicationVersion,
    // 设定键 → 值（已按声明 reconcile 过）。
    IReadOnlyDictionary<string, SettingValue> Values)
{
    public SettingRead Read(string key, SettingValueKind kind)
    {
        if (!Values.TryGetValue(key, out var value)) return new(SettingReadStatus.UnknownKey, default, kind, default);
        return value.Kind == kind ? new(SettingReadStatus.Found, value, kind, kind) : new(SettingReadStatus.WrongKind, default, kind, value.Kind);
    }
}

// 作者页面的完整 UI 快照：控件、设定与宿主偏好。
// 控件与设定各带自己的所有者/发布版本；宿主偏好是跨 rotation 的那一份。
public sealed record RotationUiSnapshot(
    SettingSnapshot Controls,
    SettingSnapshot Settings,
    IReadOnlyDictionary<HostPreferenceKey, SettingValue> HostPreferences);

// 作者 UI 四类持久化文件的状态汇总。
public readonly record struct RotationUiPersistence(
    AtomicJsonStoreState Controls,
    AtomicJsonStoreState Settings,
    AtomicJsonStoreState Preferences,
    AtomicJsonStoreState Hotkeys);

// 设定升级诊断：键、期望/实际 kind、是否回退默认。
public readonly record struct AuthoringMigrationDiagnostic(
    string Key,
    SettingValueKind ExpectedKind,
    // 磁盘上存的 kind；键缺失时为 null。
    SettingValueKind? StoredKind,
    bool UsedDefault);

// 热键命中时派发的动作类别。
public enum HotkeyDispatchKind : byte
{
    /// <summary>无派发。</summary>
    None,
    /// <summary>派发命名命令。</summary>
    NamedCommand,
    /// <summary>应用一个命名设置变更（声明式偏好）。</summary>
    Mutation,
    /// <summary>派发优先级请求。</summary>
    PriorityRequest,
    /// <summary>应用一个具名预设（一组固定值）。</summary>
    Preset,
    /// <summary>派发用户自定义技能热键。</summary>
    CustomAction
}

// 热键派发的纯值结果。
public readonly record struct HotkeyDispatch(
    HotkeyDispatchKind Kind,
    // 目标名（命令名/计划名/请求源键）。
    string Name,
    string HotkeyKey,
    // 是否消费该次输入（不再向下传播）。
    bool Consume,
    PriorityRequestTemplate? PriorityRequest = null,
    CustomHotkeyDefinition? CustomHotkey = null);

// 宿主输入状态（焦点/输入/暂停/战斗/按键集），供热键按住判定。
// IsPaused / IsEnabled / IsStopped 同时也是"循环允不允许动作"，点击路径靠 `_lastHostAllowsDispatch` 复用这三条。
public readonly record struct HostInputState(
    bool IsFocused,
    // 聊天框等文本输入中：热键要让位给打字。
    bool IsTyping,
    bool IsPaused,
    bool InCombat,
    // 当前按住的键（虚拟键码）。
    IReadOnlySet<int> PressedKeys,
    bool Control,
    bool Shift,
    bool Alt,
    // 单调毫秒时间（热键的 1 秒保底与按住重复都按它算）。
    long MonotonicMs = 0,
    bool IsEnabled = true,
    bool IsStopped = false,
    // 录制或其它输入源占用当前采样：仅抑制物理键派发，不改变真实宿主运行态。
    bool SuppressDispatch = false)
{
    /// <summary>判断按键是否正被按住。</summary>
    public bool IsKeyHeld(int keyCode) => keyCode > 0 && PressedKeys.Contains(keyCode);
}

// 作者 UI 服务：创建并持有当前会话（设定持久化 + 热键求值）。
[Service(typeof(IRotationUiService))]
public sealed partial class RotationUiService : IRotationUiService, IDisposable
{
    // 同一个热键两次成功派发之间的最小间隔（宿主保底，作者声明只能把它拉长）。
    // 按键是物理输入，人手抖、键位双击都会让"按一下"变成"按两下"，而热键背后往往是消耗资源或打断循环的行为。
    internal const long MinRefireIntervalMs = 1_000;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface? _pluginInterface;
    private bool _hostOverlayDirty;
    private bool _hostOverlayPreviewDirty;

    public RotationUiService(Configuration? configuration = null, IDalamudPluginInterface? pluginInterface = null)
    {
        _configuration = configuration ?? new Configuration();
        _pluginInterface = pluginInterface;
    }

    public void FlushCapsuleSettings()
    {
        if (!_hostOverlayDirty || _pluginInterface is null)
            return;
        _hostOverlayDirty = false;
        _hostOverlayPreviewDirty = false;
        _configuration.Save(_pluginInterface);
    }

    public void FlushHostOverlaySettings()
    {
        if ((!_hostOverlayDirty && !_hostOverlayPreviewDirty) || _pluginInterface is null)
            return;
        _hostOverlayDirty = false;
        _hostOverlayPreviewDirty = false;
        _configuration.Save(_pluginInterface);
    }

    public void SyncCurrentOverlay()
    {
        if (_current is Session active)
            active.SyncSharedOverlay();
    }

    public void Dispose() => FlushHostOverlaySettings();

    public bool IsOverlayControlsOnboardingPending => !_configuration.OverlayControlsOnboardingCompleted;

    public void CompleteOverlayControlsOnboarding()
    {
        if (_configuration.OverlayControlsOnboardingCompleted)
            return;
        _configuration.OverlayControlsOnboardingCompleted = true;
        _hostOverlayDirty = true;
    }

    internal bool ApplyCapsulePreview(OverlayLayout mutated)
        => _current is Session active && active.ApplyOverlayLayoutPreview(mutated);

    private bool UpdateCapsuleSettings(OverlayLayout layout)
    {
        var settings = new StatusCapsuleSettings
        {
            X = layout.CapsuleX, Y = layout.CapsuleY,
            PositionLocked = layout.CapsulePositionLocked,
            Visible = layout.CapsuleVisible, Compact = layout.CapsuleCompact,
            CompactItems = layout.CapsuleCompactItems,
            CompactFields = _configuration.StatusCapsule?.CompactFields ?? CompactCapsuleSettings.Default,
            CompactHidesOverlays = layout.CapsuleCompactHidesOverlays,
            ActivityCapsuleVisible = layout.CapsuleActivityVisible,
            Scale = layout.CapsuleScale,
            BackgroundAlpha = layout.CapsuleBackgroundAlpha,
        }.Normalize();
        if (_configuration.StatusCapsule == settings)
            return false;
        _configuration.StatusCapsule = settings;
        return true;
    }

    private bool UpdateHostOverlay(OverlayLayout layout, IReadOnlyList<OverlayPane> panes, bool markDirty, bool canMigrate)
    {
        var capsuleReady = canMigrate || _configuration.StatusCapsule is not null;
        if (capsuleReady && UpdateCapsuleSettings(layout))
            MarkChanged();

        var currentShared = _configuration.SharedOverlay?.Normalize();
        if (!canMigrate && currentShared is null)
            return false;

        var primaryControlsKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Controls);
        var primaryHotkeysKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Hotkeys);
        var controlsPane = FindPaneLayout(layout, primaryControlsKey);
        var hotkeysPane = FindPaneLayout(layout, primaryHotkeysKey);

        // 已迁移的窗格允许立即编辑，缺失窗格的位置仍需从职业存档恢复。
        var deferControls = !canMigrate && currentShared?.Controls is null && controlsPane is not null;
        var deferHotkeys = !canMigrate && currentShared?.Hotkeys is null && hotkeysPane is not null;
        if (deferControls)
            controlsPane = null;
        if (deferHotkeys)
            hotkeysPane = null;

        var nextControls = controlsPane is null ? currentShared?.Controls : SharedOverlayPaneSettings.FromPaneLayout(controlsPane);
        var nextHotkeys = hotkeysPane is null ? currentShared?.Hotkeys : SharedOverlayPaneSettings.FromPaneLayout(hotkeysPane);
        if (nextControls is not null || nextHotkeys is not null)
        {
            var nextShared = new SharedOverlaySettings { Controls = nextControls, Hotkeys = nextHotkeys }.Normalize();
            if (currentShared != nextShared)
            {
                _configuration.SharedOverlay = nextShared;
                MarkChanged();
            }
        }

        var currentStyle = (_configuration.OverlayStyle ??= new OverlayStyleDefaults()).Normalize();
        var nextPaneAlpha = currentStyle.PaneAlpha;
        var alphaChanged = currentShared?.Controls?.Alpha != nextControls?.Alpha
            || currentShared?.Hotkeys?.Alpha != nextHotkeys?.Alpha;
        if (alphaChanged && (controlsPane is null || hotkeysPane is null
            || Math.Abs(controlsPane.Alpha - hotkeysPane.Alpha) <= 1e-6))
            nextPaneAlpha = SharedOverlayPaneSettings.NormalizeAlpha(controlsPane?.Alpha ?? hotkeysPane?.Alpha ?? nextPaneAlpha);

        var nextStyle = new OverlayStyleDefaults
        {
            AccentColor = OverlayStyleDefaults.NormalizeAccent(layout.AccentColor),
            IconSize = layout.IconSize,
            PillHeight = layout.PillHeight,
            ItemSpacing = layout.ItemSpacing,
            PaneAlpha = nextPaneAlpha,
            HideTitleWhenLocked = layout.HideTitleWhenLocked,
            PaneTitles = layout.PaneTitles,
            Clickthrough = layout.Clickthrough,
        }.Normalize();

        if (!currentStyle.ValueEquals(nextStyle))
        {
            currentStyle.CopyFrom(nextStyle);
            MarkChanged();
        }
        return capsuleReady && !deferControls && !deferHotkeys;

        void MarkChanged()
        {
            if (markDirty)
                _hostOverlayDirty = true;
            else
                _hostOverlayPreviewDirty = true;
        }
    }

    private void MigrateHostOverlayIfNeeded(OverlayLayout layout, IReadOnlyList<OverlayPane> panes, bool fromStoredFile)
    {
        var primaryControlsKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Controls);
        var primaryHotkeysKey = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Hotkeys);
        var controlsPane = FindPaneLayout(layout, primaryControlsKey);
        var hotkeysPane = FindPaneLayout(layout, primaryHotkeysKey);

        var currentShared = _configuration.SharedOverlay?.Normalize();
        if (currentShared is null)
        {
            var currentStyle = (_configuration.OverlayStyle ??= new OverlayStyleDefaults()).Normalize();
            if (fromStoredFile && currentStyle.IsBuiltInDefault())
            {
                var migratedAlpha = controlsPane?.Alpha ?? hotkeysPane?.Alpha ?? currentStyle.PaneAlpha;
                currentStyle.CopyFrom(new OverlayStyleDefaults
                {
                    AccentColor = OverlayStyleDefaults.NormalizeAccent(layout.AccentColor),
                    IconSize = layout.IconSize,
                    PillHeight = layout.PillHeight,
                    ItemSpacing = layout.ItemSpacing,
                    PaneAlpha = migratedAlpha,
                    HideTitleWhenLocked = layout.HideTitleWhenLocked,
                    PaneTitles = layout.PaneTitles,
                    Clickthrough = layout.Clickthrough,
                }.Normalize());
            }

            if (controlsPane is not null || hotkeysPane is not null)
            {
                _configuration.SharedOverlay = new SharedOverlaySettings
                {
                    Controls = controlsPane is null ? null : SharedOverlayPaneSettings.FromPaneLayout(controlsPane),
                    Hotkeys = hotkeysPane is null ? null : SharedOverlayPaneSettings.FromPaneLayout(hotkeysPane),
                }.Normalize();
                _hostOverlayDirty = true;
            }
            return;
        }

        var nextControls = currentShared.Controls ?? (controlsPane is null ? null : SharedOverlayPaneSettings.FromPaneLayout(controlsPane));
        var nextHotkeys = currentShared.Hotkeys ?? (hotkeysPane is null ? null : SharedOverlayPaneSettings.FromPaneLayout(hotkeysPane));
        if (!ReferenceEquals(nextControls, currentShared.Controls) || !ReferenceEquals(nextHotkeys, currentShared.Hotkeys))
        {
            _configuration.SharedOverlay = new SharedOverlaySettings
            {
                Controls = nextControls,
                Hotkeys = nextHotkeys,
            }.Normalize();
            _hostOverlayDirty = true;
        }
    }

    private static OverlayPaneLayout? FindPaneLayout(OverlayLayout layout, string? paneKey)
    {
        if (string.IsNullOrEmpty(paneKey))
            return null;
        for (var i = 0; i < layout.Panes.Count; i++)
        {
            if (string.Equals(layout.Panes[i].PaneKey, paneKey, StringComparison.Ordinal))
                return layout.Panes[i];
        }
        return null;
    }

    private IRotationUiSession? _current;
    private long _gateSequence;
    private HotkeyGateReason _lastGateReason;
    private HotkeyChord _lastGateChord;
    private long _lastGateObservedMs;

    public IRotationUiSession? Current => _current;
    internal bool DisableInPvp => _configuration.DisableInPvp;

    internal static IReadOnlyList<StandalonePanelDescriptor> GetStandalonePanels(IRotationUiSession ui)
        => ui is Session active ? active.StandalonePanels : [];

    public HotkeyGateDiagnosisSnapshot LastGateDiagnosis => new(_gateSequence, _lastGateReason, _lastGateChord, _lastGateObservedMs);
    public IRotationUiSession CreateSession(RotationIdentity identity, PackageSessionKey sessionKey, string directory, RotationUi definition, IReadOnlySet<string> commands, ActionCatalog? catalog = null, IReadOnlyList<StandalonePanelDescriptor>? standalonePanels = null) => new Session(identity, sessionKey, directory, definition, commands, catalog ?? ActionCatalog.Empty, standalonePanels ?? [], this);
    public void SetCurrent(IRotationUiSession? session)
    {
        if (!ReferenceEquals(_current, session))
        {
            if (_current is Session previous)
                previous.FlushPendingOverlayPreviewIfNeeded();
            if (_hostOverlayPreviewDirty)
                _hostOverlayDirty = true;
            _lastGateReason = HotkeyGateReason.None;
            _lastGateChord = default;
            _gateSequence++;
        }
        _current = session;
        if (session is Session active)
            active.SyncSharedOverlay();
    }

    internal void RecordGateBlock(HotkeyGateReason reason, HotkeyChord blockedChord, long monotonicMs)
    {
        _lastGateReason = reason;
        _lastGateChord = blockedChord;
        _lastGateObservedMs = monotonicMs;
        _gateSequence++;
    }

    internal static bool ApplyOverlayLayoutPreview(IRotationUiSession session, OverlayLayout mutated)
        => session is Session s && s.ApplyOverlayLayoutPreview(mutated);

    // 内部实现：单个 rotation 的作者 UI 会话。
    private sealed partial class Session : IRotationUiSession
    {
        // 本文件是构造、快照发布、关闭/释放与热键求值；五个持久化文件的读写与恢复那一半在
        // `RotationUiStore.cs` 的同名 partial 里。两边共用的 `private` 成员照旧互见。
        private long _publication;
        private bool _closed;
        private readonly CancellationTokenSource _loadCts = new();
        private bool _loadCtsDisposed;
        private readonly Dictionary<string, HeldHotkey> _held = new(StringComparer.Ordinal);
        // 每个热键上一次"成功派发"的时刻；两次成功派发之间的最小间隔见 MinRefireIntervalMs。
        private readonly Dictionary<string, long> _lastDispatchedMs = new(StringComparer.Ordinal);
        private readonly HashSet<int> _suppressedKeys = [];
        // 战斗外按住的 CombatOnly 热键按完整和弦记录，避免 F1（CombatOnly）误拦 Ctrl+F1（非 CombatOnly）。
        private readonly HashSet<HotkeyChord> _suppressedCombatOnlyChords = [];
        private readonly List<HotkeyChord> _suppressedChordScratch = [];
        // 点击路径（InvokeHotkey）复用的最近一帧状态与宿主允许标志（初值 true）。
        // 会话不单独持有时钟，避免在调度链引入第二时基。
        private long _lastInputMs;
        private bool _lastInCombat;
        private bool _lastHostAllowsDispatch = true;
        // 实例字段门控（避免并行测试串味）。
        private LogPeriodicGate _hotkeyGateLogGate;
        // 组给 `HotkeyGateDiagnosis.Describe` 的"当前生效热键"列表。热键求值在每帧路径上，
        // 所以缓冲区是复用字段（`Clear` + `Add`），不在每帧新建集合。
        private readonly List<(string Key, HotkeyChord Chord, bool CombatOnly)> _effectiveHotkeys = [];
        // 候选排序只取决于声明面与生效键位，与每帧输入无关：算一次，声明面变了才重排。
        private HotkeyCandidate[] _hotkeyOrder = [];
        private bool _hotkeyOrderDirty = true;
        // 每帧剪枝与按住仲裁的复用缓冲区：避免每帧分配数组或 HashSet。
        private readonly List<string> _releasedScratch = [];
        private readonly List<int> _suppressedScratch = [];
        private readonly HashSet<string> _heldScratch = new(StringComparer.Ordinal);
        // 声明面版本：控件/设定/偏好/热键任一变化才重建快照里那几份字典。
        private long _declarationVersion = 1;
        private long _viewVersion;
        private IReadOnlyDictionary<string, SettingValue>? _controlView;
        private IReadOnlyDictionary<string, SettingValue>? _settingsView;
        private IReadOnlyDictionary<HostPreferenceKey, SettingValue>? _preferenceView;
        private IReadOnlyDictionary<string, SettingValue>? _contractSettingsView;

        private readonly Dictionary<string, CustomHotkeyDefinition> _customHotkeysByKey = new(StringComparer.Ordinal);
        private readonly Dictionary<string, UiControl> _controlDefsByKey = new(StringComparer.Ordinal);
        private readonly List<CustomHotkeyDefinition> _customHotkeys = [];
        private IReadOnlyList<RotationHotkey> _allHotkeys;
        private IReadOnlyList<OverlayPane> _effectivePanes;
        private long _customHotkeysVersion;
        private int _nextCustomHotkeySequence = 1;
        private bool _hasSavedOverlay;
        private readonly IReadOnlyList<StandalonePanelDescriptor> _standalonePanels;
        private readonly RotationUiService? _ownerService;

        private void MarkDeclarationsChanged() => _declarationVersion++;

        public Session(RotationIdentity identity, PackageSessionKey sessionKey, string directory, RotationUi definition, IReadOnlySet<string> commands, ActionCatalog catalog, IReadOnlyList<StandalonePanelDescriptor>? standalonePanels = null, RotationUiService? ownerService = null)
        {
            Owner = new(identity); SessionKey = sessionKey;
            Catalog = catalog;
            _standalonePanels = standalonePanels ?? [];
            _ownerService = ownerService;
            ValidateDefinition(definition, commands);
            Definition = Freeze(definition);
            for (var i = 0; i < Definition.Controls.Count; i++)
                _controlDefsByKey[Definition.Controls[i].Key] = Definition.Controls[i];
            for (var i = 0; i < Definition.Settings.Count; i++)
                _controlDefsByKey[Definition.Settings[i].Key] = Definition.Settings[i];
            _allHotkeys = Definition.Hotkeys;
            // 会话创建时装配一次浮层窗格，布局、设置页与渲染器共用同一份结果。
            _effectivePanes = BuildOverlayPanes(Definition);
            _controlStore = new(Path.Combine(directory, ControlPanelFile), new(identity, new()), _loadCts.Token);
            _settingsStore = new(Path.Combine(directory, PrivateSettingsFile), new(identity, new()), _loadCts.Token);
            _preferenceStore = new(Path.Combine(directory, HostPreferencesFile), new(identity, new()), _loadCts.Token);
            _hotkeyStore = new(Path.Combine(directory, HotkeysFile), new(identity, new()), _loadCts.Token);
            _overlayStore = new(Path.Combine(directory, OverlayLayoutFile),
                new(OverlayLayoutLimits.SchemaVersion, Owner, 0, [], OverlayLayoutLimits.DefaultAccentColor(), false), _loadCts.Token);
            _controls = Reconcile(Definition.Controls, new Dictionary<string, StoredValue>());
            _settings = Reconcile(Definition.Settings, new Dictionary<string, StoredValue>());
            _preferences = Defaults.Preferences();
            _hotkeys = Definition.Hotkeys.ToDictionary(item => item.Key, item => new HotkeyOverride(item.DefaultEnabled, item.DefaultChord), StringComparer.Ordinal);
            // 布局在构造函数里就有值（渲染器可能在加载落地之前就画第一帧）：
            // 先按升级出来的初值摆好，加载落地后再替换成磁盘上那份。
            _overlayLayout = MigrateOverlay();
            Snapshot = CreateSnapshot();
        }

        public SettingsOwner Owner { get; }
        public PackageSessionKey SessionKey { get; }
        public RotationUi Definition { get; }
        public ActionCatalog Catalog { get; }
        public IReadOnlyList<OverlayPane> Panes => _effectivePanes;
        internal IReadOnlyList<StandalonePanelDescriptor> StandalonePanels => _standalonePanels;
        public IReadOnlyList<CustomHotkeyDefinition> CustomHotkeys => _customHotkeys;
        public IReadOnlyList<RotationHotkey> AllHotkeys => _allHotkeys;
        public long CustomHotkeysVersion => _customHotkeysVersion;
        public RotationUiSnapshot Snapshot { get; private set; }
        public IReadOnlyDictionary<string, SettingValue> ContractSettings { get; private set; } = null!;

        public void PublishFrame()
        {
            if (_closed) return;
            ApplyRecoveredEdits();
            Snapshot = CreateSnapshot();
        }
        public HotkeyDispatch EvaluateHotkey(HostInputState input)
        {
            HotkeyDispatch result = default;
            EvaluateHotkeys(input, candidate => { result = candidate; return true; });
            return result;
        }
        public bool EvaluateHotkeys(HostInputState input, Func<HotkeyDispatch, bool> dispatch)
        {
            // 记录最近帧时间、战斗态与三条宿主门，供点击路径 InvokeHotkey 共用。
            _lastInputMs = input.MonotonicMs;
            _lastInCombat = input.InCombat;
            _lastHostAllowsDispatch = input.IsEnabled && !input.IsPaused && !input.IsStopped;
            if (input.SuppressDispatch)
            {
                UnionWithPressed(_suppressedKeys, input.PressedKeys);
                if (_held.Count != 0)
                    _held.Clear();
                return false;
            }
            if (_closed || !input.IsFocused || input.IsTyping || input.IsPaused || !input.IsEnabled || input.IsStopped)
            {
                // 关闭前在拦截点记录被挡日志，避免"按了无反应"无从排查。
                if (!_closed)
                    LogHotkeyGate(input);
                UnionWithPressed(_suppressedKeys, input.PressedKeys);
                if (_held.Count != 0)
                    _held.Clear();
                return false;
            }
            if (_suppressedKeys.Count != 0)
            {
                _suppressedScratch.Clear();
                foreach (var key in _suppressedKeys)
                {
                    if (!input.PressedKeys.Contains(key)) _suppressedScratch.Add(key);
                }
                for (var i = 0; i < _suppressedScratch.Count; i++)
                    _suppressedKeys.Remove(_suppressedScratch[i]);
            }
            // 战斗外将按住的 CombatOnly 热键按完整和弦记入抑制集合，防止进战瞬间误补边沿且不误拦同主键的其他组合键。
            if (_suppressedCombatOnlyChords.Count != 0)
            {
                _suppressedChordScratch.Clear();
                foreach (var chord in _suppressedCombatOnlyChords)
                {
                    if (!MatchesHeld(chord, input))
                        _suppressedChordScratch.Add(chord);
                }
                for (var i = 0; i < _suppressedChordScratch.Count; i++)
                    _suppressedCombatOnlyChords.Remove(_suppressedChordScratch[i]);
            }
            var outOfCombat = !input.InCombat;
            if (outOfCombat)
            {
                var hotkeys = _allHotkeys;
                for (var i = 0; i < hotkeys.Count; i++)
                {
                    var item = hotkeys[i];
                    var chord = _hotkeys[item.Key].Chord;
                    if (item.CombatOnly && MatchesHeld(chord, input))
                        _suppressedCombatOnlyChords.Add(chord);
                }
                LogHotkeyGate(input);
            }
            if (_held.Count != 0)
            {
                _releasedScratch.Clear();
                foreach (var key in _held.Keys)
                {
                    if (!_hotkeys.TryGetValue(key, out var value) || !MatchesHeld(value.Chord, input))
                        _releasedScratch.Add(key);
                }
                for (var i = 0; i < _releasedScratch.Count; i++)
                    _held.Remove(_releasedScratch[i]);
            }

            RebuildHotkeyOrderIfNeeded();
            // 派发前锁定本帧已按住集合，防止 TryDispatch 写入 _held 后干扰后续候选判断。
            // 仅抑制与已按住热键共享同一主键的候选（保留同键回退抑制），不阻断完全无关的其他热键。
            var arbitrating = _held.Count != 0;
            if (arbitrating)
            {
                _heldScratch.Clear();
                foreach (var key in _held.Keys)
                    _heldScratch.Add(key);
            }
            foreach (var candidate in _hotkeyOrder)
            {
                var item = candidate.Item;
                if (!_hotkeys.TryGetValue(item.Key, out var value)) continue;
                if (!PassesActivationGates(item, value, input.InCombat)) continue;
                if (_suppressedKeys.Contains(value.Chord.KeyCode)
                    || _suppressedCombatOnlyChords.Contains(value.Chord)
                    || !MatchesHeld(value.Chord, input))
                    continue;
                if (arbitrating && !_heldScratch.Contains(item.Key))
                {
                    var blockedBySameKey = false;
                    foreach (var heldKey in _heldScratch)
                    {
                        if (_hotkeys.TryGetValue(heldKey, out var heldValue) && heldValue.Chord.KeyCode == value.Chord.KeyCode)
                        {
                            blockedBySameKey = true;
                            break;
                        }
                    }
                    if (blockedBySameKey)
                        continue;
                }
                // 按键与点击路径共用 TryDispatch（1 秒保底、按住重复、_held、Consume）。
                var attempt = TryDispatch(item, input.MonotonicMs, dispatch);
                if (attempt != DispatchAttempt.Skipped)
                    return attempt == DispatchAttempt.Accepted;
            }
            return false;
        }

        // 按键与点击路径共用的激活门：启用 / 仅战斗 / 依赖条件。
        private bool PassesActivationGates(RotationHotkey item, HotkeyOverride value, bool inCombat)
            => value.Enabled
                && (!item.CombatOnly || inCombat)
                && DependenciesMatch(item.Conditions, _controls, _settings);

        // 热键触发与重复仲裁的唯一实现：处理按住不重复、1 秒保底（成功才刷新）与 Consume 语义。
        private DispatchAttempt TryDispatch(RotationHotkey item, long nowMs, Func<HotkeyDispatch, bool> dispatch)
        {
            var repeating = _held.TryGetValue(item.Key, out var held);
            // 按住不放的自动重复：`RepeatIntervalMs <= 0` 表示这个热键不重复，那么"按住"期间
            // 一次都不会再派发（点击路径也会命中这一条：上一次点按写下的 `_held` 还没被剪掉时，
            // 再点一次不该再响一次）。
            if (repeating && (item.RepeatIntervalMs <= 0 || nowMs < held.NextRepeatMs))
                return DispatchAttempt.Skipped;
            // 1 秒保底：距上次成功派发不足这个间隔就吃掉这次边沿。吃掉是真吃掉——不排队、不等到间隔
            // 到期再补，也不让它在按住期间变成 repeat（"按住不算新边沿"），所以必须松手重按。
            if (_lastDispatchedMs.TryGetValue(item.Key, out var lastDispatched) && nowMs - lastDispatched < MinRefireIntervalMs)
            {
                _held[item.Key] = new(nowMs + Math.Max(1, item.RepeatDelayMs));
                return DispatchAttempt.Skipped;
            }

            var candidate = BuildCandidate(item);
            var accepted = dispatch(candidate);
            _held[item.Key] = new(nowMs + (repeating ? Math.Max(1, item.RepeatIntervalMs) : Math.Max(1, item.RepeatDelayMs)));
            // 只有真派发成功才刷新保底计时：`ConsumeOnAccepted` 下被拒绝不算数，否则连续失败会互相推后
            // 等待期，用户猛按时表现为"完全没反应"。
            if (accepted) _lastDispatchedMs[item.Key] = nowMs;
            if (!candidate.Consume && !accepted) return DispatchAttempt.Skipped;
            return accepted ? DispatchAttempt.Accepted : DispatchAttempt.Rejected;
        }

        // 点击路径：复用 PassesActivationGates 与 TryDispatch（不检查键盘焦点/打字与抑制键）。
        public bool InvokeHotkey(string key, Func<HotkeyDispatch, bool> dispatch)
        {
            if (_closed || dispatch is null)
                return false;
            if (!_lastHostAllowsDispatch)
                return false;

            RotationHotkey? item = null;
            var hotkeys = _allHotkeys;
            for (var i = 0; i < hotkeys.Count; i++)
            {
                if (hotkeys[i].Key == key)
                {
                    item = hotkeys[i];
                    break;
                }
            }
            if (item is null || !_hotkeys.TryGetValue(key, out var value))
                return false;
            if (!PassesActivationGates(item, value, _lastInCombat))
                return false;

            return TryDispatch(item, _lastInputMs, dispatch) == DispatchAttempt.Accepted;
        }

        // 候选表按"谁先被采纳"排好序，排序键与逐帧输入无关：
        // 显式优先级 → 依赖条件多的 → 组合键更具体的 → 包/rotation/键名/声明序（末位保证稳定）。
        private void RebuildHotkeyOrderIfNeeded()
        {
            if (!_hotkeyOrderDirty) return;
            _hotkeyOrder = _allHotkeys
                .Select((item, sequence) => new HotkeyCandidate(item, sequence, Specificity(_hotkeys[item.Key].Chord)))
                .OrderByDescending(candidate => Math.Clamp(candidate.Item.Priority, -100, 100))
                .ThenByDescending(candidate => candidate.Item.Conditions.Count)
                .ThenByDescending(candidate => candidate.Specificity)
                .ThenBy(candidate => Owner.Rotation.PackageId.Value, StringComparer.Ordinal)
                .ThenBy(candidate => Owner.Rotation.RotationId.Value, StringComparer.Ordinal)
                .ThenBy(candidate => candidate.Item.Key, StringComparer.Ordinal)
                .ThenBy(candidate => candidate.Sequence)
                .ToArray();
            _hotkeyOrderDirty = false;
        }

        // 一个热键命中之后的派发候选。按键路径与点击路径共用这一份：分成两份的那天，
        // 同一个热键会按"你是按的还是点的"给出两种行为。
        private HotkeyDispatch BuildCandidate(RotationHotkey item)
        {
            if (_customHotkeysByKey.TryGetValue(item.Key, out var custom))
            {
                return new HotkeyDispatch(
                    HotkeyDispatchKind.CustomAction,
                    item.Key,
                    item.Key,
                    item.ConsumePolicy == HotkeyConsumePolicy.ConsumeOnDispatch,
                    CustomHotkey: custom);
            }

            // 四档都写出来：预设档落进 `_` 会被当成请求模板去 PriorityRequests 里查，
            // 查不到就抛 InvalidOperationException——按下去不是"没反应"，是把当帧打断。
            var kind = item.Binding.Kind switch
            {
                BindingKind.Command => HotkeyDispatchKind.NamedCommand,
                BindingKind.Mutation => HotkeyDispatchKind.Mutation,
                BindingKind.Preset => HotkeyDispatchKind.Preset,
                BindingKind.PriorityRequest => HotkeyDispatchKind.PriorityRequest,
                _ => HotkeyDispatchKind.None
            };
            PriorityRequestTemplate? template = null;
            if (kind == HotkeyDispatchKind.PriorityRequest)
            {
                var requests = Definition.PriorityRequests;
                for (var i = 0; i < requests.Count; i++)
                {
                    if (requests[i].SourceKey == item.Binding.Name)
                    {
                        template = requests[i];
                        break;
                    }
                }
                if (template is null)
                    throw new InvalidOperationException($"Priority request '{item.Binding.Name}' not declared.");
            }
            return new HotkeyDispatch(kind, item.Binding.Name, item.Key, item.ConsumePolicy == HotkeyConsumePolicy.ConsumeOnDispatch, template);
        }

        // 热键被门拦截的诊断入口：仅在有按键按住时组装生效列表，且门控置于 Describe 之后避免空帧耗尽额度。
        private void LogHotkeyGate(HostInputState input)
        {
            if (input.PressedKeys.Count == 0)
                return;
            _effectiveHotkeys.Clear();
            var hotkeys = _allHotkeys;
            for (var i = 0; i < hotkeys.Count; i++)
            {
                var item = hotkeys[i];
                var value = _hotkeys[item.Key];
                if (value.Enabled)
                    _effectiveHotkeys.Add((item.Key, value.Chord, item.CombatOnly));
            }

            if (!HotkeyGateDiagnosis.TryDiagnose(input, input.InCombat, _effectiveHotkeys, out var reason, out var blocked, out var held))
                return;
            _ownerService?.RecordGateBlock(reason, blocked, input.MonotonicMs);
            if (_hotkeyGateLogGate.ShouldLog(input.MonotonicMs, 1_000))
                CoreLogger.Info(HotkeyGateDiagnosis.Format(input, input.InCombat, held, blocked));
        }

        private static void UnionWithPressed(HashSet<int> target, IReadOnlySet<int> pressed)
        {
            if (pressed.Count == 0)
                return;
            if (pressed is HashSet<int> set)
            {
                foreach (var key in set)
                    target.Add(key);
                return;
            }
            target.UnionWith(pressed);
        }
        // Close 拒绝后续变更；DisposeAsync 是排空已接受写入的显式边界。
        public void Close()
        {
            if (_closed)
                return;
            _closed = true;
            if (!HasPendingEdits)
            {
                _loadCts.Cancel();
                ClearValues();
            }
            MarkDeclarationsChanged();
            _hotkeyOrderDirty = true;
            _held.Clear();
            _lastDispatchedMs.Clear();
            _suppressedKeys.Clear();
            _suppressedCombatOnlyChords.Clear();
        }

        private void ClearValues()
        {
            _controls.Clear();
            _settings.Clear();
            _hotkeys.Clear();
            _customHotkeys.Clear();
            _customHotkeysByKey.Clear();
            _allHotkeys = Definition.Hotkeys;
        }

        [SuppressMessage("AEAssist4", "AEAS0010",
            Justification = "Async disposal seam: awaits canceled load tasks and atomic JSON store flushes via ValueTask.")]
        public async ValueTask DisposeAsync()
        {
            Close();
            try
            {
                if (!_loadCtsDisposed)
                {
                    try
                    {
                        await Task.WhenAll(_controlStore.FinishReadAsync(), _settingsStore.FinishReadAsync(),
                            _preferenceStore.FinishReadAsync(), _hotkeyStore.FinishReadAsync(_overlayStore.Pending),
                            _overlayStore.FinishReadAsync()).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception ex)
                    {
                        CoreLogger.Warning($"RotationUiService load task faulted during dispose ({Owner.Rotation.RotationId.Value}): {ex.GetType().Name}: {ex.Message}");
                    }
                    if (HasPendingEdits)
                        ApplyRecoveredEdits();
                }
            }
            finally
            {
                ClearValues();
                FlushPendingOverlayPreviewIfNeeded();
                if (!_loadCtsDisposed)
                {
                    _loadCtsDisposed = true;
                    _loadCts.Dispose();
                }
                if (_controlStore.Dirty || _settingsStore.Dirty || _preferenceStore.Dirty || _hotkeyStore.Dirty || _overlayStore.Dirty)
                {
                    await Task.WhenAll(
                        _controlStore.DisposeAsync().AsTask(),
                        _settingsStore.DisposeAsync().AsTask(),
                        _preferenceStore.DisposeAsync().AsTask(),
                        _hotkeyStore.DisposeAsync().AsTask(),
                        _overlayStore.DisposeAsync().AsTask()).ConfigureAwait(false);
                }
                else
                {
                    await _controlStore.DisposeAsync().ConfigureAwait(false);
                    await _settingsStore.DisposeAsync().ConfigureAwait(false);
                    await _preferenceStore.DisposeAsync().ConfigureAwait(false);
                    await _hotkeyStore.DisposeAsync().ConfigureAwait(false);
                    await _overlayStore.DisposeAsync().ConfigureAwait(false);
                }
            }
        }

        private RotationUiSnapshot CreateSnapshot()
        {
            // 声明面没变且快照已建好时直接复用同一份不可变快照：每帧 PublishFrame 零分配。
            if (_viewVersion == _declarationVersion && Snapshot is not null)
                return Snapshot;

            var controls = new Dictionary<string, SettingValue>(_controls);
            var settings = new Dictionary<string, SettingValue>(_settings);
            var merged = new Dictionary<string, SettingValue>(controls.Count + settings.Count, StringComparer.Ordinal);
            foreach (var pair in controls) merged[pair.Key] = pair.Value;
            foreach (var pair in settings) merged[pair.Key] = pair.Value;
            _controlView = controls;
            _settingsView = settings;
            _contractSettingsView = merged;
            _preferenceView = new Dictionary<HostPreferenceKey, SettingValue>(_preferences);
            _viewVersion = _declarationVersion;

            var version = ++_publication;
            ContractSettings = _contractSettingsView;
            return new(new(Owner, version, _controlView), new(Owner, version, _settingsView), _preferenceView);
        }

        private static bool MatchesHeld(HotkeyChord chord, HostInputState input) => chord.KeyCode > 0 && input.PressedKeys.Contains(chord.KeyCode) && chord.Control == input.Control && chord.Shift == input.Shift && chord.Alt == input.Alt;
        private static int Specificity(HotkeyChord chord) => (chord.Control ? 1 : 0) + (chord.Shift ? 1 : 0) + (chord.Alt ? 1 : 0);
        // 排序后的一条候选：声明项、声明序、组合键具体度（三者都不随帧变化）。
        private readonly record struct HotkeyCandidate(RotationHotkey Item, int Sequence, int Specificity);

        // 内部结构：持续按住的热键及其下次重复时刻。
        private readonly record struct HeldHotkey(
            // 下次自动重复时刻（单调毫秒）。
            long NextRepeatMs);

        // `TryDispatch` 的结果——**不是**"派发成败"，而是"这次输入被怎么处理了"。
        // 两个入口各自只需要其中一部分：按键路径靠 `Skipped` 决定继续试下一条候选，
        // 点击路径把 `Accepted` 翻译成返回值（`Rejected` 与 `Accepted` 都是"这次输入已经消费掉了"）。
        private enum DispatchAttempt : byte
        {
            // 这一条候选没被采纳：继续试下一条（或被保底吃掉、或按住不重复）。
            Skipped,
            // 派发成功。
            Accepted,
            // 派发了但被对方拒绝；`Consume` 语义成立时也停在这里。
            Rejected
        }
    }
}
