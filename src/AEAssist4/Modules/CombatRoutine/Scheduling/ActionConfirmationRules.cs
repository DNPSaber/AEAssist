using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>动作确认规则：判定宠物指令本地分发直认与舞者/忍者等变体 ActionEffect ID 兼容。</summary>
internal static class ActionConfirmationRules
{
    internal static bool IsRejection(in CombatEvent item) =>
        item.Kind == CombatEventKind.ActionRejected
        || (item.ErrorCode != ErrorCode.None && item.Kind is (CombatEventKind.RequestAccepted or CombatEventKind.ActionEffect));

    /// <summary>返回该动作 ID 是否由宠物/召唤兽实体发出 ActionEffect（客户端分发即确认，无需等玩家名下战果）。</summary>
    public static bool ShouldConfirmOnLocalDispatch(uint actualId) => actualId is
        // 学者（Eos/Seraph 宠物执行）
        16537 or 16538 or 16543 or 16546 or 7437 or 7869
        // 召唤师（巴哈/不死鸟/日神龙技能）
        or 7429 or 16516 or 36998
        // 机工士（车式/后式人偶超档）
        or 7415 or 16502
        // 驯兽师（搭档魔兽招牌技）
        or 47093;

    /// <summary>返回事件 ActionId 是否可视作该 attempt 实际动作 ID 的战果回包。</summary>
    public static bool MatchesActionEffectId(uint attemptActualId, uint eventActionId)
    {
        if (attemptActualId == eventActionId)
            return true;

        return attemptActualId switch
        {
            // 舞者标准舞步结束 -> 单人/双人变体
            16003 => eventActionId is 16003 or 16191 or 16192,
            // 舞者技巧舞步结束 -> 单/双/三/四人变体
            16004 => eventActionId is 16004 or 16193 or 16194 or 16195 or 16196,
            // 忍者结印/忍术及其天地人变体失误时结算为通灵之术·兔（2272）
            2260 or 2265 or 2266 or 2267 or 2268 or 2269 or 2270 or 2271 or 16491 or 16492
                or 18873 or 18874 or 18875 or 18876 or 18877 or 18878 or 18879 or 18880 or 18881
                => eventActionId == 2272,
            _ => false
        };
    }
}
