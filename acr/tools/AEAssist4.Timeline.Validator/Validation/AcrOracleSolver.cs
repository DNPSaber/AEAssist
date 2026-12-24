using System.Collections.Frozen;
using System.Diagnostics;
using System.Numerics;
using System.Text;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.BlueMage;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.RedMage;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.Viper;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using AEAssist4.Simulation;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>单步预言机操作记录（含时间、动作 ID、动作键与等待毫秒数）。</summary>
public sealed record OracleActionStep(
    long TimestampMs,
    uint ActionId,
    string ActionKey,
    SimulatedActionKind Kind,
    long WaitMs = 0);

/// <summary>模型驱动束搜索上界求解器输出的最优动作序列与真实期望贡献。</summary>
public sealed record OracleSolveResult(
    double Rpps,
    double TotalRatedPotency,
    double TotalExpectedDamage,
    double PartyBuffDamage,
    double RemainingDotExpectedDamage,
    double TotalExpectedContribution,
    double SupportWindowShare,
    int GcdCount,
    IReadOnlyList<OracleActionStep> Steps,
    long ElapsedMs);

/// <summary>预言机模拟世界构造配置（与 <c>eval-acr</c> 保持同源面板、队伍与时间轴口径）。</summary>
public sealed record OracleWorldConfig(
    JobId JobId,
    JobRole Role,
    byte Level,
    FightSchedule Schedule,
    int TargetCount,
    bool PotionEnabled,
    ulong ProcSeed = 1,
    uint? SkillSpeed = null,
    uint? SpellSpeed = null,
    long HorizonMs = 150_000,
    int BeamWidth = 96,
    IReadOnlySet<string>? PruningFlags = null);

/// <summary>
/// 第 1 层模型驱动束搜索上界求解器（Oracle）：
/// 纯 <see cref="SimulatedCombatWorld"/> 驱动（无宿主开销），使用事件驱动推进与分层状态桶保留延迟收益路径，
/// 终局按无塑形真实期望贡献选出全局上界，并支持基于前缀重放的状态摘要供真实 ACR 策略续演归因使用。
/// </summary>
public static class AcrOracleSolver
{
    private const ulong PlayerObjectId = 1;
    private const ulong DummyObjectId = 10;
    private const long SliceDurationMs = 2_500;
    private const int MaxWeavesPerGcd = 2;

