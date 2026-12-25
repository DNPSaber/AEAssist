using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.TargetSelector;

// 按客户端状态表的说明文本推断玩家当前无法造成伤害的目标，交给目标选择器统一排除。
[Service]
internal sealed class StatusDamageGate
{
    private readonly StatusDamageRuleSet? _rules;

    // 状态表在插件启动时读取一次：全表文本解析约几十毫秒，不放到首次战斗帧里做。
    public StatusDamageGate(IMemApiData data)
    {
        var texts = data.GetStatusTexts();
        if (texts.Count > 0)
            _rules = StatusDamageRuleSet.Parse(texts, data.GetBnpcName);
    }

    /// <summary>把当前帧中玩家无法造成伤害的目标 ObjectId 加入 blockedTargets；无可用状态文本时不干预。</summary>
    public void CollectBlockedTargets(in CombatFrame frame, HashSet<ulong> blockedTargets) =>
        _rules?.CollectBlockedTargets(frame, blockedTargets);

    /// <summary>收集当前帧中玩家无法造成伤害的目标，以及玩家满足其状态要求的优先目标；无可用状态文本时不干预。</summary>
    public void CollectTargetGates(in CombatFrame frame, HashSet<ulong> blockedTargets, HashSet<ulong> preferredTargets) =>
        _rules?.CollectTargetGates(frame, blockedTargets, preferredTargets);
}
