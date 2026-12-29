using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using Dalamud.Plugin.Services;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 基于 <see cref="IClientState"/> 与 <see cref="IPlayerState"/> 的角色身份同步服务：
/// 订阅 Login/Logout 并通过低优先级 <see cref="IFrameworkUpdate"/> 零分配轮询 <c>ContentId</c>，
/// 在切换角色、登录或登出时触发 <see cref="CharacterChanged"/>。
/// </summary>
[Service]
public sealed class CharacterIdentityService : ICharacterIdentityProvider, IFrameworkUpdate, IDisposable
{
    private readonly IClientState _clientState;
    private readonly IPlayerState _playerState;
    private ulong _currentContentId;
    private bool _disposed;

    /// <summary>构造角色身份同步服务。</summary>
    public CharacterIdentityService(IClientState clientState, IPlayerState playerState)
    {
        _clientState = clientState ?? throw new ArgumentNullException(nameof(clientState));
        _playerState = playerState ?? throw new ArgumentNullException(nameof(playerState));
        _currentContentId = ReadLiveContentId();
        _clientState.Login += OnLogin;
        _clientState.Logout += OnLogout;
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.ContentPackCharacterSync;

    /// <inheritdoc />
    public ulong CurrentContentId => _currentContentId;

    /// <inheritdoc />
    public bool IsLoggedIn => _currentContentId != 0UL;

    /// <inheritdoc />
    public event Action<ulong, ulong>? CharacterChanged;

    /// <inheritdoc />
    public void OnFrameworkUpdate()
    {
        if (_disposed)
            return;

        SyncContentId(ReadLiveContentId());
    }

    /// <summary>立即同步当前角色身份（供测试与登录事件即时触发）。</summary>
    public void SyncNow()
    {
        if (_disposed)
            return;

        SyncContentId(ReadLiveContentId());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _clientState.Login -= OnLogin;
        _clientState.Logout -= OnLogout;
    }

    private ulong ReadLiveContentId()
        => _clientState.IsLoggedIn ? _playerState.ContentId : 0UL;

    private void OnLogin() => SyncNow();

    private void OnLogout(int type, int code)
    {
        if (_disposed)
            return;

        SyncContentId(0UL);
    }

    private void SyncContentId(ulong nextContentId)
    {
        var previous = _currentContentId;
        if (previous == nextContentId)
            return;

        _currentContentId = nextContentId;
        CharacterChanged?.Invoke(previous, nextContentId);
    }
}
