using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.CombatRoutine.Ui;

// 设置面板：需要细调时从状态胶囊处展开的一栏，装当前 ACR 的全部设置。
// 它贴着胶囊展开——先看游戏窗口里胶囊上下哪边放得下：下方够高就往下，不够而上方更宽敞就往上；
// 左右则与胶囊左对齐，放不下就改成右对齐，始终留在游戏窗口里。高度从 0 长到全高并带一点回弹。
// 相对旧的设置页多了三件事——能搜索；改过的项左侧有色条、说明换成"已改 · 默认：…"并带一个恢复按钮；
// 还能只看改过的。契约里没有"高级项"的标记，所以公开控件与私有设置全部按分段列出，不做收起。
// 热键与浮层排版、外观、更新日志也收在这里（页签切换，画的是 ACR 总览窗口里的同一页），不另开窗口；
// 这几页更宽，切过去时面板用弹簧变宽变高，宽度不超过游戏窗口里放得下的范围。
// 左下角是打开主界面与宿主设置的入口。
internal sealed class SettingsDrawer
{
    internal const string WindowId = "###aeassist-settings-drawer";

    /// <summary>滑入 / 滑出用时（秒）。</summary>
    internal const float OpenSeconds = 0.22f;

    // 以下尺寸取自设计稿（逻辑像素）：抽屉 420×620、内边距 18、各块间距 12；设置行内边距 9×10、圆角 8、元素间距 10。
    private const float Width = 460f;
    private const float MaxHeight = 620f;
    private const int TabRotation = 0;
    private const int TabHotkeys = 1;
    private const int TabStyle = 2;
    private const int TabChangelog = 3;
    private const int TabCount = 4;
    private const float Margin = 12f;
    private const float MinHeight = 320f;
    private const float AnchorGap = 8f;
    private const float Gap = 12f;
    private const float RowPadX = 10f;
    private const float RowPadY = 9f;
    private const float RowGap = 10f;
    private const float RowRadius = 8f;
    private const float RowSpacing = 6f;
    private const float ModWidth = 3f;
    private const float ResetSide = 26f;
    private const float StackGap = 8f;
    private const string Ellipsis = "\u2026";

    private readonly IBindingDispatcher _dispatcher;
    private readonly IClock? _clock;
    private readonly Func<OverlayLayout> _current;
    private readonly Func<OverlayLayout, bool> _apply;
    private readonly AcrHubWindow? _hub;
    private readonly HostWindowSwitchboard? _hostWindows;
    private readonly string[] _tabLabels = new string[TabCount];
    private int _tab;
    private float _width;
    private float _widthVelocity;
    private float _maxHeight;
    private float _maxHeightVelocity;
    private bool _open;
    private float _progress;
    private bool _hasAnchor;
    private Vector2 _anchorMin;
    private Vector2 _anchorMax;
    private string _search = string.Empty;
    private bool _onlyModified;
    private UiDangerButtonState _resetState;
    private Vector4 _accent;
    private int _filterLabelCount = -1;
    private string _filterLabel = string.Empty;
    private IRotationUiSession? _lastSession;
    private readonly Dictionary<string, string> _modifiedSubCache = new(StringComparer.Ordinal);
    private string? _modifiedSubTemplate;
    private string? _modifiedOnText;
    private string? _modifiedOffText;

    public SettingsDrawer(IBindingDispatcher dispatcher, IClock? clock, Func<OverlayLayout> current, Func<OverlayLayout, bool> apply,
        AcrHubWindow? hub = null, HostWindowSwitchboard? hostWindows = null)
    {
        _dispatcher = dispatcher;
        _clock = clock;
        _current = current;
        _apply = apply;
        _hub = hub;
        _hostWindows = hostWindows;
    }

    // 纯函数：各页签想要的宽度与最高高度（逻辑像素）。循环页是一列设置行；热键页精简为 4 要素后收窄至 560。
    internal static float TabWidth(int tab) => tab switch
    {
        TabHotkeys => 560f,
        TabStyle => 540f,
        TabChangelog => 520f,
        _ => Width,
    };

    internal static float TabMaxHeight(int tab) => tab == TabRotation ? MaxHeight : 700f;

    // 纯函数：想要的宽度放进游戏窗口后实际能给多宽——两边各留 margin，再窄也不小于 minimum（窗口比这还窄时就占满能用的宽度）。
    internal static float FitWidth(float wanted, float viewWidth, float margin, float minimum)
    {
        var room = MathF.Max(1f, viewWidth - margin * 2f);
        return Math.Clamp(wanted, MathF.Min(minimum, room), room);
    }

