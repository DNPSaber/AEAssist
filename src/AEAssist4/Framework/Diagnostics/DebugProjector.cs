using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;

namespace AEAssist4.Framework.Diagnostics;

// 调试状态投影器：聚合全部 IDebugStateProvider 的 section 并执行有界裁剪。
// 逐 section 异常隔离（单个异常只让自身降级为 ProviderFault），并在末尾兜底强制裁剪字节与深度上限。
[Service]
public sealed class DebugProjector
{
    private readonly Dictionary<string, IDebugStateProvider> _bySection = new(StringComparer.Ordinal);
    private readonly List<DebugSectionInfo> _sections = [];

    public DebugProjector(IEnumerable<IDebugStateProvider> providers)
    {
        foreach (var provider in providers)
        {
            foreach (var info in provider.Sections)
            {
                // 重名会让 /query 的 path 有歧义。这里**不抛**：本类型由 CoreEntry 的引导路径间接解析，
                // 在构造里抛等于"一个调试端点把整个插件打死"。先注册的胜出，后面的记一条 Warning。
                if (!_bySection.TryAdd(info.Name, provider))
                {
                    CoreLogger.Warning($"Duplicate debug section name '{info.Name}' ignored.");
                    continue;
                }

                _sections.Add(info);
            }
        }
    }

    // 全部可用的 section，按注册顺序。
    public IReadOnlyList<DebugSectionInfo> Sections => _sections;

    public DebugProjection Project(DebugProjectionLimits? limits = null)
    {
        var effective = limits ?? DebugProjectionLimits.Default;
        var sections = new JsonObject();
        var failures = new List<DebugSectionFailure>();
        var truncated = new List<string>();
        var totalBytes = 0;

        foreach (var info in _sections)
        {
            var provider = _bySection[info.Name];
            if (!TryProjectSection(info.Name, provider, effective, out var body, out var bytes, out var failureReason))
            {
                failures.Add(new(info.Name, failureReason));
                continue;
            }

            if (totalBytes + bytes > effective.MaxTotalBytes)
            {
                truncated.Add(info.Name);
                continue;
            }

            sections[info.Name] = body!;
            totalBytes += bytes;
        }

        return new(sections, failures, truncated);
    }

    // 逐层导航。path 用 '.' 分段，空 path 返回根（也就是 section 表本身）；
    // 非空 path 仅投影首段命中的单个 section，避免每次 /query 触发全量 13 个 provider 的框架线程开销与跨段故障蔓延。
    public DebugQueryResult Query(string path, DebugProjectionLimits? limits = null)
    {
        var effective = limits ?? DebugProjectionLimits.Default;
        if (string.IsNullOrEmpty(path))
        {
            var root = Project(effective).Sections;
            return new(true, root, KeysOf(root, effective));
        }

        var segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            var root = Project(effective).Sections;
            return new(true, root, KeysOf(root, effective));
        }

        var sectionName = segments[0];
        if (!_bySection.TryGetValue(sectionName, out var provider))
            return new(false, null, SectionNames(effective));

        if (!TryProjectSection(sectionName, provider, effective, out var sectionBody, out var bytes, out _)
            || bytes > effective.MaxTotalBytes)
        {
            return new(false, null, SectionNamesExcluding(sectionName, effective));
        }

        JsonNode current = sectionBody!;
        for (var i = 1; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (current is not JsonObject owner
                || !owner.TryGetPropertyValue(segment, out var next)
                || next is null)
            {
                // 报"最后成功那一层"的键，不是空列表——调用方靠它继续往下问。
                return new(false, null, KeysOf(current, effective));
            }

            current = next;
        }

