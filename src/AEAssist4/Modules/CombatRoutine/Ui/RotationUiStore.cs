using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json.Serialization;
using AEAssist4.Framework.Log;
namespace AEAssist4.CombatRoutine.Ui;

// 持久化部分：RotationUiService 的 partial，承载五个 AtomicJsonStore 的读写与恢复。
public sealed partial class RotationUiService
{
    // 五个持久化文件名。它们不只在建 store 时用：写入失败时面板要说出**哪个**文件没写进去，
    // 所以名字只放这一处，`CombatRoutineModule` 的"设置未能保存"提示引用同一批常量——
    // 两处各写一份字面量的话，改掉文件名不会有人发现面板在指一个不存在的文件。
    internal const string ControlPanelFile = "rotation-control-panel.json";
    internal const string PrivateSettingsFile = "acr-private-settings.json";
    internal const string HostPreferencesFile = "host-preferences.json";
    internal const string HotkeysFile = "rotation-hotkeys.json";
    // 第五个：浮层布局。它与前四个同目录、同机制（`AtomicJsonStore`），
    // 但**不**进 `RotationUiPersistence`——那个汇总的是"设定未能保存"提示的判据面，
    // 而布局的落盘失败由渲染器自己的节流路径承担（拖动时每 500ms 一次，不是用户改设置那一下）。
    internal const string OverlayLayoutFile = "overlay-layout.json";

    // 持久化那一半：构造、快照发布、关闭/释放与热键求值在 `RotationUiService.cs` 的同名 partial 里。
    private sealed partial class Session
    {
        private readonly Dictionary<string, SettingValue> _controls;
        private readonly Dictionary<string, SettingValue> _settings;
        private readonly Dictionary<HostPreferenceKey, SettingValue> _preferences;
        private readonly Dictionary<string, HotkeyOverride> _hotkeys;
        private readonly AtomicJsonStore<ValueFile> _controlStore;
        private readonly AtomicJsonStore<ValueFile> _settingsStore;
        private readonly AtomicJsonStore<PreferenceFile> _preferenceStore;
        private readonly AtomicJsonStore<HotkeyFile> _hotkeyStore;
        // 第五个 store：浮层布局。载荷里有自己的 `Revision`（与信封同步），因为它要跟着
        // reconcile 的产物一起落到磁盘上——渲染器读的是"存档里那份布局"，不是别处再算一遍。
        private readonly AtomicJsonStore<OverlayLayout> _overlayStore;
        private readonly Task<AtomicJsonLoadResult<ValueFile>> _controlLoad;
        private readonly Task<AtomicJsonLoadResult<ValueFile>> _settingsLoad;
        private readonly Task<AtomicJsonLoadResult<PreferenceFile>> _preferenceLoad;
        private readonly Task<AtomicJsonLoadResult<HotkeyFile>> _hotkeyLoad;
        private readonly Task<AtomicJsonLoadResult<OverlayLayout>> _overlayLoad;
        private OverlayLayout _overlayLayout;
        private long _controlRevision;
        private long _settingsRevision;
        private long _preferenceRevision;
        private long _hotkeyRevision;
        private long _overlayRevision;
        private bool _controlDirty;
        private bool _settingsDirty;
        private bool _preferencesDirty;
        private bool _hotkeysDirty;
        private bool _overlayDirty;
        private bool _overlaySavePending;
        private bool _controlRecovered;
        private bool _settingsRecovered;
        private bool _preferencesRecovered;
        private bool _hotkeysRecovered;
        private bool _overlayRecovered;
        private readonly HashSet<string> _dirtyControlKeys = new(StringComparer.Ordinal);
        private readonly HashSet<string> _dirtySettingKeys = new(StringComparer.Ordinal);
        private readonly HashSet<HostPreferenceKey> _dirtyPreferenceKeys = [];
        private readonly HashSet<string> _dirtyHotkeyKeys = new(StringComparer.Ordinal);
        private readonly List<AuthoringMigrationDiagnostic> _migrationDiagnostics = [];

