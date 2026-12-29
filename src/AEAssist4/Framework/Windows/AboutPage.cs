using System.Diagnostics;
using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.OnlineData;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Windows;

// 主窗口内的"关于"页：展示插件 Logo、项目主页、Discord 社区与爱发电赞助入口，以及异步加载的 GitHub 贡献者网格卡片。
[Service]
internal sealed class AboutPage
{
    internal const string GitHubRepoUrl = "https://github.com/AEAssistDev/AEAssist";
    internal const string DiscordInviteUrl = "https://discord.gg/9zKsK9b6ba";
    internal const string AfdianSponsorUrl = "https://ifdian.net/a/aeassist";
    internal const string ContributorsGraphUrl = "https://github.com/AEAssistDev/AEAssist/graphs/contributors";

    private const float LogoLogicalSize = 84f;
    private const float LogoRoundingLogical = 16f;
    private const float AvatarLogicalSize = 52f;
    private const float RefreshButtonLogicalSide = 28f;

    private readonly IMemApiIcon _icons;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ILocalization _localization;
    private readonly GitHubContributorsService _contributors;
    private readonly string _versionText;
    private readonly Card _heroCard;
    private readonly Card _contributorsCard;
    private readonly Action _drawHeroAction;
    private readonly Action _drawContributorsAction;

    private string? _cachedLanguage;
    private GitHubContributorsSnapshot? _cachedSnapshot;
    private ContributorCardVm[] _viewModels = [];
    private string _titleText = string.Empty;
    private string _taglineText = string.Empty;
    private string _githubLabel = string.Empty;
    private string _discordLabel = string.Empty;
    private string _afdianLabel = string.Empty;
    private string _contributorsTitle = string.Empty;
    private string _contributorsCountText = string.Empty;
    private string _viewAllLabel = string.Empty;
    private string _refreshLabel = string.Empty;
    private string _refreshTooltip = string.Empty;
    private string _loadingText = string.Empty;
    private string _loadFailedText = string.Empty;
    private string _emptyText = string.Empty;
    private string _refreshFailedText = string.Empty;

    /// <summary>外部链接打开委托；测试环境可替换以避免真实拉起浏览器。</summary>
    internal Action<string> OpenUrl { get; set; } = OpenExternalUrl;

    public AboutPage(
        IMemApiIcon icons,
        IDalamudPluginInterface pluginInterface,
        ILocalization localization,
        CoreVersionInfo version,
        GitHubContributorsService contributors)
    {
        _icons = icons;
        _pluginInterface = pluginInterface;
        _localization = localization;
        _contributors = contributors;
        _versionText = version.DisplayText;
        _drawHeroAction = DrawHeroContent;
        _drawContributorsAction = DrawContributorsContent;
        _heroCard = new Card
        {
            Id = "about-hero",
            ContentsAction = _drawHeroAction,
        };
        _contributorsCard = new Card
        {
            Id = "about-contributors",
            ContentsAction = _drawContributorsAction,
        };
    }

    internal void Draw()
    {
        _contributors.EnsureLoaded();
        var snapshot = _contributors.Snapshot;
        EnsureViewCache(snapshot);

        UiSectionHeader.Draw(_titleText);

        _heroCard.AccentColor = UiColors.IslandBorder;
        _heroCard.BackgroundColor = UiColors.SurfaceCard();
        _heroCard.Draw();

        _contributorsCard.AccentColor = UiColors.IslandBorder;
        _contributorsCard.BackgroundColor = UiColors.SurfaceCard();
        _contributorsCard.Draw();
    }

