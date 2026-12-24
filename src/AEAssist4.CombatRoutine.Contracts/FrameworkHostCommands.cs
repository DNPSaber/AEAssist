namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>框架提供的宿主共通命名命令（如冲刺、爆发药），供时间轴脚本、能力清单与 L3 校验共享白名单。</summary>
public static class FrameworkHostCommands
{
    /// <summary>触发宿主共通冲刺动作（带冷却校验）。</summary>
    public const string Sprint = "host.sprint";

    /// <summary>触发宿主共通爆发药动作（按玩家配置解析药水，带持有与冷却校验）。</summary>
    public const string Potion = "host.potion";

    /// <summary>在持续时间内让本地玩家背对当前目标（只写朝向，不提交动作）。</summary>
    public const string FaceAway = "host.face.away";

    /// <summary>背对命令的持续时间参数名（毫秒）。</summary>
    public const string FaceAwayDurationArgument = "durationMs";

    /// <summary>背对命令缺省持续时间（毫秒）。</summary>
    public const long FaceAwayDefaultDurationMs = 2000;

    /// <summary>背对命令单次持续时间上限（毫秒）；超出时的截断由宿主租约控制层处理。</summary>
    public const long FaceAwayMaxDurationMs = 30000;

    /// <summary>全部框架共通命名命令的稳定只读列表。</summary>
    public static IReadOnlyList<string> All { get; } = [Sprint, Potion, FaceAway];

    /// <summary>判断给定命令名是否属于框架共通命名命令。</summary>
    public static bool IsCommand(string name) => name is Sprint or Potion or FaceAway;

    /// <summary>判断该宿主命令是否会产生可在执行历史中确认的动作尝试（背对只写朝向，不产生动作）。</summary>
    public static bool ProducesActionAttempt(string name) => name is Sprint or Potion;

    /// <summary>判断参数名是否为背对命令支持的持续时间参数。</summary>
    public static bool IsFaceAwayArgument(string name) =>
        string.Equals(name, FaceAwayDurationArgument, StringComparison.Ordinal);

    /// <summary>判断时间轴值种类能否作为毫秒持续时间。</summary>
    public static bool IsDurationKind(TimelineValueKind kind) =>
        kind is TimelineValueKind.Int64 or TimelineValueKind.DurationMs;

    /// <summary>
    /// 解析背对命令参数：只接受唯一的 <c>durationMs</c>（非负的 Int64/DurationMs）；无参数时使用缺省值。
    /// 未知参数、值类型错误或负值返回 false。
    /// </summary>
    public static bool TryResolveFaceAwayDuration(IReadOnlyDictionary<string, TimelineValue>? arguments, out long durationMs)
    {
        durationMs = FaceAwayDefaultDurationMs;
        if (arguments is null)
            return true;

        foreach (var key in arguments.Keys)
        {
            if (!IsFaceAwayArgument(key))
                return false;
        }

        if (!arguments.TryGetValue(FaceAwayDurationArgument, out var raw))
            return true;
        if (!IsDurationKind(raw.Kind) || !raw.TryAsInt64(out var value) || value < 0)
            return false;

        durationMs = value;
        return true;
    }

    /// <summary>返回指定框架共通命名命令的契约规格；未知命令返回 null。</summary>
    public static CommandSpec? TryGetSpec(string name) => name switch
    {
        Sprint => new CommandSpec(
            Summary: "Trigger host Sprint action when off cooldown.",
            Category: "host"),
        Potion => new CommandSpec(
            Summary: "Trigger host configured Potion action when owned and off cooldown.",
            Category: "host"),
        FaceAway => new CommandSpec(
            Summary: "Face the local player away from the current target for a duration without submitting an action.",
            Category: "host",
            Parameters:
            [
                new CommandParameterSpec(
                    Name: FaceAwayDurationArgument,
                    Kind: TimelineValueKind.DurationMs,
                    Required: false,
                    DefaultValue: TimelineValue.FromDurationMs(FaceAwayDefaultDurationMs),
                    Description: "Face-away duration in milliseconds; 0 stops immediately. Overlapping calls only extend the lease.")
            ]),
        _ => null,
    };
}