        public OverlayLayout OverlayLayout => _overlayLayout;
        public RotationUiPersistence Persistence => new(_controlStore.State, _settingsStore.State, _preferenceStore.State, _hotkeyStore.State);
        public IReadOnlyList<AuthoringMigrationDiagnostic> MigrationDiagnostics => _migrationDiagnostics;
        public bool SetControl(string key, SettingValue value) => SetValue(Definition.Controls, _controls, key, value, () => { _controlDirty = true; _dirtyControlKeys.Add(key); _controlStore.QueueSave(new(Owner.Rotation, Store(_controls)), ++_controlRevision); });
        public bool SetSetting(string key, SettingValue value) => SetValue(Definition.Settings, _settings, key, value, () => { _settingsDirty = true; _dirtySettingKeys.Add(key); _settingsStore.QueueSave(new(Owner.Rotation, Store(_settings)), ++_settingsRevision); });
        public bool ApplyMutation(string key)
        {
            var mutation = Definition.Mutations.FirstOrDefault(x => x.Key == key);
            return !_closed && mutation is not null && (SetControl(mutation.SettingKey, mutation.Value) || SetSetting(mutation.SettingKey, mutation.Value));
        }
        // 逐条应用声明里的 mutation。每条都走 SetControl/SetSetting（校验 + 排队落盘），
        // 所以这里不需要第二套写入路径；声明期已经保证每个 mutation 的值对它的控件是合法的。
        public bool ApplyPreset(string key)
        {
            var preset = Definition.Presets.FirstOrDefault(x => x.Key == key);
            if (_closed || preset is null)
                return false;

            var applied = false;
            foreach (var mutationKey in preset.MutationKeys)
            {
                var mutation = Definition.Mutations.FirstOrDefault(x => x.Key == mutationKey);
                if (mutation is null)
                    continue;
                applied |= SetControl(mutation.SettingKey, mutation.Value) || SetSetting(mutation.SettingKey, mutation.Value);
            }
            return applied;
        }
        public bool IsApplicable(string key)
            => _controlDefsByKey.TryGetValue(key, out var definition)
                && DependenciesMatch(definition.Dependencies, _controls, _settings);
        public bool SetHotkey(string key, bool enabled, HotkeyChord chord)
        {
            if (_closed || chord.KeyCode < 0 || (!Definition.Hotkeys.Any(item => item.Key == key) && !_customHotkeysByKey.ContainsKey(key)))
                return false;

            // KeyCode == 0 表示清除键位，归零修饰键避免残留无主键的 Ctrl/Shift/Alt。
            var normalized = chord.KeyCode == 0 ? default : chord;
            _hotkeys[key] = new(enabled, normalized);
            // 生效键位参与候选排序（组合键具体度），所以热键变更也要重排。
            _hotkeyOrderDirty = true;
            _hotkeysDirty = true;
            _dirtyHotkeyKeys.Add(key);
            MarkDeclarationsChanged();
            SaveHotkeys();
            return true;
        }
        public CustomHotkeyDefinition? AddCustomHotkey(
            uint actionId,
            string label,
            CustomHotkeyTargetKind targetKind = CustomHotkeyTargetKind.Default,
            byte partySlot = 1,
            bool combatOnly = false)
        {
            if (_closed || actionId == 0)
                return null;

            if (!Enum.IsDefined(targetKind))
                targetKind = CustomHotkeyTargetKind.Default;

            string key;
            do
            {
                key = $"{CustomHotkeyDefinition.KeyPrefix}{_nextCustomHotkeySequence++}";
            }
            while (_customHotkeysByKey.ContainsKey(key) || _hotkeys.ContainsKey(key));

            var normalizedLabel = string.IsNullOrWhiteSpace(label) ? $"#{actionId}" : label.Trim();
            var definition = new CustomHotkeyDefinition(
                key,
                actionId,
                normalizedLabel,
                targetKind,
                CustomHotkeyDefinition.ClampPartySlot(partySlot),
                combatOnly);

            _customHotkeys.Add(definition);
            _customHotkeysByKey[key] = definition;
            _hotkeys[key] = new(Enabled: true, default);
            RebuildCustomHotkeyDeclarations();
            _hotkeyOrderDirty = true;
            _hotkeysDirty = true;
            _customHotkeysVersion++;
            MarkDeclarationsChanged();
            SaveHotkeys();
            AppendCustomHotkeyToLayout(key);
            return definition;
        }
        public bool UpdateCustomHotkey(
            string key,
            uint actionId,
            string label,
            CustomHotkeyTargetKind targetKind,
            byte partySlot,
            bool combatOnly)
        {
            if (_closed || actionId == 0 || !CustomHotkeyDefinition.IsCustomKey(key))
                return false;
            if (!Enum.IsDefined(targetKind))
                targetKind = CustomHotkeyTargetKind.Default;

            var index = FindCustomHotkeyIndex(key);
            if (index < 0)
                return false;

            var normalizedLabel = string.IsNullOrWhiteSpace(label) ? $"#{actionId}" : label.Trim();
            var updated = new CustomHotkeyDefinition(
                key,
                actionId,
                normalizedLabel,
                targetKind,
                CustomHotkeyDefinition.ClampPartySlot(partySlot),
                combatOnly);

            _customHotkeys[index] = updated;
            _customHotkeysByKey[key] = updated;
            RebuildCustomHotkeyDeclarations();
            _hotkeyOrderDirty = true;
            _hotkeysDirty = true;
            _customHotkeysVersion++;
            MarkDeclarationsChanged();
            SaveHotkeys();
            return true;
        }
        public bool RemoveCustomHotkey(string key)
        {
            if (_closed || !CustomHotkeyDefinition.IsCustomKey(key))
                return false;

            var index = FindCustomHotkeyIndex(key);
            if (index < 0)
                return false;

            _customHotkeys.RemoveAt(index);
            _customHotkeysByKey.Remove(key);
            _hotkeys.Remove(key);
            _held.Remove(key);
            _lastDispatchedMs.Remove(key);
            RebuildCustomHotkeyDeclarations();
            _hotkeyOrderDirty = true;
            _hotkeysDirty = true;
            _customHotkeysVersion++;
            MarkDeclarationsChanged();
            SaveHotkeys();
            RemoveCustomHotkeyFromLayout(key);
            return true;
        }
        private int FindCustomHotkeyIndex(string key)
        {
            for (var i = 0; i < _customHotkeys.Count; i++)
                if (string.Equals(_customHotkeys[i].Key, key, StringComparison.Ordinal))
                    return i;
            return -1;
        }
        private void SaveHotkeys()
            => _hotkeyStore.QueueSave(new(Owner.Rotation, new(_hotkeys, StringComparer.Ordinal), [.. _customHotkeys]), ++_hotkeyRevision);
        private void RebuildCustomHotkeyDeclarations()
        {
            if (_customHotkeys.Count == 0)
            {
                _allHotkeys = Definition.Hotkeys;
                _effectivePanes = BuildOverlayPanes(Definition);
                return;
            }

            var combined = new List<RotationHotkey>(Definition.Hotkeys.Count + _customHotkeys.Count);
            combined.AddRange(Definition.Hotkeys);
            for (var i = 0; i < _customHotkeys.Count; i++)
                combined.Add(_customHotkeys[i].ToRotationHotkey(_customHotkeys[i].Label));
            _allHotkeys = combined.AsReadOnly();

            var basePanes = BuildOverlayPanes(Definition);
            var panes = basePanes.ToList();
            var hotkeysIndex = panes.FindIndex(pane => pane.Kind == OverlayPaneKind.Hotkeys && pane.Key == SynthesizedHotkeysPaneKey);
            if (hotkeysIndex < 0)
                hotkeysIndex = panes.FindIndex(pane => pane.Kind == OverlayPaneKind.Hotkeys);

            var customKeys = _customHotkeys.Select(item => item.Key).ToArray();
            if (hotkeysIndex >= 0)
            {
                var target = panes[hotkeysIndex];
                panes[hotkeysIndex] = new OverlayPane(
                    target.Key,
                    target.TitleKey,
                    target.Kind,
                    Array.AsReadOnly(target.ItemKeys.Concat(customKeys).ToArray()),
                    target.DefaultPerRow)
                {
                    DefaultHiddenKeys = target.DefaultHiddenKeys,
                };
            }
            else
            {
                var key = SynthesizedHotkeysPaneKey;
                for (var suffix = 1; panes.Exists(pane => pane.Key == key); suffix++)
                    key = $"{SynthesizedHotkeysPaneKey}.{suffix}";
                panes.Add(new OverlayPane(key, string.Empty, OverlayPaneKind.Hotkeys, Array.AsReadOnly(customKeys)));
            }

            _effectivePanes = panes.AsReadOnly();
        }
        private void AppendCustomHotkeyToLayout(string key)
        {
            var hotkeyPane = FindPreferredHotkeysPane(_effectivePanes);
            if (hotkeyPane is null)
                return;

            var existingPane = _overlayLayout.Panes.FirstOrDefault(pane => string.Equals(pane.PaneKey, hotkeyPane.Key, StringComparison.Ordinal));
            if (existingPane is null)
            {
                ApplyOverlayLayout(OverlayLayoutReconcile.Apply(_overlayLayout, _effectivePanes, Owner, _standalonePanels, StyleDefaults));
                return;
            }

            if (OverlayItemHelper.ContainsKey(existingPane.Order, key))
                return;

            ApplyOverlayLayout(OverlayLayoutEdit.Update(_overlayLayout, hotkeyPane.Key, pane => pane with
            {
                Order = OverlayItemHelper.WithKey(pane.Order, key),
                Hidden = OverlayItemHelper.WithoutKey(pane.Hidden, key),
            }));
        }
        private void RemoveCustomHotkeyFromLayout(string key)
        {
            var updated = _overlayLayout;
            for (var i = 0; i < _overlayLayout.Panes.Count; i++)
            {
                var pane = _overlayLayout.Panes[i];
                if (OverlayItemHelper.ContainsKey(pane.Order, key) || OverlayItemHelper.ContainsKey(pane.Hidden, key))
                {
                    updated = OverlayLayoutEdit.Update(updated, pane.PaneKey, target => target with
                    {
                        Order = OverlayItemHelper.WithoutKey(target.Order, key),
                        Hidden = OverlayItemHelper.WithoutKey(target.Hidden, key),
                    });
                }
            }

            if (_customHotkeys.Count == 0 && updated.Panes.Count != _effectivePanes.Count)
                updated = OverlayLayoutReconcile.Apply(updated, _effectivePanes, Owner, _standalonePanels, StyleDefaults);

            if (!ReferenceEquals(updated, _overlayLayout))
                ApplyOverlayLayout(updated);
        }
        private static OverlayPane? FindPreferredHotkeysPane(IReadOnlyList<OverlayPane> panes)
        {
            var key = OverlayLayoutLimits.FindPrimaryPaneKey(panes, OverlayPaneKind.Hotkeys);
            if (key is null)
                return null;
            for (var i = 0; i < panes.Count; i++)
                if (string.Equals(panes[i].Key, key, StringComparison.Ordinal))
                    return panes[i];
            return null;
        }
        public bool ClearHotkey(string key) => SetHotkey(key, enabled: false, default);
        public (bool Enabled, HotkeyChord Chord) ReadHotkey(string key)
            => _hotkeys.TryGetValue(key, out var value) ? (value.Enabled, value.Chord) : (false, default);
        public HostPreferenceRead ReadPreference(HostPreferenceKey key, SettingValueKind kind) => !_preferences.TryGetValue(key, out var value) ? new(HostPreferenceReadKind.UnknownPreference, default) : value.Kind != kind ? new(HostPreferenceReadKind.WrongKind, default) : new(HostPreferenceReadKind.Found, value);
        public bool SetPreference(HostPreferenceKey key, SettingValue value)
        {
            if (_closed || !Defaults.Validate(key, value, out var normalized)) return false;
            _preferences[key] = normalized;
            MarkDeclarationsChanged();
            _preferencesDirty = true;
            _dirtyPreferenceKeys.Add(key);
            _preferenceStore.QueueSave(new(Owner.Rotation, _preferences.ToDictionary(x => x.Key.ToString(), x => StoredValue.From(x.Value), StringComparer.Ordinal)), ++_preferenceRevision);
            return true;
        }
        // 会话切换、宿主配置变更和异步存档恢复都要合入宿主全局胶囊、外观与主浮窗设置。
        // 未激活包和加载中的默认布局不得抢先迁移。
        public void SyncSharedOverlay()
        {
            if (_ownerService is not { } service || !ReferenceEquals(service.Current, this))
                return;

            var layout = _overlayLayout;
            if (service._configuration.StatusCapsule is { } sharedCapsule)
            {
                layout = layout with
                {
                    CapsuleX = sharedCapsule.X,
                    CapsuleY = sharedCapsule.Y,
                    CapsuleVisible = sharedCapsule.Visible,
                    CapsuleCompact = sharedCapsule.Compact,
                    CapsuleCompactHidesOverlays = sharedCapsule.CompactHidesOverlays,
                    CapsuleActivityVisible = sharedCapsule.ActivityCapsuleVisible,
                    CapsuleScale = sharedCapsule.Scale,
                    CapsuleBackgroundAlpha = sharedCapsule.BackgroundAlpha,
                };
            }
            else if (_overlayRecovered || _overlayDirty)
            {
                if (service.UpdateCapsuleSettings(layout))
                    service._hostOverlayDirty = true;
            }

            if (_overlayRecovered || _overlayDirty)
                service.MigrateHostOverlayIfNeeded(layout, _effectivePanes, _loadedOverlayPayload is not null);

            var sharedStyle = (service._configuration.OverlayStyle ??= new OverlayStyleDefaults()).Normalize();
            layout = layout with
            {
                AccentColor = OverlayStyleDefaults.NormalizeAccent(sharedStyle.AccentColor),
                IconSize = sharedStyle.IconSize,
                PillHeight = sharedStyle.PillHeight,
                ItemSpacing = sharedStyle.ItemSpacing,
                HideTitleWhenLocked = sharedStyle.HideTitleWhenLocked,
                PaneTitles = sharedStyle.PaneTitles,
                Clickthrough = sharedStyle.Clickthrough,
            };

            if (service._configuration.SharedOverlay?.Normalize() is { } sharedOverlay)
            {
                var primaryControlsKey = OverlayLayoutLimits.FindPrimaryPaneKey(_effectivePanes, OverlayPaneKind.Controls);
                var primaryHotkeysKey = OverlayLayoutLimits.FindPrimaryPaneKey(_effectivePanes, OverlayPaneKind.Hotkeys);
                var panes = layout.Panes;
                var updatedPanes = new OverlayPaneLayout[panes.Count];
                var paneChanged = false;
                var placed = new List<OverlayPaneLayout>(panes.Count);

                for (var i = 0; i < panes.Count; i++)
                {
                    var pane = panes[i];
                    SharedOverlayPaneSettings? slot = null;
                    if (primaryControlsKey is not null && string.Equals(pane.PaneKey, primaryControlsKey, StringComparison.Ordinal))
                        slot = sharedOverlay.Controls;
                    else if (primaryHotkeysKey is not null && string.Equals(pane.PaneKey, primaryHotkeysKey, StringComparison.Ordinal))
                        slot = sharedOverlay.Hotkeys;

                    if (slot is null)
                    {
                        updatedPanes[i] = pane;
                        placed.Add(pane);
                        continue;
                    }

                    var x = pane.X;
                    var y = pane.Y;
                    if (slot.X is { } sx && slot.Y is { } sy && float.IsFinite(sx) && float.IsFinite(sy))
                    {
                        x = sx;
                        y = sy;
                    }
                    else
                    {
                        var fallback = placed.Count > 0
                            ? OverlayGrid.BelowPane(placed[^1])
                            : new System.Numerics.Vector2(OverlayLayoutLimits.DefaultOriginX, OverlayLayoutLimits.DefaultOriginY);
                        x = fallback.X;
                        y = fallback.Y;
                    }

                    var merged = pane with
                    {
                        Visible = slot.Visible,
                        X = x,
                        Y = y,
                        PerRow = slot.PerRow,
                        Alpha = slot.Alpha,
                        Locked = slot.Locked,
                    };
                    if (merged != pane)
                        paneChanged = true;
                    updatedPanes[i] = merged;
                    placed.Add(merged);
                }

                if (paneChanged)
                    layout = layout with { Panes = updatedPanes };
            }

            _overlayLayout = layout;
        }

