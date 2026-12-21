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

/// <summary>战歌自动循环模式：自动切唱或暂缓自动切唱（显式切歌命令仍生效）。</summary>
public enum BardSongMode : byte
{
    /// <summary>正常自动开唱与按周期切歌。</summary>
    Auto = 0,
    /// <summary>暂停自动开唱与自动切歌，仅响应显式 <c>bard.cut_song</c>。</summary>
    Hold = 1,
}

/// <summary>爆发窗对齐模式：常规、1G 压缩或严格对齐放浪神。</summary>
public enum BardBurstMode : byte
{
    /// <summary>常规 2G/3G/4G 爆发头顺序（猛者 → 战声 → 光明神 → 纷乱）。</summary>
    Standard = 0,
    /// <summary>1G 压缩模式（战声 + 光明神与猛者 + 纷乱压缩至首两 GCD）。</summary>
    Compress1G = 1,
    /// <summary>严格对齐放浪神模式（未处于放浪神时不开启新爆发窗）。</summary>
    StrictWm = 2,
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

    private byte _lastSettingsBurstStartGcd = BardAiSettings.DefaultBurstStartGcd;
    private byte? _openerOverride;
    private BardSongMode _songMode = BardSongMode.Auto;
    private BardBurstMode _burstMode = BardBurstMode.Standard;
    private bool _hasCustomSongDurations;
    private long _wmDurationMs = 43_000;
    private long _mbDurationMs = 43_000;
    private long _apDurationMs = 34_000;
    private ulong _heldActionsMask;
    private bool? _poolHeartbreakOverride;

    private long _burstSuppressUntilMs = long.MinValue;
    private long _dotSuppressUntilMs = long.MinValue;
    private long _lastAdvanceMs = long.MinValue;

    private long _requestedPotionUntilMs = long.MinValue;
    private BardSong _requestedSongCutTarget = BardSong.None;
    private BardSong _songCutInitialSong = BardSong.None;
    private long _requestedSongCutUntilMs = long.MinValue;

    private long _requestedForceIronJawsAtMs = long.MinValue;
    private long _requestedForceIronJawsUntilMs = long.MinValue;
    private long _requestedApexDumpAtMs = long.MinValue;
    private long _requestedApexDumpUntilMs = long.MinValue;
    private byte _requestedApexDumpMinSoulVoice = 60;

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

    /// <summary>时间轴按单技能暂缓的动作位图（按 <see cref="BardAction"/> 枚举值索引）。</summary>
    public ulong HeldActions => _heldActionsMask;

    /// <summary>当前战歌自动循环模式。</summary>
    public BardSongMode SongMode => _songMode;

    /// <summary>当前爆发对齐模式。</summary>
    public BardBurstMode BurstMode => _burstMode;

    /// <summary>时间轴命令覆盖的起手团辅落点 GCD 序号（1..4）；null 表示跟随设置。</summary>
    public byte? OpenerOverride => _openerOverride;

    /// <summary>是否配置了自定义战歌持续时长。</summary>
    public bool HasCustomSongDurations => _hasCustomSongDurations;

    /// <summary>放浪神目标持续时长（毫秒，默认 43000）。</summary>
    public long WanderersDurationMs => _wmDurationMs;

    /// <summary>贤者目标持续时长（毫秒，默认 43000）。</summary>
    public long MagesDurationMs => _mbDurationMs;

    /// <summary>军神目标持续时长（毫秒，默认 34000）。</summary>
    public long ArmysDurationMs => _apDurationMs;

    /// <summary>碎心箭攒层/倾泻命令覆盖（null 跟随自动策略，true 强制攒层，false 强制倾泻）。</summary>
    public bool? PoolHeartbreakOverride => _poolHeartbreakOverride;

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
    internal void ApplySettings(bool burstDisabled, in BardSettingsSnapshot settings, ulong bannedMask)
    {
        if (settings.BurstStartGcd != _lastSettingsBurstStartGcd)
        {
            _lastSettingsBurstStartGcd = settings.BurstStartGcd;
            _openerOverride = null;
        }

        ApplySettings(
            burstDisabled,
            !settings.DotEnabled,
            bannedMask,
            settings.AutoPotion,
            settings.AutoMitigation,
            settings.HoldApex);
    }

