using System.Globalization;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>
/// <c>WORLD</c> 诊断行的职业中立格式原语（<c>WORLD &lt;kind&gt; | key=value</c>），未知值写 <c>-</c>，浮点固定小数点；
/// 职业专属字段由各自探针在包内追加。
/// </summary>
public static class JobProbeLines
{
    /// <summary>浮点一律用固定小数点、invariant 文化：日志是给脚本读的，逗号小数点会让整列错位。</summary>
    public static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>开始一行：清空缓冲并写上 `WORLD &lt;kind&gt; | t=&lt;毫秒&gt;`。</summary>
    public static StringBuilder Begin(StringBuilder builder, string kind, long nowMs) =>
        builder.Clear().Append("WORLD ").Append(kind).Append(Invariant, $" | t={nowMs}");

    /// <summary>追加整型字段。</summary>
    public static void Field(StringBuilder builder, string key, long value) =>
        builder.Append(Invariant, $" | {key}={value}");

    /// <summary>追加可空整型字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, long? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加 32 位整型字段。</summary>
    public static void Field(StringBuilder builder, string key, int value) =>
        builder.Append(Invariant, $" | {key}={value}");

    /// <summary>追加可空 32 位整型字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, int? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加无符号整型字段。</summary>
    public static void Field(StringBuilder builder, string key, uint value) =>
        builder.Append(Invariant, $" | {key}={value}");

    /// <summary>追加可空无符号整型字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, uint? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加字节字段。</summary>
    public static void Field(StringBuilder builder, string key, byte value) =>
        builder.Append(Invariant, $" | {key}={value}");

    /// <summary>追加可空字节字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, byte? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加双位小数浮点字段。</summary>
    public static void Field(StringBuilder builder, string key, float value) =>
        builder.Append(Invariant, $" | {key}={value:F2}");

    /// <summary>追加可空浮点字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, float? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual:F2}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加可空 16 位无符号整型字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, ushort? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加 64 位无符号整型字段。</summary>
    public static void Field(StringBuilder builder, string key, ulong value) =>
        builder.Append(Invariant, $" | {key}={value}");

    /// <summary>追加可空 64 位无符号整型字段（null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, ulong? value)
    {
        if (value is { } actual)
            builder.Append(Invariant, $" | {key}={actual}");
        else
            builder.Append(" | ").Append(key).Append("=-");
    }

    /// <summary>追加布尔字段（<c>1</c>/<c>0</c>）。</summary>
    public static void Field(StringBuilder builder, string key, bool value) =>
        builder.Append(" | ").Append(key).Append('=').Append(value ? '1' : '0');

    /// <summary>追加三态布尔字段（<c>1</c>/<c>0</c>/<c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, bool? value) =>
        builder.Append(" | ").Append(key).Append('=').Append(Tri(value));

    /// <summary>追加字符串字段（空串或 null 输出 <c>-</c>）。</summary>
    public static void Field(StringBuilder builder, string key, string? value) =>
        builder.Append(" | ").Append(key).Append('=').Append(string.IsNullOrEmpty(value) ? "-" : value);

    /// <summary>三态布尔：`1` / `0` / `-`（未知）。**未知不能折成 0**，那会被读成"事实为假"。</summary>
    public static string Tri(bool? value) => value is null ? "-" : value.Value ? "1" : "0";

    /// <summary>帧头之外的本帧执行窗口：ACR 做决策时看到的那一份。</summary>
    public static void AppendWindow(StringBuilder builder, in ExecutionWindow window)
    {
        builder.Append(" | gcd=").Append(window.GcdRemainingMs?.ToString(Invariant) ?? "-")
            .Append('/').Append(window.GcdDurationMs?.ToString(Invariant) ?? "-")
            .Append(" | lock=").Append(window.AnimationLockRemainingMs?.ToString(Invariant) ?? "-")
            .Append(Invariant, $" | cycle={window.GcdCycle} | weave={window.ConfirmedWeaveCount}+{window.SubmittedWeaveReservations}/{window.AllowedWeaves}")
            .Append(" | canGcd=").Append(window.CanSubmitGcd ? '1' : '0')
            .Append(" | canOgcd=").Append(window.CanSubmitOgcd ? '1' : '0')
            .Append(" | secondHalf=").Append(window.SecondHalfOpen ? '1' : '0')
            .Append(" | closed=").Append(window.ClosedForCycle ? '1' : '0');
    }