        // 仅更新内存布局而不立刻触发落盘（供滑块拖动等高频交互节流使用，500ms 后或释放时统一落盘）。
        internal bool ApplyOverlayLayoutPreview(OverlayLayout mutated)
        {
            if (_closed || mutated is null) return false;
            var revision = ++_overlayRevision;
            _overlayLayout = mutated with { Revision = revision };
            _overlayDirty = true;
            _overlaySavePending = true;
            if (_ownerService is { } service && ReferenceEquals(service.Current, this))
                service.UpdateHostOverlay(_overlayLayout, _effectivePanes, markDirty: false);
            return true;
        }

        internal void FlushPendingOverlayPreviewIfNeeded()
        {
            if (!_overlaySavePending)
                return;
            _overlaySavePending = false;
            if (_ownerService is { } service && ReferenceEquals(service.Current, this))
                service.UpdateHostOverlay(_overlayLayout, _effectivePanes, markDirty: true);
            QueueOverlaySave(_overlayLayout, _overlayRevision);
        }

        // 布局更新（调用方须为框架线程，由渲染器在 IFrameworkUpdate 节流后调用，避免 Draw 内触发文件流）。
        public bool ApplyOverlayLayout(OverlayLayout mutated)
        {
            if (_closed || mutated is null) return false;
            var revision = ++_overlayRevision;
            _overlayLayout = mutated with { Revision = revision };
            _overlayDirty = true;
            _overlaySavePending = false;
            if (_ownerService is { } service && ReferenceEquals(service.Current, this))
                service.UpdateHostOverlay(_overlayLayout, _effectivePanes, markDirty: true);
            QueueOverlaySave(_overlayLayout, revision);
            return true;
        }

