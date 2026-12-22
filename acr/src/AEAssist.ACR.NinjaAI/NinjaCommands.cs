using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Ninja;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>
/// 忍者统一控制面减伤、真北与防击退命名命令。
/// 结印或天地人期间直接执行非忍术能力技会变兔 / 打断天地人，直接拒绝又会让时间轴减伤白给：
/// 先把被延迟的命令记在本实例里（按会话隔离、限时），结印结束后的第一个可提交窗口由 oGCD 求值按原命令语义补发。
/// </summary>
internal sealed class NinjaCommands
{
    public const string CommandFeint = "mit.party.feint";
    public const string CommandShadeShift = "mit.self.shade_shift";
    public const string CommandTrueNorth = "util.true_north";
    public const string CommandAntiKb = "util.anti_kb";

    private const int MaxDeferredCommands = 4;
    private const long DeferredCommandTtlMs = 5_000;
    private readonly DeferredCommand[] _deferred = new DeferredCommand[MaxDeferredCommands];
    private int _deferredCount;
    private ulong _deferredSessionId;

    public static readonly CommandSpec SpecFeint = AcrCommonCommands.MitigationSpec(
        "Request Feint on the current attackable target within the next oGCD weave window.",
        CommandFeint);

    public static readonly CommandSpec SpecShadeShift = AcrCommonCommands.MitigationSpec(
        "Request Shade Shift personal shield within the next oGCD weave window.",
        CommandShadeShift);

    public static readonly CommandSpec SpecTrueNorth = AcrCommonCommands.UtilitySpec(
        "Request True North positional immunity within the next oGCD weave window.",
        CommandTrueNorth);

    public static readonly CommandSpec SpecAntiKb = AcrCommonCommands.UtilitySpec(
        "Request Arm's Length knockback immunity within the next oGCD weave window.",
        CommandAntiKb);

    private readonly record struct DeferredCommand(string Name, long RequestedAtMs);

    public void Reset()
    {
        _deferredCount = 0;
        _deferredSessionId = 0;
    }

    public NamedCommandResult MitPartyFeint(ICombatFrame frame, INamedCommandContext context)
    {
        if (!CanExecuteCommand(frame, FeintLevel))
            return NamedCommandResult.Rejected;
        if (!CanExecuteMudraFree(frame))
            return Defer(frame, CommandFeint);
        Forget(CommandFeint);

        return ExecuteFeint(frame);
    }

    public NamedCommandResult MitSelfShadeShift(ICombatFrame frame, INamedCommandContext context)
    {
        if (!CanExecuteCommand(frame, ShadeShiftLevel))
            return NamedCommandResult.Rejected;
        if (!CanExecuteMudraFree(frame))
            return Defer(frame, CommandShadeShift);
        Forget(CommandShadeShift);

        return ExecuteShadeShift(frame);
    }

    public NamedCommandResult UtilTrueNorth(ICombatFrame frame, INamedCommandContext context)
    {
        if (!CanExecuteCommand(frame, TrueNorthLevel))
            return NamedCommandResult.Rejected;
        if (!CanExecuteMudraFree(frame))
            return Defer(frame, CommandTrueNorth);
        Forget(CommandTrueNorth);

        return ExecuteTrueNorth(frame);
    }

    public NamedCommandResult UtilAntiKb(ICombatFrame frame, INamedCommandContext context)
    {
        if (!CanExecuteCommand(frame, ArmsLengthLevel))
            return NamedCommandResult.Rejected;
        if (!CanExecuteMudraFree(frame))
            return Defer(frame, CommandAntiKb);
        Forget(CommandAntiKb);

        return ExecuteAntiKb(frame);
    }

