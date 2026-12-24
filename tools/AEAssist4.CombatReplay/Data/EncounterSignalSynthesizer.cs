namespace AEAssist4.CombatReplay.Data;

/// <summary>
/// 6 大绝境战（UCOB/UWU/TEA/DSW2/TOP/FRU）及通用高难 FFLogs 缺失客户端信号反推合成器：
/// 仅使用与 <c>data/duties/scripts/</c> 严格对齐的真实事件 ID 进行确定性反推；
/// 无法从 FFLogs 精确反推的客户端私有事件诚实保留在 <see cref="FidelityReport.UnsatisfiedClientOnlyComponents"/> 中，绝不注入伪造 ID。
/// </summary>
public static class EncounterSignalSynthesizer
{
    // 对齐 data/duties/scripts/ucob/UcobEncounterScript.cs
    private const uint UcobNeurolinkEventObjDataId = 0x1E88FFu;

    // 对齐 data/duties/scripts/tea/TeaEncounterScript.cs
    private const uint TeaIconLimitCutBase = 0x4Fu;

    // 对齐 data/duties/scripts/dsw2/Dsw2EncounterScript.cs
    private const uint Dsw2SidPrey = 0x0B7Eu;
    private const uint Dsw2IconPrey = 0x004Au;

    /// <summary>对输入时间线执行副本专属信号反推补齐并返回增强后的时间线与忠实度报告。</summary>
    public static (ReplayFightTimeline Timeline, FidelityReport Fidelity) Synthesize(
        ReplayFightTimeline timeline,
        string? encounterKey)
    {
        ArgumentNullException.ThrowIfNull(timeline);

        if (timeline.SourceKind == ReplayInputSourceKind.CombatLogV1)
        {
            return (timeline, new FidelityReport
            {
                Tier = ReplayFidelityTier.L1CombatLogFull,
                SynthesizedEventCount = 0,
                ActiveModuleComponents = ["full-combat-log-events", "entities", "statuses", "casts"],
                UnsatisfiedClientOnlyComponents = [],
            });
        }

        var key = (encounterKey ?? timeline.ModuleKeyHint ?? string.Empty).Trim().ToLowerInvariant();
        var addedEvents = new List<ReplayTimelineEvent>();
        var addedActors = new List<ReplayActorTrack>();
        var breakdown = new Dictionary<string, int>(StringComparer.Ordinal);
        var active = new List<string> { "casts", "effects", "statuses", "actor-trajectories" };
        var unsatisfied = new List<string>();
        var nextSeq = timeline.Events.Count > 0 ? timeline.Events.Max(static e => e.Sequence) + 1 : 1;

        void Count(string category, int delta = 1)
        {
            breakdown[category] = breakdown.GetValueOrDefault(category) + delta;
        }

        switch (key)
        {
            case "ucob":
                SynthesizeUcob(timeline, addedActors, addedEvents, ref nextSeq, Count);
                if (addedActors.Count > 0)
                    active.Add("ucob-neurolink-eventobj-synth");
                // UcobEncounterScript 监听真实 NpcYell 6492..6508，FFLogs 不含三段台词原文，诚实留空。
                unsatisfied.Add("ucob-nael-quote-npcyell");
                unsatisfied.Add("map-effect-visuals");
                break;

            case "uwu":
                // UwuEncounterScript 不使用伪造的 0x0087 头标；诚实标注缺失的客户端私有信号。
                active.Add("uwu-awakening-buff-tracking");
                unsatisfied.Add("uwu-gaol-headmarker");
                unsatisfied.Add("map-effect-visuals");
                break;

            case "tea":
                SynthesizeTea(timeline, addedEvents, ref nextSeq, Count);
                if (addedEvents.Count > 0)
                    active.Add("tea-limitcut-headmarker-synth");
                // TeaEncounterScript 未覆写 OnActorNpcYell，不发射伪造的 NpcYell。
                unsatisfied.Add("tea-ordained-cue");
                unsatisfied.Add("map-effect-visuals");
                break;

            case "dsr":
            case "dsw1":
            case "dsw2":
                SynthesizeDsw2(timeline, addedEvents, ref nextSeq, Count);
                if (addedEvents.Count > 0)
                    active.Add("dsw2-prey-headmarker-synth");
                active.Add("dsw2-mortal-vow-status-tracking");
                unsatisfied.Add("dsw2-tether-visuals");
                unsatisfied.Add("dsw2-map-effect-arena-tiles");
                break;

            case "top":
                // TopEncounterScript 通过真实状态 SidInLine1..4 (0xBBC..0xBBF) 驱动，无需伪造头标。
                active.Add("top-inline-status-tracking");
                unsatisfied.Add("top-blaster-tether");
                unsatisfied.Add("top-tower-eventobj");
                break;

            case "fru":
                // FruEncounterScript 监听真实连线 0xF9/0x11F/0x6E/0x6F 与头标 0x1A4，FFLogs 无对应原文时诚实留空。
                active.Add("fru-cast-and-status-tracking");
                unsatisfied.Add("fru-tether-visuals");
                unsatisfied.Add("fru-mirror-map-effect");
                break;

            default:
                unsatisfied.Add("client-only-event-obj");
                unsatisfied.Add("client-only-map-effect");
                break;
        }

        var tier = addedEvents.Count > 0 || addedActors.Count > 0
            ? ReplayFidelityTier.L2FflogsSynthesized
            : ReplayFidelityTier.L3FflogsCore;

        if (addedEvents.Count == 0 && addedActors.Count == 0)
        {
            return (timeline, new FidelityReport
            {
                Tier = tier,
                SynthesizedEventCount = 0,
                SynthesizedBreakdown = breakdown,
                ActiveModuleComponents = active,
                UnsatisfiedClientOnlyComponents = unsatisfied,
            });
        }

        var mergedActors = new List<ReplayActorTrack>(timeline.Actors.Count + addedActors.Count);
        mergedActors.AddRange(timeline.Actors);
        mergedActors.AddRange(addedActors);

        var mergedEvents = new List<ReplayTimelineEvent>(timeline.Events.Count + addedEvents.Count);
        mergedEvents.AddRange(timeline.Events);
        mergedEvents.AddRange(addedEvents);
        mergedEvents.Sort(static (a, b) =>
        {
            var cmp = a.AtMs.CompareTo(b.AtMs);
            return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
        });

        var enhanced = new ReplayFightTimeline
        {
            SourceKind = timeline.SourceKind,
            FightKey = timeline.FightKey,
            ReportCode = timeline.ReportCode,
            FightId = timeline.FightId,
            EncounterId = timeline.EncounterId,
            TerritoryId = timeline.TerritoryId,
            ModuleKeyHint = timeline.ModuleKeyHint,
            DutyName = timeline.DutyName,
            DurationMs = timeline.DurationMs,
            InitialWeatherId = timeline.InitialWeatherId,
            Actors = mergedActors,
            Events = mergedEvents,
            HitRules = timeline.HitRules,
        };

        return (enhanced, new FidelityReport
        {
            Tier = tier,
            SynthesizedEventCount = addedEvents.Count + addedActors.Count,
            SynthesizedBreakdown = breakdown,
            ActiveModuleComponents = active,
            UnsatisfiedClientOnlyComponents = unsatisfied,
        });
    }

