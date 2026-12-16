using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>通道引导技能保护守卫：引导状态激活期间阻止常规队列误打断（零堆分配）。</summary>
public static class ChannelGuard
{
    /// <summary>骑士「武装戍卫」引导状态。</summary>
    public const uint PaladinPassageOfArmsStatus = 1175u;

    /// <summary>占星术士「命运之轮」引导状态。</summary>
    public const uint AstrologianCollectiveUnconsciousStatus = 848u;

    /// <summary>武士「默想」引导状态。</summary>
    public const uint SamuraiMeditateStatus = 1231u;

    /// <summary>机工士「火焰喷射器」引导状态。</summary>
    public const uint MachinistFlamethrowerStatus = 1205u;

    /// <summary>舞者「即兴表演」引导状态。</summary>
    public const uint DancerImprovisationStatus = 1827u;
    /// <summary>检查本地玩家当前是否处于指定的通道引导状态。</summary>
    public static bool IsChanneling(ICombatFrame frame, uint channelStatusId) =>
        frame.Player.ObjectId != 0
        && FrameQuery.Status(frame, frame.Player.ObjectId, channelStatusId) is { RemainingMs: null or > 0 };

    /// <summary>检查本地玩家当前是否处于任意一个指定的通道引导状态。</summary>
    public static bool IsChannelingAny(ICombatFrame frame, ReadOnlySpan<uint> channelStatusIds)
    {
        var playerId = frame.Player.ObjectId;
        if (playerId == 0)
            return false;

        for (var i = 0; i < channelStatusIds.Length; i++)
        {
            if (FrameQuery.Status(frame, playerId, channelStatusIds[i]) is { RemainingMs: null or > 0 })
                return true;
        }

        return false;
    }

    /// <summary>检查本地玩家当前是否处于指定引导状态，或刚提交引导技能且状态尚未在客户端落地（默认 1200ms 防抖窗）。</summary>
    public static bool IsChannelingOrStarting(
        ICombatFrame frame,
        uint channelStatusId,
        ActionCatalogKey triggerKey,
        long startGraceMs = 1_200) =>
        IsChanneling(frame, channelStatusId)
        || PendingEffectQuery.IsActionOnDebounce(frame, triggerKey, startGraceMs);

    /// <summary>若玩家处于指定引导状态，返回 <see cref="ResolverResult.StopLane"/> 阻断后续出招，否则返回 null。</summary>
    public static ResolverResult? HoldIfChanneling(ICombatFrame frame, uint channelStatusId) =>
        IsChanneling(frame, channelStatusId) ? ResolverResult.StopLane : null;

    /// <summary>若玩家处于指定引导状态或刚提交引导技能尚未落地，返回 <see cref="ResolverResult.StopLane"/> 阻断后续出招，否则返回 null。</summary>
    public static ResolverResult? HoldIfChannelingOrStarting(
        ICombatFrame frame,
        uint channelStatusId,
        ActionCatalogKey triggerKey,
        long startGraceMs = 1_200) =>
        IsChannelingOrStarting(frame, channelStatusId, triggerKey, startGraceMs) ? ResolverResult.StopLane : null;

    /// <summary>若玩家处于任意指定引导状态，返回 <see cref="ResolverResult.StopLane"/> 阻断后续出招，否则返回 null。</summary>
    public static ResolverResult? HoldIfChannelingAny(ICombatFrame frame, ReadOnlySpan<uint> channelStatusIds) =>
        IsChannelingAny(frame, channelStatusIds) ? ResolverResult.StopLane : null;
}
