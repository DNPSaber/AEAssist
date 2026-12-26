namespace AEAssist4.Framework.Windows;

// 关于页纯逻辑计算（网格排布、外链白名单与无头像徽标生成），不依赖 ImGui 上下文以便无头单测。
internal static class AboutLayout
{
    internal const float ContributorMinTileLogicalWidth = 136f;
    internal const float ContributorTileLogicalHeight = 118f;
    internal const float ContributorGridLogicalGap = 10f;
    internal const int MaxContributorColumns = 6;

    internal readonly record struct ContributorGridMetrics(
        int Columns,
        float TileWidth,
        float TileHeight,
        float GapX,
        float GapY,
        float TotalHeight);

    /// <summary>按可用宽度计算贡献者卡片网格的列数、单卡宽高与总高度。</summary>
    internal static ContributorGridMetrics ComputeContributorGrid(
        float availableWidthPx, float scale, int itemCount, float minWidthPx = 0f, float minHeightPx = 0f)
    {
        var safeScale = MathF.Max(0.5f, scale);
        var safeAvail = MathF.Max(1f, availableWidthPx);
        var gapX = MathF.Floor(ContributorGridLogicalGap * safeScale);
        var gapY = MathF.Floor(ContributorGridLogicalGap * safeScale);
        var minTileW = MathF.Max(ContributorMinTileLogicalWidth * safeScale, MathF.Ceiling(minWidthPx));
        var tileH = MathF.Max(MathF.Floor(ContributorTileLogicalHeight * safeScale), MathF.Ceiling(minHeightPx));

        var columns = Math.Clamp((int)MathF.Floor((safeAvail + gapX) / (minTileW + gapX)), 1, MaxContributorColumns);
        var tileW = MathF.Floor((safeAvail - gapX * (columns - 1)) / columns);
        if (tileW < 1f)
            tileW = 1f;

        var rows = itemCount <= 0 ? 0 : (itemCount + columns - 1) / columns;
        var totalHeight = rows == 0 ? 0f : rows * tileH + Math.Max(0, rows - 1) * gapY;
        return new ContributorGridMetrics(columns, tileW, tileH, gapX, gapY, totalHeight);
    }

    /// <summary>校验外部链接是否为合法的 HTTPS 绝对 URL。</summary>
    internal static bool TryValidateExternalUrl(string? url, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
            return false;

        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            return false;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;

        normalized = uri.AbsoluteUri;
        return true;
    }

    /// <summary>基于登录名计算确定性 FNV-1a 散列，用于分配无头像时的固定底色。</summary>
    internal static uint ComputeLoginHash(string? login)
    {
        if (string.IsNullOrEmpty(login))
            return 0u;

        var hash = 2166136261u;
        for (var i = 0; i < login.Length; i++)
        {
            hash ^= char.ToLowerInvariant(login[i]);
            hash *= 16777619u;
        }
        return hash;
    }

    /// <summary>取贡献者登录名的首个可见大写字母作为无头像占位字符。</summary>
    internal static string ComputeInitial(string? login)
    {
        if (string.IsNullOrWhiteSpace(login))
            return "?";

        for (var i = 0; i < login.Length; i++)
        {
            var ch = login[i];
            if (!char.IsWhiteSpace(ch))
                return char.ToUpperInvariant(ch).ToString();
        }
        return "?";
    }
}