    private void EnsureViewCache(GitHubContributorsSnapshot snapshot)
    {
        var language = _localization.CurrentLanguage;
        var languageChanged = !string.Equals(_cachedLanguage, language, StringComparison.Ordinal);
        var snapshotChanged = !ReferenceEquals(_cachedSnapshot, snapshot);
        if (!languageChanged && !snapshotChanged)
            return;

        if (languageChanged)
        {
            _cachedLanguage = language;
            _titleText = App.Loc("about.title"); // 关于
            _taglineText = App.Loc("about.tagline"); // 项目简介
            _githubLabel = App.Loc("about.github_button"); // GitHub 项目主页
            _discordLabel = App.Loc("about.discord_button"); // Discord 服务器
            _afdianLabel = App.Loc("about.afdian_button"); // 爱发电赞助
            _contributorsTitle = App.Loc("about.contributors_title"); // 项目贡献者
            _viewAllLabel = App.Loc("about.contributors_view_all"); // 贡献者榜单
            _refreshLabel = App.Loc("about.contributors_refresh"); // 刷新
            _refreshTooltip = App.Loc("about.contributors_refresh_tooltip"); // 刷新提示
            _loadingText = App.Loc("about.contributors_loading"); // 加载中
            _loadFailedText = App.Loc("about.contributors_load_failed"); // 加载失败
            _emptyText = App.Loc("about.contributors_empty"); // 暂无数据
            _refreshFailedText = App.Loc("about.contributors_refresh_failed"); // 刷新失败提示
        }

        _cachedSnapshot = snapshot;
        var items = snapshot.Contributors;
        _contributorsCountText = items.IsDefaultOrEmpty ? string.Empty : items.Length.ToString();

        if (items.IsDefaultOrEmpty)
        {
            _viewModels = [];
            return;
        }

        var vms = new ContributorCardVm[items.Length];
        for (var i = 0; i < items.Length; i++)
        {
            var c = items[i];
            vms[i] = new ContributorCardVm(
                c.Login,
                c.HtmlUrl,
                c.AvatarFilePath,
                $"##about-contributor-{c.Login}",
                $"{c.Login}##about-contributor-{c.Login}",
                AboutLayout.ComputeInitial(c.Login),
                App.Loc("about.contributor_commits", c.Contributions), // {0} 次提交
                App.Loc("about.contributor_tooltip", c.Login, c.HtmlUrl), // 点击访问主页
                AboutLayout.ComputeLoginHash(c.Login));
        }

        _viewModels = vms;
    }

    private void DrawHeroContent()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var start = ImGui.GetCursorScreenPos();
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var drawList = ImGui.GetWindowDrawList();

        var logoSide = MathF.Floor(LogoLogicalSize * scale);
        var logoMin = start;
        var logoMax = start + new Vector2(logoSide, logoSide);
        var logoRounding = LogoRoundingLogical * scale;

        if (_icons.TryGetLogo(out var logoWrap) && logoWrap is not null)
        {
            drawList.AddImageRounded(
                logoWrap.Handle,
                logoMin,
                logoMax,
                Vector2.Zero,
                Vector2.One,
                ImGui.GetColorU32(Vector4.One),
                logoRounding);
        }
        else
        {
            drawList.AddRectFilled(logoMin, logoMax, ImGui.GetColorU32(UiColors.IslandTile), logoRounding);
            const string fallbackText = "AE";
            var textSize = ImGui.CalcTextSize(fallbackText);
            UiFont.Text(drawList, logoMin + (new Vector2(logoSide) - textSize) * 0.5f, ImGui.GetColorU32(UiColors.Accent()), fallbackText);
        }

        drawList.AddRect(
            logoMin,
            logoMax,
            ImGui.GetColorU32(UiColors.Accent() with { W = 0.45f }),
            logoRounding,
            ImDrawFlags.None,
            MathF.Max(1f, 1.5f * scale));

        var gapX = 16f * scale;
        var rightX = start.X + logoSide + gapX;
        var rightW = MathF.Max(100f * scale, availW - logoSide - gapX);

        ImGui.SetCursorScreenPos(new Vector2(rightX, start.Y + 2f * scale));
        var pluginName = _pluginInterface.Manifest.Name ?? "AEAssist4";
        UiText.Label(pluginName);
        ImGui.SameLine(0f, 8f * scale);
        StatusBadge.Draw(_versionText, UiColors.Accent());

        ImGui.SetCursorScreenPos(new Vector2(rightX, ImGui.GetCursorScreenPos().Y + 2f * scale));
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(_taglineText);

        var buttonTop = ImGui.GetCursorScreenPos().Y + 8f * scale;
        ImGui.SetCursorScreenPos(new Vector2(rightX, buttonTop));

        var btnGap = 10f * scale;
        var rowGap = 4f * scale;
        var usedW = 0f;
        var buttonBottom = buttonTop;

        DrawHeroLinkButton(
            "##about-github",
            _githubLabel,
            IslandGlyph.GitHub,
            GitHubRepoUrl,
            null,
            rightX,
            rightW,
            btnGap,
            rowGap,
            ref usedW,
            ref buttonBottom);
        DrawHeroLinkButton(
            "##about-discord",
            _discordLabel,
            IslandGlyph.Discord,
            DiscordInviteUrl,
            UiColors.BrandDiscord,
            rightX,
            rightW,
            btnGap,
            rowGap,
            ref usedW,
            ref buttonBottom);
        DrawHeroLinkButton(
            "##about-afdian",
            _afdianLabel,
            IslandGlyph.Sponsor,
            AfdianSponsorUrl,
            UiColors.BrandAfdian,
            rightX,
            rightW,
            btnGap,
            rowGap,
            ref usedW,
            ref buttonBottom);

