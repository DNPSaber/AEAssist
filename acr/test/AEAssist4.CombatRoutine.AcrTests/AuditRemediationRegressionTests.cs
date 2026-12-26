using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.BlueMage;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.Viper;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>专项回归测试：覆盖减伤状态保护、绘灵脱战/停机画布、黑魔HoldCasts不耗瞬发与近战身位事实对齐。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class AuditRemediationRegressionTests
{
    private const ulong PlayerId = 1;
    private const ulong EnemyId = 7;

    /// <summary>忍者自身持有残影时，面对可读条敌方团伤仍应返回牵制。</summary>
    [Fact]
    public void NinjaMitigation_ReturnsFeintWhenShadeShiftIsActive()
    {
        var frozen = LoadFrozenRotation("NinjaAI", "NinjaAI.dll", out _);
        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null) { Ninja = new NinjaGauge(0, 0) };
        var frame = BuildFrame(
            frozen.ActionCatalog,
            JobId.Ninja,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            statuses: [new StatusSnapshot(PlayerId, NinjaJobFacts.ShadeShiftStatus, PlayerId, 18_000, 1)]);

        var request = new MitigationRequest(EnemyId, 1001u, frame.Header.SampledAtMs + 3_000);
        var action = Assert.IsType<MitigationAction>(frozen.Mitigation!(frame, new ResolverContext(1, default), request));
        Assert.Equal(NinjaActions.Feint.Key, action.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(EnemyId), action.Target);
    }

    /// <summary>青魔法师同帧先收AoE减伤后收未命中TankBuster返回null，不应擦除后续GCD哥布防御所需状态。</summary>
    [Fact]
    public void BlueMageMitigation_SameFrameMissedTankBusterPreservesAoeImpactForGobskin()
    {
        var frozen = LoadFrozenRotation("BlueMageAI", "BlueMageAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        var gauge = new JobGaugePayload(JobGaugeKind.BlueMage, 1, null);

        var frameT1 = BuildFrame(
            frozen.ActionCatalog,
            JobId.BlueMage,
            JobRole.MagicDps,
            80,
            gauge,
            inCombat: true,
            nowMs: 5_000,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500,
            actionOverride: state =>
                state.ActionKey == BlueMageActions.Addle.Key || state.ActionKey == BlueMageActions.Swiftcast.Key
                    ? OnCooldown(state, 45_000)
                    : state.ActionKey == BlueMageActions.Gobskin.Key
                        ? state with { CastTimeMs = 2_000 }
                        : state);

        frozen.Enter?.Invoke(lifecycleCtx);
        frozen.Update?.Invoke(frameT1, lifecycleCtx);

        // 先收到可触发记录 _impactAtMs 的团伤回调（昏乱在冷却中，走哥布防御前瞻路径）。
        var aoeRequest = new MitigationRequest(EnemyId, 1001u, 8_500);
        Assert.Null(frozen.Mitigation!(frameT1, resolverCtx, aoeRequest));

        // 同帧紧接着收到未命中的死刑回调并返回 null，不应清空同帧已记录的 _impactAtMs。
        var tbRequest = new MitigationRequest(EnemyId, 1002u, 8_500) { MarkerKind = DamageMarkerKind.TankBuster };
        Assert.Null(frozen.Mitigation!(frameT1, resolverCtx, tbRequest));

        // 下一帧 GCD 就绪且尚未命中，ShouldUseGobskin 应能读到保留的状态并打出哥布防御。
        var frameT2 = BuildFrame(
            frozen.ActionCatalog,
            JobId.BlueMage,
            JobRole.MagicDps,
            80,
            gauge,
            inCombat: true,
            nowMs: 5_500,
            canSubmitGcd: true,
            canSubmitOgcd: false,
            gcdRemainingMs: 0,
            actionOverride: state =>
                state.ActionKey == BlueMageActions.Gobskin.Key
                    ? state with { CastTimeMs = 2_000 }
                    : state);

        frozen.Update?.Invoke(frameT2, lifecycleCtx);
        var gcd = InvokeLane(frozen, ResolverLane.Gcd, frameT2, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(BlueMageActions.Gobskin.Key, gcd.Intent.ActionKey);
    }

    /// <summary>驯兽师同帧先收AoE减伤后收未命中TankBuster返回null，不应擦除后续GCD魔兽技所需状态。</summary>
    [Fact]
    public void BeastmasterDefense_SameFrameMissedTankBusterPreservesAoeImpactForBeastTech()
    {
        var frozen = LoadFrozenRotation("BeastmasterAI", "BeastmasterAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        var gauge = new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0)
        };
        StatusSnapshot[] statuses = [new StatusSnapshot(PlayerId, BeastmasterJobFacts.InstinctBeastStatus, PlayerId, 20_000, 1)];

        var frameT1 = BuildFrame(
            frozen.ActionCatalog,
            JobId.Beastmaster,
            JobRole.MeleeDps,
            50,
            gauge,
            inCombat: true,
            nowMs: 5_000,
            canSubmitGcd: false,
            canSubmitOgcd: true,
            gcdRemainingMs: 1_500,
            statuses: statuses,
            actionOverride: state =>
                state.ActionKey == BeastmasterActions.Borrow.Key
                    ? OnCooldown(state, 30_000)
                    : state);

        frozen.Enter?.Invoke(lifecycleCtx);
        frozen.Update?.Invoke(frameT1, lifecycleCtx);

        // 先收到命中的团伤回调记录 _impactAtMs。
        var aoeRequest = new MitigationRequest(EnemyId, 1001u, 8_500);
        Assert.Null(frozen.Mitigation!(frameT1, resolverCtx, aoeRequest));

        // 同帧紧接着收到未命中的死刑回调并返回 null。
        var tbRequest = new MitigationRequest(EnemyId, 1002u, 5_300) { MarkerKind = DamageMarkerKind.TankBuster };
        Assert.Null(frozen.Mitigation!(frameT1, resolverCtx, tbRequest));

        // 下一帧 GCD 就绪时仍能触发防御本能魔兽技。
        var frameT2 = BuildFrame(
            frozen.ActionCatalog,
            JobId.Beastmaster,
            JobRole.MeleeDps,
            50,
            gauge,
            inCombat: true,
            nowMs: 5_500,
            canSubmitGcd: true,
            canSubmitOgcd: false,
            gcdRemainingMs: 0,
            statuses: statuses);

        frozen.Update?.Invoke(frameT2, lifecycleCtx);
        var gcd = InvokeLane(frozen, ResolverLane.Gcd, frameT2, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(BeastmasterActions.BeastTech.Key, gcd.Intent.ActionKey);
    }

    /// <summary>绘灵法师开启AoeDisabled时，战前Pull与战中停机仍可正常预绘生物与武器画布。</summary>
    [Fact]
    public void PictomancerPolicy_AllowsCreatureAndWeaponCanvasesWhenAoeDisabled()
    {
        var frozen = LoadFrozenRotation("PictomancerAI", "PictomancerAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        frozen.Enter?.Invoke(lifecycleCtx);

        var emptyGauge = new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
        {
            Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None)
        };
        var creaturePaintedGauge = new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
        {
            Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Landscape, PictomancerCreatureFlags.None)
        };

        // 战前 Pull 阶段：AoeDisabled = true 时仍可画生物与武器画布。
        var precombatCreature = BuildFrame(
            frozen.ActionCatalog,
            JobId.Pictomancer,
            JobRole.MagicDps,
            100,
            emptyGauge,
            inCombat: false,
            canSubmitGcd: true,
            canSubmitOgcd: false,
            aoeDisabled: true,
            targetInCombat: false);
        frozen.Update?.Invoke(precombatCreature, lifecycleCtx);
        var preCreatureResult = InvokeLane(frozen, ResolverLane.Pull, precombatCreature, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, preCreatureResult.Outcome);
        Assert.Equal(PictomancerActions.PomMotif.Key, preCreatureResult.Intent.ActionKey);

        var precombatWeapon = BuildFrame(
            frozen.ActionCatalog,
            JobId.Pictomancer,
            JobRole.MagicDps,
            100,
            creaturePaintedGauge,
            inCombat: false,
            canSubmitGcd: true,
            canSubmitOgcd: false,
            aoeDisabled: true,
            targetInCombat: false);
        frozen.Update?.Invoke(precombatWeapon, lifecycleCtx);
        var preWeaponResult = InvokeLane(frozen, ResolverLane.Pull, precombatWeapon, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, preWeaponResult.Outcome);
        Assert.Equal(PictomancerActions.HammerMotif.Key, preWeaponResult.Intent.ActionKey);

        // 战中停机（无有效可攻击目标）：AoeDisabled = true 时仍可画生物与武器画布。
        var downtimeCreatureGauge = new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
        {
            Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.Landscape, PictomancerCreatureFlags.None)
        };
        var downtimeCreature = BuildFrame(
            frozen.ActionCatalog,
            JobId.Pictomancer,
            JobRole.MagicDps,
            100,
            downtimeCreatureGauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: false,
            aoeDisabled: true,
            includeEnemy: false);
        frozen.Update?.Invoke(downtimeCreature, lifecycleCtx);
        var dtCreatureResult = InvokeLane(frozen, ResolverLane.Gcd, downtimeCreature, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dtCreatureResult.Outcome);
        Assert.Equal(PictomancerActions.PomMotif.Key, dtCreatureResult.Intent.ActionKey);

        var downtimeWeapon = BuildFrame(
            frozen.ActionCatalog,
            JobId.Pictomancer,
            JobRole.MagicDps,
            100,
            creaturePaintedGauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: false,
            aoeDisabled: true,
            includeEnemy: false);
        frozen.Update?.Invoke(downtimeWeapon, lifecycleCtx);
        var dtWeaponResult = InvokeLane(frozen, ResolverLane.Gcd, downtimeWeapon, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, dtWeaponResult.Outcome);
        Assert.Equal(PictomancerActions.HammerMotif.Key, dtWeaponResult.Intent.ActionKey);
    }

    /// <summary>黑魔在HoldCasts=true且静止但持有通晓瞬发资源时，GCD应打异言且oGCD不消耗三连咏唱与即刻咏唱。</summary>
    [Fact]
    public void BlackMagePolicy_HoldCastsStationaryWithInstantSpendsPolyglotWithoutWastingTriplecastOrSwiftcast()
    {
        var frozen = LoadFrozenRotation("BlackMageAI", "BlackMageAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        frozen.Enter?.Invoke(lifecycleCtx);

        var gauge = new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new BlackMageGauge(1, 0, 3, 1, 0, 12_000, false, false, true, true)
        };

        var frame = BuildFrame(
            frozen.ActionCatalog,
            JobId.BlackMage,
            JobRole.MagicDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            moving: false,
            holdCasts: true,
            statuses: [new StatusSnapshot(EnemyId, BlackMageJobFacts.HighThunderStatus, PlayerId, 20_000, 1)],
            actionOverride: state =>
            {
                if (state.ActionKey == BlackMageActions.LeyLines.Key
                    || state.ActionKey == BlackMageActions.Amplifier.Key
                    || state.ActionKey == BlackMageActions.Manafont.Key)
                    return OnCooldown(state, 40_000);
                if (state.ActionKey == BlackMageActions.Xenoglossy.Key
                    || state.ActionKey == BlackMageActions.Triplecast.Key
                    || state.ActionKey == BlackMageActions.Swiftcast.Key
                    || state.ActionKey == BlackMageActions.Transpose.Key)
                    return state with { CastTimeMs = 0 };
                return state with { CastTimeMs = 2_500 };
            });

        frozen.Update?.Invoke(frame, lifecycleCtx);
        var gcd = InvokeLane(frozen, ResolverLane.Gcd, frame, resolverCtx);
        var ogcd = InvokeLane(frozen, ResolverLane.Ogcd, frame, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(BlackMageActions.Xenoglossy.Key, gcd.Intent.ActionKey);
        if (ogcd.Outcome == ResolverOutcome.Execute)
        {
            Assert.NotEqual(BlackMageActions.Triplecast.Key, ogcd.Intent.ActionKey);
            Assert.NotEqual(BlackMageActions.Swiftcast.Key, ogcd.Intent.ActionKey);
        }
    }

    /// <summary>忍者风缠1-2层非爆发期打强甲破点突时，melee.desired_positional应与GCD身位一致并在全向目标时归零且抑制自动真北。</summary>
    [Fact]
    public void NinjaPositionalFact_AlignsWithArmorCrushAndSuppressesAutoTrueNorthWhenOmnidirectional()
    {
        var frozen = LoadFrozenRotation("NinjaAI", "NinjaAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        frozen.Enter?.Invoke(lifecycleCtx);

        var gauge = new JobGaugePayload(JobGaugeKind.Ninja, 1, null) { Ninja = new NinjaGauge(20, 1) };
        var combo = new ComboSnapshot(NinjaActions.GustSlash.CanonicalId, 20_000);

        ActionStateSnapshot OverrideNinjaActions(ActionStateSnapshot state)
        {
            if (state.ActionKey == NinjaActions.TrueNorth.Key)
                return state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 2_000 };
            if (state.ActionKey == NinjaActions.Ten.Key
                || state.ActionKey == NinjaActions.Mug.Key
                || state.ActionKey == NinjaActions.TrickAttack.Key
                || state.ActionKey == NinjaActions.Kassatsu.Key
                || state.ActionKey == NinjaActions.TenChiJin.Key
                || state.ActionKey == NinjaActions.Bunshin.Key
                || state.ActionKey == NinjaActions.Assassinate.Key
                || state.ActionKey == NinjaActions.Meisui.Key)
                return OnCooldown(state, 40_000);
            return state;
        }

        var directional = BuildFrame(
            frozen.ActionCatalog,
            JobId.Ninja,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            combo: combo,
            isOmnidirectionalTarget: false,
            actionOverride: OverrideNinjaActions);

        frozen.Update?.Invoke(directional, lifecycleCtx);
        Assert.True(factStore.TryGetFact("melee.desired_positional", out var directionalFact));
        var gcd = InvokeLane(frozen, ResolverLane.Gcd, directional, resolverCtx);
        var ogcdDirectional = InvokeLane(frozen, ResolverLane.Ogcd, directional, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(NinjaActions.ArmorCrush.Key, gcd.Intent.ActionKey);
        Assert.Equal(JobActionPositional.Flank, directionalFact.Int64);
        Assert.Equal(JobActionPositional.Of(NinjaActions.ArmorCrush.CanonicalId), directionalFact.Int64);
        // BuildFrame 默认让玩家位于目标侧面，强甲破点突要求侧身位，因此不应误开真北。
        if (ogcdDirectional.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(NinjaActions.TrueNorth.Key, ogcdDirectional.Intent.ActionKey);

        // 将目标转向玩家（面向 -X），使玩家位于正面（非侧身位），此时应触发自动真北。
        var wrongSectorEntities = directional.Entities.ToArray();
        for (var i = 0; i < wrongSectorEntities.Length; i++)
        {
            if (wrongSectorEntities[i].ObjectId == EnemyId)
                wrongSectorEntities[i] = wrongSectorEntities[i] with { FacingRadians = -MathF.PI * 0.5f };
        }
        var wrongSectorFrame = directional with { Entities = wrongSectorEntities };
        frozen.Update?.Invoke(wrongSectorFrame, lifecycleCtx);
        var ogcdWrongSector = InvokeLane(frozen, ResolverLane.Ogcd, wrongSectorFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdWrongSector.Outcome);
        Assert.Equal(NinjaActions.TrueNorth.Key, ogcdWrongSector.Intent.ActionKey);

        var omnidirectional = BuildFrame(
            frozen.ActionCatalog,
            JobId.Ninja,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            combo: combo,
            isOmnidirectionalTarget: true,
            actionOverride: OverrideNinjaActions);

        frozen.Update?.Invoke(omnidirectional, lifecycleCtx);
        Assert.True(factStore.TryGetFact("melee.desired_positional", out var omniFact));
        var ogcdOmni = InvokeLane(frozen, ResolverLane.Ogcd, omnidirectional, resolverCtx);

        Assert.Equal(JobActionPositional.None, omniFact.Int64);
        if (ogcdOmni.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(NinjaActions.TrueNorth.Key, ogcdOmni.Intent.ActionKey);
    }

    /// <summary>武士明镜止水下风月大于风花先打花车时，melee.desired_positional应与GCD身位一致并在全向目标时归零且抑制自动真北。</summary>
    [Fact]
    public void SamuraiPositionalFact_AlignsWithKashaUnderMeikyoAndSuppressesAutoTrueNorthWhenOmnidirectional()
    {
        var frozen = LoadFrozenRotation("SamuraiAI", "SamuraiAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        frozen.Enter?.Invoke(lifecycleCtx);

        var gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None)
        };
        StatusSnapshot[] statuses =
        [
            new StatusSnapshot(PlayerId, SamuraiJobFacts.MeikyoShisuiStatus, PlayerId, 12_000, 3),
            new StatusSnapshot(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 25_000, 1),
            new StatusSnapshot(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 10_000, 1)
        ];

        ActionStateSnapshot OverrideSamuraiActions(ActionStateSnapshot state)
        {
            if (state.ActionKey == SamuraiActions.TrueNorth.Key)
                return state with { CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 2_000 };
            if (state.ActionKey == SamuraiActions.Ikishoten.Key
                || state.ActionKey == SamuraiActions.MeikyoShisui.Key
                || state.ActionKey == SamuraiActions.Senei.Key
                || state.ActionKey == SamuraiActions.Shoha.Key)
                return OnCooldown(state, 40_000);
            return state;
        }

        var directional = BuildFrame(
            frozen.ActionCatalog,
            JobId.Samurai,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            statuses: statuses,
            isOmnidirectionalTarget: false,
            actionOverride: OverrideSamuraiActions);

        frozen.Update?.Invoke(directional, lifecycleCtx);
        Assert.True(factStore.TryGetFact("melee.desired_positional", out var directionalFact));
        var gcd = InvokeLane(frozen, ResolverLane.Gcd, directional, resolverCtx);
        var ogcdDirectional = InvokeLane(frozen, ResolverLane.Ogcd, directional, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(SamuraiActions.Kasha.Key, gcd.Intent.ActionKey);
        Assert.Equal(JobActionPositional.Flank, directionalFact.Int64);
        Assert.Equal(JobActionPositional.Of(SamuraiActions.Kasha.CanonicalId), directionalFact.Int64);
        // BuildFrame 默认让玩家位于目标侧面，花车要求侧身位，因此不应误开真北。
        if (ogcdDirectional.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(SamuraiActions.TrueNorth.Key, ogcdDirectional.Intent.ActionKey);

        // 将目标转向玩家（面向 -X），使玩家位于正面（非侧身位），此时应触发自动真北。
        var wrongSectorEntities = directional.Entities.ToArray();
        for (var i = 0; i < wrongSectorEntities.Length; i++)
        {
            if (wrongSectorEntities[i].ObjectId == EnemyId)
                wrongSectorEntities[i] = wrongSectorEntities[i] with { FacingRadians = -MathF.PI * 0.5f };
        }
        var wrongSectorFrame = directional with { Entities = wrongSectorEntities };
        frozen.Update?.Invoke(wrongSectorFrame, lifecycleCtx);
        var ogcdWrongSector = InvokeLane(frozen, ResolverLane.Ogcd, wrongSectorFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdWrongSector.Outcome);
        Assert.Equal(SamuraiActions.TrueNorth.Key, ogcdWrongSector.Intent.ActionKey);

        var omnidirectional = BuildFrame(
            frozen.ActionCatalog,
            JobId.Samurai,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            statuses: statuses,
            isOmnidirectionalTarget: true,
            actionOverride: OverrideSamuraiActions);

        frozen.Update?.Invoke(omnidirectional, lifecycleCtx);
        Assert.True(factStore.TryGetFact("melee.desired_positional", out var omniFact));
        var ogcdOmni = InvokeLane(frozen, ResolverLane.Ogcd, omnidirectional, resolverCtx);

        Assert.Equal(JobActionPositional.None, omniFact.Int64);
        if (ogcdOmni.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(SamuraiActions.TrueNorth.Key, ogcdOmni.Intent.ActionKey);
    }

    /// <summary>蝰蛇剑士Dreadwinder双0Buff优先打背SwiftskinsCoil时，melee.desired_positional应与GCD身位一致并在全向目标时归零。</summary>
    [Fact]
    public void ViperPositionalFact_AlignsWithSwiftskinsCoilAndClearsWhenOmnidirectional()
    {
        var frozen = LoadFrozenRotation("ViperAI", "ViperAI.dll", out var factStore);
        var lifecycleCtx = new LifecycleContext(1, default, named: factStore);
        var resolverCtx = new ResolverContext(1, default, named: factStore);
        frozen.Enter?.Invoke(lifecycleCtx);

        var gauge = new JobGaugePayload(JobGaugeKind.Viper, 1, null)
        {
            Viper = new ViperGauge(0, 0, 0, ViperDreadCombo.Dreadwinder, ViperSerpentCombo.None)
        };

        ActionStateSnapshot OverrideViperActions(ActionStateSnapshot state)
        {
            if (state.ActionKey == ViperActions.SerpentsIre.Key
                || state.ActionKey == ViperActions.TwinfangBite.Key
                || state.ActionKey == ViperActions.TwinbloodBite.Key)
                return OnCooldown(state, 40_000);
            return state;
        }

        var directional = BuildFrame(
            frozen.ActionCatalog,
            JobId.Viper,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            isOmnidirectionalTarget: false,
            actionOverride: OverrideViperActions);

        frozen.Update?.Invoke(directional, lifecycleCtx);
        Assert.True(factStore.TryGetFact("melee.desired_positional", out var directionalFact));
        var gcd = InvokeLane(frozen, ResolverLane.Gcd, directional, resolverCtx);

        Assert.Equal(ResolverOutcome.Execute, gcd.Outcome);
        Assert.Equal(ViperActions.SwiftskinsCoil.Key, gcd.Intent.ActionKey);
        Assert.Equal(JobActionPositional.Rear, directionalFact.Int64);
        Assert.Equal(JobActionPositional.Of(ViperActions.SwiftskinsCoil.CanonicalId), directionalFact.Int64);

        var omnidirectional = BuildFrame(
            frozen.ActionCatalog,
            JobId.Viper,
            JobRole.MeleeDps,
            100,
            gauge,
            inCombat: true,
            canSubmitGcd: true,
            canSubmitOgcd: true,
            isOmnidirectionalTarget: true,
            actionOverride: OverrideViperActions);

        frozen.Update?.Invoke(omnidirectional, lifecycleCtx);
        Assert.True(factStore.TryGetFact("melee.desired_positional", out var omniFact));
        Assert.Equal(JobActionPositional.None, omniFact.Int64);
    }

    /// <summary>CannotHardcast(HoldCasts=true 且静止) 时，骑士/武士/钐镰/青魔治疗应回避读条并回退瞬发。</summary>
    [Fact]
    public void CannotHardcast_HoldCastsStationaryGuardsPaladinSamuraiReaperAndBlueMageHealing()
    {
        // 1. 骑士：HoldCasts 时跳过自动深仁厚泽与远距硬读圣灵，回退瞬发投盾。
        var pld = LoadFrozenRotation("PaladinAI", "PaladinAI.dll", out _);
        var pldFrame = BuildFrame(
            pld.ActionCatalog,
            JobId.Paladin,
            JobRole.Tank,
            100,
            new JobGaugePayload(JobGaugeKind.Paladin, 1, null) { Paladin = new PaladinGauge(0) },
            inCombat: true,
            moving: false,
            holdCasts: true,
            enemyDistanceX: 15f,
            playerHp: 20_000,
            actionOverride: state =>
            {
                if (state.ActionKey == PaladinActions.HolySpirit.Key)
                    return state with { CastTimeMs = 1_500 };
                if (state.ActionKey == PaladinActions.ShieldLob.Key || state.ActionKey == PaladinActions.Clemency.Key)
                    return state;
                return OnCooldown(state, 30_000);
            });
        var pldCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["auto-clemency"] = SettingValue.FromBool(true),
        });
        var pldGcd = InvokeLane(pld, ResolverLane.Gcd, pldFrame, pldCtx);
        Assert.Equal(ResolverOutcome.Execute, pldGcd.Outcome);
        Assert.Equal(PaladinActions.ShieldLob.Key, pldGcd.Intent.ActionKey);

        // 2. 武士：HoldCasts 时三闪居合被拦下，不发出雪月花/天道雪月花读条。
        var sam = LoadFrozenRotation("SamuraiAI", "SamuraiAI.dll", out _);
        var samFrame = BuildFrame(
            sam.ActionCatalog,
            JobId.Samurai,
            JobRole.MeleeDps,
            100,
            new JobGaugePayload(JobGaugeKind.Samurai, 1, null)
            {
                Samurai = new SamuraiGauge(0, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None)
            },
            inCombat: true,
            moving: false,
            holdCasts: true,
            statuses:
            [
                new StatusSnapshot(PlayerId, SamuraiJobFacts.FugetsuStatus, PlayerId, 20_000, 1),
                new StatusSnapshot(PlayerId, SamuraiJobFacts.FukaStatus, PlayerId, 20_000, 1),
            ]);
        var samGcd = InvokeLane(sam, ResolverLane.Gcd, samFrame, new ResolverContext(1, default));
        if (samGcd.Outcome == ResolverOutcome.Execute)
        {
            Assert.NotEqual(SamuraiActions.MidareSetsugekka.Key, samGcd.Intent.ActionKey);
            Assert.NotEqual(SamuraiActions.TendoSetsugekka.Key, samGcd.Intent.ActionKey);
        }

        // 3. 钐镰客：HoldCasts 时远程不读条勾刃（无强化/无收获月时保持 NoDecision）。
        var rpr = LoadFrozenRotation("ReaperAI", "ReaperAI.dll", out _);
        var rprFrame = BuildFrame(
            rpr.ActionCatalog,
            JobId.Reaper,
            JobRole.MeleeDps,
            100,
            new JobGaugePayload(JobGaugeKind.Reaper, 1, null) { Reaper = new ReaperGauge(0, 0, 0, 0, 0) },
            inCombat: true,
            moving: false,
            holdCasts: true,
            enemyDistanceX: 15f);
        var rprGcd = InvokeLane(rpr, ResolverLane.Gcd, rprFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.NoDecision, rprGcd.Outcome);

        // 4. 青魔治疗：HoldCasts 且无即刻咏唱时，不发出读条治疗/驱散，正常打瞬发飞拳。
        var blu = LoadFrozenRotation("BlueMageAI", "BlueMageAI.dll", out _);
        var bluFrame = BuildFrame(
            blu.ActionCatalog,
            JobId.BlueMage,
            JobRole.MagicDps,
            80,
            new JobGaugePayload(JobGaugeKind.BlueMage, 1, null),
            inCombat: true,
            moving: false,
            holdCasts: true,
            playerHp: 25_000,
            statuses: [new StatusSnapshot(PlayerId, BlueMageJobFacts.MimicryHealerStatus, PlayerId, null, 1)],
            actionOverride: state => state.ActionKey == BlueMageActions.PomCure.Key || state.ActionKey == BlueMageActions.WhiteWind.Key
                ? state with { CastTimeMs = 2_000 }
                : state);
        var bluGcd = InvokeLane(blu, ResolverLane.Gcd, bluFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, bluGcd.Outcome);
        Assert.NotEqual(BlueMageActions.PomCure.Key, bluGcd.Intent.ActionKey);
        Assert.NotEqual(BlueMageActions.WhiteWind.Key, bluGcd.Intent.ActionKey);
    }

    /// <summary>需持续引导的技能保护减伤与死刑回调，命运之轮则按减伤覆盖时间决策。</summary>
    [Fact]
    public void ChannelGuard_ProtectsSustainedChannelsAndResumesAfterCollectiveUnconscious()
    {
        var req = new MitigationRequest(EnemyId, 1001u, 7_500) { Severity = TimelineEventSeverity.High, IsMultiHit = true };
        var ctx = new ResolverContext(1, default);

        // 骑士武装戍卫（1175）：AoE 叠交雪仇与死刑回调均需返回 null。
        var pld = LoadFrozenRotation("PaladinAI", "PaladinAI.dll", out _);
        var pldFrame = BuildFrame(pld.ActionCatalog, JobId.Paladin, JobRole.Tank, 100,
            new JobGaugePayload(JobGaugeKind.Paladin, 1, null) { Paladin = new PaladinGauge(0) },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, PaladinJobFacts.PassageOfArmsStatus, PlayerId, 8_000, 1)]);
        Assert.Null(pld.Mitigation!(pldFrame, ctx, req));
        Assert.Null(pld.TankBusterMitigation!(pldFrame, ctx, req with { MarkerKind = DamageMarkerKind.TankBuster }));

        // 命运之轮的引导（848）不妨碍后续减伤，但不重复交轮，且已有减伤（849）能覆盖落点时不叠交。
        var ast = LoadFrozenRotation("AstrologianAI", "AstrologianAI.dll", out _);
        var astFrame = BuildFrame(ast.ActionCatalog, JobId.Astrologian, JobRole.Healer, 100,
            new JobGaugePayload(JobGaugeKind.Astrologian, 1, null)
            {
                Astrologian = new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianDraw.Astral)
            },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, 848u, PlayerId, 10_000, 1)]);
        var next = Assert.IsType<MitigationAction>(ast.Mitigation!(astFrame, ctx, req));
        Assert.Equal(AstrologianActions.NeutralSect.Key, next.ActionKey);
        var covered = astFrame with
        {
            Statuses = new[] { new StatusSnapshot(PlayerId, AstrologianJobFacts.CollectiveUnconsciousMitStatus, PlayerId, 5_000, 1) },
            StatusIndex = default
        };
        Assert.Null(ast.Mitigation!(covered, ctx, req));

        // 武士默想（1231）
        var sam = LoadFrozenRotation("SamuraiAI", "SamuraiAI.dll", out _);
        var samFrame = BuildFrame(sam.ActionCatalog, JobId.Samurai, JobRole.MeleeDps, 100,
            new JobGaugePayload(JobGaugeKind.Samurai, 1, null) { Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None) },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, 1231u, PlayerId, 8_000, 1)]);
        Assert.Null(sam.Mitigation!(samFrame, ctx, req));

        // 机工火焰喷射器（1205）
        var mch = LoadFrozenRotation("MachinistAI", "MachinistAI.dll", out _);
        var mchFrame = BuildFrame(mch.ActionCatalog, JobId.Machinist, JobRole.RangedDps, 100,
            new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new MachinistGauge(0, 0, false, false, 0, 0, 0) },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, 1205u, PlayerId, 6_000, 1)]);
        Assert.Null(mch.Mitigation!(mchFrame, ctx, req));

        // 舞者即兴表演（1827）：仅允许即兴表演结束，屏蔽防守之桑巴等打断动作。
        var dnc = LoadFrozenRotation("DancerAI", "DancerAI.dll", out _);
        var dncFrame = BuildFrame(dnc.ActionCatalog, JobId.Dancer, JobRole.RangedDps, 100,
            new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new DancerGauge(0, 0, 0, false, 0) },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, 1827u, PlayerId, 8_000, 1)],
            actionOverride: state => state.ActionKey == DancerActions.ImprovisedFinish.Key
                ? OnCooldown(state, 10_000)
                : state);
        Assert.Null(dnc.Mitigation!(dncFrame, ctx, req));
    }

    /// <summary>暗骑死而不僵期间不浪费黑盾/奉献；坦克激活亲疏自行期间Personal不叠交其他减伤。</summary>
    [Fact]
    public void TankDefense_HoldsDrkSelfShieldsDuringWalkingDeadAndRespectsArmsLength()
    {
        var drk = LoadFrozenRotation("DarkKnightAI", "DarkKnightAI.dll", out _);
        var drkWalkingDead = BuildFrame(
            drk.ActionCatalog,
            JobId.DarkKnight,
            JobRole.Tank,
            100,
            new JobGaugePayload(JobGaugeKind.DarkKnight, 1, null) { DarkKnight = new DarkKnightGauge(0, false, 0, 0, default) },
            inCombat: true,
            playerHp: 20_000,
            statuses: [new StatusSnapshot(PlayerId, DarkKnightJobFacts.WalkingDeadStatus, PlayerId, 7_000, 1)]);
        var ogcdWalking = InvokeLane(drk, ResolverLane.Ogcd, drkWalkingDead, new ResolverContext(1, default));
        if (ogcdWalking.Outcome == ResolverOutcome.Execute)
        {
            Assert.NotEqual(DarkKnightActions.TheBlackestNight.Key, ogcdWalking.Intent.ActionKey);
            Assert.NotEqual(DarkKnightActions.Oblation.Key, ogcdWalking.Intent.ActionKey);
        }

        var pld = LoadFrozenRotation("PaladinAI", "PaladinAI.dll", out _);
        var pldArmsLength = BuildFrame(
            pld.ActionCatalog,
            JobId.Paladin,
            JobRole.Tank,
            100,
            new JobGaugePayload(JobGaugeKind.Paladin, 1, null) { Paladin = new PaladinGauge(0) },
            inCombat: true,
            playerHp: 45_000,
            statuses:
            [
                new StatusSnapshot(PlayerId, PaladinJobFacts.ArmsLengthStatus, PlayerId, 5_000, 1),
                new StatusSnapshot(PlayerId, PaladinJobFacts.SheltronStatus, PlayerId, 5_000, 1),
            ]);
        var pldOgcd = InvokeLane(pld, ResolverLane.Ogcd, pldArmsLength, new ResolverContext(1, default));
        if (pldOgcd.Outcome == ResolverOutcome.Execute)
        {
            Assert.NotEqual(PaladinActions.Bulwark.Key, pldOgcd.Intent.ActionKey);
            Assert.NotEqual(PaladinActions.Rampart.Key, pldOgcd.Intent.ActionKey);
        }
    }

    /// <summary>黑魔魔罩或召唤守护之光已覆盖自身时，仍应先给敌方施法源上全队昏乱。</summary>
    [Fact]
    public void CasterMitigation_SelfBarrierDoesNotBlockPartyAddle()
    {
        var req = new MitigationRequest(EnemyId, 1001u, 8_000);
        var ctx = new ResolverContext(1, default);

        var blm = LoadFrozenRotation("BlackMageAI", "BlackMageAI.dll", out _);
        var blmFrame = BuildFrame(blm.ActionCatalog, JobId.BlackMage, JobRole.MagicDps, 100,
            new JobGaugePayload(JobGaugeKind.BlackMage, 1, null) { BlackMage = new BlackMageGauge(0, 0, 0, 0, 0, 0, false, false, false, false) },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, BlackMageJobFacts.ManawardStatus, PlayerId, 12_000, 1)]);
        var blmMit = Assert.IsType<MitigationAction>(blm.Mitigation!(blmFrame, ctx, req));
        Assert.Equal(BlackMageActions.Addle.Key, blmMit.ActionKey);

        var smn = LoadFrozenRotation("SummonerAI", "SummonerAI.dll", out _);
        var smnFrame = BuildFrame(smn.ActionCatalog, JobId.Summoner, JobRole.MagicDps, 100,
            new JobGaugePayload(JobGaugeKind.Summoner, 1, null)
            {
                Summoner = new SummonerGauge(0, 0, 0, 0, false, SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle,
                    SummonerAttunement.None, false, false, false, false, false, false, false, false)
            },
            inCombat: true, statuses: [new StatusSnapshot(PlayerId, SummonerJobFacts.RadiantAegisStatus, PlayerId, 12_000, 1)]);
        var smnMit = Assert.IsType<MitigationAction>(smn.Mitigation!(smnFrame, ctx, req));
        Assert.Equal(SummonerActions.Addle.Key, smnMit.ActionKey);
    }

    /// <summary>贤者均衡激活期间：优先救治死而不僵而非65%群盾，且不再由 ACR 自身发出康复（收归宿主 AutoCleanse）。</summary>
    [Fact]
    public void SageHealing_EukrasiaPrioritizesWalkingDeadAndEsunaOverNonEmergencyGroupShield()
    {
        var sge = LoadFrozenRotation("SageAI", "SageAI.dll", out _);
        var ctx = new ResolverContext(1, default);

        static EntitySnapshot AllyEntity(ulong id, uint hp) => new(
            ObjectId: id,
            DataId: 1,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: true,
            CurrentHp: hp,
            MaxHp: 100_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            CurrentTargetObjectId: EnemyId);

        // 场景 A：3 名队友 64% 血触发群盾阈值，但 2 号暗骑处于死而不僵（应优先均衡诊断救暗骑）。
        var wdFrame = BuildFrame(
            sge.ActionCatalog,
            JobId.Sage,
            JobRole.Healer,
            100,
            new JobGaugePayload(JobGaugeKind.Sage, 1, null) { Sage = new SageGauge(2, 0, true, 15_000) },
            inCombat: true,
            canSubmitOgcd: false,
            playerHp: 64_000,
            statuses:
            [
                new StatusSnapshot(PlayerId, SageJobFacts.EukrasiaStatus, PlayerId, 15_000, 1),
                new StatusSnapshot(2, DarkKnightJobFacts.WalkingDeadStatus, 2, 5_000, 1),
            ],
            extraEntities: [AllyEntity(2, 10_000), AllyEntity(3, 64_000)],
            extraParty:
            [
                new PartyMemberSnapshot(2, 2, JobId.DarkKnight, 100, 10_000, 100_000, 10_000, 10_000, false) { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = Vector3.Zero, Role = JobRole.Tank },
                new PartyMemberSnapshot(3, 3, JobId.Monk, 100, 64_000, 100_000, 10_000, 10_000, false) { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = Vector3.Zero, Role = JobRole.MeleeDps },
            ]);
        var wdGcd = InvokeLane(sge, ResolverLane.Gcd, wdFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, wdGcd.Outcome);
        Assert.Equal(SageActions.EukrasianDiagnosis.Key, wdGcd.Intent.ActionKey);
        Assert.Equal(ActionTarget.ForObjectId(2), wdGcd.Intent.Target);

        // 场景 B：自动康复已收归宿主 AutoCleanse，SageAI 自身 GCD 决策不再发出康复。
        var esunaFrame = BuildFrame(
            sge.ActionCatalog,
            JobId.Sage,
            JobRole.Healer,
            100,
            new JobGaugePayload(JobGaugeKind.Sage, 1, null) { Sage = new SageGauge(2, 0, true, 15_000) },
            inCombat: true,
            canSubmitOgcd: false,
            playerHp: 64_000,
            statuses:
            [
                new StatusSnapshot(PlayerId, SageJobFacts.EukrasiaStatus, PlayerId, 15_000, 1),
                new StatusSnapshot(PlayerId, 18u, EnemyId, 10_000, 1) { CanDispel = true },
            ],
            extraEntities: [AllyEntity(2, 64_000), AllyEntity(3, 64_000)],
            extraParty:
            [
                new PartyMemberSnapshot(2, 2, JobId.DarkKnight, 100, 64_000, 100_000, 10_000, 10_000, false) { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = Vector3.Zero, Role = JobRole.Tank },
                new PartyMemberSnapshot(3, 3, JobId.Monk, 100, 64_000, 100_000, 10_000, 10_000, false) { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = Vector3.Zero, Role = JobRole.MeleeDps },
            ],
            hasAnyDispellableStatus: true);
        var esunaGcd = InvokeLane(sge, ResolverLane.Gcd, esunaFrame, ctx);
        Assert.True(esunaGcd.Outcome != ResolverOutcome.Execute || esunaGcd.Intent.ActionKey != SageActions.Esuna.Key);
    }

    /// <summary>绘灵法师：TemperaGrassa 命令可通过 TemperaCoat 替换变体触发；AoeDisabled 下仍允许绘制单体必打溅射技所需的生物/武器画布，且不放纯群攻。</summary>
    [Fact]
    public void Pictomancer_TemperaGrassaReplacementCommandAndAoeDisabledCombatGuard()
    {
        var pct = LoadFrozenRotation("PictomancerAI", "PictomancerAI.dll", out _);
        var cmdFrame = BuildFrame(
            pct.ActionCatalog,
            JobId.Pictomancer,
            JobRole.MagicDps,
            100,
            new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.None, PictomancerCreatureFlags.None)
            },
            inCombat: true,
            statuses: [new StatusSnapshot(PlayerId, PictomancerJobFacts.TemperaCoatStatus, PlayerId, 4_000, 1)],
            actionOverride: state =>
            {
                if (state.ActionKey == PictomancerActions.TemperaGrassa.Key)
                    return OnCooldown(state, 5_000);
                if (state.ActionKey == PictomancerActions.TemperaCoat.Key)
                    return state with { ResolvedId = PictomancerActions.TemperaGrassa.CanonicalId, IsUsable = true, IsOffCooldown = true, IsResourceSufficient = true };
                return state;
            });

        var cmdResult = pct.CommandHandlers["mit.party.tempera_grassa"](cmdFrame, new NamedCommandContext(1, default));
        Assert.Equal(NamedCommandOutcome.Execute, cmdResult.Outcome);
        Assert.Equal(PictomancerActions.TemperaCoat.Key, cmdResult.Intent.ActionKey);

        // 战中关闭 AoeDisabled 时，对应生物/武器技能均为单体必打溅射技（DealsAreaDamage），应允许正常绘制画布而不放纯群攻。
        var combatAoeDisabled = BuildFrame(
            pct.ActionCatalog,
            JobId.Pictomancer,
            JobRole.MagicDps,
            100,
            new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
            {
                Pictomancer = new PictomancerGauge(0, 0, PictomancerCanvasFlags.Landscape, PictomancerCreatureFlags.None)
            },
            inCombat: true,
            aoeDisabled: true);
        var combatGcd = InvokeLane(pct, ResolverLane.Gcd, combatAoeDisabled, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, combatGcd.Outcome);
        Assert.NotEqual(PictomancerActions.AreaRed.Key, combatGcd.Intent.ActionKey);
        Assert.NotEqual(PictomancerActions.AreaCyan.Key, combatGcd.Intent.ActionKey);
        Assert.Equal(PictomancerActions.PomMotif.Key, combatGcd.Intent.ActionKey);
    }

    /// <summary>跨职业 IsOffensiveAoe 与 DealsAreaDamage 拆分契约：纯多目标替换技受 AoeDisabled 拦截，单体必打溅射终结技放行，自身中心范围伤害脱战仍受防误开怪保护。</summary>
    [Fact]
    public void DealsAreaDamageSplit_CatalogDistinguishesPureAoeFromSingleTargetSplash()
    {
        ActionCatalogEntry[] pureAoeEntries =
        [
            PictomancerActions.AreaRed,
            PictomancerActions.AreaCyan,
            AEAssist4.Jobs.Dancer.DancerActions.Windmill,
            AEAssist4.Jobs.Warrior.WarriorActions.Overpower,
            AEAssist4.Jobs.WhiteMage.WhiteMageActions.Holy,
            AEAssist4.Jobs.Astrologian.AstrologianActions.Gravity,
            AEAssist4.Jobs.Sage.SageActions.Dyskrasia,
            AEAssist4.Jobs.Scholar.ScholarActions.ArtOfWar,
            AEAssist4.Jobs.Viper.ViperActions.SteelMaw,
            AEAssist4.Jobs.Dragoon.DragoonActions.DoomSpike,
            AEAssist4.Jobs.Machinist.MachinistActions.Spread,
            AEAssist4.Jobs.Samurai.SamuraiActions.Fuko,
        ];
        foreach (var entry in pureAoeEntries)
        {
            Assert.True(entry.IsOffensiveAoe, $"{entry.Key.Value} should be IsOffensiveAoe");
            Assert.True(entry.HasAreaDamage, $"{entry.Key.Value} should have HasAreaDamage");
            Assert.True(entry.HasOffensiveAoe(), $"{entry.Key.Value} should match HasOffensiveAoe()");
        }

        ActionCatalogEntry[] singleTargetSplashEntries =
        [
            PictomancerActions.Comet,
            AEAssist4.Jobs.Dancer.DancerActions.StandardFinish,
            AEAssist4.Jobs.Gunbreaker.GunbreakerActions.DoubleDown,
            AEAssist4.Jobs.WhiteMage.WhiteMageActions.GlareIV,
            AEAssist4.Jobs.WhiteMage.WhiteMageActions.Misery,
            AEAssist4.Jobs.WhiteMage.WhiteMageActions.Assize,
            AEAssist4.Jobs.Astrologian.AstrologianActions.EarthlyStar,
            AEAssist4.Jobs.DarkKnight.DarkKnightActions.SaltedEarth,
            AEAssist4.Jobs.Viper.ViperActions.Reawaken,
            AEAssist4.Jobs.Paladin.PaladinActions.Confiteor,
            AEAssist4.Jobs.Warrior.WarriorActions.Rend,
            AEAssist4.Jobs.Dragoon.DragoonActions.Geirskogul,
            AEAssist4.Jobs.Machinist.MachinistActions.ChainSaw,
            AEAssist4.Jobs.Samurai.SamuraiActions.OgiNamikiri,
            AEAssist4.Jobs.Sage.SageActions.Phlegma,
            AEAssist4.Jobs.Scholar.ScholarActions.BanefulImpaction,
            AEAssist4.Jobs.BlackMage.BlackMageActions.FlareStar,
            AEAssist4.Jobs.Reaper.ReaperActions.Communio,
            AEAssist4.Jobs.RedMage.RedMageActions.Verflare,
        ];
        foreach (var entry in singleTargetSplashEntries)
        {
            Assert.False(entry.IsOffensiveAoe, $"{entry.Key.Value} must not be IsOffensiveAoe");
            Assert.True(entry.DealsAreaDamage, $"{entry.Key.Value} should be DealsAreaDamage");
            Assert.True(entry.HasAreaDamage, $"{entry.Key.Value} should have HasAreaDamage");
            Assert.False(entry.HasOffensiveAoe(), $"{entry.Key.Value} must not be blocked by AoeDisabled");
            Assert.True(entry.HasAreaDamageAt(), $"{entry.Key.Value} must remain guarded out of combat");
        }

        // 自身/单体基础动作在替换形态造成单体必打溅射伤害时：不受 AoeDisabled 拦截，但脱战防误开怪可识别替换形态。
        Assert.False(AEAssist4.Jobs.Astrologian.AstrologianActions.MinorArcana.HasOffensiveAoe(AEAssist4.Jobs.Astrologian.AstrologianActions.LordOfCrownsId));
        Assert.True(AEAssist4.Jobs.Astrologian.AstrologianActions.MinorArcana.HasAreaDamageAt(AEAssist4.Jobs.Astrologian.AstrologianActions.LordOfCrownsId));
        Assert.False(AEAssist4.Jobs.Reaper.ReaperActions.Soulsow.HasOffensiveAoe(AEAssist4.Jobs.Reaper.ReaperJobFacts.HarvestMoonId));
        Assert.True(AEAssist4.Jobs.Reaper.ReaperActions.Soulsow.HasAreaDamageAt(AEAssist4.Jobs.Reaper.ReaperJobFacts.HarvestMoonId));
        Assert.False(AEAssist4.Jobs.Reaper.ReaperActions.Soulsow.HasAreaDamageAt(AEAssist4.Jobs.Reaper.ReaperJobFacts.SoulsowId));
        Assert.False(AEAssist4.Jobs.Machinist.MachinistActions.Gauss.HasOffensiveAoe(AEAssist4.Jobs.Machinist.MachinistJobFacts.DoubleCheck));
        Assert.True(AEAssist4.Jobs.Machinist.MachinistActions.Gauss.HasAreaDamageAt(AEAssist4.Jobs.Machinist.MachinistJobFacts.DoubleCheck));
    }

    /// <summary>武僧义结金兰与钐镰客神秘环在队友已开启同职业团辅时不避让，照常施放自身团辅。</summary>
    [Fact]
    public void MeleePartyBuffOverlap_MonkAndReaperDoNotHoldWhenAllyBuffActive()
    {
        var mnk = LoadFrozenRotation("MonkAI", "MonkAI.dll", out _);
        var mnkFrame = BuildFrame(
            mnk.ActionCatalog,
            JobId.Monk,
            JobRole.MeleeDps,
            100,
            new JobGaugePayload(JobGaugeKind.Monk, 1, null)
            {
                Monk = new MonkGauge(0, MonkBeastChakra.OpoOpo, MonkBeastChakra.Raptor, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
            },
            inCombat: true,
            statuses: [new StatusSnapshot(PlayerId, MonkJobFacts.BrotherhoodStatus, 2, 12_000, 1)]);
        var mnkOgcd = InvokeLane(mnk, ResolverLane.Ogcd, mnkFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, mnkOgcd.Outcome);
        Assert.Equal(MonkActions.Brotherhood.Key, mnkOgcd.Intent.ActionKey);

        var rpr = LoadFrozenRotation("ReaperAI", "ReaperAI.dll", out _);
        var rprFrame = BuildFrame(
            rpr.ActionCatalog,
            JobId.Reaper,
            JobRole.MeleeDps,
            100,
            new JobGaugePayload(JobGaugeKind.Reaper, 1, null) { Reaper = new ReaperGauge(0, 0, 0, 0, 0) },
            inCombat: true,
            statuses:
            [
                new StatusSnapshot(PlayerId, ReaperJobFacts.ArcaneCircleStatus, 2, 12_000, 1),
                new StatusSnapshot(EnemyId, ReaperJobFacts.DeathsDesignStatus, PlayerId, 20_000, 1),
            ]);
        var rprOgcd = InvokeLane(rpr, ResolverLane.Ogcd, rprFrame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, rprOgcd.Outcome);
        Assert.Equal(ReaperActions.ArcaneCircle.Key, rprOgcd.Intent.ActionKey);
    }

    /// <summary>青魔与驯兽师：同帧多条有效减伤保留最早命中时间，且 DutyState.None（野外/新月岛）下不清空已记录状态。</summary>
    [Fact]
    public void BlueMageAndBeastmaster_KeepEarliestSameFrameImpactAndSurviveDutyStateNone()
    {
        var blu = LoadFrozenRotation("BlueMageAI", "BlueMageAI.dll", out var bluFacts);
        var bluLifecycle = new LifecycleContext(1, default, named: bluFacts);
        var bluCtx = new ResolverContext(1, default, named: bluFacts);
        var bluGauge = new JobGaugePayload(JobGaugeKind.BlueMage, 1, null);

        var bluT1 = BuildFrame(blu.ActionCatalog, JobId.BlueMage, JobRole.MagicDps, 80, bluGauge, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, gcdRemainingMs: 1_500,
            actionOverride: state => state.ActionKey == BlueMageActions.Addle.Key || state.ActionKey == BlueMageActions.Swiftcast.Key
                ? OnCooldown(state, 45_000)
                : state.ActionKey == BlueMageActions.Gobskin.Key ? state with { CastTimeMs = 2_000 } : state);
        bluT1 = bluT1 with { Encounter = bluT1.Encounter with { DutyState = DutyState.None } };

        blu.Enter?.Invoke(bluLifecycle);
        blu.Update?.Invoke(bluT1, bluLifecycle);
        Assert.Null(blu.Mitigation!(bluT1, bluCtx, new MitigationRequest(EnemyId, 1001u, 8_000)));
        Assert.Null(blu.Mitigation!(bluT1, bluCtx, new MitigationRequest(EnemyId, 1002u, 18_000)));

        var bluT2 = BuildFrame(blu.ActionCatalog, JobId.BlueMage, JobRole.MagicDps, 80, bluGauge, inCombat: true,
            nowMs: 8_500, canSubmitGcd: true, canSubmitOgcd: false, gcdRemainingMs: 0,
            actionOverride: state => state.ActionKey == BlueMageActions.Gobskin.Key ? state with { CastTimeMs = 2_000 } : state);
        bluT2 = bluT2 with { Encounter = bluT2.Encounter with { DutyState = DutyState.None } };
        blu.Update?.Invoke(bluT2, bluLifecycle);
        // 若早命中 8_000 已过期（不应被 18_000 覆盖），8_500 时不应再误发 Gobskin。
        var bluT2Gcd = InvokeLane(blu, ResolverLane.Gcd, bluT2, bluCtx);
        if (bluT2Gcd.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual(BlueMageActions.Gobskin.Key, bluT2Gcd.Intent.ActionKey);

        // DutyState.None 下合法的 8_000 命中应在 5_500ms（>= 2_200ms 读条余量且 DutyState.None Observe 不重置）被保留并触发 Gobskin。
        blu.Enter?.Invoke(bluLifecycle);
        blu.Update?.Invoke(bluT1, bluLifecycle);
        Assert.Null(blu.Mitigation!(bluT1, bluCtx, new MitigationRequest(EnemyId, 1001u, 8_000)));
        var bluT1b = BuildFrame(blu.ActionCatalog, JobId.BlueMage, JobRole.MagicDps, 80, bluGauge, inCombat: true,
            nowMs: 5_500, canSubmitGcd: true, canSubmitOgcd: false, gcdRemainingMs: 0,
            actionOverride: state => state.ActionKey == BlueMageActions.Gobskin.Key ? state with { CastTimeMs = 2_000 } : state);
        bluT1b = bluT1b with { Encounter = bluT1b.Encounter with { DutyState = DutyState.None } };
        blu.Update?.Invoke(bluT1b, bluLifecycle);
        var bluGcd = InvokeLane(blu, ResolverLane.Gcd, bluT1b, bluCtx);
        Assert.Equal(ResolverOutcome.Execute, bluGcd.Outcome);
        Assert.Equal(BlueMageActions.Gobskin.Key, bluGcd.Intent.ActionKey);

        // 驯兽师：同帧先收 8_000 后收 18_000，DutyState.None 仍保留 8_000 最早命中并触发防御魔兽技。
        var bst = LoadFrozenRotation("BeastmasterAI", "BeastmasterAI.dll", out var bstFacts);
        var bstLifecycle = new LifecycleContext(1, default, named: bstFacts);
        var bstCtx = new ResolverContext(1, default, named: bstFacts);
        var bstGauge = new JobGaugePayload(JobGaugeKind.Beastmaster, 1, null)
        {
            Beastmaster = new BeastmasterGauge(0, 0, 0, 1, 0, BeastmasterAffinity.None, 0, 0, 0)
        };
        StatusSnapshot[] bstStatuses = [new StatusSnapshot(PlayerId, BeastmasterJobFacts.InstinctBeastStatus, PlayerId, 20_000, 1)];
        var bstT1 = BuildFrame(bst.ActionCatalog, JobId.Beastmaster, JobRole.MeleeDps, 50, bstGauge, inCombat: true,
            nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true, gcdRemainingMs: 1_500, statuses: bstStatuses,
            actionOverride: state => state.ActionKey == BeastmasterActions.Borrow.Key ? OnCooldown(state, 30_000) : state);
        bstT1 = bstT1 with { Encounter = bstT1.Encounter with { DutyState = DutyState.None } };
        bst.Enter?.Invoke(bstLifecycle);
        bst.Update?.Invoke(bstT1, bstLifecycle);
        Assert.Null(bst.Mitigation!(bstT1, bstCtx, new MitigationRequest(EnemyId, 1001u, 8_000)));
        Assert.Null(bst.Mitigation!(bstT1, bstCtx, new MitigationRequest(EnemyId, 1002u, 18_000)));

        var bstT2 = BuildFrame(bst.ActionCatalog, JobId.Beastmaster, JobRole.MeleeDps, 50, bstGauge, inCombat: true,
            nowMs: 6_000, canSubmitGcd: true, canSubmitOgcd: false, gcdRemainingMs: 0, statuses: bstStatuses);
        bstT2 = bstT2 with { Encounter = bstT2.Encounter with { DutyState = DutyState.None } };
        bst.Update?.Invoke(bstT2, bstLifecycle);
        var bstGcd = InvokeLane(bst, ResolverLane.Gcd, bstT2, bstCtx);
        Assert.Equal(ResolverOutcome.Execute, bstGcd.Outcome);
        Assert.Equal(BeastmasterActions.BeastTech.Key, bstGcd.Intent.ActionKey);
    }

    private static ResolverResult InvokeLane(FrozenRotation frozen, ResolverLane lane, ICombatFrame frame, IResolverContext context)
    {
        foreach (var reg in frozen.Resolvers)
        {
            if (reg.Lane != lane)
                continue;
            var result = frozen.ResolverHandlers[reg.Key](frame, context);
            if (result.Outcome != ResolverOutcome.NoDecision)
                return result;
        }

        return ResolverResult.NoDecision;
    }

    private static FrozenRotation LoadFrozenRotation(string folder, string dllName, out RotationFactStore factStore)
    {
        var dir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(dir, dllName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        factStore = new RotationFactStore(frozen.Facts, new TimelineInterpreter());
        return frozen;
    }

    private static ActionStateSnapshot OnCooldown(ActionStateSnapshot state, long cooldownRemainingMs) =>
        state with
        {
            IsUsable = false,
            IsOffCooldown = false,
            CooldownRemainingMs = cooldownRemainingMs,
            CurrentCharges = 0,
            NextChargeRemainingMs = cooldownRemainingMs
        };

    private static CombatFrame BuildFrame(
        ActionCatalog catalog,
        JobId jobId,
        JobRole role,
        byte level,
        JobGaugePayload gauge,
        bool inCombat,
        long nowMs = 5_000,
        bool canSubmitGcd = true,
        bool canSubmitOgcd = true,
        long gcdRemainingMs = 0,
        bool moving = false,
        bool holdCasts = false,
        bool aoeDisabled = false,
        bool targetInCombat = true,
        bool includeEnemy = true,
        bool isOmnidirectionalTarget = false,
        ComboSnapshot? combo = null,
        StatusSnapshot[]? statuses = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        float enemyDistanceX = 2f,
        uint playerHp = 100_000,
        EntitySnapshot[]? extraEntities = null,
        PartyMemberSnapshot[]? extraParty = null,
        bool? hasAnyDispellableStatus = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = new PlayerSnapshot(
            ObjectId: PlayerId,
            JobId: jobId,
            Level: level,
            PositionYalms: Vector3.Zero,
            FacingRadians: 0f,
            CurrentHp: playerHp,
            MaxHp: 100_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            IsMoving: moving,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsDead: false,
            InCombat: inCombat,
            CurrentTargetObjectId: includeEnemy ? EnemyId : null)
        {
            HitboxRadiusYalms = 0.5f,
            Role = role,
            Combo = combo
        };
        harness.CurrentTarget = includeEnemy ? new CurrentTargetSnapshot(EnemyId) : default;
        harness.Gauge = gauge;
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? nowMs : null, null, 1, 1, DutyState.InProgress, 1, false, true, false, level);

        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            ObjectId: PlayerId,
            DataId: 1,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0f,
            IsMoving: moving,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: inCombat,
            CurrentHp: playerHp,
            MaxHp: 100_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            CurrentTargetObjectId: includeEnemy ? EnemyId : null));

        if (includeEnemy)
        {
            harness.Entities.Add(new EntitySnapshot(
                ObjectId: EnemyId,
                DataId: 101,
                Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(enemyDistanceX, 0f, 0f),
                HitboxRadiusYalms: 0.5f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: targetInCombat,
                CurrentHp: 1_000_000,
                MaxHp: 1_000_000,
                CurrentMp: 0,
                MaxMp: 0,
                CurrentTargetObjectId: PlayerId)
            {
                IsBoss = true,
                IsOmnidirectional = isOmnidirectionalTarget
            });
        }

        if (extraEntities is { Length: > 0 })
            harness.Entities.AddRange(extraEntities);

        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, PlayerId, jobId, level, playerHp, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = Vector3.Zero,
            Role = role
        });
        if (extraParty is { Length: > 0 })
            harness.Party.AddRange(extraParty);

        harness.Statuses.Clear();
        if (statuses is { Length: > 0 })
            harness.Statuses.AddRange(statuses);

        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var index = 0; index < overridden.Length; index++)
                overridden[index] = actionOverride(overridden[index]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            AoeDisabled = aoeDisabled,
            HoldCasts = holdCasts,
            AutoMitigationEnabled = true,
            AutoTrueNorthEnabled = true,
            HasAnyDispellableStatus = hasAnyDispellableStatus ?? captured.HasAnyDispellableStatus,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: gcdRemainingMs,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: canSubmitOgcd ? 2 : 0,
                AllowedWeaves: canSubmitOgcd ? 2 : 0,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: canSubmitOgcd ? 2 : 0,
                CanSubmitGcd: canSubmitGcd,
                OgcdQueueOpen: canSubmitOgcd,
                CanSubmitOgcd: canSubmitOgcd,
                SecondHalfOpen: false,
                ClosedForCycle: false)
        };
    }
}
