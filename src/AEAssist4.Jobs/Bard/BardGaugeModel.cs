using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Jobs.Bard;

// 诗人的量谱模型：槽位读写、效果、计时、字段解释、钳位与初值全在这里。
// Army's Muse / Army's Ethos 的层数与剩余是本模型的私有状态（契约载荷 `BardGauge` 里没有），只经
// `TryReadField` 的实例路径读出。钳位是内容知识而非宿主判定：发布器只查结构，这里钳住是为了让推演读数
// 与真机读数同处一个范围。
internal sealed class BardGaugeModel : JobGaugeModel
{
    /// <summary>灵魂之声上限；数值在 <see cref="BardGaugeFacts"/>，这里只是本文件的短名。</summary>
    private const int MaxSoulVoice = BardGaugeFacts.MaxSoulVoice;

    /// <summary>量谱载荷结构版本；契约固定为 1，本包自带常量，不依赖模拟世界。</summary>
    private const int PayloadSchemaVersion = 1;

    // 诗心上限按当前战歌分：放浪神 3 档（Pitch Perfect 按档数消费）、军神 4 档、贤者不显示层数。
    // 共用一个数会把军神的上界套到另外两首上。数值在 `BardGaugeFacts`。
    private static byte MaxRepertoireFor(BardSong song) => (byte)BardGaugeFacts.MaxRepertoireFor(song);

    // 贤者的叙事谣的诗心不显示层数，效果是即时把碎心箭/死亡箭雨（与失血箭共用复唱组 9）的复唱减 7.5 秒。
    private const ushort HeartbreakRecastGroup = BardGaugeFacts.HeartbreakRecastGroup;
    private const long BalladRecastReductionMs = BardGaugeFacts.BalladRecastReductionMs;

    // 78 级特性的两条出口（官方 Job Guide 7.5）：军神身上有诗心时唱贤者歌/放浪神歌 → Army's Muse 10 秒；
    // 军神与诗心自然到期而不换歌 → Army's Ethos 30 秒，它不带速度，只把到期那刻的层数存下来，
    // 让下一次切歌照样拿得到 Muse。真机上这是"把 Muse 推迟到团辅窗口"的唯一途径，没有它"晚点切歌"
    // 在推演里严格劣于"立刻切歌"。数值在 `BardGaugeFacts`。
    private const long MuseDurationMs = BardGaugeFacts.MuseDurationMs;
    private const byte MuseMaxStacks = BardGaugeFacts.MuseMaxStacks;

    // Army's Ethos 的持仓时长。它只存层数、不给速度，所以不进 `ActionSpeedMultiplier`。
    private const long EthosDurationMs = BardGaugeFacts.EthosDurationMs;

    // Soul Voice 特性（80 级）：每次获得诗心 +5 灵魂之声。
    private const int SoulVoicePerRepertoire = BardGaugeFacts.SoulVoicePerRepertoire;

    // 军神的加护剩余时长（0 = 没有）。层数在唱新歌那一刻定死，之后不随诗心变。
    private long _museRemainingMs;
    private byte _museStacks;
    // Army's Ethos 剩余时长与它存下来的层数（军神自然到期时从诗心搬过来，0 = 没有）。
    private long _ethosRemainingMs;
    private byte _ethosStacks;

    private BardGauge? _gauge;

    // 当前这首歌已经走过的毫秒数（`SetSong` 时归零）。诗心判定按它的 3 秒边界走；
    // 45 秒自然到期那一次不判（边界严格小于歌时长）。
    private long _songElapsedMs;

    // 脚本化诗心的两个下标（只有声明了 `SimulatedProcScript` 才用）：
    //   `_songOrdinal` = 当前是第几首歌（1-based，按唱歌计；0 = 还没唱过）；
    //   `_scriptTicksInSong` = 这首歌开始以来判定了多少次（只数歌生效期间的判定）。
    // 两个下标随量谱模型走：死亡换新模型时从新量谱那一首重新起数。
    private int _songOrdinal = 1;
    private int _scriptTicksInSong;

    // 待世界取走的复唱推进（贤者诗心）。世界在 `AdvanceGauge` 之后取走并施加到复唱组。
    private ushort _pendingRecastGroup;
    private long _pendingRecastMs;

    public override JobGaugeKind Kind => JobGaugeKind.Bard;

