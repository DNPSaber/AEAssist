using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

// ACR 候选包校验器：集中校验程序集契约版本握手、包身份、定义表、注册容量、命名事实与动作目录，与生命周期编排解耦。
internal static class RotationCandidateValidator
{
    public static string? ValidatePackageAttribute(Assembly assembly)
        => ValidatePackageAttribute(assembly, out _);

    /// <summary>
    /// 校验程序集级特性并返回声明的 package id；<paramref name="contractVersion"/> 返回显式声明的契约版本：
    /// 缺特性（测试兼容）与未写 ContractVersion 命名参数都按 v1；不兼容版本在入口类型实例化前拒绝。
    /// </summary>
    public static string? ValidatePackageAttribute(Assembly assembly, out int contractVersion)
    {
        contractVersion = 1;
        CustomAttributeData? packageAttribute = null;
        foreach (var attribute in assembly.GetCustomAttributesData())
        {
            if (attribute.AttributeType != typeof(CombatRoutinePackageAttribute))
                continue;
            if (packageAttribute is not null)
                throw new CandidateException(PackageResultReason.InvalidDefinition, "Multiple CombatRoutinePackageAttribute instances are not allowed.");
            packageAttribute = attribute;
        }

        if (packageAttribute is null)
        {
            // 测试兼容：无特性的动态测试程序集按隐式 v1 校验支持区间（当 MinSupported >= 2 时自动拒绝）。
            ValidateContractVersionRange(contractVersion);
            return null;
        }

        // 显式 ABI 版本握手：未声明 ContractVersion 命名参数时按 v1 对待（未来 MinSupported 升至 2 时拒绝未标版本的旧包），
        // 并在构造任何包入口类型前校验契约版本，不兼容立即拒绝并释放 ALC。
        var declaredVersion = 1;
        foreach (var named in packageAttribute.NamedArguments)
        {
            if (string.Equals(named.MemberName, nameof(CombatRoutinePackageAttribute.ContractVersion), StringComparison.Ordinal)
                && named.TypedValue.Value is int versionValue)
            {
                declaredVersion = versionValue;
                break;
            }
        }

        contractVersion = declaredVersion;
        ValidateContractVersionRange(contractVersion);

        if (packageAttribute.ConstructorArguments.Count < 1
            || packageAttribute.ConstructorArguments[0].Value is not string packageIdValue
            || string.IsNullOrWhiteSpace(packageIdValue))
        {
            throw new CandidateException(PackageResultReason.InvalidDefinition, "CombatRoutinePackageAttribute requires a non-empty packageId.");
        }

        return packageIdValue;
    }

    /// <summary>
    /// v1/v2 包不得声明 v3 协作能力：若冻结面含候选/纯前瞻注册而声明版本低于 3，整目录以 InvalidDefinition 拒绝
    /// （不降级启用，也不静默忽略作者声明）。
    /// </summary>
    public static void ValidateCollaborationCapabilities(FrozenRotation frozen, int declaredContractVersion)
    {
        if (frozen.CandidateRegistrations.Count == 0 && frozen.Outlook is null)
            return;
        if (declaredContractVersion < 3)
        {
            throw new CandidateException(
                PackageResultReason.InvalidDefinition,
                $"Collaboration capabilities (WithCandidates/WithOutlook) require ContractVersion 3; the package declared {declaredContractVersion}.");
        }
    }

    private static void ValidateContractVersionRange(int contractVersion)
    {
        if (contractVersion < CombatRoutineContractVersion.MinSupported
            || contractVersion > CombatRoutineContractVersion.Current)
        {
            throw new CandidateException(
                PackageResultReason.IncompatibleContractVersion,
                $"Incompatible ContractVersion {contractVersion}: supported range is [{CombatRoutineContractVersion.MinSupported}, {CombatRoutineContractVersion.Current}]");
        }
    }

    public static void ValidatePackageId(PackageId packageId, string? declaredPackageId)
    {
        if (!IsSafeSingleSegmentName(packageId.Value)
            || declaredPackageId is not null && !string.Equals(packageId.Value, declaredPackageId, StringComparison.Ordinal))
        {
            throw new CandidateException(PackageResultReason.InvalidDefinition);
        }
    }

    public static void ValidateDefinitions(IReadOnlyList<RotationInfo> definitions)
    {
        if (definitions is null)
            throw new CandidateException(PackageResultReason.InvalidDefinition);

        var actual = definitions.Select(item => item.RotationId.Value).Order().ToArray();
        if (definitions.Count == 0
            || actual.Any(value => !IsSafeSingleSegmentName(value))
            || actual.Distinct(StringComparer.Ordinal).Count() != actual.Length
            || definitions.Any(item => string.IsNullOrWhiteSpace(item.Name)
                || item.SupportedJobs is null
                || item.MinLevel < 1
                || item.MaxLevel < item.MinLevel
                || !Enum.IsDefined(item.ContentKind)))
        {
            throw new CandidateException(PackageResultReason.InvalidDefinition);
        }
    }

    // 单段路径标识符校验：拒绝空白、`.`、`..`、路径分隔符、驱动器/ADS 冒号、根路径与非法文件名字符。
    internal static bool IsSafeSingleSegmentName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        if (value is "." or ".." || Path.IsPathRooted(value))
            return false;