    /// <summary>输出量谱种类（<c>gauge=&lt;Kind&gt;</c>）；职业专属字段由包内探针追加。</summary>
    public static void AppendGauge(StringBuilder builder, in JobGaugePayload? payload)
    {
        if (payload is not { } gauge)
        {
            builder.Append(" | gauge=none");
            return;
        }

        builder.Append(" | gauge=").Append(gauge.Kind);
    }

    /// <summary>一个拥有者的状态列表：`id:剩余毫秒:层数:来源`。</summary>
    public static void AppendStatuses(
        StringBuilder builder,
        string key,
        ReadOnlySpan<StatusSnapshot> statuses,
        ulong ownerId,
        ulong selfId,
        int capacity)
    {
        builder.Append(" | ").Append(key).Append('=');
        var written = 0;
        foreach (var status in statuses)
        {
            if (status.TargetObjectId != ownerId)
                continue;
            if (written >= capacity)
            {
                builder.Append(",...");
                break;
            }

            if (written > 0)
                builder.Append(',');
            written++;
            builder.Append(Invariant, $"{status.StatusId}:")
                .Append(status.RemainingMs?.ToString(Invariant) ?? "-").Append(':')
                .Append(status.Stacks?.ToString(Invariant) ?? "-").Append(':')
                .Append(status.SourceObjectId is { } source ? (source == selfId ? "s" : "o") : "-");
        }

        if (written == 0)
            builder.Append("none");
    }

    /// <summary>一条动作状态：`键:实际id:总时长:剩余:充能/上限:下一层:组:射程:可用:解锁:转好:资源:读条`。</summary>
    public static void AppendActionState(StringBuilder builder, in ActionStateSnapshot state)
    {
        builder.Append(state.ActionKey.Value).Append(':')
            .Append(state.ResolvedId?.ToString(Invariant) ?? "-").Append(':')
            .Append(state.CooldownDurationMs?.ToString(Invariant) ?? "-").Append(':')
            .Append(state.CooldownRemainingMs?.ToString(Invariant) ?? "-").Append(':')
            .Append(state.CurrentCharges?.ToString(Invariant) ?? "-").Append('/')
            .Append(state.MaximumCharges?.ToString(Invariant) ?? "-").Append(':')
            .Append(state.NextChargeRemainingMs?.ToString(Invariant) ?? "-").Append(':')
            .Append(state.RecastGroup?.ToString(Invariant) ?? "-").Append(':')
            .Append(state.RangeYalms is { } range ? Fixed(range) : "-").Append(':')
            .Append(Tri(state.IsUsable)).Append(':')
            .Append(Tri(state.IsUnlocked)).Append(':')
            .Append(Tri(state.IsOffCooldown)).Append(':')
            .Append(Tri(state.IsResourceSufficient)).Append(':')
            .Append(state.CastTimeMs?.ToString(Invariant) ?? "-");
    }

    /// <summary>多充能动作的当前读数：`键:充能/上限:剩余/总时长`。</summary>
    public static void AppendCharges(StringBuilder builder, ReadOnlySpan<ActionStateSnapshot> states, int capacity)
    {
        builder.Append(" | charges=");
        var written = 0;
        foreach (var state in states)
        {
            if (state.MaximumCharges is not { } maximum || maximum <= 1)
                continue;
            if (written >= capacity)
            {
                builder.Append(",...");
                break;
            }

            if (written++ > 0)
                builder.Append(';');
            builder.Append(state.ActionKey.Value).Append(':')
                .Append(state.CurrentCharges?.ToString(Invariant) ?? "-").Append('/')
                .Append(maximum.ToString(Invariant)).Append(':')
                .Append(state.CooldownRemainingMs?.ToString(Invariant) ?? "-").Append('/')
                .Append(state.CooldownDurationMs?.ToString(Invariant) ?? "-");
        }

        if (written == 0)
            builder.Append("none");
    }

    private static string Fixed(float value) => value.ToString("F2", Invariant);
}