    /// <summary>推进帧时刻并在时间倒退时作废历史定时抑制与未过期请求。</summary>
    public void Advance(long nowMs)
    {
        if (nowMs == _lastAdvanceMs)
            return;

        if (_lastAdvanceMs != long.MinValue && nowMs < _lastAdvanceMs)
        {
            ClearTimedSuppression();
            _requestedPotionUntilMs = long.MinValue;
            _requestedSongCutUntilMs = long.MinValue;
            _requestedForceIronJawsUntilMs = long.MinValue;
            _requestedApexDumpUntilMs = long.MinValue;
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

    /// <summary>设置命令层战歌自动循环模式。</summary>
    public void SetSongMode(BardSongMode mode) => _songMode = mode;

    /// <summary>设置自定义战歌持续时长（放浪神/贤者/军神，单位毫秒）。</summary>
    public void SetSongDurations(long wmDurationMs, long mbDurationMs, long apDurationMs)
    {
        _wmDurationMs = Math.Clamp(wmDurationMs, 1_000L, 45_000L);
        _mbDurationMs = Math.Clamp(mbDurationMs, 1_000L, 45_000L);
        _apDurationMs = Math.Clamp(apDurationMs, 1_000L, 45_000L);
        _hasCustomSongDurations = true;
    }

    /// <summary>重置战歌持续时长至默认 43s / 43s / 34s。</summary>
    public void ClearSongDurations()
    {
        _wmDurationMs = 43_000;
        _mbDurationMs = 43_000;
        _apDurationMs = 34_000;
        _hasCustomSongDurations = false;
    }

    /// <summary>设置命令层爆发对齐模式。</summary>
    public void SetBurstMode(BardBurstMode mode) => _burstMode = mode;

    /// <summary>设置命令层单技能自动释放暂缓开关。</summary>
    public void SetActionHold(BardAction action, bool hold)
    {
        var bit = 1UL << (int)action;
        if (hold)
            _heldActionsMask |= bit;
        else
            _heldActionsMask &= ~bit;
    }

    /// <summary>查询指定技能当前是否被命令层暂缓。</summary>
    public bool IsActionHeld(BardAction action) => (_heldActionsMask & (1UL << (int)action)) != 0;

    /// <summary>设置碎心箭攒层/倾泻覆盖（null 恢复自动策略）。</summary>
    public void SetPoolHeartbreakOverride(bool? pool) => _poolHeartbreakOverride = pool;

    /// <summary>设置命令层起手团辅落点覆盖（1..4，null 恢复设置）。</summary>
    public void SetOpenerOverride(byte? burstStartGcd) =>
        _openerOverride = burstStartGcd is { } value ? BardAiSettings.ClampBurstStartGcd(value) : null;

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
        _openerOverride = null;
        _songMode = BardSongMode.Auto;
        _burstMode = BardBurstMode.Standard;
        ClearSongDurations();
        _heldActionsMask = 0;
        _poolHeartbreakOverride = null;
        _ignoredBannedMask = 0;
        _bannedMask = _lastSettingsBannedMask;
        ClearPotionRequest();
        ClearSongCutRequest();
        ClearForceIronJawsRequest();
        ClearApexDumpRequest();
    }

    /// <summary>恢复默认控制状态：恢复 DoT 模式、清空限时抑制、清空命令覆盖与当前禁用掩码。</summary>
    public void RestoreDefaults()
    {
        ClearTimedSuppression();
        _dotModeOverride = BardDotMode.Default;
        _holdApexOverride = null;
        _openerOverride = null;
        _songMode = BardSongMode.Auto;
        _burstMode = BardBurstMode.Standard;
        ClearSongDurations();
        _heldActionsMask = 0;
        _poolHeartbreakOverride = null;
        _ignoredBannedMask = _lastSettingsBannedMask;
        _bannedMask = 0;
        ClearPotionRequest();
        ClearSongCutRequest();
        ClearForceIronJawsRequest();
        ClearApexDumpRequest();
    }

    /// <summary>记录时间轴下发的强制伶牙俐齿刷新请求窗口。</summary>
    public void RequestForceIronJaws(long durationMs, long nowMs)
    {
        if (durationMs <= 0)
            return;

        _requestedForceIronJawsAtMs = nowMs;
        Suppress(ref _requestedForceIronJawsUntilMs, durationMs, nowMs);
    }

    /// <summary>检查当前是否存在有效期内的强制伶牙俐齿请求。</summary>
    public bool HasRequestedForceIronJaws(long nowMs) =>
        _requestedForceIronJawsUntilMs != long.MinValue && _requestedForceIronJawsUntilMs > nowMs;

    /// <summary>若在请求之后已提交过伶牙俐齿，则清理挂起的强制刷新请求。</summary>
    public void ClearForceIronJawsIfSubmitted(long lastIronJawsSubmittedAtMs)
    {
        if (_requestedForceIronJawsUntilMs != long.MinValue
            && lastIronJawsSubmittedAtMs != long.MinValue
            && lastIronJawsSubmittedAtMs >= _requestedForceIronJawsAtMs)
        {
            ClearForceIronJawsRequest();
        }
    }

    /// <summary>清除强制伶牙俐齿请求。</summary>
    public void ClearForceIronJawsRequest()
    {
        _requestedForceIronJawsAtMs = long.MinValue;
        _requestedForceIronJawsUntilMs = long.MinValue;
    }

    /// <summary>记录时间轴下发的立即泻出绝峰箭请求（阈值 60..100）。</summary>
    public void RequestApexDump(byte minSoulVoice, long durationMs, long nowMs)
    {
        if (durationMs <= 0)
            return;

        _requestedApexDumpMinSoulVoice = (byte)Math.Clamp(minSoulVoice, (byte)60, (byte)100);
        _requestedApexDumpAtMs = nowMs;
        Suppress(ref _requestedApexDumpUntilMs, durationMs, nowMs);
    }

    /// <summary>检查当前是否存在有效期内的立即泻出绝峰箭请求并返回阈值。</summary>
    public bool TryGetRequestedApexDumpThreshold(long nowMs, out byte minSoulVoice)
    {
        if (_requestedApexDumpUntilMs != long.MinValue && _requestedApexDumpUntilMs > nowMs)
        {
            minSoulVoice = _requestedApexDumpMinSoulVoice;
            return true;
        }

        minSoulVoice = 0;
        return false;
    }

    /// <summary>若在请求之后已提交过绝峰箭，则清理挂起的泻出绝峰请求。</summary>
    public void ClearApexDumpIfSubmitted(long lastApexSubmittedAtMs)
    {
        if (_requestedApexDumpUntilMs != long.MinValue
            && lastApexSubmittedAtMs != long.MinValue
            && lastApexSubmittedAtMs >= _requestedApexDumpAtMs)
        {
            ClearApexDumpRequest();
        }
    }

    /// <summary>清除立即泻出绝峰箭请求。</summary>
    public void ClearApexDumpRequest()
    {
        _requestedApexDumpAtMs = long.MinValue;
        _requestedApexDumpUntilMs = long.MinValue;
    }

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

    /// <summary>检查当前是否存在有效期内的显式切歌请求。</summary>
    public bool HasRequestedSongCut(long nowMs) =>
        _requestedSongCutUntilMs != long.MinValue && _requestedSongCutUntilMs > nowMs;

    /// <summary>清除挂起的切歌请求。</summary>
    public void ClearSongCutRequest() => _requestedSongCutUntilMs = long.MinValue;

    /// <summary>检查指定动作在当前帧是否被手动禁用名单、单技能暂缓、爆发开关或 DoT 开关屏蔽。</summary>
    public bool IsBlocked(BardAction action, long nowMs, bool frameBurstDisabled) =>
        IsBlockedBy(
            action,
            frameBurstDisabled || _burstDisabled || IsSuppressed(_burstSuppressUntilMs, nowMs),
            ResolveDotModeAt(nowMs) == BardDotMode.Off,
            _bannedMask | _heldActionsMask);

    /// <summary>检查指定动作在忽略命令层单技能暂缓时是否仍被面板禁用或全局开关屏蔽（供显式命令使用）。</summary>
    public bool IsBlockedIgnoringHold(BardAction action, long nowMs, bool frameBurstDisabled) =>
        IsBlockedBy(
            action,
            frameBurstDisabled || _burstDisabled || IsSuppressed(_burstSuppressUntilMs, nowMs),
            ResolveDotModeAt(nowMs) == BardDotMode.Off,
            _bannedMask);

    /// <summary>使用最近推进时刻检查指定动作是否被屏蔽。</summary>
    public bool IsBlocked(BardAction action) =>
        IsBlockedBy(action, BurstBlocked, DotBlocked, _bannedMask | _heldActionsMask);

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
