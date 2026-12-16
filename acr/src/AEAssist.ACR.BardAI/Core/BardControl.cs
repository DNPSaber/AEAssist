using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>DoT 维护模式：默认随开关、双目标（常规）、仅主目标、或关闭。</summary>
public enum BardDotMode : byte
{
    /// <summary>跟随用户设置开关。</summary>
    Default = 0,
    /// <summary>主目标与第二焦点目标双线维持。</summary>
    Normal = 1,
    /// <summary>仅维持主目标 DoT。</summary>
    Single = 2,
    /// <summary>暂停全部 DoT 施加与续期。</summary>
    Off = 3,
}

/// <summary>
/// 诗人手动控制状态：设置开关（维持 DoT、自动爆发药、自动减伤、留绝峰、禁用技能名单）、
/// 热键/命令覆盖（停爆发 / 停 DoT / DoT 模式 / 切歌 / 手动药水）以及时间轴防御请求窗口。
/// 全部使用帧单调时间基准并内置时间倒退清理。
/// </summary>
public sealed class BardControl
{
    private bool _burstDisabled;
    private bool _dotDisabled;
    private bool _lastSettingsDotDisabled;
    private ulong _bannedMask;
    private ulong _lastSettingsBannedMask;
    private ulong _ignoredBannedMask;

    private bool _autoPotionEnabled = true;
    private bool _autoMitigationEnabled = true;
    private bool _holdApexSetting;
    private bool _lastSettingsHoldApex;
    private bool? _holdApexOverride;
    private BardDotMode _dotModeOverride = BardDotMode.Default;

    private long _burstSuppressUntilMs = long.MinValue;
    private long _dotSuppressUntilMs = long.MinValue;
    private long _lastAdvanceMs = long.MinValue;

    private BardAction _requestedDefensive;
    private long _requestedDefensiveUntilMs = long.MinValue;

    private long _requestedPotionUntilMs = long.MinValue;
    private BardSong _requestedSongCutTarget = BardSong.None;
    private BardSong _songCutInitialSong = BardSong.None;
    private long _requestedSongCutUntilMs = long.MinValue;

    /// <summary>爆发是否被设置或本地定时抑制关闭。</summary>
    public bool BurstBlocked => _burstDisabled || IsSuppressed(_burstSuppressUntilMs, _lastAdvanceMs);

    /// <summary>当前生效的 DoT 维护模式（综合限时抑制、命令覆盖与设置开关）。</summary>
    public BardDotMode EffectiveDotMode => ResolveDotModeAt(_lastAdvanceMs);

    /// <summary>DoT 维持是否被设置、命令或定时抑制关闭。</summary>
    public bool DotBlocked => EffectiveDotMode == BardDotMode.Off;

    /// <summary>第二目标 DoT 维持是否被关闭（仅主目标模式或全关模式）。</summary>
    public bool SecondaryDotBlocked => EffectiveDotMode != BardDotMode.Normal;

    /// <summary>是否允许自动饮用爆发药。</summary>
    public bool AutoPotionEnabled => _autoPotionEnabled;

    /// <summary>是否允许自动团减回调。</summary>
    public bool AutoMitigationEnabled => _autoMitigationEnabled;

    /// <summary>是否暂缓施放绝峰箭（命令覆盖优先于设置开关）。</summary>
    public bool HoldApex => _holdApexOverride ?? _holdApexSetting;

    /// <summary>禁用技能位图（按 <see cref="BardAction"/> 枚举值索引）。</summary>
    public ulong BannedActions => _bannedMask;

    /// <summary>同步控制面板设置（关闭爆发、关闭 DoT、禁用技能位图、自动爆发药、自动减伤与留绝峰）。</summary>
    public void ApplySettings(
        bool burstDisabled,
        bool dotDisabled,
        ulong bannedMask,
        bool autoPotionEnabled = true,
        bool autoMitigationEnabled = true,
        bool holdApex = false)
    {
        _burstDisabled = burstDisabled;

        if (dotDisabled != _lastSettingsDotDisabled)
        {
            _lastSettingsDotDisabled = dotDisabled;
            _dotModeOverride = BardDotMode.Default;
        }
        _dotDisabled = dotDisabled;

        if (bannedMask != _lastSettingsBannedMask)
        {
            _lastSettingsBannedMask = bannedMask;
            _ignoredBannedMask = 0;
        }
        _bannedMask = bannedMask & ~_ignoredBannedMask;

        _autoPotionEnabled = autoPotionEnabled;
        _autoMitigationEnabled = autoMitigationEnabled;

        if (holdApex != _lastSettingsHoldApex)
        {
            _lastSettingsHoldApex = holdApex;
            _holdApexOverride = null;
        }
        _holdApexSetting = holdApex;
    }

    /// <summary>同步设置快照与禁用掩码至控制面。</summary>
    internal void ApplySettings(bool burstDisabled, in BardSettingsSnapshot settings, ulong bannedMask) =>
        ApplySettings(
            burstDisabled,
            !settings.DotEnabled,
            bannedMask,
            settings.AutoPotion,
            settings.AutoMitigation,
            settings.HoldApex);

