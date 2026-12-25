using System.Collections;
using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.DutyDataGen.Bmr;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// 跨版本基础事实差异比对器单元测试与全量 180 副本真实 ECS 脚本运行期探针回归测试。
/// </summary>
public sealed class DutyDataIntegrityRegressionTests
{
    private static readonly FrozenDictionary<string, Assembly> SharedScriptAssemblies = CreateSharedAssemblies();

    private static FrozenDictionary<string, Assembly> CreateSharedAssemblies()
    {
        var mechanicsAssembly = typeof(EncounterModule).Assembly;
        var simpleName = mechanicsAssembly.GetName().Name ?? "AEAssist4.Mechanics";
        return new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
        {
            [simpleName] = mechanicsAssembly
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln"))
                && Directory.Exists(Path.Combine(dir.FullName, "data", "duties", "scripts")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing AEAssist4.sln and data/duties/scripts.");
    }

    [Fact]
    public void Ae4FactDiffer_CatchesAllMutatedFoundationalData()
    {
        const string legacyBase = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 41001u, HazardShape.Circle, 8f, originSource: AoeOriginSource.SourceActor));
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 41002u, HazardShape.Cone, 30f, 0.7854f, originSource: AoeOriginSource.CastLocation));
                    ActivatePersistentComponent(new StayMoveComponent(this, freezingStatusId: 3523u));
                    ActivatePersistentComponent(new CombatHintsComponent(this, [
                        new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 41099u, Severity = 4, HintCode = "rw_test" }
                    ]));
                }
                public string DutyKey => "synth";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? s) { }
            }
            """;

        const string ecsIdentical = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EcsEncounterModule
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f)) { }
                public override string DutyKey => "synth";
                public override uint TerritoryId => 999u;
                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
                    b.SimpleAoe(41001u, HazardShape.Circle, 8f, origin: AoeOriginSource.SourceActor);
                    b.SimpleAoe(41002u, HazardShape.Cone, 30f, 0.7854f, origin: AoeOriginSource.CastLocation);
                    b.StayMoveStatus(3523u, StatusFactPolarity.Freezing);
                    b.CombatHint(CombatHintKind.Raidwide, actionId: 41099u, severity: 4, hintCode: "rw_test");
                }
            }
            """;

        var okReport = new FactDiffReport();
        Ae4FactDiffer.CompareDutyStages(
            "synth",
            Ae4FactExtractor.ExtractFromSources([("SynthEncounterScript.cs", legacyBase)], "synth", 999u),
            Ae4FactExtractor.ExtractFromSources([("SynthEncounterScript.cs", ecsIdentical)], "synth", 999u),
            okReport);
        Assert.Equal(0, okReport.RegressionCount);
        Assert.Equal(0, okReport.WarningCount);
        Assert.Equal(2, okReport.AoesVerified);
        Assert.Equal(1, okReport.StayMovesVerified);
        Assert.Equal(1, okReport.CombatHintsVerified);
        Assert.Equal(1, okReport.ArenasVerified);

        const string ecsMutated = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.Synth;
            public sealed class SynthEncounterScript : EcsEncounterModule
            {
                public SynthEncounterScript() : base(ArenaBoundsSpec.Circle(new Vector2(100f, 105f), 25f)) { }
                public override string DutyKey => "synth";
                public override uint TerritoryId => 999u;
                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 105f), 25f));
                    // 41001 dropped; 41002 flipped origin & radius mutated
                    b.SimpleAoe(41002u, HazardShape.Cone, 25f, 0.7854f, origin: AoeOriginSource.SourceActor);
                    // 3523 polarity flipped Freezing -> Pyretic
                    b.StayMoveStatus(3523u, StatusFactPolarity.Pyretic);
                    // CombatHint 41099 dropped
                }
            }
            """;

        var badReport = new FactDiffReport();
        Ae4FactDiffer.CompareDutyStages(
            "synth",
            Ae4FactExtractor.ExtractFromSources([("SynthEncounterScript.cs", legacyBase)], "synth", 999u),
            Ae4FactExtractor.ExtractFromSources([("SynthEncounterScript.cs", ecsMutated)], "synth", 999u),
            badReport);

        Assert.Contains(badReport.Findings, f => f.RuleCode == "REG_ARENA_MISMATCH");
        Assert.Contains(badReport.Findings, f => f.RuleCode == "REG_AOE_MISMATCH" && f.BaseValue.Contains("41001"));
        Assert.Contains(badReport.Findings, f => f.RuleCode == "REG_AOE_MISMATCH" && f.BaseValue.Contains("41002"));
        Assert.Contains(badReport.Findings, f => f.RuleCode == "REG_STAYMOVE_MISMATCH" && f.BaseValue.Contains("3523"));
        Assert.Contains(badReport.Findings, f => f.RuleCode == "REG_COMBAT_HINT_MISMATCH" && f.BaseValue.Contains("41099"));
        Assert.Contains(badReport.Findings, f => f.RuleCode == "WARN_MISSING_UINT_ID" && f.BaseValue == "41001");
    }

    [Fact]
    public void All180DutyScripts_LiveEcsRuntimeProbe_EmitsValidGeometryAndCleanlyGcs()
    {
        var repoRoot = FindRepoRoot();
        var scriptsRoot = Path.Combine(repoRoot, "data", "duties", "scripts");
        var cacheDir = Path.Combine(repoRoot, "artifacts", "script-validate-cache");
        Directory.CreateDirectory(cacheDir);

        var subDirs = Directory.GetDirectories(scriptsRoot, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(subDirs, StringComparer.OrdinalIgnoreCase);

        var compiler = new RoslynScriptCompiler();
        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "encounter-script-v1",
            AssemblyNamePrefix = "EncScript_",
            LoadContextPrefix = "EncScript",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = SharedScriptAssemblies,
            BypassCache = false
        };

        var scriptsProbed = 0;
        var ecsModulesProbed = 0;
        var aoeRulesProbed = 0;
        var stayMoveStatusesProbed = 0;
        var failures = new List<string>();

        foreach (var dir in subDirs)
        {
            var groupKey = Path.GetFileName(dir);
            var csFiles = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories);
            if (csFiles.Length == 0)
                continue;
            Array.Sort(csFiles, static (a, b) => StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b)));

            var sources = new ScriptSource[csFiles.Length];
            for (var i = 0; i < csFiles.Length; i++)
            {
                var rel = Path.GetRelativePath(dir, csFiles[i]).Replace('\\', '/');
                sources[i] = new ScriptSource(rel, csFiles[i], File.ReadAllText(csFiles[i]));
            }

            var result = compiler.CompileOrLoadFromCache(sources, cacheDir, options, TestContext.Current.CancellationToken);
            try
            {
                if (!result.Success || result.Assembly is null)
                {
                    failures.Add($"[{groupKey}] compile failed");
                    continue;
                }

                var scriptType = result.Assembly.GetExportedTypes()
                    .FirstOrDefault(t => typeof(IEncounterScript).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
                if (scriptType is null)
                {
                    failures.Add($"[{groupKey}] missing IEncounterScript");
                    continue;
                }

                var script = (IEncounterScript)Activator.CreateInstance(scriptType)!;
                scriptsProbed++;

                foreach (var ecs in ExtractEcsModules(script))
                {
                    ecsModulesProbed++;
                    ProbeEcsModule(groupKey, ecs, ref aoeRulesProbed, ref stayMoveStatusesProbed, failures);
                }
            }
            finally
            {
                result.LoadContext?.Unload();
            }
        }

        Assert.True(failures.Count == 0, $"Live 180-duty probe found {failures.Count} failures:\n" + string.Join("\n", failures.Take(30)));
        Assert.Equal(180, scriptsProbed);
        Assert.True(ecsModulesProbed >= 98, $"Expected >=98 EcsEncounterModule instances, got {ecsModulesProbed}.");
        Assert.True(aoeRulesProbed >= 300, $"Expected >=300 SpawnHazard AoE rules probed across EcsEncounterModules, got {aoeRulesProbed}.");
        Assert.True(stayMoveStatusesProbed >= 10, $"Expected >=10 StayMove statuses probed, got {stayMoveStatusesProbed}.");
    }

    [Fact]
    public void TX6fe1295WipeAndEx73MementoSplit_ArenaModifiersNeverStuckOrShadowed()
    {
        var repoRoot = FindRepoRoot();
        var cacheDir = Path.Combine(repoRoot, "artifacts", "script-validate-cache");
        Directory.CreateDirectory(cacheDir);
        var compiler = new RoslynScriptCompiler();
        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "encounter-script-v1",
            AssemblyNamePrefix = "EncScript_",
            LoadContextPrefix = "EncScript",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = SharedScriptAssemblies,
            BypassCache = false
        };

        // 1. t_x6fe_1295: wipe must clear GrandCross (prio 30) and Split (prio 20) instead of colliding at prio 20.
        using (var txLoaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "duties", "scripts", "t_x6fe_1295")))
        {
            var txModule = Assert.IsAssignableFrom<EncounterModule>(txLoaded.Script);
            var player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f) };
            var view = new EncounterWorldView { NowSec = 1f, Player = player, Actors = [player], RunState = txModule.RunState };

            txModule.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = 1f });
            txModule.Update(in view);
            Assert.Equal(ArenaShape.Circle, txModule.CurrentBounds.Shape);

            txModule.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x80000029u, Param1 = 0u, ObservedAtSec = 2f });
            var txV2 = view with { NowSec = 2f };
            txModule.Update(in txV2);
            Assert.Equal(ArenaShape.Rect, txModule.CurrentBounds.Shape);

            txModule.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00020001u, ObservedAtSec = 3f });
            var txV3 = view with { NowSec = 3f };
            txModule.Update(in txV3);
            Assert.Equal(ArenaShape.CustomDiff, txModule.CurrentBounds.Shape);
        }

        // 2. ex73: MementoMori split (prio 20) must clear stale GrandCross (prio 30) instead of being shadowed.
        using (var exLoaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "duties", "scripts", "ex73")))
        {
            var exModule = Assert.IsAssignableFrom<EcsEncounterModule>(exLoaded.Script);
            var player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f) };
            var view = new EncounterWorldView { NowSec = 1f, Player = player, Actors = [player], RunState = exModule.RunState };

            exModule.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x2u, ObservedAtSec = 1f });
            Assert.Equal(ArenaShape.Circle, exModule.CurrentBounds.Shape);

            exModule.DispatchMapEffect(new MapEffectEvent { Index = 0x18, State = 0x00020001u, ObservedAtSec = 2f });
            var exV2 = view with { NowSec = 2f };
            exModule.Update(in exV2);
            Assert.Equal(ArenaShape.CustomDiff, exModule.CurrentBounds.Shape);
        }

        // 3. m9s: NarrowRect / Circle / Shrink transitions must clear competing higher-priority modifiers in blueprint.
        using (var m9Loaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "duties", "scripts", "m9s")))
        {
            var m9Module = Assert.IsAssignableFrom<EcsEncounterModule>(m9Loaded.Script);
            var player = new EncounterActor { EntityId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f) };
            var view = new EncounterWorldView { NowSec = 1f, Player = player, Actors = [player], RunState = m9Module.RunState };

            m9Module.DispatchMapEffect(new MapEffectEvent { Index = 0x11, State = 0x00800040u, ObservedAtSec = 1f });
            m9Module.Update(in view);
            Assert.Equal(ArenaShape.Rect, m9Module.CurrentBounds.Shape);
            Assert.Equal(5f, m9Module.CurrentBounds.HalfLength, precision: 3);

            m9Module.DispatchMapEffect(new MapEffectEvent { Index = 0x10, State = 0x00020001u, ObservedAtSec = 2f });
            var m9V2 = view with { NowSec = 2f };
            m9Module.Update(in m9V2);
            Assert.Equal(ArenaShape.Circle, m9Module.CurrentBounds.Shape);

            m9Module.DispatchMapEffect(new MapEffectEvent { Index = 0x00, State = 0x00020001u, ObservedAtSec = 3f });
            var m9V3 = view with { NowSec = 3f };
            m9Module.Update(in m9V3);
            Assert.Equal(ArenaShape.Rect, m9Module.CurrentBounds.Shape);
            Assert.Equal(20f, m9Module.CurrentBounds.HalfLength, precision: 3);
        }
    }

    private sealed record LoadedScript(RoslynScriptCompileResult Result, IEncounterScript Script) : IDisposable
    {
        public void Dispose() => Result.LoadContext?.Unload();
    }

    private static LoadedScript LoadScript(RoslynScriptCompiler compiler, RoslynScriptCompileOptions options, string cacheDir, string dir)
    {
        var csFiles = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories);
        Array.Sort(csFiles, static (a, b) => StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b)));
        var sources = new ScriptSource[csFiles.Length];
        for (var i = 0; i < csFiles.Length; i++)
            sources[i] = new ScriptSource(Path.GetRelativePath(dir, csFiles[i]).Replace('\\', '/'), csFiles[i], File.ReadAllText(csFiles[i]));
        var result = compiler.CompileOrLoadFromCache(sources, cacheDir, options);
        Assert.True(result.Success && result.Assembly is not null, $"Failed to load script '{Path.GetFileName(dir)}'.");
        var scriptType = result.Assembly!.GetExportedTypes()
            .First(t => typeof(IEncounterScript).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        return new LoadedScript(result, (IEncounterScript)Activator.CreateInstance(scriptType)!);
    }

    private static List<EcsEncounterModule> ExtractEcsModules(IEncounterScript script)
    {
        var list = new List<EcsEncounterModule>();
        if (script is EcsEncounterModule direct)
        {
            list.Add(direct);
            return list;
        }
        if (script is MultiBossEncounterScript multi)
        {
            var stagesField = typeof(MultiBossEncounterScript).GetField("_stages", BindingFlags.Instance | BindingFlags.NonPublic);
            if (stagesField?.GetValue(multi) is IList stages)
            {
                foreach (var entry in stages)
                {
                    if (entry is null) continue;
                    var modField = entry.GetType().GetField("Module", BindingFlags.Instance | BindingFlags.Public);
                    if (modField?.GetValue(entry) is EcsEncounterModule ecs)
                        list.Add(ecs);
                }
            }
        }
        return list;
    }

    private static void ProbeEcsModule(
        string groupKey,
        EcsEncounterModule ecs,
        ref int aoeRulesProbed,
        ref int stayMoveStatusesProbed,
        List<string> failures)
    {
        var bp = ecs.Blueprint;
        var modName = $"{groupKey}/{ecs.GetType().Name}";

        if (bp.BaseArena.Shape != ecs.DefaultBounds.Shape
            || MathF.Abs(bp.BaseArena.HalfWidthOrRadius - ecs.DefaultBounds.HalfWidthOrRadius) > 0.01f
            || MathF.Abs(bp.BaseArena.HalfLength - ecs.DefaultBounds.HalfLength) > 0.01f)
        {
            failures.Add($"[{modName}] BaseArena mismatch vs DefaultBounds.");
        }

        if (bp.Actions.Count > MechWorld.MaxOwnedIds)
            failures.Add($"[{modName}] Blueprint.Actions.Count={bp.Actions.Count} exceeds MaxOwnedIds={MechWorld.MaxOwnedIds}.");
        if (bp.TileGrids.Count > MechWorld.MaxTileGrids)
            failures.Add($"[{modName}] Blueprint.TileGrids.Count={bp.TileGrids.Count} exceeds MaxTileGrids={MechWorld.MaxTileGrids}.");

        var casterPos = new Vector2(95f, 105f);
        var castLoc = new Vector2(108f, 112f);
        var caster = new EncounterActor
        {
            EntityId = 70001UL,
            DataId = 0x1234u,
            PositionYalms = new Vector3(casterPos.X, 0f, casterPos.Y),
            FacingRad = 0.5f,
            CurrentHp = 1000u,
            MaxHp = 1000u,
            IsHostile = true,
            IsTargetable = true
        };
        var player = new EncounterActor
        {
            EntityId = 80001UL,
            PositionYalms = new Vector3(100f, 0f, 100f),
            CurrentHp = 1000u,
            MaxHp = 1000u
        };

        for (var r = 0; r < bp.TriggerRules.Count; r++)
        {
            var rule = bp.TriggerRules[r];
            if (rule.Action != TriggerActionKind.SpawnHazard || rule.OnEvent != MechEventKind.CastStarted)
                continue;

            ActionFact? found = null;
            for (var a = 0; a < bp.Actions.Count; a++)
            {
                if (bp.Actions[a].SemanticTag == rule.MatchTag)
                {
                    found = bp.Actions[a];
                    break;
                }
            }
            if (found is not { } af)
                continue;

            aoeRulesProbed++;
            ecs.ResetRun();
            var cast = new ActorCastInfo
            {
                ActionId = af.ActionId,
                LocationXZ = castLoc,
                HasLocation = true,
                RotationRad = 0.5f,
                EndSec = 6.0f
            };
            ecs.DispatchCastStarted(in caster, in cast, 1.0f);
            var view = new EncounterWorldView
            {
                NowSec = 1.0f,
                Player = player,
                PlayerSlot = 0,
                Actors = [caster, player],
                RunState = ecs.RunState
            };
            ecs.Update(in view);
            var sink = new ProbeSink();
            ecs.Emit(in view, sink);

            var expectedShape = af.IsCharge ? HazardShape.Rect : af.Shape;
            var expectedOrigin = af.IsCharge ? casterPos : (af.Origin == AoeOriginSource.SourceActor ? casterPos : castLoc);
            var expectedParam1 = af.IsCharge ? Vector2.Distance(casterPos, castLoc) : af.Param1;

            var matched = sink.Hazards.FirstOrDefault(h => h.ActionId == af.ActionId);
            if (matched.ActionId != af.ActionId)
            {
                failures.Add($"[{modName}] AID {af.ActionId} did not emit hazard.");
                continue;
            }
            if (matched.Shape != expectedShape)
                failures.Add($"[{modName}] AID {af.ActionId} shape mismatch: expected {expectedShape}, got {matched.Shape}.");
            if (Vector2.Distance(matched.OriginXZ, expectedOrigin) > 0.05f)
                failures.Add($"[{modName}] AID {af.ActionId} origin mismatch: expected {expectedOrigin}, got {matched.OriginXZ}.");
            if (MathF.Abs(matched.Param1 - expectedParam1) > 0.05f)
                failures.Add($"[{modName}] AID {af.ActionId} param1 mismatch: expected {expectedParam1}, got {matched.Param1}.");
            if (MathF.Abs(matched.Param2 - af.Param2) > 0.01f || MathF.Abs(matched.Param3 - af.Param3) > 0.01f)
                failures.Add($"[{modName}] AID {af.ActionId} param2/3 mismatch.");
            if (matched.TargetPartyMask != PartyBitMask.All8)
                failures.Add($"[{modName}] AID {af.ActionId} TargetPartyMask was {matched.TargetPartyMask.Bits}, expected All8.");
            if (!float.IsFinite(matched.OriginXZ.X) || !float.IsFinite(matched.OriginXZ.Y) || !float.IsFinite(matched.Param1))
                failures.Add($"[{modName}] AID {af.ActionId} emitted non-finite geometry.");

            for (var o = 0; o < ecs.MechWorld.OverflowCounts.Length; o++)
            {
                if (ecs.MechWorld.OverflowCounts[o] > 0)
                    failures.Add($"[{modName}] AID {af.ActionId} overflowed store {(MechStoreKind)o}.");
            }

            if (rule.Scope == LifecycleScope.BoundToCast)
            {
                ecs.DispatchCastFinished(in caster, in cast, 2.0f);
                var afterView = view with { NowSec = 2.0f };
                ecs.Update(in afterView);
                var afterSink = new ProbeSink();
                ecs.Emit(in afterView, afterSink);
                if (afterSink.Hazards.Any(h => h.ActionId == af.ActionId))
                    failures.Add($"[{modName}] AID {af.ActionId} leaked hazard after CastFinished.");
            }
        }

        for (var s = 0; s < bp.Statuses.Count; s++)
        {
            var sf = bp.Statuses[s];
            if (sf.Polarity is not (StatusFactPolarity.Pyretic or StatusFactPolarity.NoMovement or StatusFactPolarity.Freezing))
                continue;

            stayMoveStatusesProbed++;
            ecs.ResetRun();
            ecs.DispatchStatusGain(in player, new ActorStatusEvent { StatusId = sf.StatusId, RemainingSec = 5.5f }, 2.0f);
            var view = new EncounterWorldView
            {
                NowSec = 2.0f,
                Player = player,
                PlayerSlot = 0,
                Actors = [player],
                RunState = ecs.RunState
            };
            ecs.Update(in view);
            var sink = new ProbeSink();
            ecs.Emit(in view, sink);

            var expectedKind = sf.Polarity switch
            {
                StatusFactPolarity.Pyretic => KinematicsKind.Pyretic,
                StatusFactPolarity.NoMovement => KinematicsKind.Acceleration,
                _ => KinematicsKind.Freezing
            };
            var k = sink.Kinematics.FirstOrDefault(x => x.Kind == expectedKind);
            if (sink.Kinematics.Count == 0 || k.Kind != expectedKind || MathF.Abs(k.EndSec - 7.5f) > 0.05f)
            {
                failures.Add($"[{modName}] StayMove status {sf.StatusId} ({sf.Polarity}) failed to emit {expectedKind} with EndSec=7.5 (got count={sink.Kinematics.Count}, end={k.EndSec}).");
            }

            ecs.DispatchStatusLose(in player, new ActorStatusEvent { StatusId = sf.StatusId }, 3.0f);
            var afterView = view with { NowSec = 3.0f };
            ecs.Update(in afterView);
            var afterSink = new ProbeSink();
            ecs.Emit(in afterView, afterSink);
            if (afterSink.Kinematics.Any(x => x.Kind == expectedKind))
                failures.Add($"[{modName}] StayMove status {sf.StatusId} leaked after StatusLose.");
        }
    }

    private sealed class ProbeSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<KinematicsSpec> Kinematics { get; } = [];
        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) => Kinematics.Add(kinematics);
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) { }
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
