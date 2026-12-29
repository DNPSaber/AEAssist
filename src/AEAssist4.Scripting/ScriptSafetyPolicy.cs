using System.Collections.Frozen;

namespace AEAssist4.Scripting;

/// <summary>
/// 基于 Roslyn <c>SemanticModel</c> 的脚本安全白名单/黑名单策略定义。
/// 参与缓存指纹计算，规则变更须同步提升 <see cref="PolicyVersion"/>。
/// </summary>
public sealed class ScriptSafetyPolicy
{
    /// <summary>默认安全策略版本号。</summary>
    public const string DefaultPolicyVersion = "safety-v1";

    private static readonly string[] DefaultAllowedNamespaces =
    [
        "System",
        "AEAssist4.CombatRoutine.Contracts",
        "AEAssist4.Jobs",
        "AEAssist4.Mechanics",
        "AEAssist4.Scripting",
    ];

    private static readonly string[] DutyFlowAllowedNamespaces =
    [
        .. DefaultAllowedNamespaces,
        "AEAssist4.DutyFlow",
    ];

    private static readonly string[] TimelineAllowedNamespaces =
    [
        "System",
        "AEAssist4.CombatRoutine.Contracts",
        "AEAssist4.Jobs",
        "AEAssist4.Scripting",
    ];

    private static readonly string[] TimelineForbiddenNamespaces =
    [
        "System.IO",
        "System.Net",
        "System.Diagnostics",
        "System.Reflection",
        "System.Runtime.InteropServices",
        "System.Runtime.Loader",
        "System.Runtime.ExceptionServices",
        "System.Threading",
        "System.Security",
        "System.CodeDom",
        "System.Management",
        "Microsoft.Win32",
        "AEAssist4.Framework",
        "AEAssist4.Modules",
        "AEAssist4.Loader",
        "Dalamud",
        "FFXIVClientStructs",
    ];

    private static readonly string[] TimelineForbiddenTypes =
    [
        "System.Runtime.CompilerServices.Unsafe",
        "System.Runtime.CompilerServices.RuntimeHelpers",
        "System.Runtime.CompilerServices.ModuleInitializerAttribute",
        "System.Runtime.CompilerServices.UnsafeAccessorAttribute",
        "System.AppContext",
        "System.Environment",
        "System.AppDomain",
        "System.Activator",
        "System.Console",
        "System.GC",
    ];

    private static readonly string[] DefaultForbiddenNamespaces =
    [
        "System.IO",
        "System.Net",
        "System.Diagnostics",
        "System.Reflection",
        "System.Runtime.InteropServices",
        "System.Runtime.Loader",
        "System.Threading",
        "System.Security",
        "System.CodeDom",
        "System.Management",
        "Microsoft.Win32",
        "AEAssist4.Framework",
        "AEAssist4.Modules",
        "AEAssist4.Loader",
    ];

    private static readonly string[] DefaultForbiddenTypes =
    [
        "System.Runtime.CompilerServices.Unsafe",
        "System.Runtime.CompilerServices.RuntimeHelpers",
        "System.Environment",
        "System.AppDomain",
        "System.Activator",
        "System.Console",
        "System.GC",
    ];

    private static readonly string[] TrustForbiddenMembers =
    [
        "SetPos",
        "SetPosition",
    ];

    /// <summary>默认严格白名单安全策略（不阻断特定业务方法名）。</summary>
    public static ScriptSafetyPolicy Default { get; } = new(
        policyVersion: DefaultPolicyVersion,
        allowedNamespacePrefixes: DefaultAllowedNamespaces,
        forbiddenNamespacePrefixes: DefaultForbiddenNamespaces,
        forbiddenFullTypeNames: DefaultForbiddenTypes,
        forbiddenMemberNames: [],
        blockUnsafe: true,
        blockDynamic: true,
        blockExternMethods: true);

    /// <summary>适用于 Trust 机制/流程脚本的严格安全策略（在 <see cref="Default"/> 基础上阻断 <c>SetPos</c>/<c>SetPosition</c>）。</summary>
    public static ScriptSafetyPolicy CreateTrustPolicy() => new(
        policyVersion: DefaultPolicyVersion + "+trust",
        allowedNamespacePrefixes: DefaultAllowedNamespaces,
        forbiddenNamespacePrefixes: DefaultForbiddenNamespaces,
        forbiddenFullTypeNames: DefaultForbiddenTypes,
        forbiddenMemberNames: TrustForbiddenMembers,
        blockUnsafe: true,
        blockDynamic: true,
        blockExternMethods: true);

    /// <summary>适用于 ECS 逃生舱规则转换器（<c>IDutyRuleTransformer</c>）的严格无状态安全策略。</summary>
    public static ScriptSafetyPolicy CreateTrustEcsPolicy() => new(
        policyVersion: DefaultPolicyVersion + "+trust-ecs",
        allowedNamespacePrefixes: DefaultAllowedNamespaces,
        forbiddenNamespacePrefixes: DefaultForbiddenNamespaces,
        forbiddenFullTypeNames: DefaultForbiddenTypes,
        forbiddenMemberNames: TrustForbiddenMembers,
        blockUnsafe: true,
        blockDynamic: true,
        blockExternMethods: true,
        enforceStatelessRuleTransformers: true);

    /// <summary>适用于 DutyFlow 隔离流程脚本的严格安全策略（在 <see cref="CreateTrustPolicy"/> 基础上放行 <c>AEAssist4.DutyFlow</c> 契约命名空间）。</summary>
    public static ScriptSafetyPolicy CreateDutyFlowPolicy() => new(
        policyVersion: DefaultPolicyVersion + "+dutyflow",
        allowedNamespacePrefixes: DutyFlowAllowedNamespaces,
        forbiddenNamespacePrefixes: DefaultForbiddenNamespaces,
        forbiddenFullTypeNames: DefaultForbiddenTypes,
        forbiddenMemberNames: TrustForbiddenMembers,
        blockUnsafe: true,
        blockDynamic: true,
        blockExternMethods: true);