        private void QueueOverlaySave(OverlayLayout layout, long revision)
        {
            // 保留旧字段的读取能力，但不把全局胶囊、外观与主浮窗坐标/偏好复制到各职业的存档。
            var primaryControlsKey = OverlayLayoutLimits.FindPrimaryPaneKey(_effectivePanes, OverlayPaneKind.Controls);
            var primaryHotkeysKey = OverlayLayoutLimits.FindPrimaryPaneKey(_effectivePanes, OverlayPaneKind.Hotkeys);
            var sanitizedPanes = new OverlayPaneLayout[layout.Panes.Count];
            for (var i = 0; i < layout.Panes.Count; i++)
            {
                var pane = layout.Panes[i];
                var isPrimaryControls = primaryControlsKey is not null && string.Equals(pane.PaneKey, primaryControlsKey, StringComparison.Ordinal);
                var isPrimaryHotkeys = primaryHotkeysKey is not null && string.Equals(pane.PaneKey, primaryHotkeysKey, StringComparison.Ordinal);
                if (isPrimaryControls || isPrimaryHotkeys)
                {
                    sanitizedPanes[i] = pane with
                    {
                        Visible = true,
                        X = OverlayLayoutLimits.DefaultOriginX,
                        Y = OverlayLayoutLimits.DefaultOriginY,
                        PerRow = isPrimaryHotkeys ? OverlayLayoutLimits.DefaultHotkeysPerRow : OverlayLayoutLimits.DefaultControlsPerRow,
                        Alpha = OverlayLayoutLimits.DefaultPaneAlpha,
                        Locked = true,
                    };
                }
                else
                {
                    sanitizedPanes[i] = pane;
                }
            }

            _overlayStore.QueueSave(layout with
            {
                Panes = sanitizedPanes,
                AccentColor = OverlayLayoutLimits.DefaultAccentColor(),
                Clickthrough = false,
                IconSize = OverlayLayoutLimits.DefaultIconSize,
                PillHeight = OverlayLayoutLimits.DefaultPillHeight,
                ItemSpacing = OverlayLayoutLimits.DefaultItemSpacing,
                HideTitleWhenLocked = OverlayLayoutLimits.DefaultHideTitleWhenLocked,
                PaneTitles = OverlayLayoutLimits.DefaultPaneTitles,
                CapsuleX = null,
                CapsuleY = null,
                CapsuleVisible = OverlayLayoutLimits.DefaultCapsuleVisible,
                CapsuleCompact = false,
                CapsuleCompactHidesOverlays = false,
                CapsuleActivityVisible = OverlayLayoutLimits.DefaultCapsuleActivityVisible,
                CapsuleScale = OverlayLayoutLimits.DefaultCapsuleScale,
                CapsuleBackgroundAlpha = OverlayLayoutLimits.DefaultCapsuleBackgroundAlpha,
            }, revision);
        }
        // 没有存档时的新值取自宿主设置里的默认样式；用户在外观页调过的值一律保留存档原样。
        private OverlayStyleDefaults? StyleDefaults => _ownerService?._configuration?.OverlayStyle;