    /// <summary>
    /// 结印 / 天地人结束后的可提交窗口里补发被延迟的命名命令；返回 true 时调用方按 <paramref name="intent"/> 直接执行。
    /// </summary>
    internal bool TryConsumeDeferred(ICombatFrame frame, out ActionIntent intent, out string matchedRuleId)
    {
        intent = default;
        matchedRuleId = string.Empty;
        if (_deferredCount == 0)
            return false;

        PruneDeferred(frame);
        if (_deferredCount == 0)
            return false;
        if (!frame.ExecutionWindow.CanSubmitOgcd && !frame.ExecutionWindow.CanSubmitIdleOgcd)
            return false;

        // 先把队头弹出来，再走不带队列操作的执行路径：执行过程不会再次 Forget / Defer，避免重复出队。
        var name = _deferred[0].Name;
        for (var i = 1; i < _deferredCount; i++)
            _deferred[i - 1] = _deferred[i];
        _deferredCount--;

        var result = InvokeByName(name, frame);
        if (result.Outcome != NamedCommandOutcome.Execute)
            return false;

        intent = result.Intent;
        matchedRuleId = "nin.ogcd.deferred-command";
        return true;
    }

    private static NamedCommandResult ExecuteFeint(ICombatFrame frame) =>
        MeleeMitigationQuery.TryExecuteFeintCommand(frame, in Feint, FeintRange);

    private NamedCommandResult ExecuteShadeShift(ICombatFrame frame) =>
        SelfOgcd(frame, in ShadeShift, ShadeShiftLevel);

    private static NamedCommandResult ExecuteTrueNorth(ICombatFrame frame) =>
        MeleeMitigationQuery.TryExecuteTrueNorth(frame, in TrueNorth, TrueNorthStatus);

    private NamedCommandResult ExecuteAntiKb(ICombatFrame frame) =>
        SelfOgcd(frame, in ArmsLength, ArmsLengthLevel);

    private NamedCommandResult SelfOgcd(ICombatFrame frame, in ActionCatalogEntry action, byte requiredLevel) =>
        AcrCommonCommands.ExecuteSelfOgcd(frame, in action, JobId.Ninja, requiredLevel, MaxLevel);

    private static bool CanExecuteMudraFree(ICombatFrame frame) => !NinjaPolicy.IsMudraOrTcjLocked(frame);

    private static bool CanExecuteCommand(ICombatFrame frame, byte requiredLevel) =>
        NinjaPolicy.TryLevel(frame, out var level)
        && level >= requiredLevel;

    private NamedCommandResult Defer(ICombatFrame frame, string name)
    {
        var sessionId = frame.Header.RuntimeSessionId;
        if (sessionId != _deferredSessionId)
        {
            _deferredSessionId = sessionId;
            _deferredCount = 0;
        }

        var nowMs = frame.Header.SampledAtMs;
        for (var i = 0; i < _deferredCount; i++)
        {
            if (string.Equals(_deferred[i].Name, name, StringComparison.Ordinal))
            {
                _deferred[i] = new(name, nowMs);
                return NamedCommandResult.Completed;
            }
        }

        if (_deferredCount >= MaxDeferredCommands)
        {
            Array.Copy(_deferred, 1, _deferred, 0, MaxDeferredCommands - 1);
            _deferredCount = MaxDeferredCommands - 1;
        }

        _deferred[_deferredCount++] = new(name, nowMs);
        return NamedCommandResult.Completed;
    }

    private void PruneDeferred(ICombatFrame frame)
    {
        var sessionId = frame.Header.RuntimeSessionId;
        if (sessionId != _deferredSessionId)
        {
            _deferredSessionId = sessionId;
            _deferredCount = 0;
            return;
        }

        var nowMs = frame.Header.SampledAtMs;
        var write = 0;
        for (var read = 0; read < _deferredCount; read++)
        {
            if (nowMs - _deferred[read].RequestedAtMs > DeferredCommandTtlMs)
                continue;
            _deferred[write++] = _deferred[read];
        }
        _deferredCount = write;
    }

    private void Forget(string name)
    {
        for (var i = 0; i < _deferredCount; i++)
        {
            if (!string.Equals(_deferred[i].Name, name, StringComparison.Ordinal))
                continue;
            for (var j = i + 1; j < _deferredCount; j++)
                _deferred[j - 1] = _deferred[j];
            _deferredCount--;
            return;
        }
    }

    private NamedCommandResult InvokeByName(string name, ICombatFrame frame) => name switch
    {
        CommandFeint => ExecuteFeint(frame),
        CommandShadeShift => ExecuteShadeShift(frame),
        CommandTrueNorth => ExecuteTrueNorth(frame),
        CommandAntiKb => ExecuteAntiKb(frame),
        _ => NamedCommandResult.Rejected
    };
}
