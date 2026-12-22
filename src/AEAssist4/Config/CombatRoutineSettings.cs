using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine;
using AEAssist4.Jobs;

namespace AEAssist4.Config;

// CombatRoutine 模块的持久化配置：开关、选中 ACR、最近重载目录与白名单。
[Serializable]
public sealed class CombatRoutineSettings
{
    internal const int DefaultSecondWindHpThresholdPercent = 30;
    internal const int MaximumSecondWindHpThresholdPercent = 90;
    internal const int DefaultBloodbathHpThresholdPercent = 50;
    internal const int MaximumBloodbathHpThresholdPercent = 90;
    internal const int DefaultLucidDreamingMpThresholdPercent = 80;
    internal const int MaximumLucidDreamingMpThresholdPercent = 100;
    internal const int DefaultCastSettleHoldMs = 500;
    internal const int MaximumCastSettleHoldMs = 2_000;
    internal const float DefaultBossModRaidwideLeadSeconds = 3.0f;
    internal const float DefaultBossModTankbusterLeadSeconds = 4.5f;
    internal const float DefaultBossModKnockbackLeadSeconds = 3.0f;
    internal const float MinimumBossModLeadSeconds = 0.8f;
    internal const float MaximumBossModLeadSeconds = 10.0f;
    internal const float DefaultDamageDashMaxRangeYalms = 5.0f;
    internal const float MeleeDamageDashRangeMarginYalms = 2.0f;
    internal const float MaximumDamageDashMaxRangeYalms = 30.0f;
    // 调度总开关。默认运行：加载即启用，需要停手时由用户显式停止。
    public bool IsEnabled { get; set; } = true;
    // 旧配置没有职业信息，仅在对应职业尚未手选时作为兼容候选。
    public string SelectedRotationKey { get; set; } = string.Empty;
    // 每个职业最后一次成功手选的稳定标识。临时回退和重载不改写偏好。
    public Dictionary<JobId, string> SelectedRotationKeysByJob { get; set; } = new();
    // AE3 风格的按职业首选偏向：日常与高难各自保存一个 rotation key；未指定时回退到手选记忆。
    public Dictionary<JobId, string> PreferredNormalRotations { get; set; } = new();
    public Dictionary<JobId, string> PreferredHighEndRotations { get; set; } = new();
    // 日常场景的选择策略：沿用上次手选（LastUsed）或优先日常首选（Preferred，默认）。
    public AcrSelectionMode NormalAcrSelectionMode { get; set; } = AcrSelectionMode.Preferred;
    public string LastReloadFolder { get; set; } = string.Empty;
    public bool AuthoringDiagnosticsExpanded { get; set; } = true;
    // 详细日志：开启后将 CoreLogger 最低级别降到 Debug，便于 Release 包直接采集排查日志。
    public bool VerboseLog { get; set; }
    // 宿主插槽策略：允许常规决策占第三插（plan 里明确声明要第三插的步骤不受这个开关限制）。
    public bool AllowTripleWeave { get; set; }
    // 将 PvE 战斗中手动按下的热栏技能交给 ACR 调度。
    public bool QueueManualActions { get; set; }
    // 是否启用 BossModReborn 实时联动（走位停手、减伤与防击退预测、位移安全与凝视保护）。
    public bool BossModIntegrationEnabled { get; set; } = true;
    // BMR 团伤预测提前触发减伤窗口（秒）；未设置时使用默认值 3.0。
    public float? BossModRaidwideLeadSeconds { get; set; }
    // BMR 死刑预测提前触发减伤窗口（秒）；未设置时使用默认值 4.5。
    public float? BossModTankbusterLeadSeconds { get; set; }
    // BMR 防击退预测提前触发窗口（秒）；未设置时使用默认值 3.0。
    public float? BossModKnockbackLeadSeconds { get; set; }
    // 在手动热栏插队与自定义热键提交前，按 BossModReborn 校验位移技能落点是否安全。
    public bool BossModManualDashSafety { get; set; }
    // 有伤害的目标突进技能自动释放时允许的最大位移距离（雅尔姆）；0 表示不限制，未设置时使用默认值 3。
    public float? DamageDashMaxRangeYalms { get; set; }
    // 通过 BossModReborn 当前预设的「移动至指定身位」模块驱动自动身位（官方版 BMR 不读取 AE4 身位广播时使用）。
    public bool BossModPresetPositionalBridge { get; set; }
    private HashSet<uint> _bossModSkipDashSafetyActionIds = [];
    // 允许用户按技能 ID 跳过 BossModReborn 位移安全检查（显式置 null 按空集合处理）。
    public HashSet<uint> BossModSkipDashSafetyActionIds
    {
        get => _bossModSkipDashSafetyActionIds;
        set => _bossModSkipDashSafetyActionIds = value ?? [];
    }
    // 自动释放或排入队列的技能是否在游戏原生热键栏上播放模拟按压动画（默认开启）。
    public bool SimulateHotbarPress { get; set; } = true;
    // 所有 ACR 共用的自动爆发开关。
    public bool BurstEnabled { get; set; } = true;
    // 所有 ACR 共用的进攻性AoE开关。
    public bool AoeEnabled { get; set; } = true;
    // 主动攻击默认关闭。仅限制 ACR 的脱战开怪，不限制对自身的准备技能。
    public bool ProactiveAttackEnabled { get; set; }
    // 在目标脚下绘制下一次近战技能所需的身位。
    public bool ShowMeleePositionalIndicator { get; set; }
    private MeleePositionalStyle _meleePositionalStyle = new();

