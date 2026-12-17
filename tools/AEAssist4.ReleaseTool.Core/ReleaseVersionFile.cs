using System.Text;
using System.Text.Json;

namespace AEAssist4.ReleaseTool.Core;

// `version.json`：
// - schemaVersion 2（现行）：记录“最近一次已发布”的版本号（如 1.0.8）；发布工具按本次选定的 bump（常规 y+1 z=0 / 小版本 z+1 / 大版本 x+1 y=0 z=0）推算待发布版本，并在发布成功后写回已发布版本。
// - schemaVersion 1（兼容）：记录“下一次待发布”的版本号；发布后按 bump 递增写入下一次版本号。
// 文件受 git 管理；发布前的读取失败/格式错误必须直接中止，避免覆盖线上版本。
public sealed class ReleaseVersionFile
{
    public const string DefaultFileName = "version.json";

    public const int LegacyNextVersionSchemaVersion = 1;

    public const int CurrentSchemaVersion = 2;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public string Version { get; set; } = string.Empty;

    public ReleaseSemanticVersion ResolveTargetVersion(ReleaseVersionBump bump = ReleaseVersionBump.Minor)
    {
        var current = ReleaseSemanticVersion.Parse(Version);
        return SchemaVersion == LegacyNextVersionSchemaVersion
            ? current
            : current.Bump(bump);
    }

    public ReleaseSemanticVersion ResolveNextStoredVersion(
        ReleaseSemanticVersion publishedVersion,
        ReleaseVersionBump bump = ReleaseVersionBump.Minor)
        => SchemaVersion == LegacyNextVersionSchemaVersion
            ? publishedVersion.Bump(bump)
            : publishedVersion;

    public static ReleaseVersionFile Read(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Version file not found: {path}", path);

        var file = JsonSerializer.Deserialize<ReleaseVersionFile>(File.ReadAllText(path, Encoding.UTF8), JsonOptions)
            ?? throw new InvalidDataException($"Version file is empty: {path}");

        if (file.SchemaVersion is not (LegacyNextVersionSchemaVersion or CurrentSchemaVersion))
            throw new InvalidDataException($"Version file '{path}' has unsupported schemaVersion {file.SchemaVersion}.");

        if (!ReleaseSemanticVersion.TryParse(file.Version, out _))
            throw new InvalidDataException($"Version file '{path}' has invalid version '{file.Version}'.");

        return file;
    }

    public static ReleaseSemanticVersion ReadVersion(string path) => ReleaseSemanticVersion.Parse(Read(path).Version);

    public void Write(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(this, JsonOptions).ReplaceLineEndings("\n") + "\n";
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    public static void WriteVersion(string path, ReleaseSemanticVersion version, int schemaVersion = CurrentSchemaVersion)
    {
        if (schemaVersion is not (LegacyNextVersionSchemaVersion or CurrentSchemaVersion))
            throw new ArgumentOutOfRangeException(nameof(schemaVersion), schemaVersion, "Unsupported version file schemaVersion.");

        new ReleaseVersionFile { SchemaVersion = schemaVersion, Version = version.ToString() }.Write(path);
    }
}