    /// <summary>推进帧时刻并在时间倒退时作废历史定时抑制与未过期请求。</summary>
    public void Advance(long nowMs)
    {
        if (nowMs == _lastAdvanceMs)
            return;

        if (_lastAdvanceMs != long.MinValue && nowMs < _lastAdvanceMs)
        {
            ClearTimedSuppression();
            _requestedDefensiveUntilMs = long.MinValue;
            _requestedPotionUntilMs = long.MinValue;
            _requestedSongCutUntilMs = long.MinValue;
        }

        _lastAdvanceMs = nowMs;
    }

    /// <summary>限时关闭爆发 <paramref name="durationMs"/> 毫秒；重复触发取更晚的解禁时刻。</summary>
    public void SuppressBurst(long durationMs, long nowMs) =>
        Suppress(ref _burstSuppressUntilMs, durationMs, nowMs);

    /// <summary>限时关闭 DoT 维持 <paramref name="durationMs"/> 毫秒；重复触发取更晚的解禁时刻。</summary>
    public void SuppressDot(long durationMs, long nowMs) =>
        Suppress(ref _dotSuppressUntilMs, durationMs, nowMs);

    /// <summary>设置命令层 DoT 维护模式覆盖。</summary>
    public void SetDotMode(BardDotMode mode) => _dotModeOverride = mode;

    /// <summary>设置命令层留绝峰开关覆盖（传入 null 恢复跟随设置）。</summary>
    public void SetHoldApexOverride(bool? hold) => _holdApexOverride = hold;

    /// <summary>清空定时抑制（保留设置开关与禁用名单）。</summary>
    public void ClearTimedSuppression()
    {
        _burstSuppressUntilMs = long.MinValue;
        _dotSuppressUntilMs = long.MinValue;
    }

    /// <summary>团灭脱战或会话重置时清理单轮战斗内的限时抑制、命令覆盖与挂起请求（保留用户面板设置）。</summary>
    public void ResetPull()
    {
        ClearTimedSuppression();
        _dotModeOverride = BardDotMode.Default;
        _holdApexOverride = null;
        _ignoredBannedMask = 0;
        _bannedMask = _lastSettingsBannedMask;
        ClearDefensiveRequest();
        ClearPotionRequest();
        ClearSongCutRequest();
    }

    /// <summary>恢复默认控制状态：恢复 DoT 模式、清空限时抑制、清空命令覆盖与当前禁用掩码。</summary>
    public void RestoreDefaults()
    {
        ClearTimedSuppression();
        _dotModeOverride = BardDotMode.Default;
        _holdApexOverride = null;
        _ignoredBannedMask = _lastSettingsBannedMask;
        _bannedMask = 0;
        ClearDefensiveRequest();
        ClearPotionRequest();
        ClearSongCutRequest();
    }

    /// <summary>记录时间轴下发的防御技能请求与有效期。</summary>
    public void RequestDefensive(BardAction action, long durationMs, long nowMs)
    {
        if (durationMs <= 0)
            return;

        var until = nowMs + durationMs;
        if (_requestedDefensive == action && _requestedDefensiveUntilMs >= until)
            return;

        _requestedDefensive = action;
        _requestedDefensiveUntilMs = until;
    }

    /// <summary>查看当前是否存在有效期内的时间轴防御请求（过期时顺带清理时间戳）。</summary>
    public bool TryPeekRequestedDefensive(long nowMs, out BardAction action)
    {
        if (_requestedDefensiveUntilMs != long.MinValue)
        {
            if (_requestedDefensiveUntilMs > nowMs)
            {
                action = _requestedDefensive;
                return true;
            }

            _requestedDefensiveUntilMs = long.MinValue;
        }

        action = default;
        return false;
    }

    /// <summary>认领并清除当前有效期内的时间轴防御请求。</summary>
    public bool TryTakeRequestedDefensive(long nowMs, out BardAction action)
    {
        if (TryPeekRequestedDefensive(nowMs, out action))
        {
            _requestedDefensiveUntilMs = long.MinValue;
            return true;
        }

        return false;
    }

    /// <summary>清除当前挂起的防御请求（如在命令测试或已提交后清理）。</summary>
    public void ClearDefensiveRequest() => _requestedDefensiveUntilMs = long.MinValue;

    /// <summary>记录手动或时间轴触发的爆发药请求窗口。</summary>
    public void RequestPotion(long durationMs, long nowMs) =>
        Suppress(ref _requestedPotionUntilMs, durationMs, nowMs);

    /// <summary>检查当前是否存在有效期内的手动爆发药请求。</summary>
    public bool HasRequestedPotion(long nowMs) =>
        _requestedPotionUntilMs != long.MinValue && _requestedPotionUntilMs > nowMs;

    /// <summary>清除手动爆发药请求。</summary>
    public void ClearPotionRequest() => _requestedPotionUntilMs = long.MinValue;