        var contentBottom = MathF.Max(logoMax.Y, buttonBottom);
        ImGui.SetCursorScreenPos(new Vector2(start.X, contentBottom));
        ImGui.Dummy(new Vector2(availW, 0f));
    }

    private void DrawHeroLinkButton(
        string id,
        string label,
        IslandGlyph glyph,
        string url,
        Vector4? tintColor,
        float rightX,
        float rightW,
        float btnGap,
        float rowGap,
        ref float usedW,
        ref float buttonBottom)
    {
        var btnWidth = IslandButton.MeasureLink(label).X;
        if (usedW > 0f)
        {
            if (usedW + btnGap + btnWidth <= rightW)
            {
                ImGui.SameLine(0f, btnGap);
                usedW += btnGap;
            }
            else
            {
                ImGui.SetCursorScreenPos(new Vector2(rightX, buttonBottom + rowGap));
                usedW = 0f;
            }
        }

        if (IslandButton.Link(id, label, glyph, tintColor))
            OpenUrl(url);
        if (ImGui.IsItemHovered())
            UiTooltip.ForLast(url);

        usedW += btnWidth;
        buttonBottom = MathF.Max(buttonBottom, ImGui.GetItemRectMax().Y);
    }

    private void DrawContributorsContent()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var headerStart = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        var snapshot = _cachedSnapshot ?? _contributors.Snapshot;

        var titleSize = ImGui.CalcTextSize(_contributorsTitle);
        var badgeSize = string.IsNullOrEmpty(_contributorsCountText)
            ? Vector2.Zero
            : StatusBadge.ComputeChipSize(ImGui.CalcTextSize(_contributorsCountText), UiColors.SpaceSm * scale, 2f * scale);
        var leftWidth = titleSize.X + (badgeSize.X > 0f ? 8f * scale + badgeSize.X : 0f);

        var viewAllSize = IslandButton.MeasureLink(_viewAllLabel);
        var refreshSidePx = RefreshButtonLogicalSide * scale;
        var actionGap = 6f * scale;
        var rightWidth = viewAllSize.X + actionGap + refreshSidePx;
        var rowHeight = MathF.Max(viewAllSize.Y, refreshSidePx);

        // 标题行左侧文字垂直居中对齐右侧操作按钮。
        var titleOffsetY = MathF.Floor(MathF.Max(0f, (rowHeight - titleSize.Y) * 0.5f));
        ImGui.SetCursorScreenPos(new Vector2(headerStart.X, headerStart.Y + titleOffsetY));
        UiText.Label(_contributorsTitle);
        var leftBottom = ImGui.GetItemRectMax().Y;

        if (!string.IsNullOrEmpty(_contributorsCountText))
        {
            ImGui.SameLine(0f, 8f * scale);
            var badgeOffsetY = MathF.Floor(MathF.Max(0f, (rowHeight - badgeSize.Y) * 0.5f));
            ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, headerStart.Y + badgeOffsetY));
            StatusBadge.Draw(_contributorsCountText, UiColors.Accent());
            leftBottom = MathF.Max(leftBottom, ImGui.GetItemRectMax().Y);
        }

        var singleRow = leftWidth + 12f * scale + rightWidth <= availW;
        var actionsY = singleRow ? headerStart.Y : leftBottom + 6f * scale;
        var actionsX = singleRow ? headerStart.X + availW - rightWidth : headerStart.X;
        ImGui.SetCursorScreenPos(new Vector2(actionsX, actionsY));

        if (IslandButton.Link("##about-contributors-all", _viewAllLabel, IslandGlyph.GitHub, rowHeight: rowHeight))
            OpenUrl(ContributorsGraphUrl);
        if (ImGui.IsItemHovered())
            UiTooltip.ForLast(ContributorsGraphUrl);

        ImGui.SameLine(0f, actionGap);
        var refreshBtnOffsetY = MathF.Floor(MathF.Max(0f, (rowHeight - refreshSidePx) * 0.5f));
        ImGui.SetCursorScreenPos(new Vector2(ImGui.GetCursorScreenPos().X, actionsY + refreshBtnOffsetY));
        if (IslandButton.Icon("##about-contributors-refresh", IslandGlyph.Reset, filled: true, _refreshLabel,
                enabled: !snapshot.IsLoading, sideLogical: RefreshButtonLogicalSide))
        {
            _contributors.RefreshNow();
        }
        if (ImGui.IsItemHovered())
            UiTooltip.ForLast(_refreshTooltip);

        var headerBottom = MathF.Max(leftBottom, actionsY + rowHeight);
        var dividerY = MathF.Floor(headerBottom + 8f * scale);
        drawList.AddLine(
            new Vector2(headerStart.X, dividerY),
            new Vector2(headerStart.X + availW, dividerY),
            ImGui.GetColorU32(UiColors.IslandBorder));

        ImGui.SetCursorScreenPos(new Vector2(headerStart.X, dividerY + 10f * scale));
        ImGui.Dummy(new Vector2(availW, 0f));

        if (_viewModels.Length > 0)
        {
            DrawContributorGrid(availW, scale);
            if (!string.IsNullOrEmpty(snapshot.Failure))
            {
                ImGui.SetCursorScreenPos(new Vector2(headerStart.X, ImGui.GetCursorScreenPos().Y + 8f * scale));
                using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                    UiText.Wrapped(_refreshFailedText);
            }
            return;
        }

        if (snapshot.IsLoading)
        {
            UiEmptyState.Draw(_loadingText);
            return;
        }

        var message = string.IsNullOrEmpty(snapshot.Failure) ? _emptyText : _loadFailedText;
        if (UiEmptyState.Draw(message, _viewAllLabel))
            OpenUrl(ContributorsGraphUrl);
    }

    private void DrawContributorGrid(float availW, float scale)
    {
        var origin = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();
        var tileRounding = 10f * scale;
        var avatarSide = MathF.Floor(AvatarLogicalSize * scale);
        var avatarRadius = avatarSide * 0.5f;
        var smallSize = UiFont.SmallSize;
        var textPadX = 8f * scale;
        var avatarTop = 12f * scale;
        var nameGap = 8f * scale;
        var commitsGap = 3f * scale;
        var bottomPad = 4f * scale;
        Span<Vector2> stackCounts = stackalloc Vector2[Math.Min(_viewModels.Length, 64)];
        var countSizes = _viewModels.Length <= 64 ? stackCounts[.._viewModels.Length] : new Vector2[_viewModels.Length];
        var maxCountSize = Vector2.Zero;
        for (var i = 0; i < _viewModels.Length; i++)
        {
            countSizes[i] = UiFont.Measure(_viewModels[i].CommitsText, smallSize);
            maxCountSize = Vector2.Max(maxCountSize, countSizes[i]);
        }
        var grid = AboutLayout.ComputeContributorGrid(availW, scale, _viewModels.Length,
            maxCountSize.X + 2f * textPadX,
            avatarTop + avatarSide + nameGap + ImGui.GetTextLineHeight() + commitsGap + maxCountSize.Y + bottomPad);
        var line = MathF.Max(1f, scale);

        for (var i = 0; i < _viewModels.Length; i++)
        {
            var vm = _viewModels[i];
            var row = i / grid.Columns;
            var col = i % grid.Columns;
            var tileMin = origin + new Vector2(col * (grid.TileWidth + grid.GapX), row * (grid.TileHeight + grid.GapY));
            var tileMax = tileMin + new Vector2(grid.TileWidth, grid.TileHeight);

            ImGui.SetCursorScreenPos(tileMin);
            var clicked = ImGui.InvisibleButton(vm.ButtonId, new Vector2(grid.TileWidth, grid.TileHeight));
            if (!ImGui.IsItemVisible() && !UiAutomationProbe.Enabled)
                continue;
            var hovered = ImGui.IsItemHovered();
            var held = ImGui.IsItemActive();
            if (hovered)
            {
                UiMouse.Hand();
                UiTooltip.ForLast(vm.TooltipText);
            }

            var itemId = ImGui.GetID(vm.ButtonId);
            var hover = UiAnim.Toggle(itemId, hovered);
            var press = UiAnim.Toggle(itemId ^ 0x2545F491u, held, 0.06f);
            if (clicked)
                UiAnim.Kick(itemId);

            var bounce = UiAnim.Bounce(itemId);
            var squash = MathF.Round((bounce * 1.5f - press) * scale);
            var drawMin = tileMin - new Vector2(squash, squash);
            var drawMax = tileMax + new Vector2(squash, squash);

            var bg = UiColors.Mix(UiColors.IslandRow, UiColors.IslandTileHovered, hover);
            bg = bg with { W = UiGlass.SurfaceAlpha(bg.W, UiGlass.CardSurfaceAlpha) };
            var border = UiColors.Mix(UiColors.IslandBorder, UiColors.Accent(), hover);

            drawList.AddRectFilled(drawMin, drawMax, ImGui.GetColorU32(bg), tileRounding);
            drawList.AddRect(drawMin, drawMax, ImGui.GetColorU32(border), tileRounding, ImDrawFlags.None, line);

            var avatarCenter = new Vector2(MathF.Floor((tileMin.X + tileMax.X) * 0.5f), MathF.Floor(tileMin.Y + avatarTop + avatarRadius));
            var avatarMin = avatarCenter - new Vector2(avatarRadius, avatarRadius);
            var avatarMax = avatarCenter + new Vector2(avatarRadius, avatarRadius);

            if (!string.IsNullOrEmpty(vm.AvatarFilePath)
                && _icons.TryGetTexture(vm.AvatarFilePath, out var avatarWrap)
                && avatarWrap is not null
                && avatarWrap.Width > 0)
            {
                drawList.AddImageRounded(
                    avatarWrap.Handle,
                    avatarMin,
                    avatarMax,
                    Vector2.Zero,
                    Vector2.One,
                    ImGui.GetColorU32(Vector4.One),
                    avatarRadius);
            }
            else
            {
                var fallbackBg = UiColors.AvatarFallbackColor(vm.LoginHash);
                drawList.AddCircleFilled(avatarCenter, avatarRadius, ImGui.GetColorU32(fallbackBg), 32);
                var initialSize = ImGui.CalcTextSize(vm.Initial);
                var initialInk = UiColors.ReadableTextOn(fallbackBg);
                UiFont.Text(drawList, avatarCenter - initialSize * 0.5f, ImGui.GetColorU32(initialInk), vm.Initial);
            }

            var ringColor = UiColors.Mix(UiColors.IslandBorder, UiColors.Accent(), hover);
            drawList.AddCircle(avatarCenter, avatarRadius, ImGui.GetColorU32(ringColor), 32, (1.25f + 0.9f * hover) * scale);

            var innerW = MathF.Max(1f, grid.TileWidth - textPadX * 2f);
            var nameY = avatarMax.Y + nameGap;
            var nameSize = ImGui.CalcTextSize(vm.Login);
            var nameX = nameSize.X <= innerW
                ? tileMin.X + (grid.TileWidth - nameSize.X) * 0.5f
                : tileMin.X + textPadX;
            var nameColor = UiColors.Mix(UiColors.IslandText, UiColors.Accent(), 0.22f * hover);
            using (new ClipRectScope(drawList, new Vector2(tileMin.X + textPadX, nameY), new Vector2(tileMax.X - textPadX, nameY + nameSize.Y + 2f * scale)))
            {
                UiFont.Text(drawList, new Vector2(nameX, nameY), ImGui.GetColorU32(nameColor), vm.Login);
            }

            var commitsY = nameY + nameSize.Y + commitsGap;
            var commitsSize = countSizes[i];
            var commitsX = commitsSize.X <= innerW
                ? tileMin.X + (grid.TileWidth - commitsSize.X) * 0.5f
                : tileMin.X + textPadX;
            using (new ClipRectScope(drawList, new Vector2(tileMin.X + textPadX, commitsY), new Vector2(tileMax.X - textPadX, tileMax.Y - bottomPad)))
            {
                UiFont.Draw(drawList, new Vector2(commitsX, commitsY), ImGui.GetColorU32(UiColors.TextMuted()), vm.CommitsText, smallSize);
            }

            if (UiAutomationProbe.Enabled)
                UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, vm.ProbeLabel);

            if (clicked)
                OpenUrl(vm.HtmlUrl);
        }

        ImGui.SetCursorScreenPos(new Vector2(origin.X, origin.Y + grid.TotalHeight));
        ImGui.Dummy(new Vector2(availW, 0f));
    }

    private static void OpenExternalUrl(string url)
    {
        if (!AboutLayout.TryValidateExternalUrl(url, out var normalized))
        {
            CoreLogger.Warning($"Rejected invalid external URL: '{url}'");
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = normalized,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to open external URL '{normalized}': {ex.Message}");
        }
    }

    private sealed record ContributorCardVm(
        string Login,
        string HtmlUrl,
        string? AvatarFilePath,
        string ButtonId,
        string ProbeLabel,
        string Initial,
        string CommitsText,
        string TooltipText,
        uint LoginHash);
}