    // 旧存档沿用默认外观，显式 null 也按缺失处理。
    public MeleePositionalStyle MeleePositionalStyle
    {
        get => _meleePositionalStyle;
        set => _meleePositionalStyle = value ?? new();
    }
    // 控制职业循环的副本读条减伤和自动防护。
    public bool AutoMitigation { get; set; }
    // 高难副本中默认禁用自动减伤（避免干扰团队减伤轴）；关闭后在高难副本内照常生效。
    public bool DisableAutoMitigationInHighEndDuty { get; set; } = true;
    // 副本战斗模式覆盖：自动识别、强制日常或强制高难。
    public CombatDutyMode DutyMode { get; set; } = CombatDutyMode.Auto;
    // 未设置时使用宿主默认值，0 表示关闭自动内丹。
    public int? SecondWindHpThresholdPercent { get; set; }
    // 未设置时使用宿主默认值，0 表示关闭自动浴血。
    public int? BloodbathHpThresholdPercent { get; set; }
    // 未设置时使用宿主默认值，0 表示关闭自动醒梦。
    public int? LucidDreamingMpThresholdPercent { get; set; }
    // 自动复活与读条许可由框架统一使用。
    public bool AutoRaise { get; set; } = true;
    public bool AllowHardcastRaise { get; set; }
    public RaiseTargetScope RaiseScope { get; set; } = RaiseTargetScope.PartyOnly;
    // 在非战斗移动时自动使用速行。
    public bool AutoPeloton { get; set; }
    // 在副本战斗中收到 BMR 击退预测时自动使用亲疏自行或沉稳咏唱。
    public bool AutoAntiKnockback { get; set; }
    // 高难副本中默认禁用自动防击退（避免机制需要吃击退时误交防击退）；关闭后在高难副本内照常生效。
    public bool DisableAutoAntiKnockbackInHighEndDuty { get; set; } = true;
    // 近战职业在非全向目标的身位技能前，仅在 GCD 末段插槽且当前站位未满足背/侧身位时自动使用真北。
    public bool AutoTrueNorth { get; set; } = true;
    // 在 PvE 战斗内外维持坦克盾姿。
    public bool AutoTankStance { get; set; }
    // 在 PvE 战斗中按当前职能自动使用伤头（远敏）或插言（坦克）打断敌人的可打断读条。
    public bool AutoInterrupt { get; set; } = true;
    // 高难副本中默认禁用自动打断读条（避免与团队打断分工冲突）；关闭后在高难副本内照常生效。
    public bool DisableAutoInterruptInHighEndDuty { get; set; } = true;
    // 在 PvE 战斗内外，治疗职业自动对持有可驱散负面状态的小队成员使用康复（Esuna）；H1 按小队列表从上到下，H2 从下到上。
    public bool AutoCleanse { get; set; } = true;
    // 行尸走肉保护（总控，默认关闭的 opt-in）：暗骑处于待触发「行尸走肉」（810）时，
    // 宿主拦截自动直接单奶/治疗触发型动作，并在队伍血量估算中为其预留 20% 空档；「死而不僵」（811）不受影响。
    public bool LivingDeadGuard { get; set; }
    // 开启后在开怪倒计时与机制停手抑制期自动关闭自动攻击（不取消读条）。
    public bool AutoAutos { get; set; }
    // 读条因移动被打断后的防抖窗口时长（ms）；未设置时使用默认值 500，设为 0 关闭。
    public int? CastSettleHoldMs { get; set; }
    // 读条期间目标死亡、或复活目标已存活/已有复活状态（148/1140）时自动打断当前读条。
    public bool CancelCastOnDeadTarget { get; set; } = true;
    // 战斗浮层布局设置独立持久化在 overlay-layout.json（见 Framework/Windows/OverlayLayout.cs）。
    // 用户为每种主属性选定的爆发药物品 id（0 或缺失表示还没选）。这是全局偏好，与具体 ACR 无关；
    // 具体职业该看哪一项由 PotionItemResolver 的职业表决定，作者侧不参与。
    public Dictionary<PotionStat, uint> PotionChoices { get; set; } = new();

