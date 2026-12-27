using System.Globalization;
using System.Reflection;
using System.Text;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// ABI 公开表面格式化器：反射枚举程序集的公开类型与公开/受保护成员，输出稳定排序的逐行文本。
/// 表面快照测试与 <c>Assets/contracts-surface/generate-surface.ps1</c> 基线生成工具直接编译同一份源码，保证两边口径一致。
/// </summary>
public static class ContractsPublicSurface
{
    /// <summary>唯一允许常量值随契约版本演进的类型（<c>Current</c> 2 → 3）。</summary>
    public const string VersionConstantsType = "AEAssist4.CombatRoutine.Contracts.CombatRoutineContractVersion";

    /// <summary>从已加载程序集反射生成规范化公开表面行（有序，不含空行）。</summary>
    public static string[] Format(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var types = CollectPublicTypes(assembly);
        var lines = new List<string>();
        foreach (var type in types)
        {
            AddTypeLines(type, lines);
        }

        lines.Sort(StringComparer.Ordinal);
        return lines.ToArray();
    }

    /// <summary>
    /// 旧表面子集比较用的归一化：允许 <see cref="VersionConstantsType"/> 的常量值改变，以及清单导出 API
    /// 末参 <c>contractVersion = CombatRoutineContractVersion.Current</c> 的默认值随之变化（旧二进制调用点已固化旧值，
    /// 源码新调用应取当前版本）；签名仍必须存在，其余行原样比较。
    /// </summary>
    public static string NormalizeForSubset(string line)
    {
        var marker = "|" + VersionConstantsType + "|";
        var markerIndex = line.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex >= 0 && line.StartsWith("field|", StringComparison.Ordinal))
        {
            var literalIndex = line.LastIndexOf(" = ", StringComparison.Ordinal);
            return literalIndex < 0 ? line : line[..(literalIndex + 3)] + "*";
        }

        // AcrTimelineApiDocument.FromRotation/FromFrozenRotation 的 contractVersion 默认值取自 Current（旧 v2 编译为 2、当前为 3）。
        if (line.StartsWith("method|AEAssist4.CombatRoutine.Contracts.AcrTimelineApiDocument|public static ", StringComparison.Ordinal)
            && (line.Contains(" FromRotation(", StringComparison.Ordinal) || line.Contains(" FromFrozenRotation(", StringComparison.Ordinal)))
        {
            const string parameter = "int contractVersion = ";
            var index = line.LastIndexOf(parameter, StringComparison.Ordinal);
            if (index >= 0)
            {
                var valueStart = index + parameter.Length;
                var valueEnd = valueStart;
                while (valueEnd < line.Length && char.IsDigit(line[valueEnd]))
                    valueEnd++;
                if (valueEnd > valueStart)
                    return line[..valueStart] + "*" + line[valueEnd..];
            }
        }

