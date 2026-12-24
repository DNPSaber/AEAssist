using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Simulator;

/// <summary>
/// 职业无关的无头健康验证：装配 <see cref="CoreEntry"/>、<see cref="SimulatorEnvironment"/> 与 <see cref="SimulatedCombatWorld"/>，
/// 加载 ACR、绑定训练假人目标、开启战斗调度并推进若干虚拟帧，确认宿主生命周期与每帧决策管线无异常。
/// </summary>
internal static class HeadlessSmokeCheck
{
    private const int SmokeSteps = 10;
    private const long StepMs = 100;
    private const ulong SmokeTargetObjectId = 7;

    /// <summary>执行职业无关的无头健康检查；失败时抛出异常。</summary>
    public static void Run(
        string? acrDirectory,
        byte? level,
        uint? skillSpeed,
        uint? spellSpeed,
        uint? criticalHit,
        uint? directHit,
        uint? determination,
        FightSchedule? schedule,
        string? defaultAcrDirectory = null)
    {
        var world = new SimulatedCombatWorld();
        if (level is { } lvl) world.SetPlayerLevel(lvl);
        world.SetSkillSpeed(skillSpeed);
        world.SetSpellSpeed(spellSpeed);
        var baseStats = SimulatedCombatStats.Level100Base;
        world.SetCombatStats(new SimulatedCombatStats(
            criticalHit ?? baseStats.CriticalHit,
            directHit ?? baseStats.DirectHit,
            determination ?? baseStats.Determination));
        SeedSmokeTarget(world);
        if (schedule is not null) world.SetSchedule(schedule);

        using var host = new MockDalamudHost(world);
        var frameworkUpdateErrors = new List<string>();
        if (host.Log is MockPluginLog mockLog)
        {
            mockLog.MessageLogged += (lvl, message) =>
            {
                if (lvl >= Serilog.Events.LogEventLevel.Error
                    && message.Contains("Framework update ", StringComparison.Ordinal))
                {
                    frameworkUpdateErrors.Add(message);
                }
            };
        }

        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            overrides.AddSingleton(world);
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });

        var manager = App.Resolve<RotationManager>();
        if (!string.IsNullOrWhiteSpace(acrDirectory))
        {
            if (!Directory.Exists(acrDirectory))
                throw new DirectoryNotFoundException($"--headless-smoke: ACR directory not found: {acrDirectory}");
            manager.SetAcrRootDirectory(acrDirectory);
        }
        else if (!string.IsNullOrWhiteSpace(defaultAcrDirectory) && Directory.Exists(defaultAcrDirectory))
        {
            manager.SetAcrRootDirectory(defaultAcrDirectory);
        }

        manager.ReloadAll();

        var loadedRotations = manager.Snapshot.LoadedRotations;
        var selected = loadedRotations.FirstOrDefault(r => r.SupportedJobs.Contains(world.Player.Job))
            ?? loadedRotations.FirstOrDefault();
        if (selected is not null)
        {
            var job = selected.SupportedJobs.Count > 0 ? selected.SupportedJobs[0] : world.Player.Job;
            var playerLevel = level ?? (byte)Math.Clamp(selected.MaxLevel, Math.Max(1, selected.MinLevel), 100);
            world.SetPlayer(world.Player with { Job = job, Level = playerLevel });
            world.SetSkillSpeed(skillSpeed);
            world.SetSpellSpeed(spellSpeed);
            if (JobCatalog.For(job) is { } jobDef)
            {
                world.DeclareRange(jobDef.World.ActionsForLevel(playerLevel));
                world.DeclareDamageModifiers([.. jobDef.World.DamageModifiers]);
                world.DeclareRateModifiers([.. jobDef.World.RateModifiers]);
                world.DeclareGaugeRules([.. jobDef.World.GaugeRules]);
                world.DeclarePotencyScalings([.. jobDef.World.PotencyScalings]);
                world.DeclareLinearPotencyScalings([.. jobDef.World.LinearPotencyScalings]);
                world.DeclareHitScalings([.. jobDef.World.HitScalings]);
            }

            if (!manager.SelectRotationByKey(selected.Key))
                throw new InvalidOperationException($"--headless-smoke: failed to select rotation '{selected.Key}'.");
        }

        var combat = App.Resolve<ICombatRoutineService>();
        combat.IsEnabled = true;

        for (var step = 0; step < SmokeSteps; step++)
        {
            world.Advance(StepMs);
            host.MockFramework.TriggerFrame();
        }

        if (frameworkUpdateErrors.Count > 0)
        {
            throw new InvalidOperationException(
                $"--headless-smoke: {frameworkUpdateErrors.Count} framework update error(s): {frameworkUpdateErrors[0]}");
        }

        Console.WriteLine(
            $"headless-smoke ok: frames={host.MockFramework.FrameCount} simMs={world.MonotonicTimeMs} " +
            $"loadedRotations={manager.Snapshot.LoadedRotationCount} active={manager.Snapshot.CurrentRotationKey ?? "<none>"}");
    }

    private static void SeedSmokeTarget(SimulatedCombatWorld world)
    {
        var dummy = new SimEntity(
            new EntitySnapshot(
                SmokeTargetObjectId,
                DataId: 541,
                CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(0f, 0f, 2f),
                HitboxRadiusYalms: 1f,
                FacingRadians: 0f,
                IsMoving: null,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 1_000_000,
                MaxHp: 1_000_000,
                CurrentMp: null,
                MaxMp: null,
                CurrentTargetObjectId: world.Player.ObjectId,
                IsDummy: true)
            {
                IsBoss = true
            },
            "Training Dummy");
        world.SetEntities([dummy]);
        world.SetCurrentTarget(SmokeTargetObjectId);
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: EmptyKeys, Control: false, Shift: false, Alt: false);
    }
}
