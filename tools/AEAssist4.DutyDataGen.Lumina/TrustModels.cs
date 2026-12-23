using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>Root schema for artifacts/handoff/trustconfig-audit.json.</summary>
internal sealed class TrustAuditDocument
{
    public List<TrustAuditExcludedFile>? ExcludedFiles { get; set; }
    public List<TrustAuditDuty> Duties { get; set; } = [];
    public JsonElement? SplitSuggestion { get; set; }
    public JsonElement? Summary { get; set; }
}

/// <summary>Excluded non-DawnContent file entry from audit.</summary>
internal sealed class TrustAuditExcludedFile
{
    public string? File { get; set; }
    public string? FileName { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Per-duty entry in trustconfig-audit.json.</summary>
internal sealed class TrustAuditDuty
{
    public uint TerritoryId { get; set; }
    public uint ContentFinderConditionId { get; set; }
    public string DutyKey { get; set; } = string.Empty;
    public string? ZhName { get; set; }
    public int MinLevel { get; set; }
    public int PartySize { get; set; }
    public bool SupportsTrust { get; set; }
    public bool SupportsDutySupport { get; set; }
    public string PrimaryTrustFile { get; set; } = string.Empty;
    public List<string>? SecondaryTrustFiles { get; set; }
    public int PrimaryStepCount { get; set; }
    public string? ExistingFlowFile { get; set; }
    public bool PreserveExisting { get; set; }
    public List<string>? ExistingFlowIssues { get; set; }
    public List<string>? TrustConfigAnomalies { get; set; }
    public bool HasScriptStep { get; set; }
    public bool ShortRouteNeedsLgbMerge { get; set; }
}

/// <summary>Legacy TrustConfig root JSON DTO.</summary>
internal sealed class TrustConfigFile
{
    [JsonPropertyName("EntryType")]
    public int EntryType { get; set; }

    [JsonPropertyName("DutyId")]
    public int DutyId { get; set; }

    [JsonPropertyName("TrustVersion")]
    public int TrustVersion { get; set; }

    [JsonPropertyName("Index")]
    public int Index { get; set; }

    [JsonPropertyName("DutyType")]
    public int DutyType { get; set; }

    [JsonPropertyName("TerritoryTypeId")]
    public uint? TerritoryTypeId { get; set; }

    [JsonPropertyName("Remark")]
    public string? Remark { get; set; }

    [JsonPropertyName("AllSteps")]
    public List<TrustStep> AllSteps { get; set; } = [];
}

/// <summary>Legacy TrustConfig step DTO.</summary>
internal sealed class TrustStep
{
    [JsonPropertyName("Remark")]
    public string? Remark { get; set; }

    [JsonPropertyName("TargetPos")]
    public TrustVec3 TargetPos { get; set; } = new();

    [JsonPropertyName("HumanMove")]
    public bool HumanMove { get; set; }

    [JsonPropertyName("IgnoreBattleState")]
    public bool IgnoreBattleState { get; set; }

    [JsonPropertyName("ArriveActionType")]
    public int ArriveActionType { get; set; }

    [JsonPropertyName("ArriveActionData")]
    public JsonElement? ArriveActionData { get; set; }

    [JsonPropertyName("ReverseDir")]
    public bool ReverseDir { get; set; }

    [JsonPropertyName("ExDistance")]
    public float ExDistance { get; set; }
}

/// <summary>Legacy TrustConfig 3D vector DTO (PascalCase keys).</summary>
internal sealed class TrustVec3
{
    [JsonPropertyName("X")]
    public float X { get; set; }

    [JsonPropertyName("Y")]
    public float Y { get; set; }

    [JsonPropertyName("Z")]
    public float Z { get; set; }

    public System.Numerics.Vector3 ToVector3() => new(X, Y, Z);
}

/// <summary>Structured report emitted to artifacts/handoff/import-trust-report.json.</summary>
internal sealed class ImportTrustReport
{
    public string GeneratedAtUtc { get; set; } = string.Empty;
    public string AuditPath { get; set; } = string.Empty;
    public string TrustDir { get; set; } = string.Empty;
    public int TotalAuditDuties { get; set; }
    public int GeneratedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int PreservedCount { get; set; }
    public int FailedCount { get; set; }
    public int TotalErrors { get; set; }
    public int TotalWarnings { get; set; }
    public int TotalUnresolvedInteractables { get; set; }
    public int TotalScriptStepsSkipped { get; set; }
    public int TotalOutliersDropped { get; set; }
    public int TotalDuplicatesCollapsed { get; set; }
    public List<ImportTrustDutyReport> Duties { get; set; } = [];
}

/// <summary>Per-duty conversion summary inside import-trust-report.json.</summary>
internal sealed class ImportTrustDutyReport
{
    public uint TerritoryId { get; set; }
    public uint ContentFinderConditionId { get; set; }
    public string DutyKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int MinLevel { get; set; }
    public string Status { get; set; } = string.Empty;
    public string PrimaryTrustFile { get; set; } = string.Empty;
    public string OutputFile { get; set; } = string.Empty;
    public int RawStepCount { get; set; }
    public int CleanedStepCount { get; set; }
    public bool ShortRouteMerged { get; set; }
    public int NodeCount { get; set; }
    public int BossCount { get; set; }
    public int BossWithDataIdCount { get; set; }
    public int WarpCount { get; set; }
    public int InteractableCount { get; set; }
    public int UnresolvedInteractableCount { get; set; }
    public List<UnresolvedInteractableEntry> UnresolvedInteractables { get; set; } = [];
    public List<SkippedScriptEntry> SkippedScripts { get; set; } = [];
    public List<DroppedOutlierEntry> DroppedOutliers { get; set; } = [];
    public int DuplicatesCollapsed { get; set; }
    public int ErrorCount { get; set; }
    public int WarningCount { get; set; }
    public List<string> Errors { get; set; } = [];
    public List<string> Warnings { get; set; } = [];
    public List<string> Notes { get; set; } = [];
}

/// <summary>Unresolved interactable record (DataId == 0).</summary>
internal sealed record UnresolvedInteractableEntry(int StepIndex, string NodeId, string UnitName, string Kind, bool FindNearestObject, Vec3Dto Position, string Reason);

/// <summary>Skipped ArriveActionType==9 script step record.</summary>
internal sealed record SkippedScriptEntry(int StepIndex, string Remark, Vec3Dto Position, string ScriptPreview);

/// <summary>Dropped stray outlier step record.</summary>
internal sealed record DroppedOutlierEntry(int StepIndex, int ActionType, string Remark, Vec3Dto Position, string Reason);