        return line;
    }

    /// <summary>返回集合在归一化后缺失的行（用于旧表面 ⊆ 新表面断言）。</summary>
    public static string[] FindMissing(string[] older, string[] newer)
    {
        var present = new HashSet<string>(newer.Select(NormalizeForSubset), StringComparer.Ordinal);
        return older.Select(NormalizeForSubset).Where(line => !present.Contains(line)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>读取基线文本（容忍 CRLF 与末尾空行）。</summary>
    public static string[] ReadBaseline(string text)
        => text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .ToArray();

    /// <summary>把快照写成稳定文本（LF 行尾，末尾换行）。</summary>
    public static string Serialize(IEnumerable<string> lines)
        => string.Join("\n", lines) + "\n";

    private static List<Type> CollectPublicTypes(Assembly assembly)
    {
        Type[] all;
        try
        {
            all = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            throw new InvalidOperationException(
                "无法完整加载程序集公开类型：" + string.Join("; ", exception.LoaderExceptions.Select(item => item?.Message)), exception);
        }

        var result = new List<Type>();
        foreach (var type in all)
        {
            if (!IsVisiblePublicly(type))
                continue;
            if (IsCompilerGenerated(type))
                continue;
            result.Add(type);
        }

        return result;
    }

    private static bool IsVisiblePublicly(Type type)
        => type.IsPublic || type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamORAssem;

    private static bool IsCompilerGenerated(Type type)
    {
        if (type.Name.StartsWith('<'))
            return true;
        foreach (var attribute in type.GetCustomAttributesData())
        {
            if (attribute.AttributeType.FullName == "System.Runtime.CompilerServices.CompilerGeneratedAttribute")
                return true;
        }

        return false;
    }

    private static void AddTypeLines(Type type, List<string> lines)
    {
        var displayName = DisplayType(type);
        if (type.IsEnum)
        {
            lines.Add($"type|enum|{displayName}|underlying={DisplayType(Enum.GetUnderlyingType(type))}");
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!field.IsLiteral)
                    continue;
                lines.Add($"enumval|{displayName}|{field.Name} = {FormatLiteral(field.GetRawConstantValue())}");
            }

            return;
        }

        if (typeof(Delegate).IsAssignableFrom(type) && type != typeof(Delegate) && type != typeof(MulticastDelegate))
        {
            lines.Add($"type|delegate|{displayName}");
        }
        else
        {
            lines.Add($"type|{KindOf(type)}|{displayName}");
        }

        var baseType = type.BaseType;
        if (baseType is not null && baseType != typeof(object) && baseType != typeof(ValueType) && baseType != typeof(Enum) && baseType != typeof(MulticastDelegate))
            lines.Add($"base|{displayName}|{DisplayType(baseType)}");

        foreach (var implemented in type.GetInterfaces().OrderBy(DisplayType, StringComparer.Ordinal))
        {
            // 只记录类型自身声明的接口；被基类/基接口继承来的接口已由对应 base/接口行覆盖。
            if (type.BaseType is not null && type.BaseType.GetInterfaces().Contains(implemented))
                continue;
            lines.Add($"impl|{displayName}|{DisplayType(implemented)}");
        }

        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var constructor in type.GetConstructors(flags).Where(IsVisibleMember).OrderBy(FormatConstructor, StringComparer.Ordinal))
            lines.Add($"ctor|{displayName}|{FormatConstructor(constructor)}");

        foreach (var method in type.GetMethods(flags).Where(IsVisibleMember).Where(IsNotAccessorOrEvent).OrderBy(FormatMethod, StringComparer.Ordinal))
            lines.Add($"method|{displayName}|{FormatMethod(method)}");

        // record 生成的 PrintMembers 在 sealed record / record struct 上是 private；仍纳入表面，
        // 以便 record 合成成员（Deconstruct/Equals/PrintMembers/运算符）的任何变化都被快照发现。
        foreach (var printMembers in type.GetMethods(flags).Where(method => method.Name == "PrintMembers").OrderBy(FormatMethod, StringComparer.Ordinal))
            lines.Add($"method|{displayName}|{FormatMethod(printMembers)}");

        foreach (var property in type.GetProperties(flags).Where(IsVisibleProperty).OrderBy(FormatProperty, StringComparer.Ordinal))
            lines.Add($"property|{displayName}|{FormatProperty(property)}");

        foreach (var field in type.GetFields(flags).Where(IsVisibleMember).OrderBy(FormatField, StringComparer.Ordinal))
            lines.Add($"field|{displayName}|{FormatField(field)}");

        foreach (var @event in type.GetEvents(flags).Where(IsVisibleEvent).OrderBy(FormatEvent, StringComparer.Ordinal))
            lines.Add($"event|{displayName}|{FormatEvent(@event)}");
    }

    private static bool IsVisibleMember(MemberInfo member) => member switch
    {
        MethodBase method => method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly,
        FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
        PropertyInfo property => IsVisibleAccessor(property.GetMethod) || IsVisibleAccessor(property.SetMethod),
        EventInfo @event => IsVisibleAccessor(@event.AddMethod) || IsVisibleAccessor(@event.RemoveMethod),
        _ => false,
    };

    private static bool IsVisibleAccessor(MethodInfo? accessor)
        => accessor is not null && (accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly);

    private static bool IsVisibleProperty(PropertyInfo property)
        => (property.GetMethod is { } getter && IsVisibleAccessor(getter))
            || (property.SetMethod is { } setter && IsVisibleAccessor(setter));

    private static bool IsVisibleEvent(EventInfo @event)
        => IsVisibleAccessor(@event.AddMethod) || IsVisibleAccessor(@event.RemoveMethod);

    private static bool IsNotAccessorOrEvent(MethodInfo method)
    {
        if (method.IsSpecialName)
        {
            // 属性/事件访问器已由 property/event 行表达；运算符（op_*）与 record 生成的特殊方法保留为 method 行。
            return method.Name.StartsWith("op_", StringComparison.Ordinal);
        }

        return true;
    }

    private static string KindOf(Type type)
    {
        if (type.IsInterface)
            return "interface";
        if (type.IsEnum)
            return "enum";
        if (type.IsValueType)
        {
            var tokens = new List<string>();
            if (type.IsByRefLike)
                tokens.Add("ref");
            var isReadOnly = type.GetCustomAttributesData().Any(item => item.AttributeType.FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute");
            if (isReadOnly)
                tokens.Add("readonly");
            tokens.Add("struct");
            return string.Join(' ', tokens);
        }

        var classTokens = new List<string>();
        if (type.IsAbstract && type.IsSealed)
            classTokens.Add("static");
        else
        {
            if (type.IsAbstract)
                classTokens.Add("abstract");
            if (type.IsSealed)
                classTokens.Add("sealed");
        }

        classTokens.Add("class");
        return string.Join(' ', classTokens);
    }

    private static string FormatConstructor(ConstructorInfo constructor)
    {
        var visibility = Visibility(constructor);
        var staticModifier = constructor.IsStatic ? "static " : string.Empty;
        return $"{visibility} {staticModifier}.ctor({FormatParameters(constructor.GetParameters())})";
    }

    private static string FormatMethod(MethodInfo method)
    {
        var builder = new StringBuilder();
        builder.Append(Visibility(method)).Append(' ');
        if (method.IsStatic)
            builder.Append("static ");
        if (method.IsAbstract)
            builder.Append("abstract ");
        else if (method.IsVirtual && !method.IsFinal)
            builder.Append("virtual ");
        if (method.IsFinal && method.IsVirtual && !method.IsAbstract && method.GetBaseDefinition() != method)
            builder.Append("sealed ");
        builder.Append(FormatReturnType(method.ReturnType)).Append(' ');
        builder.Append(method.Name);
        if (method.IsGenericMethodDefinition)
        {
            builder.Append('<').Append(string.Join(", ", method.GetGenericArguments().Select(argument => argument.Name))).Append('>');
        }

        builder.Append('(').Append(FormatParameters(method.GetParameters())).Append(')');
        return builder.ToString();
    }

    private static string FormatProperty(PropertyInfo property)
    {
        var builder = new StringBuilder();
        var accessors = new[] { property.GetMethod, property.SetMethod }.Where(item => item is not null).Cast<MethodInfo>().ToArray();
        var primary = accessors.FirstOrDefault();
        if (primary is not null)
        {
            builder.Append(Visibility(primary)).Append(' ');
            if (primary.IsStatic)
                builder.Append("static ");
            if (primary.IsAbstract)
                builder.Append("abstract ");
            else if (primary.IsVirtual && !primary.IsFinal)
                builder.Append("virtual ");
        }

        builder.Append(FormatReturnType(property.PropertyType)).Append(' ').Append(property.Name).Append(" { ");
        foreach (var accessor in accessors)
        {
            var kind = accessor.Name.StartsWith("get_", StringComparison.Ordinal) ? "get"
                : IsInitOnlySetter(accessor) ? "init"
                : "set";
            var visibility = Visibility(accessor);
            var modifiers = new List<string>();
            if (visibility != "public")
                modifiers.Add(visibility);
            if (accessor.IsAbstract)
                modifiers.Add("abstract");
            else if (accessor.IsVirtual && !accessor.IsFinal)
                modifiers.Add("virtual");
            builder.Append(string.Join(' ', modifiers)).Append(modifiers.Count > 0 ? " " : string.Empty).Append(kind).Append("; ");
        }

        builder.Append('}');
        return builder.ToString();
    }

    private static bool IsInitOnlySetter(MethodInfo accessor)
        => accessor.Name.StartsWith("set_", StringComparison.Ordinal)
            && accessor.ReturnParameter.GetRequiredCustomModifiers().Any(item => item.FullName == "System.Runtime.CompilerServices.IsExternalInit");

    private static string FormatField(FieldInfo field)
    {
        var builder = new StringBuilder();
        builder.Append(Visibility(field)).Append(' ');
        if (field.IsLiteral)
            builder.Append("const ");
        else
        {
            if (field.IsStatic)
                builder.Append("static ");
            if (field.IsInitOnly)
                builder.Append("readonly ");
        }

        builder.Append(FormatReturnType(field.FieldType)).Append(' ').Append(field.Name);
        if (field.IsLiteral)
            builder.Append(" = ").Append(FormatLiteral(field.GetRawConstantValue()));
        return builder.ToString();
    }

    private static string FormatEvent(EventInfo @event)
    {
        var add = @event.AddMethod;
        var builder = new StringBuilder();
        if (add is not null)
        {
            builder.Append(Visibility(add)).Append(' ');
            if (add.IsStatic)
                builder.Append("static ");
            if (add.IsAbstract)
                builder.Append("abstract ");
            else if (add.IsVirtual && !add.IsFinal)
                builder.Append("virtual ");
        }

        builder.Append("event ").Append(FormatReturnType(@event.EventHandlerType!)).Append(' ').Append(@event.Name);
        return builder.ToString();
    }

    private static string FormatParameters(ParameterInfo[] parameters)
        => string.Join(", ", parameters.Select(FormatParameter));

    private static string FormatParameter(ParameterInfo parameter)
    {
        var builder = new StringBuilder();
        var type = parameter.ParameterType;
        if (type.IsByRef)
        {
            type = type.GetElementType()!;
            if (parameter.IsOut)
                builder.Append("out ");
            else if (parameter.IsIn)
                builder.Append("in ");
            else
                builder.Append("ref ");
        }

        if (parameter.GetCustomAttributesData().Any(item => item.AttributeType.FullName == "System.ParamArrayAttribute"))
            builder.Append("params ");
        builder.Append(FormatReturnType(type)).Append(' ').Append(parameter.Name);
        if (parameter.HasDefaultValue)
            builder.Append(" = ").Append(FormatDefaultValue(parameter.DefaultValue));
        return builder.ToString();
    }

    private static string FormatDefaultValue(object? value) => value switch
    {
        null => "null",
        string text => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"",
        char character => "'" + character + "'",
        bool boolean => boolean ? "true" : "false",
        float single when float.IsNaN(single) => "float.NaN",
        double number when double.IsNaN(number) => "double.NaN",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "default",
    };

    private static string FormatLiteral(object? value) => value switch
    {
        null => "null",
        string text => "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"",
        char character => "'" + character + "'",
        bool boolean => boolean ? "true" : "false",
        float single => single.ToString("R", CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null",
    };

    private static string Visibility(MethodBase method)
    {
        if (method.IsPublic) return "public";
        if (method.IsFamilyOrAssembly) return "protected internal";
        if (method.IsFamily) return "protected";
        if (method.IsAssembly) return "internal";
        return "private";
    }

    private static string Visibility(FieldInfo field)
    {
        if (field.IsPublic) return "public";
        if (field.IsFamilyOrAssembly) return "protected internal";
        if (field.IsFamily) return "protected";
        if (field.IsAssembly) return "internal";
        return "private";
    }

    private static string FormatReturnType(Type type)
    {
        if (type.IsByRef)
            return FormatReturnType(type.GetElementType()!) + "&";
        if (type.IsPointer)
            return FormatReturnType(type.GetElementType()!) + "*";
        if (type.IsArray)
            return FormatReturnType(type.GetElementType()!) + "[" + new string(',', type.GetArrayRank() - 1) + "]";
        if (type.IsGenericParameter)
            return type.Name;
        if (type.IsGenericType)
        {
            var definition = type.GetGenericTypeDefinition();
            var name = StripArity(TypeName(definition));
            var arguments = string.Join(", ", type.GetGenericArguments().Select(FormatReturnType));
            return $"{name}<{arguments}>";
        }

        return Alias(type.FullName ?? type.Name);
    }

    private static string TypeName(Type type)
    {
        if (type.IsGenericParameter)
            return type.Name;
        if (type.IsNested)
            return TypeName(type.DeclaringType!) + "." + StripArity(type.Name);
        var full = type.Namespace is { Length: > 0 } ns ? ns + "." + type.Name : type.Name;
        return StripArity(full);
    }

    // 显示用类型名：含泛型实参/形参（如 IEquatable<RotationInfo>、IReadOnlyList<T>），供基线行使用。
    private static string DisplayType(Type type) => FormatReturnType(type);

    private static string StripArity(string name)
    {
        var index = name.IndexOf('`');
        return index < 0 ? name : name[..index];
    }

    private static string Alias(string fullName) => fullName switch
    {
        "System.Void" => "void",
        "System.Boolean" => "bool",
        "System.Byte" => "byte",
        "System.SByte" => "sbyte",
        "System.Char" => "char",
        "System.Decimal" => "decimal",
        "System.Double" => "double",
        "System.Single" => "float",
        "System.Int16" => "short",
        "System.Int32" => "int",
        "System.Int64" => "long",
        "System.UInt16" => "ushort",
        "System.UInt32" => "uint",
        "System.UInt64" => "ulong",
        "System.Object" => "object",
        "System.String" => "string",
        _ => fullName,
    };
}