    private static void SynthesizeUcob(
        ReplayFightTimeline timeline,
        List<ReplayActorTrack> addedActors,
        List<ReplayTimelineEvent> addedEvents,
        ref int nextSeq,
        Action<string, int> count)
    {
        // P1 拘束器（EventObj 0x1E88FF）合成：按双塔 75% / 45% 血量时刻 Boss 坐标落点。
        if (timeline.Actors.Any(static a => a.DataId == UcobNeurolinkEventObjDataId))
            return;

        var boss = timeline.Actors.FirstOrDefault(static a => a.Kind == ReplayEntityKind.Boss);
        if (boss is null || boss.Waypoints.Count < 2)
            return;

        float maxHp = boss.Waypoints.Max(static w => w.CurrentHp ?? 0L);
        if (maxHp <= 0f)
            maxHp = boss.MaxHp;

        ReadOnlySpan<float> thresholds = [0.75f, 0.45f];
        for (var tIdx = 0; tIdx < thresholds.Length; tIdx++)
        {
            var targetHp = maxHp * thresholds[tIdx];
            var wp = boss.Waypoints.FirstOrDefault(w => w.CurrentHp is > 0 && w.CurrentHp.Value <= targetHp);
            if (wp == default)
                continue;

            var synthId = 900_100L + tIdx;
            addedActors.Add(new ReplayActorTrack
            {
                ActorId = synthId,
                ObjectId = (ulong)(0x4000_1000L + tIdx),
                DataId = UcobNeurolinkEventObjDataId,
                Name = $"SynthNeurolink_{tIdx + 1}",
                Kind = ReplayEntityKind.EventObj,
                HitboxRadiusYalms = 1.5f,
                MaxHp = 0u,
                InitialTargetable = false,
                SpawnAtMs = wp.AtMs,
                Waypoints = [new ReplayActorWaypoint(wp.AtMs, wp.X, wp.Z, 0f, false)],
            });
            addedEvents.Add(new ReplayTimelineEvent
            {
                Sequence = nextSeq++,
                AtMs = wp.AtMs,
                Kind = ReplayTimelineEventKind.EventObjSpawn,
                SourceActorId = synthId,
                SourceDataId = UcobNeurolinkEventObjDataId,
                X = wp.X,
                Z = wp.Z,
                Label = "synth:neurolink",
            });
            count("neurolink-eventobj", 1);
        }
    }

