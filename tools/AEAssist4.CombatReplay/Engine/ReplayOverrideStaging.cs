using System.Numerics;
using System.Text.Json;
using AEAssist4.ContentPacks;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>
/// 回放共享辅助器：显式受击规则几何构造与自定义 <c>.cs</c> 覆写 overlay 目录装配。
/// </summary>
internal static class ReplayOverrideStaging
{
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    /// <summary>按显式 <see cref="ReplayActionHitRule"/> 构造瞬时危险原语。</summary>
    public static HazardPrimitive BuildHazardFromRule(
        ReplayActionHitRule rule,
        Vector2 center,
        float facingRad,
        float nowSec) =>
        rule.Kind switch
        {
            ReplayHitRuleKind.Donut => HazardPrimitive.CreateDonut(
                center,
                rule.InnerRadiusOrHalfWidth,
                rule.OuterRadius,
                nowSec,
                nowSec + 0.1f),
            ReplayHitRuleKind.Cone => HazardPrimitive.CreateCone(
                center,
                facingRad,
                rule.OuterRadius,
                rule.InnerRadiusOrHalfWidth > 0f ? rule.InnerRadiusOrHalfWidth : MathF.PI / 4f,
                nowSec,
                nowSec + 0.1f),
            ReplayHitRuleKind.Rect => HazardPrimitive.CreateRect(
                center,
                facingRad,
                rule.OuterRadius,
                rule.InnerRadiusOrHalfWidth > 0f ? rule.InnerRadiusOrHalfWidth : 3.0f,
                backLengthYalms: 0f,
                nowSec,
                nowSec + 0.1f),
            _ => HazardPrimitive.CreateCircle(
                center,
                rule.OuterRadius,
                nowSec,
                nowSec + 0.1f),
        };

