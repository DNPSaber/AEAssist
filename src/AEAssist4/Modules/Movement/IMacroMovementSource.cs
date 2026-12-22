namespace AEAssist4.Movement;

/// <summary>宏观寻路移动意图来源；只声明意图，由 <see cref="MovementService"/> 统一仲裁执行。</summary>
public interface IMacroMovementSource
{
    /// <summary>当帧宏观移动请求。</summary>
    MacroMovementRequest LatestMacroRequest { get; }
}
