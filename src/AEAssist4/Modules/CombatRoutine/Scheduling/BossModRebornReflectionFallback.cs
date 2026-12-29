using System.Linq.Expressions;
using System.Reflection;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 原版或未修改第三方 BossModReborn 的只读反射兜底：
/// 仅在定制 IPC 通道缺失时按需从 <c>BossMod.ActionManagerEx.Instance</c> 编译零分配表达式委托，
/// 补齐凝视倒计时与精确死刑点名掩码，并在插件变化或卸载时释放引用避免钉死可回收程序集上下文。
/// </summary>
internal sealed class BossModRebornReflectionFallback
{
    private const BindingFlags StaticAnyFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    private const BindingFlags InstanceAnyFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private const int DamageTypeTankbuster = 1;
    private const long UnreadyRetryIntervalMs = 2_000L;
    private const int UnreadyRetryCalls = 120;

    private readonly Func<IEnumerable<Assembly>> _assemblyProvider;
    private readonly string _actionManagerExTypeName;
    private readonly string _aiManagerTypeName;
    private readonly string _serviceTypeName;
    private readonly string _aiConfigTypeName;
    private readonly bool _filterByBossModAssemblyName;

    private int _attempted;
    private int _bindingInProgress;
    private long _nextRetryAtMs = long.MinValue;
    private int _retryCountdown;
    private int _loggedForbiddenError;
    private int _loggedTankbusterError;
    private int _loggedPartySlotsError;
    private Func<float?>? _readForbiddenDirNextInSeconds;
    private Func<ulong?>? _readNextTankbusterDamagePlayers;
    private Func<ulong[], int>? _readPartySlotEntityIds;
    private Func<bool?>? _readAiEnabled;

    public BossModRebornReflectionFallback()
        : this(
            null,
            "BossMod.ActionManagerEx",
            filterByBossModAssemblyName: true,
            "BossMod.AI.AIManager",
            "BossMod.Service",
            "BossMod.AI.AIConfig")
    {
    }

    internal BossModRebornReflectionFallback(
        Func<IEnumerable<Assembly>>? assemblyProvider = null,
        string actionManagerExTypeName = "BossMod.ActionManagerEx",
        bool filterByBossModAssemblyName = true,
        string aiManagerTypeName = "BossMod.AI.AIManager",
        string serviceTypeName = "BossMod.Service",
        string aiConfigTypeName = "BossMod.AI.AIConfig")
    {
        _assemblyProvider = assemblyProvider ?? (static () => AppDomain.CurrentDomain.GetAssemblies());
        _actionManagerExTypeName = actionManagerExTypeName;
        _aiManagerTypeName = aiManagerTypeName;
        _serviceTypeName = serviceTypeName;
        _aiConfigTypeName = aiConfigTypeName;
        _filterByBossModAssemblyName = filterByBossModAssemblyName;
    }

    /// <summary>指示是否已完成一次 <c>ActionManagerEx</c> 表达式委托绑定尝试。</summary>
    internal bool IsBound => Volatile.Read(ref _attempted) != 0;