    /// <summary>适用于时间轴脚本的严格沙箱安全策略：仅放行基础 <c>System</c> 与契约程序集，阻断 IO/网络/反射/线程/非托管/宿主 Core 与插件程序集。</summary>
    public static ScriptSafetyPolicy CreateTimelinePolicy() => new(
        policyVersion: DefaultPolicyVersion + "+timeline",
        allowedNamespacePrefixes: TimelineAllowedNamespaces,
        forbiddenNamespacePrefixes: TimelineForbiddenNamespaces,
        forbiddenFullTypeNames: TimelineForbiddenTypes,
        forbiddenMemberNames: [],
        blockUnsafe: true,
        blockDynamic: true,
        blockExternMethods: true);

    /// <summary>构造自定义安全策略。</summary>
    public ScriptSafetyPolicy(
        string policyVersion,
        IEnumerable<string> allowedNamespacePrefixes,
        IEnumerable<string> forbiddenNamespacePrefixes,
        IEnumerable<string> forbiddenFullTypeNames,
        IEnumerable<string>? forbiddenMemberNames = null,
        bool blockUnsafe = true,
        bool blockDynamic = true,
        bool blockExternMethods = true,
        bool enforceStatelessRuleTransformers = false)
    {
        PolicyVersion = string.IsNullOrWhiteSpace(policyVersion) ? DefaultPolicyVersion : policyVersion;
        AllowedNamespacePrefixes = NormalizePrefixes(allowedNamespacePrefixes);
        ForbiddenNamespacePrefixes = NormalizePrefixes(forbiddenNamespacePrefixes);
        ForbiddenFullTypeNames = (forbiddenFullTypeNames ?? []).Where(static s => !string.IsNullOrWhiteSpace(s)).ToFrozenSet(StringComparer.Ordinal);
        ForbiddenMemberNames = (forbiddenMemberNames ?? []).Where(static s => !string.IsNullOrWhiteSpace(s)).ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        BlockUnsafe = blockUnsafe;
        BlockDynamic = blockDynamic;
        BlockExternMethods = blockExternMethods;
        EnforceStatelessRuleTransformers = enforceStatelessRuleTransformers;
    }

    /// <summary>策略版本号（参与编译缓存哈希计算）。</summary>
    public string PolicyVersion { get; }

    /// <summary>允许的外部命名空间前缀白名单。</summary>
    public string[] AllowedNamespacePrefixes { get; }

    /// <summary>显式禁止的外部命名空间前缀黑名单（优先级高于白名单）。</summary>
    public string[] ForbiddenNamespacePrefixes { get; }

    /// <summary>显式禁止的外部类型完全限定名集合。</summary>
    public FrozenSet<string> ForbiddenFullTypeNames { get; }

    /// <summary>禁止声明或引用的成员名集合（忽略大小写）。</summary>
    public FrozenSet<string> ForbiddenMemberNames { get; }

    /// <summary>是否禁止 <c>unsafe</c>、指针、<c>fixed</c> 等非安全语法。</summary>
    public bool BlockUnsafe { get; }

    /// <summary>是否禁止 <c>dynamic</c>（防止绕过编译期 <c>SemanticModel</c> 静态校验）。</summary>
    public bool BlockDynamic { get; }

    /// <summary>是否禁止 <c>extern</c> 方法及 P/Invoke 特性。</summary>
    public bool BlockExternMethods { get; }

    /// <summary>是否强制 ECS <c>IDutyRuleTransformer</c> 实现类为 <c>public sealed class</c> 且无实例/可变静态字段。</summary>
    public bool EnforceStatelessRuleTransformers { get; }

    /// <summary>检查外部命名空间是否被当前策略允许。</summary>
    public bool IsNamespaceAllowed(string fullNamespace, out string reason)
    {
        if (string.IsNullOrEmpty(fullNamespace))
        {
            reason = string.Empty;
            return true;
        }

        for (var i = 0; i < ForbiddenNamespacePrefixes.Length; i++)
        {
            var prefix = ForbiddenNamespacePrefixes[i];
            if (MatchesPrefix(fullNamespace, prefix))
            {
                reason = $"Forbidden namespace '{prefix}'";
                return false;
            }
        }

        for (var i = 0; i < AllowedNamespacePrefixes.Length; i++)
        {
            if (MatchesPrefix(fullNamespace, AllowedNamespacePrefixes[i]))
            {
                reason = string.Empty;
                return true;
            }
        }

        reason = $"Namespace '{fullNamespace}' is not in the script allowlist";
        return false;
    }

    /// <summary>检查指定类型完全限定名是否在显式禁用列表中。</summary>
    public bool IsTypeForbidden(string fullTypeName) => ForbiddenFullTypeNames.Contains(fullTypeName);

    private static string[] NormalizePrefixes(IEnumerable<string>? prefixes)
    {
        if (prefixes is null)
            return [];

        var list = new List<string>();
        foreach (var raw in prefixes)
        {
            if (string.IsNullOrWhiteSpace(raw))
                continue;
            var trimmed = raw.Trim().TrimEnd('.');
            if (trimmed.Length > 0)
                list.Add(trimmed);
        }

        return list.ToArray();
    }

    private static bool MatchesPrefix(string candidate, string prefix)
    {
        if (string.Equals(candidate, prefix, StringComparison.Ordinal))
            return true;

        return candidate.Length > prefix.Length
               && candidate.StartsWith(prefix, StringComparison.Ordinal)
               && candidate[prefix.Length] == '.';
    }
}
