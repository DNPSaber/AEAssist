using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine;

// 目标准入的限流日志：被拒的意图每帧都会有，不能每帧打一条；"来源不支持敌对列表"只报一次。
public sealed class TargetSelectionLog
{
    // 准入拒绝的日志门控。键取结论枚举的底层值：枚举不进 key，避免每帧 ToString 装箱（同 CombatRoutineService 的口径）。
    private LogChangeGate _admissionGate;
    // "来源不支持敌对列表"只报一次：它不是错误，是"这个来源没有这张表"，重复报会淹没真正的拒绝。
    private bool _enemyListUnavailable;
    private string? _enemyListUnavailableFightId;

    /// <summary>报一次准入拒绝；同一结论 2 秒内只出一条，并带上被折叠掉的条数。</summary>
    public void Reject(long nowMs, in ActionIntent intent, ulong objectId, TargetAdmission admission, TargetSelectionPhase phase)
    {
        if (!_admissionGate.ShouldLog((int)admission, nowMs, 2_000, out var suppressed))
            return;
        CoreLogger.Warning($"ACR target admission rejected: code={admission} phase={phase} action={intent.ActionKey.Value} source={intent.Source} target={objectId} suppressed={suppressed}");
        if (CombatLog.IsActive)
        {
            CombatLog.Warning(
                CombatLogCategory.Target,
                "target.reject",
                nameof(TargetSelectionLog),
                null,
                CombatLog.Field("code", AdmissionName(admission)),
                CombatLog.Field("phase", phase == TargetSelectionPhase.Countdown ? "Countdown" : "Default"),
                CombatLog.Field("action", intent.ActionKey.Value),
                CombatLog.Field("source", intent.Source),
                CombatLog.Field("targetId", objectId),
                CombatLog.Field("suppressed", suppressed));
        }
    }

    /// <summary>敌对列表来源不支持时报一次。此时列表规则不生效，退化为"当前目标 ∪ 可选中+存活+敌对实体"。</summary>
    public void ObserveEnemyList(in EnemyListSnapshot enemyList)
    {
        if (enemyList.IsAvailable)
            return;

        if (!_enemyListUnavailable)
        {
            _enemyListUnavailable = true;
            CoreLogger.Warning("ACR enemy list unavailable: frame source does not report it, enemy-list target filtering is not applied");
        }

        if (CombatLog.IsActive)
        {
            var fightId = CombatLog.Current?.ActiveFightId;
            if (!string.Equals(_enemyListUnavailableFightId, fightId, StringComparison.Ordinal))
            {
                _enemyListUnavailableFightId = fightId;
                CombatLog.Warning(
                    CombatLogCategory.Target,
                    "target.enemy_list_unavailable",
                    nameof(TargetSelectionLog),
                    "enemy-list target filtering is not applied");
            }
        }
    }

    /// <summary>会话边界清门控（换 rotation 时调用）。</summary>
    public void Reset()
    {
        _admissionGate.Reset();
        _enemyListUnavailable = false;
        _enemyListUnavailableFightId = null;
    }

    private static string AdmissionName(TargetAdmission admission) => admission switch
    {
        TargetAdmission.Missing => "Missing",
        TargetAdmission.Dead => "Dead",
        TargetAdmission.NotTargetable => "NotTargetable",
        TargetAdmission.Blocked => "Blocked",
        TargetAdmission.NotCurrentTarget => "NotCurrentTarget",
        TargetAdmission.NotHostile => "NotHostile",
        TargetAdmission.NotListed => "NotListed",
        _ => "Unknown",
    };
}