    /// <summary>这首歌生效以来判定了几次（换歌/死亡归零）；当前只是模拟侧读数，未与真机探针对照。</summary>
    public override int SongProcCount => _scriptTicksInSong;

    // 歌会到期，所以这个职业的计时要推。
    public override GaugeTimeScope TimeScope => GaugeTimeScope.Timers;

    /// <summary>默认量谱：模拟器的量谱来源一直只给诗人那一份。</summary>
    public static JobGaugeModel CreateDefault() => new BardGaugeModel
    {
        _gauge = new BardGauge(BardSong.WanderersMinuet, 30_000, 2, 80, BardCoda.Wanderer, BardCoda.Mage, BardCoda.None)
    };

    /// <summary>死亡把这份量谱清空：歌/灵魂之声/诗心/尾声/军神加护与 Ethos 全归零，脚本下标回到"还没唱过"。</summary>
    public override void ResetToEmpty()
    {
        // 必须是零值 `BardGauge`，不是 `default`：`_gauge` 是 `BardGauge?`，`default` 是 null，
        // 世界会当成"没有量谱"，之后所有量谱效果（包括唱歌）都被静默跳过。
        _gauge = new BardGauge(BardSong.None, 0, 0, 0, BardCoda.None, BardCoda.None, BardCoda.None);
        _museRemainingMs = 0;
        _museStacks = 0;
        _ethosRemainingMs = 0;
        _ethosStacks = 0;
        _songElapsedMs = 0;
        _songOrdinal = 0;
        _scriptTicksInSong = 0;
        _pendingRecastGroup = 0;
        _pendingRecastMs = 0;
    }

    public override void SetPayload(in JobGaugePayload payload)
    {
        _gauge = payload.Bard;
        // 换一份量谱 = 换一个局面。军神加护不是量谱字段，跟着这份载荷清掉，否则新局会带上上一局的加速。
        _museRemainingMs = 0;
        _museStacks = 0;
        _ethosRemainingMs = 0;
        _ethosStacks = 0;
        // 脚本下标跟着载荷重新起数：铺进来的量谱里已经在唱 → 那首歌是第 1 首；空量谱 → 还没唱过。
        _songOrdinal = payload.Bard is { ActiveSong: not BardSong.None } ? 1 : 0;
        _scriptTicksInSong = 0;
        _songElapsedMs = 0;
        _pendingRecastGroup = 0;
        _pendingRecastMs = 0;
    }

    public override JobGaugePayload GetPayload() =>
        new(JobGaugeKind.Bard, PayloadSchemaVersion, _gauge);

    public override void Apply(in SimulatedGaugeEffect effect)
    {
        // 没有诗人量谱时无从施加：不抛也不编一个量谱出来，静默跳过与"这个动作没有量谱后果"同义。
        if (_gauge is not { } bard)
            return;

        // 78 级特性的两条出口都在"唱贤者歌/放浪神歌"这一刻结算（见 `GrantMuse`）。
        // 读的是 `bard`（旧量谱），写入在下面的 switch 里——顺序反过来只能读到归零后的诗心。
        if (effect.Kind == SimulatedGaugeEffectKind.Set
            && effect.Field.Id == SimulatedGaugeFieldId.ActiveSong
            && (BardSong)effect.Value is BardSong.MagesBallad or BardSong.WanderersMinuet)
        {
            GrantMuse(bard);
        }

        _gauge = effect.Kind switch
        {
            // Set：写入值。诗人只有活动歌这一条 Set，时长跟着起转、诗心归零（真机换歌即重新开始），
            // 同时给这首歌的尾声（官方词条 "Grants ... Coda upon singing ..."）。
            SimulatedGaugeEffectKind.Set when effect.Field.Id == SimulatedGaugeFieldId.ActiveSong => WithCoda(
                bard with
                {
                    ActiveSong = (BardSong)effect.Value,
                    SongRemainingMs = effect.DurationMs,
                    Repertoire = 0
                },
                CodaFor((BardSong)effect.Value)),
            SimulatedGaugeEffectKind.Add when effect.Field.Id == SimulatedGaugeFieldId.SoulVoice => bard with
            {
                SoulVoice = Clamp(bard.SoulVoice + effect.Delta, MaxSoulVoice)
            },
            // 获得诗心（九天连箭 +1）时同步灵魂之声；消耗诗心（Pitch Perfect -4）不加。
            SimulatedGaugeEffectKind.Add when effect.Field.Id == SimulatedGaugeFieldId.Repertoire =>
                effect.Delta > 0
                    ? GrantRepertoire(bard, effect.Delta)
                    : bard with { Repertoire = Clamp(bard.Repertoire + effect.Delta, MaxRepertoireFor(bard.ActiveSong)) },
            // 光明神的最终乐章消耗全部尾声：伤害加成与返场余音的威力都由"消耗了几种"决定，
            // 所以必须在施加 2964/3863 之前清掉（层数在清除之前的快照上读）。
            SimulatedGaugeEffectKind.ClearCodas => bard with
            {
                Coda1 = BardCoda.None,
                Coda2 = BardCoda.None,
                Coda3 = BardCoda.None
            },
            // 本职业没有这个字段：不改（与"效果不发生"同义）。
            _ => bard
        };

        // 每唱一首歌就是脚本里的下一首（1-based）：重复唱同一首也算新的一首，因为真机换歌会清诗心并重新起转。
        // 诗心判定相位在这里归零：歌自己的 3 秒计时器从 0 起算。
        if (effect.Kind == SimulatedGaugeEffectKind.Set
            && effect.Field.Id == SimulatedGaugeFieldId.ActiveSong)
        {
            _songElapsedMs = 0;
            if (effect.Value != (int)BardSong.None)
            {
                _songOrdinal++;
                _scriptTicksInSong = 0;
            }
        }
    }