    // 用户为各职业配置的默认队内位置偏好（MT..D4）；缺失或 None 时回退到内置默认偏好。
    public Dictionary<JobId, PartyPosition> JobPartyPositions { get; set; } = new();

    // 用户配置的外部 ACR 仓库地址列表（GitHub / Gitee / acr-repo.json 直链）。
    public List<ExternalAcrSourceEntry> ExternalAcrSources { get; set; } = [];

    // 用户配置的外部时间轴仓库地址列表（GitHub / Gitee / timeline-repo.json 直链）。
    public List<TimelineRepositorySourceEntry> TimelineRepositorySources { get; set; } = [];

    // 是否启用时间轴脚本发出的受控原生界面提示（Toast/Warning）。
    public bool TimelineNotificationsEnabled { get; set; } = true;

    private Dictionary<string, string> _selectedTimelines = new(StringComparer.Ordinal);
    // 按 "{territoryId}:{acrId}" 持久化的用户选中时间轴候选名。
    public Dictionary<string, string> SelectedTimelines
    {
        get => _selectedTimelines;
        set => _selectedTimelines = value is null ? new(StringComparer.Ordinal) : new(value, StringComparer.Ordinal);
    }

    private Dictionary<string, Dictionary<string, string>> _timelineOptions = new(StringComparer.Ordinal);
    // 按 "{territoryId}:{acrId}:{timelineId}" 持久化的时间轴策略选项覆盖值。
    public Dictionary<string, Dictionary<string, string>> TimelineOptions
    {
        get => _timelineOptions;
        set => _timelineOptions = value is null ? new(StringComparer.Ordinal) : new(value, StringComparer.Ordinal);
    }

    internal int EffectiveSecondWindHpThresholdPercent => Math.Clamp(
        SecondWindHpThresholdPercent ?? DefaultSecondWindHpThresholdPercent, 0, MaximumSecondWindHpThresholdPercent);
    internal int EffectiveBloodbathHpThresholdPercent => Math.Clamp(
        BloodbathHpThresholdPercent ?? DefaultBloodbathHpThresholdPercent, 0, MaximumBloodbathHpThresholdPercent);
    internal int EffectiveLucidDreamingMpThresholdPercent => Math.Clamp(
        LucidDreamingMpThresholdPercent ?? DefaultLucidDreamingMpThresholdPercent, 0, MaximumLucidDreamingMpThresholdPercent);
    internal int EffectiveCastSettleHoldMs => Math.Clamp(
        CastSettleHoldMs ?? DefaultCastSettleHoldMs, 0, MaximumCastSettleHoldMs);
    internal float EffectiveBossModRaidwideLeadSeconds => ClampBossModLead(
        BossModRaidwideLeadSeconds, DefaultBossModRaidwideLeadSeconds);
    internal float EffectiveBossModTankbusterLeadSeconds => ClampBossModLead(
        BossModTankbusterLeadSeconds, DefaultBossModTankbusterLeadSeconds);
    internal float EffectiveBossModKnockbackLeadSeconds => ClampBossModLead(
        BossModKnockbackLeadSeconds, DefaultBossModKnockbackLeadSeconds);
    internal long EffectiveBossModRaidwideLeadMs => (long)Math.Round(EffectiveBossModRaidwideLeadSeconds * 1000f);
    internal long EffectiveBossModTankbusterLeadMs => (long)Math.Round(EffectiveBossModTankbusterLeadSeconds * 1000f);
    internal long EffectiveBossModKnockbackLeadMs => (long)Math.Round(EffectiveBossModKnockbackLeadSeconds * 1000f);
    // 自动突进伤害技能距离上限：显式配置优先（0 表示不限制）；未设置时按职业基础攻击射程（坦克/近战 3 码 + 2 码容差 = 5，其余 25，未知按 5）。
    internal float EffectiveDamageDashMaxRangeYalms(JobRole? role)
    {
        if (DamageDashMaxRangeYalms is { } configured)
            return float.IsFinite(configured)
                ? Math.Clamp(configured, 0f, MaximumDamageDashMaxRangeYalms)
                : 0f;
        var roleRange = role is { } value ? JobRangeFacts.AttackRange(value) : 0f;
        if (roleRange <= 0f)
            return DefaultDamageDashMaxRangeYalms;
        return role is JobRole.Tank or JobRole.MeleeDps
            ? roleRange + MeleeDamageDashRangeMarginYalms
            : roleRange;
    }

