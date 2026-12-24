using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AEAssist4.CombatReplay;

/// <summary>
/// 标准 <c>combat-log-v1</c> JSONL 导出器：
/// 将回放输入时间线与 Trust 运行期决策/阶段/受击/走位审计记录写出为无 BOM UTF-8 JSONL，
/// 既可由 <c>tools/combat-log-analyzer.mjs</c> 直接分析，也可喂回 <see cref="ReplayInputLoader"/> 实现无损反向回放闭环。
/// </summary>
public static class CombatLogV1Exporter
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>将回放结果原子流式写出为标准 <c>combat-log-v1</c> JSONL 文件（UTF-8 无 BOM）。</summary>
    public static void WriteToFile(string outputPath, ReplayFightTimeline timeline, CombatReplayReport report)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(report);

        var fullPath = Path.GetFullPath(outputPath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = $"{fullPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 64 * 1024))
            {
                WriteJsonlToStream(fs, timeline, report);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmpPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { }
            }
        }
    }

    /// <summary>将回放结果序列化为标准 <c>combat-log-v1</c> JSONL 文本。</summary>
    public static string SerializeToJsonl(ReplayFightTimeline timeline, CombatReplayReport report)
    {
        ArgumentNullException.ThrowIfNull(timeline);
        ArgumentNullException.ThrowIfNull(report);

        using var ms = new MemoryStream(16 * 1024);
        WriteJsonlToStream(ms, timeline, report);
        return Utf8NoBom.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static void WriteJsonlToStream(Stream targetStream, ReplayFightTimeline timeline, CombatReplayReport report)
    {
        var seq = 0;
        var baseMonoMs = 1_000_000L;
        var levelCounts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["dbg"] = 0,
            ["inf"] = 0,
            ["wrn"] = 0,
            ["err"] = 0,
        };
        var categoryCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        using var lineBuf = new MemoryStream(512);
        using var writer = new Utf8JsonWriter(lineBuf, WriterOptions);

        void EmitLine(
            long t,
            long f,
            string lvl,
            string cat,
            string ev,
            string? phase,
            long pt,
            string? src,
            string? msg,
            Action<Utf8JsonWriter>? writeData)
        {
            seq++;
            levelCounts[lvl] = levelCounts.GetValueOrDefault(lvl) + 1;
            categoryCounts[cat] = categoryCounts.GetValueOrDefault(cat) + 1;

            lineBuf.SetLength(0);
            writer.Reset(lineBuf);
            writer.WriteStartObject();
            writer.WriteNumber("seq", seq);
            writer.WriteNumber("t", t);
            writer.WriteNumber("m", baseMonoMs + t);
            if (f > 0)
                writer.WriteNumber("f", f);
            writer.WriteString("lvl", lvl);
            writer.WriteString("cat", cat);
            writer.WriteString("ev", ev);
            if (!string.IsNullOrEmpty(phase))
            {
                writer.WriteString("phase", phase);
                writer.WriteNumber("pt", pt);
            }
            if (!string.IsNullOrEmpty(src))
                writer.WriteString("src", src);
            if (!string.IsNullOrEmpty(msg))
                writer.WriteString("msg", msg);
            if (writeData is not null)
            {
                writer.WritePropertyName("d");
                writer.WriteStartObject();
                writeData(writer);
                writer.WriteEndObject();
            }
            writer.WriteEndObject();
            writer.Flush();

            targetStream.Write(lineBuf.GetBuffer(), 0, (int)lineBuf.Length);
            targetStream.WriteByte((byte)'\n');
        }

        // 1. 首行 combat.start。
        var startPhase = report.VisitedPhases.Count > 0 ? report.VisitedPhases[0] : null;
        EmitLine(
            t: 0L,
            f: 1L,
            lvl: "inf",
            cat: "combat",
            ev: "combat.start",
            phase: startPhase,
            pt: 0L,
            src: "CombatReplay",
            msg: null,
            writeData: w =>
            {
                w.WriteNumber("schemaVersion", 1);
                w.WriteString("fightId", timeline.FightKey);
                w.WriteString("startedAtUtc", "2026-01-01T00:00:00.0000000Z");
                w.WriteString("coreVersion", "4.0.0-replay");
                w.WriteNumber("territoryId", report.TerritoryId);
                w.WriteString("dutyName", timeline.DutyName ?? report.ModuleKey);
                w.WriteString("jobId", report.PerspectiveJob);
                w.WriteString("jobCode", ResolveJobCode(report.PerspectiveJob));
                w.WriteString("rotationKey", "CombatReplay");
                w.WriteString("rotationName", "CombatReplay");
                w.WriteNumber("runtimeSessionId", 1);
                w.WriteString("trigger", "in_combat");
                w.WriteBoolean("verboseLog", true);
                w.WriteString("partyPosition", report.PerspectivePosition);
                if (timeline.InitialWeatherId > 0)
                    w.WriteNumber("weatherId", timeline.InitialWeatherId);
                w.WriteString("moduleKey", report.ModuleKey);
                w.WriteString("reportCode", timeline.ReportCode);
                w.WriteNumber("encounterId", timeline.EncounterId);
                w.WriteNumber("durationMs", timeline.DurationMs);
                w.WriteString("strategyPresetId", report.StrategyPresetId);
            });

        // 2. trust.load 记录模块加载。
        EmitLine(
            t: 0L,
            f: 1L,
            lvl: "inf",
            cat: "trust",
            ev: "trust.load",
            phase: startPhase,
            pt: 0L,
            src: "CombatReplay",
            msg: null,
            writeData: w =>
            {
                w.WriteString("packId", report.ModuleKey);
                w.WriteNumber("territoryId", report.TerritoryId);
                w.WriteBoolean("ok", !report.IsModuleTripped);
                w.WriteNumber("elapsedMs", report.Metrics.AvgScriptFrameUs / 1000.0);
                w.WriteString("kind", "replay");
            });

        // 3. 写入全部实体元数据（enc.target_seen）与显式受击规则（enc.hit_rule），保证反向回放无损。
        for (var i = 0; i < timeline.Actors.Count; i++)
        {
            var actor = timeline.Actors[i];
            var firstWp = actor.Waypoints.Count > 0 ? actor.Waypoints[0] : default;
            var hasWp = actor.Waypoints.Count > 0;
            EmitLine(
                t: actor.SpawnAtMs,
                f: 0L,
                lvl: "inf",
                cat: "enc",
                ev: "enc.target_seen",
                phase: startPhase,
                pt: 0L,
                src: "CombatReplay",
                msg: null,
                writeData: w =>
                {
                    w.WriteNumber("actorId", actor.ActorId);
                    w.WriteNumber("objectId", actor.ObjectId);
                    w.WriteNumber("dataId", actor.DataId);
                    w.WriteString("name", actor.Name);
                    w.WriteString("entityKind", actor.Kind.ToString());
                    if (actor.PartyPosition != AEAssist4.CombatRoutine.Contracts.PartyPosition.None)
                        w.WriteString("partyPos", actor.PartyPosition.ToString());
                    if (actor.JobId != default)
                        w.WriteString("jobId", actor.JobId.ToString());
                    w.WriteNumber("hitboxRadius", actor.HitboxRadiusYalms);
                    w.WriteNumber("maxHp", actor.MaxHp);
                    w.WriteBoolean("isTargetable", actor.InitialTargetable);
                    w.WriteNumber("spawnAtMs", actor.SpawnAtMs);
                    if (actor.DespawnAtMs.HasValue)
                        w.WriteNumber("despawnAtMs", actor.DespawnAtMs.Value);
                    if (hasWp)
                    {
                        w.WriteNumber("x", firstWp.X);
                        w.WriteNumber("z", firstWp.Z);
                        w.WriteNumber("facing", firstWp.FacingRad);
                    }
                });
        }

        foreach (var rule in timeline.HitRules.Values.OrderBy(r => r.ActionId))
        {
            EmitLine(
                t: 0L,
                f: 0L,
                lvl: "dbg",
                cat: "enc",
                ev: "enc.hit_rule",
                phase: startPhase,
                pt: 0L,
                src: "CombatReplay",
                msg: null,
                writeData: w =>
                {
                    w.WriteNumber("actionId", rule.ActionId);
                    w.WriteString("kind", rule.Kind.ToString());
                    w.WriteNumber("outerRadius", rule.OuterRadius);
                    w.WriteNumber("innerRadiusOrHalfWidth", rule.InnerRadiusOrHalfWidth);
                    if (rule.CenterX.HasValue)
                        w.WriteNumber("centerX", rule.CenterX.Value);
                    if (rule.CenterZ.HasValue)
                        w.WriteNumber("centerZ", rule.CenterZ.Value);
                    if (!string.IsNullOrEmpty(rule.ActionName))
                        w.WriteString("actionName", rule.ActionName);
                });
        }

        // 4. 按时间合并原始时间线事件、实体轨迹关键帧与 Trust 审计事件。
        var merged = new List<(long AtMs, int Order, Action Emit)>();
        var orderCounter = 0;
        var lastWeatherId = (uint)timeline.InitialWeatherId;

        for (var i = 0; i < timeline.Events.Count; i++)
        {
            var ev = timeline.Events[i];
            var ord = ++orderCounter;
            if (ev.Kind == ReplayTimelineEventKind.WeatherChanged)
            {
                var prevWeather = lastWeatherId;
                lastWeatherId = ev.AuxValue;
                merged.Add((ev.AtMs, ord, () =>
                {
                    EmitLine(ev.AtMs, 0L, "inf", "enc", "enc.weather", null, 0L, "CombatReplay", null, w =>
                    {
                        w.WriteNumber("prev", prevWeather);
                        w.WriteNumber("next", ev.AuxValue);
                    });
                }));
                continue;
            }

            merged.Add((ev.AtMs, ord, () =>
            {
                EmitLine(ev.AtMs, 0L, "dbg", "enc", "enc.event", null, 0L, "CombatReplay", null, w =>
                {
                    w.WriteString("kind", ev.Kind.ToString());
                    w.WriteNumber("sourceActorId", ev.SourceActorId);
                    if (ev.TargetActorId.HasValue)
                        w.WriteNumber("targetActorId", ev.TargetActorId.Value);
                    if (ev.SourceDataId != 0u)
                        w.WriteNumber("sourceDataId", ev.SourceDataId);
                    if (ev.ActionId != 0u)
                        w.WriteNumber("actionId", ev.ActionId);
                    if (ev.AuxValue != 0u)
                        w.WriteNumber("auxValue", ev.AuxValue);
                    if (ev.X.HasValue)
                        w.WriteNumber("x", ev.X.Value);
                    if (ev.Z.HasValue)
                        w.WriteNumber("z", ev.Z.Value);
                    if (ev.FacingRad.HasValue)
                        w.WriteNumber("facing", ev.FacingRad.Value);
                    if (ev.CastDurationMs.HasValue)
                        w.WriteNumber("castDurationMs", ev.CastDurationMs.Value);
                    if (ev.DurationMs.HasValue)
                        w.WriteNumber("durationMs", ev.DurationMs.Value);
                    if (ev.Kind == ReplayTimelineEventKind.MapEffect)
                    {
                        w.WriteNumber("mapEffectIndex", ev.MapEffectIndex);
                        w.WriteNumber("mapEffectState", ev.MapEffectState);
                    }
                    if (ev.IsUnavoidable)
                        w.WriteBoolean("isUnavoidable", true);
                    if (ev.Amount != 0L)
                        w.WriteNumber("amount", ev.Amount);
                    if (ev.SourceHp.HasValue)
                        w.WriteNumber("sourceHp", ev.SourceHp.Value);
                    if (ev.SourceMaxHp.HasValue)
                        w.WriteNumber("sourceMaxHp", ev.SourceMaxHp.Value);
                    if (ev.TargetHp.HasValue)
                        w.WriteNumber("targetHp", ev.TargetHp.Value);
                    if (ev.TargetMaxHp.HasValue)
                        w.WriteNumber("targetMaxHp", ev.TargetMaxHp.Value);
                    if (!string.IsNullOrEmpty(ev.Label))
                        w.WriteString("label", ev.Label);
                });
            }));
        }

        // 聚合全部实体原始轨迹关键帧（按时间戳分组写出 frame.actors，保证无损插值恢复）。
        var waypointsByTime = new SortedDictionary<long, List<(long ActorId, ReplayActorWaypoint Waypoint)>>();
        for (var i = 0; i < timeline.Actors.Count; i++)
        {
            var actor = timeline.Actors[i];
            for (var j = 0; j < actor.Waypoints.Count; j++)
            {
                var wp = actor.Waypoints[j];
                if (!waypointsByTime.TryGetValue(wp.AtMs, out var list))
                {
                    list = [];
                    waypointsByTime[wp.AtMs] = list;
                }
                list.Add((actor.ActorId, wp));
            }
        }

        foreach (var kv in waypointsByTime)
        {
            var atMs = kv.Key;
            var entries = kv.Value;
            var ord = ++orderCounter;
            merged.Add((atMs, ord, () =>
            {
                EmitLine(atMs, 0L, "dbg", "frame", "frame.actors", null, 0L, "CombatReplay", null, w =>
                {
                    w.WritePropertyName("actors");
                    w.WriteStartArray();
                    for (var k = 0; k < entries.Count; k++)
                    {
                        var (actorId, wp) = entries[k];
                        w.WriteStartObject();
                        w.WriteNumber("id", actorId);
                        w.WriteNumber("x", wp.X);
                        w.WriteNumber("z", wp.Z);
                        w.WriteNumber("f", wp.FacingRad);
                        w.WriteBoolean("tgt", wp.IsTargetable);
                        if (wp.CurrentHp.HasValue)
                            w.WriteNumber("hp", wp.CurrentHp.Value);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                });
            }));
        }

        for (var i = 0; i < report.AuditEntries.Count; i++)
        {
            var audit = report.AuditEntries[i];
            var ord = ++orderCounter;
            merged.Add((audit.AtMs, ord, () =>
            {
                EmitLine(
                    audit.AtMs,
                    audit.FrameIndex,
                    audit.Level,
                    audit.Category,
                    audit.EventId,
                    audit.PhaseId,
                    audit.PhaseElapsedMs,
                    audit.Source,
                    audit.Message,
                    audit.Fields.Count > 0 ? w => WriteDynamicFields(w, audit.Fields) : null);
            }));
        }

        merged.Sort(static (a, b) =>
        {
            var cmp = a.AtMs.CompareTo(b.AtMs);
            return cmp != 0 ? cmp : a.Order.CompareTo(b.Order);
        });

        for (var i = 0; i < merged.Count; i++)
            merged[i].Emit();

        // 5. 末行 combat.end。
        var finalPhase = report.VisitedPhases.Count > 0 ? report.VisitedPhases[^1] : null;
        EmitLine(
            t: report.DurationMs,
            f: report.TotalFrames,
            lvl: "inf",
            cat: "combat",
            ev: "combat.end",
            phase: finalPhase,
            pt: 0L,
            src: "CombatReplay",
            msg: null,
            writeData: w =>
            {
                w.WriteString("endedAtUtc", "2026-01-01T00:10:00.0000000Z");
                w.WriteString("endReason", "combat_ended");
                w.WriteBoolean("hadCombat", true);
                w.WriteNumber("durationMs", report.DurationMs);
                w.WriteNumber("totalEvents", seq);
                w.WriteNumber("droppedEvents", 0);
                w.WritePropertyName("countsByLevel");
                w.WriteStartObject();
                foreach (var kv in levelCounts)
                    w.WriteNumber(kv.Key, kv.Value);
                w.WriteEndObject();
                w.WritePropertyName("countsByCategory");
                w.WriteStartObject();
                foreach (var kv in categoryCounts)
                    w.WriteNumber(kv.Key, kv.Value);
                w.WriteEndObject();
                if (!string.IsNullOrEmpty(finalPhase))
                    w.WriteString("finalPhaseId", finalPhase);
                w.WriteNumber("finalPhaseElapsedMs", 0);
            });
    }

    private static void WriteDynamicFields(Utf8JsonWriter w, IReadOnlyDictionary<string, object?> fields)
    {
        foreach (var kv in fields)
        {
            switch (kv.Value)
            {
                case null:
                    w.WriteNull(kv.Key);
                    break;
                case string s:
                    w.WriteString(kv.Key, s);
                    break;
                case bool b:
                    w.WriteBoolean(kv.Key, b);
                    break;
                case int i:
                    w.WriteNumber(kv.Key, i);
                    break;
                case long l:
                    w.WriteNumber(kv.Key, l);
                    break;
                case uint u:
                    w.WriteNumber(kv.Key, u);
                    break;
                case ulong ul:
                    w.WriteNumber(kv.Key, ul);
                    break;
                case float fl:
                    if (float.IsFinite(fl))
                        w.WriteNumber(kv.Key, fl);
                    else
                        w.WriteNull(kv.Key);
                    break;
                case double d:
                    if (double.IsFinite(d))
                        w.WriteNumber(kv.Key, d);
                    else
                        w.WriteNull(kv.Key);
                    break;
                default:
                    w.WriteString(kv.Key, kv.Value.ToString());
                    break;
            }
        }
    }

    private static string ResolveJobCode(string jobName) => jobName.ToUpperInvariant() switch
    {
        "PALADIN" => "PLD",
        "WARRIOR" => "WAR",
        "DARKKNIGHT" => "DRK",
        "GUNBREAKER" => "GNB",
        "WHITEMAGE" => "WHM",
        "SCHOLAR" => "SCH",
        "ASTROLOGIAN" => "AST",
        "SAGE" => "SGE",
        "MONK" => "MNK",
        "DRAGOON" => "DRG",
        "NINJA" => "NIN",
        "SAMURAI" => "SAM",
        "REAPER" => "RPR",
        "VIPER" => "VPR",
        "BARD" => "BRD",
        "MACHINIST" => "MCH",
        "DANCER" => "DNC",
        "BLACKMAGE" => "BLM",
        "SUMMONER" => "SMN",
        "REDMAGE" => "RDM",
        "PICTOMANCER" => "PCT",
        "BLUEMAGE" => "BLU",
        "BEASTMASTER" => "BST",
        _ => "ADV",
    };
}
