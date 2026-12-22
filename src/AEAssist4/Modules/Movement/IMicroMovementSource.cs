namespace AEAssist4.Movement;

/// <summary>微观避险移动意图来源；只声明意图，由 <see cref="MovementService"/> 统一仲裁执行。</summary>
public interface IMicroMovementSource
{
    /// <summary>当帧微观移动与面向请求。</summary>
    MicroMovementRequest LatestMicroRequest { get; }
}
