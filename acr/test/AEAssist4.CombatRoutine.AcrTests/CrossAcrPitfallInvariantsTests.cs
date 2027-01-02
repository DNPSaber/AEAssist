using System.Numerics;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.BardAI.Core;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Bard;
using AEAssist4.Jobs.Beastmaster;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Jobs.BlueMage;
using AEAssist4.Jobs.Dancer;
using AEAssist4.Jobs.DarkKnight;
using AEAssist4.Jobs.Gunbreaker;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Sage;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.Summoner;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>跨职业错题集不变量与远端回归修复测试（P-11/P-12/P-19/P-20/P-21/P-22）。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class CrossAcrPitfallInvariantsTests
{
    private const ulong PlayerId = 1;
    private const ulong AllyId = 2;
    private const ulong EnemyId = 7;

    [Fact]
    public void AllFourTanksExposeStandardOverlayHotkeys()
    {
        var specs = new (string Folder, string Dll, string[] RequiredKeys)[]
        {
            ("PaladinAI", "PaladinAI.dll", ["shirk-other-tank", "mit.party.reprisal", "mit.party.divine_veil", "mit.self.rampart", "util.anti_kb", "mit.self.hallowed_ground"]),
            ("WarriorAI", "WarriorAI.dll", ["shirk-other-tank", "mit.party.reprisal", "mit.party.shake_it_off", "mit.self.rampart", "util.anti_kb", "mit.self.holmgang"]),
            ("DarkKnightAI", "DarkKnightAI.dll", ["shirk-other-tank", "mit.party.reprisal", "mit.party.dark_missionary", "mit.self.rampart", "util.anti_kb", "mit.self.living_dead"]),
            ("GunbreakerAI", "GunbreakerAI.dll", ["shirk-other-tank", "mit.party.reprisal", "mit.party.heart_of_light", "mit.self.rampart", "util.anti_kb", "mit.self.superbolide"]),
        };

        foreach (var (folder, dll, requiredKeys) in specs)
        {
            var frozen = LoadFrozenRotation(folder, dll, out _);
            var ui = Assert.IsType<RotationUi>(frozen.Ui);
            var hotkeyKeys = ui.Hotkeys.Select(h => h.Key).ToHashSet(StringComparer.Ordinal);
            var commandKeys = frozen.Commands.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);

            foreach (var key in requiredKeys)
            {
                Assert.Contains(key, hotkeyKeys);
                if (key != "shirk-other-tank")
                    Assert.Contains(key, commandKeys);
            }
        }
    }

    // 宿主按图标动作在动作目录里的目标兼容类别决定是否避开目标相关判定：
    // 所有职业带图标动作的热键都必须能在自身目录里查到对应条目，否则会退回按当前目标判定。
    [Fact]
    public void AllAcrIconHotkeysResolveCatalogActionMetadata()
    {
        var acrRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR");
        var folders = Directory.GetDirectories(acrRoot);
        Assert.Equal(24, folders.Length);

        foreach (var folderPath in folders)
        {
            var folder = Path.GetFileName(folderPath);
            var dir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
            var assemblyPath = Path.Combine(dir, folder + ".dll");
            Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
            var context = new PackageAssemblyLoadContext(assemblyPath, PackageSessionKey.Create($"pitfall-hotkeys-{folder}"));
            try
            {
                var assembly = context.ResolveManagedAssembly(new System.Reflection.AssemblyName(folder))!;
                var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
                var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
                foreach (var info in package.GetRotations())
                {
                    var frozen = package.CreateRotation(info.RotationId).Freeze();
                    try
                    {
                        var ui = frozen.Ui;
                        Assert.NotNull(ui);
                        foreach (var hotkey in ui.Hotkeys)
                        {
                            if (hotkey.IconActionId == 0)
                                continue;
                            var resolved = frozen.ActionCatalog.Entries.Any(e => e.CanonicalId == hotkey.IconActionId);
                            Assert.True(resolved, $"{folder} ({info.RotationId.Value}) hotkey '{hotkey.Key}' icon action {hotkey.IconActionId} is not in its catalog.");
                        }
                    }
                    finally
                    {
                        frozen.Dispose?.Invoke();
                        frozen.ClearDelegates();
                    }
                }
            }
            finally
            {
                context.Unload();
            }
        }
    }

    [Fact]
    public void ActionCatalogMetadata_NinKunaisBaneAreaDamage()
    {
        Assert.True(NinjaActions.TrickAttack.HasAreaDamageAt(NinjaActions.KunaisBaneId));
        Assert.False(NinjaActions.TrickAttack.HasOffensiveAoe(NinjaActions.KunaisBaneId));
    }

    [Fact]
    public void ActionCatalogMetadata_BlueMageSingleTargetSplashUsesAreaDamage()
    {
        ActionCatalogEntry[] singleTargetSplash =
        [
            BlueMageActions.WingedReprobation,
            BlueMageActions.ConvictionMarcato,
            BlueMageActions.MagicHammer,
            BlueMageActions.CandyCane,
            BlueMageActions.Tingle,
            BlueMageActions.ShockStrike,
            BlueMageActions.JKick,
        ];

        foreach (var action in singleTargetSplash)
        {
            Assert.False(action.IsOffensiveAoe, $"{action.Key} must remain usable in single-target rotation");
            Assert.True(action.DealsAreaDamage, $"{action.Key} should keep area-damage metadata");
        }
    }

    [Fact]
    public void StatusQuery_HandlesExpiredAndForeignSlotsAheadOfActiveStatus()
    {
        var statuses = new[]
        {
            new StatusSnapshot(AllyId, 158, 99, 0, 1),
            new StatusSnapshot(AllyId, 158, 88, 1_000, 1),
            new StatusSnapshot(AllyId, 158, PlayerId, 12_000, 3),
        };
        var frame = default(CombatFrame) with
        {
            Player = Player(PlayerId, JobId.WhiteMage, JobRole.Healer, 100),
            Statuses = statuses,
        };

        Assert.Equal(12_000, StatusQuery.RemainingMs(frame, AllyId, 158));
        Assert.True(StatusQuery.HasActiveStatus(frame, AllyId, 158, afterMs: 5_000));
        Assert.True(StatusQuery.HasActiveStatus(frame, AllyId, 158, out var maxRem));
        Assert.Equal(12_000, maxRem);
        Assert.True(StatusQuery.TryGetActive(frame, AllyId, 158, out var stacks, out var activeRem));
        Assert.Equal(3, stacks);
        Assert.Equal(12_000, activeRem);
        Assert.Equal(3, StatusQuery.OwnedStacks(frame, AllyId, 158));
    }

    [Fact]
    public void TankMitigationPlanner_ReprisalPendingDoesNotDumpPartyShieldOnNonStack()
    {
        var frame = BuildFrame(
            PaladinActions.Catalog,
            JobId.Paladin,
            JobRole.Tank,
            100,
            new JobGaugePayload(JobGaugeKind.Paladin, 1, null) { Paladin = new PaladinGauge(0) },
            inCombat: true,
            autoMitigationEnabled: true,
            nowMs: 5_000,
            executionHistory: new(new[] { Pending(PaladinActions.Reprisal, 5_000 - 300, targetId: EnemyId) }));

        var request = new MitigationRequest(EnemyId, 9001, 7_500)
        {
            IsMultiHit = false,
            MarkerKind = DamageMarkerKind.None
        };

        var action = TankMitigationPlanner.SelectPartyMitigation(
            frame,
            in request,
            in PaladinActions.Reprisal,
            PaladinJobFacts.ReprisalStatus,
            in PaladinActions.DivineVeil,
            [PaladinJobFacts.DivineVeilStatus]);

        Assert.Null(action);
    }

    [Fact]
    public void WhiteMage_TetraDebouncedAndTemperancePendingDoesNotDumpPlenary()
    {
        var whm = LoadFrozenRotation("WhiteMageAI", "WhiteMageAI.dll", out var facts);
        var gauge = new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new WhiteMageGauge(0, 0, 0) };
        var hurtAlly = new PartyMemberSnapshot(2, AllyId, JobId.Paladin, 100, 40_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(3f, 0f, 0f),
            Role = JobRole.Tank
        };

        var ogcdFrame = BuildFrame(
            whm.ActionCatalog, JobId.WhiteMage, JobRole.Healer, 100, gauge,
            inCombat: true, autoMitigationEnabled: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            extraParty: [hurtAlly],
            executionHistory: new(new[] { Pending(WhiteMageActions.Tetra, 4_700, targetId: AllyId) }));

        var ogcdRes = InvokeLane(whm, ResolverLane.Ogcd, ogcdFrame, ResolverCtx(facts));
        Assert.NotEqual(WhiteMageActions.Tetra.Key, ogcdRes.Intent.ActionKey);

        var mitFrame = BuildFrame(
            whm.ActionCatalog, JobId.WhiteMage, JobRole.Healer, 100, gauge,
            inCombat: true, autoMitigationEnabled: true, nowMs: 5_000,
            actionOverride: s => s.ActionKey == WhiteMageActions.Bell.Key ? OnCooldown(s, 90_000) : s,
            executionHistory: new(new[] { Pending(WhiteMageActions.Temperance, 4_750, targetId: PlayerId) }));
        var mitReq = new MitigationRequest(EnemyId, 9002, 8_000)
        {
            IsMultiHit = true,
            MarkerKind = DamageMarkerKind.MultiHitStack
        };
        var mitRes = whm.Mitigation?.Invoke(mitFrame, ResolverCtx(facts), mitReq);
        Assert.Null(mitRes);
    }

    [Fact]
    public void Sage_TaurocholePendingBlocksFallback_AndAutoMitOffSkipsKeracholeAndTaurochole()
    {
        var sge = LoadFrozenRotation("SageAI", "SageAI.dll", out var facts);
        var gauge = new JobGaugePayload(JobGaugeKind.Sage, 1, null) { Sage = new SageGauge(3, 0, false, 15_000) };
        var criticalTank = new PartyMemberSnapshot(2, AllyId, JobId.Paladin, 100, 20_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(3f, 0f, 0f),
            Role = JobRole.Tank
        };

        var pendingFrame = BuildFrame(
            sge.ActionCatalog, JobId.Sage, JobRole.Healer, 100, gauge,
            inCombat: true, autoMitigationEnabled: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            extraParty: [criticalTank],
            executionHistory: new(new[] { Pending(SageActions.Taurochole, 4_700, targetId: AllyId) }));
        var pendingRes = InvokeLane(sge, ResolverLane.Ogcd, pendingFrame, ResolverCtx(facts));
        Assert.NotEqual(SageActions.Druochole.Key, pendingRes.Intent.ActionKey);
        Assert.NotEqual(SageActions.Haima.Key, pendingRes.Intent.ActionKey);
        Assert.NotEqual(SageActions.Krasis.Key, pendingRes.Intent.ActionKey);

        var mitOffFrame = BuildFrame(
            sge.ActionCatalog, JobId.Sage, JobRole.Healer, 100, gauge,
            inCombat: true, autoMitigationEnabled: false, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            extraParty: [criticalTank]);
        var mitOffRes = InvokeLane(sge, ResolverLane.Ogcd, mitOffFrame, ResolverCtx(facts));
        Assert.Equal(SageActions.Druochole.Key, mitOffRes.Intent.ActionKey);
    }

    [Fact]
    public void Scholar_ExcogitationPendingDoesNotFallThroughToLustrate()
    {
        var sch = LoadFrozenRotation("ScholarAI", "ScholarAI.dll", out var facts);
        var gauge = new JobGaugePayload(JobGaugeKind.Scholar, 1, null) { Scholar = new ScholarGauge(3, 0, 0, ScholarDismissedFairy.None) { HasPet = true } };
        var criticalAlly = new PartyMemberSnapshot(2, AllyId, JobId.Paladin, 100, 20_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(3f, 0f, 0f),
            Role = JobRole.Tank
        };

        var frame = BuildFrame(
            sch.ActionCatalog, JobId.Scholar, JobRole.Healer, 100, gauge,
            inCombat: true, autoMitigationEnabled: true, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            extraParty: [criticalAlly],
            executionHistory: new(new[] { Pending(ScholarActions.Excogitation, 4_700, targetId: AllyId) }));

        var res = InvokeLane(sch, ResolverLane.Ogcd, frame, ResolverCtx(facts));
        Assert.NotEqual(ScholarActions.Lustrate.Key, res.Intent.ActionKey);
    }

    [Fact]
    public void Astrologian_LordOfCrownsSkipsWhenTargetOutside20yAndFiresInside()
    {
        var ast = LoadFrozenRotation("AstrologianAI", "AstrologianAI.dll", out var facts);
        var gauge = new JobGaugePayload(JobGaugeKind.Astrologian, 1, null)
        {
            Astrologian = new AstrologianGauge(AstrologianCard.None, AstrologianCard.None, AstrologianCard.None, AstrologianCard.Lord, AstrologianDraw.Astral)
        };

        ActionStateSnapshot AstOverride(ActionStateSnapshot s) =>
            s.ActionKey == AstrologianActions.MinorArcana.Key
                ? s with { ResolvedId = AstrologianActions.LordOfCrownsId }
                : (s.ActionKey == AstrologianActions.Divination.Key
                    || s.ActionKey == AstrologianActions.Lightspeed.Key
                    || s.ActionKey == AstrologianActions.AstralDraw.Key
                    || s.ActionKey == AstrologianActions.PlayI.Key
                    || s.ActionKey == AstrologianActions.Oracle.Key
                    || s.ActionKey == AstrologianActions.EarthlyStar.Key
                    ? OnCooldown(s, 100_000)
                    : s);

        var farFrame = BuildFrame(
            ast.ActionCatalog, JobId.Astrologian, JobRole.Healer, 100, gauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            enemyDistanceX: 22f,
            statuses: [new StatusSnapshot(PlayerId, AstrologianJobFacts.DivinationStatus, PlayerId, 15_000, 1)],
            actionOverride: AstOverride);
        var farRes = InvokeLane(ast, ResolverLane.Ogcd, farFrame, ResolverCtx(facts));
        Assert.NotEqual(AstrologianActions.MinorArcana.Key, farRes.Intent.ActionKey);

        var nearFrame = BuildFrame(
            ast.ActionCatalog, JobId.Astrologian, JobRole.Healer, 100, gauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            enemyDistanceX: 18f,
            statuses: [new StatusSnapshot(PlayerId, AstrologianJobFacts.DivinationStatus, PlayerId, 15_000, 1)],
            actionOverride: AstOverride);
        var nearRes = InvokeLane(ast, ResolverLane.Ogcd, nearFrame, ResolverCtx(facts));
        Assert.Equal(AstrologianActions.MinorArcana.Key, nearRes.Intent.ActionKey);
    }

    [Fact]
    public void Dancer_ImprovisationRespectsAutoMitigationOff()
    {
        var dnc = LoadFrozenRotation("DancerAI", "DancerAI.dll", out var facts);
        var gauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new DancerGauge(0, 0, 0, false, 0) };
        var frame = BuildFrame(
            dnc.ActionCatalog, JobId.Dancer, JobRole.RangedDps, 100, gauge,
            inCombat: true, autoMitigationEnabled: false, includeEnemy: false,
            canSubmitGcd: false, canSubmitOgcd: true, nowMs: 5_000);

        var res = InvokeLane(dnc, ResolverLane.Ogcd, frame, ResolverCtx(facts));
        Assert.NotEqual(DancerActions.Improvisation.Key, res.Intent.ActionKey);

        var activeFrame = BuildFrame(
            dnc.ActionCatalog, JobId.Dancer, JobRole.RangedDps, 100, gauge,
            inCombat: true, autoMitigationEnabled: false,
            canSubmitGcd: false, canSubmitOgcd: true, nowMs: 5_000,
            statuses: [new StatusSnapshot(PlayerId, DancerJobFacts.ImprovisationStatus, PlayerId, 12_000, 1)]);
        var activeRes = InvokeLane(dnc, ResolverLane.Ogcd, activeFrame, ResolverCtx(facts));
        Assert.NotEqual(DancerActions.ImprovisedFinish.Key, activeRes.Intent.ActionKey);
    }

    [Fact]
    public void Summoner_AddlePendingDoesNotFallThroughToRadiantAegis()
    {
        var smn = LoadFrozenRotation("SummonerAI", "SummonerAI.dll", out var facts);
        var gauge = new JobGaugePayload(JobGaugeKind.Summoner, 1, null)
        {
            Summoner = new SummonerGauge(0, 0, 0, 0, false, SummonerPet.Carbuncle, SummonerPetGlam.None, SummonerAttunement.None, false, false, false, false, false, false, false, false) { HasPet = true }
        };
        var frame = BuildFrame(
            smn.ActionCatalog, JobId.Summoner, JobRole.MagicDps, 100, gauge,
            inCombat: true, autoMitigationEnabled: true, nowMs: 5_000,
            executionHistory: new(new[] { Pending(SummonerActions.Addle, 4_700, targetId: EnemyId) }));
        var req = new MitigationRequest(EnemyId, 9003, 7_500);
        Assert.Null(smn.Mitigation?.Invoke(frame, ResolverCtx(facts), req));
    }

    [Fact]
    public void TankPersonal_PerActionDebounceBlocksDuplicateShortCooldown()
    {
        var gnb = LoadFrozenRotation("GunbreakerAI", "GunbreakerAI.dll", out var gnbFacts);
        var gnbFrame = BuildFrame(
            gnb.ActionCatalog, JobId.Gunbreaker, JobRole.Tank, 100,
            new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new GunbreakerGauge(0, 0) },
            inCombat: true, autoMitigationEnabled: true, playerHp: 60_000, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            actionOverride: s => s.ActionKey == GunbreakerActions.Aurora.Key ? OnCooldown(s, 30_000) : s,
            executionHistory: new(new[] { Pending(GunbreakerActions.HeartOfStone, 4_700, targetId: PlayerId) }));
        var gnbRes = InvokeLane(gnb, ResolverLane.Ogcd, gnbFrame, ResolverCtx(gnbFacts));
        Assert.NotEqual(GunbreakerActions.HeartOfStone.Key, gnbRes.Intent.ActionKey);

        var war = LoadFrozenRotation("WarriorAI", "WarriorAI.dll", out var warFacts);
        var warFrame = BuildFrame(
            war.ActionCatalog, JobId.Warrior, JobRole.Tank, 100,
            new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new WarriorGauge(0) },
            inCombat: true, autoMitigationEnabled: true, playerHp: 60_000, nowMs: 5_000,
            canSubmitGcd: false, canSubmitOgcd: true,
            executionHistory: new(new[] { Pending(WarriorActions.Intuition, 4_700, targetId: PlayerId) }));
        var warRes = InvokeLane(war, ResolverLane.Ogcd, warFrame, ResolverCtx(warFacts));
        Assert.NotEqual(WarriorActions.Intuition.Key, warRes.Intent.ActionKey);
    }

    [Fact]
    public void Paladin_DivineMightHeldBehindSupplicationInMeleeFiller()
    {
        var pld = LoadFrozenRotation("PaladinAI", "PaladinAI.dll", out var facts);
        var frame = BuildFrame(
            pld.ActionCatalog, JobId.Paladin, JobRole.Tank, 100,
            new JobGaugePayload(JobGaugeKind.Paladin, 1, null) { Paladin = new PaladinGauge(0) },
            inCombat: true, nowMs: 5_000, enemyDistanceX: 2f,
            statuses:
            [
                new StatusSnapshot(PlayerId, PaladinJobFacts.DivineMightStatus, PlayerId, 25_000, 1),
                new StatusSnapshot(PlayerId, PaladinJobFacts.SupplicationReadyStatus, PlayerId, 25_000, 1),
            ],
            actionOverride: s =>
                s.ActionKey == PaladinActions.FightOrFlight.Key
                || s.ActionKey == PaladinActions.Confiteor.Key
                || s.ActionKey == PaladinActions.BladeOfFaith.Key
                || s.ActionKey == PaladinActions.BladeOfTruth.Key
                || s.ActionKey == PaladinActions.BladeOfValor.Key
                || s.ActionKey == PaladinActions.BladeOfHonor.Key
                || s.ActionKey == PaladinActions.Requiescat.Key
                || s.ActionKey == PaladinActions.GoringBlade.Key
                || s.ActionKey == PaladinActions.Sepulchre.Key
                    ? OnCooldown(s, 40_000)
                    : s);

        var res = InvokeLane(pld, ResolverLane.Gcd, frame, ResolverCtx(facts));
        Assert.Equal(PaladinActions.Supplication.Key, res.Intent.ActionKey);
    }

    [Fact]
    public void Gunbreaker_CanProtectAllyWithCorundumRespectsTargetDebounce()
    {
        var gnb = LoadFrozenRotation("GunbreakerAI", "GunbreakerAI.dll", out var facts);
        var coTank = new PartyMemberSnapshot(2, AllyId, JobId.Paladin, 100, 80_000, 100_000, 10_000, 10_000, false)
        {
            IsTargetable = true,
            HitboxRadiusYalms = 0.5f,
            PositionYalms = new Vector3(3f, 0f, 0f),
            Role = JobRole.Tank
        };
        var frame = BuildFrame(
            gnb.ActionCatalog, JobId.Gunbreaker, JobRole.Tank, 100,
            new JobGaugePayload(JobGaugeKind.Gunbreaker, 1, null) { Gunbreaker = new GunbreakerGauge(0, 0) },
            inCombat: true, autoMitigationEnabled: true, nowMs: 5_000,
            extraParty: [coTank],
            executionHistory: new(new[] { Pending(GunbreakerActions.HeartOfStone, 4_700, targetId: AllyId) }));
        var req = new MitigationRequest(EnemyId, 9004, 7_500)
        {
            TargetObjectId = AllyId,
            MarkerKind = DamageMarkerKind.TankBuster
        };
        var mit = gnb.TankBusterMitigation?.Invoke(frame, ResolverCtx(facts), req);
        Assert.Null(mit);
    }

    [Fact]
    public void HealerSelfCircle_BlueMageUltravibrationExcludesPlayerHitbox()
    {
        var blu = LoadFrozenRotation("BlueMageAI", "BlueMageAI.dll", out var facts);
        // 玩家半径 0.5 + 敌人半径 0.5 + 超振动半径 6.0：中心距离 6.8 时 HitboxDistance = 5.8 <= 6，但自身圆距离 = 6.3 > 6（不应触发）。
        var frozenMob = new EntitySnapshot(
            ObjectId: EnemyId, DataId: 201, Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(6.8f, 0f, 0f), HitboxRadiusYalms: 0.5f, FacingRadians: 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: 500_000, MaxHp: 500_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: PlayerId);

        var frame = BuildFrame(
            blu.ActionCatalog, JobId.BlueMage, JobRole.MagicDps, 80,
            default, inCombat: true, includeEnemy: false, extraEntities: [frozenMob],
            statuses: [new StatusSnapshot(EnemyId, BlueMageJobFacts.DeepFreezeStatus, PlayerId, 5_000, 1)]);

        var res = InvokeLane(blu, ResolverLane.Gcd, frame, ResolverCtx(facts));
        Assert.NotEqual(BlueMageActions.Ultravibration.Key, res.Intent.ActionKey);
    }

    [Fact]
    public void Bard_AoeDisabledDoesNotSkipPrimaryDotOnLargeTrashPack()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
        world.SetCurrentTarget(EnemyId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, EnemyId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(PlayerId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0,
                false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null), "SimPlayer"),
            new(Trash(EnemyId, 5f), "Primary"),
            new(Trash(11, 2f), "Trash1"),
            new(Trash(12, 3f), "Trash2"),
            new(Trash(13, 3.5f), "Trash3"),
            new(Trash(14, 4f), "Trash4"),
        ]);
        world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 8_000, IsDungeon = true, InBossBattle = false, IsHighEndDuty = false });
        world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1,
            new BardGauge(BardSong.WanderersMinuet, 30_000, 0, 0, BardCoda.None, BardCoda.None, BardCoda.None)));
        world.DeclareRange(BardActionTable.BardDefaults);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        publisher.ConfigureActions([.. BardActions.Catalog.Entries.Select(static e => new ActionSamplerEntry(
            e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution))]);

        var entry = new BardAiRotationEntry();
        var control = new BardControl();
        var res = ResolverResult.NoDecision;
        Assert.True(publisher.TryPublish(frame =>
        {
            var openFrame = frame with
            {
                AoeDisabled = true,
                ExecutionWindow = new ExecutionWindow(1, 2_500, 0, 500, 0, 50, 100, 600, 2, 2, 0, 0, 0, 2, true, true, true, false, false)
            };
            res = entry.ResolveGcd(openFrame, null, control);
        }));
        Assert.Equal(BardActions.EntryOf(BardAction.Stormbite).Key, res.Intent.ActionKey);
    }

    private static EntitySnapshot Trash(ulong id, float x) => new(
        ObjectId: id, DataId: 300, Category: CombatEntityCategory.Hostile,
        PositionYalms: new Vector3(x, 0f, 0f), HitboxRadiusYalms: 0.5f, FacingRadians: 0f,
        IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
        IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
        CurrentHp: 500_000, MaxHp: 500_000, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: PlayerId);

    private static ExecutionHistoryEntry Pending(ActionCatalogEntry action, long atMs, ulong targetId) =>
        new(1, new AttemptId(1, 1), null, action.Key, action.CanonicalId,
            1, targetId, null, atMs, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);

    private static PlayerSnapshot Player(ulong id, JobId jobId, JobRole role, byte level) =>
        new(id, jobId, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, false, false, null, null, false, true, EnemyId)
        {
            HitboxRadiusYalms = 0.5f,
            Role = role,
        };

    private static ResolverContext ResolverCtx(RotationFactStore facts) => new(1, default, named: facts);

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
        var info = package.GetRotations()[0];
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
        bool aoeDisabled = false,
        bool autoMitigationEnabled = true,
        bool includeEnemy = true,
        bool isDungeon = false,
        bool inBossBattle = true,
        float enemyDistanceX = 2f,
        uint playerHp = 100_000,
        StatusSnapshot[]? statuses = null,
        EntitySnapshot[]? extraEntities = null,
        PartyMemberSnapshot[]? extraParty = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null,
        ExecutionHistory? executionHistory = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = nowMs };
        harness.Player = Player(PlayerId, jobId, role, level) with
        {
            CurrentHp = playerHp,
            InCombat = inCombat,
            CurrentTargetObjectId = includeEnemy ? EnemyId : null,
        };
        harness.CurrentTarget = includeEnemy ? new CurrentTargetSnapshot(EnemyId) : default;
        harness.Gauge = gauge;
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? nowMs : null, null, 1, 1, DutyState.InProgress, 1, isDungeon, inBossBattle, false, level);

        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            ObjectId: PlayerId, DataId: 1, Category: CombatEntityCategory.Friendly,
            PositionYalms: Vector3.Zero, HitboxRadiusYalms: 0.5f, FacingRadians: 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: true, IsHostile: false, IsDead: false, InCombat: inCombat,
            CurrentHp: playerHp, MaxHp: 100_000, CurrentMp: 10_000, MaxMp: 10_000,
            CurrentTargetObjectId: includeEnemy ? EnemyId : null));

        if (includeEnemy)
        {
            harness.Entities.Add(new EntitySnapshot(
                ObjectId: EnemyId, DataId: 101, Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(enemyDistanceX, 0f, 0f), HitboxRadiusYalms: 0.5f, FacingRadians: 0f,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
                CurrentHp: 1_000_000, MaxHp: 1_000_000, CurrentMp: 0, MaxMp: 0,
                CurrentTargetObjectId: PlayerId)
            {
                IsBoss = inBossBattle,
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
            AutoMitigationEnabled = autoMitigationEnabled,
            AutoTrueNorthEnabled = true,
            ExecutionHistory = executionHistory ?? captured.ExecutionHistory,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: canSubmitGcd ? 0 : 1_500,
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

    [Fact]
    public void PermanentStatusesWithZeroRemainingMsAreDetectedAcrossAcrsWhileTimedExpiryHolds()
    {
        // 1. 武僧：HasStatus 走 FrameQuery.HasOwnedPlayerStatus，RemainingMs == 0（含切图哨兵来源）时仍识别形态。
        var mnk = LoadFrozenRotation("MonkAI", "MonkAI.dll", out var mnkFacts);
        var mnkGauge = new JobGaugePayload(JobGaugeKind.Monk, 1, null)
        {
            Monk = new MonkGauge(0, MonkBeastChakra.None, MonkBeastChakra.None, MonkBeastChakra.None, MonkNadi.None, 0, 0, 0, 0)
        };
        var mnkFrame = BuildFrame(
            mnk.ActionCatalog, JobId.Monk, JobRole.MeleeDps, 100, mnkGauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new StatusSnapshot(PlayerId, MonkJobFacts.CoeurlFormStatus, 0xE0000000UL, 0L, 1) { IsPermanent = true }]);
        var mnkGcd = InvokeLane(mnk, ResolverLane.Gcd, mnkFrame, ResolverCtx(mnkFacts));
        Assert.Equal(ResolverOutcome.Execute, mnkGcd.Outcome);
        Assert.True(mnkGcd.Intent.ActionKey == MonkActions.Demolish.Key || mnkGcd.Intent.ActionKey == MonkActions.SnapPunch.Key,
            $"Expected Coeurl GCD when CoeurlFormStatus has RemainingMs == 0, got {mnkGcd.Intent.ActionKey.Value}");

        // 2. 舞者：即兴表演状态 RemainingMs == 0 时，命令优先切即兴表演结束，且 oGCD 填充规则不重复开即兴表演。
        var dnc = LoadFrozenRotation("DancerAI", "DancerAI.dll", out var dncFacts);
        var dncGauge = new JobGaugePayload(JobGaugeKind.Dancer, 1, null) { Dancer = new DancerGauge(0, 0, 0, false, 0) };
        var dncImprovZero = BuildFrame(
            dnc.ActionCatalog, JobId.Dancer, JobRole.RangedDps, 100, dncGauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: false, canSubmitOgcd: true,
            statuses: [new StatusSnapshot(PlayerId, DancerJobFacts.ImprovisationStatus, PlayerId, 0L, 1) { IsPermanent = true }]);
        var improvCmd = dnc.CommandHandlers["mit.party.improvisation"](dncImprovZero, new NamedCommandContext(1, default));
        Assert.Equal(NamedCommandOutcome.Execute, improvCmd.Outcome);
        Assert.Equal(DancerActions.ImprovisedFinish.Key, improvCmd.Intent.ActionKey);

        // 3. 贤者：均衡状态（2606）RemainingMs == 0 且量谱标志未同步时，仍能识别为均衡已激活（不再重复按均衡）。
        var sge = LoadFrozenRotation("SageAI", "SageAI.dll", out var sgeFacts);
        var sgeGauge = new JobGaugePayload(JobGaugeKind.Sage, 1, null) { Sage = new SageGauge(0, 0, false, 15_000) };
        var sgeFrame = BuildFrame(
            sge.ActionCatalog, JobId.Sage, JobRole.Healer, 100, sgeGauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses:
            [
                new StatusSnapshot(PlayerId, SageJobFacts.EukrasiaStatus, PlayerId, 0L, 1) { IsPermanent = true },
                new StatusSnapshot(PlayerId, SageJobFacts.KardiaStatus, PlayerId, 0L, 1) { IsPermanent = true },
                new StatusSnapshot(PlayerId, SageJobFacts.KardionStatus, PlayerId, 0L, 1) { IsPermanent = true },
            ]);
        var sgeGcd = InvokeLane(sge, ResolverLane.Gcd, sgeFrame, ResolverCtx(sgeFacts));
        Assert.Equal(ResolverOutcome.Execute, sgeGcd.Outcome);
        Assert.NotEqual(SageActions.Eukrasia.Key, sgeGcd.Intent.ActionKey);

        // 4. 基础职业咒术师（Thaumaturge）：常驻云砧（3870）RemainingMs == 0 时必须正常施放闪雷，不可跳过 DoT。
        var thm = LoadFrozenRotationById("BaseClassAI", "BaseClassAI.dll", "ai.thm", out var thmFacts);
        var thmGauge = new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new BlackMageGauge(0, 0, 1, 0, 0, 15_000, false, false, false, false)
        };
        var thmFrame = BuildFrame(
            thm.ActionCatalog, JobId.Thaumaturge, JobRole.MagicDps, 30, thmGauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new StatusSnapshot(PlayerId, BlackMageJobFacts.ThunderheadStatus, PlayerId, 0L, 1) { IsPermanent = true }]);
        var thmGcd = InvokeLane(thm, ResolverLane.Gcd, thmFrame, ResolverCtx(thmFacts));
        Assert.Equal(ResolverOutcome.Execute, thmGcd.Outcome);
        Assert.Equal(BlackMageActions.Thunder.Key, thmGcd.Intent.ActionKey);

        // 5. 召唤师：风神奥义（GarudasFavorStatus）RemainingMs == 0 且以太余量充足时，移动中仍应保留螺旋气流（HoldForSlipstream），绝不提前切下一蛮神。
        var smn = LoadFrozenRotation("SummonerAI", "SummonerAI.dll", out var smnFacts);
        var smnGauge = new JobGaugePayload(JobGaugeKind.Summoner, 1, null)
        {
            Summoner = new SummonerGauge(0, 0, 0, 12_000, true,
                SummonerPet.Carbuncle, SummonerPetGlam.Carbuncle, SummonerAttunement.Garuda,
                IsBahamutReady: false, IsPhoenixReady: false,
                IsIfritReady: true, IsTitanReady: true, IsGarudaReady: false,
                IsIfritAttuned: false, IsTitanAttuned: false, IsGarudaAttuned: true)
        };
        var smnFrame = BuildFrame(
            smn.ActionCatalog, JobId.Summoner, JobRole.MagicDps, 100, smnGauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new StatusSnapshot(PlayerId, SummonerJobFacts.GarudasFavorStatus, PlayerId, 0L, 1) { IsPermanent = true }],
            actionOverride: state => state.ActionKey.Value switch
            {
                "slipstream" => state with { CastTimeMs = 3_000 },
                "summon-ruby" or "summon-topaz" or "ruin" => state,
                _ => OnCooldown(state, 40_000)
            });
        var smnMoving = smnFrame with { Player = smnFrame.Player with { IsMoving = true } };
        var smnHoldRes = InvokeLane(smn, ResolverLane.Gcd, smnMoving, ResolverCtx(smnFacts));
        Assert.NotEqual(SummonerActions.SummonTopaz.Key, smnHoldRes.Intent.ActionKey);
        Assert.NotEqual(SummonerActions.SummonRuby.Key, smnHoldRes.Intent.ActionKey);
        var smnStationaryRes = InvokeLane(smn, ResolverLane.Gcd, smnFrame, ResolverCtx(smnFacts));
        Assert.Equal(ResolverOutcome.Execute, smnStationaryRes.Outcome);
        Assert.Equal(SummonerActions.Slipstream.Key, smnStationaryRes.Intent.ActionKey);

        // 6. 定时增益（黑魔即刻咏唱 SwiftcastStatus）在 RemainingMs == 0 时仍按 #362 视为已过期，移动中不得误判为瞬发炽炎。
        var blm = LoadFrozenRotation("BlackMageAI", "BlackMageAI.dll", out var blmFacts);
        var blmGauge = new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new BlackMageGauge(0, 0, 3, 3, 0, 20_000, false, false, true, true)
        };
        var blmMovingExpiredSwift = BuildFrame(
            blm.ActionCatalog, JobId.BlackMage, JobRole.MagicDps, 100, blmGauge,
            inCombat: true, nowMs: 5_000, canSubmitGcd: true, canSubmitOgcd: false,
            statuses: [new StatusSnapshot(PlayerId, BlackMageJobFacts.SwiftcastStatus, PlayerId, 0L, 1)],
            actionOverride: state => state.ActionKey.Value switch
            {
                "fire-iv" or "blizzard-iv" => state with { CastTimeMs = 2_000 },
                "despair" => state with { CastTimeMs = 3_000 },
                "fire-iii" or "blizzard-iii" => state with { CastTimeMs = 3_500 },
                "swiftcast" or "triplecast" => OnCooldown(state, 30_000),
                _ => state
            });
        blmMovingExpiredSwift = blmMovingExpiredSwift with { Player = blmMovingExpiredSwift.Player with { IsMoving = true } };
        var blmRes = InvokeLane(blm, ResolverLane.Gcd, blmMovingExpiredSwift, ResolverCtx(blmFacts));
        Assert.NotEqual(BlackMageActions.FireIV.Key, blmRes.Intent.ActionKey);
    }

    [Fact]
    public void AllAcrSourcesAvoidFragileRemainingMsPresencePatternsAndPermanentHasActiveStatus()
    {
        var acrSrcRoot = Path.Combine(RepositoryRoots.Find(), "src");
        Assert.True(Directory.Exists(acrSrcRoot), $"ACR source root not found: {acrSrcRoot}");

        HashSet<string> permanentStatusNames = new(StringComparer.Ordinal)
        {
            "ThunderheadStatus", "FirestarterStatus", "CircleOfPowerStatus",
            "MightyGuardStatus",
            "ClosedPositionStatus", "EspritStatus", "DancePartnerStatus",
            "GritStatus", "RoyalGuardStatus", "IronWillStatus", "DefianceStatus",
            "HideStatus",
            "Subtractive", "Monochrome",
            "SoulsowStatus",
            "EukrasiaStatus", "KardiaStatus", "KardionStatus",
            "IfritsFavorStatus", "GarudasFavorStatus", "TitansFavorStatus", "CrimsonStrikeReadyStatus"
        };

        var ct = TestContext.Current.CancellationToken;
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var violations = new List<string>();
        foreach (var filePath in Directory.EnumerateFiles(acrSrcRoot, "*.cs", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(acrSrcRoot, filePath).Replace('\\', '/');
            if (rel.StartsWith("obj/", StringComparison.OrdinalIgnoreCase)
                || rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase)
                || rel.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                || rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(filePath), parseOptions, cancellationToken: ct);
            var root = tree.GetRoot(ct);

            // 1. 禁止在任何 ACR 源码中使用 `{ RemainingMs: null or > 0 }` 脆弱存在性模式（应使用 FrameQuery.HasPlayerStatus / StatusQuery.TryGetActive）。
            foreach (var sub in root.DescendantNodes().OfType<SubpatternSyntax>())
            {
                if (sub.NameColon?.Name.Identifier.ValueText == "RemainingMs"
                    && sub.Pattern.ToString().Contains("null or > 0", StringComparison.Ordinal))
                {
                    var line = sub.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    violations.Add($"{rel}:{line} uses fragile '{{ RemainingMs: null or > 0 }}' presence check");
                }
            }

            // 2. 禁止任意职业的 HasStatus(...) 辅助方法用 OwnedStatusRemaining(...) > 0 / is > 0 实现。
            foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (method.Identifier.ValueText != "HasStatus")
                    continue;
                var body = method.ExpressionBody?.Expression.ToString() ?? method.Body?.ToString() ?? string.Empty;
                if (body.Contains("OwnedStatusRemaining", StringComparison.Ordinal)
                    && (body.Contains("> 0", StringComparison.Ordinal) || body.Contains("is > 0", StringComparison.Ordinal)))
                {
                    var line = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    violations.Add($"{rel}:{line} implements HasStatus via OwnedStatusRemaining > 0");
                }
            }

            // 3. 禁止对已知常驻状态调用 3 参 StatusQuery.HasActiveStatus（默认 afterMs=0 要求 RemainingMs > 0，会漏判真机 0ms 常驻状态）。
            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasActiveStatus" } member)
                    continue;
                if (!member.Expression.ToString().EndsWith("StatusQuery", StringComparison.Ordinal))
                    continue;
                if (invocation.ArgumentList.Arguments.Count != 3)
                    continue;
                var statusArg = invocation.ArgumentList.Arguments[2].Expression.ToString();
                var dotIdx = statusArg.LastIndexOf('.');
                var ident = dotIdx >= 0 ? statusArg[(dotIdx + 1)..] : statusArg;
                if (permanentStatusNames.Contains(ident))
                {
                    var line = invocation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    violations.Add($"{rel}:{line} calls StatusQuery.HasActiveStatus on permanent status '{ident}'");
                }
            }
        }

        Assert.Empty(violations);
    }

    private static FrozenRotation LoadFrozenRotationById(string folder, string dllName, string rotationId, out RotationFactStore factStore)
    {
        var dir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(dir, dllName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = package.GetRotations().Single(r => r.RotationId.Value == rotationId);
        var frozen = package.CreateRotation(info.RotationId).Freeze();
        factStore = new RotationFactStore(frozen.Facts, new TimelineInterpreter());
        return frozen;
    }
}
