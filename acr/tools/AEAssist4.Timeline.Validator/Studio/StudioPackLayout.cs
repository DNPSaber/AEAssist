namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// Studio 内容包 Pack v2 布局约定：
/// <c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/{encounter.json,forecast.json,jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json}</c>
/// 与 <c>&lt;packsRoot&gt;/&lt;packId&gt;/global/{i18n/game-dict.json,duties/metadata.json}</c>。
/// 官方包 id 固定 <c>_official</c>（只读），用户部署默认写入 <c>local</c> 包；同一套布局同时适用于用户可写
/// <c>PacksDirectory</c> 与内置只读 <c>BundledPacksDirectory</c>。
/// </summary>
internal static class StudioPackLayout
{
    /// <summary>官方内容包固定 id（只读）。</summary>
    public const string OfficialPackId = "_official";

    /// <summary>Studio 部署/保存默认写入的用户包 id。</summary>
    public const string DefaultUserPackId = "local";

    /// <summary>包内副本资产根目录名。</summary>
    public const string DutiesFolderName = "duties";

    /// <summary>包内全局共享静态表目录名。</summary>
    public const string GlobalFolderName = "global";

    /// <summary>包内分层索引目录名。</summary>
    public const string IndexFolderName = "index";

    /// <summary>单副本内时间轴子目录名。</summary>
    public const string TimelineFolderName = "timeline";

    /// <summary>单副本时间轴内职业轴目录名。</summary>
    public const string JobsFolderName = "jobs";

    /// <summary>全局静态表内 i18n 子目录名。</summary>
    public const string I18nFolderName = "i18n";

    /// <summary>Pack v2 副本轴标准文件名（<c>encounter.json</c>）。</summary>
    public const string EncounterFileName = "encounter.json";

    /// <summary>Pack v2 机制预报伴随文件名（<c>forecast.json</c>）。</summary>
    public const string ForecastFileName = "forecast.json";

    /// <summary>多语言游戏词典文件名（<c>game-dict.json</c>）。</summary>
    public const string GameDictFileName = "game-dict.json";

    /// <summary>全局副本元数据文件名（<c>metadata.json</c>）。</summary>
    public const string DutiesMetadataFileName = "metadata.json";

    /// <summary>包内容清单文件名（<c>pack.json</c>）。</summary>
    public const string PackManifestFileName = "pack.json";

    /// <summary>判断包 id 是否为官方 <c>_official</c>。</summary>
    public static bool IsOfficialPackId(string? packId)
        => string.Equals(packId, OfficialPackId, StringComparison.OrdinalIgnoreCase);

    /// <summary>判断文件名是否为副本时间轴文件（Pack v2 <c>encounter.json</c> 或外部独立 <c>*.encounter.json</c>）。</summary>
    public static bool IsEncounterFileName(string? filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return false;

        var fileName = Path.GetFileName(filePath);
        return string.Equals(fileName, EncounterFileName, StringComparison.OrdinalIgnoreCase)
            || (fileName.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase) && fileName.Length > ".encounter.json".Length);
    }

    /// <summary>
    /// 从副本轴路径推断 canonical dutyKey / encounterId：
    /// Pack v2 <c>.../duties/&lt;dutyKey&gt;/timeline/encounter.json</c> 取 <c>&lt;dutyKey&gt;</c>；
    /// 外部独立 <c>*.encounter.json</c> 去掉 <c>.encounter.json</c> 后缀。
    /// </summary>
    public static string InferEncounterIdFromPath(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        if (string.Equals(fileName, EncounterFileName, StringComparison.OrdinalIgnoreCase))
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(filePath));
            if (!string.IsNullOrEmpty(parent))
            {
                var parentName = Path.GetFileName(parent);
                if (string.Equals(parentName, TimelineFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    var dutyDir = Path.GetDirectoryName(parent);
                    var dutyKey = string.IsNullOrEmpty(dutyDir) ? string.Empty : Path.GetFileName(dutyDir);
                    if (!string.IsNullOrWhiteSpace(dutyKey))
                        return dutyKey;
                }

                if (!string.IsNullOrWhiteSpace(parentName))
                    return parentName;
            }
        }

        var stem = Path.GetFileNameWithoutExtension(filePath);
        if (stem.EndsWith(".encounter", StringComparison.OrdinalIgnoreCase))
            stem = stem[..^".encounter".Length];
        return stem;
    }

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

    /// <summary>返回包内副本资产根目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties</c>）。</summary>
    public static string GetDutiesDirectory(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, DutiesFolderName);

    /// <summary>返回包内全局共享表根目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/global</c>）。</summary>
    public static string GetGlobalDirectory(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, GlobalFolderName);

    /// <summary>返回包内游戏多语言词典路径（<c>&lt;packsRoot&gt;/&lt;packId&gt;/global/i18n/game-dict.json</c>）。</summary>
    public static string GetGameDictPath(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, GlobalFolderName, I18nFolderName, GameDictFileName);

    /// <summary>返回包内全局副本元数据路径（<c>&lt;packsRoot&gt;/&lt;packId&gt;/global/duties/metadata.json</c>）。</summary>
    public static string GetDutiesMetadataPath(string packsRoot, string packId)
        => Path.Combine(packsRoot, packId, GlobalFolderName, DutiesFolderName, DutiesMetadataFileName);

    /// <summary>返回指定副本的时间轴目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline</c>）。</summary>
    public static string GetDutyTimelineDirectory(string packsRoot, string packId, string dutyKey)
        => Path.Combine(packsRoot, packId, DutiesFolderName, dutyKey, TimelineFolderName);

    /// <summary>返回指定副本的副本轴路径（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/encounter.json</c>）。</summary>
    public static string GetDutyEncounterPath(string packsRoot, string packId, string dutyKey)
        => Path.Combine(GetDutyTimelineDirectory(packsRoot, packId, dutyKey), EncounterFileName);

    /// <summary>返回指定副本的机制预报伴随路径（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/forecast.json</c>）。</summary>
    public static string GetDutyForecastPath(string packsRoot, string packId, string dutyKey)
        => Path.Combine(GetDutyTimelineDirectory(packsRoot, packId, dutyKey), ForecastFileName);

    /// <summary>返回指定副本的职业轴根目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/jobs</c>）。</summary>
    public static string GetDutyJobsDirectory(string packsRoot, string packId, string dutyKey)
        => Path.Combine(GetDutyTimelineDirectory(packsRoot, packId, dutyKey), JobsFolderName);

    /// <summary>返回指定副本与 ACR 的职业轴目录（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;</c>）。</summary>
    public static string GetDutyJobDirectory(string packsRoot, string packId, string dutyKey, string acrId)
        => Path.Combine(GetDutyJobsDirectory(packsRoot, packId, dutyKey), acrId);

    /// <summary>返回指定副本与 ACR 的职业轴文件路径（<c>&lt;packsRoot&gt;/&lt;packId&gt;/duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;/&lt;dutyKey&gt;.job.json</c>）。</summary>
    public static string GetDutyJobPath(string packsRoot, string packId, string dutyKey, string acrId)
        => Path.Combine(GetDutyJobDirectory(packsRoot, packId, dutyKey, acrId), $"{dutyKey}.job.json");
}
