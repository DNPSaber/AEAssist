using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;
using AEAssist4.Simulation;
using AEAssist4.Simulation.Melee;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 近战身位结算（<see cref="SimulatedCombatWorld.EnforcePositionals"/>）、六近战威力惩罚表
/// 以及通用近战副本驱动器（<see cref="MeleeEncounterDriver"/>）的宿主单元测试。
/// </summary>
public sealed class SimulatedMeleePositionalTests
{
    private const ulong BossId = 10;

    [Fact]
    public void EvaluateSectorMatchesGameQuadrantsAcrossBossRotations()
    {
        var bossPos = Vector3.Zero;

        // 朝向 0 指向 +Z：正面 +Z、背面 -Z、侧面 ±X。
        Assert.Equal(JobActionPositional.Front, SimulatedCombatWorld.EvaluateSector(new Vector3(0f, 0f, 3f), bossPos, 0f));
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(new Vector3(0f, 0f, -3f), bossPos, 0f));
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(new Vector3(3f, 0f, 0f), bossPos, 0f));
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(new Vector3(-3f, 0f, 0f), bossPos, 0f));

        // 顺时针旋转 +90° 后朝向 +X：正面 +X、背面 -X、侧面 ±Z。
        var facingEast = MathF.PI * 0.5f;
        Assert.Equal(JobActionPositional.Front, SimulatedCombatWorld.EvaluateSector(new Vector3(3f, 0f, 0f), bossPos, facingEast));
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(new Vector3(-3f, 0f, 0f), bossPos, facingEast));
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(new Vector3(0f, 0f, 3f), bossPos, facingEast));
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(new Vector3(0f, 0f, -3f), bossPos, facingEast));

        // 重合点无法定义方位，返回 None。
        Assert.Equal(JobActionPositional.None, SimulatedCombatWorld.EvaluateSector(bossPos, bossPos, 0f));
    }

    [Fact]
    public void MissedPotencyPenaltyCoversAllSixMeleeJobsAndNonPositionalReturnsZero()
    {
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(MonkJobFacts.DemolishId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(MonkJobFacts.SnapPunchId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(MonkJobFacts.PouncingCoeurlId));

        Assert.Equal(40f, JobActionPositional.MissedPotencyPenalty(DragoonJobFacts.ChaosThrustId));
        Assert.Equal(40f, JobActionPositional.MissedPotencyPenalty(DragoonJobFacts.ChaoticSpringId));
        Assert.Equal(40f, JobActionPositional.MissedPotencyPenalty(DragoonJobFacts.WheelingThrustId));
        Assert.Equal(40f, JobActionPositional.MissedPotencyPenalty(DragoonJobFacts.FangAndClawId));

        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(NinjaActions.AeolianEdge.CanonicalId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(NinjaActions.ArmorCrush.CanonicalId));
        Assert.Equal(100f, JobActionPositional.MissedPotencyPenalty(NinjaActions.TrickAttack.CanonicalId));

        Assert.Equal(50f, JobActionPositional.MissedPotencyPenalty(SamuraiActions.Gekko.CanonicalId));
        Assert.Equal(50f, JobActionPositional.MissedPotencyPenalty(SamuraiActions.Kasha.CanonicalId));

        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ReaperJobFacts.GibbetId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ReaperJobFacts.GallowsId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ReaperJobFacts.ExecutionersGibbetId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ReaperJobFacts.ExecutionersGallowsId));

        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ViperActions.FlankstingStrike.CanonicalId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ViperActions.FlanksbaneFang.CanonicalId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ViperActions.HindstingStrike.CanonicalId));
        Assert.Equal(60f, JobActionPositional.MissedPotencyPenalty(ViperActions.HindsbaneFang.CanonicalId));
        Assert.Equal(50f, JobActionPositional.MissedPotencyPenalty(ViperActions.HuntersCoil.CanonicalId));
        Assert.Equal(50f, JobActionPositional.MissedPotencyPenalty(ViperActions.SwiftskinsCoil.CanonicalId));

        Assert.Equal(0f, JobActionPositional.MissedPotencyPenalty(0));
        Assert.Equal(0f, JobActionPositional.MissedPotencyPenalty(ReaperJobFacts.SliceId));
        Assert.Equal(0f, JobActionPositional.MissedPotencyPenalty(JobActionPositional.TrueNorthActionId));
    }

    [Fact]
    public void EnforcePositionalsDisabledByDefaultLeavesPotencyUnchanged()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2f), bossFacing: 0f);
        Assert.False(world.EnforcePositionals);

        GrantSoulReaver(world);
        var result = world.TryUseAction(ReaperJobFacts.GallowsId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.Equal(560.0, world.TotalPotency, precision: 2);
        Assert.Equal(0, world.PositionalAttempts);
        Assert.Equal(0.0, world.PositionalPenaltyPotency, precision: 2);
    }

    [Fact]
    public void EnforcePositionalsDeductsPenaltyOnWrongSectorAndPreservesFullPotencyOnHit()
    {
        // 玩家站在 Boss 正面 (+Z)，打背面技能 Gallows 应扣 60 威力（560 → 500）。
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2f), bossFacing: 0f);
        world.EnforcePositionals = true;

        GrantSoulReaver(world);
        var missed = world.TryUseAction(ReaperJobFacts.GallowsId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(missed.Succeeded, missed.FailureReason);
        Assert.Equal(500.0, world.TotalPotency, precision: 2);
        Assert.Equal(1, world.PositionalAttempts);
        Assert.Equal(0, world.PositionalHits);
        Assert.Equal(1, world.PositionalMisses);
        Assert.Equal(60.0, world.PositionalPenaltyPotency, precision: 2);

        // 等 GCD 转好后移动到侧面 (+X)，打侧面技能 Gibbet（含 Enhanced Gibbet +60 → 620）应全额命中。
        world.Advance(3_000);
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(2f, 0f, 0f) });
        GrantSoulReaver(world);

        var hit = world.TryUseAction(ReaperJobFacts.GibbetId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(hit.Succeeded, hit.FailureReason);
        Assert.Equal(500.0 + 620.0, world.TotalPotency, precision: 2);
        Assert.Equal(2, world.PositionalAttempts);
        Assert.Equal(1, world.PositionalHits);
        Assert.Equal(1, world.PositionalMisses);
        Assert.Equal(0.5, world.PositionalHitRate, precision: 4);
    }

    [Fact]
    public void OmnidirectionalTargetBypassesPositionalPenaltyAndAttempts()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2f), bossFacing: 0f, omnidirectional: true);
        world.EnforcePositionals = true;

        GrantSoulReaver(world);
        var result = world.TryUseAction(ReaperJobFacts.GallowsId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));

        Assert.True(result.Succeeded, result.FailureReason);
        Assert.Equal(560.0, world.TotalPotency, precision: 2);
        Assert.Equal(0, world.PositionalAttempts);
        Assert.Equal(0, world.PositionalMisses);
        Assert.Equal(0.0, world.PositionalPenaltyPotency, precision: 2);
    }

    [Fact]
    public void TrueNorthSavesWrongSectorCastAndTracksWastedCastOnExpiry()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2f), bossFacing: 0f);
        world.EnforcePositionals = true;

        // 第一次真北：站在正面打背面技能 Gallows，应由真北救回，不扣威力且不记浪费。
        var tn1 = world.TryUseAction(JobActionPositional.TrueNorthActionId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId));
        Assert.True(tn1.Succeeded, tn1.FailureReason);
        world.Advance(700);

        GrantSoulReaver(world);
        var saved = world.TryUseAction(ReaperJobFacts.GallowsId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(saved.Succeeded, saved.FailureReason);
        Assert.Equal(560.0, world.TotalPotency, precision: 2);
        Assert.Equal(1, world.PositionalHits);
        Assert.Equal(1, world.PositionalTrueNorthSaves);
        Assert.Equal(1, world.TrueNorthCasts);

        // 等待第一次真北自然到期，不计浪费。
        world.Advance(11_000);
        Assert.Equal(0, world.TrueNorthWastedCasts);

        // 第二次真北：期间不打任何身位技能直至到期，应记 1 次浪费。
        var tn2 = world.TryUseAction(JobActionPositional.TrueNorthActionId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId));
        Assert.True(tn2.Succeeded, tn2.FailureReason);
        world.Advance(11_000);

        Assert.Equal(2, world.TrueNorthCasts);
        Assert.Equal(1, world.TrueNorthWastedCasts);
    }

    [Fact]
    public void MeleeEncounterDriverChasesJumpingBossAndUpdatesMovingState()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, -2.5f), bossFacing: 0f);
        var driver = new MeleeEncounterDriver(world, MeleeEncounterPresets.BossChase);
        Assert.True(world.EnforcePositionals);

        // Boss 突然跳到 12 yalms 外。
        var movedBoss = world.Entities[0] with
        {
            Snapshot = world.Entities[0].Snapshot with { PositionYalms = new Vector3(0f, 0f, 12f) }
        };
        world.SetEntities([movedBoss]);

        // 推进 500ms（5 步 × 100ms）：6 yalms/s 移动 3 yalms，仍在奔跑中（IsMoving = true）。
        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            driver.Step(100);
        }

        Assert.True(world.Player.IsMoving);
        Assert.True(driver.MovingTicks > 0);

        // 继续推进 3000ms：足以追到 Boss 背面近战范围内并停下。
        for (var i = 0; i < 30; i++)
        {
            world.Advance(100);
            driver.Step(100);
        }

        Assert.False(world.Player.IsMoving);
        Assert.True(driver.MeleeUptimeRatio > 0.5);
        Assert.Equal(
            JobActionPositional.Rear,
            SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, new Vector3(0f, 0f, 12f), 0f));
    }

    [Fact]
    public void MeleeEncounterDriverAppliesNonAccumulatingBossTurnsAndRestoresBaseFacing()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, -2.5f), bossFacing: 0f);
        var scenario = new MeleeEncounterScenario("turn-check")
        {
            ChaseBoss = false,
            FollowDesiredPositional = false,
            BossFacingEvents = [new(1_000, 3_000, MathF.PI * 0.5f)]
        };
        var driver = new MeleeEncounterDriver(world, scenario);

        // 1.0s–3.0s 期间连续推进 15 步，Boss 朝向应稳定保持 +90°（不会每步累加旋转）。
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            driver.Step(100);
        }

        Assert.True(world.TryReadLiveEntity(BossId, out var turned));
        Assert.InRange(MathF.Abs((turned.FacingRadians ?? 0f) - (MathF.PI * 0.5f)), 0f, 1e-3f);

        // 3.0s 结束后应恢复至基准朝向 0。
        for (var i = 0; i < 15; i++)
        {
            world.Advance(100);
            driver.Step(100);
        }

        Assert.True(world.TryReadLiveEntity(BossId, out var restored));
        Assert.InRange(MathF.Abs(restored.FacingRadians ?? 0f), 0f, 1e-3f);
    }

    [Fact]
    public void MeleeEncounterDriverHugsCornerForSubSecondRearFlankSwitchAndRespectsReactionDelay()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(2.0f, 0f, -2.8f), bossFacing: 0f);
        var scenario = new MeleeEncounterScenario("corner-hugging")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            HugPositionalCorner = true,
            ReactionDelayMs = 200,
            DefaultSector = JobActionPositional.Rear
        };
        var driver = new MeleeEncounterDriver(world, scenario);

        // 先贴近背面角（145°）。
        for (var i = 0; i < 10; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Rear);
        }
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        // 切换到侧面：100ms 时仍处于 200ms 反应窗内，尚未切换；600ms 内即可通过贴角微步到达侧面并站稳。
        world.Advance(100);
        driver.Step(100, desiredPositional: JobActionPositional.Flank);
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Flank);
        }

        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));
        Assert.False(world.Player.IsMoving);
    }

    [Fact]
    public void ImperfectMovementSeedIsDeterministicAndProducesVarianceAcrossSeeds()
    {
        static (Vector3 Pos, int MovingTicks) SimulateWithSeed(ulong seed)
        {
            var world = CreateReaperWorld(playerPosition: new Vector3(2.0f, 0f, -2.8f), bossFacing: 0f);
            var scenario = MeleeEncounterPresets.ImperfectRaider(seed, MovementImperfectionProfile.ProgRaider);
            var driver = new MeleeEncounterDriver(world, scenario);

            for (var i = 0; i < 120; i++)
            {
                world.Advance(100);
                var desired = (i / 15) % 2 == 0 ? JobActionPositional.Rear : JobActionPositional.Flank;
                driver.Step(100, desiredPositional: desired);
            }

            return (world.Player.PositionYalms, driver.MovingTicks);
        }

        var runA = SimulateWithSeed(seed: 42);
        var runB = SimulateWithSeed(seed: 42);
        var runOther = SimulateWithSeed(seed: 99);

        // 同一种子必须逐位完全一致。
        Assert.Equal(runA.Pos, runB.Pos);
        Assert.Equal(runA.MovingTicks, runB.MovingTicks);

        // 不同种子应产生可观测的不完美走位轨迹差异。
        Assert.True(
            Vector3.Distance(runA.Pos, runOther.Pos) > 0.01f || runA.MovingTicks != runOther.MovingTicks,
            "Expected distinct movement seeds to yield different imperfect trajectories.");
    }

    [Fact]
    public void MeleeEncounterDriverHoldsPositionalStepUntilSlidecastWindowDuringCast()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(2.0f, 0f, -2.8f), bossFacing: 0f);
        var scenario = new MeleeEncounterScenario("slidecast-guard")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            HugPositionalCorner = true,
            RespectSlidecastWindow = true,
            DefaultSector = JobActionPositional.Rear
        };
        var driver = new MeleeEncounterDriver(world, scenario);

        // 开始咏唱 1300ms 读条技勾刃（Harpe）。
        var castStart = world.TryUseAction(ReaperJobFacts.HarpeId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(castStart.Succeeded, castStart.FailureReason);
        Assert.Equal(ReaperJobFacts.HarpeId, world.CastingActionId);

        // 读条前 700ms 内请求切换到侧面，驱动器应等待进入 500ms 滑步窗，不打断咏唱。
        for (var i = 0; i < 7; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Flank);
        }

        Assert.Equal(ReaperJobFacts.HarpeId, world.CastingActionId);
        Assert.False(world.Player.IsMoving);

        // 继续推进 800ms：进入滑步窗后开始移动且咏唱顺利结算完成。
        for (var i = 0; i < 8; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Flank);
        }

        Assert.Equal(0u, world.CastingActionId);
        Assert.True(world.TotalPotency > 0.0, "Expected Harpe cast to finish cleanly via slidecast.");
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));
    }

    [Fact]
    public void MeleeEncounterDriverRespectsTrueNorthAndForcedOrbit()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(2.0f, 0f, -2.8f), bossFacing: 0f);
        var scenario = new MeleeEncounterScenario("orbit-and-tn")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            DefaultSector = JobActionPositional.Rear,
            ForcedOrbits = [new(2_000, 3_500, 1.0f)]
        };
        var driver = new MeleeEncounterDriver(world, scenario);

        // 挂上真北后即便显式请求侧面身位，驱动也不应为身位跑动。
        var pid = world.Player.ObjectId;
        world.SetStatuses([
            new StatusSnapshot(pid, ReaperJobFacts.SoulReaverStatus, pid, 30_000, 1),
            new StatusSnapshot(pid, ReaperJobFacts.EnhancedGibbetStatus, pid, 60_000, null),
            new StatusSnapshot(pid, JobActionPositional.TrueNorthStatusId, pid, 10_000, null)
        ]);

        var posBefore = world.Player.PositionYalms;
        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            driver.Step(100, JobActionPositional.Flank);
        }

        Assert.Equal(posBefore, world.Player.PositionYalms);
        Assert.False(world.Player.IsMoving);

        // 推进进入 2.0s–3.5s 绕圈机制窗口：应保持近战贴身且持续处于移动状态。
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            driver.Step(100, JobActionPositional.Flank);
        }

        Assert.True(world.Player.IsMoving);
        Assert.Equal(1.0, driver.MeleeUptimeRatio, precision: 4);
    }

    [Fact]
    public void MeleeEncounterDriverRespectsDisengageAndActivePositionalNavigation()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, -2.5f), bossFacing: 0f);
        var scenario = new MeleeEncounterScenario("active-and-disengage")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            DefaultSector = JobActionPositional.Rear,
            DisengageWindows = [new(3_000, 5_000, 10f)]
        };
        var driver = new MeleeEncounterDriver(world, scenario);

        // 0s–2s：自由阶段请求侧面身位，玩家应主动走到侧面扇区。
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Flank);
        }

        Assert.Equal(
            JobActionPositional.Flank,
            SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        // 2s–4.8s：进入远离窗口（3s–5s），玩家应退到近战射程外。
        for (var i = 0; i < 28; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Flank);
        }

        var distDuringDisengage = Vector3.Distance(world.Player.PositionYalms, Vector3.Zero);
        Assert.True(distDuringDisengage > 6f, $"Expected player to disengage outside melee range, actual dist={distDuringDisengage:F2}.");

        // 4.8s–8.0s：远离窗口结束后自动跑回近战范围。
        for (var i = 0; i < 32; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Rear);
        }

        var report = driver.BuildReport();
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));
        Assert.True(report.MeleeUptimeRatio < 1.0, "Disengage window should reduce melee uptime below 100%.");
        Assert.True(report.MeleeUptimeRatio > 0.5, "Player should return to melee range promptly after disengage.");
    }

    [Fact]
    public void UpgradedKunaisBaneViaTrickAttackCanonicalIdBypassesPositionalEvaluation()
    {
        var world = CreateMeleeWorld(JobId.Ninja, playerPosition: new Vector3(0f, 0f, 2f), bossFacing: 0f);
        world.EnforcePositionals = true;

        var pid = world.Player.ObjectId;
        world.SetStatuses([
            new StatusSnapshot(pid, NinjaJobFacts.ShadowWalkerStatus, pid, 15_000, null)
        ]);

        // 100 级下通过 TrickAttack 规范 ID 施放，实际解析为 92+ 级全向技能百雷銃（Kunai's Bane，700 威力）。
        var res = world.TryUseAction(NinjaActions.TrickAttack.CanonicalId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(res.Succeeded, res.FailureReason);
        Assert.Equal(700.0, world.TotalPotency, precision: 2);
        Assert.Equal(0, world.PositionalAttempts);
        Assert.Equal(0, world.PositionalMisses);
        Assert.Equal(0.0, world.PositionalPenaltyPotency, precision: 2);

        // 再次挂真北并施放同一动作（刷新水遁），不应误消耗真北救回计数。
        world.Advance(65_000);
        world.SetStatuses([
            new StatusSnapshot(pid, NinjaJobFacts.ShadowWalkerStatus, pid, 15_000, null),
            new StatusSnapshot(pid, JobActionPositional.TrueNorthStatusId, pid, 10_000, null)
        ]);
        var resWithTn = world.TryUseAction(NinjaActions.TrickAttack.CanonicalId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(resWithTn.Succeeded, resWithTn.FailureReason);
        Assert.Equal(0, world.PositionalAttempts);
        Assert.Equal(0, world.PositionalTrueNorthSaves);
    }

    [Fact]
    public void StatusesBeyond64AreObservedByDriverForTrueNorthSuppression()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, -2.5f), bossFacing: 0f);
        var pid = world.Player.ObjectId;
        var driver = new MeleeEncounterDriver(world, new MeleeEncounterScenario("many-statuses")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            DefaultSector = JobActionPositional.Rear
        });

        var statuses = new List<StatusSnapshot>(75);
        for (uint i = 0; i < 70; i++)
            statuses.Add(new StatusSnapshot(BossId, 50_000u + i, pid, 30_000, null));

        statuses.Add(new StatusSnapshot(pid, ReaperJobFacts.SoulReaverStatus, pid, 30_000, 1));
        statuses.Add(new StatusSnapshot(pid, ReaperJobFacts.EnhancedGibbetStatus, pid, 60_000, null));
        statuses.Add(new StatusSnapshot(pid, JobActionPositional.TrueNorthStatusId, pid, 10_000, null));
        world.SetStatuses([.. statuses]);

        // 状态总数 >64 时，驱动仍应观察到尾部的真北并抑制身位跑动。
        var posBefore = world.Player.PositionYalms;
        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            driver.Step(100, JobActionPositional.Flank);
        }
        Assert.Equal(posBefore, world.Player.PositionYalms);
        Assert.False(world.Player.IsMoving);

        // 移除真北（仍保留 >64 条状态），驱动应正常向侧面扇区移动。
        statuses.RemoveAt(statuses.Count - 1);
        world.SetStatuses([.. statuses]);
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            driver.Step(100, JobActionPositional.Flank);
        }
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));
    }

    [Fact]
    public void ZeroMoveSpeedKeepsPlayerStationaryAndSprintIncreasesChaseStep()
    {
        // MoveSpeed == 0 时即便目标在远处也不应产生 0.1 yalms/s 的幽灵位移。
        var frozenWorld = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, -2.5f), bossFacing: 0f);
        var movedBoss = frozenWorld.Entities[0] with
        {
            Snapshot = frozenWorld.Entities[0].Snapshot with { PositionYalms = new Vector3(0f, 0f, 12f) }
        };
        frozenWorld.SetEntities([movedBoss]);

        var frozenDriver = new MeleeEncounterDriver(frozenWorld, new MeleeEncounterScenario("zero-speed")
        {
            MoveSpeedYalmsPerSec = 0f,
            ChaseBoss = true
        });
        for (var i = 0; i < 5; i++)
        {
            frozenWorld.Advance(100);
            frozenDriver.Step(100);
        }
        Assert.Equal(new Vector3(0f, 0f, -2.5f), frozenWorld.Player.PositionYalms);
        Assert.False(frozenWorld.Player.IsMoving);

        // 对比无冲刺与持有冲刺（50）的追击步长，应按 1.3x 比例放大。
        static float MeasureStepDistance(bool withSprint)
        {
            var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, -2.5f), bossFacing: 0f);
            var boss = world.Entities[0] with
            {
                Snapshot = world.Entities[0].Snapshot with { PositionYalms = new Vector3(0f, 0f, 20f) }
            };
            world.SetEntities([boss]);
            if (withSprint)
            {
                var pid = world.Player.ObjectId;
                world.SetStatuses([new StatusSnapshot(pid, SharedCombatFacts.SprintStatusId, pid, 10_000, null)]);
            }

            var driver = new MeleeEncounterDriver(world, MeleeEncounterPresets.BossChase);
            var start = world.Player.PositionYalms;
            world.Advance(100);
            driver.Step(100);
            return Vector3.Distance(start, world.Player.PositionYalms);
        }

        var normalStep = MeasureStepDistance(withSprint: false);
        var sprintStep = MeasureStepDistance(withSprint: true);
        Assert.InRange(normalStep, 0.59f, 0.61f);
        Assert.InRange(sprintStep, 0.77f, 0.79f);
    }

    [Fact]
    public void InvulnerableWindowSkipsPositionalAttemptsAndPenalty()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2f), bossFacing: 0f);
        world.SetSchedule(new FightSchedule([new FightSegment(0, 10_000, FightWindow.Invulnerable)], lengthMs: 20_000));
        world.EnforcePositionals = true;

        GrantSoulReaver(world);
        var res = world.TryUseAction(ReaperJobFacts.GallowsId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossId));
        Assert.True(res.Succeeded, res.FailureReason);
        Assert.True(world.IsTargetInvulnerable);
        Assert.Equal(0, world.PositionalAttempts);
        Assert.Equal(0, world.PositionalMisses);
        Assert.Equal(0.0, world.PositionalPenaltyPotency, precision: 2);
        Assert.Equal(0.0, world.TotalPotency, precision: 2);
    }

    [Fact]
    public void BossFacingWrapAroundPiDoesNotTriggerSpuriousReactionDelay()
    {
        var nearPlusPi = MathF.PI - 0.0002f;
        var nearMinusPi = -MathF.PI + 0.0002f;
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2.5f), bossFacing: nearPlusPi);
        var scenario = new MeleeEncounterScenario("pi-wrap")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            HugPositionalCorner = true,
            ReactionDelayMs = 500,
            DefaultSector = JobActionPositional.Rear
        };
        var driver = new MeleeEncounterDriver(world, scenario);

        // 先按 +π 附近基准朝向稳定站位。
        for (var i = 0; i < 10; i++)
        {
            world.Advance(100);
            driver.Step(100, desiredPositional: JobActionPositional.Rear);
        }

        // 将 Boss 朝向跨越 ±π 接缝微调 0.0004 rad（未超过 1e-3 rad 阈值），应不触发虚假反应窗口或多余移动。
        Assert.True(world.TrySetEntityFacing(BossId, nearMinusPi));
        var posBefore = world.Player.PositionYalms;
        world.Advance(100);
        driver.Step(100, desiredPositional: JobActionPositional.Rear);

        Assert.False(world.Player.IsMoving);
        Assert.InRange(Vector3.Distance(posBefore, world.Player.PositionYalms), 0f, 0.01f);
    }

    [Fact]
    public async Task MeleeEncounterBridgeDrivesMovementFromAcrDesiredPositionalFactAndFactSource()
    {
        var world = CreateReaperWorld(playerPosition: new Vector3(0f, 0f, 2.5f), bossFacing: 0f);
        var driver = new MeleeEncounterDriver(world, new MeleeEncounterScenario("bridge-acr-fact")
        {
            ChaseBoss = true,
            FollowDesiredPositional = true,
            DefaultSector = JobActionPositional.None
        });

        var currentAcrPositional = (long)JobActionPositional.Rear;
        var timeline = new TimelineInterpreter();
        var factDecl = new RotationFactDeclaration("melee.desired_positional", RotationFactKind.Int64);
        var factStore = new RotationFactStore([factDecl], timeline);

        var sessionKey = PackageSessionKey.Create("bridge-rpr");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(new("rpr.slice"), ContractActionKind.Gcd, ReaperJobFacts.SliceId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (_, ctx) =>
        {
            ctx.TrySetFact("melee.desired_positional", SettingValue.FromInt64(currentAcrPositional));
            return ResolverResult.NoDecision;
        };
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Facts(factDecl)
            .Resolver(ResolverLane.Gcd, "positional-fact", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("bridge.rpr"), new RotationId("bridge.rpr.rot")),
            "bridge-rpr",
            "test",
            [JobId.Reaper],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:positional-fact"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        using var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, factStore);
        using var dir = new TemporaryDirectory();
        await using var ui = new RotationUiService().CreateSession(
            metadata.Identity,
            sessionKey,
            dir.Path,
            new RotationUi([], [], []),
            new HashSet<string>(StringComparer.Ordinal),
            catalog);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config,
            CombatRoutineServiceStubs.PluginInterface(), new EncounterTimelineLoader(), null,
            new WorldProbe(config, world, auras));
        service.IsEnabled = true;
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("bridge-rpr", "bridge-rpr.dll", proxy, ui, metadata.Identity, sessionKey));

        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            dispatcher,
            new RecordingInput
            {
                State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                    PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
            },
            new HotkeyCapture());

        // 1. ACR 发布 Rear：经 CombatRoutineService → MeleeEncounterBridge.StepWithService 走到 Boss 背面。
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Equal(JobActionPositional.Rear, service.Snapshot.DesiredPositional);
            driver.StepWithService(service, 100);
        }
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        // 2. ACR 切换发布 Flank：经桥接走到 Boss 侧面。
        currentAcrPositional = JobActionPositional.Flank;
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Equal(JobActionPositional.Flank, service.Snapshot.DesiredPositional);
            driver.StepWithService(service, 100);
        }
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        // 3. 直接经 ITimelineFactSource 桥接（StepWithFactSource）切换回 Rear。
        factStore.SetFact("melee.desired_positional", SettingValue.FromInt64(JobActionPositional.Rear));
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            driver.StepWithFactSource(factStore, 100);
        }
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        // 4. 空事实源或越界数值（99）应安全回退 None（保持当前扇区不误动）。
        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            driver.StepWithFactSource(null, 100);
        }
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        factStore.SetFact("melee.desired_positional", SettingValue.FromInt64(99));
        for (var i = 0; i < 5; i++)
        {
            world.Advance(100);
            driver.StepWithFactSource(factStore, 100);
        }
        Assert.Equal(JobActionPositional.Rear, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));

        // 5. 经自定义回调桥接（StepWithProvider）驱动切换到 Flank。
        for (var i = 0; i < 20; i++)
        {
            world.Advance(100);
            driver.StepWithProvider(static () => JobActionPositional.Flank, 100);
        }
        Assert.Equal(JobActionPositional.Flank, SimulatedCombatWorld.EvaluateSector(world.Player.PositionYalms, Vector3.Zero, 0f));
    }

    [Fact]
    public void NeedsTrueNorthHandlesImminentDangerAndStatelessMovementExtrapolation()
    {
        var target = new EntitySnapshot(
            BossId,
            DataId: 1001,
            CombatEntityCategory.Hostile,
            Vector3.Zero,
            HitboxRadiusYalms: 1.0f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 1_000_000,
            MaxHp: 1_000_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            CurrentTargetObjectId: null);

        static PlayerSnapshot MakePlayer(Vector3 pos, bool isMoving = false, float facing = 0f) =>
            new(1, JobId.Samurai, 100, pos, facing, 100_000, 100_000, 10_000, 10_000, IsMoving: isMoving, IsDead: false, InCombat: true);

        var slowUnsafe = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 3_000 };
        var imminentUnsafe = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 700 };
        var unknownHorizonUnsafe = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = null };
        var zeroCastUnsafe = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 0 };
        var safeHints = new WorldHints { IsAvailable = true, IsPositionSafe = true };

        // 正确身位 + 慢预告 AOE（未移动）→ 不误开。
        Assert.False(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -2.5f)), in target, JobActionPositional.Rear, in slowUnsafe, 850));
        // 正确身位 + 无倒计时/超 10s 预告危险区（MaxCastTimeMs = null）→ 不误开。
        Assert.False(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -2.5f)), in target, JobActionPositional.Rear, in unknownHorizonUnsafe, 850));
        // 正确身位 + 迫近 AOE（判定 ≤ 剩余 GCD，含 MaxCastTimeMs = 0）→ 提前开。
        Assert.True(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -2.5f)), in target, JobActionPositional.Rear, in imminentUnsafe, 850));
        Assert.True(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -2.5f)), in target, JobActionPositional.Rear, in zeroCastUnsafe, 850));
        // 正确身位 + 慢预告危险区内且留在背面扇区移动 → 不误开。
        Assert.False(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -2.5f), isMoving: true, facing: MathF.PI), in target, JobActionPositional.Rear, in slowUnsafe, 850));

        // 正确背面靠侧边界 + 安全但正在向东跑出扇区 → 外推命中侧面，提前开。
        Assert.True(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(1.5f, 0f, -2.5f), isMoving: true, facing: MathF.PI * 0.5f), in target, JobActionPositional.Rear, in safeHints, 850));
        // 正确背面正中 + 向南跑（仍留在背面扇区）→ 不误开。
        Assert.False(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -2.5f), isMoving: true, facing: MathF.PI), in target, JobActionPositional.Rear, in safeHints, 850));
        // 距离目标圆心过近（< 1.0y）→ 跳过外推，避免穿心翻转误开。
        Assert.False(JobActionPositional.NeedsTrueNorth(MakePlayer(new Vector3(0f, 0f, -0.5f), isMoving: true, facing: MathF.PI * 0.5f), in target, JobActionPositional.Rear, in safeHints, 850));

        // 改进 A：真实速度向量优先于自动面向（面向 Boss 0f，但水平侧移向东）→ 命中侧面，提前开。
        var strafingPlayer = MakePlayer(new Vector3(1.5f, 0f, -2.5f), isMoving: true, facing: 0f) with
        {
            VelocityYalmsPerSecond = new Vector3(6f, 0f, 0f)
        };
        Assert.True(JobActionPositional.NeedsTrueNorth(in strafingPlayer, in target, JobActionPositional.Rear, in safeHints, 850));

        // 改进 A：速度向量低于 0.5 y/s（原地抖动）时不回退到 FacingRadians → 不误开。
        var jitterPlayer = MakePlayer(new Vector3(1.5f, 0f, -2.5f), isMoving: true, facing: MathF.PI * 0.5f) with
        {
            VelocityYalmsPerSecond = new Vector3(0.1f, 0f, 0f)
        };
        Assert.False(JobActionPositional.NeedsTrueNorth(in jitterPlayer, in target, JobActionPositional.Rear, in safeHints, 850));

        // 改进 A：真实速度向南留在背面（即便面向侧方 +PI/2）→ 不误开。
        var stayingRearPlayer = MakePlayer(new Vector3(0f, 0f, -2.5f), isMoving: true, facing: MathF.PI * 0.5f) with
        {
            VelocityYalmsPerSecond = new Vector3(0f, 0f, -6f)
        };
        Assert.False(JobActionPositional.NeedsTrueNorth(in stayingRearPlayer, in target, JobActionPositional.Rear, in safeHints, 850));
    }

    private static SimulatedCombatWorld CreateReaperWorld(Vector3 playerPosition, float bossFacing, bool omnidirectional = false) =>
        CreateMeleeWorld(JobId.Reaper, playerPosition, bossFacing, omnidirectional);

    private static SimulatedCombatWorld CreateMeleeWorld(JobId jobId, Vector3 playerPosition, float bossFacing, bool omnidirectional = false)
    {
        var job = JobCatalog.For(jobId)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with
        {
            Job = jobId,
            Level = 100,
            Role = JobRole.MeleeDps,
            PositionYalms = playerPosition,
            FacingRadians = 0f
        });
        world.DeclareRange(job.World.ActionsForLevel(100));
        world.DeclareDamageModifiers([.. job.World.DamageModifiers]);
        world.DeclareRateModifiers([.. job.World.RateModifiers]);
        world.SetGauge(job.World.CreateGaugeModel().GetPayload());
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress });

        var boss = new EntitySnapshot(
            BossId,
            DataId: 1001,
            CombatEntityCategory.Hostile,
            Vector3.Zero,
            HitboxRadiusYalms: 1.0f,
            FacingRadians: bossFacing,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 1_000_000,
            MaxHp: 1_000_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            CurrentTargetObjectId: null)
        {
            IsOmnidirectional = omnidirectional
        };
        world.SetEntities([new SimEntity(boss, "SimBoss")]);
        world.SetCurrentTarget(BossId);
        return world;
    }

    private static void GrantSoulReaver(SimulatedCombatWorld world)
    {
        var playerId = world.Player.ObjectId;
        var existing = new List<StatusSnapshot>();
        Span<StatusSnapshot> buffer = stackalloc StatusSnapshot[64];
        if (world.TryCopyStatuses(buffer, out var count))
        {
            for (var i = 0; i < count; i++)
            {
                if (buffer[i].StatusId != ReaperJobFacts.SoulReaverStatus)
                    existing.Add(buffer[i]);
            }
        }

        existing.Add(new StatusSnapshot(playerId, ReaperJobFacts.SoulReaverStatus, playerId, 30_000, 1));
        world.SetStatuses([.. existing]);
    }
}