        foreach (var ch in value)
        {
            // 跨平台统一拒绝 ASCII 控制字符与 Windows 非法文件名字符（Linux 的 GetInvalidFileNameChars 仅含 \0 和 /）。
            if (ch < 0x20 || ch is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
                return false;
        }

        if (value.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return false;

        return true;
    }

    public static void ValidateRegistrations(
        IReadOnlyList<ResolverRegistration> resolvers,
        IReadOnlyList<PlanDefinition> plans,
        IReadOnlyList<Command> commands)
    {
        if (resolvers.Count == 0
            || resolvers.Count > RotationManager.ResolverCapacity
            || plans.Count > RotationManager.PlanCapacity
            || plans.Sum(item => item.Steps.Count) > RotationManager.PlanStepCapacity
            || commands.Count > RotationManager.CommandCapacity
            || HasInvalidOrDuplicate(resolvers.Select(item => item.Key))
            || HasInvalidOrDuplicate(plans.Select(item => item.Key))
            || HasInvalidOrDuplicate(commands.Select(item => item.Name))
            || plans.Any(item => item.Steps.Count == 0 || HasInvalidOrDuplicate(item.Steps.Select(step => step.Key))))
        {
            throw new CandidateException(PackageResultReason.InvalidDefinition);
        }
    }

    // 命名事实：名字必须唯一非空，且总条数在容量内。结构（非空/唯一/kind 合法）在 Contracts 的 Freeze 已经查过一遍，
    // 这里只管容量——按本仓的分层，结构在 Contracts、容量在宿主。
    public static void ValidateFacts(IReadOnlyList<RotationFactDeclaration> facts)
    {
        if (facts.Count > RotationManager.FactCapacity || HasInvalidOrDuplicate(facts.Select(item => item.Name)))
            throw new CandidateException(PackageResultReason.InvalidDefinition);
    }

    public static uint[] CollectDeclaredActionIds(IEnumerable<RotationMetadata> rotations)
    {
        // 只收"作者确知的具体动作 id"。Virtual 没有 id；Potion 声明 0 时物品 id 由宿主按用户配置解析，
        // 作者侧同样没有确定 id，故一并滤掉。两者都仍然占条目配额（见 InvalidCatalog 的 entries.Count 检查），
        // 这里少算的只是"同一实体去重"的 id 数，不是容量。
        return rotations.SelectMany(rotation => rotation.ActionCatalog.Entries)
            .Where(entry => entry.Kind is not ActionKind.Virtual)
            .Select(entry => entry.CanonicalId)
            .Where(id => id != 0)
            .Distinct()
            .Order()
            .ToArray();
    }

    public static void ValidateDeclaredActions(IEnumerable<LoadedRotation> rotations)
    {
        var metadata = rotations.Select(rotation => ((PackageRotationProxy)rotation.Rotation).Metadata).ToArray();
        var ids = CollectDeclaredActionIds(metadata);
        if (ids.Length > RotationManager.ActionStateCapacity
            || metadata.Any(item => InvalidCatalog(item.ActionCatalog) || item.Commands.Count > RotationManager.CommandCapacity))
        {
            throw new CandidateException(PackageResultReason.InvalidDefinition);
        }
    }

    private static bool InvalidCatalog(ActionCatalog catalog)
    {
        var entries = catalog.Entries;
        return entries.Count > RotationManager.ActionStateCapacity
            || HasInvalidOrDuplicate(entries.Select(item => item.Key.Value))
            // 非 Virtual 条目必须有具体 id——Potion 例外：它声明 0 表示"物品 id 由宿主按用户配置解析"。
            || entries.Any(item =>
                !Enum.IsDefined(item.Kind)
                || !Enum.IsDefined(item.TargetCompatibility)
                || item.Kind is not (ActionKind.Virtual or ActionKind.Potion) && item.CanonicalId == 0
                || item.Kind == ActionKind.Virtual && item.CanonicalId != 0
                || item.Kind is ActionKind.Item or ActionKind.Potion && item.RequiresReplacementResolution
                || item.RequiresExactActionId && (item.RequiresReplacementResolution
                    || item.Kind is not (ActionKind.Gcd or ActionKind.Ogcd)
                    || item.TargetCompatibility is not (ActionTargetCompatibility.Hostile or ActionTargetCompatibility.Self)))
            // 同一个 CanonicalId 必须描述同一个实体。Potion 的 0 不是真实 id，多个待解析条目之间没有
            // "是不是同一个实体"可言，所以整组跳过，不能被并成一组互相牵连。
            || entries.Where(item => item.Kind != ActionKind.Virtual && item.CanonicalId != 0)
                .GroupBy(item => item.CanonicalId)
                .Any(group => group.Select(item => (item.Kind, item.TargetCompatibility, item.RequiresReplacementResolution, item.RequiresExactActionId)).Distinct().Count() != 1);
    }

    private static bool HasInvalidOrDuplicate(IEnumerable<string> keys)
    {
        var values = keys.ToArray();
        return values.Any(string.IsNullOrWhiteSpace) || values.Distinct(StringComparer.Ordinal).Count() != values.Length;
    }

    // 候选包校验失败的异常载体。
    internal sealed class CandidateException(PackageResultReason reason, string? detail = null) : Exception(detail ?? reason.ToString())
    {
        public PackageResultReason Reason { get; } = reason;
        public string Detail { get; } = detail ?? reason.ToString();
    }
}
