using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 复唱组与充能：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // ── 复唱组（资源条）──────────────────────────────────────────────

    /// <summary>
    /// 一个复唱组的"资源条"。语义与 `Framework/MemApi/AGENTS.md` 的"充能与复唱组"一节逐条一致：
    /// <list type="bullet">
    ///   <item>`TotalMs` = 把整条资源条从空攒满要多久（单次复唱 × 满充能层数）；</item>
    ///   <item>`ElapsedMs` = 当前攒了多少。用掉一层是扣掉单次复唱，不是清零；</item>
    ///   <item>"还要多久能用" = `max(0, PerChargeMs − ElapsedMs)`——Elapsed 一旦超过单次复唱，
    ///         说明手里至少还握着一层，这时动作本来就能按（拿 `Total − Elapsed` 当剩余是错的）；</item>
    ///   <item>"再攒一层" = 满层时 0，否则 `PerChargeMs − (ElapsedMs % PerChargeMs)`，刚用掉那一下要等满一整轮。</item>
    /// </list>
    /// 充能层数与上面两个时长都是从这个 Elapsed 派生出来的，没有第二处记账。
    /// </summary>
    private readonly record struct RecastState(ushort Group, long TotalMs, long ElapsedMs, long PerChargeMs, byte MaxCharges)
    {
        public static RecastState Full(ushort group, long perChargeMs, byte charges) =>
            new(group, perChargeMs * charges, perChargeMs * charges, perChargeMs, charges);

        /// <summary>当前充能层数。</summary>
        public byte Charges => (byte)Math.Clamp(ElapsedMs / PerChargeMs, 0, MaxCharges);

        /// <summary>还要多久才能按（ms）；手里还有层时是 0。</summary>
        public long ReadyInMs => Math.Max(0, PerChargeMs - ElapsedMs);

        /// <summary>再攒一层要多久（ms）；满层或无充能技能是 0。</summary>
        public long NextChargeInMs
        {
            get
            {
                if (MaxCharges <= 1 || Charges >= MaxCharges)
                    return 0;
                var progress = ElapsedMs % PerChargeMs;
                // 刚好整除 = 刚用掉一层，得等满一整轮。
                return progress <= 0 ? PerChargeMs : PerChargeMs - progress;
            }
        }
    }

    /// <summary>一个道具的复唱倒计时。道具不是充能条，就是一个从 0 涨到 Total 的普通计时。</summary>
    private readonly record struct ItemRecastState(uint ItemId, long TotalMs, long ElapsedMs);

    /// <summary>单次复唱时长（毫秒）。声明成 0 的动作当作 1ms——不是"永远就绪"，只是"下一毫秒就绪"，
    /// 这样复唱算术里不会出现除零。GCD 还要乘量谱给出的动作速度倍率（诗人 Repertoire 4%/层）；
    /// 这个乘法的取值点就在"用掉一层"之前，所以这一发自己不会被它刚获得的层数加速。</summary>
    private long PerChargeOf(in SimulatedActionSpec spec)
    {
        var scalesWithGcd = spec.Kind == SimulatedActionKind.Gcd && !spec.UsesAdditionalGlobalCooldown;
        var recast = scalesWithGcd && _gcdDurationOverrideMs is { } overrideMs
            ? overrideMs
            : spec.RecastMs;
        if (spec.UsesSpellSpeed && _spellSpeed is { } speed && _gcdDurationOverrideMs is null)
            recast = SimulatedActionTiming.SpeedScaledMs(recast, speed);
        if (scalesWithGcd)
            recast *= ActionSpeedMultiplier;
        var baseRecastMs = Math.Max(1, (long)recast);
        if (_simulationHooks is { } hooks
            && hooks.AdjustRecastMs(spec.ActionId, (int)Math.Min(baseRecastMs, int.MaxValue), HookWorldView) is { } adjusted)
        {
            return Math.Max(1, adjusted);
        }

        return baseRecastMs;
    }

    // 动作落在哪个复唱组。没声明组的（oGCD/道具）在 `Declare` 里已经被分配了独占组，所以这一跳
    // 实际只为"还没被 `Declare` 装进表里的规格"兜底。三处（读、用掉一层、铺中间态）共用它。
    // 公共 GCD 组号来自职业定义的时间口径（`IJobWorld.Timing.GcdRecastGroup`），所以是实例方法。
    private ushort RecastGroupOf(in SimulatedActionSpec spec) =>
        spec.RecastGroup ?? _timing.GcdRecastGroup;

    private RecastState RecastOf(in SimulatedActionSpec spec)
    {
        var group = RecastGroupOf(spec);
        return GroupRecast(group) ?? RecastState.Full(group, PerChargeOf(spec), spec.Charges);
    }

    // 动作的充能仍然只读主复唱；要判断能不能放，附加公共复唱也必须转好。
    private long RecastReadyInMs(in SimulatedActionSpec spec) => RecastReadyInMs(spec, RecastOf(spec).ReadyInMs);

    private long RecastReadyInMs(in SimulatedActionSpec spec, long main)
        => spec.UsesAdditionalGlobalCooldown
            ? Math.Max(main, GroupRecast(_timing.GcdRecastGroup)?.ReadyInMs ?? 0)
            : main;

    private RecastState? GroupRecast(ushort group) =>
        TryGetByKey<RecastState, ushort, RecastGroupSelector>(_recasts, _recastCount, group, out var state) ? state : null;

    // 找复唱组的条目，没有就按"满条"补一条——从没被碰过的资源条本来就是满的。
    // 这是唯一一处往 `_recasts` 里新增条目的地方：用掉一层与铺中间态都走它，
    // 免得"条目是从哪儿来的"出现第二份实现（两处各写一遍就是两个可能不同的答案）。
    private int EnsureRecastSlot(ushort group, long perChargeMs, byte charges) =>
        IndexOfKeyOrAppend<RecastState, ushort, RecastGroupSelector>(_recasts, ref _recastCount, group,
            RecastState.Full(group, perChargeMs, charges), "复唱组");

    // 值类型键提取器：供定长表泛型特化内联。
    private readonly struct RecastGroupSelector : IKeySelector<RecastState, ushort>
    {
        public ushort Select(in RecastState item) => item.Group;
    }

    // 用掉一层：把已过去量扣掉单次复唱，不是清零。
    // 返回实际消耗的附加 GCD 时长，供取消咏唱时按原值回滚。
    private long UseRecastCharge(in SimulatedActionSpec spec)
    {
        UseRecastCharge(RecastGroupOf(spec), PerChargeOf(spec), spec.Charges);
        if (!spec.UsesAdditionalGlobalCooldown)
            return 0;

        var duration = spec.FixedAdditionalGcdMs > 0
            ? spec.FixedAdditionalGcdMs
            : Math.Max(1, (long)(_gcdDurationMs * ActionSpeedMultiplier));
        UseRecastCharge(_timing.GcdRecastGroup, duration, 1);
        return duration;
    }

    private void UseRecastCharge(ushort group, long perCharge, byte charges)
    {
        var index = EnsureRecastSlot(group, perCharge, charges);
        // 动作速度随状态动态变化：每次消耗充能时按当前速度重算 `PerChargeMs` / `TotalMs`，并将 `ElapsedMs` 钳位到新上限再扣减，避免满条切加速后遗留多余已过去时间。
        var state = _recasts[index];
        var elapsed = Math.Min(state.ElapsedMs, perCharge * state.MaxCharges);
        state = state with
        {
            PerChargeMs = perCharge,
            TotalMs = perCharge * state.MaxCharges
        };
        _recasts[index] = state with { ElapsedMs = Math.Max(0, elapsed - perCharge) };
        // 这一发用掉一层之后，这条资源条下一次转好的时刻要变成一条事件（GCD 组还带排队窗口）。
        ScheduleRecastEvents(group);
    }

    // 复唱的演化就这一条纯函数：Elapsed = min(Total, Elapsed + delta)。攒满就停在满，
    // 越过 Total 的部分丢掉——真实环境里它不钳，但钳住之后的读数与不钳完全一样。
    private void AdvanceRecasts(long deltaMs)
    {
        for (var index = 0; index < _recastCount; index++)
        {
            var state = _recasts[index];
            _recasts[index] = state with { ElapsedMs = Math.Min(state.TotalMs, state.ElapsedMs + deltaMs) };
        }
    }

    // 把某个复唱组的已过去量往前推（贤者的诗心把碎心箭那一组减 7.5 秒就是这条）。
    // 组不存在 = 这条资源条还是满的（从没被碰过），推进没有意义，直接跳过。
    private void AdvanceRecastGroup(ushort group, long advanceMs)
    {
        if (advanceMs <= 0)
            return;

        var index = IndexOfKey<RecastState, ushort, RecastGroupSelector>(_recasts, _recastCount, group);
        if (index < 0)
            return;

        var state = _recasts[index];
        _recasts[index] = state with { ElapsedMs = Math.Min(state.TotalMs, state.ElapsedMs + advanceMs) };
        // 往前推可能让转好时刻提前：重排这一组的复唱事件（旧时刻的那条会按"时间已过"自然失效）。
        ScheduleRecastEvents(group);
    }
}