    /// <summary>记录切歌请求（<paramref name="targetSong"/> 为 <see cref="BardSong.None"/> 表示切向周期下一首）。</summary>
    public void RequestSongCut(BardSong targetSong, BardSong currentSong, long durationMs, long nowMs)
    {
        if (durationMs <= 0)
            return;

        _requestedSongCutTarget = targetSong;
        _songCutInitialSong = currentSong;
        _requestedSongCutUntilMs = nowMs + durationMs;
    }

    /// <summary>解析当前有效期内的切歌目标战歌；若无请求或当前已处于目标战歌则返回 false。</summary>
    public bool TryResolveRequestedSongCut(long nowMs, BardSong activeSong, BardSong lastNonEmptySong, out BardSong targetSong)
    {
        if (_requestedSongCutUntilMs == long.MinValue || _requestedSongCutUntilMs <= nowMs)
        {
            targetSong = BardSong.None;
            return false;
        }

        targetSong = _requestedSongCutTarget != BardSong.None
            ? _requestedSongCutTarget
            : NextSongInCycle(activeSong != BardSong.None ? activeSong : lastNonEmptySong);

        if (activeSong == targetSong)
        {
            targetSong = BardSong.None;
            return false;
        }

        return true;
    }

    /// <summary>当当前战歌已切换至目标战歌时清除挂起的切歌请求。</summary>
    public void ClearSongCutIfSatisfied(BardSong activeSong)
    {
        if (_requestedSongCutUntilMs == long.MinValue)
            return;

        if (_requestedSongCutTarget != BardSong.None)
        {
            if (activeSong == _requestedSongCutTarget)
                ClearSongCutRequest();
            return;
        }

        if (activeSong != BardSong.None && activeSong != _songCutInitialSong)
            ClearSongCutRequest();
    }

    /// <summary>清除挂起的切歌请求。</summary>
    public void ClearSongCutRequest() => _requestedSongCutUntilMs = long.MinValue;

    /// <summary>检查指定动作在当前帧是否被手动禁用名单、爆发开关或 DoT 开关屏蔽。</summary>
    public bool IsBlocked(BardAction action, long nowMs, bool frameBurstDisabled) =>
        IsBlockedBy(
            action,
            frameBurstDisabled || _burstDisabled || IsSuppressed(_burstSuppressUntilMs, nowMs),
            ResolveDotModeAt(nowMs) == BardDotMode.Off,
            _bannedMask);

    /// <summary>使用最近推进时刻检查指定动作是否被屏蔽。</summary>
    public bool IsBlocked(BardAction action) =>
        IsBlockedBy(action, BurstBlocked, DotBlocked, _bannedMask);

    /// <summary>纯判定：按给定的爆发/DoT 开关与禁用位图判断动作是否受限（保底填充爆发射击永不禁）。</summary>
    public static bool IsBlockedBy(BardAction action, bool burstBlocked, bool dotBlocked, ulong bannedMask)
    {
        if (action != BardAction.BurstShot && (bannedMask & (1UL << (int)action)) != 0)
            return true;

        ref readonly var def = ref BardActions.Of(action);
        if (burstBlocked && (def.Tags & (BardActionTag.BurstBuff | BardActionTag.BurstCooldown)) != 0)
            return true;
        if (dotBlocked && (def.Tags & (BardActionTag.Dot | BardActionTag.DotRefresh)) != 0)
            return true;
        return false;
    }

    /// <summary>将设置中的禁用动作键集合转为位图，忽略未知键与保底填充爆发射击。</summary>
    public static ulong ParseBannedActions(IReadOnlyList<string> keys)
    {
        var mask = 0UL;
        for (var index = 0; index < keys.Count; index++)
        {
            if (!BardActions.TryParseKey(keys[index], out var action) || action == BardAction.BurstShot)
                continue;
            mask |= 1UL << (int)action;
        }

        return mask;
    }

    private BardDotMode ResolveDotModeAt(long nowMs)
    {
        if (IsSuppressed(_dotSuppressUntilMs, nowMs))
            return BardDotMode.Off;
        if (_dotModeOverride != BardDotMode.Default)
            return _dotModeOverride;
        return _dotDisabled ? BardDotMode.Off : BardDotMode.Normal;
    }

    private static BardSong NextSongInCycle(BardSong current) => current switch
    {
        BardSong.WanderersMinuet => BardSong.MagesBallad,
        BardSong.MagesBallad => BardSong.ArmysPaeon,
        _ => BardSong.WanderersMinuet,
    };

    private static bool IsSuppressed(long untilMs, long nowMs) =>
        nowMs != long.MinValue && untilMs != long.MinValue && untilMs > nowMs;

    private static void Suppress(ref long untilField, long durationMs, long nowMs)
    {
        if (durationMs <= 0)
            return;

        var until = nowMs + durationMs;
        if (untilField != long.MinValue && untilField >= until)
            return;

        untilField = until;
    }
}