        return new(true, current, KeysOf(current, effective));
    }

    private static bool TryProjectSection(
        string sectionName,
        IDebugStateProvider provider,
        DebugProjectionLimits effective,
        out JsonObject? body,
        out int bytes,
        out DebugSectionUnavailableReason failureReason)
    {
        body = null;
        bytes = 0;
        failureReason = DebugSectionUnavailableReason.ProviderFault;
        try
        {
            var candidate = new JsonObject();
            if (!provider.Project(sectionName, candidate, effective))
            {
                failureReason = DebugSectionUnavailableReason.NotPublished;
                return false;
            }

            // Trim 与 ByteCount（含 JSON 序列化校验，例如拦截 Infinity/NaN）统一纳入单 section 隔离范围，
            // 确保单个提供者异常只降级自身为 ProviderFault，绝不导致整个 /snapshot 或 /query 报 HTTP 500。
            Trim(candidate, effective, depth: 0);
            var candidateBytes = ByteCount(candidate);
            if (candidateBytes > effective.MaxSectionBytes)
            {
                // 不截半个 JSON 出去：整段换成占位，并如实报出它本来多大。
                var replacement = new JsonObject
                {
                    ["unavailable"] = nameof(DebugSectionUnavailableReason.ProviderFault),
                    ["oversizeBytes"] = candidateBytes
                };
                body = replacement;
                bytes = ByteCount(replacement);
                return true;
            }

            body = candidate;
            bytes = candidateBytes;
            return true;
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Debug section '{sectionName}' threw while projecting: {exception}");
            failureReason = DebugSectionUnavailableReason.ProviderFault;
            return false;
        }
    }

    private string[] SectionNames(DebugProjectionLimits limits)
    {
        if (_sections.Count == 0 || limits.MaxCollectionItems <= 0)
            return [];
        var count = Math.Min(_sections.Count, limits.MaxCollectionItems);
        var keys = new string[count];
        for (var i = 0; i < count; i++)
            keys[i] = _sections[i].Name;
        return keys;
    }

    private string[] SectionNamesExcluding(string excludedSection, DebugProjectionLimits limits)
    {
        if (_sections.Count == 0 || limits.MaxCollectionItems <= 0)
            return [];
        var keys = new List<string>(Math.Min(_sections.Count, limits.MaxCollectionItems));
        for (var i = 0; i < _sections.Count && keys.Count < limits.MaxCollectionItems; i++)
        {
            var name = _sections[i].Name;
            if (!string.Equals(name, excludedSection, StringComparison.Ordinal))
                keys.Add(name);
        }
        return [.. keys];
    }

    // 数组不给键：它没有键可枚举，长度就在响应里。给一串编造的 "#0/#1" 只会让调用方以为那是可查询的键。
    private static string[] KeysOf(JsonNode node, DebugProjectionLimits limits)
    {
        if (node is not JsonObject obj || obj.Count == 0 || limits.MaxCollectionItems <= 0)
            return [];
        var keys = new string[Math.Min(obj.Count, limits.MaxCollectionItems)];
        for (var i = 0; i < keys.Length; i++)
            keys[i] = obj.GetAt(i).Key;
        return keys;
    }

    // 兜底裁剪：超过 MaxDepth 的子树砍掉、超过 MaxCollectionItems 的数组截断，
    // **两种都把标记挂在父对象上、键名 `<子键>Truncated`**（数组不能给自己挂键，这就是选父对象的原因）。
    private static void Trim(JsonObject obj, DebugProjectionLimits limits, int depth)
    {
        if (depth >= limits.MaxDepth)
        {
            if (obj.Count == 0)
                return;

            var dropped = obj.Select(pair => pair.Key).ToArray();
            obj.Clear();
            foreach (var key in dropped)
                obj[$"{key}Truncated"] = true;
            return;
        }

        foreach (var key in obj.Select(pair => pair.Key).ToArray())
        {
            switch (obj[key])
            {
                case JsonArray array:
                    if (array.Count > limits.MaxCollectionItems)
                    {
                        while (array.Count > limits.MaxCollectionItems)
                            array.RemoveAt(array.Count - 1);
                        obj[$"{key}Truncated"] = true;
                    }

                    foreach (var item in array)
                        if (item is JsonObject child)
                            Trim(child, limits, depth + 1);
                    break;

                case JsonObject child:
                    Trim(child, limits, depth + 1);
                    break;
            }
        }
    }

    // 名字里是 Bytes 就真的按 UTF-8 字节算：经 Utf8JsonWriter 写入复用缓冲统计，避免生成中间字符串。
    private static int ByteCount(JsonNode node)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using var writer = new Utf8JsonWriter(buffer);
        node.WriteTo(writer);
        writer.Flush();
        return buffer.WrittenCount;
    }
}
