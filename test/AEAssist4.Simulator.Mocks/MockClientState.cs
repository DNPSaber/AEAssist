using AEAssist4.Simulation;
using Dalamud.Game;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// IClientState 的模拟实现：真实 `MemApiClient` 读的那两项（登录态、区域）由世界供给。
//
// 登录态与地图不能写死（`true` / 128）：写死就是又一份"环境说它在地图 128"而世界说它在区域 1 的分叉，
// 所以这两项都读世界。其余成员（PvP、GPose、实例号）与战斗无关，报固定值。
public class MockClientState(SimulatedCombatWorld world) : IClientState
{
    public bool IsLoggedIn => world.IsLoggedIn;
    public uint TerritoryType => world.TerritoryId;
    // `MapId` 与区域 id 是两个不同的 id（一个区域里有若干张地图）。世界只有区域，没有地图，
    // 所以如实报 0（"没有这条事实"），不拿区域 id 顶替——那是编一个看起来对的值。
    // 今天没有消费者；谁要用地就得先给世界加一个地图字段。
    public uint MapId => 0;
    public uint Instance => 0;
    public bool IsGPosing => false;
    public bool IsPvP => false;
    public bool IsPvPExcludingDen => false;
    public ClientLanguage ClientLanguage => ClientLanguage.English;

    public event Action<Lumina.Excel.Sheets.ContentFinderCondition>? CfPop;
    public event IClientState.ClassJobChangeDelegate? ClassJobChanged;
    public event Action? EnterPvP;
    public event Action<uint>? InstanceChanged;
    public event Action? LeavePvP;
    public event IClientState.LevelChangeDelegate? LevelChanged;
    public event Action? Login;
    public event IClientState.LogoutDelegate? Logout;
    public event Action<uint>? MapIdChanged;
    public event Action<uint>? TerritoryChanged;
    public event Action<Dalamud.Game.ClientState.ZoneInitEventArgs>? ZoneInit;

    public bool IsClientIdle() => true;
    public bool IsClientIdle(out ConditionFlag blockingFlag) { blockingFlag = default; return true; }

    /// <summary>触发模拟登录事件（供测试验证角色身份切换）。</summary>
    public void RaiseLogin() => Login?.Invoke();

    /// <summary>触发模拟登出事件（供测试验证登出清理与隔离）。</summary>
    public void RaiseLogout(int type = 0, int code = 0) => Logout?.Invoke(type, code);
}
