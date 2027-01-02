using System.Numerics;
using System.Text.RegularExpressions;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.BlueMage;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Simulation;
using Xunit;
using NativeActionKind = AEAssist4.Framework.MemApi.NativeActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>常驻/无倒计时状态真机口径（<c>RemainingMs = 0</c>）的模拟器一致性、宿主决策及源码不变量回归测试。</summary>
public sealed class PermanentStatusParityTests
{
    private const ulong PlayerId = 1UL;
    private const ulong AllyId = 2UL;
    private const ulong EnemyId = 50UL;

    [Fact]
    public void SimulatedCombatWorldEmitsZeroRemainingMsForAllPermanentJobStatusesAndNeverExpiresThem()
    {
        // 1. 动作表声明为常驻（DurationMs = int.MaxValue）的 10 个职业状态：落地后 RemainingMs == 0 且推进 120s 不消失。
        AssertPermanentActionStatus(JobId.Paladin, JobCatalog.For(JobId.Paladin)!.Client.TankStance!.Value.ActionId, PaladinJobFacts.IronWillStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.Warrior, JobCatalog.For(JobId.Warrior)!.Client.TankStance!.Value.ActionId, WarriorJobFacts.DefianceStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.DarkKnight, JobCatalog.For(JobId.DarkKnight)!.Client.TankStance!.Value.ActionId, DarkKnightJobFacts.GritStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.Gunbreaker, JobCatalog.For(JobId.Gunbreaker)!.Client.TankStance!.Value.ActionId, GunbreakerJobFacts.RoyalGuardStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.BlueMage, BlueMageActions.MightyGuard.CanonicalId, BlueMageJobFacts.MightyGuardStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.Ninja, NinjaActions.Hide.CanonicalId, NinjaJobFacts.HideStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.Pictomancer, PictomancerActions.Palette.CanonicalId, PictomancerJobFacts.Subtractive, onAlly: false);
        AssertPermanentActionStatus(JobId.Pictomancer, PictomancerActions.Palette.CanonicalId, PictomancerJobFacts.Monochrome, onAlly: false);
        AssertPermanentActionStatus(JobId.Sage, SageActions.Eukrasia.CanonicalId, SageJobFacts.EukrasiaStatus, onAlly: false);
        AssertPermanentActionStatus(JobId.Sage, SageActions.Kardia.CanonicalId, SageJobFacts.KardiaStatus, onAlly: false, targetAlly: true);
        AssertPermanentActionStatus(JobId.Sage, SageActions.Kardia.CanonicalId, SageJobFacts.KardionStatus, onAlly: true, targetAlly: true);
        AssertPermanentActionStatus(JobId.Dancer, DancerActions.ClosedPosition.CanonicalId, DancerJobFacts.ClosedPositionStatus, onAlly: false, targetAlly: true);
        AssertPermanentActionStatus(JobId.Dancer, DancerActions.ClosedPosition.CanonicalId, DancerJobFacts.EspritStatus, onAlly: false, targetAlly: true);
        AssertPermanentActionStatus(JobId.Dancer, DancerActions.ClosedPosition.CanonicalId, DancerJobFacts.DancePartnerStatus, onAlly: true, targetAlly: true);

        // 2. 职业钩子施加的常驻状态（BLM 云砧/火苗、RPR 播魂种、SMN 蛮神奥义）：均上报 RemainingMs == 0 且永不过期。
        AssertPermanentPlayerHookStatus(BlackMageJobFacts.ThunderheadStatus);
        AssertPermanentPlayerHookStatus(BlackMageJobFacts.FirestarterStatus);
        AssertPermanentPlayerHookStatus(ReaperJobFacts.SoulsowStatus);
        AssertPermanentPlayerHookStatus(SummonerJobFacts.IfritsFavorStatus);
        AssertPermanentPlayerHookStatus(SummonerJobFacts.GarudasFavorStatus);
        AssertPermanentPlayerHookStatus(SummonerJobFacts.TitansFavorStatus);
        AssertPermanentPlayerHookStatus(SummonerJobFacts.CrimsonStrikeReadyStatus);
    }

    [Fact]
    public void BlackMageCircleOfPowerEmitsZeroRemainingMsWhileExpiringWithLeyLinesAndTimedStatusesStillCountDown()
    {
        var world = CreateWorldForJob(JobId.BlackMage);
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);

