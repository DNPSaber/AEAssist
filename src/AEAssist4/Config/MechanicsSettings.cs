using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Mechanics;

namespace AEAssist4.Config;

/// <summary>2D tactical radar and 3D ground projection UI settings.</summary>
[Serializable]
public sealed class RadarUiSettings
{
    /// <summary>最小雷达缩放倍率。</summary>
    public const float MinZoomScale = 0.5f;

    /// <summary>最大雷达缩放倍率。</summary>
    public const float MaxZoomScale = 3.0f;

    /// <summary>默认雷达缩放倍率。</summary>
    public const float DefaultZoomScale = 1.0f;

    /// <summary>将雷达缩放倍率钳制到合法范围，非有限值回退为默认值。</summary>
    public static float NormalizeZoomScale(float value) =>
        float.IsFinite(value) ? Math.Clamp(value, MinZoomScale, MaxZoomScale) : DefaultZoomScale;

    /// <summary>Whether to enable the 2D tactical radar overlay (default false).</summary>
    public bool Enabled { get; set; }

    /// <summary>Radar orientation mode (north-up or camera-up).</summary>
    public RadarOrientationMode Orientation { get; set; } = RadarOrientationMode.NorthUp;

    /// <summary>Radar zoom scale (0.5 to 3.0).</summary>
    public float ZoomScale { get; set; } = DefaultZoomScale;

    /// <summary>Whether to render minimal 3D ground projection hints.</summary>
    public bool ShowWorld3DOverlay { get; set; } = true;

    /// <summary>是否在 3D 场景引导中以虚线预告后续阶段移动路径。</summary>
    public bool ShowFuturePathSegments { get; set; } = true;

    /// <summary>是否在 3D 场景引导中绘制击退/吸引人字纹与落点提示。</summary>
    public bool ShowKnockbackChevrons { get; set; } = true;

    /// <summary>是否在 2D 战术雷达上绘制首领与精英目标的判定范围圈。</summary>
    public bool ShowBossHitboxRings { get; set; } = true;

    public bool ShowPartyRoles { get; set; } = true;
    public bool ShowMechanicArrows { get; set; } = true;
    public bool ShowBossPositionals { get; set; }
    /// <summary>是否在 2D 战术雷达上显示游戏内已放置的场地标点。</summary>
    public bool ShowFieldWaymarks { get; set; } = true;

    // 兼容旧配置：曾开启鼠标穿透的存档自动迁移到锁定位置（已包含画布穿透与按钮悬停点击）。
    public bool ClickThrough
    {
        set
        {
            if (value)
                LockPosition = true;
        }
    }

    /// <summary>是否锁定 2D 战术雷达位置（默认关闭；锁定后禁止拖动并穿透画布以便拖拽视角，右上角自动移动开关仍可点击；HUD 布局编辑模式下临时解锁）。</summary>
    public bool LockPosition { get; set; }

    private OverlayVisibilityMode? _visibility;

    public OverlayVisibilityMode Visibility
    {
        get => _visibility ?? OverlayVisibilityMode.Always;
        set => _visibility = value;
    }

    // Accept legacy JSON without overriding an explicit mode in either property order.
    public bool AutoHideOutOfCombat
    {
        set => _visibility ??= value ? OverlayVisibilityMode.CombatOnly : OverlayVisibilityMode.Always;
    }

    /// <summary>是否使用透明背景显示 2D 战术雷达（默认关闭；隐藏标题栏、底色与外框）。</summary>
    public bool TransparentBackground { get; set; }

    /// <summary>是否在玩家身处危险区或即将因机制失误受到高伤害时高亮雷达外框（默认开启，透明背景模式下高亮画布边缘）。</summary>
    public bool ShowDangerHighlight { get; set; } = true;

    /// <summary>是否在 3D 场景与 2D 雷达上显示弹跳垫、传送门、交互与特殊技能等非平面引导。</summary>
    public bool ShowTraversalGuides { get; set; } = true;

    /// <summary>Whether to show rolling corridor walkable walls on the radar.</summary>
    public bool ShowCorridorWalls { get; set; } = true;

