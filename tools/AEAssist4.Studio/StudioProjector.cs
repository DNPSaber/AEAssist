using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;

namespace AEAssist4.Studio;

/// <summary>
/// Studio 纯 JSON <c>data/duties/</c> 投影器与可选脚本 <see cref="RoslynScriptCompiler"/> 校验引擎。
/// 彻底移除对私有成员的反射耦合；纯 JSON 机制与流程文档直接结构化投影，仅极少数 <c>.cs</c> 覆写走可回收 ALC 编译。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Offline Studio projector serializes compile calls via server compile gate.")]
public sealed class StudioProjector
{
    private readonly StudioWorkspace _workspace;
    private readonly RoslynScriptCompiler _compiler = new();
    private readonly IReadOnlyDictionary<string, Assembly> _sharedAssemblies;

    /// <summary>构造投影与校验引擎。</summary>
    public StudioProjector(StudioWorkspace workspace)
    {
        _workspace = workspace ?? throw new ArgumentNullException(nameof(workspace));
        var mechanicsAsm = typeof(EncounterModule).Assembly;
        _sharedAssemblies = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase)
        {
            [mechanicsAsm.GetName().Name ?? "AEAssist4.Mechanics"] = mechanicsAsm,
        };
    }

    /// <summary>构建 <c>GET /api/index</c> 完整索引与分组统计摘要。</summary>
    public TrustIndexResponse BuildIndexResponse()
    {
        var dutyCat = _workspace.DutyCatalog;
        var flowDocs = _workspace.FlowCatalog.Documents;
        var flows = new List<TrustFlowSummaryDto>(flowDocs.Count);
        var flowTerritoryIds = new HashSet<uint>();
        var flowMinLevels = new Dictionary<uint, int>();
        var encounters = new List<TrustEncounterSummaryDto>(dutyCat.Count);
        var duties = new List<StudioDutySummaryDto>(dutyCat.Count);
        var catCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var flowDoc in flowDocs)
        {
            flowTerritoryIds.Add(flowDoc.TerritoryId);
            flowMinLevels[flowDoc.TerritoryId] = flowDoc.MinLevel;
            var flowDisplayName = string.IsNullOrWhiteSpace(flowDoc.DisplayName) ? flowDoc.DutyKey : flowDoc.DisplayName;
            if (string.Equals(flowDisplayName, flowDoc.DutyKey, StringComparison.OrdinalIgnoreCase)
                && dutyCat.TryGetByDutyKey(flowDoc.DutyKey, out var flowBundle)
                && !string.IsNullOrWhiteSpace(flowBundle.Metadata.Name))
            {
                flowDisplayName = flowBundle.Metadata.Name;
            }

            flows.Add(new TrustFlowSummaryDto
            {
                DutyKey = flowDoc.DutyKey,
                TerritoryId = flowDoc.TerritoryId,
                ContentFinderConditionId = flowDoc.ContentFinderConditionId,
                FlowTypeName = "DeclarativeJsonFlow",
                FlowSourcePath = $"flows/{flowDoc.TerritoryId}.flow.json",
                DisplayName = flowDisplayName,
                LocalizedNames = _workspace.GetLocalizedNames(flowDoc.DutyKey, flowDoc.TerritoryId),
                MinLevel = flowDoc.MinLevel,
                NodeCount = flowDoc.Nodes.Count,
                BossCount = flowDoc.Nodes.Count(static n => n.Kind == DutyFlowNodeKind.BossArena),
                HasOverride = _workspace.HasAnyOverrideForDuty(flowDoc.DutyKey),
            });
        }

        if (dutyCat.Manifest is not null)
        {
            foreach (var entry in dutyCat.Manifest.Entries)
            {
                var strategyIds = Array.Empty<string>();
                var displayName = entry.DutyKey;
                var contentType = "Unknown";
                var partySize = 4;
                var catName = "Unknown";
                if (dutyCat.TryGetByDutyKey(entry.DutyKey, out var bundle))
                {
                    if (bundle.Strategies.HasStrategies)
                        strategyIds = bundle.Strategies.Profiles.Select(static p => p.StrategyId).ToArray();
                    if (!string.IsNullOrWhiteSpace(bundle.Metadata.Name))
                        displayName = bundle.Metadata.Name;
                    contentType = bundle.Metadata.ContentType.ToString();
                    partySize = bundle.Metadata.PartySize;
                    catName = MapEncounterCategory(bundle.Metadata);
                }

                catCounts[catName] = catCounts.GetValueOrDefault(catName) + 1;

                var sources = new List<string>(4);
                if (!string.IsNullOrWhiteSpace(entry.MechanicsFile))
                    sources.Add(entry.MechanicsFile);
                if (!string.IsNullOrWhiteSpace(entry.StrategiesFile))
                    sources.Add(entry.StrategiesFile);
                if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
                    sources.Add(entry.WaymarksFile);

                encounters.Add(new TrustEncounterSummaryDto
                {
                    ModuleKey = entry.DutyKey,
                    DutyKey = entry.DutyKey,
                    TerritoryId = entry.TerritoryId,
                    PrimaryDataId = 0u,
                    EncounterId = entry.ContentFinderConditionId,
                    Category = catName,
                    TypeName = entry.HasCustomScript ? $"{entry.DutyKey} (script)" : $"{entry.DutyKey} (json)",
                    SourcePaths = sources,
                    StrategyPresetIds = strategyIds,
                    HasOverride = _workspace.HasAnyOverrideForDuty(entry.DutyKey),
                });

                duties.Add(new StudioDutySummaryDto
                {
                    DutyKey = entry.DutyKey,
                    TerritoryId = entry.TerritoryId,
                    ContentFinderConditionId = entry.ContentFinderConditionId,
                    DisplayName = displayName,
                    LocalizedNames = _workspace.GetLocalizedNames(entry.DutyKey, entry.TerritoryId),
                    MinLevel = flowMinLevels.GetValueOrDefault(entry.TerritoryId),
                    ContentType = contentType,
                    PartySize = partySize,
                    HasFlow = flowTerritoryIds.Contains(entry.TerritoryId),
                    HasMechanics = !string.IsNullOrWhiteSpace(entry.MechanicsFile),
                    HasCustomScript = entry.HasCustomScript,
                });
            }
        }

        flows.Sort(static (a, b) => string.Compare(a.DutyKey, b.DutyKey, StringComparison.OrdinalIgnoreCase));
        encounters.Sort(static (a, b) => string.Compare(a.ModuleKey, b.ModuleKey, StringComparison.OrdinalIgnoreCase));
        duties.Sort(static (a, b) => string.Compare(a.DutyKey, b.DutyKey, StringComparison.OrdinalIgnoreCase));

        return new TrustIndexResponse
        {
            Ok = true,
            SchemaVersion = dutyCat.Manifest?.SchemaVersion ?? 1,
            GeneratedAtUtc = "data-duties-v1",
            ScriptsDirectory = _workspace.ScriptsDirectory,
            OverridesDirectory = _workspace.OverridesDirectory,
            TotalDuties = dutyCat.Count,
            TotalFlows = flows.Count,
            TotalEncounters = encounters.Count,
            CategoryCounts = catCounts,
            Flows = flows,
            Encounters = encounters,
            Duties = duties,
        };
    }

    /// <summary>直接投影纯 JSON <c>DutyFlowDocument</c>（零编译、零反射）。</summary>
    public (FlowProjectionResponse? Result, string? Error, string? ErrorCode) ProjectFlow(string? dutyKey, uint territoryId)
    {
        DutyFlowDocument? doc = null;
        if (territoryId != 0u)
            _workspace.FlowCatalog.TryGetByTerritory(territoryId, out doc);
        if (doc is null && !string.IsNullOrWhiteSpace(dutyKey))
            _workspace.FlowCatalog.TryGetByDutyKey(dutyKey.Trim(), out doc);

        if (doc is null)
            return (null, $"Flow '{dutyKey ?? territoryId.ToString()}' not found in data/duties/flows.", "STUDIO-FLOW-NOT-FOUND");

        var nodes = new List<FlowNodeDto>(doc.Nodes.Count);
        var edges = new List<FlowEdgeDto>(Math.Max(0, doc.Nodes.Count - 1));
        for (var i = 0; i < doc.Nodes.Count; i++)
        {
            var node = doc.Nodes[i];
            var nextId = !string.IsNullOrWhiteSpace(node.NextNodeId)
                ? node.NextNodeId
                : (i + 1 < doc.Nodes.Count ? doc.Nodes[i + 1].Id : string.Empty);

            ArenaBoundsDto? arenaBounds = null;
            if (node.ArenaBounds is { } ab)
            {
                arenaBounds = new ArenaBoundsDto
                {
                    Shape = ab.Shape.ToString(),
                    CenterX = ab.Center.X,
                    CenterZ = ab.Center.Z,
                    HalfWidthOrRadius = ab.Shape == DutyArenaShape.Rect ? ab.HalfWidth : ab.Radius,
                    HalfLength = ab.Shape == DutyArenaShape.Rect ? ab.HalfDepth : 0f,
                    RotationRad = ab.RotationRad,
                    Vertices = ab.Vertices.Select(static v => new Vec2Dto(v.X, v.Z)).ToList(),
                };
            }

            var waypoints = node.Waypoints.Count > 0
                ? node.Waypoints.Select(static w => new Vec3Dto(w.X, w.Y, w.Z)).ToList()
                : null;
            var expectedDest = node.ExpectedDestination is { } dest
                ? new Vec3Dto(dest.X, dest.Y, dest.Z)
                : null;
            var timeoutSec = node.Kind switch
            {
                DutyFlowNodeKind.Interactable => node.InteractTimeoutSec,
                DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition => node.TransitionTimeoutSec,
                DutyFlowNodeKind.Wait => node.WaitTimeoutSec,
                DutyFlowNodeKind.Script => node.ScriptTimeoutSec,
                _ => (float?)null,
            };

            nodes.Add(new FlowNodeDto
            {
                Index = i,
                NodeId = node.Id,
                Kind = node.Kind.ToString(),
                Label = node.Label,
                ToleranceYalms = node.ToleranceYalms,
                NextNodeId = nextId,
                Position = new Vec3Dto(node.Position.X, node.Position.Y, node.Position.Z),
                PullPolicy = node.PullPolicy?.ToString(),
                ClearRadiusYalms = node.ClearRadiusYalms,
                Waypoints = waypoints,
                DataId = node.DataId != 0u ? node.DataId : null,
                InteractableKind = node.InteractableKind.ToString(),
                InCombatAllowed = node.AllowInCombat,
                RequiresYesNo = node.RequiresYesNo,
                MaxInteractDistanceYalms = node.MaxInteractDistanceYalms,
                SearchRadiusYalms = node.SearchRadiusYalms,
                InteractTimeoutSec = node.InteractTimeoutSec,
                BossModuleKey = node.BossKey,
                PrimaryDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : null,
                ArenaBounds = arenaBounds,
                WaitForNpcParty = node.WaitForParty,
                PartyGatherDistanceYalms = node.PartyGatherDistanceYalms,
                ExpectedTargetPos = expectedDest,
                TransitionMinDisplacementYalms = node.TransitionMinDisplacementYalms,
                TimeoutSec = timeoutSec,
                UseReturnSpell = node.UseReturnSpell,
                WaitCondition = node.WaitCondition.ToString(),
                WaitThreshold = node.WaitThreshold,
                WaitTimeoutSec = node.WaitTimeoutSec,
            });

            if (!string.IsNullOrWhiteSpace(nextId))
            {
                var isWarp = node.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition
                    || (node.Kind == DutyFlowNodeKind.Interactable && node.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift);
                var edgeLabel = isWarp
                    ? "warp"
                    : (!string.IsNullOrWhiteSpace(node.NextNodeId) && (i + 1 >= doc.Nodes.Count || !string.Equals(node.NextNodeId, doc.Nodes[i + 1].Id, StringComparison.Ordinal))
                        ? "jump"
                        : "next");
                edges.Add(new FlowEdgeDto(node.Id, nextId, edgeLabel));
            }
        }

        var roleProfiles = doc.RoleProfiles.Select(static rp => new RoleProfileDto
        {
            Role = rp.Role.ToString(),
            PreferredPullPolicy = rp.PullPolicy.ToString(),
            MaxNpcHealerDistanceYalms = rp.MaxHealerDistanceYalms,
            FollowOffsetFromNpcTankYalms = rp.FollowOffsetFromTankYalms,
            DragAggroToNpcTank = rp.DragAggroToTank,
            FollowNpcOracleWeight = 0f,
            EngageDistanceYalms = rp.EngageDistanceYalms,
            WaitForHealerMpRatio = rp.WaitForHealerMpRatio,
            UseSprintBetweenPulls = rp.UseSprintBetweenPulls,
        }).ToList();

        var validation = DutyFlowValidator.Validate(doc);
        var issues = ProjectValidationIssues(validation);
        var sourceText = _workspace.TryReadFlowSourceText(doc.TerritoryId, out _, out var fileName)
            ?? JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument);

        var hasOverride = _workspace.HasAnyOverrideForDuty(doc.DutyKey);
        var encounters = new List<TrustEncounterSummaryDto>(1);
        if (_workspace.TryFindDuty(doc.DutyKey, doc.TerritoryId, out var matchedEntry))
        {
            var matchedCategory = "Unknown";
            if (_workspace.DutyCatalog.TryGetByDutyKey(matchedEntry.DutyKey, out var matchedBundle))
                matchedCategory = MapEncounterCategory(matchedBundle.Metadata);

            encounters.Add(new TrustEncounterSummaryDto
            {
                ModuleKey = matchedEntry.DutyKey,
                DutyKey = matchedEntry.DutyKey,
                TerritoryId = matchedEntry.TerritoryId,
                EncounterId = matchedEntry.ContentFinderConditionId,
                Category = matchedCategory,
                TypeName = matchedEntry.HasCustomScript ? $"{matchedEntry.DutyKey} (script)" : $"{matchedEntry.DutyKey} (json)",
                HasOverride = _workspace.HasAnyOverrideForDuty(matchedEntry.DutyKey),
            });
        }

        return (new FlowProjectionResponse
        {
            Ok = true,
            SchemaVersion = doc.SchemaVersion,
            DutyKey = doc.DutyKey,
            DisplayName = string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DutyKey : doc.DisplayName,
            LocalizedNames = _workspace.GetLocalizedNames(doc.DutyKey, doc.TerritoryId),
            TerritoryId = doc.TerritoryId,
            ContentFinderConditionId = doc.ContentFinderConditionId,
            FlowTypeName = "DeclarativeJsonFlow",
            FlowSourcePath = $"flows/{fileName}",
            FileName = fileName,
            HasOverride = hasOverride,
            MinLevel = (byte)Math.Clamp(doc.MinLevel, 0, 255),
            MaxLevel = (byte)Math.Clamp(doc.MinLevel > 0 ? Math.Max(doc.MinLevel, 100) : 100, 0, 255),
            PartySize = doc.PartySize,
            SupportsTrust = doc.SupportsTrust,
            SupportsDutySupport = doc.SupportsDutySupport,
            SupportsDutyFinder = doc.SupportsDutyFinder,
            AllowZeroElevation = doc.AllowZeroElevation,
            ValidationIsValid = validation.IsValid,
            ValidationIssues = issues,
            Nodes = nodes,
            Edges = edges,
            RoleProfiles = roleProfiles,
            Encounters = encounters,
            SourceText = sourceText,
            SourceFiles =
            [
                new SourceFileDto
                {
                    FileName = fileName,
                    RelativePath = $"flows/{fileName}",
                    HasOverride = hasOverride,
                    SourceText = sourceText,
                }
            ],
        }, null, null);
    }

    /// <summary>校验纯 JSON 流程文本（使用 <see cref="DutyFlowJsonContext"/> 与 <see cref="DutyFlowValidator"/>）。</summary>
    public FlowValidateResponse ValidateFlowJson(string? sourceText) =>
        ParseAndValidateFlowJson(sourceText).Validation;

    /// <summary>反序列化并严格校验纯 JSON 流程文档。</summary>
    public (DutyFlowDocument? Document, FlowValidateResponse Validation) ParseAndValidateFlowJson(string? sourceText)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            return (null, new FlowValidateResponse
            {
                Ok = true,
                IsValid = false,
                ErrorCount = 1,
                Issues = [new FlowValidationIssueDto("Error", "DF_EMPTY_SOURCE", string.Empty, "Flow JSON sourceText must not be empty.")],
                Error = "Flow JSON sourceText must not be empty.",
                ErrorCode = "STUDIO-EMPTY-SOURCE",
            });
        }

        DutyFlowDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize(sourceText, DutyFlowJsonContext.Default.DutyFlowDocument);
        }
        catch (JsonException ex)
        {
            var msg = $"Invalid flow JSON: {ex.Message}";
            return (null, new FlowValidateResponse
            {
                Ok = true,
                IsValid = false,
                ErrorCount = 1,
                Issues = [new FlowValidationIssueDto("Error", "DF_JSON_SYNTAX", string.Empty, msg)],
                Error = msg,
                ErrorCode = "STUDIO-FLOW-INVALID-JSON",
            });
        }

        var result = DutyFlowValidator.Validate(doc);
        var issues = ProjectValidationIssues(result);
        var errors = issues.Count(static x => string.Equals(x.Severity, "Error", StringComparison.OrdinalIgnoreCase));
        var warnings = issues.Count - errors;
        var normalized = doc is not null
            ? JsonSerializer.Serialize(doc, DutyFlowJsonContext.Default.DutyFlowDocument)
            : null;

        return (doc, new FlowValidateResponse
        {
            Ok = true,
            IsValid = result.IsValid,
            ErrorCount = errors,
            WarningCount = warnings,
            Issues = issues,
            NormalizedJson = normalized,
            Error = result.IsValid ? null : issues.FirstOrDefault(static x => x.Severity == "Error")?.Message,
            ErrorCode = result.IsValid ? null : "STUDIO-FLOW-VALIDATION-FAILED",
        });
    }

    private static List<FlowValidationIssueDto> ProjectValidationIssues(DutyFlowValidationResult validation)
    {
        var list = new List<FlowValidationIssueDto>(validation.Issues.Count);
        for (var i = 0; i < validation.Issues.Count; i++)
        {
            var issue = validation.Issues[i];
            list.Add(new FlowValidationIssueDto(
                issue.Severity.ToString(),
                issue.Code,
                issue.NodeId,
                issue.Message));
        }

        return list;
    }

    /// <summary>直接投影纯 JSON <c>DutyMechanicsDocument</c> 与多攻略目录（零反射）。</summary>
    public (EncounterProjectionResponse? Result, string? Error, string? ErrorCode) ProjectEncounter(string? moduleKey, uint territoryId)
    {
        if (!_workspace.TryFindDuty(moduleKey, territoryId, out var entry)
            || !_workspace.DutyCatalog.TryGetByDutyKey(entry.DutyKey, out var bundle))
        {
            return (null, $"Duty '{moduleKey ?? territoryId.ToString()}' not found in data/duties.", "STUDIO-ENCOUNTER-NOT-FOUND");
        }

        var phases = new List<EncounterPhaseDto>();
        var allStates = new List<EncounterStateDto>();
        uint stateSeq = 1u;

        if (bundle.Mechanics is not null)
        {
            foreach (var stage in bundle.Mechanics.Stages)
            {
                var states = new List<EncounterStateDto>(stage.Rules.Count);
                foreach (var r in stage.Rules)
                {
                    var dto = new EncounterStateDto
                    {
                        Id = stateSeq++,
                        Name = string.IsNullOrWhiteSpace(r.RuleId) ? $"{r.Action}/{r.Shape}" : r.RuleId,
                        PhaseId = stage.StageId,
                        TriggerKind = r.Trigger.Kind.ToString(),
                        TriggerActionId = r.Trigger.Id,
                        DurationSec = Math.Max(0.5f, r.DurationSec),
                    };
                    states.Add(dto);
                    allStates.Add(dto);
                }

                phases.Add(new EncounterPhaseDto(
                    stage.StageId,
                    states.Count,
                    states.Sum(static s => s.DurationSec),
                    states.Select(static s => s.Name).ToList()));
            }
        }

        var presets = bundle.Strategies.Profiles.Select(static p => new StrategyPresetDto
        {
            PresetId = p.StrategyId,
            DisplayCode = p.DisplayName,
            RolePriorityOrder = p.RolePriorityOrder.Select(static r => r.ToString()).ToList(),
            PreferClockwise = p.PreferClockwise,
            OptionValues = p.Options,
        }).ToList();

        var sourceFiles = _workspace.CollectDutySources(entry)
            .Select(static s => new SourceFileDto
            {
                FileName = s.FileName,
                RelativePath = s.RelativePath,
                SourceText = s.SourceText,
                HasOverride = s.HasOverride,
            }).ToList();

        var primarySource = sourceFiles.FirstOrDefault();
        var defaultArena = bundle.Mechanics?.DefaultArena ?? bundle.Metadata.DefaultArena;
        var defaultBounds = defaultArena is not null
            ? new ArenaBoundsDto
            {
                Shape = defaultArena.Shape.ToString(),
                CenterX = defaultArena.CenterX,
                CenterZ = defaultArena.CenterZ,
                HalfWidthOrRadius = defaultArena.HalfWidthOrRadius,
                HalfLength = defaultArena.HalfLength,
                RotationRad = defaultArena.RotationRad,
                Vertices = defaultArena.Vertices?.Select(static v => new Vec2Dto(v.X, v.Z)).ToList() ?? [],
            }
            : new ArenaBoundsDto();

        var hasOverride = sourceFiles.Any(static s => s.HasOverride);
        var category = MapEncounterCategory(bundle.Metadata);

        return (new EncounterProjectionResponse
        {
            Ok = true,
            ModuleKey = entry.DutyKey,
            DutyKey = entry.DutyKey,
            TerritoryId = entry.TerritoryId,
            EncounterId = entry.ContentFinderConditionId,
            Category = category,
            TypeName = entry.HasCustomScript ? $"{entry.DutyKey} (script)" : $"{entry.DutyKey} (json)",
            FileName = primarySource?.FileName ?? string.Empty,
            HasOverride = hasOverride,
            DefaultBounds = defaultBounds,
            Phases = phases,
            States = allStates,
            StrategyCatalog = new StrategyCatalogDto
            {
                HasStrategies = bundle.Strategies.HasStrategies,
                DefaultPresetId = bundle.Strategies.DefaultProfile?.StrategyId,
                Presets = presets,
            },
            SourceText = primarySource?.SourceText ?? string.Empty,
            SourceFiles = sourceFiles,
        }, null, null);
    }

    private static string MapEncounterCategory(DutyMetadataEntry meta) => meta.ContentType switch
    {
        DutyContentType.Ultimate => "Ultimate",
        DutyContentType.Raid => meta.IsHighEnd ? "Savage" : "Raid",
        DutyContentType.Trial => "Trial",
        DutyContentType.Dungeon => "DungeonBoss",
        DutyContentType.DeepDungeon => "DeepDungeon",
        DutyContentType.Special => "FieldOperation",
        _ => "Unknown",
    };

    /// <summary>执行草稿或覆写 <c>.cs</c> 脚本的 Roslyn 编译与安全扫描校验（JSON 文件走结构校验）。</summary>
    public CompileCheckResponse CompileCheck(CompileCheckRequest req)
    {
        ArgumentNullException.ThrowIfNull(req);

        var inMemory = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(req.FileName) && req.SourceText is not null)
            inMemory[req.FileName.Trim()] = req.SourceText;
        if (req.AdditionalFiles is not null)
        {
            foreach (var f in req.AdditionalFiles)
            {
                if (!string.IsNullOrWhiteSpace(f.FileName))
                    inMemory[f.FileName.Trim()] = f.SourceText ?? string.Empty;
            }
        }

        var csFiles = inMemory.Where(static kv => kv.Key.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)).ToList();
        if (csFiles.Count == 0)
        {
            var jsonDiags = new List<CompileDiagnosticDto>();
            foreach (var kv in inMemory)
            {
                try
                {
                    using var _ = JsonDocument.Parse(kv.Value);
                }
                catch (JsonException ex)
                {
                    jsonDiags.Add(new CompileDiagnosticDto
                    {
                        Severity = "Error",
                        Id = "JSON0001",
                        Message = ex.Message,
                        FilePath = kv.Key,
                        Line = (int)((ex.LineNumber ?? 0) + 1),
                        Column = (int)((ex.BytePositionInLine ?? 0) + 1),
                    });
                }
            }

            return new CompileCheckResponse
            {
                Ok = true,
                Passed = jsonDiags.Count == 0,
                ErrorSummary = jsonDiags.FirstOrDefault()?.Message,
                Diagnostics = jsonDiags,
            };
        }

        var key = req.DutyKey ?? req.ModuleKey ?? "draft";
        var cacheDir = Path.Combine(_workspace.CacheDirectory, "check");
        Directory.CreateDirectory(cacheDir);

        var sources = csFiles.Select(static kv => new ScriptSource(kv.Key, kv.Key, kv.Value)).ToArray();
        var options = CreateCompileOptions(key);
        var compiled = _compiler.CompileOrLoadFromCache(sources, cacheDir, options);
        try
        {
            var diags = compiled.Diagnostics.Select(static d => new CompileDiagnosticDto
            {
                Severity = d.Severity.ToString(),
                Id = d.Code,
                Message = d.Message,
                FilePath = d.FilePath,
                Line = d.Line,
                Column = d.Column,
            }).ToList();

            return new CompileCheckResponse
            {
                Ok = true,
                Passed = compiled.Success,
                SafetyBlocked = compiled.Diagnostics.Any(static d => d.Code.StartsWith("SCRSEC", StringComparison.OrdinalIgnoreCase)),
                ElapsedMs = compiled.ElapsedMs,
                ContentHash = compiled.ContentHash,
                ErrorSummary = compiled.ErrorSummary,
                Diagnostics = diags,
            };
        }
        finally
        {
            compiled.LoadContext?.Unload();
        }
    }

    /// <summary>尝试为回放编译并定位指定副本的用户覆写 <c>.cs</c> 脚本（无覆写时返回 null，使用纯 JSON）。</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public (CompiledOverrideLease? Lease, string? Error) CompileEncounterForReplay(string? moduleKey, uint territoryId)
    {
        if (!_workspace.TryFindDuty(moduleKey, territoryId, out var entry))
            return (null, null);

        var csSources = _workspace.CollectDutySources(entry)
            .Where(static s => s.HasOverride && s.FileName.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (csSources.Count == 0)
            return (null, null);

        var cacheDir = Path.Combine(_workspace.CacheDirectory, "replay", entry.DutyKey);
        Directory.CreateDirectory(cacheDir);

        var sources = csSources.Select(static s => new ScriptSource(s.RelativePath, s.FullPath, s.SourceText)).ToArray();
        var compiled = _compiler.CompileOrLoadFromCache(sources, cacheDir, CreateCompileOptions(entry.DutyKey));
        var ok = compiled.Success && compiled.Assembly is not null;
        var err = ok ? null : (compiled.ErrorSummary ?? "Custom override compilation failed.");
        compiled.LoadContext?.Unload();
        if (!ok)
            return (null, err);

        // 返回经编译校验的覆写目录，交由回放内核的 EncounterHost 隔离加载并实际执行覆写脚本。
        var overrideDir = Path.GetDirectoryName(csSources[0].FullPath);
        return (new CompiledOverrideLease(entry.DutyKey, overrideDir ?? csSources[0].FullPath), null);
    }

    private RoslynScriptCompileOptions CreateCompileOptions(string key) => new()
    {
        CacheVersionSalt = "studio-override-v1",
        AssemblyNamePrefix = $"Studio_{key}_",
        LoadContextPrefix = $"studio-{key}",
        SafetyPolicy = ScriptSafetyPolicy.CreateTrustPolicy(),
        ExtraSharedAssemblies = _sharedAssemblies,
        CoreAssemblyDirectory = _workspace.CoreAssemblyDirectory,
    };

    /// <summary>已通过校验的用户覆写脚本描述（由回放内核自行隔离装载与卸载）。</summary>
    public sealed class CompiledOverrideLease : IDisposable
    {
        internal CompiledOverrideLease(string dutyKey, string? scriptPath)
        {
            DutyKey = dutyKey;
            ScriptPath = scriptPath;
        }

        /// <summary>副本键。</summary>
        public string DutyKey { get; }

        /// <summary>覆写脚本目录或路径。</summary>
        public string? ScriptPath { get; }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
