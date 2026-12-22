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
        var encounters = new List<TrustEncounterSummaryDto>(dutyCat.Count);
        var catCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var flowDoc in flowDocs)
        {
            flows.Add(new TrustFlowSummaryDto
            {
                DutyKey = flowDoc.DutyKey,
                TerritoryId = flowDoc.TerritoryId,
                ContentFinderConditionId = flowDoc.ContentFinderConditionId,
                FlowTypeName = "DeclarativeJsonFlow",
                FlowSourcePath = $"flows/{flowDoc.TerritoryId}.flow.json",
                BossCount = flowDoc.Nodes.Count(static n => n.Kind == DutyFlowNodeKind.BossArena),
                HasOverride = _workspace.HasAnyOverrideForDuty(flowDoc.DutyKey),
            });
        }

        if (dutyCat.Manifest is not null)
        {
            foreach (var entry in dutyCat.Manifest.Entries)
            {
                var catName = entry.HasCustomScript ? "CustomScript" : "Declarative";
                catCounts[catName] = catCounts.GetValueOrDefault(catName) + 1;

                var sources = new List<string>(4);
                if (!string.IsNullOrWhiteSpace(entry.MechanicsFile))
                    sources.Add(entry.MechanicsFile);
                if (!string.IsNullOrWhiteSpace(entry.StrategiesFile))
                    sources.Add(entry.StrategiesFile);
                if (!string.IsNullOrWhiteSpace(entry.WaymarksFile))
                    sources.Add(entry.WaymarksFile);

                var strategyIds = Array.Empty<string>();
                if (dutyCat.TryGetByDutyKey(entry.DutyKey, out var bundle) && bundle.Strategies.HasStrategies)
                    strategyIds = bundle.Strategies.Profiles.Select(static p => p.StrategyId).ToArray();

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
            }
        }

        flows.Sort(static (a, b) => string.Compare(a.DutyKey, b.DutyKey, StringComparison.OrdinalIgnoreCase));
        encounters.Sort(static (a, b) => string.Compare(a.ModuleKey, b.ModuleKey, StringComparison.OrdinalIgnoreCase));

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

            nodes.Add(new FlowNodeDto
            {
                Index = i,
                NodeId = node.Id,
                Kind = node.Kind.ToString(),
                NextNodeId = nextId,
                Position = new Vec3Dto(node.Position.X, node.Position.Y, node.Position.Z),
                ClearRadiusYalms = node.ClearRadiusYalms,
                DataId = node.DataId != 0u ? node.DataId : null,
                RequiresYesNo = node.RequiresYesNo,
                BossModuleKey = node.BossKey,
                PrimaryDataId = node.PrimaryBossDataId != 0u ? node.PrimaryBossDataId : null,
            });

            if (!string.IsNullOrWhiteSpace(nextId))
                edges.Add(new FlowEdgeDto(node.Id, nextId, "next"));
        }

        return (new FlowProjectionResponse
        {
            Ok = true,
            DutyKey = doc.DutyKey,
            TerritoryId = doc.TerritoryId,
            ContentFinderConditionId = doc.ContentFinderConditionId,
            FlowTypeName = "DeclarativeJsonFlow",
            Nodes = nodes,
            Edges = edges,
        }, null, null);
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

        return (new EncounterProjectionResponse
        {
            Ok = true,
            ModuleKey = entry.DutyKey,
            DutyKey = entry.DutyKey,
            TerritoryId = entry.TerritoryId,
            TypeName = entry.HasCustomScript ? $"{entry.DutyKey} (script)" : $"{entry.DutyKey} (json)",
            Phases = phases,
            States = allStates,
            StrategyCatalog = new StrategyCatalogDto
            {
                HasStrategies = bundle.Strategies.HasStrategies,
                DefaultPresetId = bundle.Strategies.DefaultProfile?.StrategyId,
                Presets = presets,
            },
            SourceText = sourceFiles.FirstOrDefault()?.SourceText ?? string.Empty,
            SourceFiles = sourceFiles,
        }, null, null);
    }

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
        if (!compiled.Success || compiled.Assembly is null || compiled.LoadContext is null)
        {
            compiled.LoadContext?.Unload();
            return (null, compiled.ErrorSummary ?? "Custom override compilation failed.");
        }

        return (new CompiledOverrideLease(entry.DutyKey, compiled.LoadContext, csSources[0].FullPath), null);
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

    /// <summary>可回收覆写脚本编译租约（回放结束后自动卸载 ALC）。</summary>
    public sealed class CompiledOverrideLease : IDisposable
    {
        private CollectibleScriptLoadContext? _alc;

        internal CompiledOverrideLease(string dutyKey, CollectibleScriptLoadContext alc, string? scriptPath)
        {
            DutyKey = dutyKey;
            _alc = alc;
            ScriptPath = scriptPath;
        }

        /// <summary>副本键。</summary>
        public string DutyKey { get; }

        /// <summary>脚本路径（若存在）。</summary>
        public string? ScriptPath { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            var alc = Interlocked.Exchange(ref _alc, null);
            alc?.Unload();
        }
    }
}
