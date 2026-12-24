using System.Runtime.InteropServices;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Services;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.Log;

/// <summary>定时同步当前登录角色名与真实小队成员名到 <see cref="LogSanitizer"/>（排除剧情辅助/亲信 NPC）。</summary>
[Service]
internal sealed class LogSanitizerTracker : IFrameworkUpdate, IDisposable
{
    private const long SyncIntervalMs = 1_000L;

    private readonly IClientState _clientState;
    private readonly IPlayerState _playerState;
    private readonly IObjectTable _objectTable;
    private readonly IPartyList _partyList;
    private readonly IClock _clock;
    private readonly List<string> _partyScratch = new(8);
    private readonly List<string> _lastPartyNames = new(8);

    private string? _lastLocalName;
    private long _nextSyncMs = long.MinValue;
    private bool _hasSyncedOnce;
    private bool _disposed;

    public LogSanitizerTracker(
        IClientState clientState,
        IPlayerState playerState,
        IObjectTable objectTable,
        IPartyList partyList,
        IClock clock)
    {
        _clientState = clientState;
        _playerState = playerState;
        _objectTable = objectTable;
        _partyList = partyList;
        _clock = clock;
    }

    public int Priority => UpdatePriorities.LogSanitizerSync;

    public void OnFrameworkUpdate()
    {
        if (_disposed)
            return;

        var nowMs = _clock.ElapsedMs;
        if (nowMs < _nextSyncMs)
            return;
        _nextSyncMs = nowMs + SyncIntervalMs;

        // 登出后保留最后一份名单，确保登出/关闭日志期间仍可脱敏。
        if (!_clientState.IsLoggedIn)
            return;

        var localName = !string.IsNullOrWhiteSpace(_playerState.CharacterName)
            ? _playerState.CharacterName.Trim()
            : _objectTable.LocalPlayer?.Name.TextValue?.Trim();
        if (string.IsNullOrEmpty(localName))
            localName = null;

        _partyScratch.Clear();
        var partyLength = _partyList.Length;
        for (var i = 0; i < partyLength; i++)
        {
            var member = _partyList[i];
            // 仅采集真实玩家（ContentId != 0），避免把剧情辅助器/亲信 NPC 名当做隐私词脱敏。
            if (member is null || member.ContentId == 0)
                continue;

            var memberName = member.Name.TextValue?.Trim();
            if (string.IsNullOrEmpty(memberName))
                continue;
            if (localName is not null && string.Equals(memberName, localName, StringComparison.OrdinalIgnoreCase))
                continue;

            _partyScratch.Add(memberName);
        }

        if (_hasSyncedOnce && !HasNamesChanged(localName, _partyScratch))
            return;

        _hasSyncedOnce = true;
        _lastLocalName = localName;
        _lastPartyNames.Clear();
        _lastPartyNames.AddRange(_partyScratch);

        LogSanitizer.UpdateRuntimeNames(localName, CollectionsMarshal.AsSpan(_partyScratch));
    }

    public void Dispose() => _disposed = true;

    private bool HasNamesChanged(string? localName, List<string> partyNames)
    {
        if (!string.Equals(_lastLocalName, localName, StringComparison.OrdinalIgnoreCase))
            return true;

        if (_lastPartyNames.Count != partyNames.Count)
            return true;

        for (var i = 0; i < partyNames.Count; i++)
        {
            if (!string.Equals(_lastPartyNames[i], partyNames[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