        // 首次 reconcile 收敛到这一处：`Panes` 与 `_standalonePanels` 是声明面，存档为 null 时各自拿到默认值。
        private OverlayLayout MigrateOverlay()
            => OverlayLayoutReconcile.Apply(null, Panes, Owner, _standalonePanels, StyleDefaults);

        [SuppressMessage("AEAssist4", "AEAS0010",
            Justification = "Result is read only after IsCompletedSuccessfully, so the call never blocks.")]
        private void ApplyRecoveredValues()
        {
            if (!_controlRecovered)
            {
                if (_controlLoad.IsFaulted)
                {
                    CoreLogger.Warning($"Failed to load {ControlPanelFile} for '{Owner.Rotation.RotationId.Value}': {_controlLoad.Exception?.GetBaseException().Message}");
                    _controlRecovered = true;
                }
                else if (_controlLoad.IsCompletedSuccessfully)
                {
                    var loaded = _controlLoad.Result;
                    _controlRevision = Math.Max(_controlRevision, loaded.Revision);
                    if (loaded.Recovery != AtomicJsonRecoveryKind.Defaults && loaded.Payload.Owner == Owner.Rotation)
                    {
                        RecordMigrations(Definition.Controls, loaded.Payload.Values);
                        var reconciled = Reconcile(Definition.Controls, loaded.Payload.Values);
                        if (_dirtyControlKeys.Count > 0)
                        {
                            foreach (var key in _dirtyControlKeys)
                                if (_controls.TryGetValue(key, out var edited))
                                    reconciled[key] = edited;
                            Replace(_controls, reconciled);
                            _controlStore.QueueSave(new(Owner.Rotation, Store(_controls)), ++_controlRevision);
                        }
                        else
                        {
                            Replace(_controls, reconciled);
                        }
                    }
                    else if (!_controlDirty)
                    {
                        Replace(_controls, Reconcile(Definition.Controls, new Dictionary<string, StoredValue>()));
                    }
                    MarkDeclarationsChanged();
                    _controlRecovered = true;
                }
            }
            if (!_settingsRecovered)
            {
                if (_settingsLoad.IsFaulted)
                {
                    CoreLogger.Warning($"Failed to load {PrivateSettingsFile} for '{Owner.Rotation.RotationId.Value}': {_settingsLoad.Exception?.GetBaseException().Message}");
                    _settingsRecovered = true;
                }
                else if (_settingsLoad.IsCompletedSuccessfully)
                {
                    var loaded = _settingsLoad.Result;
                    _settingsRevision = Math.Max(_settingsRevision, loaded.Revision);
                    if (loaded.Recovery != AtomicJsonRecoveryKind.Defaults && loaded.Payload.Owner == Owner.Rotation)
                    {
                        RecordMigrations(Definition.Settings, loaded.Payload.Values);
                        var reconciled = Reconcile(Definition.Settings, loaded.Payload.Values);
                        if (_dirtySettingKeys.Count > 0)
                        {
                            foreach (var key in _dirtySettingKeys)
                                if (_settings.TryGetValue(key, out var edited))
                                    reconciled[key] = edited;
                            Replace(_settings, reconciled);
                            _settingsStore.QueueSave(new(Owner.Rotation, Store(_settings)), ++_settingsRevision);
                        }
                        else
                        {
                            Replace(_settings, reconciled);
                        }
                    }
                    else if (!_settingsDirty)
                    {
                        Replace(_settings, Reconcile(Definition.Settings, new Dictionary<string, StoredValue>()));
                    }
                    MarkDeclarationsChanged();
                    _settingsRecovered = true;
                }
            }
            if (!_preferencesRecovered)
            {
                if (_preferenceLoad.IsFaulted)
                {
                    CoreLogger.Warning($"Failed to load {HostPreferencesFile} for '{Owner.Rotation.RotationId.Value}': {_preferenceLoad.Exception?.GetBaseException().Message}");
                    _preferencesRecovered = true;
                }
                else if (_preferenceLoad.IsCompletedSuccessfully)
                {
                    var loaded = _preferenceLoad.Result;
                    _preferenceRevision = Math.Max(_preferenceRevision, loaded.Revision);
                    if (loaded.Recovery != AtomicJsonRecoveryKind.Defaults && loaded.Payload.Owner == Owner.Rotation)
                    {
                        foreach (var pair in loaded.Payload.Values)
                            if (pair.Value is not null && TryPreference(pair.Key, pair.Value, out var key, out var value) && !_dirtyPreferenceKeys.Contains(key))
                                _preferences[key] = value;
                        if (_dirtyPreferenceKeys.Count > 0)
                            _preferenceStore.QueueSave(new(Owner.Rotation, _preferences.ToDictionary(x => x.Key.ToString(), x => StoredValue.From(x.Value), StringComparer.Ordinal)), ++_preferenceRevision);
                    }
                    MarkDeclarationsChanged();
                    _preferencesRecovered = true;
                }
            }
            if (!_hotkeysRecovered)
            {
                if (_hotkeyLoad.IsFaulted)
                {
                    CoreLogger.Warning($"Failed to load {HotkeysFile} for '{Owner.Rotation.RotationId.Value}': {_hotkeyLoad.Exception?.GetBaseException().Message}");
                    _hotkeysRecovered = true;
                }
                else if (_hotkeyLoad.IsCompletedSuccessfully)
                {
                    var loaded = _hotkeyLoad.Result;
                    _hotkeyRevision = Math.Max(_hotkeyRevision, loaded.Revision);
                    if (loaded.Recovery != AtomicJsonRecoveryKind.Defaults && loaded.Payload.Owner == Owner.Rotation)
                    {
                        foreach (var item in Definition.Hotkeys)
                            if (!_dirtyHotkeyKeys.Contains(item.Key)
                                && loaded.Payload.Values.TryGetValue(item.Key, out var stored)
                                && NormalizeRestoredHotkey(stored) is { } normalized)
                                _hotkeys[item.Key] = normalized;

                        if (!_hotkeysDirty)
                            RestoreCustomHotkeys(loaded.Payload.CustomHotkeys, loaded.Payload.Values);
                        else
                            SaveHotkeys();
                    }
                    _hotkeyOrderDirty = true;
                    MarkDeclarationsChanged();
                    _hotkeysRecovered = true;

                    if (!_overlayDirty && _customHotkeys.Count > 0)
                    {
                        _overlayLayout = _overlayRecovered && _loadedOverlayPayload is not null
                            ? OverlayLayoutReconcile.Apply(_loadedOverlayPayload, _effectivePanes, Owner, _standalonePanels, StyleDefaults)
                            : MigrateOverlay();
                        SyncSharedOverlay();
                    }
                }
            }
            // 仅当真正从磁盘读取成功且所有者匹配时才覆盖默认布局（Defaults 回退仅表示缺失或损坏）。
            if (!_overlayRecovered)
            {
                if (_overlayLoad.IsFaulted)
                {
                    CoreLogger.Warning($"Failed to load {OverlayLayoutFile} for '{Owner.Rotation.RotationId.Value}': {_overlayLoad.Exception?.GetBaseException().Message}");
                    _overlayRecovered = true;
                }
                else if (_overlayLoad.IsCompletedSuccessfully && !_overlayDirty)
                {
                    var loaded = _overlayLoad.Result;
                    _overlayRevision = loaded.Revision;
                    _loadedOverlayPayload = loaded.Recovery == AtomicJsonRecoveryKind.Defaults || loaded.Payload.Owner.Rotation != Owner.Rotation
                        ? null
                        : loaded.Payload;
                    _overlayLayout = _loadedOverlayPayload is null
                        ? MigrateOverlay()
                        : OverlayLayoutReconcile.Apply(_loadedOverlayPayload, _effectivePanes, Owner, _standalonePanels, StyleDefaults);
                    _overlayRecovered = true;
                    SyncSharedOverlay();
                }
                else if (_overlayLoad.IsCompletedSuccessfully)
                {
                    _overlayRecovered = true;
                }
            }
        }
        private static HotkeyOverride? NormalizeRestoredHotkey(HotkeyOverride? stored)
        {
            if (stored is null || stored.Chord.KeyCode < 0)
                return null;
            return stored.Chord.KeyCode == 0 ? stored with { Chord = default } : stored;
        }
        private void RestoreCustomHotkeys(List<CustomHotkeyDefinition>? storedCustomHotkeys, Dictionary<string, HotkeyOverride> storedOverrides)
        {
            _customHotkeys.Clear();
            _customHotkeysByKey.Clear();
            if (storedCustomHotkeys is null || storedCustomHotkeys.Count == 0)
            {
                RebuildCustomHotkeyDeclarations();
                return;
            }

            var maxSequence = 0;
            for (var i = 0; i < storedCustomHotkeys.Count; i++)
            {
                var entry = storedCustomHotkeys[i];
                if (entry is null || entry.ActionId == 0 || !CustomHotkeyDefinition.IsCustomKey(entry.Key))
                    continue;
                if (_hotkeys.ContainsKey(entry.Key))
                    continue;

                if (int.TryParse(entry.Key.AsSpan(CustomHotkeyDefinition.KeyPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var seq) && seq > maxSequence)
                    maxSequence = seq;

                var kind = Enum.IsDefined(entry.TargetKind) ? entry.TargetKind : CustomHotkeyTargetKind.Default;
                var slot = CustomHotkeyDefinition.ClampPartySlot(entry.PartySlot);
                var label = string.IsNullOrWhiteSpace(entry.Label) ? $"#{entry.ActionId}" : entry.Label;
                var normalized = new CustomHotkeyDefinition(entry.Key, entry.ActionId, label, kind, slot, entry.CombatOnly);
                _customHotkeys.Add(normalized);
                _customHotkeysByKey[normalized.Key] = normalized;
                _hotkeys[normalized.Key] = NormalizeRestoredHotkey(storedOverrides.GetValueOrDefault(normalized.Key)) ?? new(Enabled: true, default);
            }

            var nextSequence = maxSequence < int.MaxValue ? maxSequence + 1 : int.MaxValue;
            _nextCustomHotkeySequence = Math.Max(_nextCustomHotkeySequence, nextSequence);
            RebuildCustomHotkeyDeclarations();
            if (_customHotkeys.Count > 0)
                _customHotkeysVersion++;
        }
        private static void Replace<TKey, TValue>(Dictionary<TKey, TValue> destination, Dictionary<TKey, TValue> source) where TKey : notnull { destination.Clear(); foreach (var pair in source) destination.Add(pair.Key, pair.Value); }
        private bool SetValue(IReadOnlyList<UiControl> schema, Dictionary<string, SettingValue> values, string key, SettingValue value, Action save)
        {
            if (_closed || schema.FirstOrDefault(x => x.Key == key) is not { } definition || !ValidateValue(definition, value)) return false;
            values[key] = value;
            MarkDeclarationsChanged();
            save();
            return true;
        }
        private void RecordMigrations(IReadOnlyList<UiControl> schema, IReadOnlyDictionary<string, StoredValue> stored)
        {
            foreach (var definition in schema.Where(x => x.Kind != UiControlKind.Button))
            {
                var expected = ExpectedKind(definition.Kind);
                var value = stored.GetValueOrDefault(definition.Key);
                if (!TryRestoreValue(definition, value, out _))
                    _migrationDiagnostics.Add(new(definition.Key, expected, value?.Kind, true));
            }
        }
        private static Dictionary<string, StoredValue> Store(Dictionary<string, SettingValue> values) => values.ToDictionary(x => x.Key, x => StoredValue.From(x.Value), StringComparer.Ordinal);
    }