    /// <summary>
    /// 在临时目录构建包含目标副本 JSON 与用户覆写 <c>.cs</c> 脚本的隔离 overlay 目录，
    /// 供 <see cref="EncounterHost"/> 直接编译并执行自定义覆写脚本（不污染源数据目录与缓存）。
    /// </summary>
    public static bool TryStageCustomScriptOverlay(
        string? baseDutiesDir,
        string? dutyKey,
        uint territoryId,
        string? customScriptPathOrDir,
        string overlayRoot,
        out string? overlayDir)
    {
        overlayDir = null;
        if (string.IsNullOrWhiteSpace(customScriptPathOrDir))
            return false;

        // S1 收尾：调用方直接传入内容包目录（或含 Packs/_official 的根）时先解析为包声明的 duties 根；
        // 解析失败/非包目录按调用方传入的 duties 目录直接处理。
        if (!string.IsNullOrWhiteSpace(baseDutiesDir)
            && ContentPackLocator.TryResolveDutiesRootFromPack(baseDutiesDir, out var packDutiesRoot))
            baseDutiesDir = packDutiesRoot;

        string[] scriptFiles;
        if (File.Exists(customScriptPathOrDir) && customScriptPathOrDir.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
        {
            scriptFiles = [Path.GetFullPath(customScriptPathOrDir)];
        }
        else if (Directory.Exists(customScriptPathOrDir))
        {
            scriptFiles = Directory.GetFiles(customScriptPathOrDir, "*.cs", SearchOption.TopDirectoryOnly);
        }
        else
        {
            return false;
        }

        if (scriptFiles.Length == 0)
            return false;

        var targetDutyKey = dutyKey?.Trim();
        DutyManifestEntry? matchedEntry = null;
        string? dutiesFileName = null;

        if (!string.IsNullOrWhiteSpace(baseDutiesDir) && Directory.Exists(baseDutiesDir))
        {
            var manifestPath = Path.Combine(baseDutiesDir, "global", "duties", "manifest.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    var manifest = JsonSerializer.Deserialize<DutyManifest>(File.ReadAllText(manifestPath), ManifestJsonOptions);
                    if (manifest is not null)
                    {
                        dutiesFileName = manifest.DutiesFile;
                        matchedEntry = manifest.Entries.FirstOrDefault(e =>
                            (!string.IsNullOrWhiteSpace(targetDutyKey) && string.Equals(e.DutyKey, targetDutyKey, StringComparison.OrdinalIgnoreCase))
                            || (territoryId != 0u && e.TerritoryId == territoryId));
                        if (matchedEntry is not null)
                            targetDutyKey = matchedEntry.DutyKey;
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException)
                {
                    Console.Error.WriteLine($"[CombatReplay] Warning: failed to read manifest for override overlay: {ex.Message}");
                }
            }
        }

        if (string.IsNullOrWhiteSpace(targetDutyKey) || !IsSafeDutyKey(targetDutyKey))
            return false;

        var scriptDirRel = $"duties/{targetDutyKey}/scripts";
        var effectiveEntry = matchedEntry is not null
            ? new DutyManifestEntry
            {
                DutyKey = targetDutyKey,
                TerritoryId = matchedEntry.TerritoryId != 0u ? matchedEntry.TerritoryId : territoryId,
                ContentFinderConditionId = matchedEntry.ContentFinderConditionId,
                StrategiesFile = matchedEntry.StrategiesFile,
                WaymarksFile = matchedEntry.WaymarksFile,
                HasCustomScript = true,
                ScriptDirectory = scriptDirRel,
            }
            : new DutyManifestEntry
            {
                DutyKey = targetDutyKey,
                TerritoryId = territoryId,
                HasCustomScript = true,
                ScriptDirectory = scriptDirRel,
            };

        Directory.CreateDirectory(overlayRoot);
        if (!string.IsNullOrWhiteSpace(baseDutiesDir) && Directory.Exists(baseDutiesDir))
        {
            CopyOptionalRelativeFile(baseDutiesDir, overlayRoot, dutiesFileName);
            CopyOptionalRelativeFile(baseDutiesDir, overlayRoot, effectiveEntry.StrategiesFile);
            CopyOptionalRelativeFile(baseDutiesDir, overlayRoot, effectiveEntry.WaymarksFile);
        }

        var overlayScriptDir = Path.Combine(overlayRoot, "duties", targetDutyKey, "scripts");
        Directory.CreateDirectory(overlayScriptDir);
        foreach (var srcFile in scriptFiles)
        {
            var destFile = Path.Combine(overlayScriptDir, Path.GetFileName(srcFile));
            File.Copy(srcFile, destFile, overwrite: true);
        }

        var overlayManifest = new DutyManifest
        {
            SchemaVersion = DutyManifest.CurrentSchemaVersion,
            DataVersion = "replay-override",
            DutiesFile = string.IsNullOrWhiteSpace(dutiesFileName) ? "global/duties/metadata.json" : dutiesFileName,
            Entries = [effectiveEntry],
        };
        var overlayManifestDir = Path.Combine(overlayRoot, "global", "duties");
        Directory.CreateDirectory(overlayManifestDir);
        File.WriteAllText(Path.Combine(overlayManifestDir, "manifest.json"), JsonSerializer.Serialize(overlayManifest, ManifestJsonOptions));
        overlayDir = overlayRoot;
        return true;
    }

    private static void CopyOptionalRelativeFile(string baseDir, string overlayRoot, string? relPath)
    {
        if (string.IsNullOrWhiteSpace(relPath) || Path.IsPathRooted(relPath))
            return;

        var normalized = relPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        var baseFull = Path.GetFullPath(baseDir);
        var baseWithSep = baseFull.EndsWith(Path.DirectorySeparatorChar) ? baseFull : baseFull + Path.DirectorySeparatorChar;
        var src = Path.GetFullPath(Path.Combine(baseFull, normalized));
        if (!src.StartsWith(baseWithSep, StringComparison.OrdinalIgnoreCase) || !File.Exists(src))
            return;

        var overlayFull = Path.GetFullPath(overlayRoot);
        var overlayWithSep = overlayFull.EndsWith(Path.DirectorySeparatorChar) ? overlayFull : overlayFull + Path.DirectorySeparatorChar;
        var dst = Path.GetFullPath(Path.Combine(overlayFull, normalized));
        if (!dst.StartsWith(overlayWithSep, StringComparison.OrdinalIgnoreCase))
            return;

        var dstDir = Path.GetDirectoryName(dst);
        if (!string.IsNullOrEmpty(dstDir))
            Directory.CreateDirectory(dstDir);
        File.Copy(src, dst, overwrite: true);
    }

    private static bool IsSafeDutyKey(string key)
    {
        if (key is "." or ".." || key.Length > 64)
            return false;
        for (var i = 0; i < key.Length; i++)
        {
            var ch = key[i];
            if (!((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch is '-' or '_'))
                return false;
        }
        return true;
    }
}