    internal static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    private static readonly FrozenSet<string> ExcludedNonOffensiveKeys = FrozenSet.ToFrozenSet(
    [
        "second-wind", "bloodbath", "arms-length", "feint", "leg-sweep", "addle", "surecast",
        "mantra", "riddle-of-earth", "earths-reply", "thunderclap",
        "manaward", "aetherial-manipulation", "between-the-lines", "retrace",
        "sprint", "rampart", "reprisal", "provoke", "shirk", "rescue", "esuna",
        "head-graze", "peloton", "tactician", "troubadour", "shield-samba",
        "tempera-coat", "tempera-grassa", "smudge", "magick-barrier",
        "kardia", "soteria", "physis", "kerachole", "ixochole", "holos", "taurochole",
        "haima", "panhaima", "pneuma", "zoe", "krasis", "pepsis", "rhizomata",
        "benediction", "tetragrammaton", "asylum", "temperance", "divine-benison", "aquaveil",
        "liturgy-of-the-bell", "plenary-indulgence", "essential-dignity", "celestial-opposition",
        "celestial-intersection", "exaltation", "macrocosmos", "microcosmos", "horoscope",
        "neutral-sect", "collective-unconscious", "excogitation", "lustrate", "indomitability",
        "sacred-soil", "seraph", "whispering-dawn", "fey-illumination", "fey-blessing",
        "aetherpact", "dissolve-union", "consolation", "expedient", "protraction",
        "sentinel", "guardian", "holy-sheltron", "sheltron", "cover", "hallowed-ground",
        "intervention", "passage-of-arms", "divine-veil", "bulwark",
        "thrill-of-battle", "vengeance", "damnation", "holmgang", "bloodwhetting", "raw-intuition",
        "equilibrium", "shake-it-off", "nascent-flash",
        "shadow-wall", "shadowed-vigil", "dark-mind", "living-dead", "the-blackest-night",
        "oblation", "dark-missionary",
        "nebula", "great-nebula", "camouflage", "superbolide", "heart-of-corundum", "heart-of-stone",
        "aurora", "heart-of-light",
        "arcane-crest", "shade-shift", "tengetsu", "third-eye", "riddle-of-earth",
        "radiant-aegis", "lux-solaris", "curing-waltz", "improvisation", "shield-samba", "en-avant"
    ], StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> ExcludedNonOffensiveGcdKeys = FrozenSet.ToFrozenSet(
    [
        "vercure", "verraise", "physick", "resurrection",
        "cure", "cure-ii", "cure-iii", "medica", "medica-ii", "medica-iii", "raise",
        "benefic", "benefic-ii", "helios", "aspected-benefic", "aspected-helios", "ascend",
        "diagnosis", "prognosis", "eukrasian-diagnosis", "eukrasian-prognosis", "egeiro",
        "adloquium", "succor", "concitation",
        "angel-whisper", "pom-cure", "white-wind", "gobskin", "exuviation"
    ], StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> CombatZeroPotencyDowntimeOnlyGcds = FrozenSet.ToFrozenSet(
    [
        "form-shift", "steeled-meditation", "inspirited-meditation", "umbral-soul",
        "meditate", "anatman", "improvisation", "angel-whisper"
    ], StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenSet<string> SingleTargetDominatedAoeKeys = FrozenSet.ToFrozenSet(
    [
        "arm-of-the-destroyer", "four-point-fury", "rockbreaker",
        "fire-ii", "high-fire-ii", "blizzard-ii", "high-blizzard-ii", "freeze",
        "thunder-ii", "thunder-iv", "high-thunder-ii",
        "ladonsbite", "shadowbite", "scattergun", "bioblaster", "auto-crossbow",
        "overpower", "mythril-tempest", "total-eclipse", "prominence",
        "unleash", "stalwart-soul", "demon-slice", "demon-slaughter",
        "doom-spike", "sonic-thrust", "coerthan-torment",
        "death-blossom", "hakke-mujinsatsu", "fuga", "fuko", "mangetsu", "oka",
        "spinning-scythe", "nightmare-scythe", "steel-dancer", "blood-dancer",
        "art-of-war", "holy", "holy-iii", "gravity", "dyskrasia",
        "outburst", "tri-disaster", "scatter", "impact"
    ], StringComparer.OrdinalIgnoreCase);

    internal readonly record struct SolverOp(byte Kind, uint ActionId, long WaitMs)
    {
        public const byte OpAction = 1;
        public const byte OpWait = 2;
        public const byte OpPassWeave = 3;
    }

    private sealed class OpNode(OpNode? parent, SolverOp op)
    {
        public OpNode? Parent { get; } = parent;
        public SolverOp Op { get; } = op;
        public int WeavesThisGcd { get; init; }
        public bool WaitedThisGcd { get; init; }
        public long TimeMs { get; init; }
        public double RateScore { get; init; }
        public double TieBreakScore { get; init; }
        public double Contribution { get; init; }
        public long BucketKey { get; init; }
        public List<SolverOp> MaterializeOps()
        {
            var stack = new List<SolverOp>();
            for (var cur = this; cur is not null && cur.Op.Kind != 0; cur = cur.Parent)
                stack.Add(cur.Op);
            stack.Reverse();
            return stack;
        }
    }

    internal sealed class CachedSetup
    {
        public required OracleWorldConfig Config { get; init; }
        public required IJobDefinition JobDefinition { get; init; }
        public required SimulatedActionSpec[] Actions { get; init; }
        public required SimulatedGaugeRule[] GaugeRules { get; init; }
        public required SimulatedDamageModifier[] DamageModifiers { get; init; }
        public required SimulatedRateModifier[] RateModifiers { get; init; }
        public required SimulatedPotencyScaling[] PotencyScalings { get; init; }
        public required SimulatedLinearPotencyScaling[] LinearPotencyScalings { get; init; }
        public required SimulatedHitScaling[] HitScalings { get; init; }
        public required SimulatedActionSpec? Potion { get; init; }
        public required JobGaugePayload InitialGauge { get; init; }
        public required PartyMemberSnapshot[] Party { get; init; }
        public required SimEntity[] Entities { get; init; }
        public required bool HasScheduleTimeline { get; init; }
        public required Dictionary<uint, string> ActionKeyMap { get; init; }
        public required Dictionary<uint, SimulatedActionSpec> SpecById { get; init; }
        public required List<SimulatedActionSpec> GcdSpecs { get; init; }
        public required List<SimulatedActionSpec> OffensiveOgcdSpecs { get; init; }
        public required HashSet<uint> LongCooldownIds { get; init; }
    }

    /// <summary>返回内置职业对应的 <see cref="ActionCatalog"/>（未匹配时返回空目录）。</summary>
    public static ActionCatalog GetBuiltInCatalog(JobId jobId) => jobId switch
    {
        JobId.Astrologian => AstrologianActions.Catalog,
        JobId.Bard => ActionCatalog.Empty,
        JobId.Beastmaster => BeastmasterActions.Catalog,
        JobId.BlackMage => BlackMageActions.Catalog,
        JobId.BlueMage => BlueMageActions.Catalog,
        JobId.Dancer => DancerActions.Catalog,
        JobId.DarkKnight => DarkKnightActions.Catalog,
        JobId.Dragoon => DragoonActions.Catalog,
        JobId.Gunbreaker => GunbreakerActions.Catalog,
        JobId.Machinist => MachinistActions.Catalog,
        JobId.Monk => MonkActions.Catalog,
        JobId.Ninja => NinjaActions.Catalog,
        JobId.Paladin => PaladinActions.Catalog,
        JobId.Pictomancer => PictomancerActions.Catalog,
        JobId.Reaper => ReaperActions.Catalog,
        JobId.RedMage => RedMageActions.Catalog,
        JobId.Sage => SageActions.Catalog,
        JobId.Samurai => SamuraiActions.Catalog,
        JobId.Scholar => ScholarActions.Catalog,
        JobId.Summoner => SummonerActions.Catalog,
        JobId.Viper => ViperActions.Catalog,
        JobId.Warrior => WarriorActions.Catalog,
        JobId.WhiteMage => WhiteMageActions.Catalog,
        _ => ActionCatalog.Empty,
    };

    /// <summary>构建从实际动作/物品 ID 到标准动作键的完整映射表。</summary>
    public static Dictionary<uint, string> BuildActionKeyMap(
        JobId jobId,
        ActionCatalog? acrCatalog = null)
    {
        var map = new Dictionary<uint, string>();
        var catalog = acrCatalog is { Entries.Count: > 0 } ? acrCatalog : GetBuiltInCatalog(jobId);

        foreach (var entry in catalog.Entries)
        {
            if (entry.CanonicalId != 0)
                map.TryAdd(entry.CanonicalId, entry.Key.Value);
        }

        if (jobId == JobId.Summoner)
        {
            map.TryAdd(SummonerJobFacts.RuinIIId, "ruin-ii");
            map.TryAdd(SummonerJobFacts.RuinIIIId, "ruin-iii");
            map.TryAdd(SummonerJobFacts.TriDisasterId, "tri-disaster");
            map.TryAdd(SummonerJobFacts.NecrotizeId, "necrotize");
            map.TryAdd(SummonerJobFacts.SummonIfritId, "summon-ifrit");
            map.TryAdd(SummonerJobFacts.SummonIfritIIId, "summon-ifrit-ii");
            map.TryAdd(SummonerJobFacts.SummonTitanId, "summon-titan");
            map.TryAdd(SummonerJobFacts.SummonTitanIIId, "summon-titan-ii");
            map.TryAdd(SummonerJobFacts.SummonGarudaId, "summon-garuda");
            map.TryAdd(SummonerJobFacts.SummonGarudaIIId, "summon-garuda-ii");
        }

        if (JobCatalog.For(jobId) is { } jobDef)
        {
            var actions = jobDef.World.ActionsForLevel(100);
            foreach (var spec in actions)
            {
                if (!map.ContainsKey(spec.ActionId)
                    && spec.CanonicalId != 0
                    && map.TryGetValue(spec.CanonicalId, out var canonicalKey))
                {
                    map[spec.ActionId] = canonicalKey;
                }
            }

            // 沿 ReplacementInto 链传递可读动作键（不覆盖目录或显式映射）
            for (var pass = 0; pass < 8; pass++)
            {
                var changed = false;
                foreach (var spec in actions)
                {
                    if (spec.ReplacementInto != 0
                        && map.TryGetValue(spec.ActionId, out var sourceKey)
                        && map.TryAdd(spec.ReplacementInto, sourceKey))
                    {
                        changed = true;
                    }
                }
                if (!changed)
                    break;
            }

            foreach (var spec in actions)
            {
                if (!map.ContainsKey(spec.ActionId))
                    map[spec.ActionId] = $"id:{spec.ActionId}";
            }

            if (jobDef.World.Potion is { } potion)
                map[potion.ActionId] = "potion";
        }

        return map;
    }

    internal static CachedSetup CreateSetup(OracleWorldConfig config, ActionCatalog? acrCatalog = null)
    {
        var jobDef = JobCatalog.For(config.JobId)
            ?? throw new InvalidOperationException($"Job definition missing for {config.JobId}.");

        var actions = jobDef.World.ActionsForLevel(config.Level).ToArray();
        var party = BuildParty(config.JobId, config.Role, config.Level);
        var hasTimelineTargets = config.Schedule.Timeline.Targets.Count > 0;
        var entities = hasTimelineTargets
            ? BuildEntitiesWithoutHostiles(config.JobId, config.Level, config.Role, party)
            : [new SimEntity(BuildPlayerSnapshot(config.Level, config.Role), "SimPlayer"), .. BuildDummyHostiles(config.TargetCount), .. BuildPartyEntities(party)];

        JobGaugePayload initialGauge = default;
        if (config.JobId == JobId.Pictomancer)
        {
            initialGauge = new JobGaugePayload
            {
                Kind = JobGaugeKind.Pictomancer,
                SchemaVersion = 1,
                Pictomancer = new PictomancerGauge(
                    0,
                    0,
                    PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                    PictomancerCreatureFlags.None),
            };
        }
        else if (config.JobId != JobId.BlueMage)
        {
            initialGauge = jobDef.World.CreateGaugeModel().GetPayload();
        }

        var keyMap = BuildActionKeyMap(config.JobId, acrCatalog);
        var specById = new Dictionary<uint, SimulatedActionSpec>(actions.Length + 1);
        var gcdSpecs = new List<SimulatedActionSpec>();
        var ogcdSpecs = new List<SimulatedActionSpec>();
        var longCds = new HashSet<uint>();
        var seenGcd = new HashSet<uint>();
        var seenOgcd = new HashSet<uint>();

        foreach (var spec in actions)
        {
            specById[spec.ActionId] = spec;
            var key = keyMap.GetValueOrDefault(spec.ActionId, $"id:{spec.ActionId}");

            if (spec.Kind == SimulatedActionKind.Gcd)
            {
                if (spec.RequiresDeadPlayer || spec.RequiresDeadPartyMember || ExcludedNonOffensiveGcdKeys.Contains(key))
                    continue;
                if (seenGcd.Add(spec.ActionId))
                {
                    gcdSpecs.Add(spec);
                    if (config.JobId == JobId.Summoner && spec.RecastMs >= 30_000f && spec.UsesAdditionalGlobalCooldown)
                        longCds.Add(spec.ActionId);
                }
            }
            else if (spec.Kind == SimulatedActionKind.Ogcd)
            {
                if (!IsNonOffensiveOgcd(config, spec, key) && seenOgcd.Add(spec.ActionId))
                {
                    ogcdSpecs.Add(spec);
                    if (spec.RecastMs >= 15_000f)
                        longCds.Add(spec.ActionId);
                }
            }
        }

        var potion = jobDef.World.Potion;
        if (potion is { } pot)
            specById[pot.ActionId] = pot;

        var hasScheduleTimeline = config.Schedule.LengthMs > 0
            || config.Schedule.Segments.Count > 0
            || config.Schedule.Timeline.Targets.Count > 0;

        return new CachedSetup
        {
            Config = config,
            JobDefinition = jobDef,
            Actions = actions,
            GaugeRules = [.. jobDef.World.GaugeRules],
            DamageModifiers = [.. jobDef.World.DamageModifiers],
            RateModifiers = [.. jobDef.World.RateModifiers],
            PotencyScalings = [.. jobDef.World.PotencyScalings],
            LinearPotencyScalings = [.. jobDef.World.LinearPotencyScalings],
            HitScalings = [.. jobDef.World.HitScalings],
            Potion = potion,
            InitialGauge = initialGauge,
            Party = party,
            Entities = entities,
            HasScheduleTimeline = hasScheduleTimeline,
            ActionKeyMap = keyMap,
            SpecById = specById,
            GcdSpecs = gcdSpecs,
            OffensiveOgcdSpecs = ogcdSpecs,
            LongCooldownIds = longCds,
        };
    }

    internal static SimulatedCombatWorld ConfigureNewWorld(CachedSetup setup, bool recordDiagnostics = false)
    {
        var world = new SimulatedCombatWorld();
        ConfigureWorld(world, setup, recordDiagnostics);
        return world;
    }

    internal static void ConfigureWorld(SimulatedCombatWorld world, CachedSetup setup, bool recordDiagnostics = false)
    {
        var cfg = setup.Config;
        world.RecordDiagnostics = recordDiagnostics;
        world.DeclareProcSeed(cfg.ProcSeed);
        world.SetPlayer(SimulatedPlayer.Default with { Job = cfg.JobId, Level = cfg.Level, Role = cfg.Role });
        world.SetCombatStats(RealisticLevel100Stats);
        if (cfg.SkillSpeed is { } sks)
            world.SetSkillSpeed(sks);
        if (cfg.SpellSpeed is { } sps)
            world.SetSpellSpeed(sps);

        world.DeclareParty(SimulatedPartySpec.Default);
        world.DeclareRange(setup.Actions);
        if (setup.GaugeRules.Length > 0) world.DeclareGaugeRules(setup.GaugeRules);
        if (setup.DamageModifiers.Length > 0) world.DeclareDamageModifiers(setup.DamageModifiers);
        if (setup.RateModifiers.Length > 0) world.DeclareRateModifiers(setup.RateModifiers);
        if (setup.PotencyScalings.Length > 0) world.DeclarePotencyScalings(setup.PotencyScalings);
        if (setup.LinearPotencyScalings.Length > 0) world.DeclareLinearPotencyScalings(setup.LinearPotencyScalings);
        if (setup.HitScalings.Length > 0) world.DeclareHitScalings(setup.HitScalings);

        if (setup.Potion is { } potion)
        {
            world.Declare(potion);
            world.SetPotionItemId(potion.ActionId);
        }

        if (cfg.JobId != JobId.BlueMage)
            world.SetGauge(setup.InitialGauge);

        world.SetEncounter(world.Encounter with
        {
            InCombat = true,
            CombatElapsedMs = 0,
            CountdownRemainingMs = null,
            DutyState = DutyState.InProgress,
            IsHighEndDuty = true,
            IsLevelSynced = cfg.Level < 100,
            SyncedLevel = cfg.Level < 100 ? cfg.Level : null,
        });

        world.SetParty(setup.Party);

        if (cfg.Schedule.Timeline.Targets.Count > 0)
        {
            world.SetEntities(setup.Entities);
            world.SetSchedule(cfg.Schedule);
            if (world.CurrentTargetObjectId is { } initialTarget)
                world.SetUserTargetObservation(TargetObservationOrigin.User, initialTarget, CombatEntityCategory.Hostile);
        }
        else
        {
            world.SetEntities(setup.Entities);
            world.SetCurrentTarget(DummyObjectId);
            world.SetUserTargetObservation(TargetObservationOrigin.User, DummyObjectId, CombatEntityCategory.Hostile);
            world.SetSchedule(cfg.Schedule);
        }
    }

    /// <summary>运行分层束搜索，返回给定时域内模型的全局期望贡献上界与最优动作序列。</summary>
    public static OracleSolveResult Solve(OracleWorldConfig config, ActionCatalog? acrCatalog = null)
    {
        var sw = Stopwatch.StartNew();
        var setup = CreateSetup(config, acrCatalog);
        var horizonMs = Math.Max(1_000L, config.HorizonMs);
        var beamWidth = Math.Max(8, config.BeamWidth);
        var world = ConfigureNewWorld(setup);

        var root = new OpNode(null, default) { TimeMs = 0 };
        var beam = new List<OpNode> { root };

        var sliceEnd = SliceDurationMs;
        while (sliceEnd <= horizonMs + SliceDurationMs - 1)
        {
            var effectiveSliceEnd = Math.Min(horizonMs, sliceEnd);
            var activeQueue = new List<OpNode>(beam);
            var completedSlice = new List<OpNode>(beamWidth * 4);
            var safetyRounds = 0;

            while (activeQueue.Count > 0 && safetyRounds++ < 16)
            {
                var nextRound = new List<OpNode>();
                foreach (var node in activeQueue)
                {
                    if (node.TimeMs >= effectiveSliceEnd || node.TimeMs >= horizonMs)
                    {
                        completedSlice.Add(node);
                        continue;
                    }

                    var ops = node.MaterializeOps();
                    world = ReplayToDecisionPoint(setup, ops, horizonMs, out _);
                    if (world.MonotonicTimeMs >= horizonMs)
                    {
                        completedSlice.Add(FinishNode(world, node));
                        continue;
                    }

                    var candidates = CollectCandidates(world, setup, node, horizonMs);
                    if (candidates.Count == 0)
                    {
                        AdvanceToHorizon(world, horizonMs);
                        completedSlice.Add(FinishNode(world, node));
                        continue;
                    }

                    foreach (var cand in candidates)
                    {
                        var childOps = new List<SolverOp>(ops.Count + 1);
                        childOps.AddRange(ops);
                        childOps.Add(cand);

                        world = ReplayToDecisionPoint(setup, childOps, horizonMs, out var lastOpSucceeded);
                        if (cand.Kind == SolverOp.OpAction && !lastOpSucceeded)
                            continue;
                        var childTime = world.MonotonicTimeMs;
                        var contrib = ComputeContribution(world);
                        var denomSec = Math.Max(1.0, (childTime + world.GetRemainingGCDMs()) / 1000.0);
                        var residualVal = ComputeResidualResourceHeuristic(world, setup, childTime, horizonMs);
                        var tieBreakRate = setup.Config.JobId == JobId.BlackMage
                            ? residualVal / Math.Max(30.0, horizonMs / 1000.0)
                            : 0.0;
                        var rate = (contrib / denomSec) + tieBreakRate;
                        var weaves = cand.Kind == SolverOp.OpAction && !IsGcdAction(setup, cand.ActionId)
                            ? node.WeavesThisGcd + 1
                            : cand.Kind == SolverOp.OpPassWeave || (cand.Kind == SolverOp.OpAction && IsGcdAction(setup, cand.ActionId))
                                ? 0
                                : node.WeavesThisGcd;
                        var waited = cand.Kind == SolverOp.OpWait
                            ? true
                            : cand.Kind == SolverOp.OpAction && IsGcdAction(setup, cand.ActionId)
                                ? false
                                : node.WaitedThisGcd;

                        var child = new OpNode(node, cand)
                        {
                            WeavesThisGcd = weaves,
                            WaitedThisGcd = waited,
                            TimeMs = childTime,
                            Contribution = contrib,
                            RateScore = rate,
                            TieBreakScore = residualVal,
                            BucketKey = ComputeBucketKey(world, setup),
                        };

                        if (childTime >= effectiveSliceEnd || childTime >= horizonMs)
                            completedSlice.Add(child);
                        else
                            nextRound.Add(child);
                    }
                }

                if (nextRound.Count > beamWidth * 3)
                    nextRound = SelectStratifiedBeam(nextRound, beamWidth * 3);

                activeQueue = nextRound;
            }

            foreach (var leftover in activeQueue)
                completedSlice.Add(leftover);

            if (completedSlice.Count == 0)
                break;

            beam = SelectStratifiedBeam(completedSlice, beamWidth);
            if (effectiveSliceEnd >= horizonMs)
                break;
            sliceEnd += SliceDurationMs;
        }

        // 终局精确评估：所有幸存束推进到 horizonMs，按无塑形真实期望贡献择优
        OpNode? bestNode = null;
        var bestContrib = double.NegativeInfinity;
        List<SolverOp>? bestOps = null;
        foreach (var node in beam)
        {
            var ops = node.MaterializeOps();
            world = ConfigureNewWorld(setup);
            ApplyOps(world, setup, ops, horizonMs);
            AdvanceToHorizon(world, horizonMs);
            var contrib = ComputeContribution(world);
            if (contrib > bestContrib)
            {
                bestContrib = contrib;
                bestNode = node;
                bestOps = ops;
            }
        }

        world = ConfigureNewWorld(setup, recordDiagnostics: true);
        if (bestOps is not null)
            ApplyOps(world, setup, bestOps, horizonMs);
        AdvanceToHorizon(world, horizonMs);

        var steps = new List<OracleActionStep>(world.UseLog.Count);
        var gcdCount = 0;
        foreach (var (atMs, actionId) in world.UseLog)
        {
            var key = setup.ActionKeyMap.GetValueOrDefault(actionId, $"id:{actionId}");
            var kind = setup.SpecById.TryGetValue(actionId, out var spec) ? spec.Kind : SimulatedActionKind.Gcd;
            if (kind == SimulatedActionKind.Gcd)
                gcdCount++;
            steps.Add(new OracleActionStep(atMs, actionId, key, kind));
        }

        var activeSec = Math.Max(1.0, world.ActiveMs / 1000.0);
        var expectedContrib = ComputeContribution(world);
        var supportShare = world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0;
        sw.Stop();

        return new OracleSolveResult(
            Rpps: Math.Round(world.TotalRatedPotency / activeSec, 2),
            TotalRatedPotency: Math.Round(world.TotalRatedPotency, 1),
            TotalExpectedDamage: Math.Round(world.TotalExpectedDamage, 1),
            PartyBuffDamage: Math.Round(world.PartyBuffDamage, 1),
            RemainingDotExpectedDamage: Math.Round(world.RemainingDotExpectedDamage, 1),
            TotalExpectedContribution: Math.Round(expectedContrib, 1),
            SupportWindowShare: Math.Round(supportShare, 4),
            GcdCount: gcdCount,
            Steps: steps,
            ElapsedMs: sw.ElapsedMilliseconds);
    }

    /// <summary>重放 ACR 基准前缀至指定时刻并返回世界状态摘要，供真实 ACR 反事实续演标注使用。</summary>
    internal static string DescribeStateAt(
        CachedSetup setup,
        IReadOnlyList<(long AtMs, uint ActionId)> acrPrefix,
        long targetTimeMs)
    {
        var world = ConfigureNewWorld(setup);
        ReplayTimedPrefix(world, setup, acrPrefix, targetTimeMs);
        AdvanceToInteractiveState(world, setup, targetTimeMs + 1_000);
        return BuildStateSummary(world, setup);
    }

    internal static void ReplayTimedPrefix(
        SimulatedCombatWorld world,
        CachedSetup setup,
        IReadOnlyList<(long AtMs, uint ActionId)> prefix,
        long stopBeforeMs)
    {
        foreach (var (atMs, actionId) in prefix)
        {
            if (atMs >= stopBeforeMs)
                break;
            if (atMs > world.MonotonicTimeMs)
                AdvanceUntilSafe(world, setup, atMs);

            EnsureValidTarget(world);
            if (setup.SpecById.TryGetValue(actionId, out var spec))
            {
                var kind = spec.Kind is SimulatedActionKind.Potion or SimulatedActionKind.Item
                    ? NativeActionKind.Potion
                    : NativeActionKind.Action;
                var target = ResolveTargetForSpec(world, spec);
                world.TryUseAction(actionId, kind, target);
            }
        }

        if (stopBeforeMs > world.MonotonicTimeMs)
            AdvanceUntilSafe(world, setup, stopBeforeMs);
    }

    private static void AdvanceUntilSafe(SimulatedCombatWorld world, CachedSetup setup, long targetMs)
    {
        while (world.MonotonicTimeMs < targetMs)
        {
            var prev = world.MonotonicTimeMs;
            if (!world.AdvanceToNextStop(targetMs))
                break;
            if (!setup.HasScheduleTimeline)
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
            if (world.MonotonicTimeMs == prev)
                break;
        }

        if (world.MonotonicTimeMs < targetMs)
        {
            world.Advance(targetMs - world.MonotonicTimeMs);
            if (!setup.HasScheduleTimeline)
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
        }
    }

    private static int CountTrailingWeaves(CachedSetup setup, List<SolverOp> ops)
    {
        var weaves = 0;
        for (var i = ops.Count - 1; i >= 0; i--)
        {
            var op = ops[i];
            if (op.Kind == SolverOp.OpPassWeave || (op.Kind == SolverOp.OpAction && IsGcdAction(setup, op.ActionId)))
                break;
            if (op.Kind == SolverOp.OpAction)
                weaves++;
        }

        return weaves;
    }

    private static SimulatedCombatWorld ReplayToDecisionPoint(
        CachedSetup setup,
        List<SolverOp> ops,
        long horizonMs,
        out bool lastOpSucceeded)
    {
        var world = ConfigureNewWorld(setup);
        lastOpSucceeded = ApplyOps(world, setup, ops, horizonMs);
        AdvanceToNextDecision(world, setup, horizonMs, CountTrailingWeaves(setup, ops));
        return world;
    }

    private static bool ApplyOps(SimulatedCombatWorld world, CachedSetup setup, List<SolverOp> ops, long horizonMs)
    {
        var lastSucceeded = true;
        var weavesThisGcd = 0;
        for (var i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            AdvanceToNextDecision(world, setup, horizonMs, weavesThisGcd);
            if (world.MonotonicTimeMs >= horizonMs)
            {
                lastSucceeded = op.Kind != SolverOp.OpAction;
                break;
            }
            if (op.Kind == SolverOp.OpAction)
                weavesThisGcd = IsGcdAction(setup, op.ActionId) ? 0 : weavesThisGcd + 1;
            else if (op.Kind == SolverOp.OpPassWeave)
                weavesThisGcd = 0;

            lastSucceeded = ApplySingleOp(world, setup, op, horizonMs);
        }

        return lastSucceeded;
    }

    private static bool ApplySingleOp(SimulatedCombatWorld world, CachedSetup setup, SolverOp op, long horizonMs)
    {
        EnsureValidTarget(world);
        if (op.Kind == SolverOp.OpAction)
        {
            if (setup.SpecById.TryGetValue(op.ActionId, out var spec))
            {
                var kind = spec.Kind is SimulatedActionKind.Potion or SimulatedActionKind.Item
                    ? NativeActionKind.Potion
                    : NativeActionKind.Action;
                var target = ResolveTargetForSpec(world, spec);
                var res = world.TryUseAction(op.ActionId, kind, target);
                return res.Succeeded;
            }

            return false;
        }
        else if (op.Kind == SolverOp.OpWait && op.WaitMs > 0)
        {
            var dt = Math.Min(op.WaitMs, Math.Max(0L, horizonMs - world.MonotonicTimeMs));
            if (dt > 0)
            {
                world.Advance(dt);
                if (!setup.HasScheduleTimeline)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
            }
        }
        else if (op.Kind == SolverOp.OpPassWeave)
        {
            AdvanceUntilGcdReady(world, setup, horizonMs);
        }

        return true;
    }

    private static void AdvanceUntilGcdReady(SimulatedCombatWorld world, CachedSetup setup, long horizonMs)
    {
        var guard = 0;
        while (world.MonotonicTimeMs < horizonMs && guard++ < 64)
        {
            EnsureValidTarget(world);
            if (!world.IsPlayerActionLocked
                && world.AnimationLock <= 0f
                && world.CurrentCastingActionId() == 0
                && world.GetRemainingGCDMs() <= 0f
                && !IsTargetUntargetable(world))
            {
                break;
            }

            if (!world.AdvanceToNextStop(horizonMs))
            {
                var step = Math.Min(100L, horizonMs - world.MonotonicTimeMs);
                if (step <= 0)
                    break;
                world.Advance(step);
            }

            if (!setup.HasScheduleTimeline)
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
        }
    }

    private static void AdvanceToInteractiveState(SimulatedCombatWorld world, CachedSetup setup, long horizonMs)
    {
        var guard = 0;
        while (world.MonotonicTimeMs < horizonMs && guard++ < 64)
        {
            EnsureValidTarget(world);
            if (!world.IsPlayerActionLocked && world.AnimationLock <= 0f && world.CurrentCastingActionId() == 0)
                break;
            if (!world.AdvanceToNextStop(horizonMs))
            {
                var step = Math.Min(100L, horizonMs - world.MonotonicTimeMs);
                if (step <= 0)
                    break;
                world.Advance(step);
            }
            if (!setup.HasScheduleTimeline)
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
        }
    }

    private static void AdvanceToNextDecision(SimulatedCombatWorld world, CachedSetup setup, long horizonMs, int weavesThisGcd)
    {
        var guard = 0;
        while (world.MonotonicTimeMs < horizonMs && guard++ < 64)
        {
            EnsureValidTarget(world);
            var locked = world.IsPlayerActionLocked || world.AnimationLock > 0f || world.CurrentCastingActionId() != 0;
            var untargetable = IsTargetUntargetable(world);

            if (!locked && !untargetable)
            {
                if (world.GetRemainingGCDMs() <= 0f || weavesThisGcd < MaxWeavesPerGcd)
                    break;
            }
            else if (!locked && untargetable)
            {
                // 停手阶段如存在自身整备 GCD 则允许停驻一次
                break;
            }

            if (!world.AdvanceToNextStop(horizonMs))
            {
                var step = Math.Min(100L, horizonMs - world.MonotonicTimeMs);
                if (step <= 0)
                    break;
                world.Advance(step);
            }
            if (!setup.HasScheduleTimeline)
                world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
        }
    }

    private static void AdvanceToHorizon(SimulatedCombatWorld world, long horizonMs)
    {
        if (world.MonotonicTimeMs < horizonMs)
            world.Advance(horizonMs - world.MonotonicTimeMs);
    }

    private static List<SolverOp> CollectCandidates(
        SimulatedCombatWorld world,
        CachedSetup setup,
        OpNode node,
        long horizonMs)
    {
        var result = new List<SolverOp>(12);
        var now = world.MonotonicTimeMs;
        if (now >= horizonMs)
            return result;

        EnsureValidTarget(world);
        if (IsTargetUntargetable(world))
        {
            // 停手期间仅枚举自身整备动作（演武/斗气/灵极魂/星灵移位）或直接跳过停手窗
            if (world.GetRemainingGCDMs() <= 0f)
            {
                foreach (var spec in setup.GcdSpecs)
                {
                    if (spec.RangeYalms > 0f)
                        continue;
                    var key = setup.ActionKeyMap.GetValueOrDefault(spec.ActionId, string.Empty);
                    if (!CombatZeroPotencyDowntimeOnlyGcds.Contains(key))
                        continue;
                    if (CanExecuteActionNow(world, setup, spec.ActionId))
                        result.Add(new SolverOp(SolverOp.OpAction, spec.ActionId, 0));
                }
            }

            var skipWait = Math.Min(1_000L, horizonMs - now);
            if (world.NextEventAtMs > now && world.NextEventAtMs - now <= 5_000L)
                skipWait = Math.Min(world.NextEventAtMs - now, horizonMs - now);
            if (skipWait > 0)
                result.Add(new SolverOp(SolverOp.OpWait, 0, skipWait));
            return result;
        }

        if (world.GetRemainingGCDMs() <= 0f)
        {
            var seen = new HashSet<uint>();
            var hasDamagingGcd = false;
            var hasHighThunder = setup.Config.JobId == JobId.BlackMage && setup.Config.Level >= 92;
            var hasThunder3 = setup.Config.JobId == JobId.BlackMage && setup.Config.Level >= 45;
            var hasXenoglossy = setup.Config.JobId == JobId.BlackMage && setup.Config.Level >= 80;
            var hasDespair = setup.Config.JobId == JobId.BlackMage && setup.Config.Level >= 72;
            var hasFire4 = setup.Config.JobId == JobId.BlackMage && setup.Config.Level >= 60;
            var pruneCtx = CapturePruningContext(world, setup, now, horizonMs);

            foreach (var spec in setup.GcdSpecs)
            {
                var resolved = world.CheckActionChange(spec.ActionId);
                if (!seen.Add(resolved))
                    continue;
                if (!CanExecuteActionNow(world, setup, resolved))
                    continue;

                var key = setup.ActionKeyMap.GetValueOrDefault(resolved, string.Empty);
                if (CombatZeroPotencyDowntimeOnlyGcds.Contains(key))
                    continue;

                if (setup.Config.TargetCount == 1)
                {
                    if (SingleTargetDominatedAoeKeys.Contains(key))
                        continue;
                    if (key == "six-sided-star" && !IsNearHorizonOrDowntime(world, setup, now, horizonMs, 5_000))
                        continue;
                    if (key == "foul" && hasXenoglossy)
                        continue;
                    if (key is "thunder" or "thunder-iii" && hasHighThunder)
                        continue;
                    if (key == "thunder" && hasThunder3)
                        continue;
                    if (key == "fire" && (hasFire4 || hasDespair) && CanExecuteFire4OrDespair(world))
                        continue;
                    if (key == "blizzard" && setup.Config.Level >= 35 && CanExecuteBlizzard3Or4(world))
                        continue;
                    if (key == "scathe")
                        continue;
                }

                if (ShouldPruneGcdCandidate(in pruneCtx, key))
                    continue;

                hasDamagingGcd = true;
                result.Add(new SolverOp(SolverOp.OpAction, resolved, 0));
            }

            if (!hasDamagingGcd)
            {
                foreach (var spec in setup.GcdSpecs)
                {
                    var resolved = world.CheckActionChange(spec.ActionId);
                    if (CanExecuteActionNow(world, setup, resolved))
                        result.Add(new SolverOp(SolverOp.OpAction, resolved, 0));
                }
            }

            if (!node.WaitedThisGcd)
            {
                var waitDelta = SuggestGcdWaitMs(world, setup, horizonMs);
                if (waitDelta > 0)
                    result.Add(new SolverOp(SolverOp.OpWait, 0, waitDelta));
            }
        }
        else if (node.WeavesThisGcd < MaxWeavesPerGcd)
        {
            result.Add(new SolverOp(SolverOp.OpPassWeave, 0, 0));
            var seenOgcd = new HashSet<uint>();
            var hasSteelPeakReady = false;
            var pruneCtx = CapturePruningContext(world, setup, now, horizonMs);

            foreach (var spec in setup.OffensiveOgcdSpecs)
            {
                var resolved = world.CheckActionChange(spec.ActionId);
                if (!seenOgcd.Add(resolved))
                    continue;
                if (!CanExecuteActionNow(world, setup, resolved))
                    continue;

                var key = setup.ActionKeyMap.GetValueOrDefault(resolved, string.Empty);
                if (setup.Config.TargetCount == 1)
                {
                    if (key == "steel-peak")
                        hasSteelPeakReady = true;
                    if (key == "howling-fist" && hasSteelPeakReady)
                        continue;
                }

                if (ShouldPruneOgcdCandidate(in pruneCtx, key))
                    continue;

                result.Add(new SolverOp(SolverOp.OpAction, resolved, 0));
            }

            if (setup.Config.PotionEnabled && setup.Potion is { } potion && world.IsReady(potion.ActionId))
                result.Add(new SolverOp(SolverOp.OpAction, potion.ActionId, 0));
        }
        else
        {
            result.Add(new SolverOp(SolverOp.OpPassWeave, 0, 0));
        }

        return result;
    }

    internal readonly record struct CandidatePruningContext(
        JobId JobId,
        byte Level,
        int TargetCount,
        IReadOnlySet<string>? Flags,
        bool NearHorizon3s,
        int MnkBcCount,
        int MnkPbStacks,
        int MnkBlitzRemMs,
        bool MnkFormless,
        int BlmPoly,
        int BlmUi,
        int BlmAf,
        int BlmUh,
        int BlmAsoul,
        int BlmPdx,
        uint BlmMp,
        bool BlmFirestarter,
        bool BlmFire3Ready);

    internal static CandidatePruningContext CapturePruningContext(
        SimulatedCombatWorld world,
        CachedSetup setup,
        long nowMs,
        long horizonMs)
    {
        var flags = setup.Config.PruningFlags;
        if (flags is not { Count: > 0 })
            return new CandidatePruningContext(setup.Config.JobId, setup.Config.Level, setup.Config.TargetCount, null, false, 0, 0, 0, false, 0, 0, 0, 0, 0, 0, 0, false, false);

        var near3s = IsNearHorizonOrDowntime(world, setup, nowMs, horizonMs, 3_000L);
        if (setup.Config.JobId == JobId.Monk)
        {
            world.TryReadCustomGaugeField(1, out var bc1);
            world.TryReadCustomGaugeField(2, out var bc2);
            world.TryReadCustomGaugeField(3, out var bc3);
            world.TryReadCustomGaugeField(8, out var blitzRemMs);
            var bcCount = (bc1 > 0 ? 1 : 0) + (bc2 > 0 ? 1 : 0) + (bc3 > 0 ? 1 : 0);
            var pbStacks = HasPlayerStatusStacks(world, MonkJobFacts.PerfectBalanceStatus);
            var hasFormless = HasPlayerStatusRemaining(world, MonkJobFacts.FormlessFistStatus) > 0;
            return new CandidatePruningContext(
                JobId.Monk, setup.Config.Level, setup.Config.TargetCount, flags, near3s,
                bcCount, pbStacks, blitzRemMs, hasFormless,
                0, 0, 0, 0, 0, 0, 0, false, false);
        }

        if (setup.Config.JobId == JobId.BlackMage)
        {
            world.TryReadCustomGaugeField(0, out var poly);
            world.TryReadCustomGaugeField(1, out var ui);
            world.TryReadCustomGaugeField(2, out var af);
            world.TryReadCustomGaugeField(3, out var uh);
            world.TryReadCustomGaugeField(4, out var asoul);
            world.TryReadCustomGaugeField(5, out var pdx);
            var fs = HasPlayerStatusRemaining(world, BlackMageJobFacts.FirestarterStatus) > 0;
            var f3Ready = world.IsReady(BlackMageActions.FireIII.CanonicalId);
            return new CandidatePruningContext(
                JobId.BlackMage, setup.Config.Level, setup.Config.TargetCount, flags, near3s,
                0, 0, 0, false,
                poly, ui, af, uh, asoul, pdx, world.Player.CurrentMp, fs, f3Ready);
        }

        return new CandidatePruningContext(setup.Config.JobId, setup.Config.Level, setup.Config.TargetCount, flags, near3s, 0, 0, 0, false, 0, 0, 0, 0, 0, 0, 0, false, false);
    }

    internal static bool ShouldPruneGcdCandidate(in CandidatePruningContext ctx, string key)
    {
        if (ctx.Flags is not { Count: > 0 })
            return false;

        if (ctx.JobId == JobId.Monk)
        {
            if (ctx.Flags.Contains("forbid-celestial-revolution")
                && string.Equals(key, "celestial-revolution", StringComparison.Ordinal))
            {
                return true;
            }

            if (ctx.Flags.Contains("no-break-3-chakra-blitz")
                && ctx.MnkBcCount >= MonkJobFacts.BeastChakraCount
                && key is not ("phantom-rush" or "tornado-kick" or "elixir-burst" or "elixir-field" or "rising-phoenix" or "flint-strike" or "celestial-revolution"))
            {
                return true;
            }

            if (ctx.Flags.Contains("no-early-sss")
                && string.Equals(key, "six-sided-star", StringComparison.Ordinal)
                && !ctx.NearHorizon3s)
            {
                return true;
            }

            return false;
        }

        if (ctx.JobId == JobId.BlackMage)
        {
            if (ctx.Flags.Contains("no-st-flare-above-mp")
                && ctx.TargetCount == 1
                && string.Equals(key, "flare", StringComparison.Ordinal))
            {
                if (ctx.BlmAsoul < 3
                    || ctx.BlmAsoul >= BlackMageJobFacts.AstralSoulCap
                    || CanAffordFireIvStacks(ctx.BlmMp, ctx.BlmUh, BlackMageJobFacts.AstralSoulCap - ctx.BlmAsoul))
                {
                    return true;
                }
            }

            if (ctx.Flags.Contains("no-premature-b3")
                && ctx.BlmAf > 0
                && key is "blizzard-iii" or "blizzard")
            {
                var nextF4Cost = ctx.BlmUh > 0 ? BlackMageJobFacts.FireIVMpCost : BlackMageJobFacts.FireIVMpCost * 2;
                var hasFireAhead = (ctx.Level >= BlackMageJobFacts.FlareStarLevel && ctx.BlmAsoul >= BlackMageJobFacts.AstralSoulCap)
                    || (ctx.Level >= BlackMageJobFacts.FireIVLevel && ctx.BlmMp >= nextF4Cost)
                    || (ctx.Level >= BlackMageJobFacts.DespairLevel && ctx.BlmMp >= BlackMageJobFacts.DespairMinMp)
                    || (ctx.Level >= BlackMageJobFacts.ParadoxLevel && ctx.BlmPdx > 0 && ctx.BlmMp >= BlackMageJobFacts.ParadoxAfMpCost);
                if (hasFireAhead)
                    return true;
            }

            if (ctx.Flags.Contains("no-af1-f4-skip-f3")
                && ctx.BlmAf is > 0 and < 3
                && string.Equals(key, "fire-iv", StringComparison.Ordinal)
                && (ctx.BlmFirestarter || ctx.BlmFire3Ready))
            {
                return true;
            }

            if (ctx.Flags.Contains("no-waste-flare-star")
                && ctx.Level >= BlackMageJobFacts.FlareStarLevel
                && ctx.BlmAf > 0
                && ctx.BlmAsoul >= BlackMageJobFacts.AstralSoulCap
                && key is "fire-iv" or "flare" or "blizzard-iii")
            {
                return true;
            }
        }

        return false;
    }

    internal static bool ShouldPruneOgcdCandidate(in CandidatePruningContext ctx, string key)
    {
        if (ctx.Flags is not { Count: > 0 })
            return false;

        if (ctx.JobId == JobId.Monk)
        {
            if (string.Equals(key, "perfect-balance", StringComparison.Ordinal))
            {
                if (ctx.Flags.Contains("no-pb-during-formless") && ctx.MnkFormless)
                    return true;
                if (ctx.Flags.Contains("no-overcap-pb-waste")
                    && (ctx.MnkPbStacks > 0 || ctx.MnkBcCount >= MonkJobFacts.BeastChakraCount || ctx.MnkBlitzRemMs > 0))
                    return true;
            }
            return false;
        }

        if (ctx.JobId == JobId.BlackMage)
        {
            if (ctx.Flags.Contains("no-ui1-transpose")
                && string.Equals(key, "transpose", StringComparison.Ordinal)
                && ctx.BlmUi > 0
                && (ctx.BlmUi < BlackMageJobFacts.ElementStackCap
                    || (ctx.Level >= BlackMageJobFacts.BlizzardIVLevel && ctx.BlmUh < BlackMageJobFacts.UmbralHeartCap)
                    || ctx.BlmMp < 9_000u))
            {
                return true;
            }

            if (ctx.Flags.Contains("no-overcap-polyglot")
                && string.Equals(key, "amplifier", StringComparison.Ordinal)
                && ctx.BlmPoly >= BlackMageJobFacts.MaxPolyglotForLevel(ctx.Level))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CanAffordFireIvStacks(uint mp, int uh, int stacksNeeded)
    {
        if (stacksNeeded <= 0)
            return true;
        var heartCasts = Math.Min(uh, stacksNeeded);
        var noHeartCasts = stacksNeeded - heartCasts;
        return mp >= (uint)(heartCasts * BlackMageJobFacts.FireIVMpCost + noHeartCasts * BlackMageJobFacts.FireIVMpCost * 2);
    }

    private static long HasPlayerStatusRemaining(SimulatedCombatWorld world, uint statusId)
    {
        Span<StatusSnapshot> statuses = stackalloc StatusSnapshot[64];
        if (!world.TryCopyStatuses(statuses, out var count))
            return 0L;
        for (var i = 0; i < count; i++)
        {
            if (statuses[i].TargetObjectId == PlayerObjectId && statuses[i].StatusId == statusId && statuses[i].RemainingMs is > 0 and var remMs)
                return remMs;
        }
        return 0L;
    }

    private static int HasPlayerStatusStacks(SimulatedCombatWorld world, uint statusId)
    {
        Span<StatusSnapshot> statuses = stackalloc StatusSnapshot[64];
        if (!world.TryCopyStatuses(statuses, out var count))
            return 0;
        for (var i = 0; i < count; i++)
        {
            if (statuses[i].TargetObjectId == PlayerObjectId && statuses[i].StatusId == statusId && statuses[i].RemainingMs is null or > 0)
                return statuses[i].Stacks ?? 1;
        }
        return 0;
    }

    private static long SuggestGcdWaitMs(SimulatedCombatWorld world, CachedSetup setup, long horizonMs)
    {
        var remainingHorizon = horizonMs - world.MonotonicTimeMs;
        if (remainingHorizon <= 200)
            return 0;

        long bestWait = 0;
        foreach (var spec in setup.OffensiveOgcdSpecs)
        {
            if (spec.RecastMs < 15_000f)
                continue;
            var cd = world.GetCooldownMs(spec.ActionId);
            if (cd is > 0f and <= 1_200f)
            {
                var ms = (long)MathF.Ceiling(cd);
                if (bestWait == 0 || ms < bestWait)
                    bestWait = ms;
            }
        }

        if (bestWait == 0 && setup.Config.JobId == JobId.BlackMage)
        {
            if (world.TryReadCustomGaugeField(1, out var ui) && ui > 0 && world.Player.CurrentMp < 9_000)
                bestWait = 300;
        }

        return bestWait > 0 ? Math.Min(bestWait, remainingHorizon) : 0;
    }

    private static bool CanExecuteFire4OrDespair(SimulatedCombatWorld world) =>
        world.IsReady(3577) || world.IsReady(16505);

    private static bool CanExecuteBlizzard3Or4(SimulatedCombatWorld world) =>
        world.IsReady(154) || world.IsReady(3576);

    private static bool CanExecuteActionNow(SimulatedCombatWorld world, CachedSetup setup, uint actionId)
    {
        if (!world.IsReady(actionId))
            return false;
        if (!setup.SpecById.TryGetValue(actionId, out var spec))
            return false;
        if (spec.RangeYalms <= 0f)
            return true;
        var target = ResolveTargetForSpec(world, spec);
        return world.CheckActionRange(actionId, target) == ActionRangeCheck.Ok;
    }

    private static ResolvedActionTarget ResolveTargetForSpec(SimulatedCombatWorld world, in SimulatedActionSpec spec)
    {
        if (spec.RangeYalms <= 0f)
            return ResolvedActionTarget.ForObjectId(PlayerObjectId);
        return ResolvedActionTarget.ForObjectId(world.CurrentTargetObjectId ?? DummyObjectId);
    }

    private static void EnsureValidTarget(SimulatedCombatWorld world)
    {
        if (world.CurrentTargetObjectId is { } tid
            && world.TryGetEntity(tid, out var ent)
            && ent.Snapshot.IsDead != true
            && ent.Snapshot.IsTargetable == true)
        {
            return;
        }

        foreach (ref readonly var candidate in world.Entities)
        {
            var snap = candidate.Snapshot;
            if (snap.Category == CombatEntityCategory.Hostile && snap.IsDead != true && snap.IsTargetable == true)
            {
                world.SetCurrentTarget(snap.ObjectId);
                world.SetUserTargetObservation(TargetObservationOrigin.User, snap.ObjectId, CombatEntityCategory.Hostile);
                return;
            }
        }
    }

    private static bool IsTargetUntargetable(SimulatedCombatWorld world)
    {
        if (world.CurrentWindow.HasFlag(FightWindow.Untargetable))
            return true;
        if (world.CurrentTargetObjectId is { } tid && world.TryGetEntity(tid, out var ent))
            return ent.Snapshot.IsTargetable != true;
        return true;
    }

    private static bool IsGcdAction(CachedSetup setup, uint actionId) =>
        setup.SpecById.TryGetValue(actionId, out var spec) && spec.Kind == SimulatedActionKind.Gcd;

    private static bool IsNonOffensiveOgcd(OracleWorldConfig config, in SimulatedActionSpec spec, string key)
    {
        if (ExcludedNonOffensiveKeys.Contains(key))
            return true;
        if (key == "true-north")
            return true;
        if (key == "lucid-dreaming" && config.JobId == JobId.BlackMage && config.Level >= 35)
            return true;
        if (spec.Kind == SimulatedActionKind.Ogcd && config.TargetCount == 1 && key == "howling-fist" && config.Level >= 15)
            return false;
        return false;
    }

    private static double ComputeContribution(SimulatedCombatWorld world) =>
        world.TotalExpectedDamage + world.PartyBuffDamage + world.RemainingDotExpectedDamage;

    // 仅在中间切片束剪枝（RateScore）阶段加入极小有界残余资源启发式以打破同分僵局；终局 horizonMs 仍严格按无塑形真实期望贡献择优。
    private static double ComputeResidualResourceHeuristic(
        SimulatedCombatWorld world,
        CachedSetup setup,
        long childTimeMs,
        long horizonMs)
    {
        if (childTimeMs >= horizonMs)
            return 0.0;

        var remainingMs = horizonMs - childTimeMs;
        var fade = Math.Min(1.0, remainingMs / 15_000.0);
        if (fade <= 0.0)
            return 0.0;
        double bonus = 0.0;

        if (setup.Config.JobId == JobId.BlackMage)
        {
            world.TryReadCustomGaugeField(0, out var poly);
            world.TryReadCustomGaugeField(4, out var asoul);
            bonus += Math.Clamp(asoul, 0, BlackMageJobFacts.AstralSoulCap) * 100.0;
            bonus += Math.Clamp(poly, 0, BlackMageJobFacts.MaxPolyglotForLevel(setup.Config.Level)) * 200.0;
            if (HasPlayerStatusRemaining(world, BlackMageJobFacts.FirestarterStatus) > 0)
                bonus += 150.0;
        }
        else if (setup.Config.JobId == JobId.Monk)
        {
            world.TryReadCustomGaugeField(1, out var bc1);
            world.TryReadCustomGaugeField(2, out var bc2);
            world.TryReadCustomGaugeField(3, out var bc3);
            var bcCount = (bc1 > 0 ? 1 : 0) + (bc2 > 0 ? 1 : 0) + (bc3 > 0 ? 1 : 0);
            bonus += bcCount * 120.0;
            if (HasPlayerStatusRemaining(world, MonkJobFacts.FiresRuminationStatus) > 0)
                bonus += 150.0;
            if (HasPlayerStatusRemaining(world, MonkJobFacts.WindsRuminationStatus) > 0)
                bonus += 150.0;
            var pbStacks = HasPlayerStatusStacks(world, MonkJobFacts.PerfectBalanceStatus);
            var pbCharges = setup.Config.Level >= MonkJobFacts.PerfectBalanceLevel
                ? world.CurrentCharges(MonkJobFacts.PerfectBalanceId)
                : 0;
            bonus += pbCharges * 360.0 + pbStacks * 120.0;
        }

        return Math.Min(1_200.0, bonus) * fade;
    }

    private static OpNode FinishNode(SimulatedCombatWorld world, OpNode node)
    {
        var contrib = ComputeContribution(world);
        var denomSec = Math.Max(1.0, (world.MonotonicTimeMs + world.GetRemainingGCDMs()) / 1000.0);
        var rate = contrib / denomSec;
        return new OpNode(node.Parent, node.Op)
        {
            WeavesThisGcd = node.WeavesThisGcd,
            WaitedThisGcd = node.WaitedThisGcd,
            TimeMs = world.MonotonicTimeMs,
            Contribution = contrib,
            RateScore = rate,
            BucketKey = node.BucketKey,
        };
    }

    private static bool IsNearHorizonOrDowntime(
        SimulatedCombatWorld world,
        CachedSetup setup,
        long nowMs,
        long horizonMs,
        long windowMs)
    {
        if (horizonMs - nowMs <= windowMs)
            return true;
        foreach (var seg in setup.Config.Schedule.Segments)
        {
            if ((seg.Window & FightWindow.Untargetable) != 0 && seg.StartMs >= nowMs && seg.StartMs - nowMs <= windowMs)
                return true;
        }

        return false;
    }

    private static long ComputeBucketKey(SimulatedCombatWorld world, CachedSetup setup)
    {
        var hc = new HashCode();
        if (setup.Config.JobId == JobId.Monk)
        {
            world.TryReadCustomGaugeField(0, out var chakra);
            world.TryReadCustomGaugeField(1, out var bc1);
            world.TryReadCustomGaugeField(2, out var bc2);
            world.TryReadCustomGaugeField(3, out var bc3);
            world.TryReadCustomGaugeField(4, out var nadi);
            world.TryReadCustomGaugeField(5, out var opo);
            world.TryReadCustomGaugeField(6, out var rap);
            world.TryReadCustomGaugeField(7, out var coe);

            var bcCount = (bc1 > 0 ? 1 : 0) + (bc2 > 0 ? 1 : 0) + (bc3 > 0 ? 1 : 0);
            var bcPattern = bcCount < 3 ? bcCount : (bc1 == bc2 && bc2 == bc3 ? 3 : (bc1 != bc2 && bc2 != bc3 && bc1 != bc3 ? 4 : 5));
            hc.Add(chakra >= 5 ? 1 : 0);
            hc.Add(bcPattern);
            hc.Add(nadi & 0x3);
            hc.Add((opo > 0 ? 1 : 0) | (rap > 0 ? 2 : 0) | (coe > 0 ? 4 : 0));
        }
        else if (setup.Config.JobId == JobId.BlackMage)
        {
            world.TryReadCustomGaugeField(0, out var poly);
            world.TryReadCustomGaugeField(1, out var ui);
            world.TryReadCustomGaugeField(2, out var af);
            world.TryReadCustomGaugeField(3, out var uh);
            world.TryReadCustomGaugeField(4, out var asoul);
            world.TryReadCustomGaugeField(5, out var pdx);

            hc.Add(poly > 0 ? (poly >= 2 ? 2 : 1) : 0);
            hc.Add(af > 0 ? 1 : (ui > 0 ? 2 : 0));
            hc.Add(uh > 0 ? 1 : 0);
            hc.Add(asoul >= 6 ? 2 : (asoul >= 3 ? 1 : 0));
            hc.Add(pdx > 0 ? 1 : 0);
            hc.Add(world.Player.CurrentMp >= 4_000 ? 2 : (world.Player.CurrentMp >= 800 ? 1 : 0));
        }
        else if (setup.Config.JobId == JobId.Summoner)
        {
            var hasCarbuncle = world.TryReadGaugeField(SimulatedGaugeFieldId.SummonerReturnSummon, out var pet) && pet != 0;
            world.TryReadCustomGaugeField(0, out var attunement);
            world.TryReadCustomGaugeField(1, out var attunementType);
            world.TryReadCustomGaugeField(2, out var aetherflow);
            world.TryReadCustomGaugeField(3, out var summonRemainingMs);
            world.TryReadCustomGaugeField(4, out var readyMask);

            hc.Add(hasCarbuncle ? 1 : 0);
            hc.Add(summonRemainingMs > 0 ? 1 : 0);
            hc.Add(attunementType);
            hc.Add(attunement > 0 ? 1 : 0);
            hc.Add(aetherflow > 0 ? 1 : 0);
            hc.Add(readyMask);
        }
        else if (setup.Config.JobId == JobId.RedMage)
        {
            world.TryReadCustomGaugeField(0, out var whiteMana);
            world.TryReadCustomGaugeField(1, out var blackMana);
            world.TryReadCustomGaugeField(2, out var manaStacks);

            hc.Add(whiteMana / 25);
            hc.Add(blackMana / 25);
            hc.Add(manaStacks);
        }
        else
        {
            var gaugeSlots = setup.JobDefinition.World.CustomGaugeFields;
            for (var i = 0; i < gaugeSlots.Count; i++)
            {
                if (world.TryReadCustomGaugeField(gaugeSlots[i].Slot, out var val))
                {
                    var max = Math.Max(1, gaugeSlots[i].MaxValue);
                    hc.Add(val <= 0 ? 0 : (val >= max / 2 ? 2 : 1));
                }
            }
        }

        Span<StatusSnapshot> statuses = stackalloc StatusSnapshot[64];
        if (world.TryCopyStatuses(statuses, out var count))
        {
            ulong statusMask = 0;
            for (var i = 0; i < count; i++)
            {
                if (statuses[i].TargetObjectId == PlayerObjectId && IsStrategicBuffStatus(statuses[i].StatusId))
                    statusMask ^= MixStatusBit(statuses[i].StatusId);
            }
            hc.Add(statusMask);
        }

        ulong cdMask = 0;
        var bit = 0;
        foreach (var cdId in setup.LongCooldownIds)
        {
            if (setup.SpecById.TryGetValue(cdId, out var spec) && spec.RecastMs >= 30_000f)
            {
                if (world.CurrentCharges(cdId) > 0)
                    cdMask |= 1UL << (bit & 63);
                bit++;
            }
        }
        if (setup.Config.PotionEnabled && setup.Potion is { } pot && world.IsReady(pot.ActionId))
            cdMask |= 1UL << 63;
        hc.Add(cdMask);

        return hc.ToHashCode();
    }

    private static bool IsStrategicBuffStatus(uint statusId) => statusId is
        SimulatedPotions.MedicatedStatusId
        or MonkJobFacts.PerfectBalanceStatus
        or MonkJobFacts.RiddleOfFireStatus
        or MonkJobFacts.BrotherhoodStatus
        or MonkJobFacts.MeditativeBrotherhoodStatus
        or MonkJobFacts.RiddleOfWindStatus
        or MonkJobFacts.FormlessFistStatus
        or MonkJobFacts.WindsRuminationStatus
        or MonkJobFacts.FiresRuminationStatus
        or BlackMageJobFacts.LeyLinesStatus
        or BlackMageJobFacts.CircleOfPowerStatus
        or BlackMageJobFacts.TriplecastStatus
        or BlackMageJobFacts.SwiftcastStatus
        or BlackMageJobFacts.FirestarterStatus
        or BlackMageJobFacts.ThunderheadStatus
        or SummonerJobFacts.SearingLightStatus
        or SummonerJobFacts.FurtherRuinStatus
        or SummonerJobFacts.IfritsFavorStatus
        or SummonerJobFacts.TitansFavorStatus
        or SummonerJobFacts.GarudasFavorStatus
        or SummonerJobFacts.SearingFlashReadyStatus
        or SummonerJobFacts.CrimsonStrikeReadyStatus
        or RedMageJobFacts.DualcastStatus
        or RedMageJobFacts.MagickedSwordplayStatus
        or RedMageJobFacts.AccelerationStatus
        or RedMageJobFacts.EmboldenSelfStatus
        or RedMageJobFacts.ManaficationStatus
        or RedMageJobFacts.VerfireReadyStatus
        or RedMageJobFacts.VerstoneReadyStatus
        or RedMageJobFacts.GrandImpactReadyStatus
        or RedMageJobFacts.PrefulgenceReadyStatus
        or RedMageJobFacts.ThornedFlourishStatus;

    private static ulong MixStatusBit(uint statusId)
    {
        var h = (statusId * 2654435761U) ^ (statusId >> 7);
        return 1UL << (int)(h & 63);
    }

    private static List<OpNode> SelectStratifiedBeam(List<OpNode> candidates, int beamWidth)
    {
        var buckets = new Dictionary<long, List<OpNode>>();
        foreach (var node in candidates)
        {
            if (!buckets.TryGetValue(node.BucketKey, out var list))
            {
                list = new List<OpNode>(4);
                buckets[node.BucketKey] = list;
            }
            list.Add(node);
        }

        var orderedBuckets = new List<List<OpNode>>(buckets.Count);
        foreach (var list in buckets.Values)
        {
            list.Sort(static (a, b) =>
            {
                var cmp = b.RateScore.CompareTo(a.RateScore);
                return cmp != 0 ? cmp : b.TieBreakScore.CompareTo(a.TieBreakScore);
            });
            orderedBuckets.Add(list);
        }
        orderedBuckets.Sort(static (a, b) => b[0].RateScore.CompareTo(a[0].RateScore));

        var selected = new List<OpNode>(Math.Min(beamWidth, candidates.Count));
        var rank = 0;
        while (selected.Count < beamWidth)
        {
            var added = false;
            foreach (var bucket in orderedBuckets)
            {
                if (rank < bucket.Count)
                {
                    selected.Add(bucket[rank]);
                    added = true;
                    if (selected.Count >= beamWidth)
                        break;
                }
            }
            if (!added)
                break;
            rank++;
        }

        return selected;
    }

    internal static string BuildStateSummary(SimulatedCombatWorld world, CachedSetup setup)
    {
        var sb = new StringBuilder();
        sb.Append("MP=").Append(world.Player.CurrentMp);
        var fields = setup.JobDefinition.World.CustomGaugeFields;
        if (fields.Count > 0)
        {
            sb.Append(" Gauge={");
            var first = true;
            for (var i = 0; i < fields.Count; i++)
            {
                if (!world.TryReadCustomGaugeField(fields[i].Slot, out var v))
                    continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(fields[i].Name).Append('=').Append(v);
            }
            sb.Append('}');
        }

        Span<StatusSnapshot> statuses = stackalloc StatusSnapshot[64];
        if (world.TryCopyStatuses(statuses, out var count) && count > 0)
        {
            sb.Append(" Statuses=[");
            var first = true;
            for (var i = 0; i < count; i++)
            {
                if (statuses[i].TargetObjectId != PlayerObjectId)
                    continue;
                if (!first) sb.Append(',');
                first = false;
                sb.Append(statuses[i].StatusId);
                if (statuses[i].Stacks is { } stacks && stacks > 1)
                    sb.Append('x').Append(stacks);
            }
            sb.Append(']');
        }

        var cdList = new List<string>();
        foreach (var cdId in setup.LongCooldownIds)
        {
            var key = setup.ActionKeyMap.GetValueOrDefault(cdId, cdId.ToString());
            var charges = world.CurrentCharges(cdId);
            var cdMs = world.GetCooldownMs(cdId);
            if (charges > 0)
                cdList.Add($"{key}:ready({charges})");
            else if (cdMs < 120_000f)
                cdList.Add($"{key}:{cdMs / 1000f:F1}s");
        }
        if (cdList.Count > 0)
            sb.Append(" CDs=[").Append(string.Join(',', cdList)).Append(']');

        return sb.ToString();
    }

    internal static EntitySnapshot BuildPlayerSnapshot(byte level, JobRole role) =>
        new(
            PlayerObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
            false, false, null, null, true, false, false, false,
            100, 100, 10_000, 10_000, null)
        {
            Role = role,
            IsPlayerCharacter = true,
        };

    internal static PartyMemberSnapshot[] BuildParty(JobId playerJob, JobRole playerRole, byte level = 100)
    {
        var slot2Job = playerJob == JobId.Bard ? JobId.Dancer : JobId.Bard;
        var slot2Role = JobRole.RangedDps;
        var tankJob = playerJob == JobId.Warrior ? JobId.Warrior : JobId.Paladin;
        var healerJob = playerJob == JobId.WhiteMage ? JobId.Scholar : JobId.WhiteMage;
        var fourthJob = JobId.Dragoon;

        var list = new List<PartyMemberSnapshot>(4)
        {
            new(1, PlayerObjectId, playerJob, level, 100_000, 100_000, 10_000, 10_000, false) { Role = playerRole },
        };

        var slot = (byte)2;
        ulong nextId = 1002;
        if (playerRole != JobRole.Tank)
            list.Add(new(slot++, nextId++, tankJob, level, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank });
        if (playerRole != JobRole.Healer)
            list.Add(new(slot++, nextId++, healerJob, level, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer });
        if (playerJob != JobId.Bard)
            list.Add(new(slot++, nextId++, slot2Job, level, 100_000, 100_000, 10_000, 10_000, false) { Role = slot2Role });
        list.Add(new(slot, nextId, fourthJob, level, 105_000, 105_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps });

        return [.. list];
    }

    internal static SimEntity[] BuildPartyEntities(PartyMemberSnapshot[] party)
    {
        var list = new List<SimEntity>(party.Length);
        foreach (var member in party)
        {
            if (member.ObjectId == PlayerObjectId)
                continue;
            list.Add(new SimEntity(
                new EntitySnapshot(
                    member.ObjectId, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                    null, null, null, null, true, false, false, true,
                    member.CurrentHp, member.MaxHp, member.CurrentMp, member.MaxMp, null)
                {
                    Role = member.Role,
                    IsPlayerCharacter = true,
                },
                $"Party{member.Slot}"));
        }

        return [.. list];
    }

    internal static SimEntity[] BuildEntitiesWithoutHostiles(JobId jobId, byte level, JobRole role, PartyMemberSnapshot[] party) =>
        [new SimEntity(BuildPlayerSnapshot(level, role), "SimPlayer"), .. BuildPartyEntities(party)];

    internal static SimEntity[] BuildDummyHostiles(int targetCount)
    {
        var list = new SimEntity[targetCount];
        for (var i = 0; i < targetCount; i++)
        {
            var id = DummyObjectId + (ulong)i;
            var pos = new Vector3(i % 2, 0, 3f + i * 0.2f);
            list[i] = new SimEntity(
                new EntitySnapshot(
                    id, (uint)id, CombatEntityCategory.Hostile, pos, 0.5f, 0f,
                    false, false, null, null, true, true, false, true,
                    10_000_000, 10_000_000, 0, 0, PlayerObjectId, IsDummy: true),
                i == 0 ? "Training Dummy" : $"Dummy{i + 1}");
        }

        return list;
    }
}
