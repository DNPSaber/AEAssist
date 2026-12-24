using System.Diagnostics.CodeAnalysis;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.CombatRoutine.Ui;

// 热键图标的唯一解析路径（面板热键页与战斗浮层共用）：
// 解析顺序为 IconFile → IconId → IconActionId / PriorityRequest 绑定反查的动作图标。
// 取不到时返回 null 由调用方退回文本，不影响派发行为。
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Bounded framework-thread icon path cache (max 128 entries) keyed off active App directories.")]
internal static class HotkeyIconResolver
{
    // 旧 ACR 的内置文件名映射到国服 GeneralAction 图标和巧力之幻药 HQ，避免再查找已移除的文件。
    private static readonly Dictionary<string, int> BuiltInIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Spells/LB.png"] = 103, [@"Spells\LB.png"] = 103,
        ["Spells/Sprint.png"] = 104, [@"Spells\Sprint.png"] = 104,
        ["Spells/Potion.png"] = 20709, [@"Spells\Potion.png"] = 20709,
    };
    private const int MaxCachedIconPaths = 128;
    private static string? _cachedResourcesDir;
    private static string? _cachedBaseDir;
    private static string _resolvedResourcesDir = string.Empty;
    private static readonly Dictionary<string, string> IconFilePaths = new(StringComparer.Ordinal);

    // 解析热键对应的动作 id（IconActionId 优先，其次反查 PriorityRequest）；无单一动作时返回 0。
    internal static uint ActionIdFor(RotationUi definition, ActionCatalog catalog, uint iconActionId, Binding? binding)
        => iconActionId > 0
            ? iconActionId
            : binding is { Kind: BindingKind.PriorityRequest } request ? CanonicalIdFor(definition, catalog, request) : 0;

    // 按规范动作 id 查目录条目的目标兼容类别：供热键图标区分是否需要避开目标相关的原生条件判定。
    internal static ActionTargetCompatibility? TargetCompatibilityFor(ActionCatalog catalog, uint actionId)
    {
        if (actionId == 0)
            return null;
        var entries = catalog.Entries;
        for (var index = 0; index < entries.Count; index++)
            if (entries[index].CanonicalId == actionId)
                return entries[index].TargetCompatibility;
        return null;
    }

    // 游戏动作表目标标记 → 目录目标兼容类别：用于未在动作目录中声明的热键动作（如用户自定义技能热键）。
    internal static ActionTargetCompatibility? CompatibilityFromTargetInfo(ActionTargetInfo info)
    {
        if (info.TargetArea)
            return ActionTargetCompatibility.Ground;
        if (info.CanTargetDead)
            return ActionTargetCompatibility.DeadPartyMember;
        if (!info.CanTargetHostile && (info.CanTargetParty || info.CanTargetAlly))
            return ActionTargetCompatibility.Friendly;
        if (info.CanTargetHostile)
            return ActionTargetCompatibility.Hostile;
        if (info.CanTargetSelf)
            return ActionTargetCompatibility.Self;
        return null;
    }

    // 图标纹理。顺序：`IconFile` → `IconId` → 动作 id 对应的游戏技能图标。
    // 返回的共享纹理句柄只在当前绘制帧有效；调用点每次绘制重新解析，不缓存结果。
    internal static ImTextureID? Resolve(IMemApiIcon icons, string? iconFile, uint iconId, uint actionId, string? resourcesDirectory = null)
    {
        if (!string.IsNullOrEmpty(iconFile))
        {
            if (BuiltInIcons.TryGetValue(iconFile, out var builtIn))
            {
                if (icons.GetIconTexture(builtIn, out var gameIcon, hq: builtIn == 20709) && gameIcon is not null)
                    return gameIcon.Handle;
            }
            else if (ResolveIconFilePath(iconFile, resourcesDirectory) is { Length: > 0 } iconPath
                && icons.TryGetTexture(iconPath, out var fileTexture) && fileTexture is not null)
            {
                return fileTexture.Handle;
            }
        }

        if (iconId > 0 && icons.GetIconTexture((int)iconId, out var iconTexture) && iconTexture is not null)
            return iconTexture.Handle;

        if (actionId > 0 && icons.GetActionTexture(actionId, out var actionTexture) && actionTexture is not null)
            return actionTexture.Handle;

        return null;
    }

    // 声明阶段已经拒绝绝对路径与 `..`（`RotationUiSchema.InvalidIconFile`），这里按当前资源目录缓存拼接结果。
    private static string ResolveIconFilePath(string iconFile, string? resourcesDirectory)
    {
        var currentResources = !string.IsNullOrEmpty(resourcesDirectory) ? resourcesDirectory : App.ResourcesDirectory;
        var currentBase = App.BaseDirectory;
        if (!string.Equals(_cachedResourcesDir, currentResources, StringComparison.Ordinal)
            || !string.Equals(_cachedBaseDir, currentBase, StringComparison.Ordinal))
        {
            _cachedResourcesDir = currentResources;
            _cachedBaseDir = currentBase;
            _resolvedResourcesDir = string.IsNullOrEmpty(currentResources)
                ? Path.Combine(currentBase, "Resources")
                : currentResources;
            IconFilePaths.Clear();
        }

        if (IconFilePaths.TryGetValue(iconFile, out var cached))
            return cached;

        var rootDir = Path.GetFullPath(_resolvedResourcesDir);
        var rootWithSep = rootDir.EndsWith(Path.DirectorySeparatorChar)
            ? rootDir
            : rootDir + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string path;
        try
        {
            path = Path.GetFullPath(Path.Combine(rootDir, iconFile));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Empty;
        }

        if (!path.StartsWith(rootWithSep, comparison))
            return string.Empty;

        if (IconFilePaths.Count < MaxCachedIconPaths)
            IconFilePaths[iconFile] = path;
        return path;
    }

    // `PriorityRequest` 的 SourceKey → 模板 → 动作键 → 目录里的规范 id。任何一跳落空就返回 0。
    //
    // `internal` 是为了让这条"技能 id → 图标"的判据能在无头进程里直接断言：走 `Resolve` 的话
    // 要一份真纹理服务，而这条规则本身与渲染无关。
    internal static uint CanonicalIdFor(RotationUi definition, ActionCatalog catalog, Binding binding)
    {
        if (binding.Kind != BindingKind.PriorityRequest)
            return 0;

        var templates = definition.PriorityRequests;
        for (var index = 0; index < templates.Count; index++)
        {
            if (!string.Equals(templates[index].SourceKey, binding.Name, StringComparison.Ordinal))
                continue;
            var actionKey = templates[index].ActionKey;
            var entries = catalog.Entries;
            for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
                if (entries[entryIndex].Key.Equals(actionKey))
                    return entries[entryIndex].CanonicalId;
            return 0;
        }
        return 0;
    }
}