    public bool IsOpen => _open;

    public float Progress => _progress;

    public void Toggle() => SetOpen(!_open);

    public void Open() => SetOpen(true);

    public void Close() => SetOpen(false);

    // 换 ACR 时收起并清掉筛选，免得上一个职业的搜索词留在新职业上。
    public void Reset()
    {
        _lastSession = null;
        _open = false;
        _progress = 0f;
        _search = string.Empty;
        _onlyModified = false;
        _resetState.Reset();
        _tab = TabRotation;
        _width = 0f;
    }

    // 状态胶囊每帧报告自己在屏幕上的位置：面板贴着它展开，胶囊拖到哪面板跟到哪。
    public void SetAnchor(Vector2 min, Vector2 max)
    {
        _anchorMin = min;
        _anchorMax = max;
        _hasAnchor = true;
    }

    // 纯函数：面板展开后的左上角、高度，以及是不是往上展开。
    // 竖直方向：锚点下方至少放得下 minHeight 就往下；放不下、而上方比下方宽敞，才往上；高度取那一侧的可用高度，不超过 maxHeight。
    // 水平方向：与锚点左对齐；右边放不下就与锚点右对齐；最后整体拉回视口内（四周留 margin）。
    internal static void Place(Vector2 anchorMin, Vector2 anchorMax, Vector2 viewMin, Vector2 viewMax, float width, float maxHeight, float minHeight,
        float gap, float margin, out Vector2 position, out float height, out bool upward)
    {
        var roomBelow = viewMax.Y - margin - (anchorMax.Y + gap);
        var roomAbove = anchorMin.Y - gap - (viewMin.Y + margin);
        upward = roomBelow < minHeight && roomAbove > roomBelow;

        var viewRoom = MathF.Max(1f, viewMax.Y - viewMin.Y - margin * 2f);
        var lowest = MathF.Min(minHeight, viewRoom);
        height = MathF.Min(viewRoom, Math.Clamp(upward ? roomAbove : roomBelow, lowest, MathF.Max(lowest, maxHeight)));

        var x = anchorMin.X;
        if (x + width > viewMax.X - margin)
            x = anchorMax.X - width;
        x = Math.Clamp(x, viewMin.X + margin, MathF.Max(viewMin.X + margin, viewMax.X - margin - width));
        var y = upward ? anchorMin.Y - gap - height : anchorMax.Y + gap;
        y = Math.Clamp(y, viewMin.Y + margin, MathF.Max(viewMin.Y + margin, viewMax.Y - margin - height));
        position = new Vector2(x, y);
    }

    // 纯函数：展开进度为 progress 时面板露出的高度——从 0 长到全高，中途略微冲过全高再落回来（回弹）。
    internal static float GrownHeight(float fullHeight, float progress)
        => MathF.Max(1f, MathF.Floor(fullHeight * UiAnim.EaseOutBack(progress, 0.9f)));