    private static bool TryPreference(string name, StoredValue stored, out HostPreferenceKey key, out SettingValue value) { value = default; return Enum.TryParse(name, false, out key) && stored.TryValue(out value) && Defaults.Validate(key, value, out value); }
    // 缺失整个字典时让 AtomicJsonStore 尝试备份，单条无效值在恢复时单独跳过。
    // 内部结构：控件/设定的持久化文件。
    public sealed record ValueFile(
        RotationIdentity Owner,
        // 设定键 → 落盘值。
        Dictionary<string, StoredValue> Values) : IJsonOnDeserialized
    {
        void IJsonOnDeserialized.OnDeserialized() => ArgumentNullException.ThrowIfNull(Values);
    }

    // 内部结构：宿主偏好的持久化文件。
    public sealed record PreferenceFile(
        RotationIdentity Owner,
        // 偏好键 → 落盘值。
        Dictionary<string, StoredValue> Values) : IJsonOnDeserialized
    {
        void IJsonOnDeserialized.OnDeserialized() => ArgumentNullException.ThrowIfNull(Values);
    }

    // 内部结构：热键持久化文件。
    public sealed record HotkeyFile(
        RotationIdentity Owner,
        // 热键 key → 覆盖项。
        Dictionary<string, HotkeyOverride> Values,
        // 用户自定义技能热键（旧存档缺省为 null）。
        List<CustomHotkeyDefinition>? CustomHotkeys = null) : IJsonOnDeserialized
    {
        void IJsonOnDeserialized.OnDeserialized() => ArgumentNullException.ThrowIfNull(Values);
    }