    /// <summary>Whether to show ally intent vectors and SRD colors.</summary>
    public bool ShowAllyIntentVectors { get; set; } = true;

    /// <summary>Normalizes radar UI settings.</summary>
    public void Normalize()
    {
        ZoomScale = NormalizeZoomScale(ZoomScale);
        Visibility = Visibility.Normalize();
    }
}

/// <summary>Geometric safety margin and SRD cooperative settings for the mechanics solver.</summary>
[Serializable]
public sealed class MechanicsCoopSettings
{
    private float? _frameExtraClearanceOverrideYalms;

    /// <summary>Hard spatial safety margin in yalms.</summary>
    public float SafetyMarginYalms { get; set; } = 0.25f;

    /// <summary>Extra preferred clearance outside hazard edges in yalms (0.0..3.0, relaxes in tight spaces).</summary>
    public float ExtraSafetyClearanceYalms { get; set; } = 1.0f;

    /// <summary>当前帧动态收敛后的有效额外安全余量（未覆写时返回持久化配置值）。</summary>
    internal float EffectiveExtraSafetyClearanceYalms =>
        _frameExtraClearanceOverrideYalms is { } frameOverride && float.IsFinite(frameOverride)
            ? Math.Clamp(frameOverride, 0f, MathF.Max(0f, ExtraSafetyClearanceYalms))
            : ExtraSafetyClearanceYalms;

    /// <summary>设置单帧动态收敛后的额外安全余量覆写（仅内存有效、不持久化；传 null 解除）。</summary>
    internal void SetFrameExtraClearanceOverride(float? overrideYalms)
    {
        _frameExtraClearanceOverrideYalms = overrideYalms is { } v && float.IsFinite(v)
            ? MathF.Max(0f, v)
            : null;
    }

    /// <summary>Soft edge safety margin in yalms.</summary>
    public float SoftMarginYalms { get; set; } = 0.75f;

    /// <summary>Snapshot and network buffer cushion in seconds.</summary>
    public float SnapshotCushionSec { get; set; } = 0.45f;

    /// <summary>SRD alert lead window in seconds.</summary>
    public float SrdAlertLeadSec { get; set; } = 1.0f;

    /// <summary>FallbackEvade hysteresis lock duration in seconds.</summary>
    public float SrdHysteresisSec { get; set; } = 0.4f;

    /// <summary>Extra lead margin when an ally moves toward the player (seconds).</summary>
    public float ReverseApproachExtraMarginSec { get; set; } = 0.3f;

    /// <summary>Minimum assumed escape speed when an ally approaches (yalms/s).</summary>
    public float MinEffectiveEscapeSpeedYalmsPerSec { get; set; } = 1.5f;

    /// <summary>Movement arrival deadband radius (0.25 to 0.40 yalms).</summary>
    public float ArrivalDeadbandYalms { get; set; } = 0.30f;

    /// <summary>Whether to force human-party SRD mode even when NPCs are present.</summary>
    public bool ForceHumanPartyMode { get; set; }

    /// <summary>Normalizes all numeric bounds.</summary>
    public void Normalize()
    {
        SafetyMarginYalms = float.IsFinite(SafetyMarginYalms) ? Math.Clamp(SafetyMarginYalms, 0.10f, 1.5f) : 0.25f;
        ExtraSafetyClearanceYalms = float.IsFinite(ExtraSafetyClearanceYalms)
            ? Math.Clamp(ExtraSafetyClearanceYalms, 0f, 3.0f)
            : 1.0f;
        SoftMarginYalms = float.IsFinite(SoftMarginYalms)
            ? Math.Clamp(SoftMarginYalms, SafetyMarginYalms, 3.0f)
            : 0.75f;
        SnapshotCushionSec = float.IsFinite(SnapshotCushionSec) ? Math.Clamp(SnapshotCushionSec, 0.15f, 1.5f) : 0.45f;
        SrdAlertLeadSec = float.IsFinite(SrdAlertLeadSec) ? Math.Clamp(SrdAlertLeadSec, 0.2f, 3.0f) : 1.0f;
        SrdHysteresisSec = float.IsFinite(SrdHysteresisSec) ? Math.Clamp(SrdHysteresisSec, 0.1f, 2.0f) : 0.4f;
        ReverseApproachExtraMarginSec = float.IsFinite(ReverseApproachExtraMarginSec)
            ? Math.Clamp(ReverseApproachExtraMarginSec, 0f, 1.5f)
            : 0.3f;
        MinEffectiveEscapeSpeedYalmsPerSec = float.IsFinite(MinEffectiveEscapeSpeedYalmsPerSec)
            ? Math.Clamp(MinEffectiveEscapeSpeedYalmsPerSec, 0.5f, 6.0f)
            : 1.5f;
        ArrivalDeadbandYalms = float.IsFinite(ArrivalDeadbandYalms)
            ? Math.Clamp(ArrivalDeadbandYalms, 0.25f, 0.40f)
            : 0.30f;
    }

