using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.WhiteMage;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>独立基础职业包：元数据、产物洁净、UI 非空、30 级动作目录与关键职业多帧循环回归。</summary>
public sealed class BaseClassAcrTests
{
    public static TheoryData<JobId, string, string> BaseRotations => new()
    {
        { JobId.Gladiator, "ai.gla", "Gladiator" },
        { JobId.Pugilist, "ai.pgl", "Pugilist" },
        { JobId.Marauder, "ai.mrd", "Marauder" },
        { JobId.Lancer, "ai.lnc", "Lancer" },
        { JobId.Archer, "ai.arc", "Archer" },
        { JobId.Conjurer, "ai.cnj", "Conjurer" },
        { JobId.Thaumaturge, "ai.thm", "Thaumaturge" },
        { JobId.Arcanist, "ai.acn", "Arcanist" },
        { JobId.Rogue, "ai.rog", "Rogue" },
    };

    [Fact]
    public void PackageRegistersAllBaseRotationsInOnePackage()
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            Assert.Equal(new PackageId("AEAssist.ACR.BaseClassAI"), package.PackageId);
            Assert.Equal(9, package.GetRotations().Count);
            Assert.All(package.GetRotations(), rotation =>
            {
                Assert.Equal(1, rotation.MinLevel);
                Assert.Equal(30, rotation.MaxLevel);
                Assert.Single(rotation.SupportedJobs);
            });
        }
        finally
        {
            context.Unload();
        }
    }

    [Theory]
    [MemberData(nameof(BaseRotations))]
    public void BaseClassRotationProducesGcdAtLevel30WithoutGaugeAndHasCleanUi(
        JobId job, string rotationId, string displayName)
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            var info = Assert.Single(package.GetRotations(), rotation => rotation.RotationId == new RotationId(rotationId));
            Assert.Equal(displayName, info.Name);
            Assert.Contains(job, info.SupportedJobs);
            Assert.Equal(1, info.MinLevel);
            Assert.Equal(30, info.MaxLevel);

            var frozen = package.CreateRotation(info.RotationId).Freeze();
            try
            {
                Assert.NotEmpty(frozen.ActionCatalog.Entries);
                Assert.NotNull(frozen.AoeTargeting);
                Assert.NotNull(frozen.Mitigation);
                Assert.Empty(frozen.Facts);
                Assert.Empty(frozen.StandalonePanels);
                Assert.NotNull(frozen.Ui);
                Assert.NotEmpty(frozen.Ui.Changelog);
                Assert.NotEmpty(frozen.Ui.Panes);
                Assert.All(frozen.Ui.Panes, pane => Assert.NotEmpty(pane.ItemKeys));
                Assert.NotEmpty(frozen.Ui.Hotkeys);
                foreach (var hotkey in frozen.Ui.Hotkeys)
                {
                    Assert.Contains(frozen.ActionCatalog.Entries, entry => entry.CanonicalId == hotkey.IconActionId);
                }

                var duringImmunity = RunSingleAction(frozen, job, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true, invincible: true);
                if (duringImmunity is { } upkeep)
                {
                    var entry = Assert.Single(frozen.ActionCatalog.Entries, entry => entry.Key == upkeep);
                    Assert.Equal(ActionTargetCompatibility.Self, entry.TargetCompatibility);
                    Assert.False(entry.HasAreaDamage);
                }

                var action = RunSingleAction(frozen, job, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true);
                Assert.NotNull(action);
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    [Theory]
    [MemberData(nameof(BaseRotations))]
    public void BaseClassActionCatalogContainsOnlyLevel30OrLowerActionsAndPotions(
        JobId job, string rotationId, string displayName)
    {
        _ = displayName;
        var mappedJob = JobBaseClassFacts.Resolve(job);
        var definition = JobCatalog.For(mappedJob);
        Assert.NotNull(definition);

        var allowed = new HashSet<uint>();
        foreach (var action in definition.World.ActionsForLevel(30))
        {
            if (action.Level > 30)
                continue;
            allowed.Add(action.ActionId);
            if (action.CanonicalId != 0)
                allowed.Add(action.CanonicalId);
            if (action.ReplacementInto != 0 && action.ReplacementMinLevel <= 30)
                allowed.Add(action.ReplacementInto);
        }

        var (context, package) = LoadBaseClassPackage();
        try
        {
            var frozen = package.CreateRotation(new RotationId(rotationId)).Freeze();
            try
            {
                Assert.NotEmpty(frozen.ActionCatalog.Entries);
                foreach (var entry in frozen.ActionCatalog.Entries)
                {
                    Assert.True(
                        entry.Kind == ActionKind.Potion || allowed.Contains(entry.CanonicalId),
                        $"{job} catalog entry '{entry.Key.Value}' ({entry.CanonicalId}) should not be present at level 30.");
                }

                if (job == JobId.Gladiator)
                {
                    Assert.Contains(
                        frozen.ActionCatalog.Entries,
                        entry => entry.CanonicalId == PaladinActions.RageOfHalone.CanonicalId);
                }
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ArcanistMultiFrameFollowsCarbuncleAetherchargePrimalAndAetherflow()
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            var frozen = package.CreateRotation(new RotationId("ai.acn")).Freeze();
            try
            {
                // 无量谱兜底环境：不重复召唤宝石兽，直接打出进攻/蓄能技能。
                var noGaugeAction = RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true);
                Assert.NotNull(noGaugeAction);
                Assert.NotEqual(SummonerActions.SummonCarbuncle.Key, noGaugeAction);

                // 1. 真实量谱缺少宝石兽 → 先召唤宝石兽。
                var noPet = SummonerGaugePayload(hasPet: false);
                Assert.Equal(
                    SummonerActions.SummonCarbuncle.Key,
                    RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Gcd, noPet, mp: 10_000, level: 30, inCombat: true));

                // 2. 宝石兽在场 → 施放以太蓄能。
                var withPet = SummonerGaugePayload(hasPet: true);
                Assert.Equal(
                    SummonerActions.Aethercharge.Key,
                    RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Gcd, withPet, mp: 10_000, level: 30, inCombat: true));

                // 3. 宝石兽在场且火神就绪（以太蓄能冷却中）→ 召唤红宝石，不再召宝石兽。
                var rubyReady = SummonerGaugePayload(hasPet: true, ifritReady: true);
                Assert.Equal(
                    SummonerActions.SummonRuby.Key,
                    RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Gcd, rubyReady, mp: 10_000, level: 30, inCombat: true,
                        onCooldown: [SummonerActions.Aethercharge.Key]));

                // 4. 火神同调中 → 打红宝石毁荡。
                var ifritAttuned = SummonerGaugePayload(hasPet: true, attunement: 2, attunementType: SummonerAttunement.Ifrit);
                Assert.Equal(
                    SummonerActions.RubyRuin.Key,
                    RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Gcd, ifritAttuned, mp: 10_000, level: 30, inCombat: true));

                // 5. oGCD：无以太超流打能量吸收，有超流打溃烂爆发。
                Assert.Equal(
                    SummonerActions.EnergyDrain.Key,
                    RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Ogcd, withPet, mp: 10_000, level: 30, inCombat: true));
                var hasFlow = SummonerGaugePayload(hasPet: true, aetherflow: 2);
                Assert.Equal(
                    SummonerActions.Fester.Key,
                    RunSingleAction(frozen, JobId.Arcanist, ResolverLane.Ogcd, hasFlow, mp: 10_000, level: 30, inCombat: true));
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ThaumaturgeMultiFrameCyclesFireTransposeIceAndBack()
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            var frozen = package.CreateRotation(new RotationId("ai.thm")).Freeze();
            try
            {
                // 1. 无属性满蓝 → 火炎。
                Assert.Equal(
                    BlackMageActions.Fire.Key,
                    RunSingleAction(frozen, JobId.Thaumaturge, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true));

                // 2. 星极火低蓝 → GCD 留空让路，oGCD 打星灵移位。
                var astralLowMp = BlackMageGaugePayload(inFire: true, inIce: false);
                Assert.Null(RunSingleAction(frozen, JobId.Thaumaturge, ResolverLane.Gcd, astralLowMp, mp: 500, level: 30, inCombat: true));
                Assert.Equal(
                    BlackMageActions.Transpose.Key,
                    RunSingleAction(frozen, JobId.Thaumaturge, ResolverLane.Ogcd, astralLowMp, mp: 500, level: 30, inCombat: true));

                // 3. 灵极冰低蓝 → 冰结。
                var umbralIce = BlackMageGaugePayload(inFire: false, inIce: true);
                Assert.Equal(
                    BlackMageActions.Blizzard.Key,
                    RunSingleAction(frozen, JobId.Thaumaturge, ResolverLane.Gcd, umbralIce, mp: 1_500, level: 30, inCombat: true));

                // 4. 灵极冰满蓝 → GCD 留空让路，oGCD 星灵移位切回火。
                Assert.Null(RunSingleAction(frozen, JobId.Thaumaturge, ResolverLane.Gcd, umbralIce, mp: 9_600, level: 30, inCombat: true));
                Assert.Equal(
                    BlackMageActions.Transpose.Key,
                    RunSingleAction(frozen, JobId.Thaumaturge, ResolverLane.Ogcd, umbralIce, mp: 9_600, level: 30, inCombat: true));
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void PugilistMultiFrameFollowsFormsAndSpendsChakra()
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            var frozen = package.CreateRotation(new RotationId("ai.pgl")).Freeze();
            try
            {
                // 1. 无身形 → 连击。
                Assert.Equal(
                    MonkActions.Bootshine.Key,
                    RunSingleAction(frozen, JobId.Pugilist, ResolverLane.Gcd, MonkGaugePayload(0), mp: 0, level: 30, inCombat: true));

                // 2. 盗龙形无功力 → 双掌打；有功力 → 正拳。
                Assert.Equal(
                    MonkActions.TwinSnakes.Key,
                    RunSingleAction(frozen, JobId.Pugilist, ResolverLane.Gcd, MonkGaugePayload(0, raptorFury: 0), mp: 0, level: 30, inCombat: true,
                        playerStatuses: [MonkJobFacts.RaptorFormStatus]));
                Assert.Equal(
                    MonkActions.TrueStrike.Key,
                    RunSingleAction(frozen, JobId.Pugilist, ResolverLane.Gcd, MonkGaugePayload(0, raptorFury: 1), mp: 0, level: 30, inCombat: true,
                        playerStatuses: [MonkJobFacts.RaptorFormStatus]));

                // 3. 猛豹形无功力 → 破碎拳；有功力 → 崩拳。
                Assert.Equal(
                    MonkActions.Demolish.Key,
                    RunSingleAction(frozen, JobId.Pugilist, ResolverLane.Gcd, MonkGaugePayload(0, coeurlFury: 0), mp: 0, level: 30, inCombat: true,
                        playerStatuses: [MonkJobFacts.CoeurlFormStatus]));
                Assert.Equal(
                    MonkActions.SnapPunch.Key,
                    RunSingleAction(frozen, JobId.Pugilist, ResolverLane.Gcd, MonkGaugePayload(0, coeurlFury: 1), mp: 0, level: 30, inCombat: true,
                        playerStatuses: [MonkJobFacts.CoeurlFormStatus]));

                // 4. 5 层斗气 → 铁山靠。
                Assert.Equal(
                    MonkActions.SteelPeak.Key,
                    RunSingleAction(frozen, JobId.Pugilist, ResolverLane.Ogcd, MonkGaugePayload(5), mp: 0, level: 30, inCombat: true));
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void ConjurerRespectsAutoHealSetting()
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            var frozen = package.CreateRotation(new RotationId("ai.cnj")).Freeze();
            try
            {
                var autoHealOn = new Dictionary<string, SettingValue>(StringComparer.Ordinal)
                {
                    ["cnj.auto-heal"] = SettingValue.FromBool(true),
                };
                var autoHealOff = new Dictionary<string, SettingValue>(StringComparer.Ordinal)
                {
                    ["cnj.auto-heal"] = SettingValue.FromBool(false),
                };

                // 队友血量 50%：开启自动治疗优先救疗，关闭后直接输出疾风。
                Assert.Equal(
                    WhiteMageActions.CureII.Key,
                    RunSingleAction(frozen, JobId.Conjurer, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true,
                        settings: autoHealOn, selfHp: 50_000));
                Assert.Equal(
                    WhiteMageActions.Dot.Key,
                    RunSingleAction(frozen, JobId.Conjurer, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true,
                        settings: autoHealOff, selfHp: 50_000));
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void GladiatorFollowsThreeStepCombo()
    {
        var (context, package) = LoadBaseClassPackage();
        try
        {
            var frozen = package.CreateRotation(new RotationId("ai.gla")).Freeze();
            try
            {
                Assert.Equal(
                    PaladinActions.FastBlade.Key,
                    RunSingleAction(frozen, JobId.Gladiator, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true,
                        comboActionId: 0));
                Assert.Equal(
                    PaladinActions.RiotBlade.Key,
                    RunSingleAction(frozen, JobId.Gladiator, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true,
                        comboActionId: PaladinActions.FastBlade.CanonicalId));
                Assert.Equal(
                    PaladinActions.RageOfHalone.Key,
                    RunSingleAction(frozen, JobId.Gladiator, ResolverLane.Gcd, gauge: null, mp: 10_000, level: 30, inCombat: true,
                        comboActionId: PaladinActions.RiotBlade.CanonicalId));
            }
            finally
            {
                frozen.Dispose?.Invoke();
                frozen.ClearDelegates();
            }
        }
        finally
        {
            context.Unload();
        }
    }

    private static JobGaugePayload SummonerGaugePayload(
        bool hasPet,
        byte attunement = 0,
        SummonerAttunement attunementType = SummonerAttunement.None,
        bool ifritReady = false,
        int aetherflow = 0) =>
        new(JobGaugeKind.Summoner, 1, null)
        {
            Summoner = new SummonerGauge(
                attunement, 0, 0, aetherflow, aetherflow > 0,
                SummonerPet.None, SummonerPetGlam.None, attunementType,
                false, false, ifritReady, false, false,
                attunementType == SummonerAttunement.Ifrit,
                attunementType == SummonerAttunement.Titan,
                attunementType == SummonerAttunement.Garuda)
            {
                HasPet = hasPet,
            },
        };

    private static JobGaugePayload BlackMageGaugePayload(bool inFire, bool inIce) =>
        new(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new BlackMageGauge(
                PolyglotStacks: 0,
                UmbralIceStacks: inIce ? (byte)1 : (byte)0,
                AstralFireStacks: inFire ? (byte)1 : (byte)0,
                UmbralHearts: 0,
                AstralSoulStacks: 0,
                EnochianRemainingMs: 12_000,
                IsParadoxActive: false,
                InUmbralIce: inIce,
                InAstralFire: inFire,
                IsEnochianActive: inFire || inIce),
        };

    private static JobGaugePayload MonkGaugePayload(byte chakra, byte raptorFury = 0, byte coeurlFury = 0) =>
        new(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(
                chakra,
                MonkBeastChakra.None,
                MonkBeastChakra.None,
                MonkBeastChakra.None,
                MonkNadi.None,
                0,
                raptorFury,
                coeurlFury,
                0),
        };

    private static ActionCatalogKey? RunSingleAction(
        FrozenRotation frozen,
        JobId job,
        ResolverLane lane,
        JobGaugePayload? gauge,
        uint mp,
        byte level,
        bool inCombat,
        uint comboActionId = 0,
        uint[]? playerStatuses = null,
        ActionCatalogKey[]? onCooldown = null,
        IReadOnlyDictionary<string, SettingValue>? settings = null,
        uint selfHp = 100_000,
        bool invincible = false)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Gauge = gauge;
        harness.Player = new PlayerSnapshot(
            1, job, level, Vector3.Zero, 0f, selfHp, 100_000, mp, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: 7)
        {
            Combo = comboActionId == 0 ? null : new ComboSnapshot(comboActionId, 15_000),
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(7);
        harness.Encounter = new EncounterSnapshot(
            InCombat: inCombat, CombatElapsedMs: 5_000, CountdownRemainingMs: null, TerritoryId: 1, ContentId: 1,
            DutyState: DutyState.InProgress, WeatherId: 1, IsPvp: false, IsHighEndDuty: false, IsLevelSynced: false, SyncedLevel: 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            7, 7, CombatEntityCategory.Hostile, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null) { IsInvincible = invincible });
        if (playerStatuses is { Length: > 0 })
        {
            foreach (var statusId in playerStatuses)
                harness.Statuses.Add(new StatusSnapshot(1, statusId, 1, 15_000, 1));
        }

        harness.ConfigureActions(frozen.ActionCatalog.Entries.Select(static entry =>
            new ActionSamplerEntry(entry.Key, entry.CanonicalId, (byte)entry.Kind, (byte)entry.TargetCompatibility, entry.RequiresReplacementResolution)).ToArray());

        CombatFrame frame = default;
        Assert.True(harness.Publish(captured => frame = captured));

        if (onCooldown is { Length: > 0 })
        {
            var states = frame.ActionStates.ToArray();
            for (var i = 0; i < states.Length; i++)
            {
                if (onCooldown.Contains(states[i].ActionKey))
                {
                    states[i] = states[i] with
                    {
                        IsUsable = false,
                        IsOffCooldown = false,
                        CooldownRemainingMs = 30_000,
                        CurrentCharges = 0,
                        NextChargeRemainingMs = 30_000,
                    };
                }
            }

            frame = frame with { ActionStates = states };
        }

        var isGcd = lane == ResolverLane.Gcd;
        frame = frame with
        {
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: isGcd ? 0 : 2_000, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600, WeavesThatFit: isGcd ? 0 : 1, AllowedWeaves: isGcd ? 0 : 1,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: isGcd ? 0 : 1, CanSubmitGcd: isGcd, OgcdQueueOpen: !isGcd,
                CanSubmitOgcd: !isGcd, SecondHalfOpen: !isGcd, ClosedForCycle: false),
        };

        frozen.Enter?.Invoke(new LifecycleContext(1, default));
        var resolverContext = new ResolverContext(1, default, settings);
        foreach (var registration in frozen.Resolvers.Where(resolver => resolver.Lane == lane))
        {
            if (!frozen.ResolverHandlers.TryGetValue(registration.Key, out var handler))
                continue;
            var result = handler(frame, resolverContext);
            if (result.Outcome == ResolverOutcome.Execute)
                return result.Intent.ActionKey;
        }

        return null;
    }

    private static (PackageAssemblyLoadContext Context, IRoutinePackage Package) LoadBaseClassPackage()
    {
        var assemblyPath = Path.Combine(
            RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", "BaseClassAI", "BaseClassAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var context = new PackageAssemblyLoadContext(assemblyPath, PackageSessionKey.Create("base-class-acr-test"));
        var assembly = context.ResolveManagedAssembly(new AssemblyName("BaseClassAI"))!;
        var packageType = assembly.GetTypes().Single(type =>
            typeof(IRoutinePackage).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface);
        return (context, (IRoutinePackage)Activator.CreateInstance(packageType)!);
    }
}