    private static float ClampBossModLead(float? configured, float fallback)
    {
        var value = configured ?? fallback;
        return float.IsFinite(value)
            ? Math.Clamp(value, MinimumBossModLeadSeconds, MaximumBossModLeadSeconds)
            : fallback;
    }

    internal RaiseTargetScope EffectiveRaiseScope => RaiseScope is RaiseTargetScope.PartyAndAlliance or RaiseTargetScope.AllPlayers
        ? RaiseScope : RaiseTargetScope.PartyOnly;

    internal CombatDutyMode EffectiveDutyMode => Enum.IsDefined(DutyMode)
        ? DutyMode
        : CombatDutyMode.Auto;

    internal AcrSelectionMode EffectiveNormalAcrSelectionMode => Enum.IsDefined(NormalAcrSelectionMode)
        ? NormalAcrSelectionMode
        : AcrSelectionMode.Preferred;

    internal bool IsAutoMitigationEffective(bool? isHighEndDuty) =>
        AutoMitigation && !(DisableAutoMitigationInHighEndDuty && isHighEndDuty == true);

    internal bool IsAutoAntiKnockbackEffective(bool? isHighEndDuty) =>
        AutoAntiKnockback && !(DisableAutoAntiKnockbackInHighEndDuty && isHighEndDuty == true);

    internal bool IsAutoInterruptEffective(bool? isHighEndDuty) =>
        AutoInterrupt && !(DisableAutoInterruptInHighEndDuty && isHighEndDuty == true);

    internal bool IsDashSafetySkipped(uint actionId) => _bossModSkipDashSafetyActionIds.Contains(actionId);

    internal bool SetDashSafetySkipped(uint actionId, bool skipped) => skipped
        ? _bossModSkipDashSafetyActionIds.Add(actionId)
        : _bossModSkipDashSafetyActionIds.Remove(actionId);

    internal string? GetJobRotationKey(JobId? job) =>
        job is { } current && SelectedRotationKeysByJob.TryGetValue(current, out var key) && !string.IsNullOrWhiteSpace(key)
            ? key
            : null;

    internal string GetPreferredRotationKey(JobId? job) => GetJobRotationKey(job) ?? SelectedRotationKey;

    internal bool TryGetPreferredPartyPosition(JobId job, out PartyPosition position)
    {
        if (JobPartyPositions is { } map
            && map.TryGetValue(job, out var configured)
            && Enum.IsDefined(configured)
            && configured != PartyPosition.None)
        {
            position = configured;
            return true;
        }

        position = PartyPosition.None;
        return false;
    }

    /// <summary>取某职业手选过的 rotation key；未手选或记录为空时返回 null。</summary>
    internal string? GetSelectedRotationKey(JobId job)
    {
        if (SelectedRotationKeysByJob is { } map
            && map.TryGetValue(job, out var key)
            && !string.IsNullOrWhiteSpace(key))
        {
            return key;
        }

        return null;
    }

