using Dalamud.Game.DutyState;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;

namespace AEAssist4.CombatRoutine.Tests;

// `IDutyState` 的可控测试替身：支持查询当前状态并手动触发开始、灭团、重新开始与完成事件。
public sealed class StubDutyState : IDutyState
{
    public bool IsDutyStarted { get; set; } = true;

    public RowRef<ContentFinderCondition> ContentFinderCondition { get; set; } = default;

    public event IDutyState.DutyStartedDelegate? DutyStarted;

    public event IDutyState.DutyWipedDelegate? DutyWiped;

    public event IDutyState.DutyRecommencedDelegate? DutyRecommenced;

    public event IDutyState.DutyCompletedDelegate? DutyCompleted;

    public void RaiseStarted(IDutyStateEventArgs? args = null)
        => DutyStarted?.Invoke(args ?? new StubDutyEventArgs());

    public void RaiseWiped(IDutyStateEventArgs? args = null)
        => DutyWiped?.Invoke(args ?? new StubDutyEventArgs());

    public void RaiseRecommenced(IDutyStateEventArgs? args = null)
        => DutyRecommenced?.Invoke(args ?? new StubDutyEventArgs());

    public void RaiseCompleted(IDutyStateEventArgs? args = null)
        => DutyCompleted?.Invoke(args ?? new StubDutyEventArgs());
}

// `StubDutyState` 配套的轻量事件参数值对象。
public sealed class StubDutyEventArgs : IDutyStateEventArgs
{
    public RowRef<TerritoryType> TerritoryType { get; init; } = default;

    public RowRef<ContentFinderCondition> ContentFinderCondition { get; init; } = default;

    public uint EventHandlerId { get; init; }
}