    /// <summary>Projects settings to <see cref="SolverConfig"/>.</summary>
    public SolverConfig ToSolverConfig() => SolverConfig.Default with
    {
        SafetyMarginYalms = SafetyMarginYalms,
        ExtraSafetyClearanceYalms = EffectiveExtraSafetyClearanceYalms,
        SoftMarginYalms = SoftMarginYalms,
        SnapshotCushionSec = SnapshotCushionSec,
        ArrivalDeadbandYalms = ArrivalDeadbandYalms
    };

    /// <summary>Projects settings to <see cref="SrdResolverOptions"/>.</summary>
    public SrdResolverOptions ToSrdOptions(bool enabled = true) => new()
    {
        Enabled = enabled,
        AlertLeadSec = SrdAlertLeadSec,
        SnapshotCushionSec = SnapshotCushionSec,
        HysteresisSec = SrdHysteresisSec,
        ReverseApproachExtraMarginSec = ReverseApproachExtraMarginSec,
        MinEffectiveEscapeSpeedYalmsPerSec = MinEffectiveEscapeSpeedYalmsPerSec
    };
}

/// <summary>Optional debug overlay toggles for the 2D tactical radar and 3D scene guides.</summary>
[Serializable]
public sealed class MechanicsDebugOverlaySettings
{
    /// <summary>Whether to draw SIPP candidate waypoints and refined path markers.</summary>
    public bool ShowSippPath { get; set; }

    /// <summary>Whether to draw compact ActionId/RuleId and countdown labels on hazards.</summary>
    public bool ShowHazardLabels { get; set; }

    /// <summary>Whether to draw combinatorial slot anchors and self-slot binding lines.</summary>
    public bool ShowSlotAnchors { get; set; }

    /// <summary>Whether to draw coarse SIPP corridor cell centers.</summary>
    public bool ShowCorridorCells { get; set; }
}

/// <summary>野外遭遇脚本成熟度筛选策略。</summary>
public enum OverworldMaturityPolicy : byte
{
    /// <summary>仅启用已验证（Verified）条目（默认）。</summary>
    VerifiedOnly = 0,
    /// <summary>启用已验证与社区贡献（Verified + Contributed）条目。</summary>
    IncludeContributed = 1,
    /// <summary>启用全部未移除条目（含 WIP）。</summary>
    IncludeAllWip = 2
}

/// <summary>Top-level persistent configuration for the Mechanics avoidance solver and 2D tactical radar.</summary>
[Serializable]
public sealed class MechanicsSettings
{
    /// <summary>Built-in strategy profile id: Game8.</summary>
    public const string StrategyProfileGame8 = "Game8";

    /// <summary>Built-in strategy profile id: Moogle.</summary>
    public const string StrategyProfileMoogle = "Moogle";

    /// <summary>Built-in strategy profile id: WildUnified.</summary>
    public const string StrategyProfileWildUnified = "WildUnified";

    /// <summary>Built-in strategy profile id: NaPf.</summary>
    public const string StrategyProfileNaPf = "NaPf";

    /// <summary>Whether the mechanics module is enabled (default false).</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Whether the mechanics solver may submit micro-movement and facing overrides to MovementArbiter (default false).
    /// When false while visual guides are active, the module runs in pure visual-assist mode.
    /// </summary>
    public bool ControlMovement { get; set; }

