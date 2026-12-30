using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>黑魔通晓技能在本地连续提交失败时，常规 GCD 仍可继续。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BlackMageRejectedGcdTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, 16507u)]
    [InlineData(3, 7422u)]
    public void RejectedPolyglotGcdYieldsToAnotherSpell(int enemyCount, uint refusedId) =>
        VerifyPolyglotRejection(enemyCount, refusedId, replacementId: null);

    [Fact]
    public void PolyglotReplacementAtDispatchIsRejectedAndRecovers() =>
        VerifyPolyglotRejection(enemyCount: 1, BlackMageActions.Xenoglossy.CanonicalId, BlackMageActions.HighThunder.CanonicalId);

    private void VerifyPolyglotRejection(int enemyCount, uint refusedId, uint? replacementId)
    {
        const ulong targetId = 10;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, Role = JobRole.MagicDps });
        var actionSpecs = JobCatalog.For(JobId.BlackMage)!.World.ActionsForLevel(100);
        world.DeclareRange(actionSpecs);
        var originalSpec = actionSpecs.Single(spec => spec.ActionId == refusedId);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 10_000 });
        world.SetCurrentTarget(targetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, targetId, CombatEntityCategory.Hostile);
        var player = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "Player");
        var enemies = Enumerable.Range(0, enemyCount).Select(index => new SimEntity(
            new(targetId + (ulong)index, (uint)(1 + index), CombatEntityCategory.Hostile,
                new Vector3(5, 0, index), 0.5f, 0,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null,
                IsDummy: index == 0), $"Enemy {index}"));
        world.SetEntities([player, .. enemies]);
        var initialGauge = new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new(3, 0, 3, 3, 0, 2_000, false, false, true, true)
        };
        world.SetGauge(initialGauge);
        Assert.True(world.IsReady(refusedId));

        var rejectedAt = new List<long>();
        var remainingAtRejection = new List<float>();
        var lateSubmissions = new List<(NativeActionKind Kind, ActionUseResult Result)>();
        var injectRejection = true;
        using var directory = new TemporaryDirectory();
        using var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new RecordingInput
            {
                State = new(true, false, false, false, new HashSet<int>(), false, false, false)
            });
            var simulatedActions = overrides.Select(descriptor => descriptor.ImplementationInstance)
                .OfType<MockMemApiAction>().Single();
            overrides.RemoveAll<IMemApiAction>();
            overrides.AddSingleton(DispatchProxyStub.Create<IMemApiAction>((method, args) =>
            {
                if (injectRejection && method.Name == nameof(IMemApiAction.TryUseAction)
                    && args![0] is uint actualId && actualId == refusedId)
                {
                    rejectedAt.Add(world.Clock.ElapsedMs);
                    remainingAtRejection.Add(simulatedActions.GetRemainingGCDMs());
                    if (replacementId is not { } adjustedId)
                        return ActionUseResult.Fail(ActionUseFailureKind.UseActionFailed, "Simulated local action rejection");

                    // 帧采样及宿主校验仍看到原 ID，仅在进入模拟动作接口时改变映射。
                    world.Declare(originalSpec with { ReplacementInto = adjustedId, ReplacementMinLevel = 1 });
                    try
                    {
                        var kind = (NativeActionKind)args[1]!;
                        var result = simulatedActions.TryUseAction(actualId, kind, (ResolvedActionTarget)args[2]!);
                        lateSubmissions.Add((kind, result));
                        return result;
                    }
                    finally
                    {
                        world.Declare(originalSpec with { ReplacementInto = adjustedId, ReplacementMinLevel = 101 });
                    }
                }
                return method.Invoke(simulatedActions, args);
            }));
        });
        var manager = App.Resolve<RotationManager>();
        BlackMageCombatRunTests.InstallBlackMagePackageInto(manager.AcrRootDirectory);
        manager.ReloadAll();
        Assert.True(manager.SelectRotationByKey("AEAssist.ACR.BlackMageAI::ai.blm"));
        var configuration = App.Resolve<Configuration>();
        configuration.TargetSelector.Enabled = false;
        configuration.Mechanics.Enabled = false;

        var combat = App.Resolve<ICombatRoutineService>();
        combat.IsEnabled = false;
        host.MockFramework.TriggerFrame();
        combat.IsEnabled = true;
        combat.IsAoeEnabled = enemyCount > 1;
        combat.IsBurstEnabled = false;
        long? firstAlternativeAt = null;
        uint? firstAlternativeId = null;
        var sawLocalRejection = false;
        for (var frame = 0; frame < 60; frame++)
        {
            world.Advance(50);
            host.MockFramework.TriggerFrame();
            var snapshot = combat.Snapshot;
            sawLocalRejection |= snapshot.LastResult.ErrorCode == ContractErrorCode.RequestNotAccepted;
            Assert.DoesNotContain(snapshot.Attempts, attempt => attempt.ActualId == refusedId || attempt.ActualId == replacementId);
            if (firstAlternativeAt is null)
                foreach (var attempt in snapshot.Attempts)
                    if (attempt.ActionKind == ContractActionKind.Gcd)
                    {
                        firstAlternativeId = attempt.ActualId;
                        firstAlternativeAt = world.Clock.ElapsedMs;
                        break;
                    }
            if (replacementId.HasValue && firstAlternativeAt.HasValue)
                break;
        }

        output.WriteLine($"Rejected {refusedId} at ms [{string.Join(',', rejectedAt)}], remaining GCD [{string.Join(',', remainingAtRejection)}], next GCD {firstAlternativeId} at {firstAlternativeAt} ms.");
        Assert.True(sawLocalRejection, $"Action {refusedId} returned no local rejection. Rejected requests: {rejectedAt.Count}.");
        Assert.True(firstAlternativeAt.HasValue,
            $"Action {refusedId} was rejected {rejectedAt.Count} times over 60 frames and no alternative GCD was submitted.");
        var firstAlternative = firstAlternativeAt.GetValueOrDefault();
        Assert.InRange(rejectedAt.Count, 3, 12);
        Assert.True(firstAlternative > rejectedAt[2]);
        Assert.InRange(firstAlternative - rejectedAt[0], 1L, 500L);

        if (!replacementId.HasValue)
            return;

        Assert.Equal(3, lateSubmissions.Count);
        Assert.All(lateSubmissions, submission =>
        {
            Assert.Equal(NativeActionKind.ExactAction, submission.Kind);
            Assert.False(submission.Result.Succeeded);
            Assert.Equal(ActionUseFailureKind.ActionIdChanged, submission.Result.FailureKind);
            Assert.Equal(replacementId, submission.Result.ObservedAdjustedActionId);
            Assert.Null(submission.Result.NativeSubmittedActionId);
        });
        Assert.Equal(refusedId, world.CheckActionChange(refusedId));
        injectRejection = false;
        world.SetGauge(initialGauge with
        {
            BlackMage = initialGauge.BlackMage!.Value with { EnochianRemainingMs = 5_000 },
        });
        for (var frame = 0; frame < 80; frame++)
        {
            world.Advance(50);
            host.MockFramework.TriggerFrame();
            var attempts = combat.Snapshot.Attempts;
            Assert.DoesNotContain(attempts, attempt => attempt.ActualId == replacementId);
            if (attempts.Any(attempt => attempt.ActualId == refusedId && attempt.State == ActionAttemptState.Confirmed))
                return;
        }

        Assert.Fail($"Restored action {refusedId} was not confirmed.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TransposeReplacedByUmbralSoulFallsBackToFireIIIWithoutUmbralSoulLoop(bool hasFirestarter)
    {
        // 复现 #380：U宫 90 级灵极冰 III 满心满蓝（悖论已用）时，外部连击插件将星灵移位 (149) 替换为灵极魂 (16506)。
        // 宿主与黑魔应跳过错配的星灵移位，直接回退爆炎 (152) 离冰，绝不循环施放灵极魂。
        const ulong targetId = 10;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 90, Role = JobRole.MagicDps });
        var actionSpecs = JobCatalog.For(JobId.BlackMage)!.World.ActionsForLevel(90);
        world.DeclareRange(actionSpecs);
        var transposeSpec = actionSpecs.Single(spec => spec.ActionId == BlackMageActions.Transpose.CanonicalId);
        world.Declare(transposeSpec with
        {
            ReplacementInto = BlackMageActions.UmbralSoul.CanonicalId,
            ReplacementMinLevel = 1,
        });
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 10_000 });
        world.SetCurrentTarget(targetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, targetId, CombatEntityCategory.Hostile);
        var player = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "Player");
        var enemy = new SimEntity(
            new(targetId, 1, CombatEntityCategory.Hostile, new Vector3(5, 0, 0), 0.5f, 0,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null,
                IsDummy: true), "Enemy");
        world.SetEntities([player, enemy]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new(0, 3, 0, 3, 0, 20_000, false, true, false, true)
        });
        if (hasFirestarter)
            world.ApplyPlayerStatus(BlackMageJobFacts.FirestarterStatus, BlackMageJobFacts.StatusDurationForeverMs);

        using var directory = new TemporaryDirectory();
        using var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new RecordingInput
            {
                State = new(true, false, false, false, new HashSet<int>(), false, false, false)
            });
        });
        var manager = App.Resolve<RotationManager>();
        BlackMageCombatRunTests.InstallBlackMagePackageInto(manager.AcrRootDirectory);
        manager.ReloadAll();
        Assert.True(manager.SelectRotationByKey("AEAssist.ACR.BlackMageAI::ai.blm"));
        var configuration = App.Resolve<Configuration>();
        configuration.TargetSelector.Enabled = false;
        configuration.Mechanics.Enabled = false;

        var combat = App.Resolve<ICombatRoutineService>();
        combat.IsEnabled = false;
        host.MockFramework.TriggerFrame();
        combat.IsEnabled = true;
        combat.IsAoeEnabled = false;
        combat.IsBurstEnabled = false;

        var castFireIII = false;
        for (var frame = 0; frame < 60; frame++)
        {
            world.Advance(50);
            host.MockFramework.TriggerFrame();
            var attempts = combat.Snapshot.Attempts;
            Assert.DoesNotContain(attempts, attempt => attempt.ActualId == BlackMageActions.UmbralSoul.CanonicalId);
            Assert.DoesNotContain(attempts, attempt => attempt.ActualId == BlackMageActions.Transpose.CanonicalId);
            if (attempts.Any(attempt => attempt.ActualId == BlackMageActions.FireIII.CanonicalId
                && attempt.State == ActionAttemptState.Confirmed))
            {
                castFireIII = true;
                break;
            }
        }

        Assert.True(castFireIII, "Expected BLM to exit UI3 via Fire III when Transpose resolves to Umbral Soul.");
        Assert.Equal(0, world.UsedActionCount(BlackMageActions.UmbralSoul.CanonicalId));
        Assert.Equal(0, world.UsedActionCount(BlackMageActions.Transpose.CanonicalId));
    }

    [Fact]
    public void TransposeReplacementAtDispatchIsInterceptedByExactAction()
    {
        // 防御纵深：即使采样阶段星灵移位仍为 149，仅在进入原生动作提交瞬间被替换为灵极魂 (16506)，
        // 调度器仍必须通过 ExactAction 拦截，绝不实际放出灵极魂。
        const ulong targetId = 10;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 90, Role = JobRole.MagicDps });
        var actionSpecs = JobCatalog.For(JobId.BlackMage)!.World.ActionsForLevel(90);
        world.DeclareRange(actionSpecs);
        var transposeSpec = actionSpecs.Single(spec => spec.ActionId == BlackMageActions.Transpose.CanonicalId);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 10_000 });
        world.SetCurrentTarget(targetId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, targetId, CombatEntityCategory.Hostile);
        var player = new SimEntity(new(world.Player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f,
            0, false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "Player");
        var enemy = new SimEntity(
            new(targetId, 1, CombatEntityCategory.Hostile, new Vector3(5, 0, 0), 0.5f, 0,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null,
                IsDummy: true), "Enemy");
        world.SetEntities([player, enemy]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new(0, 3, 0, 3, 0, 20_000, false, true, false, true)
        });
        world.ApplyPlayerStatus(BlackMageJobFacts.FirestarterStatus, BlackMageJobFacts.StatusDurationForeverMs);

        var submissions = new List<(NativeActionKind Kind, ActionUseResult Result)>();
        using var directory = new TemporaryDirectory();
        using var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new RecordingInput
            {
                State = new(true, false, false, false, new HashSet<int>(), false, false, false)
            });
            var simulatedActions = overrides.Select(descriptor => descriptor.ImplementationInstance)
                .OfType<MockMemApiAction>().Single();
            overrides.RemoveAll<IMemApiAction>();
            overrides.AddSingleton(DispatchProxyStub.Create<IMemApiAction>((method, args) =>
            {
                if (method.Name == nameof(IMemApiAction.TryUseAction)
                    && args![0] is uint actualId && actualId == BlackMageActions.Transpose.CanonicalId)
                {
                    world.Declare(transposeSpec with
                    {
                        ReplacementInto = BlackMageActions.UmbralSoul.CanonicalId,
                        ReplacementMinLevel = 1,
                    });
                    try
                    {
                        var kind = (NativeActionKind)args[1]!;
                        var result = simulatedActions.TryUseAction(actualId, kind, (ResolvedActionTarget)args[2]!);
                        submissions.Add((kind, result));
                        return result;
                    }
                    finally
                    {
                        world.Declare(transposeSpec with
                        {
                            ReplacementInto = BlackMageActions.UmbralSoul.CanonicalId,
                            ReplacementMinLevel = 101,
                        });
                    }
                }
                return method.Invoke(simulatedActions, args);
            }));
        });
        var manager = App.Resolve<RotationManager>();
        BlackMageCombatRunTests.InstallBlackMagePackageInto(manager.AcrRootDirectory);
        manager.ReloadAll();
        Assert.True(manager.SelectRotationByKey("AEAssist.ACR.BlackMageAI::ai.blm"));
        var configuration = App.Resolve<Configuration>();
        configuration.TargetSelector.Enabled = false;
        configuration.Mechanics.Enabled = false;

        var combat = App.Resolve<ICombatRoutineService>();
        combat.IsEnabled = false;
        host.MockFramework.TriggerFrame();
        combat.IsEnabled = true;
        combat.IsAoeEnabled = false;
        combat.IsBurstEnabled = false;

        for (var frame = 0; frame < 10; frame++)
        {
            world.Advance(50);
            host.MockFramework.TriggerFrame();
        }

        Assert.NotEmpty(submissions);
        Assert.All(submissions, submission =>
        {
            Assert.Equal(NativeActionKind.ExactAction, submission.Kind);
            Assert.False(submission.Result.Succeeded);
            Assert.Equal(ActionUseFailureKind.ActionIdChanged, submission.Result.FailureKind);
            Assert.Equal(BlackMageActions.UmbralSoul.CanonicalId, submission.Result.ObservedAdjustedActionId);
        });
        Assert.Equal(0, world.UsedActionCount(BlackMageActions.UmbralSoul.CanonicalId));
        Assert.Equal(0, world.UsedActionCount(BlackMageActions.Transpose.CanonicalId));
    }
}
