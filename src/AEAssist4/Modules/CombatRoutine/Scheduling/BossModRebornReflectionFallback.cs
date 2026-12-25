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
    private const BindingFlags StaticPublicFlags = BindingFlags.Public | BindingFlags.Static;
    private const BindingFlags InstanceAnyFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private const int DamageTypeTankbuster = 1;
    private const long UnreadyRetryIntervalMs = 2_000L;
    private const int UnreadyRetryCalls = 120;

    private readonly Func<IEnumerable<Assembly>> _assemblyProvider;
    private readonly string _actionManagerExTypeName;
    private readonly bool _filterByBossModAssemblyName;

    private int _attempted;
    private long _nextRetryAtMs = long.MinValue;
    private int _retryCountdown;
    private int _loggedForbiddenError;
    private int _loggedTankbusterError;
    private Func<float?>? _readForbiddenDirNextInSeconds;
    private Func<ulong?>? _readNextTankbusterDamagePlayers;

    public BossModRebornReflectionFallback()
        : this(null, "BossMod.ActionManagerEx", filterByBossModAssemblyName: true)
    {
    }

    internal BossModRebornReflectionFallback(
        Func<IEnumerable<Assembly>>? assemblyProvider = null,
        string actionManagerExTypeName = "BossMod.ActionManagerEx",
        bool filterByBossModAssemblyName = true)
    {
        _assemblyProvider = assemblyProvider ?? (static () => AppDomain.CurrentDomain.GetAssemblies());
        _actionManagerExTypeName = actionManagerExTypeName;
        _filterByBossModAssemblyName = filterByBossModAssemblyName;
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

    /// <summary>清空编译委托与绑定状态，防止持有已卸载 BossModReborn 程序集的强引用。</summary>
    public void Reset()
    {
        Volatile.Write(ref _readForbiddenDirNextInSeconds, null);
        Volatile.Write(ref _readNextTankbusterDamagePlayers, null);
        Volatile.Write(ref _nextRetryAtMs, long.MinValue);
        Volatile.Write(ref _retryCountdown, 0);
        Volatile.Write(ref _loggedForbiddenError, 0);
        Volatile.Write(ref _loggedTankbusterError, 0);
        Volatile.Write(ref _attempted, 0);
    }

    private void EnsureBound(long nowMs)
    {
        if (Volatile.Read(ref _attempted) != 0)
            return;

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

        try
        {
            var type = FindActionManagerExType();
            if (type is null)
            {
                ScheduleRetry(nowMs);
                return;
            }

            var instanceMember = (MemberInfo?)type.GetField("Instance", StaticPublicFlags)
                ?? type.GetProperty("Instance", StaticPublicFlags);
            if (instanceMember is null)
            {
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
            var tbReader = CompileTankbusterPlayersReader(instanceMember, hintsField);

            Volatile.Write(ref _readForbiddenDirNextInSeconds, forbiddenReader);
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
    }

    private void ScheduleRetry(long nowMs)
    {
        if (nowMs > 0L)
            Volatile.Write(ref _nextRetryAtMs, nowMs + UnreadyRetryIntervalMs);
        else
            Volatile.Write(ref _retryCountdown, UnreadyRetryCalls);
    }

    private void ResetToFailed()
    {
        Volatile.Write(ref _readForbiddenDirNextInSeconds, null);
        Volatile.Write(ref _readNextTankbusterDamagePlayers, null);
    }

    private Type? FindActionManagerExType()
    {
        // 热重载期间正在卸载的旧 ALC 程序集可能仍留在 AppDomain.GetAssemblies() 中；
        // 遍历全部匹配程序集并优先选择 Instance 非空的最新候选，避免重新钉死旧 ALC。
        Type? bestActive = null;
        Type? bestFallback = null;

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

            var type = assembly.GetType(_actionManagerExTypeName, throwOnError: false);
            if (type is null)
                continue;

            bestFallback = type;
            var instanceMember = (MemberInfo?)type.GetField("Instance", StaticPublicFlags)
                ?? type.GetProperty("Instance", StaticPublicFlags);
            if (instanceMember is not null && TryReadStaticInstance(instanceMember) is not null)
                bestActive = type;
        }

        return bestActive ?? bestFallback;
    }

    private static object? TryReadStaticInstance(MemberInfo instanceMember)
    {
        try
        {
            return instanceMember switch
            {
                FieldInfo field => field.GetValue(null),
                PropertyInfo prop => prop.GetValue(null),
                _ => null
            };
        }
        catch (Exception)
        {
            return null;
        }
    }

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
}
