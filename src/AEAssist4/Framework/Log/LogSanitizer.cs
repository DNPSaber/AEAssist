using System.Text;
using System.Text.RegularExpressions;

namespace AEAssist4.Framework.Log;

/// <summary>日志打印期敏感信息脱敏器：在写入文件日志、Dalamud 日志与结构化战斗日志前统一脱敏角色名、系统用户路径与认证令牌。</summary>
public static partial class LogSanitizer
{
    public const string PlayerPlaceholder = "[PLAYER]";
    public const string PartyPlaceholderPrefix = "[PARTY_";
    public const string UserPlaceholder = "[USER]";
    public const string TokenPlaceholder = "[REDACTED_TOKEN]";

    private readonly record struct SensitiveEntry(string Value, string Replacement);

    private static volatile SensitiveEntry[] _runtimeEntries = [];

    // 更新运行期角色名脱敏表（按长度降序，避免短子串抢先匹配）。
    internal static void UpdateRuntimeNames(string? localPlayerName, ReadOnlySpan<string> partyMemberNames)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<SensitiveEntry>(1 + partyMemberNames.Length);

        var normalizedLocal = NormalizeCandidate(localPlayerName);
        if (normalizedLocal is not null && seen.Add(normalizedLocal))
            entries.Add(new SensitiveEntry(normalizedLocal, PlayerPlaceholder));

        var partyIndex = 1;
        for (var i = 0; i < partyMemberNames.Length; i++)
        {
            var normalizedParty = NormalizeCandidate(partyMemberNames[i]);
            if (normalizedParty is null || !seen.Add(normalizedParty))
                continue;

            entries.Add(new SensitiveEntry(normalizedParty, $"{PartyPlaceholderPrefix}{partyIndex}]"));
            partyIndex++;
        }

        if (entries.Count == 0)
        {
            _runtimeEntries = [];
            return;
        }

        entries.Sort(static (a, b) =>
        {
            var lenCmp = b.Value.Length.CompareTo(a.Value.Length);
            return lenCmp != 0 ? lenCmp : StringComparer.OrdinalIgnoreCase.Compare(a.Value, b.Value);
        });
        _runtimeEntries = entries.ToArray();
    }

    // 清空运行期角色名脱敏表（关闭日志时调用，避免跨会话残留）。
    internal static void ClearRuntimeNames() => _runtimeEntries = [];

    /// <summary>对单条日志文本执行脱敏；未命中任何敏感特征时直接返回原字符串引用（零堆分配）。</summary>
    public static string Sanitize(string message)
    {
        if (string.IsNullOrEmpty(message))
            return message;

        var entries = _runtimeEntries;
        var hasRuntimeMatch = false;
        for (var i = 0; i < entries.Length; i++)
        {
            if (message.IndexOf(entries[i].Value, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                hasRuntimeMatch = true;
                break;
            }
        }

        var hasPathMarker = message.IndexOf(@"\Users\", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("/Users/", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("/home/", StringComparison.OrdinalIgnoreCase) >= 0;

        var hasTokenMarker = message.IndexOf("Bearer ", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("X-AEAssist-Token", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("ghp_", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("github_pat_", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("gho_", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("ghu_", StringComparison.OrdinalIgnoreCase) >= 0
            || message.IndexOf("ghs_", StringComparison.OrdinalIgnoreCase) >= 0;

        if (!hasRuntimeMatch && !hasPathMarker && !hasTokenMarker)
            return message;

        var result = message;

        if (hasRuntimeMatch)
        {
            for (var i = 0; i < entries.Length; i++)
                result = ReplaceOrdinalIgnoreCase(result, entries[i].Value, entries[i].Replacement);
        }

        if (hasPathMarker)
        {
            result = WindowsUserPathRegex().Replace(result, $"$1Users$2{UserPlaceholder}");
            result = UnixUsersPathRegex().Replace(result, $"/Users/{UserPlaceholder}");
            result = LinuxHomePathRegex().Replace(result, $"/home/{UserPlaceholder}");
        }

        if (hasTokenMarker)
        {
            result = BearerTokenRegex().Replace(result, $"$1{TokenPlaceholder}");
            result = AeAssistTokenRegex().Replace(result, $"$1{TokenPlaceholder}");
            result = GitHubTokenRegex().Replace(result, TokenPlaceholder);
            result = GitHubPatRegex().Replace(result, TokenPlaceholder);
        }

        return result;
    }

    private static string? NormalizeCandidate(string? candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return null;

        var trimmed = candidate.Trim();
        if (IsAllDigits(trimmed))
            return null;

        var hasNonAsciiOrSpace = false;
        for (var i = 0; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];
            if (ch > 0x7F || char.IsWhiteSpace(ch))
            {
                hasNonAsciiOrSpace = true;
                break;
            }
        }

        // 中文名或含空格的全名至少 2 字符；单词型纯 ASCII 名至少 3 字符，避免误伤 ok/id/ms/on 等短词。
        var minLength = hasNonAsciiOrSpace ? 2 : 3;
        return trimmed.Length >= minLength ? trimmed : null;
    }

    private static bool IsAllDigits(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
                return false;
        }

        return text.Length > 0;
    }

    private static string ReplaceOrdinalIgnoreCase(string input, string search, string replacement)
    {
        var idx = input.IndexOf(search, StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
            return input;

        var sb = new StringBuilder(input.Length);
        var start = 0;
        while (idx >= 0)
        {
            sb.Append(input, start, idx - start);
            sb.Append(replacement);
            start = idx + search.Length;
            idx = input.IndexOf(search, start, StringComparison.OrdinalIgnoreCase);
        }

        sb.Append(input, start, input.Length - start);
        return sb.ToString();
    }

    // 匹配 Windows C:\Users\<user> 或 C:/Users/<user>，跳过已脱敏的 [USER]。
    [GeneratedRegex(@"([A-Za-z]:[\\/])Users([\\/])(?!\[USER\])[^\\/\r\n""'<>|;,\s]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WindowsUserPathRegex();

    // 匹配 macOS /Users/<user>，跳过已脱敏的 [USER]。
    [GeneratedRegex(@"/Users/(?!\[USER\])[^/\r\n""'<>|;,\s]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnixUsersPathRegex();

    // 匹配 Linux /home/<user>，跳过已脱敏的 [USER]。
    [GeneratedRegex(@"/home/(?!\[USER\])[^/\r\n""'<>|;,\s]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LinuxHomePathRegex();

    [GeneratedRegex(@"(Bearer\s+)(?!\[REDACTED_TOKEN\])[A-Za-z0-9._~+/=-]{8,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"(X-AEAssist-Token\s*[:=]\s*)(?!\[REDACTED_TOKEN\])[A-Za-z0-9._~+/=-]{8,}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AeAssistTokenRegex();

    [GeneratedRegex(@"\b(?:ghp|gho|ghu|ghs)_[A-Za-z0-9]{16,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex GitHubTokenRegex();

    [GeneratedRegex(@"\bgithub_pat_[A-Za-z0-9_]{20,}\b", RegexOptions.CultureInvariant)]
    private static partial Regex GitHubPatRegex();
}