        Assert.True(world.TryUseAction(BlackMageActions.LeyLines.CanonicalId, NativeActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(SimulatedCombatWorld.StatusLandDelayMs);

        Assert.True(world.TryGetStatus(BlackMageJobFacts.LeyLinesStatus, world.Player.ObjectId, out var leyLinesRem));
        Assert.True(world.TryGetStatus(BlackMageJobFacts.CircleOfPowerStatus, world.Player.ObjectId, out var copRem));
        Assert.InRange(leyLinesRem, 19_000L, 20_000L);
        Assert.Equal(0L, copRem);

        // 推进 10s：定时状态黑魔纹（737）正常倒计时，场域光环魔纹加持（738）保持 RemainingMs == 0 且仍存活。
        world.Advance(10_000L);
        Assert.True(world.TryGetStatus(BlackMageJobFacts.LeyLinesStatus, world.Player.ObjectId, out var midLeyLinesRem));
        Assert.True(world.TryGetStatus(BlackMageJobFacts.CircleOfPowerStatus, world.Player.ObjectId, out var midCopRem));
        Assert.InRange(midLeyLinesRem, 9_000L, 10_500L);
        Assert.Equal(0L, midCopRem);

        // 推进超过 20s：两者同步到期清除（场域光环不会永远滞留）。
        world.Advance(12_000L);
        Assert.False(world.TryGetStatus(BlackMageJobFacts.LeyLinesStatus, world.Player.ObjectId, out _));
        Assert.False(world.TryGetStatus(BlackMageJobFacts.CircleOfPowerStatus, world.Player.ObjectId, out _));
    }

    [Fact]
    public void HostFrameworkActionsDetectZeroRemainingMsActiveStatusesAndIgnoreNegativeExpiredStatuses()
    {
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.IsReadyOnTarget) => true,
            nameof(IMemApiAction.IsResourceSufficient) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            nameof(IMemApiAction.GetCastTimeMs) => 1_000L,
            nameof(IMemApiAction.GetActionRange) => 30f,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var decision = new FrameworkActionDecision(new CombatRoutineSettings
        {
            IsEnabled = true,
            AutoTankStance = true,
            AutoCleanse = true,
            AutoPeloton = true,
            AutoTrueNorth = true,
            SecondWindHpThresholdPercent = 0,
            BloodbathHpThresholdPercent = 50,
            LucidDreamingMpThresholdPercent = 80
        }, actions);

        // 1. 浴血（84）、醒梦（1204）、速行（1199）、真北（1250）在 IsPermanent = true 且 RemainingMs == 0 时视为活跃，
        //    RemainingMs == 0 且 IsPermanent == false（过期/临期）以及 RemainingMs == -1 均视为失效。
        var meleeFrame = BaseActionFrame(JobId.Monk, JobRole.MeleeDps, inCombat: true, hp: 200u, mp: 10_000u);
        Assert.Null(decision.Select(meleeFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 84u, PlayerId, 0L, 1) { IsPermanent = true } } }, true, out _));
        Assert.Equal(7542u, decision.Select(meleeFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 84u, PlayerId, 0L, 1) } }, true, out _)!.Value.ActionId);
        Assert.Equal(7542u, decision.Select(meleeFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 84u, PlayerId, -1L, 1) } }, true, out _)!.Value.ActionId);

        Assert.Null(decision.SelectTrueNorth(meleeFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, 0L, 1) { IsPermanent = true } } }, JobActionPositional.Rear, trustPlannerDirective: true));
        Assert.Equal(JobActionPositional.TrueNorthActionId, decision.SelectTrueNorth(meleeFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, 0L, 1) } }, JobActionPositional.Rear, trustPlannerDirective: true)!.Value.ActionId);
        Assert.Equal(JobActionPositional.TrueNorthActionId, decision.SelectTrueNorth(meleeFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, JobActionPositional.TrueNorthStatusId, PlayerId, -1L, 1) } }, JobActionPositional.Rear, trustPlannerDirective: true)!.Value.ActionId);

        var healerFrame = BaseActionFrame(JobId.WhiteMage, JobRole.Healer, inCombat: true, hp: 1_000u, mp: 2_000u);
        Assert.Null(decision.Select(healerFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 1204u, PlayerId, 0L, 1) { IsPermanent = true } } }, true, out _));
        Assert.Equal(7562u, decision.Select(healerFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 1204u, PlayerId, 0L, 1) } }, true, out _)!.Value.ActionId);
        Assert.Equal(7562u, decision.Select(healerFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 1204u, PlayerId, -1L, 1) } }, true, out _)!.Value.ActionId);

        var rangedOocFrame = BaseActionFrame(JobId.Bard, JobRole.RangedDps, inCombat: false, hp: 1_000u, mp: 10_000u, moving: true);
        Assert.Null(decision.Select(rangedOocFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 1199u, PlayerId, 0L, 1) { IsPermanent = true } } }, true, out _));
        Assert.Equal(7557u, decision.Select(rangedOocFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 1199u, PlayerId, 0L, 1) } }, true, out _)!.Value.ActionId);
        Assert.Equal(7557u, decision.Select(rangedOocFrame with { Statuses = new StatusSnapshot[] { new(PlayerId, 1199u, PlayerId, -1L, 1) } }, true, out _)!.Value.ActionId);

        // 2. 移动中康复在即刻咏唱（167）IsPermanent = true 时识别为瞬发；RemainingMs == 0 且 IsPermanent == false 或 -1 时视为过期。
        var movingHealer = BaseActionFrame(JobId.WhiteMage, JobRole.Healer, inCombat: true, hp: 1_000u, mp: 10_000u, moving: true) with
        {
            HasAnyDispellableStatus = true
        };
        var cleanseInstant = decision.Select(movingHealer with
        {
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, 167u, PlayerId, 0L, 1) { IsPermanent = true },
                new(PlayerId, 9990u, 99UL, 10_000L, 1) { CanDispel = true }
            }
        }, true, out _);
        Assert.NotNull(cleanseInstant);
        Assert.Equal(7568u, cleanseInstant!.Value.ActionId);
        Assert.Equal(0L, cleanseInstant.Value.CastTimeMs);

        Assert.Null(decision.Select(movingHealer with
        {
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, 167u, PlayerId, 0L, 1),
                new(PlayerId, 9990u, 99UL, 10_000L, 1) { CanDispel = true }
            }
        }, true, out _));

        Assert.Null(decision.Select(movingHealer with
        {
            Statuses = new StatusSnapshot[]
            {
                new(PlayerId, 167u, PlayerId, -1L, 1),
                new(PlayerId, 9990u, 99UL, 10_000L, 1) { CanDispel = true }
            }
        }, true, out _));
    }

    [Fact]
    public void HostActionsSourceAvoidsFragileRemainingMsGreaterThanZeroPresenceChecks()
    {
        var repoRoot = FindRepoRoot();
        var actionsDir = Path.Combine(repoRoot, "src", "AEAssist4", "Modules", "Actions");
        Assert.True(Directory.Exists(actionsDir), $"Actions directory not found: {actionsDir}");

        var fragilePattern = new Regex(@"RemainingMs\s*:\s*null\s+or\s+>\s*0", RegexOptions.CultureInvariant);
        var violations = new List<string>();
        foreach (var file in Directory.EnumerateFiles(actionsDir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            if (fragilePattern.IsMatch(text))
                violations.Add(Path.GetRelativePath(repoRoot, file));
        }

        Assert.Empty(violations);
    }

    private static void AssertPermanentActionStatus(JobId job, uint actionId, uint expectedStatusId, bool onAlly, bool targetAlly = false)
    {
        var world = CreateWorldForJob(job);
        var target = ResolvedActionTarget.ForObjectId(targetAlly ? AllyId : world.Player.ObjectId);
        Assert.True(world.TryUseAction(actionId, NativeActionKind.Action, target).Succeeded,
            $"{job} action {actionId} failed: {world.LastFailureReason}");

        world.Advance(3_000L);
        var statusOwner = onAlly ? AllyId : world.Player.ObjectId;
        Assert.True(world.TryGetStatus(expectedStatusId, statusOwner, out var remainingAtLand),
            $"{job} status {expectedStatusId} missing after action {actionId}");
        Assert.Equal(0L, remainingAtLand);

        world.Advance(120_000L);
        Assert.True(world.TryGetStatus(expectedStatusId, statusOwner, out var remainingAfterTwoMin),
            $"{job} permanent status {expectedStatusId} expired unexpectedly after 120s");
        Assert.Equal(0L, remainingAfterTwoMin);
    }

    private static void AssertPermanentPlayerHookStatus(uint statusId)
    {
        var world = new SimulatedCombatWorld();
        world.ApplyPlayerStatus(statusId, SimulatedAppliedStatus.PermanentDurationMs);
        Assert.True(world.TryGetStatus(statusId, world.Player.ObjectId, out var remainingAtApply));
        Assert.Equal(0L, remainingAtApply);

        world.Advance(120_000L);
        Assert.True(world.TryGetStatus(statusId, world.Player.ObjectId, out var remainingAfterTwoMin));
        Assert.Equal(0L, remainingAfterTwoMin);
    }

    private static SimulatedCombatWorld CreateWorldForJob(JobId job)
    {
        var definition = JobCatalog.For(job) ?? throw new InvalidOperationException($"Job {job} missing from catalog.");
        var level = job == JobId.BlueMage ? (byte)80 : (byte)100;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            ObjectId = PlayerId,
            Job = job,
            Role = JobRoleFacts.RoleOf(job),
            Level = level,
            CurrentHp = 100_000u,
            MaxHp = 100_000u,
            CurrentMp = 10_000u,
            MaxMp = 10_000u
        });
        world.SetEncounter(world.Encounter with { InCombat = job != JobId.Ninja, IsPvp = false, DutyState = DutyState.InProgress });
        world.SetParty([
            new PartyMemberSnapshot(1, PlayerId, job, level, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRoleFacts.RoleOf(job), PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f, IsTargetable = true
            },
            new PartyMemberSnapshot(2, AllyId, JobId.Warrior, level, 100_000u, 100_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Tank, PositionYalms = new Vector3(4f, 0f, 0f), HitboxRadiusYalms = 0.5f, IsTargetable = true
            }
        ]);
        Assert.True(world.TryReadLiveEntity(PlayerId, out var playerEntity));
        Assert.True(world.TryReadLiveEntity(AllyId, out var allyEntity));
        world.SetEntities([
            new(playerEntity, "Player"),
            new(allyEntity, "Ally"),
            new(new EntitySnapshot(EnemyId, 500u, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 3f), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000u, 10_000_000u, 0u, 0u, PlayerId), "Boss")
        ]);
        world.SetCurrentTarget(EnemyId);
        world.DeclareRange(definition.World.ActionsForLevel(level));
        if (job == JobId.Pictomancer)
        {
            world.SetGauge(new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new PictomancerGauge(50, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None)
            });
        }
        return world;
    }

    private static CombatFrame BaseActionFrame(JobId job, JobRole role, bool inCombat, uint hp, uint mp, bool moving = false) =>
        default(CombatFrame) with
        {
            Header = new(SampledAtMs: 10_000L, TerritoryId: 100u, RuntimeSessionId: 1UL),
            Player = default(PlayerSnapshot) with
            {
                ObjectId = PlayerId,
                JobId = job,
                Role = role,
                Level = 100,
                CurrentHp = hp,
                MaxHp = 1_000u,
                CurrentMp = mp,
                MaxMp = 10_000u,
                PositionYalms = new Vector3(0f, 0f, 2f),
                FacingRadians = 0f,
                IsMoving = moving,
                IsCasting = false,
                IsDead = false,
                InCombat = inCombat,
                CurrentTargetObjectId = EnemyId,
                HitboxRadiusYalms = 0.5f,
                PartyPosition = PartyPosition.H1
            },
            CurrentTarget = new CurrentTargetSnapshot(EnemyId),
            Encounter = default(EncounterSnapshot) with
            {
                InCombat = inCombat,
                CombatElapsedMs = inCombat ? 10_000L : null,
                DutyState = DutyState.InProgress,
                IsPvp = false
            },
            Entities = new[]
            {
                new EntitySnapshot(PlayerId, 0u, CombatEntityCategory.Friendly, new Vector3(0f, 0f, 2f), 0.5f, 0f,
                    moving, false, null, null, true, false, false, inCombat, hp, 1_000u, mp, 10_000u, EnemyId),
                new EntitySnapshot(EnemyId, 500u, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f,
                    false, false, null, null, true, true, false, inCombat, 100_000u, 100_000u, 0u, 0u, PlayerId)
            },
            Party = new[]
            {
                new PartyMemberSnapshot(1, PlayerId, job, 100, hp, 1_000u, mp, 10_000u, false)
                {
                    Role = role, IsTargetable = true, PositionYalms = Vector3.Zero, HitboxRadiusYalms = 0.5f
                }
            },
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1, GcdDurationMs: 2_500, GcdRemainingMs: 700, GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0, EstimatedLatencyMs: 50, SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600, WeavesThatFit: 2, AllowedWeaves: 2,
                ConfirmedWeaveCount: 0, SubmittedWeaveReservations: 0, SubmittedReservations: 0,
                RemainingWeaveCapacity: 2, CanSubmitGcd: true, OgcdQueueOpen: true, CanSubmitOgcd: true,
                SecondHalfOpen: false, ClosedForCycle: false)
        };

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Could not locate AEAssist4 repository root.");
    }
}