    /// <summary>从已注册的 <see cref="BossModRebornIpc"/> 实例提取只读反射兜底对象，供进本预热复用。</summary>
    internal static BossModRebornReflectionFallback? TryGetFromIpc(BossModRebornIpc? ipc)
    {
        if (ipc is null)
            return null;

        try
        {
            return typeof(BossModRebornIpc)
                .GetField("_reflectionFallback", InstanceAnyFlags)
                ?.GetValue(ipc) as BossModRebornReflectionFallback;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 进本预热入口（纯只读反射与表达式编译，不访问游戏内存或 Dalamud 服务，可在后台线程调用）：
    /// 若进程内存在 BossModReborn 程序集，提前编译全部表达式委托，避免首次进战斗才触发冷表达式树编译卡顿。
    /// </summary>
    internal void Prewarm(long nowMs = 0L)
    {
        try
        {
            EnsureBound(nowMs, scheduleRetryOnMiss: false);
            if (Volatile.Read(ref _readAiEnabled) is null
                && TryBindActiveAiReader(out var rebound)
                && rebound is not null)
            {
                Volatile.Write(ref _readAiEnabled, rebound);
            }
        }
        catch (Exception)
        {
            // 预热为尽力优化，异常静默忽略，由热路径按需回退处理。
        }
    }

    /// <summary>读取当前 BMR AI（自动移动）是否开启；不可用或无法判断时返回 null。</summary>
    public bool? TryReadAiEnabled()
    {
        try
        {
            var reader = Volatile.Read(ref _readAiEnabled);
            if (reader is not null)
            {
                var value = reader();
                if (value is not null)
                    return value;

                // 已绑定的实例被释放或热重载后清空缓存，重新查找最新活跃程序集实例。
                Volatile.Write(ref _readAiEnabled, null);
            }

            if (TryBindActiveAiReader(out var rebound) && rebound is not null)
            {
                Volatile.Write(ref _readAiEnabled, rebound);
                // 检测到 BMR 已加载时，顺手提前编译 ActionManagerEx 只读委托，避免首次进战时才冷编译表达式树。
                if (Volatile.Read(ref _attempted) == 0)
                    EnsureBound(0L, scheduleRetryOnMiss: false);
                return rebound();
            }
        }
        catch (Exception)
        {
            Volatile.Write(ref _readAiEnabled, null);
        }

        return null;
    }

    /// <summary>读取最早一条凝视禁区距离当前世界时钟的剩余秒数；不可用或无禁区时返回 null。</summary>
    public float? TryReadForbiddenDirectionsNextActivation(long nowMs = 0L)
    {
        EnsureBound(nowMs);
        var reader = Volatile.Read(ref _readForbiddenDirNextInSeconds);
        if (reader is null)
            return null;

        try
        {
            return reader();
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _readForbiddenDirNextInSeconds, null);
            if (Volatile.Read(ref _loggedForbiddenError) == 0)
            {
                Volatile.Write(ref _loggedForbiddenError, 1);
                CoreLogger.Warning($"BMR reflection fallback disabled for ForbiddenDirections: {ex.Message}");
            }
            return null;
        }
    }

    /// <summary>遍历预测伤害列表返回首条死刑的目标位掩码；列表无死刑返回 0，不可用返回 null。</summary>
    public ulong? TryReadNextTankbusterDamagePlayers(long nowMs = 0L)
    {
        EnsureBound(nowMs);
        var reader = Volatile.Read(ref _readNextTankbusterDamagePlayers);
        if (reader is null)
            return null;

        try
        {
            return reader();
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _readNextTankbusterDamagePlayers, null);
            if (Volatile.Read(ref _loggedTankbusterError) == 0)
            {
                Volatile.Write(ref _loggedTankbusterError, 1);
                CoreLogger.Warning($"BMR reflection fallback disabled for NextTankbusterDamagePlayers: {ex.Message}");
            }
            return null;
        }
    }

