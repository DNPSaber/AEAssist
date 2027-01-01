namespace AEAssist4.CombatReplay.Data;

/// <summary>
/// 6 大绝境战（UCOB/UWU/TEA/DSW2/TOP/FRU）及通用高难 FFLogs 缺失客户端信号反推合成器：
/// 仅使用与 <c>data/packs/_official/duties/&lt;dutyKey&gt;/scripts/</c> 严格对齐的真实事件 ID 进行确定性反推；
/// 无法从 FFLogs 精确反推的客户端私有事件诚实保留在 <see cref="FidelityReport.UnsatisfiedClientOnlyComponents"/> 中，绝不注入伪造 ID。
/// </summary>
public static class EncounterSignalSynthesizer
{
    // 对齐 data/packs/_official/duties/ucob/scripts/UcobEncounterScript.cs
    private const uint UcobNeurolinkEventObjDataId = 0x1E88FFu;
    private static readonly Dictionary<uint, long> UcobVoidzoneTtlMs = new()
    {
        [0x1E88FEu] = 40_000L, // LiquidHell
        [0x1E91C1u] = 20_000L, // Hypernova
        [0x1E91D4u] = 15_000L, // Salvation
        [0x1EA7E5u] = 35_000L, // BahamutMoon
        [0x1E9663u] = 20_000L, // EarthShaker
    };

    // 对齐 data/packs/_official/duties/tea/scripts/TeaEncounterScript.cs
    private const uint TeaIconLimitCutBase = 0x4Fu;

    // 对齐 data/packs/_official/duties/dsw2/scripts/Dsw2EncounterScript.cs
    private const uint Dsw2SidPrey = 0x0B7Eu;
    private const uint Dsw2IconPrey = 0x004Au;
    private static readonly Dictionary<uint, long> Dsw2VoidzoneTtlMs = new()
    {
        [0x1EB686u] = 35_000L, // Fire
        [0x1EB682u] = 35_000L, // Ice
        [0x1E8910u] = 12_000L, // Twister
        [0x1EB684u] = 25_000L, // LiquidHeaven
        [0x1EB683u] = 30_000L, // AkhMorn
    };

    // 对齐 data/packs/_official/duties/top/scripts/TopEncounterScript.cs
    private const uint TopAidRunMiOmegaVersion = 32789u;
    private const uint TopAidBeyondStrength = 31525u;
    private const uint TopAidEfficientBladework = 31526u;
    private const uint TopAidSuperliminalSteel = 31530u;
    private const uint TopAidSuperliminalSteelL = 31531u;
    private const uint TopAidSuperliminalSteelR = 31532u;
    private const uint TopAidOptimizedBlizzard = 31533u;
    private const uint TopOidOmegaMP5 = 0x3D69u;
    private const uint TopOidOmegaFP5 = 0x3D6Au;
    private const uint TopPateShow = 0x1E43u;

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
                SynthesizeVoidzoneDespawns(timeline, UcobVoidzoneTtlMs, addedEvents, ref nextSeq, Count, "ucob-voidzone-ttl-despawn");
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
                SynthesizeVoidzoneDespawns(timeline, Dsw2VoidzoneTtlMs, addedEvents, ref nextSeq, Count, "dsw2-voidzone-ttl-despawn");
                if (addedEvents.Count > 0)
                    active.Add("dsw2-prey-headmarker-synth");
                active.Add("dsw2-mortal-vow-status-tracking");
                unsatisfied.Add("dsw2-tether-visuals");
                unsatisfied.Add("dsw2-map-effect-arena-tiles");
                break;

            case "top":
                SynthesizeTop(timeline, addedActors, addedEvents, ref nextSeq, Count);
                if (addedEvents.Count > 0)
                    active.Add("top-p5-omega-clone-timeline-synth");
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
            RecordedPhaseStartMs = timeline.RecordedPhaseStartMs,
            RecordedLiveDecisions = timeline.RecordedLiveDecisions,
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

