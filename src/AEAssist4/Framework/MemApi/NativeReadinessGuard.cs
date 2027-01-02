using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.MemApi;

/// <summary>原生游戏状态就绪门禁：统一判定切图读图态与本地角色可读写前提。</summary>
internal static class NativeReadinessGuard
{
    /// <summary>判定当前是否处于跨区切换或读图态（同时覆盖 <see cref="ConditionFlag.BetweenAreas"/> 与 <see cref="ConditionFlag.BetweenAreas51"/>）。</summary>
    public static bool IsBetweenAreas(ICondition condition) =>
        condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51];

    /// <summary>判定当前是否已登录、本地角色存在且不在跨区读图态。</summary>
    public static bool IsPlayerReady(IClientState clientState, IObjectTable objectTable, ICondition condition) =>
        clientState.IsLoggedIn && objectTable.LocalPlayer is not null && !IsBetweenAreas(condition);
}
