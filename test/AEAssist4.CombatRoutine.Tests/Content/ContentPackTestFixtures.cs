using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.ContentPacks;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// S0 内容包解析测试夹具：临时双根目录、确定性 pack.json 夹具写入、条目构造与标准符号链接/联接创建。
/// 校验/解析实现来自宿主 <c>AEAssist4.ContentPacks</c>（真实公开入口），不复用生产加载器内部状态。
/// </summary>
internal static class ContentPackTestFixtures
{
    /// <summary>临时目录包装：Dispose 时尽力删除整棵目录树。</summary>
    public sealed class TempDirectory : IDisposable
    {
        public TempDirectory(string prefix)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"ae4-s0-pack-{prefix}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 临时夹具清理失败不应掩盖断言结果。
            }
        }
    }

    /// <summary>
    /// 测试用 bundle 根（临时目录下 <c>{name}pack/</c>），其下创建 <c>duties/</c> 与 <c>timeline/</c> 物理子目录；
    /// 全 bundle 布局下 <c>ContentPackRoots.BundleRoot</c> 即包目录，旧 <c>root="duties"/"timeline"</c> 语义由夹具翻译。
    /// </summary>
    public static ContentPackRoots CreateRoots(TempDirectory temp, string name = "")
    {
        var packRoot = System.IO.Path.Combine(temp.Path, name + "pack");
        Directory.CreateDirectory(System.IO.Path.Combine(packRoot, "duties"));
        Directory.CreateDirectory(System.IO.Path.Combine(packRoot, "timeline"));
        return new ContentPackRoots(packRoot);
    }

    /// <summary>写入 UTF-8 无 BOM 文本文件并返回其小写 SHA-256。</summary>
    public static string WriteFile(string root, string relativePath, string content)
    {
        var full = System.IO.Path.Combine(root, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return ContentPackPathPolicy.Sha256File(full);
    }

    /// <summary>在 bundle 根下定位文件（返回绝对路径）；duties/timeline 为包内物理子目录。</summary>
    public static string RootFile(ContentPackRoots roots, string rootAlias, string relativePath)
    {
        var root = rootAlias switch
        {
            "duties" => roots.DutiesRoot,
            "timeline" => roots.TimelineRoot,
            "bundle" => roots.BundleRoot,
            _ => throw new ArgumentOutOfRangeException(nameof(rootAlias), rootAlias, "unknown root alias"),
        };
        return System.IO.Path.Combine(root, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));
    }

    /// <summary>
    /// 构造一个包条目 JsonObject（核心字段 + 可选角色关联键）。
    /// 全 bundle 布局下所有条目根统一为 <c>bundle</c>：旧测试的 <c>duties</c>/<c>timeline</c> 根与相对路径
    /// 在夹具内翻译为 <c>duties/...</c> / <c>timeline/...</c>；越界/绝对路径保持原样以继续覆盖校验器拒绝路径。
    /// </summary>
    public static JsonObject Entry(
        string dutyKey,
        string role,
        string variant,
        string root,
        string path,
        string sha256,
        Action<JsonObject>? configure = null)
    {
        var (bundleRoot, bundlePath) = TranslateRootAndPath(root, path);
        var entry = new JsonObject
        {
            ["dutyKey"] = dutyKey,
            ["role"] = role,
            ["variant"] = variant,
            ["root"] = bundleRoot,
            ["path"] = bundlePath,
            ["sha256"] = sha256,
        };
        configure?.Invoke(entry);
        PrefixConfiguredPaths(entry, root);
        return entry;
    }

    private static (string Root, string Path) TranslateRootAndPath(string root, string path)
    {
        if (root is not ("duties" or "timeline"))
            return (root, path);

        // 绝对路径与穿越路径保持原样：校验器必须仍然拒绝它们。
        if (System.IO.Path.IsPathRooted(path)
            || path.Contains('\\')
            || path.StartsWith("../", StringComparison.Ordinal)
            || path.Contains("/../", StringComparison.Ordinal)
            || path == "..")
            return ("bundle", path);

        var normalized = path.Replace('\\', '/');
        return ("bundle", $"{root}/{normalized}");
    }

    private static void PrefixConfiguredPaths(JsonObject entry, string legacyRoot)
    {
        if (legacyRoot is not ("duties" or "timeline"))
            return;

        string Prefix(string value)
        {
            if (string.IsNullOrWhiteSpace(value) || System.IO.Path.IsPathRooted(value))
                return value;
            var normalized = value.Replace('\\', '/');
            return normalized.StartsWith("duties/", StringComparison.OrdinalIgnoreCase)
                || normalized.StartsWith("timeline/", StringComparison.OrdinalIgnoreCase)
                ? normalized
                : $"{legacyRoot}/{normalized}";
        }

        if (entry["scriptDirectory"] is JsonValue directoryValue
            && directoryValue.TryGetValue<string>(out var directory))
        {
            entry["scriptDirectory"] = Prefix(directory);
        }

        if (entry["scripts"] is JsonArray scripts)
        {
            for (var i = 0; i < scripts.Count; i++)
            {
                if (scripts[i] is JsonValue scriptValue && scriptValue.TryGetValue<string>(out var script))
                    scripts[i] = Prefix(script);
            }
        }

        if (entry["files"] is JsonArray files)
        {
            for (var i = 0; i < files.Count; i++)
            {
                if (files[i] is JsonObject file && file["path"] is JsonValue pathValue && pathValue.TryGetValue<string>(out var filePath))
                    file["path"] = Prefix(filePath);
            }
        }
    }

    /// <summary>构造 static 角色条目（@global + tableId 必填）。</summary>
    public static JsonObject StaticEntry(string variant, string root, string path, string sha256, string? tableId = null, Action<JsonObject>? configure = null) =>
        Entry("@global", ContentPackRoles.Static, variant, root, path, sha256, entry =>
        {
            entry["tableId"] = tableId ?? variant;
            configure?.Invoke(entry);
        });

    /// <summary>写出 pack.json 夹具并返回包目录。entries 为原始 JsonObject 列表。</summary>
    public static string WritePack(
        TempDirectory temp,
        string packDirectoryName,
        string packId,
        string origin,
        string? sourceId,
        IEnumerable<JsonObject> entries,
        string version = "1.0.0",
        int priority = 0)
    {
        var packDir = System.IO.Path.Combine(temp.Path, packDirectoryName);
        Directory.CreateDirectory(packDir);
        WritePackFile(packDir, PackDocument(packId, origin, sourceId, entries, version, priority));
        return packDir;
    }

    /// <summary>构造 pack.json 文档对象（供写入任意目录）。</summary>
    public static JsonObject PackDocument(
        string packId,
        string origin,
        string? sourceId,
        IEnumerable<JsonObject> entries,
        string version = "1.0.0",
        int priority = 0)
    {
        var entryArray = new JsonArray();
        foreach (var entry in entries)
            entryArray.Add(entry);
        return new JsonObject
        {
            ["schema"] = "aeassist4-content-pack-v1",
            ["schemaVersion"] = 1,
            ["packId"] = packId,
            ["origin"] = origin,
            ["sourceId"] = sourceId ?? packId,
            ["version"] = version,
            ["priority"] = priority,
            ["entries"] = entryArray,
        };
    }

    /// <summary>把 JsonObject 条目数组写成 pack.json（覆盖已有文件）。</summary>
    public static void WritePackFile(string packDir, JsonObject document)
    {
        Directory.CreateDirectory(packDir);
        var json = document.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(System.IO.Path.Combine(packDir, "pack.json"), json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    /// <summary>创建目录符号链接；若本机权限不允许则回退到 NTFS junction（cmd mklink /J，无需管理员）。</summary>
    public static bool TryCreateDirectoryLink(string linkPath, string targetPath)
    {
        try
        {
            Directory.CreateSymbolicLink(linkPath, targetPath);
            return Directory.Exists(linkPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // 继续尝试 junction。
        }

        try
        {
            var startInfo = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetPath}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using var process = Process.Start(startInfo);
            if (process is null)
                return false;
            process.WaitForExit(15_000);
            return Directory.Exists(linkPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
