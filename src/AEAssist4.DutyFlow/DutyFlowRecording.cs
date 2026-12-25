using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow;

/// <summary>原始录制文档（<c>*.recording.json</c>），由录制器导出并供离线流程生成器消费。</summary>
public sealed class DutyFlowRecordingDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public uint TerritoryId { get; set; }
    public uint ContentFinderConditionId { get; set; }
    public string DutyKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int MinLevel { get; set; } = 1;
    public int PartySize { get; set; } = 4;
    public bool SupportsTrust { get; set; }
    public bool SupportsDutySupport { get; set; } = true;
    public bool SupportsDutyFinder { get; set; } = true;
    public string RecorderVersion { get; set; } = "1";
    public List<DutyFlowRecordingSample> Samples { get; set => field = value ?? []; } = [];
    public List<DutyFlowRecordingEvent> Events { get; set => field = value ?? []; } = [];
}

/// <summary>原始录制中的单个路径采样。</summary>
public sealed class DutyFlowRecordingSample
{
    public long ElapsedMs { get; set; }
    public DutyFlowVector3 Position { get; set; }
    public uint TerritoryId { get; set; }
    public bool InCombat { get; set; }

    /// <summary>
    /// 采样时主角是否处于外部控制、过场、剧情占用或跨区读图等非自主移动状态。
    /// 离线导入阶段视同路径断点（不进入可重放路线，也不与前后采样直接连通或误判为跳点）。
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsControlSuspended { get; set; }
}

/// <summary>原始录制事件类别。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DutyFlowRecordingEventKind>))]
public enum DutyFlowRecordingEventKind : byte
{
    InteractObject,
    BossEngaged,
    BossDefeated,
    ManualMark,
    Transition
}

/// <summary>原始录制中的离散事件（交互、首领生命周期、手动标记或转场）。</summary>
public sealed class DutyFlowRecordingEvent
{
    public long ElapsedMs { get; set; }
    public DutyFlowRecordingEventKind Kind { get; set; }
    public DutyFlowVector3 Position { get; set; }
    public DutyFlowVector3? Destination { get; set; }
    public uint DataId { get; set; }
    public DutyFlowNodeKind? NodeKind { get; set; }
    public DutyInteractableKind? InteractableKind { get; set; }
    public bool RequiresYesNo { get; set; }
    public string? Label { get; set; }
    public uint TerritoryId { get; set; }
    public uint DestinationTerritoryId { get; set; }
}