    /// <summary>战斗中是否允许机制执行器自动交互附近副本机关或气泡（默认关闭，开启后自动保留原战斗目标）。</summary>
    public bool AutoInteractInCombat { get; set; }

    /// <summary>是否允许机制执行器在需要时自动触发副本特殊技能（默认关闭，具备防延迟双切锁）。</summary>
    public bool AutoUseMechanicDutyActions { get; set; }

    /// <summary>Whether the background tactical solver thread is enabled when active (default true).</summary>
    public bool AsyncSolverEnabled { get; set; } = true;

    /// <summary>Upper cap for estimated network RTT in milliseconds (clamped 0..150).</summary>
    public float NetworkLatencyCapMs { get; set; } = LatencyBudgetModel.DefaultNetworkRttMs;

    /// <summary>Global active strategy profile identifier.</summary>
    public string ActiveStrategyProfileId { get; set; } = StrategyProfileGame8;

    /// <summary>Whether the mechanics solver may request sprint for imminent mechanics.</summary>
    public bool AutoSprintEnabled { get; set; } = true;

    /// <summary>战斗中无危险且超出攻击射程时是否自动贴近目标攻击圈（完全归属机制避险模块，不依赖 DutyFlow）。</summary>
    public bool AutoApproachTargetInCombat { get; set; } = true;

    /// <summary>是否启用结合阶段时间轴与所选攻略的提前站位编排。</summary>
    public bool EnableTimelineChoreography { get; set; } = true;

    /// <summary>机制避险规划器调度职业位移技能的授权策略（默认保守：自动使用 Tier 0 纯位移与冲刺，Tier 2 带威力突进仅限有效租约或救命危局）。</summary>
    public MobilityExecutionPolicy MobilityPolicy { get; set; } = MobilityExecutionPolicy.Conservative;

    /// <summary>是否启用野外遭遇机制脚本（FATE 首领 / 任务单人战 / 金碟 GATE / 狩猎回退）。</summary>
    public bool EnableOverworldEncounters { get; set; } = true;

    /// <summary>野外遭遇脚本成熟度筛选策略（默认仅启用 Verified）。</summary>
    public OverworldMaturityPolicy OverworldMaturity { get; set; } = OverworldMaturityPolicy.VerifiedOnly;

    /// <summary>狩猎恶名精英是否优先使用内置 <see cref="HuntEncounterModule"/>（默认开启，避免双触发与回归）。</summary>
    public bool PreferBuiltInHunts { get; set; } = true;

    /// <summary>2D radar and minimal 3D ground projection UI settings.</summary>
    public RadarUiSettings Radar { get; set; } = new();

    /// <summary>Optional debug overlay layer toggles for 2D radar and 3D scene guides.</summary>
    public MechanicsDebugOverlaySettings Debug { get; set; } = new();

    /// <summary>Geometric margins and SRD cooperative parameters.</summary>
    public MechanicsCoopSettings Coop { get; set; } = new();

    /// <summary>Optional custom duties directory override (empty uses runtime Duties/ directory).</summary>
    public string CustomDutiesDirectory { get; set; } = string.Empty;