    /// <summary>
    /// 仅为 FFLogs L2 回放中缺少 <c>EventState == 7</c> / <c>EventObjDespawn</c> 的地面持续区合成合理 TTL 销毁事件。
    /// 调用方已保证 <c>CombatLogV1</c>（L1）提前返回，不改写真机日志语义。
    /// </summary>
    private static void SynthesizeVoidzoneDespawns(
        ReplayFightTimeline timeline,
        IReadOnlyDictionary<uint, long> ttlByDataId,
        List<ReplayTimelineEvent> addedEvents,
        ref int nextSeq,
        Action<string, int> count,
        string category)
    {
        if (timeline.Actors.Count == 0 || timeline.DurationMs <= 0L)
            return;

        HashSet<long>? alreadyDespawned = null;
        for (var i = 0; i < timeline.Events.Count; i++)
        {
            var ev = timeline.Events[i];
            if (ev.Kind == ReplayTimelineEventKind.EventObjDespawn)
                (alreadyDespawned ??= []).Add(ev.SourceActorId);
        }

        Dictionary<long, long>? earliestEventMs = null;
        for (var i = 0; i < timeline.Actors.Count; i++)
        {
            var actor = timeline.Actors[i];
            if (!ttlByDataId.TryGetValue(actor.DataId, out var ttlMs) || ttlMs <= 0L)
                continue;
            if (actor.DespawnAtMs.HasValue || (alreadyDespawned is not null && alreadyDespawned.Contains(actor.ActorId)))
                continue;

            var spawnAtMs = actor.SpawnAtMs;
            if (spawnAtMs <= 0L)
            {
                if (actor.Waypoints.Count > 0)
                    spawnAtMs = actor.Waypoints[0].AtMs;
                else
                {
                    if (earliestEventMs is null)
                    {
                        earliestEventMs = new Dictionary<long, long>();
                        for (var ei = 0; ei < timeline.Events.Count; ei++)
                        {
                            var ev = timeline.Events[ei];
                            if (!earliestEventMs.TryGetValue(ev.SourceActorId, out var cur) || ev.AtMs < cur)
                                earliestEventMs[ev.SourceActorId] = ev.AtMs;
                        }
                    }

                    if (!earliestEventMs.TryGetValue(actor.ActorId, out spawnAtMs))
                        continue;
                }
            }

            var despawnAtMs = spawnAtMs + ttlMs;
            if (despawnAtMs >= timeline.DurationMs)
                continue;

            addedEvents.Add(new ReplayTimelineEvent
            {
                Sequence = nextSeq++,
                AtMs = despawnAtMs,
                Kind = ReplayTimelineEventKind.EventObjDespawn,
                SourceActorId = actor.ActorId,
                SourceDataId = actor.DataId,
                Label = "synth:voidzone-ttl-despawn",
            });
            count(category, 1);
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

    private static void SynthesizeTop(
        ReplayFightTimeline timeline,
        List<ReplayActorTrack> addedActors,
        List<ReplayTimelineEvent> addedEvents,
        ref int nextSeq,
        Action<string, int> count)
    {
        // 仅在 P5 Run: Dynamis (Omega) 开始后，由真实 Omega-M/F 技能反推分身 PateShow (0x1E43) 与 ModelState。
        var p5OmegaStartMs = -1L;
        foreach (var ev in timeline.Events)
        {
            if (ev.ActionId == TopAidRunMiOmegaVersion
                && ev.Kind is ReplayTimelineEventKind.CastStarted or ReplayTimelineEventKind.ActionEffect)
            {
                p5OmegaStartMs = ev.AtMs;
                break;
            }
        }

        if (p5OmegaStartMs < 0L)
            return;

        var actorById = timeline.Actors.ToDictionary(static a => a.ActorId);
        var seenWaves = new List<(uint DataId, byte ModelState, long AtMs)>(8);
        var synthIdx = 0;

        for (var pass = 0; pass < 2; pass++)
        {
            var wantedKind = pass == 0 ? ReplayTimelineEventKind.ActionEffect : ReplayTimelineEventKind.CastStarted;
            foreach (var ev in timeline.Events)
            {
                if (ev.AtMs <= p5OmegaStartMs || ev.Kind != wantedKind)
                    continue;

                (uint dataId, byte modelState) mapped = ev.ActionId switch
                {
                    TopAidBeyondStrength => (TopOidOmegaMP5, (byte)4),
                    TopAidEfficientBladework => (TopOidOmegaMP5, (byte)0),
                    TopAidSuperliminalSteel or TopAidSuperliminalSteelL or TopAidSuperliminalSteelR => (TopOidOmegaFP5, (byte)4),
                    TopAidOptimizedBlizzard => (TopOidOmegaFP5, (byte)0),
                    _ => (0u, (byte)0),
                };
                if (mapped.dataId == 0u)
                    continue;

                var duplicate = false;
                for (var s = 0; s < seenWaves.Count; s++)
                {
                    if (seenWaves[s].DataId == mapped.dataId
                        && seenWaves[s].ModelState == mapped.modelState
                        && Math.Abs(seenWaves[s].AtMs - ev.AtMs) <= 1_500L)
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate)
                    continue;

                seenWaves.Add((mapped.dataId, mapped.modelState, ev.AtMs));

                var resolveAtMs = ev.Kind == ReplayTimelineEventKind.CastStarted && ev.CastDurationMs is { } dur && dur > 0L
                    ? ev.AtMs + dur
                    : ev.AtMs;
                var showAtMs = Math.Max(p5OmegaStartMs + 500L, resolveAtMs - 13_200L);
                var x = ev.X ?? 100f;
                var z = ev.Z ?? 100f;
                var facing = ev.FacingRad ?? 0f;
                var hasSrcTrack = actorById.TryGetValue(ev.SourceActorId, out var srcTrack);
                if ((!ev.X.HasValue || !ev.Z.HasValue) && hasSrcTrack && srcTrack!.Waypoints.Count > 0)
                {
                    var wp = srcTrack.Waypoints.OrderBy(w => Math.Abs(w.AtMs - resolveAtMs)).First();
                    if (!ev.X.HasValue) x = wp.X;
                    if (!ev.Z.HasValue) z = wp.Z;
                    if (!ev.FacingRad.HasValue) facing = wp.FacingRad;
                }

                long eventSourceId;
                uint eventSourceDataId;
                if (hasSrcTrack && srcTrack!.DataId is TopOidOmegaMP5 or TopOidOmegaFP5)
                {
                    eventSourceId = srcTrack.ActorId;
                    eventSourceDataId = srcTrack.DataId;
                }
                else
                {
                    eventSourceId = 900_500L + synthIdx;
                    eventSourceDataId = mapped.dataId;
                    addedActors.Add(new ReplayActorTrack
                    {
                        ActorId = eventSourceId,
                        ObjectId = (ulong)(0x4005_0000L + synthIdx),
                        DataId = mapped.dataId,
                        Name = mapped.dataId == TopOidOmegaMP5 ? $"SynthOmegaM_P5_{synthIdx + 1}" : $"SynthOmegaF_P5_{synthIdx + 1}",
                        Kind = ReplayEntityKind.Helper,
                        HitboxRadiusYalms = 1.0f,
                        MaxHp = 0u,
                        InitialTargetable = false,
                        SpawnAtMs = showAtMs,
                        DespawnAtMs = resolveAtMs + 300L,
                        Waypoints = [new ReplayActorWaypoint(showAtMs, x, z, facing, false)],
                    });
                    synthIdx++;
                }

                addedEvents.Add(new ReplayTimelineEvent
                {
                    Sequence = nextSeq++,
                    AtMs = showAtMs,
                    Kind = ReplayTimelineEventKind.PlayActionTimeline,
                    SourceActorId = eventSourceId,
                    SourceDataId = eventSourceDataId,
                    ActionId = TopPateShow,
                    AuxValue = mapped.modelState,
                    X = x,
                    Z = z,
                    FacingRad = facing,
                    Label = $"synth:top-p5-omega-{(mapped.dataId == TopOidOmegaMP5 ? "m" : "f")}-ms{mapped.modelState}",
                });
                count("top-p5-omega-clone-timeline", 1);
            }
        }
    }
}