    /// <summary>只读拷贝 BMR <c>WorldState.Party</c> 槽位上的实体 ID 表（零堆分配），返回写入槽位数；不可用返回 0。</summary>
    public int TryReadPartySlotEntityIds(ulong[] destination, long nowMs = 0L)
    {
        if (destination is null || destination.Length == 0)
            return 0;

        EnsureBound(nowMs);
        var reader = Volatile.Read(ref _readPartySlotEntityIds);
        if (reader is null)
            return 0;

        try
        {
            return reader(destination);
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _readPartySlotEntityIds, null);
            if (Volatile.Read(ref _loggedPartySlotsError) == 0)
            {
                Volatile.Write(ref _loggedPartySlotsError, 1);
                CoreLogger.Warning($"BMR reflection fallback disabled for PartySlotEntityIds: {ex.Message}");
            }
            return 0;
        }
    }

    /// <summary>清空编译委托与绑定状态，防止持有已卸载 BossModReborn 程序集的强引用。</summary>
    public void Reset()
    {
        Volatile.Write(ref _readForbiddenDirNextInSeconds, null);
        Volatile.Write(ref _readNextTankbusterDamagePlayers, null);
        Volatile.Write(ref _readPartySlotEntityIds, null);
        Volatile.Write(ref _readAiEnabled, null);
        Volatile.Write(ref _nextRetryAtMs, long.MinValue);
        Volatile.Write(ref _retryCountdown, 0);
        Volatile.Write(ref _loggedForbiddenError, 0);
        Volatile.Write(ref _loggedTankbusterError, 0);
        Volatile.Write(ref _loggedPartySlotsError, 0);
        Volatile.Write(ref _attempted, 0);
    }

    private void EnsureBound(long nowMs, bool scheduleRetryOnMiss = true)
    {
        if (Volatile.Read(ref _attempted) != 0)
            return;

        if (scheduleRetryOnMiss)
        {
            if (nowMs > 0L)
            {
                var nextRetry = Volatile.Read(ref _nextRetryAtMs);
                if (nextRetry != long.MinValue && nowMs < nextRetry)
                    return;
            }
            else
            {
                var countdown = Volatile.Read(ref _retryCountdown);
                if (countdown > 0)
                {
                    Volatile.Write(ref _retryCountdown, countdown - 1);
                    return;
                }
            }
        }

        if (Interlocked.CompareExchange(ref _bindingInProgress, 1, 0) != 0)
            return;

        try
        {
            if (Volatile.Read(ref _attempted) != 0)
                return;

            var (type, instanceMember) = FindActionManagerExType();
            if (type is null || instanceMember is null)
            {
                if (scheduleRetryOnMiss)
                    ScheduleRetry(nowMs);
                return;
            }

            var hintsField = type.GetField("_hints", InstanceAnyFlags);
            var wsField = type.GetField("_ws", InstanceAnyFlags);
            if (hintsField is null)
            {
                Volatile.Write(ref _attempted, 1);
                return;
            }

            var forbiddenReader = wsField is not null
                ? CompileForbiddenDirectionsReader(instanceMember, hintsField, wsField)
                : null;
            var partySlotsReader = wsField is not null
                ? CompilePartySlotEntityIdsReader(instanceMember, wsField)
                : null;
            var tbReader = CompileTankbusterPlayersReader(instanceMember, hintsField);

            Volatile.Write(ref _readForbiddenDirNextInSeconds, forbiddenReader);
            Volatile.Write(ref _readPartySlotEntityIds, partySlotsReader);
            Volatile.Write(ref _readNextTankbusterDamagePlayers, tbReader);
            Volatile.Write(ref _nextRetryAtMs, long.MinValue);
            Volatile.Write(ref _retryCountdown, 0);
            Volatile.Write(ref _attempted, 1);
        }
        catch (Exception)
        {
            ResetToFailed();
            Volatile.Write(ref _attempted, 1);
        }
        finally
        {
            Volatile.Write(ref _bindingInProgress, 0);
        }
    }

    private void ScheduleRetry(long nowMs)
    {
        if (nowMs > 0L)
            Volatile.Write(ref _nextRetryAtMs, nowMs + UnreadyRetryIntervalMs);
        else
            Volatile.Write(ref _retryCountdown, UnreadyRetryCalls);
    }

    private bool TryBindActiveAiReader(out Func<bool?>? reader)
    {
        var assemblies = CollectBossModAssemblies();
        for (var i = assemblies.Count - 1; i >= 0; i--)
        {
            var aiManagerType = assemblies[i].GetType(_aiManagerTypeName, throwOnError: false);
            if (aiManagerType is not null && TryCreateAiManagerReader(aiManagerType, out reader))
                return true;
        }

        for (var i = assemblies.Count - 1; i >= 0; i--)
        {
            var serviceType = assemblies[i].GetType(_serviceTypeName, throwOnError: false);
            var aiConfigType = assemblies[i].GetType(_aiConfigTypeName, throwOnError: false);
            if (serviceType is not null
                && aiConfigType is not null
                && TryCreateLegacyAiConfigReader(serviceType, aiConfigType, out reader))
            {
                return true;
            }
        }

        reader = null;
        return false;
    }

    private void ResetToFailed()
    {
        Volatile.Write(ref _readForbiddenDirNextInSeconds, null);
        Volatile.Write(ref _readPartySlotEntityIds, null);
        Volatile.Write(ref _readNextTankbusterDamagePlayers, null);
    }

    private List<Assembly> CollectBossModAssemblies()
    {
        // 热重载期间正在卸载的旧 ALC 程序集可能仍留在 AppDomain.GetAssemblies() 中；
        // 收集匹配程序集供逆序优先选择活跃最新候选，避免重新钉死旧 ALC。
        var matches = new List<Assembly>();
        foreach (var assembly in _assemblyProvider())
        {
            if (_filterByBossModAssemblyName)
            {
                var name = assembly.GetName().Name;
                if (!string.Equals(name, "BossModReborn", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(name, "BossMod", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            matches.Add(assembly);
        }

        return matches;
    }

    private (Type? Type, MemberInfo? InstanceMember) FindActionManagerExType()
    {
        Type? fallbackType = null;
        MemberInfo? fallbackMember = null;
        var assemblies = CollectBossModAssemblies();
        for (var i = assemblies.Count - 1; i >= 0; i--)
        {
            var type = assemblies[i].GetType(_actionManagerExTypeName, throwOnError: false);
            if (type is null)
                continue;

            var instanceMember = (MemberInfo?)type.GetField("Instance", StaticAnyFlags)
                ?? type.GetProperty("Instance", StaticAnyFlags);
            if (instanceMember is null)
                continue;

            if (ReadStaticMember(instanceMember) is not null)
                return (type, instanceMember);

            if (fallbackType is null)
            {
                fallbackType = type;
                fallbackMember = instanceMember;
            }
        }

        return (fallbackType, fallbackMember);
    }

    private static bool TryCreateAiManagerReader(Type aiManagerType, out Func<bool?>? reader)
    {
        reader = null;
        var instanceMember = (MemberInfo?)aiManagerType.GetField("Instance", StaticAnyFlags)
            ?? aiManagerType.GetProperty("Instance", StaticAnyFlags);
        if (instanceMember is null)
            return false;

        var behMember = (MemberInfo?)aiManagerType.GetField("Beh", InstanceAnyFlags)
            ?? aiManagerType.GetProperty("Beh", InstanceAnyFlags);
        var behType = behMember switch
        {
            FieldInfo fi => fi.FieldType,
            PropertyInfo pi => pi.PropertyType,
            _ => null
        };
        if (behMember is null || behType is null || behType.IsValueType)
            return false;

        // 仅在当前 Instance 非空时绑定，避免热重载残留旧程序集或异步构造未完成时锁死在 null。
        if (ReadStaticMember(instanceMember) is null)
            return false;

        reader = () =>
        {
            var instance = ReadStaticMember(instanceMember);
            if (instance is null)
                return null;
            return ReadInstanceMember(behMember, instance) is not null;
        };
        return true;
    }

    private static bool TryCreateLegacyAiConfigReader(Type serviceType, Type aiConfigType, out Func<bool?>? reader)
    {
        reader = null;
        var configMember = (MemberInfo?)serviceType.GetField("Config", StaticAnyFlags)
            ?? serviceType.GetProperty("Config", StaticAnyFlags);
        var configType = configMember switch
        {
            FieldInfo fi => fi.FieldType,
            PropertyInfo pi => pi.PropertyType,
            _ => null
        };
        if (configMember is null || configType is null || configType.IsValueType)
            return false;

        MethodInfo? getMethod = null;
        foreach (var candidate in configType.GetMethods(InstanceAnyFlags))
        {
            if (string.Equals(candidate.Name, "Get", StringComparison.Ordinal)
                && candidate.IsGenericMethodDefinition
                && candidate.GetGenericArguments().Length == 1
                && candidate.GetParameters().Length == 0)
            {
                getMethod = candidate.MakeGenericMethod(aiConfigType);
                break;
            }
        }
        if (getMethod is null)
            return false;

        var enabledMember = (MemberInfo?)aiConfigType.GetField("Enabled", InstanceAnyFlags)
            ?? aiConfigType.GetProperty("Enabled", InstanceAnyFlags);
        var enabledType = enabledMember switch
        {
            FieldInfo fi => fi.FieldType,
            PropertyInfo pi => pi.PropertyType,
            _ => null
        };
        if (enabledMember is null || enabledType != typeof(bool))
            return false;

        var config = ReadStaticMember(configMember);
        if (config is null || getMethod.Invoke(config, null) is null)
            return false;

        reader = () =>
        {
            var cfg = ReadStaticMember(configMember);
            if (cfg is null)
                return null;
            var aiCfg = getMethod.Invoke(cfg, null);
            if (aiCfg is null)
                return null;
            return ReadInstanceMember(enabledMember, aiCfg) is bool enabled ? enabled : null;
        };
        return true;
    }

    private static object? ReadStaticMember(MemberInfo member)
    {
        try
        {
            return member switch
            {
                FieldInfo field => field.GetValue(null),
                PropertyInfo prop => prop.GetValue(null),
                _ => null,
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static object? ReadInstanceMember(MemberInfo member, object instance) => member switch
    {
        FieldInfo field => field.GetValue(instance),
        PropertyInfo prop => prop.GetValue(instance),
        _ => null,
    };

    private static Func<float?>? CompileForbiddenDirectionsReader(
        MemberInfo instanceMember,
        FieldInfo hintsField,
        FieldInfo wsField)
    {
        var forbiddenField = hintsField.FieldType.GetField("ForbiddenDirections", InstanceAnyFlags);
        var currentTimeMember = (MemberInfo?)wsField.FieldType.GetProperty("CurrentTime", InstanceAnyFlags)
            ?? wsField.FieldType.GetField("CurrentTime", InstanceAnyFlags);
        if (forbiddenField is null || currentTimeMember is null)
            return null;

        var listType = forbiddenField.FieldType;
        var countProp = listType.GetProperty("Count", InstanceAnyFlags);
        var indexerProp = listType.GetProperty("Item", InstanceAnyFlags, null, null, [typeof(int)], null);
        if (countProp is null || indexerProp is null)
            return null;

        var entryType = indexerProp.PropertyType;
        var activationField = entryType.GetField("Item3", InstanceAnyFlags)
            ?? entryType.GetField("activation", InstanceAnyFlags);
        if (activationField is null || activationField.FieldType != typeof(DateTime))
            return null;

        var returnTarget = Expression.Label(typeof(float?));
        var breakLoop = Expression.Label();
        var instanceVar = Expression.Variable(instanceMember.DeclaringType!, "inst");
        var hintsVar = Expression.Variable(hintsField.FieldType, "hints");
        var wsVar = Expression.Variable(wsField.FieldType, "ws");
        var listVar = Expression.Variable(listType, "dirs");
        var countVar = Expression.Variable(typeof(int), "count");
        var indexVar = Expression.Variable(typeof(int), "i");
        var entryVar = Expression.Variable(entryType, "entry");
        var currentTimeVar = Expression.Variable(typeof(DateTime), "now");
        var deltaSecVar = Expression.Variable(typeof(float), "deltaSec");
        var minSecVar = Expression.Variable(typeof(float), "minSec");

        var totalSecondsProp = typeof(TimeSpan).GetProperty(nameof(TimeSpan.TotalSeconds))!;
        var loop = Expression.Loop(
            Expression.Block(
                Expression.IfThen(
                    Expression.GreaterThanOrEqual(indexVar, countVar),
                    Expression.Break(breakLoop)),
                Expression.Assign(entryVar, Expression.MakeIndex(listVar, indexerProp, [indexVar])),
                Expression.Assign(
                    deltaSecVar,
                    Expression.Convert(
                        Expression.Property(
                            Expression.Subtract(Expression.Field(entryVar, activationField), currentTimeVar),
                            totalSecondsProp),
                        typeof(float))),
                Expression.IfThen(
                    Expression.LessThan(deltaSecVar, minSecVar),
                    Expression.Assign(minSecVar, deltaSecVar)),
                Expression.PostIncrementAssign(indexVar)),
            breakLoop);

        var body = Expression.Block(
            [instanceVar, hintsVar, wsVar, listVar, countVar, indexVar, entryVar, currentTimeVar, deltaSecVar, minSecVar],
            Expression.Assign(instanceVar, Expression.MakeMemberAccess(null, instanceMember)),
            Expression.IfThen(
                Expression.Equal(instanceVar, Expression.Constant(null, instanceVar.Type)),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(float?)))),
            Expression.Assign(hintsVar, Expression.Field(instanceVar, hintsField)),
            Expression.Assign(wsVar, Expression.Field(instanceVar, wsField)),
            Expression.IfThen(
                Expression.OrElse(
                    Expression.Equal(hintsVar, Expression.Constant(null, hintsVar.Type)),
                    Expression.Equal(wsVar, Expression.Constant(null, wsVar.Type))),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(float?)))),
            Expression.Assign(listVar, Expression.Field(hintsVar, forbiddenField)),
            Expression.IfThen(
                Expression.Equal(listVar, Expression.Constant(null, listType)),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(float?)))),
            Expression.Assign(countVar, Expression.Property(listVar, countProp)),
            Expression.IfThen(
                Expression.Equal(countVar, Expression.Constant(0)),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(float?)))),
            Expression.Assign(currentTimeVar, Expression.MakeMemberAccess(wsVar, currentTimeMember)),
            Expression.Assign(minSecVar, Expression.Constant(float.PositiveInfinity)),
            Expression.Assign(indexVar, Expression.Constant(0)),
            loop,
            Expression.Return(returnTarget, Expression.Convert(minSecVar, typeof(float?))),
            Expression.Label(returnTarget, Expression.Constant(null, typeof(float?))));

        return Expression.Lambda<Func<float?>>(body).Compile();
    }

    private static Func<ulong?>? CompileTankbusterPlayersReader(
        MemberInfo instanceMember,
        FieldInfo hintsField)
    {
        var predictedField = hintsField.FieldType.GetField("PredictedDamage", InstanceAnyFlags);
        if (predictedField is null)
            return null;

        var listType = predictedField.FieldType;
        var countProp = listType.GetProperty("Count", InstanceAnyFlags);
        var indexerProp = listType.GetProperty("Item", InstanceAnyFlags, null, null, [typeof(int)], null);
        if (countProp is null || indexerProp is null)
            return null;

        var entryType = indexerProp.PropertyType;
        var playersField = entryType.GetField("Players", InstanceAnyFlags)
            ?? entryType.GetField("Item1", InstanceAnyFlags);
        var typeField = entryType.GetField("Type", InstanceAnyFlags)
            ?? entryType.GetField("Item3", InstanceAnyFlags);
        if (playersField is null || typeField is null)
            return null;

        var rawField = playersField.FieldType.GetField("Raw", InstanceAnyFlags);
        if (rawField is null || rawField.FieldType != typeof(ulong))
            return null;

        var returnTarget = Expression.Label(typeof(ulong?));
        var breakLoop = Expression.Label();
        var instanceVar = Expression.Variable(instanceMember.DeclaringType!, "inst");
        var hintsVar = Expression.Variable(hintsField.FieldType, "hints");
        var listVar = Expression.Variable(listType, "predicted");
        var countVar = Expression.Variable(typeof(int), "count");
        var indexVar = Expression.Variable(typeof(int), "i");
        var entryVar = Expression.Variable(entryType, "entry");

        var loop = Expression.Loop(
            Expression.Block(
                Expression.IfThen(
                    Expression.GreaterThanOrEqual(indexVar, countVar),
                    Expression.Break(breakLoop)),
                Expression.Assign(entryVar, Expression.MakeIndex(listVar, indexerProp, [indexVar])),
                Expression.IfThen(
                    Expression.Equal(
                        Expression.Convert(Expression.Field(entryVar, typeField), typeof(int)),
                        Expression.Constant(DamageTypeTankbuster)),
                    Expression.Return(
                        returnTarget,
                        Expression.Convert(
                            Expression.Field(Expression.Field(entryVar, playersField), rawField),
                            typeof(ulong?)))),
                Expression.PostIncrementAssign(indexVar)),
            breakLoop);

        var body = Expression.Block(
            [instanceVar, hintsVar, listVar, countVar, indexVar, entryVar],
            Expression.Assign(instanceVar, Expression.MakeMemberAccess(null, instanceMember)),
            Expression.IfThen(
                Expression.Equal(instanceVar, Expression.Constant(null, instanceVar.Type)),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(ulong?)))),
            Expression.Assign(hintsVar, Expression.Field(instanceVar, hintsField)),
            Expression.IfThen(
                Expression.Equal(hintsVar, Expression.Constant(null, hintsVar.Type)),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(ulong?)))),
            Expression.Assign(listVar, Expression.Field(hintsVar, predictedField)),
            Expression.IfThen(
                Expression.Equal(listVar, Expression.Constant(null, listType)),
                Expression.Return(returnTarget, Expression.Constant(null, typeof(ulong?)))),
            Expression.Assign(countVar, Expression.Property(listVar, countProp)),
            Expression.Assign(indexVar, Expression.Constant(0)),
            loop,
            Expression.Return(returnTarget, Expression.Constant((ulong?)0UL, typeof(ulong?))),
            Expression.Label(returnTarget, Expression.Constant(null, typeof(ulong?))));

        return Expression.Lambda<Func<ulong?>>(body).Compile();
    }

    private static Func<ulong[], int>? CompilePartySlotEntityIdsReader(
        MemberInfo instanceMember,
        FieldInfo wsField)
    {
        var partyMember = (MemberInfo?)wsField.FieldType.GetField("Party", InstanceAnyFlags)
            ?? wsField.FieldType.GetProperty("Party", InstanceAnyFlags);
        if (partyMember is null)
            return null;

        var partyType = partyMember switch
        {
            FieldInfo fi => fi.FieldType,
            PropertyInfo pi => pi.PropertyType,
            _ => null
        };
        if (partyType is null)
            return null;

        var actorsField = partyType.GetField("_actors", InstanceAnyFlags);
        var useArray = actorsField is not null && actorsField.FieldType.IsArray;
        PropertyInfo? indexerProp = null;
        Type? actorType;
        int maxSlots = 16;

        if (useArray)
        {
            actorType = actorsField!.FieldType.GetElementType();
        }
        else
        {
            indexerProp = partyType.GetProperty("Item", InstanceAnyFlags, null, null, [typeof(int)], null);
            if (indexerProp is null)
                return null;
            actorType = indexerProp.PropertyType;

            var maxField = (MemberInfo?)partyType.GetField("MaxAllies", StaticAnyFlags)
                ?? partyType.GetField("MaxPartySize", StaticAnyFlags)
                ?? (MemberInfo?)partyType.GetProperty("MaxAllies", StaticAnyFlags)
                ?? partyType.GetProperty("MaxPartySize", StaticAnyFlags);
            if (maxField is not null && ReadStaticMember(maxField) is int declaredMax && declaredMax > 0)
                maxSlots = Math.Min(16, declaredMax);
        }

        if (actorType is null || actorType.IsValueType)
            return null;

        var instanceIdMember = (MemberInfo?)actorType.GetField("InstanceID", InstanceAnyFlags)
            ?? actorType.GetProperty("InstanceID", InstanceAnyFlags);
        var idType = instanceIdMember switch
        {
            FieldInfo fi => fi.FieldType,
            PropertyInfo pi => pi.PropertyType,
            _ => null
        };
        if (instanceIdMember is null || idType != typeof(ulong))
            return null;

        var destParam = Expression.Parameter(typeof(ulong[]), "destination");
        var returnTarget = Expression.Label(typeof(int));
        var breakLoop = Expression.Label();
        var instanceVar = Expression.Variable(instanceMember.DeclaringType!, "inst");
        var wsVar = Expression.Variable(wsField.FieldType, "ws");
        var partyVar = Expression.Variable(partyType, "party");
        var limitVar = Expression.Variable(typeof(int), "limit");
        var indexVar = Expression.Variable(typeof(int), "i");
        var actorVar = Expression.Variable(actorType, "actor");

        var actorsVar = useArray ? Expression.Variable(actorsField!.FieldType, "actors") : null;
        var variables = useArray
            ? new[] { instanceVar, wsVar, partyVar, actorsVar!, limitVar, indexVar, actorVar }
            : new[] { instanceVar, wsVar, partyVar, limitVar, indexVar, actorVar };

        var destLengthExpr = Expression.ArrayLength(destParam);
        var readActorExpr = useArray
            ? Expression.ArrayIndex(actorsVar!, indexVar)
            : (Expression)Expression.MakeIndex(partyVar, indexerProp!, [indexVar]);

        var loop = Expression.Loop(
            Expression.Block(
                Expression.IfThen(
                    Expression.GreaterThanOrEqual(indexVar, limitVar),
                    Expression.Break(breakLoop)),
                Expression.Assign(actorVar, readActorExpr),
                Expression.Assign(
                    Expression.ArrayAccess(destParam, indexVar),
                    Expression.Condition(
                        Expression.NotEqual(actorVar, Expression.Constant(null, actorType)),
                        Expression.MakeMemberAccess(actorVar, instanceIdMember),
                        Expression.Constant(0UL, typeof(ulong)))),
                Expression.PostIncrementAssign(indexVar)),
            breakLoop);

        var statements = new List<Expression>
        {
            Expression.Assign(instanceVar, Expression.MakeMemberAccess(null, instanceMember)),
            Expression.IfThen(
                Expression.Equal(instanceVar, Expression.Constant(null, instanceVar.Type)),
                Expression.Return(returnTarget, Expression.Constant(0))),
            Expression.Assign(wsVar, Expression.Field(instanceVar, wsField)),
            Expression.IfThen(
                Expression.Equal(wsVar, Expression.Constant(null, wsVar.Type)),
                Expression.Return(returnTarget, Expression.Constant(0))),
            Expression.Assign(partyVar, Expression.MakeMemberAccess(wsVar, partyMember)),
        };

        if (!partyType.IsValueType)
        {
            statements.Add(Expression.IfThen(
                Expression.Equal(partyVar, Expression.Constant(null, partyType)),
                Expression.Return(returnTarget, Expression.Constant(0))));
        }

        if (useArray)
        {
            statements.Add(Expression.Assign(actorsVar!, Expression.Field(partyVar, actorsField!)));
            statements.Add(Expression.IfThen(
                Expression.Equal(actorsVar!, Expression.Constant(null, actorsField!.FieldType)),
                Expression.Return(returnTarget, Expression.Constant(0))));
            var arrLen = Expression.ArrayLength(actorsVar!);
            statements.Add(Expression.Assign(
                limitVar,
                Expression.Condition(Expression.LessThan(arrLen, destLengthExpr), arrLen, destLengthExpr)));
        }
        else
        {
            var maxConst = Expression.Constant(maxSlots);
            statements.Add(Expression.Assign(
                limitVar,
                Expression.Condition(Expression.LessThan(maxConst, destLengthExpr), maxConst, destLengthExpr)));
        }

        statements.Add(Expression.Assign(indexVar, Expression.Constant(0)));
        statements.Add(loop);
        statements.Add(Expression.Return(returnTarget, limitVar));
        statements.Add(Expression.Label(returnTarget, Expression.Constant(0)));

        return Expression.Lambda<Func<ulong[], int>>(Expression.Block(variables, statements), destParam).Compile();
    }
}