    /// <summary>Per-duty persisted strategy selection overrides keyed by dutyKey.</summary>
    public Dictionary<string, DutyStrategySelection> EncounterStrategies { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns whether the solver and hazard sensor should be active this frame.
    /// Strictly lazy: returns false when disabled (unless the standalone 2D radar is explicitly enabled)
    /// or when enabled with movement control, 2D radar, and 3D scene guides all turned off.
    /// </summary>
    public bool ComputeIsEffectivelyActive()
    {
        var radarOn = Radar?.Enabled == true;
        var sceneOn = Radar?.ShowWorld3DOverlay == true;
        return Enabled ? (ControlMovement || radarOn || sceneOn) : radarOn;
    }

    /// <summary>Normalizes nullable nested members and numeric bounds.</summary>
    public MechanicsSettings Normalize()
    {
        Radar ??= new RadarUiSettings();
        Radar.Normalize();

        Debug ??= new MechanicsDebugOverlaySettings();

        Coop ??= new MechanicsCoopSettings();
        Coop.Normalize();

        NetworkLatencyCapMs = float.IsFinite(NetworkLatencyCapMs)
            ? Math.Clamp(NetworkLatencyCapMs, 0f, LatencyBudgetModel.MaxNetworkRttMs)
            : LatencyBudgetModel.DefaultNetworkRttMs;
        MobilityPolicy = Enum.IsDefined(MobilityPolicy)
            ? MobilityPolicy
            : MobilityExecutionPolicy.Conservative;
        OverworldMaturity = Enum.IsDefined(OverworldMaturity)
            ? OverworldMaturity
            : OverworldMaturityPolicy.VerifiedOnly;
        ActiveStrategyProfileId = NormalizeStrategyProfileId(ActiveStrategyProfileId);
        CustomDutiesDirectory ??= string.Empty;

        var normalized = new Dictionary<string, DutyStrategySelection>(StringComparer.OrdinalIgnoreCase);
        if (EncounterStrategies is not null)
        {
            foreach (var kv in EncounterStrategies)
            {
                if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value is null)
                    continue;

                kv.Value.StrategyId ??= string.Empty;
                kv.Value.OptionOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                normalized[kv.Key.Trim()] = kv.Value;
            }
        }

        EncounterStrategies = normalized;
        return this;
    }

    /// <summary>Returns the effective strategy selection for a given dutyKey.</summary>
    public DutyStrategySelection GetEffectiveSelection(string? dutyKey)
    {
        if (!string.IsNullOrWhiteSpace(dutyKey)
            && EncounterStrategies is not null
            && EncounterStrategies.TryGetValue(dutyKey.Trim(), out var saved)
            && saved is not null)
        {
            return new DutyStrategySelection
            {
                StrategyId = string.IsNullOrWhiteSpace(saved.StrategyId)
                    ? NormalizeStrategyProfileId(ActiveStrategyProfileId)
                    : saved.StrategyId.Trim(),
                OptionOverrides = saved.OptionOverrides is not null
                    ? new Dictionary<string, string>(saved.OptionOverrides, StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            };
        }

        return new DutyStrategySelection
        {
            StrategyId = NormalizeStrategyProfileId(ActiveStrategyProfileId)
        };
    }

    /// <summary>Gets or creates a mutable persisted strategy selection entry for a dutyKey.</summary>
    public DutyStrategySelection GetOrCreateEncounterSelection(string dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            throw new ArgumentException("dutyKey must not be empty.", nameof(dutyKey));

        EncounterStrategies ??= new Dictionary<string, DutyStrategySelection>(StringComparer.OrdinalIgnoreCase);
        var trimmed = dutyKey.Trim();
        if (!EncounterStrategies.TryGetValue(trimmed, out var existing) || existing is null)
        {
            existing = new DutyStrategySelection();
            EncounterStrategies[trimmed] = existing;
        }

        existing.StrategyId ??= string.Empty;
        existing.OptionOverrides ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        return existing;
    }

    /// <summary>Clears any per-duty strategy override.</summary>
    public bool ResetEncounterStrategy(string? dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || EncounterStrategies is null)
            return false;

        return EncounterStrategies.Remove(dutyKey.Trim());
    }

    /// <summary>Normalizes a global strategy profile identifier.</summary>
    public static string NormalizeStrategyProfileId(string? profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
            return StrategyProfileGame8;

        var trimmed = profileId.Trim();
        if (string.Equals(trimmed, StrategyProfileMoogle, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "cn_moogle", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "cn-moogle", StringComparison.OrdinalIgnoreCase))
            return StrategyProfileMoogle;
        if (string.Equals(trimmed, StrategyProfileWildUnified, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "wild-unified", StringComparison.OrdinalIgnoreCase))
            return StrategyProfileWildUnified;
        if (string.Equals(trimmed, StrategyProfileNaPf, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "na-pf", StringComparison.OrdinalIgnoreCase))
            return StrategyProfileNaPf;
        if (string.Equals(trimmed, StrategyProfileGame8, StringComparison.OrdinalIgnoreCase))
            return StrategyProfileGame8;
        return trimmed;
    }
}
