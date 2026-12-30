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
/// 跨版本基础事实差异比对器单元测试与全量 428 副本真实 ECS 脚本运行期探针回归测试。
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
                && File.Exists(Path.Combine(dir.FullName, "data", "packs", "_official", "global", "duties", "manifest.json")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root containing AEAssist4.sln and data/packs/_official/global/duties/manifest.json.");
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
        var dutiesRoot = Path.Combine(repoRoot, "data", "packs", "_official", "duties");
        var cacheDir = Path.Combine(repoRoot, "artifacts", "script-validate-cache");
        Directory.CreateDirectory(cacheDir);

        var dutyDirs = Directory.GetDirectories(dutiesRoot, "*", SearchOption.TopDirectoryOnly);
        Array.Sort(dutyDirs, StringComparer.OrdinalIgnoreCase);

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

        foreach (var dutyDir in dutyDirs)
        {
            var groupKey = Path.GetFileName(dutyDir);
            var dir = Path.Combine(dutyDir, "scripts");
            if (!Directory.Exists(dir))
                continue;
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

        Assert.True(failures.Count == 0, $"Live 428-duty probe found {failures.Count} failures:\n" + string.Join("\n", failures.Take(30)));
        Assert.Equal(428, scriptsProbed);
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
        using (var txLoaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "packs", "_official", "duties", "t_x6fe_1295", "scripts")))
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
        using (var exLoaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "packs", "_official", "duties", "ex73", "scripts")))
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
        using (var m9Loaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "packs", "_official", "duties", "m9s", "scripts")))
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
                // A ground effect can reuse the action ID after the cast-bound instance expires.
                if (afterSink.Hazards.Any(h => h.Id == matched.Id
                    || (h.ActionId == af.ActionId && h.OwnerEntityId == caster.EntityId)))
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

    [Fact]
    public void TEnuo1361_CoordinateReplay_PreventsBothNaughtHuntsDeathsAndHandlesAllMechanics()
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

        using var loaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "packs", "_official", "duties", "t_enuo_1361", "scripts"));
        var mod = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        Assert.Equal(1361u, loaded.Script.TerritoryId);
        Assert.Equal("t_enuo_1361", loaded.Script.DutyKey);

        const ulong bossId = 1073776382UL;
        const ulong playerId = 268637223UL;
        const ulong ally1Id = 268720381UL;
        const ulong ally2Id = 268589223UL;
        const ulong chaser1Id = 1073776595UL;
        const ulong chaser2Id = 1073776594UL;

        var boss = new EncounterActor { EntityId = bossId, DataId = 19897u, PositionYalms = new Vector3(100f, 0f, 100f) };
        var player = new EncounterActor { EntityId = playerId, PartySlot = 0, PositionYalms = new Vector3(98.2f, 0f, 100.3f) };
        var ally1 = new EncounterActor { EntityId = ally1Id, PartySlot = 1, PositionYalms = new Vector3(107.6f, 0f, 102.6f) };
        var ally2 = new EncounterActor { EntityId = ally2Id, PartySlot = 2, PositionYalms = new Vector3(92.8f, 0f, 104.0f) };
        var chaser1 = new EncounterActor { EntityId = chaser1Id, DataId = 20148u, PositionYalms = new Vector3(117f, 0f, 100f) };
        var chaser2 = new EncounterActor { EntityId = chaser2Id, DataId = 20148u, PositionYalms = new Vector3(83f, 0f, 100f) };

        // Death #1 replay: Tether 404 -> Cast 48474 -> EventCast 49940 -> Tether 405 -> Wave-2 Tether 404 on player.
        mod.ResetRun();
        mod.DispatchTethered(in chaser1, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally1Id }, 82.45f);
        mod.DispatchTethered(in chaser2, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally2Id }, 82.45f);
        mod.DispatchCastStarted(in chaser1, new ActorCastInfo { ActionId = 48474u, HasLocation = true, LocationXZ = new Vector2(117f, 100f), EndSec = 88.2f }, 82.50f);
        mod.DispatchCastFinished(in chaser1, new ActorCastInfo { ActionId = 48474u }, 88.49f);
        var chaser1Wave1 = chaser1 with { PositionYalms = new Vector3(104.7f, 0f, 101.9f) };
        mod.DispatchEventCast(in chaser1Wave1, new ActorCastInfo { ActionId = 49940u, HasLocation = true, LocationXZ = new Vector2(104.7f, 101.9f) }, 97.49f);
        mod.DispatchTethered(in ally1, new ActorTetherEvent { TetherId = 405u, TargetEntityId = playerId }, 91.94f);
        // Wave-2 retarget onto player must continue pulsing immediately (< 1.5s), not reset to +6s.
        mod.DispatchTethered(in chaser1Wave1, new ActorTetherEvent { TetherId = 404u, TargetEntityId = playerId }, 97.55f);

        var v1 = new EncounterWorldView
        {
            NowSec = 97.60f,
            Player = player,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [player, ally1, ally2],
            Actors = [boss, player, ally1, ally2, chaser1Wave1, chaser2],
            Arena = mod.CurrentBounds,
            RunState = mod.RunState
        };
        mod.Update(in v1);
        var sink1 = new ProbeSink();
        mod.Emit(in v1, sink1);

        Assert.Contains(404u, sink1.OwnedTetherIds);
        Assert.Contains(405u, sink1.OwnedTetherIds);
        Assert.Contains(172u, sink1.OwnedHeadmarkerIds);
        Assert.Contains(48474u, sink1.OwnedActionIds);
        Assert.Contains(49940u, sink1.OwnedActionIds);

        var wave2Hazards = sink1.Hazards.Where(h => h.ActionId == 49940u).ToList();
        Assert.True(wave2Hazards.Count >= 2, $"Expected current + next-step 49940 hazards on Wave-2, got {wave2Hazards.Count}.");
        Assert.All(wave2Hazards, h => Assert.True(h.EndSec < 97.60f + 1.5f, $"Wave-2 chaser hazard must not use 6s delay; got EndSec={h.EndSec:F2}."));

        // Feed emitted chaser circles into HybridAvoidanceSolver: player at (98.2, 100.3) must move outside 6y.
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var arena = WalkableDomain.FromArena(ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f));
        var prims = new HazardPrimitive[wave2Hazards.Count];
        for (var i = 0; i < wave2Hazards.Count; i++)
        {
            var h = wave2Hazards[i];
            prims[i] = HazardPrimitive.CreateCircle(h.OriginXZ, h.Param1, h.StartSec, h.EndSec, h.Certainty, h.OwnerEntityId, h.Id);
        }
        var sp = SolverPlayerState.Standing(new Vector2(98.2f, 100.3f), 6.0f);
        var res = solver.Solve(ws, in arena, prims, HardConstraintBuffer.Empty, CombatValueField.None, in sp, 97.60f, SolverConfig.CasterTurret);
        Assert.True(res.PlanNeedsMove, "Solver must move player away from Wave-2 chaser.");
        Assert.All(wave2Hazards, h => Assert.True(Vector2.Distance(res.TargetPoint, h.OriginXZ) > h.Param1,
            $"Target {res.TargetPoint} remained inside chaser circle {h.OriginXZ} r={h.Param1}."));

        // Death #2 replay: chaser stepping (98.2,90.1)->(95.2,90.8) covers (93.2,96.1), and TetherBroken clears only matching chaser.
        mod.ResetRun();
        var d2ChaserA = new EncounterActor { EntityId = 1073776933UL, DataId = 20148u, PositionYalms = new Vector3(112f, 0f, 112f) };
        var d2ChaserB = new EncounterActor { EntityId = 1073776932UL, DataId = 20148u, PositionYalms = new Vector3(88f, 0f, 88f) };
        var d2Player = player with { PositionYalms = new Vector3(93.2f, 0f, 96.1f) };
        mod.DispatchTethered(in d2ChaserA, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally1Id }, 371.32f);
        mod.DispatchTethered(in d2ChaserB, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally2Id }, 371.32f);
        mod.DispatchEventCast(in d2ChaserA, new ActorCastInfo { ActionId = 49940u, HasLocation = true, LocationXZ = new Vector2(95.2f, 90.8f) }, 384.92f);
        // Live TetherBroken sends TetherId == 0u.
        mod.DispatchUntethered(in d2ChaserB, new ActorTetherEvent { TetherId = 0u }, 384.93f);

        var v2 = v1 with { NowSec = 385.00f, Player = d2Player, Actors = [boss, d2Player, ally1, ally2, d2ChaserA] };
        mod.Update(in v2);
        var sink2 = new ProbeSink();
        mod.Emit(in v2, sink2);
        var d2Hazards = sink2.Hazards.Where(h => h.ActionId == 49940u).ToList();
        Assert.Equal(2, d2Hazards.Count);
        Assert.Contains(d2Hazards, h => Vector2.Distance(new Vector2(93.2f, 96.1f), h.OriginXZ) < h.Param1);
        Assert.DoesNotContain(d2Hazards, h => Vector2.Distance(new Vector2(88f, 88f), h.OriginXZ) < 1f);

        // Void Vortex (49946/49947/49948): DonutSector (outer=19, inner=17, halfAngle=10/20/30 deg)
        // centered at cast.LocationXZ (rim curvature origin 18y from arena center) so the arc sweeps through (100,100).
        mod.ResetRun();
        var vortexActor = new EncounterActor { EntityId = 500UL, DataId = 19899u, PositionYalms = new Vector3(100f, 0f, 100f) };
        mod.DispatchCastStarted(in vortexActor, new ActorCastInfo { ActionId = 49946u, HasLocation = true, LocationXZ = new Vector2(95.3f, 82.6f), RotationRad = 0.436f, EndSec = 139.0f }, 135.33f);
        mod.DispatchCastStarted(in vortexActor, new ActorCastInfo { ActionId = 49947u, HasLocation = true, LocationXZ = new Vector2(104.6f, 117.4f), RotationRad = -2.531f, EndSec = 139.0f }, 135.33f);
        mod.DispatchCastStarted(in vortexActor, new ActorCastInfo { ActionId = 49948u, HasLocation = true, LocationXZ = new Vector2(91.0f, 115.6f), RotationRad = -3.142f, EndSec = 139.0f }, 135.33f);
        var vVortex = v1 with { NowSec = 135.40f, Actors = [boss, player, vortexActor] };
        mod.Update(in vVortex);
        var sinkVortex = new ProbeSink();
        mod.Emit(in vVortex, sinkVortex);
        foreach (var (aid, expectedDeg, expectedOrigin) in new[]
        {
            (49946u, 10f, new Vector2(95.3f, 82.6f)),
            (49947u, 20f, new Vector2(104.6f, 117.4f)),
            (49948u, 30f, new Vector2(91.0f, 115.6f))
        })
        {
            var arc = Assert.Single(sinkVortex.Hazards, h => h.ActionId == aid);
            Assert.Equal(HazardShape.DonutSector, arc.Shape);
            Assert.Equal(expectedOrigin, arc.OriginXZ);
            Assert.Equal(19f, arc.Param1, precision: 2);
            Assert.Equal(17f, arc.Param2, precision: 2);
            Assert.Equal(expectedDeg * (MathF.PI / 180f), arc.Param3, precision: 3);
        }

        // Chaos Torrent (49953): 10 staggered 45-degree cones only emit earliest wave immediately.
        mod.ResetRun();
        for (var k = 0; k < 10; k++)
        {
            var coneCaster = new EncounterActor { EntityId = 900UL + (ulong)k, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
            mod.DispatchCastStarted(in coneCaster, new ActorCastInfo
            {
                ActionId = 49953u,
                HasLocation = true,
                LocationXZ = new Vector2(100f, 100f),
                RotationRad = k * (MathF.PI / 4f),
                EndSec = 60.6f + (k * 0.4f)
            }, 52.64f + (k * 0.4f));
        }
        var vCone = v1 with { NowSec = 57.0f };
        mod.Update(in vCone);
        var sinkCone = new ProbeSink();
        mod.Emit(in vCone, sinkCone);
        var immediateCones = sinkCone.Hazards.Count(h => h.ActionId == 49953u);
        Assert.InRange(immediateCones, 1, 4);
        Assert.True(sinkCone.FutureHazards.Any(h => h.ActionId == 49953u), "Expected lookahead future cones for Chaos Torrent.");

        // Deep Freeze (49966 + Icon 327) & Dimension Zero (49970 + Icon 719).
        mod.ResetRun();
        var dfCaster = new EncounterActor { EntityId = 700UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
        mod.DispatchCastStarted(in dfCaster, new ActorCastInfo { ActionId = 49966u, TargetEntityId = ally1Id, HasLocation = true, LocationXZ = ally1.PosXZ, EndSec = 74.76f }, 68.77f);
        mod.DispatchEventIcon(in boss, 719u, ally2Id, 345.96f);
        var vDf = v1 with { NowSec = 70.0f };
        mod.Update(in vDf);
        var sinkDf = new ProbeSink();
        mod.Emit(in vDf, sinkDf);
        Assert.Contains(327u, sinkDf.OwnedHeadmarkerIds);
        var dfHaz = Assert.Single(sinkDf.Hazards, h => h.ActionId == 49966u);
        Assert.Equal(HazardCertainty.AllyOwnedDynamic, dfHaz.Certainty);
        Assert.Equal(15f, dfHaz.Param1, precision: 2);
        Assert.Contains(sinkDf.Goals, g => g.Kind == GoalHintKind.LineStack && g.TargetEntityId == ally2Id);

        for (var hit = 0; hit < 3; hit++)
            mod.DispatchEventCast(in boss, new ActorCastInfo { ActionId = 49970u }, 351.3f + hit);
        var vAfterDz = vDf with { NowSec = 354.5f };
        mod.Update(in vAfterDz);
        var sinkAfterDz = new ProbeSink();
        mod.Emit(in vAfterDz, sinkAfterDz);
        Assert.DoesNotContain(sinkAfterDz.Goals, g => g.Kind == GoalHintKind.LineStack);

        // Add Phase arena transition: 49954 must NOT prematurely expand Circle(20); MapEffect(0, 0x20001) -> Rect(80,80);
        // 49981 Looming Emptiness emits r=42f; MapEffect(0, 0x80004) immediately restores Circle(20).
        mod.ResetRun();
        Assert.Equal(ArenaShape.Circle, mod.CurrentBounds.Shape);
        Assert.Equal(20f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
        mod.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 49954u, EndSec = 158.9f }, 153.88f);
        Assert.Equal(ArenaShape.Circle, mod.CurrentBounds.Shape);
        Assert.Equal(20f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
        mod.DispatchMapEffect(new MapEffectEvent { Index = 0, State = 0x00020001u, ObservedAtSec = 169.6f });
        Assert.Equal(ArenaShape.Rect, mod.CurrentBounds.Shape);
        Assert.Equal(80f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
        Assert.Equal(80f, mod.CurrentBounds.HalfLength, precision: 2);
        var bigImpactCaster = new EncounterActor { EntityId = 810UL, DataId = 9020u, PositionYalms = new Vector3(100f, 0f, 100f) };
        mod.DispatchCastStarted(in bigImpactCaster, new ActorCastInfo { ActionId = 49981u, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 179.9f }, 173.2f);
        var vAdd = v1 with { NowSec = 175.0f, Arena = mod.CurrentBounds };
        mod.Update(in vAdd);
        var sinkAdd = new ProbeSink();
        mod.Emit(in vAdd, sinkAdd);
        var bigImpact = Assert.Single(sinkAdd.Hazards, h => h.ActionId == 49981u);
        Assert.Equal(42f, bigImpact.Param1, precision: 2);
        mod.DispatchMapEffect(new MapEffectEvent { Index = 0, State = 0x00080004u, ObservedAtSec = 231.5f });
        Assert.Equal(ArenaShape.Circle, mod.CurrentBounds.Shape);
        Assert.Equal(20f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
    }

    [Fact]
    public void M11n_CoordinateReplay_PreventsFallOffDeathsAndHandlesArenaSplits()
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

        using var loaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "packs", "_official", "duties", "m11n", "scripts"));
        var mod = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);
        Assert.Equal(1324u, loaded.Script.TerritoryId);
        Assert.Equal("m11n", loaded.Script.DutyKey);

        var boss = new EncounterActor { EntityId = 1073767986UL, DataId = 0x4AE8u, PositionYalms = new Vector3(100f, 0f, 100f) };
        var player = new EncounterActor { EntityId = 268637223UL, PartySlot = 0, PositionYalms = new Vector3(112.3f, 0f, 113.0f) };
        var ally = new EncounterActor { EntityId = 268649218UL, PartySlot = 1, PositionYalms = new Vector3(98.4f, 0f, 104.8f) };
        var comet = new EncounterActor { EntityId = 1073767972UL, DataId = 0x4AE9u, HitboxRadius = 2.16f, PositionYalms = new Vector3(112.3f, 0f, 112.1f) };
        var helper = new EncounterActor { EntityId = 1073768022UL, DataId = 0x233Cu, PositionYalms = new Vector3(100f, 0f, 100f) };

        // 1. Death #2 prevention: Double Tyrannhilation (46053) emits LoS shelter behind comets, NOT a 30y circle.
        mod.ResetRun();
        Assert.Equal(ArenaShape.Rect, mod.CurrentBounds.Shape);
        Assert.Equal(20f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
        mod.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46053u, HasLocation = true, LocationXZ = new Vector2(100f, 100f), EndSec = 317.0f }, 308.3f);
        var vLos = new EncounterWorldView
        {
            NowSec = 310.5f,
            Player = player,
            PlayerSlot = 0,
            PrimaryBoss = boss,
            HasPrimaryBoss = true,
            Party = [player, ally],
            Actors = [boss, player, ally, comet],
            Arena = mod.CurrentBounds,
            RunState = mod.RunState
        };
        mod.Update(in vLos);
        var sinkLos = new ProbeSink();
        mod.Emit(in vLos, sinkLos);
        Assert.Contains(46053u, sinkLos.OwnedActionIds);
        Assert.DoesNotContain(sinkLos.Hazards, h => h.ActionId == 46053u);
        var los = Assert.Single(sinkLos.LineOfSightShelters);
        Assert.Equal(1, los.BlockerCount);

        // 2. Massive Meteor (46051 + HM 318) emits StackOnAlly goal, NEVER an avoidable circle.
        mod.ResetRun();
        mod.DispatchEventIcon(in ally, 318u, ally.EntityId, 276.3f);
        mod.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = 46051u, TargetEntityId = ally.EntityId, HasLocation = true, LocationXZ = ally.PosXZ, EndSec = 282.0f }, 276.3f);
        var vStack = vLos with { NowSec = 278.0f };
        mod.Update(in vStack);
        var sinkStack = new ProbeSink();
        mod.Emit(in vStack, sinkStack);
        Assert.Contains(46051u, sinkStack.OwnedActionIds);
        Assert.Contains(318u, sinkStack.OwnedHeadmarkerIds);
        Assert.DoesNotContain(sinkStack.Hazards, h => h.ActionId == 46051u);
        Assert.Contains(sinkStack.Goals, g => g.Kind == GoalHintKind.StackOnAlly && g.TargetEntityId == ally.EntityId);

        // 3. DirectorUpdate 0x8000000D arena transitions (Split 0x02, WestOnly 0x10, EastOnly 0x08, Reset 0x01)
        //    + Death #3 prevention: Explosion tower (46061) inward SoakDisk + 25y KB + Avalanche (46067/46068) jump across.
        mod.ResetRun();
        mod.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x02u, ObservedAtSec = 333.1f });
        Assert.Equal(ArenaShape.CustomDiff, mod.CurrentBounds.Shape);
        Assert.Equal(25f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
        Assert.Equal((byte)1, mod.CurrentBounds.CutoutCount);
        var splitCutouts = mod.CurrentBounds.Cutouts;
        Assert.True(splitCutouts[0].IsRect);
        Assert.Equal(5f, splitCutouts[0].Radius, precision: 2);
        Assert.Equal(20f, splitCutouts[0].HalfLength, precision: 2);

        var towerWestSouth = new EncounterActor { EntityId = 2001UL, DataId = 0x233Cu, PositionYalms = new Vector3(84f, 0f, 111f) };
        var towerEastSouth = new EncounterActor { EntityId = 2002UL, DataId = 0x233Cu, PositionYalms = new Vector3(116f, 0f, 111f) };
        mod.DispatchCastStarted(in towerWestSouth, new ActorCastInfo { ActionId = 46061u, HasLocation = true, LocationXZ = new Vector2(84f, 111f), EndSec = 371.1f }, 361.4f);
        mod.DispatchCastStarted(in towerEastSouth, new ActorCastInfo { ActionId = 46061u, HasLocation = true, LocationXZ = new Vector2(116f, 111f), EndSec = 371.1f }, 361.4f);
        var playerOnWest = player with { PositionYalms = new Vector3(84f, 0f, 111f) };
        var vTower = vLos with { NowSec = 365.0f, Player = playerOnWest, Arena = mod.CurrentBounds };
        mod.Update(in vTower);
        var sinkTower = new ProbeSink();
        mod.Emit(in vTower, sinkTower);
        Assert.Contains(46061u, sinkTower.OwnedActionIds);
        Assert.DoesNotContain(sinkTower.Hazards, h => h.ActionId == 46061u);
        Assert.Contains(sinkTower.Kinematics, k => k.Kind == KinematicsKind.Knockback && MathF.Abs(k.DistanceYalms - 25f) < 0.01f);
        var soak = Assert.Single(sinkTower.Goals, g => g.Kind == GoalHintKind.SoakDisk);
        Assert.Equal(84f, soak.TargetXZ.X, precision: 2);
        Assert.True(soak.TargetXZ.Y < 111f, $"Expected north-inward stand offset at south tower, got {soak.TargetXZ}.");

        // Wave-2 towers (391.8s, EndSec 401.5s) + Avalanche 46067/46068 destroys East -> player on East tower (116,111) stands on west-inward edge (114.5,111) to jump to West.
        var towerWave2East = new EncounterActor { EntityId = 2003UL, DataId = 0x233Cu, PositionYalms = new Vector3(116f, 0f, 111f) };
        var towerWave2West = new EncounterActor { EntityId = 2004UL, DataId = 0x233Cu, PositionYalms = new Vector3(84f, 0f, 89f) };
        mod.DispatchCastStarted(in towerWave2East, new ActorCastInfo { ActionId = 46061u, HasLocation = true, LocationXZ = new Vector2(116f, 111f), EndSec = 401.5f }, 391.8f);
        mod.DispatchCastStarted(in towerWave2West, new ActorCastInfo { ActionId = 46061u, HasLocation = true, LocationXZ = new Vector2(84f, 89f), EndSec = 401.5f }, 391.8f);
        mod.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 46067u, RotationRad = 1.57f, EndSec = 414.2f }, 397.0f);
        mod.DispatchCastStarted(in helper, new ActorCastInfo { ActionId = 46068u, HasLocation = true, LocationXZ = new Vector2(104.3f, 102.5f), RotationRad = -2.09f, EndSec = 414.2f }, 397.0f);
        var playerOnEast = player with { PositionYalms = new Vector3(116f, 0f, 111f) };
        var vAv = vLos with { NowSec = 398.0f, Player = playerOnEast, Arena = mod.CurrentBounds };
        mod.Update(in vAv);
        var sinkAv = new ProbeSink();
        mod.Emit(in vAv, sinkAv);
        var soakJump = Assert.Single(sinkAv.Goals, g => g.Kind == GoalHintKind.SoakDisk);
        Assert.True(soakJump.TargetXZ.X < 116f, $"Expected west-inward jump offset from doomed East tower, got {soakJump.TargetXZ}.");

        mod.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x10u, ObservedAtSec = 408.3f });
        Assert.Equal(ArenaShape.Rect, mod.CurrentBounds.Shape);
        Assert.Equal(new Vector2(85f, 100f), mod.CurrentBounds.CenterXZ);
        Assert.Equal(10f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);

        mod.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x08u, ObservedAtSec = 410.0f });
        Assert.Equal(new Vector2(115f, 100f), mod.CurrentBounds.CenterXZ);

        mod.DispatchDirectorUpdate(new DirectorUpdateEvent { UpdateId = 0x8000000Du, Param1 = 0x01u, ObservedAtSec = 427.1f });
        Assert.Equal(new Vector2(100f, 100f), mod.CurrentBounds.CenterXZ);
        Assert.Equal(20f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
    }

    [Fact]
    public void Ex75NaughtHunts_Wave2Retarget_ContinuesImmediatelyWithoutSixSecondDelay()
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

        using var loaded = LoadScript(compiler, options, cacheDir, Path.Combine(repoRoot, "data", "packs", "_official", "duties", "ex75", "scripts"));
        var mod = Assert.IsAssignableFrom<EcsEncounterModule>(loaded.Script);

        var player = new EncounterActor { EntityId = 1UL, PartySlot = 0, PositionYalms = new Vector3(98f, 0f, 100f) };
        var ally = new EncounterActor { EntityId = 2UL, PartySlot = 1, PositionYalms = new Vector3(106f, 0f, 100f) };
        var chaser = new EncounterActor { EntityId = 100UL, DataId = 0x4EB5u, PositionYalms = new Vector3(115f, 0f, 100f) };

        mod.DispatchTethered(in chaser, new ActorTetherEvent { TetherId = 404u, TargetEntityId = ally.EntityId }, 10.0f);
        mod.DispatchCastStarted(in chaser, new ActorCastInfo { ActionId = 48475u, HasLocation = true, LocationXZ = new Vector2(115f, 100f), EndSec = 15.7f }, 10.1f);
        mod.DispatchCastFinished(in chaser, new ActorCastInfo { ActionId = 48475u }, 15.8f);
        var chaserMoved = chaser with { PositionYalms = new Vector3(104f, 0f, 100f) };
        mod.DispatchEventCast(in chaserMoved, new ActorCastInfo { ActionId = 49993u, HasLocation = true, LocationXZ = new Vector2(104f, 100f) }, 24.0f);
        mod.DispatchTethered(in chaserMoved, new ActorTetherEvent { TetherId = 404u, TargetEntityId = player.EntityId }, 24.1f);

        var view = new EncounterWorldView
        {
            NowSec = 24.2f,
            Player = player,
            PlayerSlot = 0,
            Party = [player, ally],
            Actors = [player, ally, chaserMoved],
            Arena = mod.CurrentBounds,
            RunState = mod.RunState
        };
        mod.Update(in view);
        var sink = new ProbeSink();
        mod.Emit(in view, sink);

        var hazards = sink.Hazards.Where(h => h.ActionId == 49993u).ToList();
        Assert.True(hazards.Count >= 2, $"Expected current + next-step 49993 hazards on Ex75 Wave-2, got {hazards.Count}.");
        Assert.All(hazards, h => Assert.True(h.EndSec < 24.2f + 1.5f, $"Ex75 Wave-2 chaser hazard delayed unexpectedly: EndSec={h.EndSec:F2}."));

        // Verify Ex75 SilentTorrent DonutSector arcs originate at cast.LocationXZ (rim curvature origin 18y from center),
        // and MapEffect(0, 0x00080004) clears Add Phase arena expansion back to Circle(20).
        mod.ResetRun();
        var exHelper = new EncounterActor { EntityId = 501UL, DataId = 0x233Cu, PositionYalms = new Vector3(100f, 0f, 100f) };
        mod.DispatchCastStarted(in exHelper, new ActorCastInfo { ActionId = 49999u, HasLocation = true, LocationXZ = new Vector2(104.6f, 117.4f), RotationRad = -2.53f, EndSec = 64.0f }, 60.0f);
        var vArc = view with { NowSec = 60.5f, Actors = [player, ally, exHelper] };
        mod.Update(in vArc);
        var sinkArc = new ProbeSink();
        mod.Emit(in vArc, sinkArc);
        var exArc = Assert.Single(sinkArc.Hazards, h => h.ActionId == 49999u);
        Assert.Equal(HazardShape.DonutSector, exArc.Shape);
        Assert.Equal(new Vector2(104.6f, 117.4f), exArc.OriginXZ);

        mod.DispatchCastStarted(in exHelper, new ActorCastInfo { ActionId = 49369u, EndSec = 180.0f }, 173.0f);
        Assert.Equal(40f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
        mod.DispatchMapEffect(new MapEffectEvent { Index = 0, State = 0x00080004u, ObservedAtSec = 231.5f });
        Assert.Equal(20f, mod.CurrentBounds.HalfWidthOrRadius, precision: 2);
    }

    private sealed class ProbeSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<HazardSpec> FutureHazards { get; } = [];
        public List<GoalHintSpec> Goals { get; } = [];
        public List<KinematicsSpec> Kinematics { get; } = [];
        public List<LineOfSightShelterSpec> LineOfSightShelters { get; } = [];
        public List<SlotAssignmentSpec> SlotAssignments { get; } = [];
        public HashSet<uint> OwnedActionIds { get; } = [];
        public HashSet<uint> OwnedHeadmarkerIds { get; } = [];
        public HashSet<uint> OwnedTetherIds { get; } = [];
        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) => FutureHazards.Add(hazard);
        public void SubmitLineOfSightShelter(in LineOfSightShelterSpec spec) => LineOfSightShelters.Add(spec);
        public void RegisterOwnedActionId(uint actionId) => OwnedActionIds.Add(actionId);
        public void RegisterOwnedHeadmarkerId(uint headmarkerId) => OwnedHeadmarkerIds.Add(headmarkerId);
        public void RegisterOwnedTetherId(uint tetherId) => OwnedTetherIds.Add(tetherId);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) => SlotAssignments.Add(assignment);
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
