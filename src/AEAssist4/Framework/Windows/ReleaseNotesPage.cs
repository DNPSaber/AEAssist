using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Windows;

// 主窗口内的宿主更新日志。首次进入只看增量；手动进入可回看全部版本。
[Service]
internal sealed class ReleaseNotesPage
{
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ILocalization _localization;
    private readonly string _current;
    private readonly string? _previous;
    private readonly Card[] _cards = [];
    private readonly int _unreadCount;
    private string? _headingLanguage;
    private string? _heading;

    internal bool Pending { get; private set; }

    public ReleaseNotesPage(Configuration configuration, IDalamudPluginInterface pluginInterface,
        ILocalization localization, CoreVersionInfo version)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _localization = localization;
        _current = version.VersionNumber;
        if (ReleaseNotes.Parse(_current) is not { } current) return;
        var history = ReleaseNotes.Load(current);
        _cards = history.Select(CreateCard).ToArray();
        if (version.IsDebug || history.Length == 0 || history[0].Version != current) return;

        var previous = ReleaseNotes.Parse(configuration.LastSeenReleaseVersion);
        if (previous == null)
        {
            previous = ReleaseNotes.PreviousInstallation(pluginInterface.GetPluginConfigDirectory(), current) ?? current;
            // 新装从当前版本开始；老用户先保存旧基线，即使主窗口从未打开也不会丢掉这次升级。
            configuration.LastSeenReleaseVersion = previous.ToString();
            configuration.Save(pluginInterface);
        }
        _previous = previous.ToString();
        _unreadCount = history.Count(entry => entry.Version > previous);
        Pending = _unreadCount > 0;
    }

    private Card CreateCard(ReleaseNotes release)
    {
        // 在构建卡片时一次性完成按分类和前缀的合并分组，避免绘制热路径每帧分配。
        var zhSections = ReleaseNotes.GroupByCategoryAndPrefix(release.Items, chinese: true);
        var enSections = ReleaseNotes.GroupByCategoryAndPrefix(release.Items, chinese: false);
        return new Card
        {
            Id = $"release-notes-{release.Version}",
            Label = $"v{release.Version}",
            ContentsAction = () =>
            {
                if (release.Items.Length == 0)
                {
                    UiText.Wrapped(App.Loc("main.release_notes_maintenance")); // 此版本没有单独列出的功能变更。
                    return;
                }

                var scale = ImGuiHelpers.GlobalScale;
                var chinese = _localization.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                var sections = chinese ? zhSections : enSections;

                for (var s = 0; s < sections.Length; s++)
                {
                    var section = sections[s];
                    using var sectionId = ImRaii.PushId(s);

                    if (s > 0)
                    {
                        UiLayout.Placeholder(new Vector2(1f, 6f * scale));
                        UiLayout.Divider();
                        UiLayout.Placeholder(new Vector2(1f, 2f * scale));
                    }

                    var (heading, categoryColor) = section.Category switch
                    {
                        "feature" => (App.Loc("main.release_notes_feature"), UiColors.Accent()),         // 新增功能
                        "improvement" => (App.Loc("main.release_notes_improvement"), UiColors.Info),      // 功能优化
                        "job" => (App.Loc("main.release_notes_job"), UiColors.Warning),                   // 职业调整
                        "fix" => (App.Loc("main.release_notes_fix"), UiColors.Success),                   // 问题修复
                        _ => (null, UiColors.Accent()),
                    };

                    if (heading is not null)
                    {
                        using (UiColors.Push(ImGuiCol.Text, categoryColor))
                            UiText.Label(heading);
                        UiLayout.Placeholder(new Vector2(1f, 2f * scale));
                    }

                    for (var g = 0; g < section.Groups.Length; g++)
                    {
                        var group = section.Groups[g];
                        using var groupId = ImRaii.PushId(g);

                        if (group.Prefix is not null && group.Entries.Length >= 2)
                        {
                            if (g > 0)
                                UiLayout.Placeholder(new Vector2(1f, 3f * scale));
                            StatusBadge.Draw(group.Prefix, categoryColor);
                            using var indent = UiLayout.Indent(12f * scale);
                            for (var e = 0; e < group.Entries.Length; e++)
                                UiText.Bullet(group.Entries[e]);
                        }
                        else
                        {
                            UiText.Bullet(group.SingleFullText ?? group.Entries[0]);
                        }
                    }
                }
            },
        };
    }

    internal void Draw(bool recentOnly)
    {
        if (recentOnly && _headingLanguage != _localization.CurrentLanguage)
        {
            _headingLanguage = _localization.CurrentLanguage;
            _heading = App.Loc("main.release_notes_since", _previous, _current); // 从旧版升级到新版
        }
        UiSectionHeader.Draw(recentOnly ? _heading! : App.Loc("main.release_notes")); // 更新日志
        if (_cards.Length == 0)
            UiText.Disabled(App.Loc("main.release_notes_empty")); // 暂无可显示的更新日志。
        var count = recentOnly ? _unreadCount : _cards.Length;
        for (var i = 0; i < count; i++)
        {
            var card = _cards[i];
            card.AccentColor = UiColors.Accent();
            card.BackgroundColor = UiColors.SurfaceCard();
            card.Draw();
        }

        // 只有主窗口真正绘制日志后才记已读，不能在启动、打开设置或仅显示悬浮图标时消费。
        if (!Pending) return;
        Pending = false;
        _configuration.LastSeenReleaseVersion = _current;
        _configuration.Save(_pluginInterface);
    }
}