    /// <summary>写入某职业的手选 rotation key；返回是否真的改动了记录（调用方据此决定落盘）。</summary>
    internal bool SetSelectedRotationKey(JobId job, string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;
        var map = SelectedRotationKeysByJob ??= new();
        if (map.TryGetValue(job, out var existing)
            && string.Equals(existing, key, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        map[job] = key;
        return true;
    }

    /// <summary>取某职业在指定内容场景下的首选 rotation key；未设置时返回 null。</summary>
    internal string? GetPreferredRotationKey(JobId job, AcrDutyContext context)
    {
        var map = context == AcrDutyContext.HighEnd
            ? PreferredHighEndRotations
            : PreferredNormalRotations;
        return map is { } && map.TryGetValue(job, out var key) && !string.IsNullOrWhiteSpace(key)
            ? key
            : null;
    }

    /// <summary>写入或清除某职业在指定内容场景下的首选 rotation key；返回是否真的改动了记录。</summary>
    internal bool SetPreferredRotationKey(JobId job, AcrDutyContext context, string? key)
    {
        Dictionary<JobId, string> map;
        if (context == AcrDutyContext.HighEnd)
            map = PreferredHighEndRotations ??= new();
        else
            map = PreferredNormalRotations ??= new();

        if (string.IsNullOrWhiteSpace(key))
            return map.Remove(job);
        if (map.TryGetValue(job, out var existing)
            && string.Equals(existing, key, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        map[job] = key;
        return true;
    }

    internal static string MakeTimelineSelectionKey(uint territoryId, string acrId)
        => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{territoryId}:{acrId}");

    internal static string MakeTimelineOptionsKey(uint territoryId, string acrId, string timelineId)
        => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{territoryId}:{acrId}:{timelineId}");

    internal string? GetSelectedTimeline(uint territoryId, string acrId)
    {
        if (territoryId == 0 || string.IsNullOrWhiteSpace(acrId))
            return null;
        var key = MakeTimelineSelectionKey(territoryId, acrId);
        return _selectedTimelines.TryGetValue(key, out var name) && !string.IsNullOrWhiteSpace(name)
            ? name
            : null;
    }

    internal bool SetSelectedTimeline(uint territoryId, string acrId, string? candidateName)
    {
        if (territoryId == 0 || string.IsNullOrWhiteSpace(acrId))
            return false;
        var key = MakeTimelineSelectionKey(territoryId, acrId);
        if (string.IsNullOrWhiteSpace(candidateName))
            return _selectedTimelines.Remove(key);
        if (_selectedTimelines.TryGetValue(key, out var existing)
            && string.Equals(existing, candidateName, StringComparison.Ordinal))
        {
            return false;
        }
        _selectedTimelines[key] = candidateName;
        return true;
    }

    internal IReadOnlyDictionary<string, string>? GetTimelineOptions(uint territoryId, string acrId, string timelineId)
    {
        if (territoryId == 0 || string.IsNullOrWhiteSpace(acrId) || string.IsNullOrWhiteSpace(timelineId))
            return null;
        var key = MakeTimelineOptionsKey(territoryId, acrId, timelineId);
        return _timelineOptions.TryGetValue(key, out var map) ? map : null;
    }

    internal bool SetTimelineOption(uint territoryId, string acrId, string timelineId, string optionKey, string? value)
    {
        if (territoryId == 0
            || string.IsNullOrWhiteSpace(acrId)
            || string.IsNullOrWhiteSpace(timelineId)
            || string.IsNullOrWhiteSpace(optionKey))
        {
            return false;
        }

        var key = MakeTimelineOptionsKey(territoryId, acrId, timelineId);
        if (string.IsNullOrWhiteSpace(value))
        {
            if (!_timelineOptions.TryGetValue(key, out var existingMap) || !existingMap.Remove(optionKey))
                return false;
            if (existingMap.Count == 0)
                _timelineOptions.Remove(key);
            return true;
        }

        if (!_timelineOptions.TryGetValue(key, out var map) || map is null)
        {
            map = new Dictionary<string, string>(StringComparer.Ordinal);
            _timelineOptions[key] = map;
        }
        if (map.TryGetValue(optionKey, out var existing) && string.Equals(existing, value, StringComparison.Ordinal))
            return false;
        map[optionKey] = value;
        return true;
    }
}
