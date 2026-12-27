namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// Studio 内容包布局约定：<c>&lt;packsRoot&gt;/&lt;packId&gt;/timeline/{encounters,jobs}</c>。
/// 官方包 id 固定 <c>_official</c>（只读），用户部署默认写入 <c>local</c> 包；同一套布局同时适用于用户可写
/// <c>PacksDirectory</c> 与内置只读 <c>BundledPacksDirectory</c>。
/// </summary>
internal static class StudioPackLayout
{
    /// <summary>官方内容包固定 id（只读）。</summary>
    public const string OfficialPackId = "_official";

    /// <summary>Studio 部署/保存默认写入的用户包 id。</summary>
    public const string DefaultUserPackId = "local";

    /// <summary>包内时间轴子目录名。</summary>
    public const string TimelineFolderName = "timeline";

    /// <summary>包内副本轴目录名。</summary>
    public const string EncountersFolderName = "encounters";

    /// <summary>包内职业轴目录名。</summary>
    public const string JobsFolderName = "jobs";

    /// <summary>包内 i18n 子目录名。</summary>
    public const string I18nFolderName = "i18n";

    /// <summary>包内容清单文件名（<c>pack.json</c>）。</summary>
    public const string PackManifestFileName = "pack.json";

    /// <summary>判断包 id 是否为官方 <c>_official</c>。</summary>
    public static bool IsOfficialPackId(string? packId)
        => string.Equals(packId, OfficialPackId, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 校验 Studio 用户包 id：ASCII 字母或数字起始、总长 ≤ 64、仅 <c>[A-Za-z0-9._-]</c>，
    /// 禁止官方只读 <c>_official</c> 与路径穿越形式。
    /// </summary>
    public static bool TryValidateUserPackId(string? raw, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(raw))
        {
            error = "pack id cannot be empty";
            return false;
        }

        var id = raw.Trim();
        if (IsOfficialPackId(id))
        {
            error = "'_official' is reserved for the read-only official content pack; deploy to a user pack such as 'local'";
            return false;
        }

        if (id.Length > 64)
        {
            error = "pack id is longer than 64 characters";
            return false;
        }

        if (id is "." or ".." || !char.IsAsciiLetterOrDigit(id[0]))
        {
            error = "pack id must start with an ASCII letter or digit";
            return false;
        }

        foreach (var ch in id)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch is not ('.' or '_' or '-'))
            {
                error = "pack id may only contain ASCII letters, digits, '.', '_' and '-'";
                return false;
            }
        }

        return true;
    }

    /// <summary>返回包根目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;</c>）。</summary>
    public static string GetPackDirectory(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId);

    /// <summary>返回包时间轴根目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/timeline</c>）。</summary>
    public static string GetTimelineDirectory(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, TimelineFolderName);

    /// <summary>返回包副本轴目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/timeline/encounters</c>）。</summary>
    public static string GetEncountersDirectory(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, TimelineFolderName, EncountersFolderName);

    /// <summary>返回包职业轴目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/timeline/jobs</c>）。</summary>
    public static string GetJobsDirectory(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, TimelineFolderName, JobsFolderName);
}