    // 内部结构：热键覆盖（启用 + 键位）。
    public sealed record HotkeyOverride(
        bool Enabled,
        HotkeyChord Chord);

    // 内部结构：设定值的落盘表示与类型化还原。
    public sealed record StoredValue(
        SettingValueKind Kind,
        // Bool 分量。
        bool Bool = false,
        // OptionKey/Text 分量。
        string? Text = null,
        // FiniteDouble 分量。
        double Number = 0,
        // Int64 分量。
        long Integer = 0,
        // OrderedUniqueList 分量。
        string[]? Items = null,
        // CustomOpenerSteps 分量。
        CustomOpenerStep[]? OpenerSteps = null)
    {
        public static StoredValue From(SettingValue value) => new(value.Kind, value.Bool, value.Text, value.Number, value.Integer, value.Items?.ToArray(), value.OpenerSteps?.ToArray());
        public bool TryValue(out SettingValue value)
        {
            try
            {
                value = Kind switch
                {
                    SettingValueKind.Bool => SettingValue.FromBool(Bool),
                    SettingValueKind.OptionKey when Text is not null => SettingValue.FromOptionKey(Text),
                    SettingValueKind.FiniteDouble => SettingValue.FromFiniteDouble(Number),
                    SettingValueKind.Text when Text is not null => SettingValue.FromText(Text),
                    SettingValueKind.Int64 => SettingValue.FromInt64(Integer),
                    SettingValueKind.OrderedUniqueList when Items is not null => SettingValue.FromOrderedUniqueList(Items),
                    SettingValueKind.CustomOpenerSteps when OpenerSteps is not null => SettingValue.FromCustomOpenerSteps(OpenerSteps),
                    _ => default
                };
                return value.Kind == Kind;
            }
            catch (ArgumentException)
            {
                value = default;
                return false;
            }
        }
    }
    // 内部结构：宿主偏好的默认值与校验。
    private static class Defaults
    {
        public static Dictionary<HostPreferenceKey, SettingValue> Preferences() => new() { [HostPreferenceKey.WeaveSafetyMarginMs] = SettingValue.FromFiniteDouble(100), [HostPreferenceKey.TargetSwitchDelayMs] = SettingValue.FromFiniteDouble(150), [HostPreferenceKey.AllowMovementActions] = SettingValue.FromBool(true) };
        public static bool Validate(HostPreferenceKey key, SettingValue value, out SettingValue normalized) { normalized = value; if (key == HostPreferenceKey.AllowMovementActions) return value.Kind == SettingValueKind.Bool; if (value.Kind != SettingValueKind.FiniteDouble) return false; normalized = SettingValue.FromFiniteDouble(Math.Clamp(value.Number, 0, key == HostPreferenceKey.WeaveSafetyMarginMs ? 500 : 1000)); return true; }
    }
}