    public void Draw(IRotationUiSession session, OverlayLayout layout, bool capsuleVisible, LoadedRotation? rotation = null)
    {
        if (!ReferenceEquals(session, _lastSession))
        {
            if (_lastSession is not null)
                Reset();
            _lastSession = session;
        }

        // 胶囊被隐藏时面板没有可贴的地方，直接收起。
        if (!capsuleVisible)
        {
            _open = false;
            _progress = 0f;
        }

        var deltaTime = ImGui.GetIO().DeltaTime;
        _progress = UiAnim.Step(_progress, _open ? 1f : 0f, deltaTime, OpenSeconds);
        if (_progress <= 0f)
        {
            // 完全收起后忘掉当前宽度：下次展开直接用那一页的宽度，不从上次的宽度滑过来。
            _width = 0f;
            return;
        }

        _accent = OverlayItemHelper.ToVector4(layout.AccentColor);
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        // 切页签时面板的宽度与最高高度用弹簧追向那一页想要的尺寸；宽度先按游戏窗口放得下的范围收一下。
        var wantedWidth = FitWidth(TabWidth(_tab) * scale, viewport.Size.X, Margin * scale, Width * scale);
        var wantedMaxHeight = TabMaxHeight(_tab) * scale;
        if (_width <= 0f)
        {
            _width = wantedWidth;
            _widthVelocity = 0f;
            _maxHeight = wantedMaxHeight;
            _maxHeightVelocity = 0f;
        }
        else
        {
            UiAnim.SpringStep(ref _width, ref _widthVelocity, wantedWidth, deltaTime, 300f, 0.86f);
            UiAnim.SpringStep(ref _maxHeight, ref _maxHeightVelocity, wantedMaxHeight, deltaTime, 300f, 0.86f);
        }

        var width = MathF.Floor(_width);
        var viewMin = viewport.Pos;
        var viewMax = viewport.Pos + viewport.Size;
        // 还没拿到胶囊位置的那一帧：当作贴在视口顶部居中。
        var anchorMin = _hasAnchor ? _anchorMin : new Vector2(viewMin.X + (viewport.Size.X - width) * 0.5f, viewMin.Y + Margin * scale);
        var anchorMax = _hasAnchor ? _anchorMax : anchorMin + new Vector2(width, 0f);
        Place(anchorMin, anchorMax, viewMin, viewMax, width, MathF.Floor(_maxHeight), MinHeight * scale, AnchorGap * scale, Margin * scale,
            out var position, out var fullHeight, out var upward);
        // 展开：高度从 0 长到全高；往上展开时底边贴着胶囊不动。
        var height = GrownHeight(fullHeight, _progress);
        var top = upward ? position.Y + fullHeight - height : position.Y;
        ImGui.SetNextWindowPos(new Vector2(MathF.Floor(position.X), MathF.Floor(top)), ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(width, height), ImGuiCond.Always);

        using var fade = UiLayout.WithAlpha(Math.Clamp(_progress * 1.6f, 0.02f, 1f));
        using var theme = IslandTheme.Push(_accent, windowPaddingLogical: 18f, framePaddingYLogical: 4f);
        using var spacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, Gap * scale));
        using var window = UiWindow.Begin(
            WindowId,
            ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse
            | (!_open ? ImGuiWindowFlags.NoInputs : ImGuiWindowFlags.None));
        if (!window.Visible)
            return;

        DrawHeader(session, scale);

        if (AcrComponentRenderer.UnsavedSettingsNotice(session) is { } unsaved)
            StatusBadge.Warning(App.Loc("combat.settings_unsaved", unsaved)); // 设置未能保存（{0}），重启后会回退；详见日志

        IslandButton.Metrics(IslandButtonKind.Primary, out _, out var footerPadY, out _);
        var footerHeight = ImGui.GetTextLineHeight() + footerPadY * 2f * scale;
        var wrapReset = NeedsResetRow(ImGui.GetContentRegionAvail().X, scale);
        var footerSpace = (footerHeight + Gap * scale) * (wrapReset ? 2 : 1);
        var bodyHeight = MathF.Max(40f * scale, ImGui.GetContentRegionAvail().Y - footerSpace);
        // 热键、外观这几页里的内容可能比面板宽（游戏窗口很窄时），给一条横向滚动条兜底，不直接裁掉。
        var bodyFlags = UiScroll.Flags | (_tab == TabRotation ? ImGuiWindowFlags.None : ImGuiWindowFlags.HorizontalScrollbar);
        using (var body = ImRaii.Child("##drawer-body", new Vector2(0f, bodyHeight), false, bodyFlags))
        {
            if (body)
            {
                // 滚轮平滑滚动；内容滚到搜索栏、页脚边上时渐隐，不被一刀切断。
                using var scroll = UiScroll.Begin();
                // 换页签：新的一页淡入并滑到位。
                using var page = UiLayout.PageEnter("##drawer-page", _tab);
                switch (_tab)
                {
                    case TabHotkeys when _hub is not null:
                        using (UiLayout.WithItemSpacing(new Vector2(8f * scale, 6f * scale)))
                            _hub.DrawPanelsEmbedded(session, rotation, _apply);
                        break;
                    case TabStyle when _hub is not null:
                        using (UiLayout.WithItemSpacing(new Vector2(8f * scale, 6f * scale)))
                            _hub.DrawStyleEmbedded(session, _apply);
                        break;
                    case TabChangelog:
                        using (UiLayout.WithItemSpacing(new Vector2(8f * scale, 6f * scale)))
                            AcrHubWindow.DrawChangelogEmbedded(session);
                        break;
                    default:
                        DrawBody(session, scale);
                        break;
                }
            }
        }

        DrawFooter(session, footerHeight, scale, wrapReset);
    }

    private void SetOpen(bool open)
    {
        if (_open == open)
            return;
        _open = open;
        _resetState.Reset();
        // 每次打开都从完整列表开始，不留上一次的搜索词与筛选。
        if (open)
        {
            _search = string.Empty;
            _onlyModified = false;
        }
    }

    private void DrawHeader(IRotationUiSession session, float scale)
    {
        var closeSide = IslandButton.IconSide * scale;
        var available = ImGui.GetContentRegionAvail().X;
        // Ctrl+F：把键盘焦点交给搜索框。不在展开时自动聚焦——战斗中输入框一抢焦点，游戏的按键就失灵了。
        var focusSearch = ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.GetIO().KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.F, false);
        var searched = IslandSearchBox.Draw("##drawer-search", App.Loc("combat.drawer_search_hint"), ref _search, available - closeSide - 8f * scale, focus: focusSearch); // 搜索全部设置，例如"减伤"
        // 搜索只搜循环设置：在别的页签里一输入就跳回循环页，免得打了字却看不到结果。
        if ((searched || focusSearch) && (focusSearch || !string.IsNullOrWhiteSpace(_search)))
            _tab = TabRotation;
        ImGui.SameLine();
        var closeLabel = App.Loc("combat.drawer_close"); // 关闭
        if (IslandButton.Icon("##drawer-close", IslandGlyph.Close, filled: false, closeLabel))
            Close();
        UiTooltip.ForLast(closeLabel);

        var rotationLabel = App.Loc("combat.drawer_tab_rotation"); // 循环
        if (_tabLabels[TabRotation] != rotationLabel)
            _filterLabelCount = -1;
        _tabLabels[TabRotation] = rotationLabel;
        _tabLabels[TabHotkeys] = App.Loc("combat.drawer_tab_hotkeys");     // 面板
        _tabLabels[TabStyle] = App.Loc("combat.drawer_tab_style");         // 外观
        _tabLabels[TabChangelog] = App.Loc("combat.drawer_tab_changelog"); // 日志
        if (SegmentedTabs.Draw("##drawer-tabs", _tabLabels, ref _tab))
        {
            _resetState.Reset();
            // 离开循环页时清掉搜索词：搜索只对循环设置有效，留着会让人以为别的页也被筛过。
            if (_tab != TabRotation)
                _search = string.Empty;
        }

        // "只看改过的"只对循环设置有意义，别的页签不显示。
        if (_tab != TabRotation)
            return;

        var snapshot = session.Snapshot;
        var modified = SettingRows.CountModified(session.Definition.Controls, snapshot.Controls)
                       + SettingRows.CountModified(session.Definition.Settings, snapshot.Settings);
        if (modified != _filterLabelCount)
        {
            _filterLabelCount = modified;
            _filterLabel = App.Loc("combat.drawer_only_modified", modified); // 只看改过的 {0}
        }

        // 没有改过的项时筛选自动失效，免得列表空着却找不到原因。
        if (modified == 0)
            _onlyModified = false;
        var filterSize = IslandButton.Measure(_filterLabel, IslandButtonKind.Bordered);
        var filterX = ImGui.GetContentRegionMax().X - filterSize.X;
        if (ImGui.GetItemRectSize().X + 8f * scale + filterSize.X <= available)
            ImGui.SameLine(filterX, 0f);
        else
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), filterX));
        if (IslandButton.Draw("##drawer-only-modified", _filterLabel, IslandButtonKind.Bordered, _accent, isOn: _onlyModified, enabled: modified > 0))
            _onlyModified = !_onlyModified;
    }

    private void DrawBody(IRotationUiSession session, float scale)
    {
        using var rowSpacing = UiLayout.WithItemSpacing(new Vector2(8f * scale, RowSpacing * scale));
        var filtering = _onlyModified || !string.IsNullOrWhiteSpace(_search);
        var rows = DrawGroup(session, session.Definition.Controls, settings: false, App.Loc("combat.hub_controls_group"), scale); // 控制开关
        rows += DrawGroup(session, session.Definition.Settings, settings: true, App.Loc("combat.hub_settings_group"), scale); // 高级设置

        if (rows == 0)
        {
            UiEmptyState.Draw(filtering
                ? App.Loc("combat.drawer_no_match")         // 没有符合条件的设置
                : App.Loc("combat.hub_settings_empty"));    // 当前 ACR 未声明可配置项。
        }
    }

    /// <summary>在主窗口内嵌绘制当前 ACR 现代循环设置（共用搜索、已改标记、单项恢复与滑动开关）。</summary>
    public int DrawRotationSettingsEmbedded(IRotationUiSession session, ref string search, ref bool onlyModified, Vector4 accent, float scale)
    {
        _accent = accent;
        var prevSearch = _search;
        var prevOnlyMod = _onlyModified;
        _search = search;
        _onlyModified = onlyModified;

        var rows = DrawGroup(session, session.Definition.Controls, settings: false, App.Loc("combat.hub_controls_group"), scale, embedded: true); // 控制开关
        rows += DrawGroup(session, session.Definition.Settings, settings: true, App.Loc("combat.hub_settings_group"), scale, embedded: true); // 高级设置

        search = _search;
        onlyModified = _onlyModified;
        _search = prevSearch;
        _onlyModified = prevOnlyMod;
        return rows;
    }

    // 画一组设置（公开控件或私有设置），按分段出小标题；返回实际画出的行数。分段里没有命中的行时连标题也不画。
    private int DrawGroup(IRotationUiSession session, IReadOnlyList<UiControl> definitions, bool settings, string fallbackTitle, float scale,
        bool embedded = false)
    {
        if (definitions.Count == 0)
            return 0;

        var snapshot = settings ? session.Snapshot.Settings : session.Snapshot.Controls;
        var rows = 0;
        var sections = RotationUiService.GetCachedSections(session, definitions);
        for (var sectionIndex = 0; sectionIndex < sections.Count; sectionIndex++)
        {
            var section = sections[sectionIndex];
            var title = section.Key is { } key ? AcrComponentRenderer.LocalizeLabel(key) : fallbackTitle;
            var titleDrawn = false;
            for (var index = 0; index < section.Controls.Count; index++)
            {
                var definition = section.Controls[index];
                var label = AcrComponentRenderer.LocalizeLabel(definition.LabelKey);
                var description = string.IsNullOrEmpty(definition.DescriptionKey) ? null : AcrComponentRenderer.LocalizeLabel(definition.DescriptionKey);
                var read = snapshot.Read(definition.Key, AcrComponentRenderer.ExpectedKind(definition.Kind));
                var modified = SettingRows.IsModified(definition, read);
                if (_onlyModified && !modified)
                    continue;
                if (!SettingRows.Matches(_search, label, description, title))
                    continue;

                if (!titleDrawn)
                {
                    titleDrawn = true;
                    if (rows > 0)
                        UiLayout.Placeholder(new Vector2(1f, 4f * scale));
                    UiText.Disabled(title);
                }

                var target = embedded ? CombatSearchItems.MatchDynamic("acr:", definition.Key) : null;
                DrawRow(session, definition, settings, label, description, modified, read, scale, target);
                rows++;
            }
        }

        return rows;
    }

    private void DrawRow(IRotationUiSession session, UiControl definition, bool settings, string label, string? description,
        bool modified, in SettingRead read, float scale, string? target)
    {
        using var id = ImRaii.PushId(definition.Key);
        var drawList = ImGui.GetWindowDrawList();
        var applicable = session.IsApplicable(definition.Key);
        var found = read.Kind == SettingReadStatus.Found;
        // 开关、滑块、整数放在行的右侧；下拉的选项名往往很长，放到标题下面占满一行；
        // 文本、列表和按钮这类占地方的控件放到行的外面。
        var inline = found && definition.Kind is UiControlKind.Toggle or UiControlKind.Slider or UiControlKind.Integer;
        var stacked = found && definition.Kind == UiControlKind.Select;

        string? sub = description;
        if (modified)
        {
            var modifiedTemplate = App.Loc("combat.drawer_modified_default"); // 已改 · 默认：{0}
            var onText = App.Loc("combat.drawer_default_on"); // 开
            var offText = App.Loc("combat.drawer_default_off"); // 关
            if (!string.Equals(_modifiedSubTemplate, modifiedTemplate, StringComparison.Ordinal)
                || !string.Equals(_modifiedOnText, onText, StringComparison.Ordinal)
                || !string.Equals(_modifiedOffText, offText, StringComparison.Ordinal))
            {
                _modifiedSubTemplate = modifiedTemplate;
                _modifiedOnText = onText;
                _modifiedOffText = offText;
                _modifiedSubCache.Clear();
            }

            if (!_modifiedSubCache.TryGetValue(definition.Key, out sub))
            {
                var defaultText = SettingRows.DescribeDefault(
                    definition,
                    static key => AcrComponentRenderer.LocalizeLabel(key),
                    onText,
                    offText);
                sub = defaultText is null
                    ? App.Loc("combat.drawer_modified")                       // 已改
                    : App.Loc("combat.drawer_modified_default", defaultText); // 已改 · 默认：{0}
                if (_modifiedSubCache.Count >= 256)
                    _modifiedSubCache.Clear();
                _modifiedSubCache[definition.Key] = sub;
            }
        }

        var hasSub = !string.IsNullOrEmpty(sub);
        var titleHeight = ImGui.GetTextLineHeight();
        var subSize = UiFont.SmallSize;
        // 说明文字放不下一行就折成两行（再长才裁掉，完整内容在悬停提示里），不再一律截成一行加省略号。
        var rowLeft = ImGui.GetCursorScreenPos().X;
        var rowRight = rowLeft + ImGui.GetContentRegionAvail().X - RowPadX * scale;
        var inlineWidth = !inline ? 0f : (definition.Kind == UiControlKind.Toggle ? IslandSwitch.Width : AcrComponentRenderer.NumericWidgetWidth) * scale;
        var subRight = (modified ? (inline ? rowRight - inlineWidth - RowGap * scale : rowRight) - ResetSide * scale : inline ? rowRight - inlineWidth : rowRight) - RowGap * scale;
        var subWidth = MathF.Max(1f, subRight - (rowLeft + (RowPadX + ModWidth + RowGap) * scale));
        var subLineHeight = hasSub ? UiFont.Measure(sub!, subSize).Y : 0f;
        var subLines = hasSub ? UiFont.LineCount(UiFont.MeasureWrapped(sub!, subSize, subWidth).Y, subLineHeight, 2) : 0;
        var blockHeight = titleHeight + (hasSub ? 2f * scale + subLineHeight * subLines + 2f * scale : 0f);
        var frameHeight = ImGui.GetFrameHeight();
        var controlHeight = !inline ? 0f : definition.Kind == UiControlKind.Toggle ? IslandSwitch.Height * scale : frameHeight;
        var rowHeight = stacked
            ? RowPadY * 2f * scale + blockHeight + StackGap * scale + frameHeight
            : MathF.Max(RowPadY * 2f * scale + blockHeight, controlHeight + 12f * scale);
        rowHeight = MathF.Floor(rowHeight);

        var min = ImGui.GetCursorScreenPos();
        var width = ImGui.GetContentRegionAvail().X;
        UiLayout.Placeholder(new Vector2(width, rowHeight));
        var after = ImGui.GetCursorScreenPos();
        var max = new Vector2(min.X + width, min.Y + rowHeight);
        // 鼠标所在的那一行渐亮；"已改"色条从中间向两头长出来，恢复默认后缩回去。
        var rowId = ImGui.GetID("##row");
        var rowHover = UiAnim.Toggle(rowId, ImGui.IsWindowHovered(ImGuiHoveredFlags.AllowWhenBlockedByActiveItem) && ImGui.IsMouseHoveringRect(min, max));
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(UiColors.Mix(UiColors.IslandRow, UiColors.IslandTileHovered, rowHover * 0.55f)), RowRadius * scale);
        if (target is not null)
            SettingSearch.Mark(target, min, rowHeight);
        var modT = UiAnim.EaseOutCubic(UiAnim.Toggle(rowId ^ 0x9E3779B9u, modified, UiAnim.EnterSeconds));
        if (modT > 0f)
        {
            var barCenter = (min.Y + max.Y) * 0.5f;
            var barHalf = (rowHeight * 0.5f - RowPadY * scale) * modT;
            drawList.AddRectFilled(
                new Vector2(min.X + RowPadX * scale, barCenter - barHalf),
                new Vector2(min.X + (RowPadX + ModWidth) * scale, barCenter + barHalf),
                ImGui.GetColorU32(_accent with { W = modT }),
                2f * scale);
        }

        var right = max.X - RowPadX * scale;
        var controlWidth = !inline ? 0f : (definition.Kind == UiControlKind.Toggle ? IslandSwitch.Width : AcrComponentRenderer.NumericWidgetWidth) * scale;
        var controlX = right - controlWidth;
        var resetX = (inline ? controlX - RowGap * scale : right) - ResetSide * scale;
        var textRight = (modified ? resetX : inline ? controlX : right) - RowGap * scale;
        var textX = min.X + (RowPadX + ModWidth + RowGap) * scale;
        var blockTop = stacked ? min.Y + RowPadY * scale : min.Y + (rowHeight - blockHeight) * 0.5f;
        var dim = applicable ? 1f : 0.5f;

        var textWidth = MathF.Max(1f, textRight - textX);
        DrawFitted(drawList, new Vector2(MathF.Floor(textX), MathF.Floor(blockTop)), UiColors.IslandText with { W = dim }, label, ImGui.GetFontSize(), textWidth);
        if (hasSub)
        {
            var subTop = MathF.Floor(blockTop + titleHeight + 2f * scale);
            using (new ClipRectScope(drawList, new Vector2(textX, subTop), new Vector2(textX + textWidth, subTop + subLineHeight * subLines + 1f), true))
            {
                UiFont.DrawWrapped(drawList, new Vector2(MathF.Floor(textX), subTop), ImGui.GetColorU32(UiColors.IslandGrip with { W = dim }), sub!, subSize, textWidth);
            }
        }

        // 文字可能被右侧控件裁掉，完整的说明放进悬停提示；这一项此刻不生效（被别的设置关掉了）时，提示里说明原因。
        if ((description is not null || !applicable) && textRight > textX)
        {
            ImGui.SetCursorScreenPos(new Vector2(textX, MathF.Floor(blockTop)));
            UiLayout.Placeholder(new Vector2(textRight - textX, blockHeight));
            if (applicable)
                UiTooltip.ForLast(description!);
            else if (ImGui.IsItemHovered())
                UiTooltip.ForLast(description is null
                    ? App.Loc("combat.drawer_not_applicable")                               // 当前不生效：取决于其他设置
                    : $"{description}\n{App.Loc("combat.drawer_not_applicable")}");
        }

        if (modified)
        {
            ImGui.SetCursorScreenPos(new Vector2(MathF.Floor(resetX), MathF.Floor(blockTop + (blockHeight - ResetSide * scale) * 0.5f)));
            if (IslandButton.Icon("##reset", IslandGlyph.Reset, filled: false, label, sideLogical: ResetSide))
                Write(session, definition, settings, definition.DefaultValue);
            UiTooltip.ForLast(App.Loc("combat.drawer_reset_item")); // 恢复默认
        }

        if (inline)
        {
            ImGui.SetCursorScreenPos(new Vector2(MathF.Floor(controlX), MathF.Floor(min.Y + (rowHeight - controlHeight) * 0.5f)));
            if (definition.Kind == UiControlKind.Toggle)
            {
                if (IslandSwitch.Draw("##switch", label, read.Value.Bool, _accent, applicable))
                    Write(session, definition, settings, SettingValue.FromBool(!read.Value.Bool));
            }
            else
            {
                AcrComponentRenderer.DrawWidgetOnly(session, definition, settings, _dispatcher, "##value", _clock);
            }
        }
        else if (stacked)
        {
            ImGui.SetCursorScreenPos(new Vector2(MathF.Floor(textX), MathF.Floor(max.Y - RowPadY * scale - frameHeight)));
            AcrComponentRenderer.DrawWidgetOnly(session, definition, settings, _dispatcher, "##value", _clock, selectWidthLogical: (right - textX) / scale);
        }

        ImGui.SetCursorScreenPos(after);
        if (!inline && !stacked)
        {
            var widgetLabel = definition.Kind == UiControlKind.Button ? label : "##value";
            AcrComponentRenderer.DrawWidgetOnly(session, definition, settings, _dispatcher, widgetLabel, _clock);
        }
    }
    // 画一行文字；放不下时裁掉尾部并补一个省略号，提示后面还有内容（完整说明在悬停提示里）。
    private static void DrawFitted(ImDrawListPtr drawList, Vector2 position, Vector4 color, string text, float fontSize, float maxWidth)
    {
        var ink = ImGui.GetColorU32(color);
        if (UiFont.Measure(text, fontSize).X <= maxWidth)
        {
            UiFont.Draw(drawList, position, ink, text, fontSize);
            return;
        }

        var clipRight = position.X + MathF.Max(1f, maxWidth - UiFont.Measure(Ellipsis, fontSize).X);
        using (new ClipRectScope(drawList, new Vector2(position.X, position.Y - fontSize), new Vector2(clipRight, position.Y + fontSize * 2f), true))
        {
            UiFont.Draw(drawList, position, ink, text, fontSize);
        }
        UiFont.Draw(drawList, new Vector2(clipRight, position.Y), ink, Ellipsis, fontSize);
    }

    // 按两次点击中较宽的文案预留空间，确认时按钮保持在同一行。
    private bool NeedsResetRow(float available, float scale)
    {
        if (_tab != TabRotation || _hostWindows is null)
            return false;

        var left = _hostWindows.CanOpenMain
            ? IslandButton.Measure(App.Loc("combat.drawer_open_main"), IslandButtonKind.Bordered).X : 0f; // 主界面
        if (_hostWindows.CanOpenConfig)
            left += (left > 0f ? 6f * scale : 0f) + IslandButton.Measure(App.Loc("combat.drawer_open_config"), IslandButtonKind.Ghost).X; // 宿主设置
        var reset = IslandButton.Measure(App.Loc("combat.reset_defaults"), IslandButtonKind.Bordered).X; // 恢复本页默认值
        var confirm = IslandButton.Measure(App.Loc("combat.reset_defaults_confirm"), IslandButtonKind.Bordered).X; // 再点一次确认恢复默认
        return left > 0f && left + 8f * scale + MathF.Max(reset, confirm) > available;
    }

    private void DrawFooter(IRotationUiSession session, float rowHeight, float scale, bool wrapReset)
    {
        // 左下角：降级为 Ghost / Bordered 次级入口，避免视觉权重压过设置主体。
        var any = false;
        if (_hostWindows is { CanOpenMain: true } main)
        {
            if (IslandButton.Draw("##drawer-open-main", App.Loc("combat.drawer_open_main"), IslandButtonKind.Bordered, _accent, rowHeight: rowHeight)) // 主界面
                main.ToggleMain();
            UiTooltip.ForLast(App.Loc(main.IsMainOpen ? "combat.drawer_close_main_tip" : "combat.drawer_open_main_tip")); // 关闭 / 打开 AEAssist 主界面
            any = true;
        }

        if (_hostWindows is { CanOpenConfig: true } config)
        {
            if (any)
                ImGui.SameLine(0f, 6f * scale);
            if (IslandButton.Draw("##drawer-open-config", App.Loc("combat.drawer_open_config"), IslandButtonKind.Ghost, _accent, rowHeight: rowHeight)) // 宿主设置
                config.ToggleConfig();
            UiTooltip.ForLast(App.Loc(config.IsConfigOpen ? "combat.drawer_close_config_tip" : "combat.drawer_open_config_tip")); // 关闭 / 打开宿主设置窗口
            any = true;
        }

        // 右下角：恢复循环设置的默认值，只在循环页出现（外观页有自己的恢复按钮）。
        if (_tab != TabRotation)
            return;

        var nowMs = _clock?.ElapsedMs ?? (long)(ImGui.GetTime() * 1000.0);
        var armed = _resetState.IsArmed(nowMs);
        var resetLabel = armed
            ? App.Loc("combat.reset_defaults_confirm") // 再点一次确认恢复默认
            : App.Loc("combat.reset_defaults");        // 恢复本页默认值
        var resetSize = IslandButton.Measure(resetLabel, IslandButtonKind.Bordered);
        if (any && !wrapReset)
            ImGui.SameLine(ImGui.GetContentRegionMax().X - resetSize.X, 0f);
        else
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - resetSize.X));

        if (IslandButton.Draw("##drawer-reset-all", resetLabel, IslandButtonKind.Bordered, _accent, isOn: armed, rowHeight: rowHeight))
        {
            if (_resetState.OnClick(nowMs))
            {
                if (DefaultsReset.Apply(session) == 0)
                    CoreLogger.Warning("ACR defaults reset wrote nothing.");
            }
            return;
        }

        // 点击按钮以外的任意区域（含游戏画面）立即取消二次确认，且超时自动回退。
        if (armed && !ImGui.IsItemHovered() && UiMouse.ClickedAnywhere())
            _resetState.Reset();
    }

    private static void Write(IRotationUiSession session, UiControl definition, bool settings, SettingValue value)
    {
        var written = settings ? session.SetSetting(definition.Key, value) : session.SetControl(definition.Key, value);
        if (!written)
            CoreLogger.Warning($"Settings drawer could not write {definition.Key}.");
    }
}