    private static void SynthesizeTea(
        ReplayFightTimeline timeline,
        List<ReplayTimelineEvent> addedEvents,
        ref int nextSeq,
        Action<string, int> count)
    {
        // P3 麻将（对齐 TeaEncounterScript.IconLimitCutBase = 0x4F，1..8 映射 0x4F..0x56）。
        var limitCutOrder = 0;
        var marked = new HashSet<long>();
        foreach (var ev in timeline.Events)
        {
            if (ev.Kind == ReplayTimelineEventKind.ActionEffect
                && ev.ActionId is 18532u or 18533u or 18534u
                && ev.TargetActorId.HasValue
                && marked.Add(ev.TargetActorId.Value)
                && limitCutOrder < 8)
            {
                limitCutOrder++;
                addedEvents.Add(new ReplayTimelineEvent
                {
                    Sequence = nextSeq++,
                    AtMs = Math.Max(0L, ev.AtMs - 10_000L),
                    Kind = ReplayTimelineEventKind.Headmarker,
                    SourceActorId = ev.SourceActorId,
                    TargetActorId = ev.TargetActorId,
                    ActionId = (uint)(TeaIconLimitCutBase + limitCutOrder - 1),
                    AuxValue = (uint)limitCutOrder,
                    Label = $"synth:tea-limitcut-{limitCutOrder}",
                });
                count("tea-limitcut-marker", 1);
            }
        }
    }

    private static void SynthesizeDsw2(
        ReplayFightTimeline timeline,
        List<ReplayTimelineEvent> addedEvents,
        ref int nextSeq,
        Action<string, int> count)
    {
        // 对齐 Dsw2EncounterScript：由真实状态 SidPrey (0x0B7E) 精确映射头标 IconPrey (0x004A)。
        foreach (var ev in timeline.Events)
        {
            if (ev.Kind == ReplayTimelineEventKind.StatusApplied
                && ev.TargetActorId.HasValue
                && ev.ActionId == Dsw2SidPrey)
            {
                addedEvents.Add(new ReplayTimelineEvent
                {
                    Sequence = nextSeq++,
                    AtMs = ev.AtMs,
                    Kind = ReplayTimelineEventKind.Headmarker,
                    SourceActorId = ev.SourceActorId,
                    TargetActorId = ev.TargetActorId,
                    ActionId = Dsw2IconPrey,
                    Label = "synth:dsw2-prey-headmarker",
                });
                count("dsw2-prey-headmarker", 1);
            }
        }
    }
}