    // 歌 → 它给的尾声。没在唱时不给任何尾声。
    private static BardCoda CodaFor(BardSong song) => song switch
    {
        BardSong.MagesBallad => BardCoda.Mage,
        BardSong.ArmysPaeon => BardCoda.Army,
        BardSong.WanderersMinuet => BardCoda.Wanderer,
        _ => BardCoda.None
    };

    // 唱贤者歌/放浪神歌这一刻，把两条出口合并成一次 Muse 结算：
    //   1. 旧歌是军神且身上有诗心 → 层数 = 诗心（词条 "at least one stack of Repertoire"）；
    //   2. 身上有 Army's Ethos → 层数 = 它存的那份，并把 Ethos 用掉（一次换歌换一次 Muse）。
    // 两条同时成立时取层数多的那份：真机上 Ethos 来自"军神已自然到期"，那刻诗心已归零，两者不会真的冲突；
    // 取大是防御性写法，不会造出比任一来源更高的加速。
    private void GrantMuse(in BardGauge gauge)
    {
        var stacks = gauge.ActiveSong == BardSong.ArmysPaeon ? gauge.Repertoire : 0;
        if (_ethosRemainingMs > 0 && _ethosStacks > 0)
        {
            stacks = Math.Max(stacks, _ethosStacks);
            _ethosRemainingMs = 0;
            _ethosStacks = 0;
        }

        if (stacks <= 0)
            return;

        _museStacks = (byte)Math.Min(stacks, MuseMaxStacks);
        _museRemainingMs = MuseDurationMs;
    }

    // 尾声最多三种；已经在身上就不再加一条，否则填第一个空槽。三个槽都满只可能是数据错了——
    // 保持原样（不抛）：量谱是内容，坏一个字段不该把整帧打断。
    private static BardGauge WithCoda(BardGauge gauge, BardCoda coda)
    {
        if (coda == BardCoda.None)
            return gauge;
        if (gauge.Coda1 == coda || gauge.Coda2 == coda || gauge.Coda3 == coda)
            return gauge;
        if (gauge.Coda1 == BardCoda.None)
            return gauge with { Coda1 = coda };
        if (gauge.Coda2 == BardCoda.None)
            return gauge with { Coda2 = coda };
        if (gauge.Coda3 == BardCoda.None)
            return gauge with { Coda3 = coda };
        return gauge;
    }

