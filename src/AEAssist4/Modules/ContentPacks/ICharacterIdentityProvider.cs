namespace AEAssist4.ContentPacks;

/// <summary>
/// 当前登录角色身份提供器：按 64 位 <c>ContentId</c> 唯一标识角色（绝不使用角色名），
/// 供内容包按角色隔离授权与快照切换使用。未登录或无效时 <see cref="CurrentContentId"/> 为 <c>0</c>。
/// </summary>
public interface ICharacterIdentityProvider
{
    /// <summary>当前登录角色的 64 位 ContentId；未登录或尚未就绪时为 <c>0</c>。</summary>
    ulong CurrentContentId { get; }

    /// <summary>当前是否处于已登录状态且具备有效 ContentId。</summary>
    bool IsLoggedIn { get; }

    /// <summary>角色身份变化事件（参数：旧 ContentId，新 ContentId；登出时新值为 <c>0</c>）。</summary>
    event Action<ulong, ulong>? CharacterChanged;
}
