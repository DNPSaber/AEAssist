using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 副本轴内容指纹（职业无关，基于固定顺序结构与行为规范文本计算），用于校验应对轴/职业轴与副本轴版本是否匹配。
/// 仅包含影响运行期语义的字段；纯展示名称（<c>phase.Name</c>、<c>event.Name</c> 与所有 <c>*I18n</c> 映射）不参与哈希。
/// </summary>
public static class TimelineScheduleHash
{
    /// <summary>计算一份副本轴的内容哈希（十六进制小写，16 字符）。</summary>
    /// <param name="schedule">副本轴本体。</param>
    public static string Of(TimelineSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var builder = new StringBuilder(512);
        builder.Append("length=").Append(schedule.LengthMs.ToString(CultureInfo.InvariantCulture)).Append('\n');

        foreach (var segment in schedule.Segments)
        {
            builder.Append("segment=").Append(segment.StartMs.ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(segment.EndMs.ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(((byte)segment.Window).ToString(CultureInfo.InvariantCulture))
                .Append('\n');
        }

        foreach (var entry in schedule.DotBlacklist)
        {
            builder.Append("dotBlacklist=").Append(entry.DataId.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        foreach (var target in schedule.Targets)
        {
            builder.Append("target=");
            AppendPrefixed(builder, target.Id);
            builder.Append(',')
                .Append(target.DataId.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(((byte)target.Role).ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(target.SpawnMs.ToString(CultureInfo.InvariantCulture)).Append(',')
                .Append(target.DespawnMs?.ToString(CultureInfo.InvariantCulture) ?? "-");
            if (target.BnpcNameId is { } bnpcNameId)
                builder.Append(",bnpc=").Append(bnpcNameId.ToString(CultureInfo.InvariantCulture));
            if (target.Targetable.Count > 0)
            {
                builder.Append(",targetable=");
                for (var i = 0; i < target.Targetable.Count; i++)
                {
                    if (i > 0)
                        builder.Append('|');
                    builder.Append(target.Targetable[i].StartMs.ToString(CultureInfo.InvariantCulture))
                        .Append('-')
                        .Append(target.Targetable[i].EndMs.ToString(CultureInfo.InvariantCulture));
                }
            }
            builder.Append('\n');
        }

        foreach (var window in schedule.BurstWindows)
        {
            builder.Append("burst=").Append(window.StartMs.ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(window.EndMs.ToString(CultureInfo.InvariantCulture))
                .Append(',').Append(((byte)window.Mode).ToString(CultureInfo.InvariantCulture))
                .Append('\n');
        }

        // 当 Events 为空且 PhaseGraph 为 null 时不追加额外文本，以保持既有纯段轴的哈希与已发布 responses/*.json 一致。
        foreach (var ev in schedule.Events)
            AppendEvent(builder, "event=", ev);

        foreach (var posLock in schedule.PositionalLocks)
            AppendPositionalLock(builder, "posLock=", posLock);

        if (schedule.PhaseGraph is { } graph)
        {
            builder.Append("phaseGraph=");
            AppendPrefixed(builder, graph.InitialPhaseId);
            builder.Append('\n');
            foreach (var phase in graph.Phases)
            {
                builder.Append("phase=");
                AppendPrefixed(builder, phase.Id);
                builder.Append(',').Append(phase.Reentrant ? '1' : '0')
                    .Append(',');
                AppendTrigger(builder, phase.EntryTrigger);
                if (phase.ExpectedDurationMs is { } expectedDurationMs)
                    builder.Append(",expectedDuration=").Append(expectedDurationMs.ToString(CultureInfo.InvariantCulture));
                builder.Append('\n');

                foreach (var script in phase.Windows)
                {
                    builder.Append("phaseWin=").Append(script.OffsetMs.ToString(CultureInfo.InvariantCulture))
                        .Append(',').Append(script.DurationMs.ToString(CultureInfo.InvariantCulture))
                        .Append(',').Append(((byte)script.Window).ToString(CultureInfo.InvariantCulture))
                        .Append(',');
                    AppendPrefixed(builder, script.TargetId);
                    builder.Append('\n');
                }

                foreach (var ev in phase.Events)
                    AppendEvent(builder, "phaseEvent=", ev);

                foreach (var posLock in phase.PositionalLocks)
                    AppendPositionalLock(builder, "phasePosLock=", posLock);

                foreach (var transition in phase.Transitions)
                {
                    builder.Append("phaseTrans=");
                    AppendPrefixed(builder, transition.TargetPhaseId);
                    builder.Append(',').Append(transition.Priority.ToString(CultureInfo.InvariantCulture))
                        .Append(',');
                    AppendTrigger(builder, transition.Trigger);
                    if (transition.EntryOffsetMs != 0)
                        builder.Append(",entry=").Append(transition.EntryOffsetMs.ToString(CultureInfo.InvariantCulture));
                    builder.Append('\n');
                }

                foreach (var sync in phase.SyncPoints)
                {
                    builder.Append("phaseSync=").Append(sync.ExpectedOffsetMs.ToString(CultureInfo.InvariantCulture))
                        .Append(',').Append(sync.WindowBeforeMs.ToString(CultureInfo.InvariantCulture))
                        .Append(',').Append(sync.WindowAfterMs.ToString(CultureInfo.InvariantCulture))
                        .Append(',');
                    AppendTrigger(builder, sync.Trigger);
                    builder.Append('\n');
                }
            }
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexStringLower(bytes.AsSpan(0, 8));
    }

    private static void AppendEvent(StringBuilder builder, string prefix, TimelineEncounterEvent ev)
    {
        builder.Append(prefix);
        AppendPrefixed(builder, ev.Id);
        builder.Append(',').Append(ev.OffsetMs.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(ev.ActionId.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(ev.CastMs.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(ev.ImpactOffsetMs.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(((byte)ev.Kind).ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(((byte)ev.DamageType).ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(((byte)ev.Severity).ToString(CultureInfo.InvariantCulture))
            .Append(',');
        AppendPrefixed(builder, ev.PhaseId);
        builder.Append(',').Append(ev.Skippable ? '1' : '0')
            .Append(',').Append(ev.Tags.Count.ToString(CultureInfo.InvariantCulture)).Append(':');
        for (var i = 0; i < ev.Tags.Count; i++)
        {
            if (i > 0)
                builder.Append('|');
            AppendPrefixed(builder, ev.Tags[i]);
        }
        if (ev.ActionIds.Count > 0)
            builder.Append(",actionIds=").Append(string.Join("|", ev.ActionIds.Order()));
        if (ev.PositionalLock is { } posLock)
        {
            builder.Append(",posLock=")
                .Append(posLock.DurationMs.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(((byte)posLock.Mode).ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(posLock.RequiredCharges.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(posLock.PotencyWeight.ToString(CultureInfo.InvariantCulture));
        }
        builder.Append('\n');
    }

    private static void AppendPositionalLock(StringBuilder builder, string prefix, TimelinePositionalLock posLock)
    {
        builder.Append(prefix)
            .Append(posLock.OffsetMs.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(posLock.DurationMs.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(((byte)posLock.Mode).ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(posLock.RequiredCharges.ToString(CultureInfo.InvariantCulture))
            .Append(',').Append(posLock.PotencyWeight.ToString(CultureInfo.InvariantCulture))
            .Append(',');
        AppendPrefixed(builder, posLock.PhaseId);
        builder.Append('\n');
    }

    // 使用长度前缀编码消除分隔符注入（null 写 '-'，空串写 "0:"，非空串写 "<len>:<value>"）。
    private static void AppendPrefixed(StringBuilder builder, string? value)
    {
        if (value is null)
        {
            builder.Append('-');
            return;
        }

        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture))
            .Append(':')
            .Append(value);
    }

    private static void AppendTrigger(StringBuilder builder, TimelinePhaseTrigger? trigger)
    {
        if (trigger is null)
        {
            builder.Append('-');
            return;
        }

        builder.Append(((byte)trigger.Kind).ToString(CultureInfo.InvariantCulture)).Append(':');
        switch (trigger.Kind)
        {
            case TimelinePhaseTriggerKind.Time:
                builder.Append(trigger.AtMs.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.HpBelow:
                builder.Append(trigger.HpPercent.ToString("R", CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                break;
            case TimelinePhaseTriggerKind.AbilityCast:
            case TimelinePhaseTriggerKind.ActionEffect:
                builder.Append(trigger.ActionId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                // 仅在“第 N 次”语义生效时追加，保持既有单次触发文档的哈希不变。
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                // 仅在读条完成时机生效时追加，保持既有默认开始读条文档的哈希不变。
                if (trigger.Kind == TimelinePhaseTriggerKind.AbilityCast && trigger.CastStage != TimelineCastStage.Start)
                    builder.Append(":stage=").Append(((byte)trigger.CastStage).ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.ActorSpawn:
                builder.Append(trigger.NameId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                break;
            case TimelinePhaseTriggerKind.TargetableChanged:
                builder.Append(trigger.Targetable ? '1' : '0')
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                break;
            case TimelinePhaseTriggerKind.VoiceLine:
                AppendPrefixed(builder, trigger.Text);
                // 仅在指定 yellId 时追加，保持既有纯文本台词文档的哈希不变。
                if (trigger.YellId is { } yellId)
                    builder.Append(":yell=").Append(yellId.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.Variable:
                AppendPrefixed(builder, trigger.VariableName);
                builder.Append('=');
                AppendPrefixed(builder, trigger.VariableValue);
                break;
            case TimelinePhaseTriggerKind.Any:
            case TimelinePhaseTriggerKind.All:
                builder.Append('[');
                for (var index = 0; index < trigger.Children.Count; index++)
                {
                    if (index > 0)
                        builder.Append(';');
                    AppendTrigger(builder, trigger.Children[index]);
                }
                builder.Append(']');
                break;
            case TimelinePhaseTriggerKind.StatusChanged:
                builder.Append(trigger.StatusId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.StatusGained ? '1' : '0')
                    .Append(':').Append(trigger.MinStacks?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.ActorDespawn:
                builder.Append(trigger.NameId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.AllCleared ? '1' : '0');
                break;
            case TimelinePhaseTriggerKind.Headmarker:
                builder.Append(trigger.IconId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.Tether:
                builder.Append(trigger.TetherId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.Active ? '1' : '0')
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.MapEffect:
                builder.Append(trigger.MapIndex.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.MapState.ToString(CultureInfo.InvariantCulture));
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.DirectorUpdate:
                builder.Append(trigger.DirectorUpdateId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.DirectorParam1?.ToString(CultureInfo.InvariantCulture) ?? "-");
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.ActionTimeline:
                builder.Append(trigger.ActionTimelineId.ToString(CultureInfo.InvariantCulture))
                    .Append(':').Append(trigger.EntityDataId?.ToString(CultureInfo.InvariantCulture) ?? "-")
                    .Append(':').Append(trigger.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-");
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
            case TimelinePhaseTriggerKind.WeatherChanged:
                if (trigger.WeatherId is { } weatherId)
                    builder.Append(weatherId.ToString(CultureInfo.InvariantCulture));
                if (trigger.Occurrence > 1)
                    builder.Append(':').Append(trigger.Occurrence.ToString(CultureInfo.InvariantCulture));
                break;
        }
    }
}