    // 尾声种类数（派生字段，不是载荷里的独立槽位）。
    private static int CodaCountOf(in BardGauge gauge)
    {
        var count = 0;
        if (gauge.Coda1 != BardCoda.None) count++;
        if (gauge.Coda2 != BardCoda.None) count++;
        if (gauge.Coda3 != BardCoda.None) count++;
        return count;
    }

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript) =>
        AdvanceTime(deltaMs, nowMs, procSeed, procScript, byte.MaxValue);

    public override void AdvanceTime(long deltaMs, long nowMs, ulong procSeed, SimulatedProcScript? procScript, byte playerLevel)
    {
        if (deltaMs <= 0)
            return;

        // 军神的加护与 Ethos 独立于当前在唱什么（它们恰恰在换掉/到期军神之后才成立），
        // 所以要在"没在唱歌就提前 return"之前推。
        if (_museRemainingMs > 0)
        {
            _museRemainingMs = Math.Max(0, _museRemainingMs - deltaMs);
            if (_museRemainingMs == 0)
                _museStacks = 0;
        }

        if (_ethosRemainingMs > 0)
        {
            _ethosRemainingMs = Math.Max(0, _ethosRemainingMs - deltaMs);
            if (_ethosRemainingMs == 0)
                _ethosStacks = 0;
        }

        if (_gauge is not { } bard || bard.ActiveSong == BardSong.None)
            return;

        // 诗心判定按歌自己的 3 秒计时器走：起唱/换歌时 `_songElapsedMs` 归零，边界 3、6、…
        // 每个边界判一次；严格小于歌时长（45 s 的 15 个边界里 45.0 s 那次不判，剩 14 次）。
        var songEndElapsed = _songElapsedMs + bard.SongRemainingMs;
        var newElapsed = _songElapsedMs + deltaMs;
        var judgeUntil = Math.Min(newElapsed, songEndElapsed - 1);
        if (judgeUntil >= GlobalProcIntervalMs)
        {
            var firstBoundary = (_songElapsedMs / GlobalProcIntervalMs) + 1;
            var lastBoundary = judgeUntil / GlobalProcIntervalMs;
            for (var boundary = firstBoundary; boundary <= lastBoundary; boundary++)
            {
                // 判定的绝对时刻 = 本段末尾的世界时钟 − 末尾到该边界的距离。必须换算成绝对时刻：
                // 语义键靠它跨歌唯一（歌内序号两首歌会撞车），且"这一段切了几刀"绝不能影响键。
                var atMs = nowMs - (newElapsed - (boundary * GlobalProcIntervalMs));
                JudgeRepertoire(procScript, procSeed, atMs, (int)boundary, playerLevel);
            }
        }

        var remaining = bard.SongRemainingMs - deltaMs;
        // 到期必须结束歌（活动歌回 None、诗心归零），而不是把剩余钳到 0 却仍报那首歌：
        // 后者会让这首歌永远在生效，换歌规则永远不触发。
        if (remaining <= 0)
        {
            var expired = _gauge ?? bard;
            // 军神自然到期（没有换歌）且身上还有诗心 → 存成 Army's Ethos。
            if (expired.ActiveSong == BardSong.ArmysPaeon && expired.Repertoire > 0)
            {
                _ethosStacks = Math.Min(expired.Repertoire, MuseMaxStacks);
                _ethosRemainingMs = EthosDurationMs;
            }

            _gauge = expired with { ActiveSong = BardSong.None, SongRemainingMs = 0, Repertoire = 0 };
            _songElapsedMs = 0;
            return;
        }

        _songElapsedMs = newElapsed;
        // 判定可能刚改过诗心/灵魂之声：用当前量谱写剩余时间，不能拿判定前的 `bard` 快照覆盖。
        if (_gauge is { } current)
            _gauge = current with { SongRemainingMs = remaining };
    }

    /// <summary>歌的 3 秒计时器走过一个边界。数值在 <see cref="BardGaugeFacts"/>。</summary>
    private const long GlobalProcIntervalMs = BardGaugeFacts.SongProcIntervalMs;

    // 歌的 3 秒计时器判了一次。没脚本就采样：`(seed, SongRepertoire, 绝对时刻, 歌内边界序号)` 决定给不给，
    // 键落在绝对时刻上而不是调用序号上，于是"这一刀 `Advance` 切多细"不会平移运气。
    // 结果是独立伯努利（80 %），不是"每 5 次给前 4 次"的网格：后者均值对，但方差、连击长度与相邻相关全错，
    // 而那正是策略要应对的东西。有脚本时由 `RepertoirePerSong[第几首歌][这首歌第几次判定]` 决定，越界 = 不给。
    private void JudgeRepertoire(SimulatedProcScript? procScript, ulong procSeed, long atMs, int boundary, byte playerLevel)
    {
        if (_gauge is not { } bard || bard.ActiveSong == BardSong.None)
            return;

        var tickInSong = _scriptTicksInSong++;
        var granted = procScript is { RepertoirePerSong.Count: > 0 } script
            ? ScriptedGrant(script, tickInSong)
            : SimulatedProcSampler.Judge(
                procSeed,
                SimulatedProcSource.SongRepertoire,
                atMs,
                boundary,
                BardGaugeFacts.ProcPermille,
                SimulatedProcSampler.Permille);

        if (!granted)
            return;

        // 自然判定与九天连箭共用获得诗心的后果，不按来源分两套机制；灵魂之声受 80 级特性门控。
        _gauge = GrantRepertoire(bard, 1, grantSoulVoice: playerLevel >= BardGaugeFacts.SoulVoiceLevel);
    }

    // 脚本里这一跳的判决。不分配：只读两个下标。`_songOrdinal` 是 1-based（0 = 还没唱过），
    // 越界（脚本没有这首歌/这一跳）按"不给"处理。
    private bool ScriptedGrant(SimulatedProcScript script, int tickInSong)
    {
        var songIndex = _songOrdinal - 1;
        var songs = script.RepertoirePerSong;
        if ((uint)songIndex >= (uint)songs.Count)
            return false;

        var ticks = songs[songIndex];
        return (uint)tickInSong < (uint)ticks.Count && ticks[tickInSong];
    }

    // 获得诗心是一次事件，不等于可见层数的增加：军神/放浪神满层仍给灵魂之声；
    // 贤者的同一事件即时减复唱而不存层数。自然判定与九天连箭都走这里。
    private BardGauge GrantRepertoire(in BardGauge gauge, int stacks, bool grantSoulVoice = true)
    {
        if (stacks <= 0 || gauge.ActiveSong == BardSong.None)
            return gauge;
        if (gauge.ActiveSong == BardSong.MagesBallad)
        {
            _pendingRecastGroup = HeartbreakRecastGroup;
            _pendingRecastMs += BalladRecastReductionMs * stacks;
        }
        var nextSoulVoice = grantSoulVoice
            ? Clamp(gauge.SoulVoice + (SoulVoicePerRepertoire * stacks), MaxSoulVoice)
            : gauge.SoulVoice;
        return gauge with
        {
            Repertoire = Clamp(gauge.Repertoire + stacks, MaxRepertoireFor(gauge.ActiveSong)),
            SoulVoice = nextSoulVoice
        };
    }

    // 下一条诗心判定边界。正好落在歌结束那一刻的边界不判（与 `AdvanceTime` 的 `judgeUntil` 同口径），
    // 那种情况返回"没有"。
    public override long NextProcAtMs(long nowMs)
    {
        if (_gauge is not { } gauge || gauge.ActiveSong == BardSong.None)
            return long.MaxValue;

        var songEndElapsed = _songElapsedMs + gauge.SongRemainingMs;
        var next = ((_songElapsedMs / GlobalProcIntervalMs) + 1) * GlobalProcIntervalMs;
        if (next >= songEndElapsed)
            return long.MaxValue;
        return nowMs + (next - _songElapsedMs);
    }

    // 量谱自己的定时边界：歌结束、Muse 到期、Ethos 到期。三者都会改动作速度或资源读法，
    // 值得在事件时刻求值一次，而不是等下一次固定步进顺带看见。
    public override long NextTimerBoundaryAtMs(long nowMs)
    {
        var next = long.MaxValue;
        if (_museRemainingMs > 0)
            next = Math.Min(next, nowMs + _museRemainingMs);
        if (_ethosRemainingMs > 0)
            next = Math.Min(next, nowMs + _ethosRemainingMs);
        if (_gauge is { ActiveSong: not BardSong.None } gauge && gauge.SongRemainingMs > 0)
            next = Math.Min(next, nowMs + gauge.SongRemainingMs);
        return next;
    }

    public override bool TryTakeRecastAdvance(out ushort recastGroup, out long advanceMs)
    {
        if (_pendingRecastMs <= 0)
        {
            recastGroup = 0;
            advanceMs = 0;
            return false;
        }

        recastGroup = _pendingRecastGroup;
        advanceMs = _pendingRecastMs;
        _pendingRecastMs = 0;
        return true;
    }

    // 官方与真机：只有军神的赞美歌给 4%/层的读条与复唱加速（最多 4 层）。放浪神的诗心是 Pitch Perfect 的档数，
    // 贤者的诗心是即时减复唱——两首都不改 GCD 速度。78 级之后还有第二条来源（军神加护 1/2/4/12%），
    // 两条不会同时生效（加护只在离开军神之后），所以按"军神在唱 → 看层数；否则 → 看加护"取值。
    // Army's Ethos 不加进来：官方只给 Muse 写 potency，Ethos 是把层数存下来等下一次切歌。
    public override float ActionSpeedMultiplier
    {
        get
        {
            if (_gauge is { ActiveSong: BardSong.ArmysPaeon, Repertoire: > 0 } paeon)
                return MathF.Max(0.84f, 1f - 0.04f * paeon.Repertoire);
            if (_museRemainingMs > 0 && _museStacks > 0)
                return MathF.Max(0.88f, 1f - BardGaugeFacts.MuseSpeedFor(_museStacks));
            return 1f;
        }
    }

    /// <summary>
    /// 读一个字段，两条路且顺序不能反：先查 <see cref="TryReadFieldOf"/>（载荷本身算得出来的四个字段与尾声数），
    /// 再读本模型的私有字段（Army's Muse / Ethos 的层数与剩余，`BardGauge` 里没有）。
    /// </summary>
    /// <remarks>
    /// 静态版不能塞进私有状态：它被 `JobGaugeModel.TryReadField` 用来对着"这一发落下之前的那份载荷"判条件
    /// （例如"有诗心才能打完美音调"），那种判定只认载荷，否则会被当前模型的私有计时器污染。
    /// 两组私有读数只读：不参与 `Apply`/`AdvanceTime` 的任何判定，也没有写入口。
    /// </remarks>
    public override bool TryReadField(SimulatedGaugeFieldId field, out int value)
    {
        if (TryReadFieldOf(_gauge, field, out value))
            return true;

        switch (field)
        {
            case SimulatedGaugeFieldId.MuseStacks:
                value = _museStacks;
                return true;
            case SimulatedGaugeFieldId.MuseRemainingMs:
                value = (int)Math.Clamp(_museRemainingMs, 0, int.MaxValue);
                return true;
            case SimulatedGaugeFieldId.EthosStacks:
                value = _ethosStacks;
                return true;
            case SimulatedGaugeFieldId.EthosRemainingMs:
                value = (int)Math.Clamp(_ethosRemainingMs, 0, int.MaxValue);
                return true;
            case SimulatedGaugeFieldId.SongProcCount:
                value = _scriptTicksInSong;
                return true;
            default:
                value = 0;
                return false;
        }
    }

    /// <summary>
    /// 从指定的诗人槽位里读字段。静态版：条件判定要对着"这一发落下之前"那份载荷判，
    /// 不该为此去改任何模型的当前状态。只回答载荷里有的字段：Muse/Ethos 那四个 id 返回 false。
    /// </summary>
    public static bool TryReadFieldOf(BardGauge? gauge, SimulatedGaugeFieldId field, out int value)
    {
        value = 0;
        if (gauge is not { } bard)
            return false;

        switch (field)
        {
            case SimulatedGaugeFieldId.ActiveSong:
                value = (int)bard.ActiveSong;
                return true;
            case SimulatedGaugeFieldId.SoulVoice:
                value = bard.SoulVoice;
                return true;
            case SimulatedGaugeFieldId.Repertoire:
                value = bard.Repertoire;
                return true;
            case SimulatedGaugeFieldId.SongRemainingMs:
                value = (int)Math.Clamp(bard.SongRemainingMs, 0, int.MaxValue);
                return true;
            // 派生字段：三种尾声里有几种在身上。
            case SimulatedGaugeFieldId.CodaCount:
                value = CodaCountOf(bard);
                return true;
            default:
                return false;
        }
    }

    /// <summary>复制一份诗人量谱状态（含判定相位、脚本下标、待施加的复唱推进与军神加护）。</summary>
    public override JobGaugeModel Clone() => new BardGaugeModel
    {
        _gauge = _gauge,
        _songElapsedMs = _songElapsedMs,
        _songOrdinal = _songOrdinal,
        _scriptTicksInSong = _scriptTicksInSong,
        _pendingRecastGroup = _pendingRecastGroup,
        _pendingRecastMs = _pendingRecastMs,
        _museRemainingMs = _museRemainingMs,
        _museStacks = _museStacks,
        _ethosRemainingMs = _ethosRemainingMs,
        _ethosStacks = _ethosStacks
    };

    // 先按有符号算，再夹回允许的范围——与 `ClampHp` 同一个形状。
    private static byte Clamp(int value, byte max) => (byte)Math.Clamp(value, 0, max);
}
