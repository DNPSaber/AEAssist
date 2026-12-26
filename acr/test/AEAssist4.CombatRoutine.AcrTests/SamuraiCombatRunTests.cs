using System.Numerics;
using System.Runtime.Loader;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using MemActionKind = AEAssist4.Framework.MemApi.NativeActionKind;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>通过宿主动态加载武士职业定义与 ACR，验证连击、三闪居合、天道/燕回返、团伤减伤与命令控制面。</summary>
[Collection("CoreLogger Dalamud sink")]
public sealed class SamuraiCombatRunTests
{
    private const ulong Enemy = 10;
    private const string PackageFolder = "SamuraiAI";
    private const string RotationKey = "AEAssist.ACR.SamuraiAI::ai.sam";

    private const uint HakazeId = 7477;
    private const uint JinpuId = 7478;
    private const uint ShifuId = 7479;
    private const uint YukikazeId = 7480;
    private const uint GekkoId = 7481;
    private const uint KashaId = 7482;
    private const uint FugaId = 7483;
    private const uint MangetsuId = 7484;
    private const uint OkaId = 7485;
    private const uint EnpiId = 7486;
    private const uint MidareSetsugekkaId = 7487;
    private const uint TenkaGokenId = 7488;
    private const uint HiganbanaId = 7489;
    private const uint ShintenId = 7490;
    private const uint KyutenId = 7491;
    private const uint GyotenId = 7492;
    private const uint HagakureId = 7495;
    private const uint GurenId = 7496;
    private const uint ThirdEyeId = 7498;
    private const uint MeikyoShisuiId = 7499;
    private const uint ArmsLengthId = 7548;
    private const uint FeintId = 7549;
    private const uint TrueNorthId = 7546;
    private const uint SeneiId = 16481;
    private const uint IkishotenId = 16482;
    private const uint KaeshiGokenId = 16485;
    private const uint KaeshiSetsugekkaId = 16486;
    private const uint ShohaId = 16487;
    private const uint FukoId = 25780;
    private const uint OgiNamikiriId = 25781;
    private const uint KaeshiNamikiriId = 25782;
    private const uint TengentsuId = 36962;
    private const uint GyofuId = 36963;
    private const uint ZanshinId = 36964;
    private const uint TendoGokenId = 36965;
    private const uint TendoSetsugekkaId = 36966;
    private const uint TendoKaeshiGokenId = 36967;
    private const uint TendoKaeshiSetsugekkaId = 36968;

    private const uint HiganbanaStatus = 1228;
    private const uint MeditateStatus = 1231;
    private const uint FugetsuStatus = 1298;
    private const uint FukaStatus = 1299;
    private const uint FeintStatus = 1195;

    [Theory]
    [InlineData(93, 120_000)]
    [InlineData(94, 60_000)]
    public void EnhancedHissatsuShortensTheSharedCooldown(byte level, int cooldownMs)
    {
        var actions = JobCatalog.For(JobId.Samurai)!.World.ActionsForLevel(level);
        var guren = actions.Single(a => a.ActionId == GurenId);
        var senei = actions.Single(a => a.ActionId == SeneiId);
        Assert.NotNull(guren.RecastGroup);
        Assert.Equal(guren.RecastGroup, senei.RecastGroup);
        Assert.Equal((float)cooldownMs, guren.RecastMs);
        Assert.Equal((float)cooldownMs, senei.RecastMs);
    }

    [Fact]
    public void StrongIaijutsuAndNamikiriGuaranteeCriticalHitsAtTheirSimulatedLevels()
    {
        var world = JobCatalog.For(JobId.Samurai)!.World;
        (byte Level, uint Id)[] guaranteed =
        [
            (30, MidareSetsugekkaId),
            (74, KaeshiSetsugekkaId),
            (90, OgiNamikiriId),
            (90, KaeshiNamikiriId),
            (100, TendoSetsugekkaId),
            (100, TendoKaeshiSetsugekkaId)
        ];
        foreach (var level in new byte[] { 29, 30, 49, 50, 73, 74, 89, 90, 99, 100 })
        {
            var actions = world.ActionsForLevel(level);
            Assert.Equal(guaranteed.Where(action => action.Level <= level).Select(action => action.Id).Order(),
                actions.Where(action => action.GuaranteedCriticalHit).Select(action => action.ActionId).Order());
            Assert.DoesNotContain(actions, action => action.GuaranteedCriticalDirectHit);
        }
    }

    [Fact]
    public void TsubameReadyStatusOgiCastTimeAndPotionAreModeled()
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        Assert.Equal(3852u, AEAssist4.Jobs.Samurai.SamuraiJobFacts.KaeshiGokenReadyStatus);
        Assert.Equal(4216u, AEAssist4.Jobs.Samurai.SamuraiJobFacts.TsubameGaeshiReadyStatus);

        var ogiSpec = Assert.Single(pack.World.ActionsForLevel(100), a => a.ActionId == OgiNamikiriId);
        Assert.Equal(1300L, ogiSpec.CastMs);

        var world = World(level: 74);
        world.SetHitRates(new(0, 1.4, 0, 1.25));
        var self = ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        var enemy = ResolvedActionTarget.ForObjectId(Enemy);
        world.SetGauge(new(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new(0, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None)
        });

        Assert.True(world.TryUseAction(MidareSetsugekkaId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        world.Advance(2_600);
        Assert.True(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
        Assert.True(world.TryGetStatus(4216u, (uint)world.Player.ObjectId, out var tsubameRemaining));
        Assert.InRange(tsubameRemaining, 27_000, 30_000);

        Assert.True(world.TryUseAction(KaeshiSetsugekkaId, MemActionKind.Action, enemy).Succeeded, world.LastFailureReason);
        Assert.True(world.LastDamageWasCritical);
        Assert.False(world.LastDamageWasDirectHit);
        Assert.False(world.TryGetStatus(4216u, (uint)world.Player.ObjectId, out _));

        world.Advance(2_600);
        world.SetGauge(new(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new(0, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None)
        });
        Assert.True(world.TryUseAction(TenkaGokenId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        world.Advance(2_600);
        Assert.True(world.TryGetStatus(3852u, (uint)world.Player.ObjectId, out var gokenReadyRemaining));
        Assert.InRange(gokenReadyRemaining, 27_000, 30_000);
        Assert.False(world.TryGetStatus(4216u, (uint)world.Player.ObjectId, out _));

        Assert.True(world.TryUseAction(KaeshiGokenId, MemActionKind.Action, self).Succeeded, world.LastFailureReason);
        Assert.False(world.TryGetStatus(3852u, (uint)world.Player.ObjectId, out _));

        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        Assert.Equal(SimulatedPotions.Strength.ActionId, potion.ActionId);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);
        world.Advance(2_500);
        Assert.True(world.TryUseAction(potion.ActionId, MemActionKind.Potion, self).Succeeded, world.LastFailureReason);
        world.Advance(1_500);
        Assert.True(world.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)world.Player.ObjectId, out var medRemaining));
        Assert.InRange(medRemaining, 28_000, 30_000);
    }

    [Fact]
    public void JobDefinitionExposesMatchingFactsHashAndCustomGaugeFields()
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        Assert.Equal("samurai", pack.Id);
        Assert.Equal(JobId.Samurai, pack.Job);
        Assert.Equal(JobGaugeKind.Samurai, pack.GaugeKind);

        Assert.Equal(AEAssist4.Jobs.Samurai.SamuraiJobFacts.ComputeFactsHash(), pack.FactsHash);

        var model = pack.World.CreateGaugeModel();
        Assert.Equal(4, model.CustomGaugeFields.Count);
        model.SetPayload(new(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new(120, 5, SamuraiSen.Setsu | SamuraiSen.Getsu, SamuraiKaeshi.Namikiri)
        });
        Assert.True(model.TryReadCustomField(0, out var kenki));
        Assert.True(model.TryReadCustomField(1, out var meditation));
        Assert.True(model.TryReadCustomField(2, out var sen));
        Assert.True(model.TryReadCustomField(3, out var kaeshi));
        Assert.Equal(100, kenki);
        Assert.Equal(3, meditation);
        Assert.Equal((int)(SamuraiSen.Setsu | SamuraiSen.Getsu), sen);
        Assert.Equal((int)SamuraiKaeshi.Namikiri, kaeshi);

        var clone = model.Clone();
        Assert.True(model.TryWriteCustomField(0, 50));
        Assert.True(clone.TryReadCustomField(0, out var cloneKenki));
        Assert.Equal(100, cloneKenki);
    }

    [Theory]
    [InlineData(15, new uint[] { HakazeId, JinpuId, HakazeId })]
    [InlineData(50, new uint[] { HakazeId, JinpuId, GekkoId })]
    [InlineData(92, new uint[] { GyofuId, JinpuId, GekkoId })]
    public void LevelSyncChoosesAvailableSingleTargetComboStarterAndFinishers(byte level, uint[] expectedPrefix)
    {
        var world = World(level);
        if (level >= 50)
            world.PutOnRecast(MeikyoShisuiId, 0);
        if (level >= 68)
            world.PutOnRecast(IkishotenId, 0);

        var gcds = Run(world, 7_500)
            .Where(a => a.ActionKind == ActionKind.Gcd)
            .Take(expectedPrefix.Length)
            .Select(a => a.ActualId)
            .ToArray();

        Assert.Equal(expectedPrefix, gcds);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(49)]
    public void TwoSenBeforeYukikazeAreSpentEvenOnOneTarget(byte level)
    {
        var world = World(level);
        world.SetGauge(new(JobGaugeKind.Samurai, 1, null)
        {
            Samurai = new(0, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None)
        });

        var attempts = Run(world, 5_000);
        Assert.Equal(TenkaGokenId, attempts.First(a => a.ActionKind == ActionKind.Gcd).ActualId);
    }

    [Fact]
    public void Level100OpenerExecutesTendoSetsugekkaOgiZanshinSeneiAndHiganbana()
    {
        var world = World();
        var attempts = Run(world, 32_000);

        var meikyo = attempts.First(a => a.ActualId == MeikyoShisuiId);
        var ikishoten = Assert.Single(attempts, a => a.ActualId == IkishotenId);
        var tendo = attempts.First(a => a.ActualId == TendoSetsugekkaId);
        var tendoKaeshi = attempts.First(a => a.ActualId == TendoKaeshiSetsugekkaId);
        var ogi = Assert.Single(attempts, a => a.ActualId == OgiNamikiriId);
        var kaeshiNamikiri = Assert.Single(attempts, a => a.ActualId == KaeshiNamikiriId);
        var zanshin = Assert.Single(attempts, a => a.ActualId == ZanshinId);
        var senei = Assert.Single(attempts, a => a.ActualId == SeneiId);
        var higanbana = attempts.First(a => a.ActualId == HiganbanaId);

        Assert.True(tendo.SubmittedAtMs < tendoKaeshi.SubmittedAtMs);
        Assert.True(ogi.SubmittedAtMs < kaeshiNamikiri.SubmittedAtMs);
        Assert.True(ikishoten.SubmittedAtMs < zanshin.SubmittedAtMs);
        Assert.True(ikishoten.SubmittedAtMs < ogi.SubmittedAtMs);
        Assert.True(meikyo.SubmittedAtMs < tendo.SubmittedAtMs);
        Assert.True(senei.SubmittedAtMs > 0);
        Assert.True(higanbana.SubmittedAtMs > 0);
        Assert.True(world.TryGetStatus(FugetsuStatus, (uint)world.Player.ObjectId, out _));
        Assert.True(world.TryGetStatus(FukaStatus, (uint)world.Player.ObjectId, out _));
    }

    [Fact]
    public void Level74KaeshiSetsugekkaFollowsMidareSetsugekka()
    {
        var world = World(level: 74);
        world.PutOnRecast(MeikyoShisuiId, 0);
        world.PutOnRecast(IkishotenId, 0);

        var attempts = Run(world, 35_000);
        var midare = attempts.First(a => a.ActualId == MidareSetsugekkaId);
        var kaeshi = attempts.First(a => a.ActualId == KaeshiSetsugekkaId);
        Assert.True(midare.SubmittedAtMs < kaeshi.SubmittedAtMs);
    }

    [Fact]
    public void SpendsShohaAtThreeMeditationAndPreventsKenkiOvercap()
    {
        var world = World();
        world.SetGauge(new(JobGaugeKind.Samurai, 1, null) { Samurai = new(90, 3, SamuraiSen.None, SamuraiKaeshi.None) });
        world.SetStatuses([
            new(world.Player.ObjectId, FugetsuStatus, world.Player.ObjectId, 30_000, 1),
            new(world.Player.ObjectId, FukaStatus, world.Player.ObjectId, 30_000, 1)
        ]);
        world.PutOnRecast(MeikyoShisuiId, 0);
        world.PutOnRecast(IkishotenId, 0);
        world.PutOnRecast(SeneiId, 0);

        var attempts = Run(world, 6_000);
        Assert.Contains(attempts, a => a.ActualId == ShohaId);
        Assert.Contains(attempts, a => a.ActualId == ShintenId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HiganbanaRespectsTimelineDotBlacklist(bool blacklisted)
    {
        var world = World();
        world.SetStatuses([
            new(world.Player.ObjectId, FugetsuStatus, world.Player.ObjectId, 35_000, 1),
            new(world.Player.ObjectId, FukaStatus, world.Player.ObjectId, 35_000, 1)
        ]);
        world.SetGauge(new(JobGaugeKind.Samurai, 1, null) { Samurai = new(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None) });
        world.PutOnRecast(MeikyoShisuiId, 0);
        world.PutOnRecast(IkishotenId, 0);

        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [],
            dotBlacklist: blacklisted ? [new TimelineDotBlacklistEntry((uint)Enemy, "Immune")] : [],
            targets: [],
            burstWindows: []);

        var attempts = RunWithTimeline(world, schedule, 4_000, null);
        if (blacklisted)
            Assert.DoesNotContain(attempts, a => a.ActualId == HiganbanaId);
        else
            Assert.Contains(attempts, a => a.ActualId == HiganbanaId);
    }

    [Theory]
    [InlineData(20_000L, false)]
    [InlineData(60_000L, true)]
    public void TimelineLongLivedThinTrashGetsHiganbana(long despawnMs, bool expected)
    {
        var world = World();
        world.SetPlayer(world.Player with { CurrentHp = 100_000, MaxHp = 100_000 });
        var trash = Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000);
        trash = new SimEntity(trash.Snapshot with { IsBoss = false }, trash.Name);
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100_000),
            trash
        ]);
        world.SetCurrentTarget(Enemy + 1);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy + 1, CombatEntityCategory.Hostile);
        world.SetGauge(new(JobGaugeKind.Samurai, 1, null) { Samurai = new(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None) });
        world.SetStatuses([
            new(world.Player.ObjectId, FugetsuStatus, world.Player.ObjectId, 35_000, 1),
            new(world.Player.ObjectId, FukaStatus, world.Player.ObjectId, 35_000, 1)
        ]);
        var schedule = new TimelineSchedule(
            lengthMs: 120_000,
            segments: [],
            dotBlacklist: [],
            targets: [new TimelineTarget("thin", (uint)(Enemy + 1), TimelineTargetRole.Focus, 0, despawnMs, [])],
            burstWindows: []);

        var attempts = RunWithTimeline(world, schedule, 4_000, null);

        if (expected)
            Assert.Contains(attempts, a => a.ActualId == HiganbanaId);
        else
            Assert.DoesNotContain(attempts, a => a.ActualId == HiganbanaId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GurenRequiresASecondTargetInItsLineWhenSeneiIsAvailable(bool aligned)
    {
        var world = World();
        world.SetEntities([
            Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, 100),
            Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 100_000),
            Entity(Enemy + 1, CombatEntityCategory.Hostile, new Vector3(aligned ? 9 : -5, 0, 0), 100_000),
            Entity(Enemy + 2, CombatEntityCategory.Hostile, new Vector3(0, 0, 6), 100_000)
        ]);

        var attempts = Run(world, 24_000);
        Assert.Equal(aligned ? GurenId : SeneiId, attempts.First(a => a.ActualId is GurenId or SeneiId).ActualId);
    }

    [Fact]
    public void AreaPackUsesFukoMangetsuOkaGokenKyutenAndGurenAndRespectsAoeDisable()
    {
        var aoeAttempts = Run(World(enemies: 4), 45_000);
        Assert.Contains(aoeAttempts, a => a.ActualId == FukoId);
        Assert.Contains(aoeAttempts, a => a.ActualId is MangetsuId or OkaId);
        Assert.Contains(aoeAttempts, a => a.ActualId is TenkaGokenId or TendoGokenId);
        Assert.Contains(aoeAttempts, a => a.ActualId is KaeshiGokenId or TendoKaeshiGokenId);
        Assert.Contains(aoeAttempts, a => a.ActualId == GurenId);
        Assert.Contains(aoeAttempts, a => a.ActualId == KyutenId);

        var stAttempts = RunWithFrames(World(enemies: 4), 16_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });
        Assert.DoesNotContain(stAttempts, a => a.ActualId is FugaId or FukoId or MangetsuId or OkaId
            or TenkaGokenId or TendoGokenId or KaeshiGokenId or TendoKaeshiGokenId or KyutenId or GurenId);
        Assert.Contains(stAttempts, a => a.ActualId is OgiNamikiriId or ZanshinId);
        Assert.Contains(stAttempts, a => a.ActualId is GyofuId or GekkoId or KashaId);
    }

    [Fact]
    public void AoeDisabledAtFiveYalmsStillUsesIkishotenAndKeepsAoeSkillsDisabled()
    {
        var attempts = RunWithFrames(World(enemies: 1, distance: 4.5f), 10_000, (_, elapsed) =>
        {
            if (elapsed == 100)
                App.Resolve<ICombatRoutineService>().IsAoeEnabled = false;
        });

        Assert.Contains(attempts, a => a.ActualId == IkishotenId);
        Assert.Contains(attempts, a => a.ActualId == MeikyoShisuiId);
        Assert.DoesNotContain(attempts, a => a.ActualId is FukoId or MangetsuId or OkaId
            or TenkaGokenId or TendoGokenId or KaeshiGokenId or TendoKaeshiGokenId or KyutenId or GurenId);
    }

    [Fact]
    public void OutsideMeleeUsesEnpiFallback()
    {
        var world = World(distance: 12f);
        var attempts = Run(world, 3_500);
        Assert.Contains(attempts, a => a.ActualId == EnpiId && a.TargetObjectId == Enemy);
        Assert.DoesNotContain(attempts, a => a.ActualId == GyofuId);
    }

    [Fact]
    public void StandardizedCommandsAndMitigationHandlerWorkEndToEnd()
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "SamuraiAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        var rotation = package.CreateRotation(info.RotationId);
        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
        var frozen = rotation.Freeze();

        string[] expectedCommands = ["mit.party.feint", "mit.self.tengentsu", "util.true_north", "util.anti_kb"];
        foreach (var cmd in expectedCommands)
        {
            Assert.Contains(cmd, manifest.CommandNames);
            Assert.True(frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler: {cmd}");
        }

        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        Assert.DoesNotContain(ui.Controls, c => c.Key == "auto-true-north");
        Assert.DoesNotContain(ui.Controls, c => c.Key == "potion");
        Assert.DoesNotContain(ui.Controls, c => c.Key == "countdown-pull");
        Assert.DoesNotContain(ui.Controls, c => c.Key == "dungeon-save-burst");
        var holdGyotenSetting = Assert.Single(ui.Settings, s => s.Key == "hold-gyoten-moving");
        Assert.True(holdGyotenSetting.DefaultValue.Bool);
        Assert.Equal(
            ["mit.party.feint", "mit.self.tengentsu", "util.true_north", "util.anti_kb"],
            ui.Hotkeys.Select(h => h.Key).ToArray());
        Assert.Equal(2, ui.Panes.Count);
        var controlsPane = Assert.Single(ui.Panes, p => p.Kind == OverlayPaneKind.Controls);
        Assert.Equal("controls", controlsPane.Key);
        var hotkeysPane = Assert.Single(ui.Panes, p => p.Kind == OverlayPaneKind.Hotkeys);
        Assert.Equal("hotkeys", hotkeysPane.Key);
        Assert.Equal(
            ["mit.party.feint", "mit.self.tengentsu", "util.true_north", "util.anti_kb"],
            hotkeysPane.ItemKeys);
        Assert.Contains(ui.Presets, p => p.Key == "preset.high_end");
        Assert.Contains(ui.Presets, p => p.Key == "preset.dungeon");
        Assert.Contains(ui.Changelog, c => c.Version == "4.2.0");
        Assert.NotEmpty(ui.Changelog);

        var panel = Assert.Single(frozen.StandalonePanels);
        Assert.Equal("sam.debug", panel.PanelKey);

        var zhResource = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith(".loc.zh-CN.json", StringComparison.OrdinalIgnoreCase));
        var enResource = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith(".loc.en.json", StringComparison.OrdinalIgnoreCase));
        using var zhDoc = JsonDocument.Parse(assembly.GetManifestResourceStream(zhResource)!);
        using var enDoc = JsonDocument.Parse(assembly.GetManifestResourceStream(enResource)!);
        var zhKeys = zhDoc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(s => s).ToArray();
        var enKeys = enDoc.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(s => s).ToArray();
        Assert.Equal(zhKeys, enKeys);

        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Samurai, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
        {
            HitboxRadiusYalms = 0.5f
        };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Entities.Clear();
        harness.Entities.Add(Entity(Enemy, CombatEntityCategory.Hostile, new Vector3(3, 0, 0), 100_000).Snapshot);
        harness.ConfigureActions(frozen.ActionCatalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame frame = default;
        Assert.True(harness.Publish(f => frame = f));
        var cmdCtx = new NamedCommandContext(0, default);

        var feint = frozen.CommandHandlers["mit.party.feint"](frame, cmdCtx);
        Assert.Equal(NamedCommandOutcome.Execute, feint.Outcome);
        Assert.Equal("feint", feint.Intent.ActionKey.Value);

        var tengentsu = frozen.CommandHandlers["mit.self.tengentsu"](frame, cmdCtx);
        Assert.Equal(NamedCommandOutcome.Execute, tengentsu.Outcome);
        Assert.Equal("third-eye", tengentsu.Intent.ActionKey.Value);

        var trueNorth = frozen.CommandHandlers["util.true_north"](frame, cmdCtx);
        Assert.Equal(NamedCommandOutcome.Execute, trueNorth.Outcome);
        Assert.Equal("true-north", trueNorth.Intent.ActionKey.Value);

        var antiKb = frozen.CommandHandlers["util.anti_kb"](frame, cmdCtx);
        Assert.Equal(NamedCommandOutcome.Execute, antiKb.Outcome);
        Assert.Equal("arms-length", antiKb.Intent.ActionKey.Value);

        var mitFeint = frozen.Mitigation!(frame, cmdCtx, new MitigationRequest(Enemy, 42, 7_000));
        Assert.Equal("feint", mitFeint?.ActionKey.Value);

        var coveredFrame = frame with
        {
            Statuses = new[] { new StatusSnapshot(Enemy, FeintStatus, 2, 5_000, 1) },
            StatusIndex = default
        };
        var mitTengentsu = frozen.Mitigation!(coveredFrame, cmdCtx, new MitigationRequest(Enemy, 42, 7_000));
        Assert.Equal("third-eye", mitTengentsu?.ActionKey.Value);
    }

    [Fact]
    public void NativeUnreachableOverridesTwoMeterMeleeAndDowngradesToEnpi()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var baseFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 2f,
            actionOverride: state =>
            {
                if (state.CanonicalId is HiganbanaId or TenkaGokenId or MidareSetsugekkaId
                    or TendoGokenId or TendoSetsugekkaId or KaeshiGokenId or KaeshiSetsugekkaId
                    or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or OgiNamikiriId or KaeshiNamikiriId)
                {
                    return state with { IsUsable = false };
                }

                return state;
            });

        var frame = new ReachabilityFrame(baseFrame, (key, _) => key.Value == "enpi" ? true : false);
        var result = gcd(frame, new ResolverContext(1, default));
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal("enpi", result.Intent.ActionKey.Value);
        Assert.Equal(ActionTarget.ForObjectId(Enemy), result.Intent.Target);

        var feint = frozen.CommandHandlers["mit.party.feint"](
            new ReachabilityFrame(baseFrame, (_, _) => false),
            new NamedCommandContext(0, default));
        Assert.Equal(NamedCommandOutcome.Rejected, feint.Outcome);
    }

    [Fact]
    public void MovingDefersCastedIaijutsuAndOgiNamikiriWhileAllowingInstantKaeshi()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 移动中持有 3 闪与奥义斩浪预备：暂缓读条雪月花/天道/奥义，继续瞬发战技。
        var movingCastFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            moving: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, 2959 /* OgiNamikiriReady */, 1, 20_000, 1),
                new StatusSnapshot(1, 3856 /* Tendo */, 1, 20_000, 1)
            ],
            actionOverride: state =>
            {
                if (state.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId
                    or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId)
                {
                    return state with { IsUsable = false };
                }

                return state;
            });
        var movingGcd = gcd(movingCastFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, movingGcd.Outcome);
        Assert.Equal("hakaze", movingGcd.Intent.ActionKey.Value);

        // 2. 移动中瞬发天道回返雪月花：不拦截，正常打出。
        var kaeshiSetsugekkaFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka),
            moving: true,
            statuses: [new StatusSnapshot(1, 4218 /* TendoKaeshiSetsugekkaReady */, 1, 20_000, 1)],
            actionOverride: state =>
                state.CanonicalId == TendoKaeshiSetsugekkaId
                    ? state with { IsUsable = true }
                    : state.CanonicalId is KaeshiNamikiriId or KaeshiGokenId or TendoKaeshiGokenId or KaeshiSetsugekkaId
                        ? state with { IsUsable = false }
                        : state);
        var kaeshiResult = gcd(kaeshiSetsugekkaFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, kaeshiResult.Outcome);
        Assert.Equal("tendo-kaeshi-setsugekka", kaeshiResult.Intent.ActionKey.Value);

        // 3. 移动中瞬发回返斩浪：同样正常打出。
        var kaeshiNamikiriFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Namikiri),
            moving: true,
            actionOverride: state =>
                state.CanonicalId == KaeshiNamikiriId
                    ? state with { IsUsable = true }
                    : state.CanonicalId is KaeshiGokenId or TendoKaeshiGokenId or KaeshiSetsugekkaId or TendoKaeshiSetsugekkaId
                        ? state with { IsUsable = false }
                        : state);
        var namikiriResult = gcd(kaeshiNamikiriFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, namikiriResult.Outcome);
        Assert.Equal("kaeshi-namikiri", namikiriResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void DungeonDyingTrashSkipsHiganbanaIkishotenSeneiAndKeepsOneMeikyoChargeWhileBossReleases()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var emptyCtx = new ResolverContext(1, default);

        ActionStateSnapshot TrashActionStates(ActionStateSnapshot state, byte meikyoCharges, long meikyoNextMs, bool ikishotenReady)
        {
            if (state.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId
                or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId
                or OgiNamikiriId or TendoSetsugekkaId or TendoGokenId
                or MidareSetsugekkaId or TenkaGokenId or ZanshinId or ShohaId or HagakureId)
            {
                return state with { IsUsable = false };
            }

            if (state.CanonicalId == IkishotenId)
                return state with { IsUsable = ikishotenReady, CooldownRemainingMs = ikishotenReady ? 0 : 60_000 };

            if (state.CanonicalId == MeikyoShisuiId)
            {
                return state with
                {
                    IsUsable = meikyoCharges > 0,
                    CurrentCharges = meikyoCharges,
                    MaximumCharges = 2,
                    NextChargeRemainingMs = meikyoNextMs
                };
            }

            return state;
        }

        // 1. 4 人本残血小怪（15% HP）：跳过 1 闪彼岸花、意气冲天与闪影/红莲。
        var dyingTrashGcdFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(25, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: state => TrashActionStates(state, 1, 40_000, true));
        var trashGcd = gcd(dyingTrashGcdFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, trashGcd.Outcome);
        Assert.NotEqual("higanbana", trashGcd.Intent.ActionKey.Value);

        var dyingTrashOgcd = ogcd(dyingTrashGcdFrame, emptyCtx);
        Assert.NotEqual("ikishoten", dyingTrashOgcd.Intent.ActionKey.Value);
        Assert.NotEqual("senei", dyingTrashOgcd.Intent.ActionKey.Value);
        Assert.NotEqual("guren", dyingTrashOgcd.Intent.ActionKey.Value);
        Assert.NotEqual("meikyo-shisui", dyingTrashOgcd.Intent.ActionKey.Value);

        // 2. 4 人本健康小怪：双层明镜在 1/2 层（未临溢出）时不交，留 1 层给 Boss；满 2/2 层时交 1 留 1。
        var healthyOneChargeFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: state =>
            {
                var updated = TrashActionStates(state, 1, 40_000, false);
                return updated.CanonicalId is SeneiId or GurenId ? updated with { IsUsable = false } : updated;
            });
        Assert.NotEqual("meikyo-shisui", ogcd(healthyOneChargeFrame, emptyCtx).Intent.ActionKey.Value);

        var healthyTwoChargesFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: state =>
            {
                var updated = TrashActionStates(state, 2, 0, false);
                return updated.CanonicalId is SeneiId or GurenId ? updated with { IsUsable = false } : updated;
            });
        var twoChargeResult = ogcd(healthyTwoChargesFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, twoChargeResult.Outcome);
        Assert.Equal("meikyo-shisui", twoChargeResult.Intent.ActionKey.Value);

        // 3. Boss 战（即使低血量，无时间轴）正常释放彼岸花、意气冲天与闪影，且 1 层明镜也正常释放。
        var bossFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(25, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses:
            new[]
            {
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            },
            actionOverride: state => TrashActionStates(state, 1, 40_000, true));
        Assert.Equal("higanbana", gcd(bossFrame, emptyCtx).Intent.ActionKey.Value);
        Assert.Equal("ikishoten", ogcd(bossFrame, emptyCtx).Intent.ActionKey.Value);

        // 4. 普通小怪即使还有 35% HP，也无论 dungeon-save-burst 开关都不挂 60s 彼岸花。
        var midLowTrashFrame = dyingTrashGcdFrame with
        {
            Entities = new[]
            {
                new EntitySnapshot(
                    Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(2.5f, 0, 0), 0.5f, 0f,
                    false, false, null, null, true, true, false, true, 35_000, 100_000, 0, 0, null, IsDummy: false)
                {
                    IsBoss = false
                }
            }
        };
        Assert.NotEqual("higanbana", gcd(midLowTrashFrame, emptyCtx).Intent.ActionKey.Value);
        Assert.NotEqual("higanbana", gcd(midLowTrashFrame with { DungeonSaveBurstDisabled = true }, emptyCtx).Intent.ActionKey.Value);

        // 5. 低等级单层充能明镜止水（MaximumCharges == 1）在残血小怪上同样保留。
        var lowChargeDyingTrash = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 15_000,
            targetMaxHp: 100_000,
            statuses: new[]
            {
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            },
            actionOverride: state =>
            {
                var updated = TrashActionStates(state, 1, 0, false);
                if (updated.CanonicalId == MeikyoShisuiId)
                    return updated with { MaximumCharges = 1 };
                return updated.CanonicalId is SeneiId or GurenId ? updated with { IsUsable = false } : updated;
            });
        Assert.NotEqual("meikyo-shisui", ogcd(lowChargeDyingTrash, emptyCtx).Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(true, 100_000u, 100_000u, false)]
    [InlineData(true, 100_000u, 499_999u, false)]
    [InlineData(true, 100_000u, 500_000u, true)]
    [InlineData(true, 50_000u, 249_999u, false)]
    [InlineData(true, 50_000u, 250_000u, true)]
    [InlineData(false, 100_000u, 400_000u, false)]
    [InlineData(false, 100_000u, 500_000u, true)]
    [InlineData(false, 100_000u, 1_500_000u, true)]
    [InlineData(true, 100_000u, 0u, false)]
    public void TrashHiganbanaOnlyAllowsThickHpTargets(
        bool isDungeon, uint playerMaxHp, uint targetMaxHp, bool expected)
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var defaultCtx = new ResolverContext(1, default);

        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: isDungeon,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: targetMaxHp,
            targetMaxHp: targetMaxHp,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);
        frame = frame with
        {
            Player = frame.Player with
            {
                CurrentHp = playerMaxHp,
                MaxHp = playerMaxHp
            }
        };

        Assert.Equal(expected, IsHiganbana(gcd(frame, defaultCtx)));
        Assert.Equal(expected, IsHiganbana(gcd(frame with { DungeonSaveBurstDisabled = true }, defaultCtx)));
    }

    [Fact]
    public void TrashHiganbanaHpMultipleSettingChangesThreshold()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 1_000_000,
            targetMaxHp: 1_000_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);
        var strictCtx = new ResolverContext(
            1,
            default,
            new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["trash-higanbana-hp-multiple"] = SettingValue.FromInt64(15)
            });

        Assert.True(IsHiganbana(gcd(frame, new ResolverContext(1, default))));
        Assert.False(IsHiganbana(gcd(frame, strictCtx)));
    }

    [Fact]
    public void DungeonDyingThickTrashSkipsHiganbanaOnlyWhileSaveBurstIsEnabled()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var defaultCtx = new ResolverContext(1, default);

        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: 200_000,
            targetMaxHp: 1_000_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);

        Assert.False(IsHiganbana(gcd(frame, defaultCtx)));
        Assert.True(IsHiganbana(gcd(frame with { DungeonSaveBurstDisabled = true }, defaultCtx)));
    }

    [Fact]
    public void UnknownBossClassificationKeepsHiganbanaAvailable()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: false,
            inBossBattle: false,
            isBoss: null,
            isDummy: false,
            targetHp: 100_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);

        Assert.True(IsHiganbana(gcd(frame, new ResolverContext(1, default))));
    }

    [Fact]
    public void PlayerCharacterTargetIsNotTreatedAsTrash()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: false,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            isPlayerCharacter: true,
            targetHp: 10_000,
            targetMaxHp: 100_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);

        Assert.True(IsHiganbana(gcd(frame, new ResolverContext(1, default))));
    }

    [Theory]
    [InlineData(350_000u, false)]
    [InlineData(360_000u, true)]
    public void HighEndNonBossLowHpStillSkipsHiganbana(uint targetHp, bool expected)
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu, SamuraiKaeshi.None),
            isDungeon: false,
            inBossBattle: false,
            isBoss: false,
            isDummy: false,
            targetHp: targetHp,
            targetMaxHp: 1_000_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);

        Assert.Equal(expected, IsHiganbana(gcd(frame, new ResolverContext(1, default))));
    }

    [Fact]
    public void MeditateChannelingHoldsGcdAndOgcdWithStopLane()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var emptyCtx = new ResolverContext(1, default);

        var channelingFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            statuses: new[]
            {
                new StatusSnapshot(1, MeditateStatus, 1, 10_000, 1),
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            });

        Assert.Equal(ResolverOutcome.StopLane, gcd(channelingFrame, emptyCtx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(channelingFrame, emptyCtx).Outcome);

        var resumedFrame = channelingFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            }
        };
        Assert.Equal(ResolverOutcome.Execute, gcd(resumedFrame, emptyCtx).Outcome);
        Assert.Equal(ResolverOutcome.Execute, ogcd(resumedFrame, emptyCtx).Outcome);
    }

    [Fact]
    public void HostDamageDashMaxRangeLimitsGyotenOutOfMeleeUntilWithinRange()
    {
        var frozen = FreezeSamuraiRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var emptyCtx = new ResolverContext(1, default);
        ActionStateSnapshot GyotenOnlyStates(ActionStateSnapshot state) =>
            state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                or ZanshinId or ShohaId or HagakureId or ShintenId or KyutenId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : state;

        var outOfMelee = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: GyotenOnlyStates);
        Assert.Equal("gyoten", ogcd(outOfMelee, emptyCtx).Intent.ActionKey.Value);

        // 宿主下发 3 码上限后，8 码外的离战晓天被拦下；近战位内的爆发尾窗倾泻仍可用。
        Assert.Equal(ResolverOutcome.NoDecision,
            ogcd(outOfMelee with { DamageDashMaxRangeYalms = 3f }, emptyCtx).Outcome);

        var burstTailInMelee = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 2.5f,
            moving: false,
            isBoss: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, 141 /* Battle Voice */, 2, 1_500, 1)
            ],
            actionOverride: GyotenOnlyStates) with { DamageDashMaxRangeYalms = 3f };
        Assert.Equal("gyoten", ogcd(burstTailInMelee, emptyCtx).Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoRangedFillerAndAutoDamageDashTogglesPreserveEnhancedEnpiAndSuppressGyoten()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var fillerOffCtx = new ResolverContext(1, default,
            new Dictionary<string, SettingValue> { [MobilitySettingKeys.AutoRangedFiller] = SettingValue.FromBool(false) });
        var dashOffCtx = new ResolverContext(1, default,
            new Dictionary<string, SettingValue> { [MobilitySettingKeys.AutoDamageDash] = SettingValue.FromBool(false) });

        var unenhanced = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(unenhanced, fillerOffCtx).Outcome);

        var enhanced = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false,
            statuses: [new StatusSnapshot(1, 1236 /* EnhancedEnpiStatus */, 1, 10_000, 1)]);
        Assert.Equal("enpi", gcd(enhanced, fillerOffCtx).Intent.ActionKey.Value);

        var gyotenFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: state =>
                state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                    or ZanshinId or ShohaId or HagakureId or ShintenId or KyutenId
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                    : state);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(gyotenFrame, dashOffCtx).Outcome);
    }

    [Fact]
    public void MovingHoldsGyotenWhileStationaryDisabledToggleAndBurstTailReleaseAndRespectsReachability()
    {
        var frozen = FreezeSamuraiRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var emptyCtx = new ResolverContext(1, default);
        var allowMovingCtx = new ResolverContext(
            1,
            default,
            new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["hold-gyoten-moving"] = SettingValue.FromBool(false)
            });

        ActionStateSnapshot GyotenOnlyStates(ActionStateSnapshot state) =>
            state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                or ZanshinId or ShohaId or HagakureId or ShintenId or KyutenId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : state;

        // 1. 移动中（distance=8y，15 剑气）：默认 HoldGyotenWhileMoving=true 阻断晓天；关闭开关则放行。
        var movingOutOfMelee = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: true,
            statuses: new[]
            {
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            },
            actionOverride: GyotenOnlyStates);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(movingOutOfMelee, emptyCtx).Outcome);

        var movingWithOverride = ogcd(movingOutOfMelee, allowMovingCtx);
        Assert.Equal(ResolverOutcome.Execute, movingWithOverride.Outcome);
        Assert.Equal("gyoten", movingWithOverride.Intent.ActionKey.Value);

        // 2. 静止站桩（IsMoving=false）在 8y 正常放行晓天；若原生 IsActionTargetReachable==false 则拦截（P-11）。
        var stationaryOutOfMelee = movingOutOfMelee with
        {
            Player = movingOutOfMelee.Player with { IsMoving = false }
        };
        var stationaryResult = ogcd(stationaryOutOfMelee, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, stationaryResult.Outcome);
        Assert.Equal("gyoten", stationaryResult.Intent.ActionKey.Value);

        // 目标读条中不主动从近战外突进；IsCasting 读不到（null）时按旧行为放行。
        var castingTarget = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false,
            targetCasting: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: GyotenOnlyStates);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(castingTarget, emptyCtx).Outcome);

        var unknownCastingTarget = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false,
            targetCasting: null,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: GyotenOnlyStates);
        var unknownCastingResult = ogcd(unknownCastingTarget, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, unknownCastingResult.Outcome);
        Assert.Equal("gyoten", unknownCastingResult.Intent.ActionKey.Value);

        // 宿主接入 BMR 后：突进落点不安全或处于禁移动机制时不得自动晓天。
        var unsafeDash = stationaryOutOfMelee with
        {
            WorldHints = new WorldHints { IsDashSafe = false }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(unsafeDash, emptyCtx).Outcome);
        var noMovement = stationaryOutOfMelee with
        {
            WorldHints = new WorldHints { ImminentSpecialMode = WorldSpecialMode.NoMovement }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(noMovement, emptyCtx).Outcome);

        var unreachableGyoten = ogcd(
            new ReachabilityFrame(stationaryOutOfMelee, (key, _) => key.Value == "gyoten" ? false : null),
            emptyCtx);
        Assert.Equal(ResolverOutcome.NoDecision, unreachableGyoten.Outcome);

        // 3. 近战位团辅终窗（141 战斗之声余 1.5s）且剑气 15（不够震天 25）：静止时用晓天倾泻，移动时保留。
        var burstTailFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 2.5f,
            moving: false,
            isBoss: true,
            statuses: new[]
            {
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, 141 /* Battle Voice */, 2, 1_500, 1)
            },
            actionOverride: GyotenOnlyStates);
        var tailResult = ogcd(burstTailFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, tailResult.Outcome);
        Assert.Equal("gyoten", tailResult.Intent.ActionKey.Value);

        // 4. 目标读条时：近战位内爆发尾窗仍可倾泻，近战外的爆发尾窗突进被拦截。
        var castingBurstTailInMelee = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 2.5f,
            moving: false,
            isBoss: true,
            targetCasting: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, 141 /* Battle Voice */, 2, 1_500, 1)
            ],
            actionOverride: GyotenOnlyStates);
        Assert.Equal("gyoten", ogcd(castingBurstTailInMelee, emptyCtx).Intent.ActionKey.Value);

        var castingBurstTailOutOfMelee = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(15, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            moving: false,
            isBoss: true,
            targetCasting: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, 141 /* Battle Voice */, 2, 1_500, 1)
            ],
            actionOverride: GyotenOnlyStates);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(castingBurstTailOutOfMelee, emptyCtx).Outcome);

        var movingTailFrame = burstTailFrame with
        {
            Player = burstTailFrame.Player with { IsMoving = true }
        };
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(movingTailFrame, emptyCtx).Outcome);
    }

    [Fact]
    public void DualPresetsIsolateHighEndAndDungeonDefaultsWithoutExtraHotkeys()
    {
        var frozen = FreezeSamuraiRotation();
        var ui = Assert.IsType<RotationUi>(frozen.Ui);
        var mutations = ui.Mutations.ToDictionary(m => m.Key, StringComparer.Ordinal);

        var highEnd = Assert.Single(ui.Presets, p => p.Key == "preset.high_end");
        var dungeon = Assert.Single(ui.Presets, p => p.Key == "preset.dungeon");

        var highEndValues = highEnd.MutationKeys.ToDictionary(
            k => mutations[k].SettingKey,
            k => mutations[k].Value.Bool,
            StringComparer.Ordinal);
        Assert.True(highEndValues["hold-gyoten-moving"]);

        var dungeonValues = dungeon.MutationKeys.ToDictionary(
            k => mutations[k].SettingKey,
            k => mutations[k].Value.Bool,
            StringComparer.Ordinal);
        Assert.True(dungeonValues["hold-gyoten-moving"]);
    }

    [Fact]
    public void EmptyResolverContextDoesNotThrowOnCountdownPotionOrTrueNorth()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var emptyCtx = new ResolverContext(1, default);

        var prePullFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            inCombat: false,
            prePullOpenMs: 300,
            isDummy: true);
        var prePullDecision = gcd(prePullFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, prePullDecision.Outcome);
        Assert.Equal("enpi", prePullDecision.Intent.ActionKey.Value);

        var potionAndTrueNorthFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: state =>
                state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                    or ShohaId or ZanshinId or HagakureId or ShintenId or KyutenId
                    ? state with { IsUsable = false }
                    : state) with
        {
            Player = new PlayerSnapshot(
                1, JobId.Samurai, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: Enemy)
            {
                Combo = new ComboSnapshot(JinpuId, 10_000)
            }
        };
        var ogcdResult = ogcd(potionAndTrueNorthFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, ogcdResult.Outcome);
        Assert.Equal("true-north", ogcdResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void AutoTrueNorthChecksPlayerSectorAndLateWeaveWindow()
    {
        var frozen = FreezeSamuraiRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];

        static ActionStateSnapshot OnlyTrueNorthReady(ActionStateSnapshot state) =>
            state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                or ShohaId or ZanshinId or HagakureId or ShintenId or KyutenId
                ? state with { IsUsable = false }
                : state;

        CombatFrame BuildSectorFrame(uint comboId, float enemyFacingRadians, long gcdRemainingMs)
        {
            var frame = BuildSamuraiFrame(
                frozen.ActionCatalog,
                new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
                isBoss: true,
                statuses:
                [
                    new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                    new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
                ],
                actionOverride: OnlyTrueNorthReady);
            var entities = frame.Entities.ToArray();
            for (var i = 0; i < entities.Length; i++)
            {
                if (entities[i].ObjectId == Enemy)
                    entities[i] = entities[i] with { FacingRadians = enemyFacingRadians };
            }
            return frame with
            {
                Entities = entities,
                Player = frame.Player with { Combo = new ComboSnapshot(comboId, 10_000) },
                ExecutionWindow = frame.ExecutionWindow with { GcdRemainingMs = gcdRemainingMs }
            };
        }

        // 玩家位于 (0,0,0)，目标位于 (+2.5,0,0)：
        // 面向 +X (pi/2) -> 玩家在背面；面向 -X (-pi/2) -> 玩家在正面；面向 +Z (0) -> 玩家在侧面。
        var rearGekko = BuildSectorFrame(JinpuId, MathF.PI * 0.5f, 700);
        frozen.Update?.Invoke(rearGekko, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(rearGekko, resolverCtx).Outcome);

        var frontGekkoEarly = BuildSectorFrame(JinpuId, -MathF.PI * 0.5f, 1_500);
        frozen.Update?.Invoke(frontGekkoEarly, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frontGekkoEarly, resolverCtx).Outcome);

        var frontGekkoLate = BuildSectorFrame(JinpuId, -MathF.PI * 0.5f, 700);
        frozen.Update?.Invoke(frontGekkoLate, lifecycleCtx);
        var trueNorthCast = ogcd(frontGekkoLate, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, trueNorthCast.Outcome);
        Assert.Equal("true-north", trueNorthCast.Intent.ActionKey.Value);

        var flankKasha = BuildSectorFrame(ShifuId, 0f, 700);
        frozen.Update?.Invoke(flankKasha, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(flankKasha, resolverCtx).Outcome);

        // 动态延迟窗口：默认预算(600)+延迟(50)+余量(100)+缓冲(100)=850ms，900ms 暂缓，850ms 开启。
        var frontGekko900 = BuildSectorFrame(JinpuId, -MathF.PI * 0.5f, 900);
        frozen.Update?.Invoke(frontGekko900, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(frontGekko900, resolverCtx).Outcome);

        var frontGekko850 = BuildSectorFrame(JinpuId, -MathF.PI * 0.5f, 850);
        frozen.Update?.Invoke(frontGekko850, lifecycleCtx);
        var tn850 = ogcd(frontGekko850, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tn850.Outcome);
        Assert.Equal("true-north", tn850.Intent.ActionKey.Value);

        // 高延迟（150ms）时窗口自动放宽至 950ms，900ms 即可提前触发避免漏插。
        var frontGekkoHighLatency = frontGekko900 with
        {
            ExecutionWindow = frontGekko900.ExecutionWindow with { EstimatedLatencyMs = 150 }
        };
        frozen.Update?.Invoke(frontGekkoHighLatency, lifecycleCtx);
        var tnHighLat = ogcd(frontGekkoHighLatency, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tnHighLat.Outcome);
        Assert.Equal("true-north", tnHighLat.Intent.ActionKey.Value);

        var hostDisabled = frontGekkoLate with { AutoTrueNorthEnabled = false };
        frozen.Update?.Invoke(hostDisabled, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(hostDisabled, resolverCtx).Outcome);
    }

    [Fact]
    public void NullCountdownOutOfCombatDoesNotPullEvenWhenCountdownPullIsEnabled()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(
            1,
            default,
            new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["countdown-pull"] = SettingValue.FromBool(true)
            });

        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 10f,
            inCombat: false,
            prePullOpenMs: null,
            isBoss: true);

        Assert.Equal(ResolverOutcome.NoDecision, gcd(frame, ctx).Outcome);
    }

    [Fact]
    public void BurstPotionUsesStrengthPotionInBurstLandsMedicatedNoDoubleDrinkAndAllowsSingleWeaveWithSufficientRoom()
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        var potion = Assert.IsType<SimulatedActionSpec>(pack.World.Potion);
        var world = World(100);
        world.Declare(potion);
        world.SetPotionItemId(potion.ActionId);

        var medicatedObserved = false;
        var attempts = RunWithFrames(world, 25_000, (scenario, _) =>
        {
            if (scenario.TryGetStatus(SimulatedPotions.MedicatedStatusId, (uint)scenario.Player.ObjectId, out var rem) && rem > 0)
                medicatedObserved = true;
        }, ("potion", true));

        var potionAttempt = Assert.Single(attempts, a => a.ActionKind == ActionKind.Potion);
        Assert.Equal(potion.ActionId, potionAttempt.ActualId);
        Assert.True(medicatedObserved, "Expected Medicated (49) status to land after drinking Strength potion.");

        var frozen = FreezeSamuraiRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var potionCtx = new ResolverContext(1, default, new Dictionary<string, SettingValue>(StringComparer.Ordinal)
        {
            ["potion"] = SettingValue.FromBool(true)
        });
        var readyBase = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDummy: true,
            statuses: [new(1, FugetsuStatus, 1, 30_000, 1), new(1, 3855u, 1, 20_000, 1)],
            actionOverride: s => s.ActionKey.Value == "potion"
                ? s with { IsUnlocked = true, IsUsable = true, IsOffCooldown = true, CooldownRemainingMs = 0 }
                : s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 30_000 });

        var shortWeave = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with
            {
                CanSubmitGcd = false,
                CanSubmitOgcd = true,
                GcdRemainingMs = 700,
                RemainingWeaveCapacity = 1
            }
        };
        frozen.Update?.Invoke(shortWeave, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, frozen.ResolverHandlers["Ogcd:samurai-ogcd"](shortWeave, potionCtx).Outcome);

        // Even with RemainingWeaveCapacity == 1, GcdRemainingMs >= 800 + latency + safety allows Potion.
        var singleWeaveWithRoom = readyBase with
        {
            ExecutionWindow = readyBase.ExecutionWindow with
            {
                CanSubmitGcd = false,
                CanSubmitOgcd = true,
                GcdRemainingMs = 1_200,
                RemainingWeaveCapacity = 1
            }
        };
        frozen.Update?.Invoke(singleWeaveWithRoom, lifecycleCtx);
        var allowed = frozen.ResolverHandlers["Ogcd:samurai-ogcd"](singleWeaveWithRoom with { AutoPotionEnabled = true }, potionCtx);
        Assert.Equal(ResolverOutcome.Execute, allowed.Outcome);
        Assert.Equal("potion", allowed.Intent.ActionKey.Value);
    }

    [Fact]
    public void MeditateMeikyoPostCastIaijutsuOgiAndKenkiTrueNorthGuardsWork()
    {
        var frozen = FreezeSamuraiRotation();
        var lifecycleCtx = new LifecycleContext(1, default);
        var resolverCtx = new ResolverContext(1, default);
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];

        // 1. 默想刚起手但状态 1231 尚未落地时，ChannelGuard.HoldIfChannelingOrStarting 阻断 GCD 与 oGCD。
        var meditateStartingFrame = BuildSamuraiFrame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None)) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, new("meditate"), 7497u,
                    1, null, null, 4_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(meditateStartingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.StopLane, gcd(meditateStartingFrame, resolverCtx).Outcome);
        Assert.Equal(ResolverOutcome.StopLane, ogcd(meditateStartingFrame, resolverCtx).Outcome);

        // 2. 明镜止水刚提交但状态 1233 尚未落地时，阻断常规连击起手（hakaze），待 1233 落地后打出月光。
        var meikyoPendingFrame = BuildSamuraiFrame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: new StatusSnapshot[] { new(1, FugetsuStatus, 1, 30_000, 1), new(1, FukaStatus, 1, 30_000, 1) }) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(2, new AttemptId(1, 2), null, new("meikyo-shisui"), MeikyoShisuiId,
                    1, null, null, 4_700, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(meikyoPendingFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(meikyoPendingFrame, resolverCtx).Outcome);

        // 3. 1.3s 读条彼岸花/雪月花读条完成（无 CastCancelled）但 Kaeshi/Sen 尚未更新时，1200ms 内禁止在 500ms 队列窗重排；更新后立即放行燕回返。
        var threeSen = SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka;
        var midareBase = BuildSamuraiFrame(frozen.ActionCatalog, new SamuraiGauge(0, 0, threeSen, SamuraiKaeshi.None),
            statuses: new StatusSnapshot[] { new(1, FugetsuStatus, 1, 30_000, 1), new(1, FukaStatus, 1, 30_000, 1) });
        var midareCastingFrame = midareBase with
        {
            Header = midareBase.Header with { SampledAtMs = 6_000 },
            Player = midareBase.Player with { IsCasting = true, CastActionId = MidareSetsugekkaId, CastRemainingMs = 200 },
            ExecutionWindow = midareBase.ExecutionWindow with { CanSubmitGcd = false, GcdRemainingMs = 1_500 }
        };
        frozen.Update?.Invoke(midareCastingFrame, lifecycleCtx);

        var midareFinishedUnsettledFrame = midareBase with
        {
            Header = midareBase.Header with { SampledAtMs = 6_300 },
            Player = midareBase.Player with { IsCasting = false, CastActionId = null, CastRemainingMs = null },
            ExecutionWindow = midareBase.ExecutionWindow with { CanSubmitGcd = true, GcdRemainingMs = 400 }
        };
        frozen.Update?.Invoke(midareFinishedUnsettledFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(midareFinishedUnsettledFrame, resolverCtx).Outcome);

        // 一旦 Kaeshi 更新为 Setsugekka（或 Sen 清空），立即解除护栏并放出燕回返·雪月花。
        var midareSettledFrame = midareFinishedUnsettledFrame with
        {
            Header = midareBase.Header with { SampledAtMs = 6_400 },
            JobGauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null) { Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.Setsugekka) }
        };
        frozen.Update?.Invoke(midareSettledFrame, lifecycleCtx);
        var kaeshiDecision = gcd(midareSettledFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, kaeshiDecision.Outcome);
        Assert.Equal("tendo-kaeshi-setsugekka", kaeshiDecision.Intent.ActionKey.Value);

        // 若读条被 CastCancelled 打断，则不触发读条后护栏，立刻允许重排雪月花。
        var midareRecastFrame = midareBase with
        {
            Header = midareBase.Header with { SampledAtMs = 7_000 },
            Player = midareBase.Player with { IsCasting = true, CastActionId = MidareSetsugekkaId, CastRemainingMs = 500 },
            ExecutionWindow = midareBase.ExecutionWindow with { CanSubmitGcd = false, GcdRemainingMs = 2_000 }
        };
        frozen.Update?.Invoke(midareRecastFrame, lifecycleCtx);
        var midareCancelledFrame = midareBase with
        {
            Header = midareBase.Header with { SampledAtMs = 7_200 },
            Events = new CombatEventBatch(7_000, 7_200, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.CastCancelled, 1, MidareSetsugekkaId, 7_150, 1, 10) })
        };
        frozen.Update?.Invoke(midareCancelledFrame, lifecycleCtx);
        var retryDecision = gcd(midareCancelledFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, retryDecision.Outcome);
        Assert.Equal("midare-setsugekka", retryDecision.Intent.ActionKey.Value);

        // 奥义斩浪 1.3s 读条完成未更新前同样受护栏保护，不会在 500ms 窗内重排奥义斩浪。
        var ogiReadyStatus = AEAssist4.Jobs.Samurai.SamuraiJobFacts.OgiNamikiriReadyStatus;
        var ogiBase = BuildSamuraiFrame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: new StatusSnapshot[] { new(1, FugetsuStatus, 1, 30_000, 1), new(1, FukaStatus, 1, 30_000, 1), new(1, ogiReadyStatus, 1, 20_000, 1) });
        var ogiCastingFrame = ogiBase with
        {
            Header = ogiBase.Header with { SampledAtMs = 8_000 },
            Player = ogiBase.Player with { IsCasting = true, CastActionId = OgiNamikiriId, CastRemainingMs = 200 }
        };
        frozen.Update?.Invoke(ogiCastingFrame, lifecycleCtx);
        var ogiFinishedFrame = ogiBase with
        {
            Header = ogiBase.Header with { SampledAtMs = 8_300 },
            Player = ogiBase.Player with { IsCasting = false, CastActionId = null, CastRemainingMs = null }
        };
        frozen.Update?.Invoke(ogiFinishedFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(ogiFinishedFrame, resolverCtx).Outcome);

        // 4. 闪影刚提交消费 25 剑气但量谱未扣减时，阻止震天/九天/晓天双花；2 层真北 1500ms 防抖。
        var seneiKenkiGuardFrame = BuildSamuraiFrame(frozen.ActionCatalog, new SamuraiGauge(25, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: new StatusSnapshot[] { new(1, FugetsuStatus, 1, 30_000, 1), new(1, FukaStatus, 1, 30_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "ikishoten" or "meikyo-shisui" or "senei" or "guren" or "zanshin"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
                _ => s
            }) with
        {
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(3, new AttemptId(1, 3), null, new("senei"), SeneiId,
                    1, Enemy, null, 4_800, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(seneiKenkiGuardFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(seneiKenkiGuardFrame, resolverCtx).Outcome);

        var trueNorthGuardBase = BuildSamuraiFrame(frozen.ActionCatalog, new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: new StatusSnapshot[] { new(1, FugetsuStatus, 1, 30_000, 1), new(1, FukaStatus, 1, 30_000, 1) },
            actionOverride: s => s.ActionKey.Value switch
            {
                "ikishoten" or "meikyo-shisui"
                    => s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 },
                "true-north" => s with { CurrentCharges = 1, MaximumCharges = 2, IsUsable = true, IsOffCooldown = true },
                _ => s
            });
        var trueNorthGuardFrame = trueNorthGuardBase with
        {
            Player = trueNorthGuardBase.Player with { Combo = new ComboSnapshot(JinpuId, 20_000) },
            ExecutionHistory = new ExecutionHistory(new[]
            {
                new ExecutionHistoryEntry(4, new AttemptId(1, 4), null, new("true-north"), TrueNorthId,
                    1, null, null, 4_500, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
            })
        };
        frozen.Update?.Invoke(trueNorthGuardFrame, lifecycleCtx);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(trueNorthGuardFrame, resolverCtx).Outcome);
    }

    [Fact]
    public void PullWindowOpenWithoutPrePullCountdownEngagesDummy()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var emptyCtx = new ResolverContext(1, default);

        // 1. 倒计时仍超出 500ms 燕飞窗口（PrePullOpenMs == 800）时，即使 PullWindowOpen 为 true 也不得提前抢跑。
        var stillCountdownFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            inCombat: false,
            prePullOpenMs: 800,
            pullWindowOpen: true,
            isDummy: true);
        Assert.Equal(ResolverOutcome.NoDecision, gcd(stillCountdownFrame, emptyCtx).Outcome);

        // 2. 倒计时进最后 100ms 开窗（PullWindowOpen == true 且 PrePullOpenMs is not > 0）：立即接战。
        var pullWindowFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            inCombat: false,
            prePullOpenMs: null,
            pullWindowOpen: true,
            isDummy: true);
        var engageDecision = gcd(pullWindowFrame, emptyCtx);
        Assert.Equal(ResolverOutcome.Execute, engageDecision.Outcome);
        Assert.Equal("hakaze", engageDecision.Intent.ActionKey.Value);
        Assert.True(engageDecision.Intent.PrePull);
    }

    [Fact]
    public void MeikyoAllowsInitialHiganbanaAtOneSenWhileDeferringRefreshUntilMeikyoEnds()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 模拟起手：明镜止水第 1 击打出月光获得风月 + 月闪，目标尚无彼岸花时立即挂彼岸花（居合不耗明镜层数）。
        var openerAfterGekkoFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.Getsu, SamuraiKaeshi.None),
            isDummy: true,
            statuses:
            [
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.MeikyoShisuiStatus, 1, 12_000, 2),
                new StatusSnapshot(1, FugetsuStatus, 1, 38_000, 1)
            ],
            actionOverride: s => s.CanonicalId is OgiNamikiriId or TendoSetsugekkaId or TendoGokenId
                or MidareSetsugekkaId or TenkaGokenId or KaeshiGokenId or KaeshiSetsugekkaId
                or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId
                ? s with { IsUsable = false }
                : s);
        var openerHiganbana = gcd(openerAfterGekkoFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, openerHiganbana.Outcome);
        Assert.Equal("higanbana", openerHiganbana.Intent.ActionKey.Value);

        // 2. 目标已有彼岸花且处于刷新窗（3s）时，明镜止水期间优先打完三闪而不中途断明镜刷新。
        var refreshDuringMeikyoFrame = openerAfterGekkoFrame with
        {
            Statuses = new[]
            {
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.MeikyoShisuiStatus, 1, 12_000, 2),
                new StatusSnapshot(1, FugetsuStatus, 1, 38_000, 1),
                new StatusSnapshot(Enemy, HiganbanaStatus, 1, 3_000, 1)
            },
            StatusIndex = default
        };
        var meikyoContinue = gcd(refreshDuringMeikyoFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, meikyoContinue.Outcome);
        Assert.Equal("kasha", meikyoContinue.Intent.ActionKey.Value);

        // 3. 完整起手模拟中，彼岸花在 8 秒内（第 1 击月光之后）即落位，不再拖到 21.5 秒。
        var world = World();
        var attempts = Run(world, 10_000);
        var gekko = attempts.First(a => a.ActualId == GekkoId);
        var higanbana = attempts.First(a => a.ActualId == HiganbanaId);
        Assert.True(gekko.SubmittedAtMs < higanbana.SubmittedAtMs);
        Assert.True(higanbana.SubmittedAtMs < 8_000, $"Expected opener Higanbana before 8000ms, got {higanbana.SubmittedAtMs}ms.");
    }

    [Fact]
    public void MeleeDoesNotDumpKenkiCapWithGyotenWhileOutOfMeleeGapCloseStillWorks()
    {
        var frozen = FreezeSamuraiRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        ActionStateSnapshot GyotenCapTestStates(ActionStateSnapshot state) =>
            state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                or ZanshinId or ShohaId or HagakureId or ShintenId or KyutenId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : state;

        // 1. 近战位（2.5y）剑气 90（已超 85 阈值）但震天/九天不可用且非爆发尾窗：不得在近战位交晓天泄剑气。
        var meleeCapFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(90, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 2.5f,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: GyotenCapTestStates);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(meleeCapFrame, ctx).Outcome);

        // 2. 脱离近战位（8y）剑气 90：仍允许晓天追击并泄剑气。
        var rangedCapFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(90, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: GyotenCapTestStates);
        var rangedResult = ogcd(rangedCapFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, rangedResult.Outcome);
        Assert.Equal("gyoten", rangedResult.Intent.ActionKey.Value);

        // 3. 同样脱离近战位、剑气 90，但目标读条中：剑气将溢出的晓天也被目标读条守卫拦截。
        var rangedCastingCapFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(90, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 8f,
            targetCasting: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: GyotenCapTestStates);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(rangedCastingCapFrame, ctx).Outcome);
    }

    [Fact]
    public void SoloNonHighEndOwnBurstSpendsKenkiWithShintenWhileHighEndHoldsForBurst()
    {
        var frozen = FreezeSamuraiRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        ActionStateSnapshot ShintenOnlyStates(ActionStateSnapshot state) =>
            state.CanonicalId is IkishotenId or MeikyoShisuiId or SeneiId or GurenId
                or ZanshinId or ShohaId or HagakureId or KyutenId
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : state;

        // 1. 单人非高难副本/野外（IsHighEndDuty == false 且无团辅队友）处于自身爆发态：震天正常倾泻剑气。
        var soloCasualFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDungeon: true,
            inBossBattle: true,
            isBoss: true,
            combatElapsedMs: 2_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.TendoStatus, 1, 20_000, 1)
            ],
            actionOverride: ShintenOnlyStates);
        var casualDecision = ogcd(soloCasualFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, casualDecision.Outcome);
        Assert.Equal("shinten", casualDecision.Intent.ActionKey.Value);

        // 2. 单人高难木桩（IsHighEndDuty == true）且尚未进 120s 团辅窗（2s < 9s）：继续留剑气对齐团辅。
        var soloHighEndFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDungeon: false,
            isDummy: true,
            combatElapsedMs: 2_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.TendoStatus, 1, 20_000, 1)
            ],
            actionOverride: ShintenOnlyStates);
        Assert.Equal(ResolverOutcome.NoDecision, ogcd(soloHighEndFrame, ctx).Outcome);
    }

    [Fact]
    public void UrgentShohaPreemptsSeneiAndZanshinAndBurstAlignmentHoldsOgiAndMidareBeforeRaidWindow()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 满 3 层剑压且奥义斩浪就绪时，照破优先于闪影与残心先行倾泻，防止下发奥义斩浪溢出剑压。
        var shohaUrgentFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(75, 3, SamuraiSen.None, SamuraiKaeshi.None),
            isDummy: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.OgiNamikiriReadyStatus, 1, 25_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.ZanshinReadyStatus, 1, 25_000, 1)
            ],
            actionOverride: s => s.CanonicalId is IkishotenId or MeikyoShisuiId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 60_000 }
                : s);
        var shohaResult = ogcd(shohaUrgentFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, shohaResult.Outcome);
        Assert.Equal("shoha", shohaResult.Intent.ActionKey.Value);

        // 2. 附带 125s 时间轴爆发窗且当前处于 123s（距开窗仅 2s）时：
        //    - 奥义斩浪（剩余 25s）等待即将开启的时间轴爆发窗；
        //    - 3 闪雪月花（未处于连击中段）让位 1 GCD 垫刃风/晓风以吃满团辅。
        var partyWithBuffer = new[]
        {
            new PartyMemberSnapshot(1, 1, JobId.Samurai, 100, 100_000, 100_000, 10_000, 10_000, false),
            new PartyMemberSnapshot(2, 1003, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false)
        };
        var ogiHoldFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isDummy: true,
            combatElapsedMs: 123_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.OgiNamikiriReadyStatus, 1, 25_000, 1)
            ],
            actionOverride: s => s.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId
                or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId
                ? s with { IsUsable = false }
                : s) with
        {
            Party = partyWithBuffer
        };
        var midareHoldFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Setsu | SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            isDummy: true,
            combatElapsedMs: 123_000,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1)
            ],
            actionOverride: s => s.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId
                or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId
                or OgiNamikiriId or TendoSetsugekkaId
                ? s with { IsUsable = false }
                : s) with
        {
            Party = partyWithBuffer
        };
        var burstAt125k = new TimelineSchedule(
            lengthMs: 180_000,
            segments: [],
            dotBlacklist: [],
            targets: [],
            burstWindows: [new TimelineBurstWindow(125_000, 145_000, TimelineBurstMode.Allowed)]);
        InRotation(World(), (_, loaded) =>
        {
            loaded.Ui.PublishFrame();
            loaded.Rotation.SettingsValues = loaded.Ui.ContractSettings;
            var gcdKey = loaded.Rotation.ResolverRegistrations.Single(r => r.Lane == ResolverLane.Gcd).Key;
            var epoch = App.Resolve<ICombatRoutineService>().Snapshot.Epoch;

            var ogiHoldResult = loaded.Rotation.Resolve(ogiHoldFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, ogiHoldResult.Outcome);
            Assert.Equal("hakaze", ogiHoldResult.Intent.ActionKey.Value);

            var midareHoldResult = loaded.Rotation.Resolve(midareHoldFrame, gcdKey, epoch);
            Assert.Equal(ResolverOutcome.Execute, midareHoldResult.Outcome);
            Assert.Equal("hakaze", midareHoldResult.Intent.ActionKey.Value);
            return true;
        }, burstAt125k);

        // 3. 单人无团辅木桩不等待团辅窗口，立即释放奥义斩浪与雪月花。
        var soloOgiFrame = ogiHoldFrame with
        {
            Party = new[] { partyWithBuffer[0] },
            Encounter = ogiHoldFrame.Encounter with { IsHighEndDuty = false }
        };
        Assert.Equal("ogi-namikiri", gcd(soloOgiFrame, ctx).Intent.ActionKey.Value);

        var soloMidareFrame = midareHoldFrame with
        {
            Party = new[] { partyWithBuffer[0] },
            Encounter = midareHoldFrame.Encounter with { IsHighEndDuty = false }
        };
        Assert.Equal("midare-setsugekka", gcd(soloMidareFrame, ctx).Intent.ActionKey.Value);
    }

    [Theory]
    [InlineData(3852u, KaeshiGokenId, "kaeshi-goken", 3)]
    [InlineData(3852u, KaeshiGokenId, "kaeshi-goken", 1)]
    [InlineData(4216u, KaeshiSetsugekkaId, "kaeshi-setsugekka", 3)]
    [InlineData(4217u, TendoKaeshiGokenId, "tendo-kaeshi-goken", 3)]
    [InlineData(4218u, TendoKaeshiSetsugekkaId, "tendo-kaeshi-setsugekka", 1)]
    public void TsubameStatusDrivesMatchingKaeshiWhenGaugeKaeshiIsNone(
        uint readyStatusId,
        uint usableKaeshiActionId,
        string expectedActionKey,
        int enemyCount)
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        var frame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, readyStatusId, 1, 20_000, 1)
            ],
            actionOverride: state =>
                state.CanonicalId == usableKaeshiActionId
                    ? state with { IsUsable = true }
                    : state.CanonicalId is KaeshiNamikiriId or KaeshiGokenId or TendoKaeshiGokenId
                        or KaeshiSetsugekkaId or TendoKaeshiSetsugekkaId
                        ? state with { IsUsable = false }
                        : state);

        if (enemyCount > 1)
        {
            var enemies = Enumerable.Range(0, enemyCount).Select(index =>
                new EntitySnapshot(
                    Enemy + (ulong)index, (uint)(Enemy + (ulong)index), CombatEntityCategory.Hostile,
                    new Vector3(2.5f, 0f, index - 1f), 0.5f, 0f,
                    false, false, null, null, true, true, false, true, 100_000, 100_000, 0, 0, null)).ToArray();
            frame = frame with { Entities = enemies };
        }

        var result = gcd(frame, ctx);
        Assert.Equal(ResolverOutcome.Execute, result.Outcome);
        Assert.Equal(expectedActionKey, result.Intent.ActionKey.Value);
    }

    [Fact]
    public void DisengageTwoSenWithTendoPreservesTendoAndDualBossMultiDotsHiganbanaAndWorldHintsDowntimeSkipsDot()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ctx = new ResolverContext(1, default);

        // 1. 单目标 4.5y 脱离近战且持天道 + 2 闪时，不得烧掉天道去打单目标天道五剑/天下五剑。
        var disengageTendoFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            distance: 4.5f,
            isBoss: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.TendoStatus, 1, 20_000, 1)
            ],
            actionOverride: s => s.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId
                or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId or OgiNamikiriId
                ? s with { IsUsable = false }
                : s);
        var disengageResult = gcd(disengageTendoFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, disengageResult.Outcome);
        Assert.NotEqual("tendo-goken", disengageResult.Intent.ActionKey.Value);
        Assert.NotEqual("tenka-goken", disengageResult.Intent.ActionKey.Value);

        // 2. 双 Boss 4.5y 范围内主目标已挂彼岸花且持有 1 闪（非明镜止水）时，自动给 6y 内副 Boss 补 1200 威力彼岸花。
        const ulong secondBossId = Enemy + 1;
        var dualBossFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.Getsu, SamuraiKaeshi.None),
            distance: 4.5f,
            isBoss: true,
            statuses:
            [
                new StatusSnapshot(1, FugetsuStatus, 1, 30_000, 1),
                new StatusSnapshot(1, FukaStatus, 1, 30_000, 1),
                new StatusSnapshot(Enemy, HiganbanaStatus, 1, 45_000, 1)
            ],
            actionOverride: HiganbanaOnlyStates);
        var primaryBoss = dualBossFrame.Entities.Span[0];
        var offBoss = primaryBoss with { ObjectId = secondBossId, DataId = (uint)secondBossId, PositionYalms = new Vector3(-4.5f, 0f, 0f) };
        dualBossFrame = dualBossFrame with { Entities = new[] { primaryBoss, offBoss } };
        var multiDotResult = gcd(dualBossFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, multiDotResult.Outcome);
        Assert.Equal("higanbana", multiDotResult.Intent.ActionKey.Value);
        Assert.Equal(ActionTargetKind.ObjectId, multiDotResult.Intent.Target.Kind);
        Assert.Equal(secondBossId, multiDotResult.Intent.Target.Value);

        var invincibleOffBoss = dualBossFrame with
        {
            Entities = new[] { primaryBoss, offBoss with { IsInvincible = true } }
        };
        Assert.False(IsHiganbana(gcd(invincibleOffBoss, ctx)));

        // 3. WorldHints 指示 3s 后停手时，即使无时间轴也跳过 60s 彼岸花。
        var downtimeHintFrame = dualBossFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextDowntimeInMs = 3_000 }
        };
        var downtimeResult = gcd(downtimeHintFrame, ctx);
        Assert.NotEqual("higanbana", downtimeResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void OffensiveThirdEyeTriggersForKenkiWithAutoMitOffPreDumpsNearCapAndWorksWhileUntargetable()
    {
        var frozen = FreezeSamuraiRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var defaultCtx = new ResolverContext(1, default);

        ActionStateSnapshot ThirdEyeFocusedStates(ActionStateSnapshot state) =>
            state.ActionKey.Value is "ikishoten" or "meikyo-shisui" or "senei" or "guren" or "zanshin" or "shoha"
                or "gyoten" or "yaten" or "true-north"
                ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                : state;

        StatusSnapshot[] healthyBuffs =
        [
            new(1, FugetsuStatus, 1, 30_000, 1),
            new(1, FukaStatus, 1, 30_000, 1),
        ];

        // 1. AutoMitigationEnabled=false 且 WorldHints.NextRaidwideInMs=1600 -> 主动开启心眼/天眼通赚 +10 剑气。
        var raidwideFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: healthyBuffs,
            actionOverride: ThirdEyeFocusedStates) with
        {
            AutoMitigationEnabled = false,
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 1_600 },
        };
        var raidwideDecision = ogcd(raidwideFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, raidwideDecision.Outcome);
        Assert.Equal("third-eye", raidwideDecision.Intent.ActionKey.Value);

        // 2. AutoMitigationEnabled=false 且 WorldHints.NextPersonalDamageInMs=2000 -> 同样触发心眼/天眼通。
        var personalFrame = raidwideFrame with
        {
            WorldHints = new WorldHints { IsAvailable = true, NextPersonalDamageInMs = 2_000 },
        };
        var personalDecision = ogcd(personalFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, personalDecision.Outcome);
        Assert.Equal("third-eye", personalDecision.Intent.ActionKey.Value);

        // 3. 玩家显式关闭 auto-third-eye-kenki 开关时，不再因赚剑气自动触发心眼/天眼通。
        var disabledCtx = new ResolverContext(
            1,
            default,
            new Dictionary<string, SettingValue>(StringComparer.Ordinal)
            {
                ["auto-third-eye-kenki"] = SettingValue.FromBool(false),
            });
        var disabledDecision = ogcd(raidwideFrame, disabledCtx);
        if (disabledDecision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("third-eye", disabledDecision.Intent.ActionKey.Value);

        // 4. 剑气 >= 95 且距伤害 3.8s（落在预泄窗 <= 4.2s、常规天眼窗 3.4s 外）：先泄震天腾出剑气槽，不白白溢出 +10 剑气。
        var nearCapFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(95, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: healthyBuffs,
            actionOverride: ThirdEyeFocusedStates) with
        {
            AutoMitigationEnabled = false,
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 3_800 },
        };
        var preDumpDecision = ogcd(nearCapFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, preDumpDecision.Outcome);
        Assert.Equal("shinten", preDumpDecision.Intent.ActionKey.Value);

        // 5. Boss 上天/脱目标且距全屏判定 1.2s：UrgentOffensiveThirdEye 依然无目标开启心眼/天眼通。
        var untargetableFrame = raidwideFrame with
        {
            CurrentTarget = default,
            Player = raidwideFrame.Player with { CurrentTargetObjectId = null },
            Entities = Array.Empty<EntitySnapshot>(),
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 1_200 },
        };
        var untargetableDecision = ogcd(untargetableFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, untargetableDecision.Outcome);
        Assert.Equal("third-eye", untargetableDecision.Intent.ActionKey.Value);

        // 6. 无脚本兜底（WorldHints 不可用）：敌对目标正在直接点名本地玩家读条（剩余 1.5s）时仍开启心眼/天眼通。
        var enemyEntity = raidwideFrame.Entities.Span[0] with
        {
            IsCasting = true,
            CastTargetObjectId = raidwideFrame.Player.ObjectId,
            CastRemainingMs = 1_500,
        };
        var directCastFrame = raidwideFrame with
        {
            WorldHints = default,
            Entities = new[] { enemyEntity },
        };
        var directCastDecision = ogcd(directCastFrame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, directCastDecision.Outcome);
        Assert.Equal("third-eye", directCastDecision.Intent.ActionKey.Value);

        // 7. 等级同步至 Lv6（仅有心眼、未升级天眼通）时同样正常工作。
        var lv6Frame = raidwideFrame with
        {
            Player = raidwideFrame.Player with { Level = 6 },
            Encounter = raidwideFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 6 },
        };
        var lv6Decision = ogcd(lv6Frame, defaultCtx);
        Assert.Equal(ResolverOutcome.Execute, lv6Decision.Outcome);
        Assert.Equal("third-eye", lv6Decision.Intent.ActionKey.Value);

        // 8. 已有心眼/天眼通 Buff 或距离伤害过早（5.0s）/过晚（200ms）时均不误触发。
        var activeBuffFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
            statuses: [.. healthyBuffs, new(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.TengentsuStatus, 1, 3_000, 1)],
            actionOverride: ThirdEyeFocusedStates) with
        {
            AutoMitigationEnabled = false,
            WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 1_600 },
        };
        var activeBuffDecision = ogcd(activeBuffFrame, defaultCtx);
        if (activeBuffDecision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("third-eye", activeBuffDecision.Intent.ActionKey.Value);

        var tooEarlyDecision = ogcd(raidwideFrame with { WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 5_000 } }, defaultCtx);
        if (tooEarlyDecision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("third-eye", tooEarlyDecision.Intent.ActionKey.Value);

        var tooLateDecision = ogcd(raidwideFrame with { WorldHints = new WorldHints { IsAvailable = true, NextRaidwideInMs = 200 } }, defaultCtx);
        if (tooLateDecision.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("third-eye", tooLateDecision.Intent.ActionKey.Value);
    }

    [Fact]
    public void PostDowntimeWithoutFugetsuRestoresBuffBeforeFinishingSenAndSpendingKenki()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        ActionStateSnapshot NoKaeshiOrOgi(ActionStateSnapshot state) =>
            state.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId
                or KaeshiNamikiriId or OgiNamikiriId or TendoSetsugekkaId or TendoGokenId
                ? state with { IsUsable = false }
                : state;

        // 1. 复生/长转场后持有月+花两闪且在明镜止水中，但风月+风花均丢失：先打月光补 +13% 风月，严禁直接雪风凑三闪。
        var meikyoNoBuffsFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.Getsu | SamuraiSen.Ka, SamuraiKaeshi.None),
            isBoss: true,
            statuses: [new(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.MeikyoShisuiStatus, 1, 15_000, 2)],
            actionOverride: NoKaeshiOrOgi);
        var meikyoGcd = gcd(meikyoNoBuffsFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, meikyoGcd.Outcome);
        Assert.Equal("gekko", meikyoGcd.Intent.ActionKey.Value);

        // 2. 满三闪但无风月（非斩杀/非即将上天）：先打起手连击补风月，不空打无 +13% 增伤的雪月花。
        var threeSenNoFugetsuFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.Getsu | SamuraiSen.Ka | SamuraiSen.Setsu, SamuraiKaeshi.None),
            isBoss: true,
            statuses: [new(1, FukaStatus, 1, 20_000, 1)],
            actionOverride: NoKaeshiOrOgi);
        var holdMidareGcd = gcd(threeSenNoFugetsuFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, holdMidareGcd.Outcome);
        Assert.NotEqual("midare-setsugekka", holdMidareGcd.Intent.ActionKey.Value);
        Assert.NotEqual("tendo-setsugekka", holdMidareGcd.Intent.ActionKey.Value);

        // 3. 无风月且剑气未溢（70 < 90）：不裸泄残心、照破与非防溢出震天。
        var noFugetsuOgcdFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(70, 3, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: true,
            statuses:
            [
                new(1, FukaStatus, 1, 20_000, 1),
                new(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.ZanshinReadyStatus, 1, 20_000, 1),
            ],
            actionOverride: s => s.ActionKey.Value is "ikishoten" or "meikyo-shisui" or "senei" or "guren" or "true-north"
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                : s);
        var noFugetsuOgcd = ogcd(noFugetsuOgcdFrame, ctx);
        if (noFugetsuOgcd.Outcome == ResolverOutcome.Execute)
        {
            Assert.NotEqual("zanshin", noFugetsuOgcd.Intent.ActionKey.Value);
            Assert.NotEqual("shoha", noFugetsuOgcd.Intent.ActionKey.Value);
            Assert.NotEqual("shinten", noFugetsuOgcd.Intent.ActionKey.Value);
        }
    }

    [Fact]
    public void MeikyoProtectsStarterComboAndSkipsDyingAddsAndLastMeikyoStackRefreshesHiganbana()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        StatusSnapshot[] healthyBuffs =
        [
            new(1, FugetsuStatus, 1, 30_000, 1),
            new(1, FukaStatus, 1, 30_000, 1),
        ];

        ActionStateSnapshot OnlyMeikyoReady(ActionStateSnapshot state) =>
            state.ActionKey.Value == "meikyo-shisui"
                ? state with { IsUsable = true, IsOffCooldown = true, CurrentCharges = 1, MaximumCharges = 2, NextChargeRemainingMs = 40_000 }
                : state.ActionKey.Value is "ikishoten" or "senei" or "guren" or "zanshin" or "shoha"
                    or "shinten" or "kyuten" or "gyoten" or "true-north"
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                    : state;

        // 1. 常规期（非团辅爆发、非明镜满层溢出）已打刃风/晓风起手连击时，不强开明镜断掉连击。
        var starterComboBase = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: true,
            combatElapsedMs: 35_000,
            statuses: healthyBuffs,
            actionOverride: OnlyMeikyoReady);
        var starterComboFrame = starterComboBase with
        {
            Player = starterComboBase.Player with { Combo = new ComboSnapshot(HakazeId, 25_000) },
        };
        var starterComboOgcd = ogcd(starterComboFrame, ctx);
        if (starterComboOgcd.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("meikyo-shisui", starterComboOgcd.Intent.ActionKey.Value);

        // 2. 非 Boss 残血小怪（HP <= 10%）且明镜非即将满层溢出：不把明镜交在残血小怪上。
        var dyingAddFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: false,
            targetHp: 5_000,
            targetMaxHp: 100_000,
            combatElapsedMs: 35_000,
            statuses: healthyBuffs,
            actionOverride: OnlyMeikyoReady);
        var dyingAddOgcd = ogcd(dyingAddFrame, ctx);
        if (dyingAddOgcd.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("meikyo-shisui", dyingAddOgcd.Intent.ActionKey.Value);

        // 3. 明镜仅剩最后 1 层且持有 1 闪、彼岸花剩余 4s（<= 5s 续花窗）：允许直接补彼岸花防断 Dot。
        var lastStackDotFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Getsu, SamuraiKaeshi.None),
            isBoss: true,
            statuses:
            [
                .. healthyBuffs,
                new(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.MeikyoShisuiStatus, 1, 10_000, 1),
                new(Enemy, HiganbanaStatus, 1, 4_000, 1),
            ],
            actionOverride: HiganbanaOnlyStates);
        var dotResult = gcd(lastStackDotFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, dotResult.Outcome);
        Assert.Equal("higanbana", dotResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void IaijutsuAndOgiRespectWorldHintsMaxCastTimeAndPostCancelMovePressureDebounce()
    {
        var frozen = FreezeSamuraiRotation();
        var gcd = frozen.ResolverHandlers["Gcd:samurai-gcd"];
        var resolverCtx = new ResolverContext(1, default);
        var lifecycleCtx = new LifecycleContext(1, default);

        StatusSnapshot[] healthyBuffs =
        [
            new(1, FugetsuStatus, 1, 30_000, 1),
            new(1, FukaStatus, 1, 30_000, 1),
        ];

        ActionStateSnapshot NoKaeshiOrOgi(ActionStateSnapshot state) =>
            state.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId
                or KaeshiNamikiriId or OgiNamikiriId or TendoSetsugekkaId or TendoGokenId
                ? state with { IsUsable = false }
                : state;

        // 1. Lv100 读条 1.3s：MaxCastTimeMs = 1100 (< 1300) 时暂缓雪月花，MaxCastTimeMs = 1500 (>= 1300) 时正常读条。
        var threeSenBase = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.Getsu | SamuraiSen.Ka | SamuraiSen.Setsu, SamuraiKaeshi.None),
            isBoss: true,
            statuses: healthyBuffs,
            actionOverride: NoKaeshiOrOgi);

        var tightWindowFrame = threeSenBase with
        {
            WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 1_100 },
        };
        var tightResult = gcd(tightWindowFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, tightResult.Outcome);
        Assert.NotEqual("midare-setsugekka", tightResult.Intent.ActionKey.Value);

        var safeWindowFrame = threeSenBase with
        {
            WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 1_500 },
        };
        var safeResult = gcd(safeWindowFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, safeResult.Outcome);
        Assert.Equal("midare-setsugekka", safeResult.Intent.ActionKey.Value);

        // 2. Lv70 同步读条 1.8s（< 74 级特性）：MaxCastTimeMs = 1500 (< 1800) 时依然暂缓雪月花。
        var lv70TightFrame = safeWindowFrame with
        {
            Player = safeWindowFrame.Player with { Level = 70 },
            Encounter = safeWindowFrame.Encounter with { IsLevelSynced = true, SyncedLevel = 70 },
        };
        var lv70TightResult = gcd(lv70TightFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, lv70TightResult.Outcome);
        Assert.NotEqual("midare-setsugekka", lv70TightResult.Intent.ActionKey.Value);

        // 3. 奥义斩浪同样受 WorldHints.MaxCastTimeMs < 1300 保护。
        var ogiBase = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(20, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: true,
            statuses: [.. healthyBuffs, new(1, AEAssist4.Jobs.Samurai.SamuraiJobFacts.OgiNamikiriReadyStatus, 1, 20_000, 1)],
            actionOverride: s => s.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId or KaeshiNamikiriId
                ? s with { IsUsable = false }
                : s);
        var ogiTightResult = gcd(ogiBase with { WorldHints = new WorldHints { IsAvailable = true, MaxCastTimeMs = 1_100 } }, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, ogiTightResult.Outcome);
        Assert.NotEqual("ogi-namikiri", ogiTightResult.Intent.ActionKey.Value);

        // 4. 机制走位压力下刚发生 CastCancelled：450ms 防抖窗内不立刻复读雪月花，窗后站稳恢复读条。
        var castFrame = threeSenBase with
        {
            Header = threeSenBase.Header with { SampledAtMs = 5_000 },
            Player = threeSenBase.Player with { IsCasting = true, CastActionId = MidareSetsugekkaId, CastRemainingMs = 500 },
            ExecutionWindow = threeSenBase.ExecutionWindow with { CanSubmitGcd = false, GcdRemainingMs = 2_000 },
        };
        frozen.Update?.Invoke(castFrame, lifecycleCtx);

        var cancelUnderPressureFrame = threeSenBase with
        {
            Header = threeSenBase.Header with { SampledAtMs = 5_200 },
            Events = new CombatEventBatch(5_000, 5_200, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.CastCancelled, 1, MidareSetsugekkaId, 5_150, 1, 10) }),
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = false, MaxCastTimeMs = 1_500 },
        };
        frozen.Update?.Invoke(cancelUnderPressureFrame, lifecycleCtx);
        var debounceResult = gcd(cancelUnderPressureFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, debounceResult.Outcome);
        Assert.NotEqual("midare-setsugekka", debounceResult.Intent.ActionKey.Value);

        var settledSafeFrame = threeSenBase with
        {
            Header = threeSenBase.Header with { SampledAtMs = 5_800 },
            WorldHints = new WorldHints { IsAvailable = true, IsPositionSafe = true, MaxCastTimeMs = 2_500 },
        };
        frozen.Update?.Invoke(settledSafeFrame, lifecycleCtx);
        var resumedResult = gcd(settledSafeFrame, resolverCtx);
        Assert.Equal(ResolverOutcome.Execute, resumedResult.Outcome);
        Assert.Equal("midare-setsugekka", resumedResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void GyotenMeleeDoesNotDumpOnSoloSelfCadenceAndHonorsRejectionBackoff()
    {
        var frozen = FreezeSamuraiRotation();
        var ogcd = frozen.ResolverHandlers["Ogcd:samurai-ogcd"];
        var ctx = new ResolverContext(1, default);

        StatusSnapshot[] healthyBuffs =
        [
            new(1, FugetsuStatus, 1, 30_000, 1),
            new(1, FukaStatus, 1, 30_000, 1),
        ];

        ActionStateSnapshot OnlyGyotenReady(ActionStateSnapshot state) =>
            state.ActionKey.Value == "gyoten"
                ? state with { IsUsable = true, IsOffCooldown = true }
                : state.ActionKey.Value is "ikishoten" or "meikyo-shisui" or "senei" or "guren" or "zanshin"
                    or "shoha" or "shinten" or "kyuten" or "true-north" or "third-eye"
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 50_000 }
                    : state;

        // 1. 近战范围内仅持 10 剑气且无团辅/时间轴爆发/斩杀：不无故在近战贴脸白烧晓天（100 威力/10 剑气劣于震天 100 威力/10 剑气且损失突进）。
        var meleeSoloFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(10, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 2.5f,
            isBoss: true,
            statuses: healthyBuffs,
            actionOverride: OnlyGyotenReady);
        var meleeSoloResult = ogcd(meleeSoloFrame, ctx);
        if (meleeSoloResult.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("gyoten", meleeSoloResult.Intent.ActionKey.Value);

        // 2. 脱离近战（10y）但 200ms 前晓天刚被引擎 Rejected：500ms 退避期内不刷屏重发；退避过期后恢复突进。
        var disengagedBase = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None),
            distance: 10f,
            isBoss: true,
            statuses: healthyBuffs,
            actionOverride: OnlyGyotenReady);
        var rejectedEntry = new ExecutionHistoryEntry(
            Sequence: 1,
            AttemptId: new AttemptId(1, 1),
            RequestId: null,
            ActionKey: new ActionCatalogKey("gyoten"),
            ActualId: GyotenId,
            ActorObjectId: 1,
            TargetObjectId: Enemy,
            TargetLocationYalms: null,
            OccurredAtMs: 4_800,
            State: ExecutionHistoryState.Rejected,
            Evidence: ExecutionEvidenceKind.HostCancellation);

        var backoffFrame = disengagedBase with
        {
            Header = disengagedBase.Header with { SampledAtMs = 5_000 },
            ExecutionHistory = new ExecutionHistory(new[] { rejectedEntry }),
        };
        var backoffResult = ogcd(backoffFrame, ctx);
        if (backoffResult.Outcome == ResolverOutcome.Execute)
            Assert.NotEqual("gyoten", backoffResult.Intent.ActionKey.Value);

        var afterBackoffFrame = backoffFrame with
        {
            Header = disengagedBase.Header with { SampledAtMs = 5_600 },
        };
        var afterBackoffResult = ogcd(afterBackoffFrame, ctx);
        Assert.Equal(ResolverOutcome.Execute, afterBackoffResult.Outcome);
        Assert.Equal("gyoten", afterBackoffResult.Intent.ActionKey.Value);
    }

    [Fact]
    public void MitigationFeintSetsIsPreparationWhenThirdEyeCanFollowUp()
    {
        var frozen = FreezeSamuraiRotation();
        var ctx = new ResolverContext(1, default);

        var baseFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: true);
        var canFollowUpFrame = baseFrame with
        {
            Header = new(5_000, 1, 1),
            ExecutionWindow = baseFrame.ExecutionWindow with
            {
                GcdRemainingMs = 1_500,
                RemainingWeaveCapacity = 2,
                WeaveLockBudgetMs = 600,
                EstimatedLatencyMs = 50,
                SafetyMarginMs = 50,
            }
        };

        var prepFeint = frozen.Mitigation!(canFollowUpFrame, ctx, new MitigationRequest(Enemy, 1_000, 7_500));
        Assert.NotNull(prepFeint);
        Assert.Equal("feint", prepFeint.Value.ActionKey.Value);
        Assert.True(prepFeint.Value.IsPreparation);

        var thirdEyeOnCdFrame = BuildSamuraiFrame(
            frozen.ActionCatalog,
            new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None),
            isBoss: true,
            actionOverride: s => s.CanonicalId == ThirdEyeId
                ? s with { IsUsable = false, IsOffCooldown = false, CooldownRemainingMs = 12_000 }
                : s) with
        {
            Header = new(5_000, 1, 1),
            ExecutionWindow = canFollowUpFrame.ExecutionWindow,
        };
        var soloFeint = frozen.Mitigation!(thirdEyeOnCdFrame, ctx, new MitigationRequest(Enemy, 1_000, 7_500));
        Assert.NotNull(soloFeint);
        Assert.Equal("feint", soloFeint.Value.ActionKey.Value);
        Assert.False(soloFeint.Value.IsPreparation);
    }

    private static FrozenRotation FreezeSamuraiRotation()
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        var assemblyPath = Path.Combine(packageDir, "SamuraiAI.dll");
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static bool IsHiganbana(ResolverResult result) =>
        result.Outcome == ResolverOutcome.Execute
        && result.Intent.ActionKey.Value == "higanbana";

    private static ActionStateSnapshot HiganbanaOnlyStates(ActionStateSnapshot state) =>
        state.CanonicalId is KaeshiGokenId or KaeshiSetsugekkaId or TendoKaeshiGokenId or TendoKaeshiSetsugekkaId
            or KaeshiNamikiriId or OgiNamikiriId or TendoSetsugekkaId or TendoGokenId or MidareSetsugekkaId or TenkaGokenId
            ? state with { IsUsable = false }
            : state;

    private static CombatFrame BuildSamuraiFrame(
        ActionCatalog catalog,
        SamuraiGauge gauge,
        float distance = 2.5f,
        bool moving = false,
        bool inCombat = true,
        bool isDungeon = false,
        bool inBossBattle = false,
        bool? isBoss = false,
        bool isDummy = false,
        bool? targetCasting = false,
        bool? isPlayerCharacter = false,
        uint targetHp = 100_000,
        uint targetMaxHp = 100_000,
        long? prePullOpenMs = null,
        bool pullWindowOpen = false,
        long? combatElapsedMs = null,
        StatusSnapshot[]? statuses = null,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.Samurai, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: moving, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: inCombat, CurrentTargetObjectId: Enemy);
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Samurai, 100, 100_000, 100_000, 10_000, 10_000, false));
        harness.Gauge = new JobGaugePayload(JobGaugeKind.Samurai, 1, null) { Samurai = gauge };
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? (combatElapsedMs ?? 5_000) : null, prePullOpenMs, 1, 1,
            DutyState.InProgress, 1, false, !isDungeon, false, 100)
        {
            IsDungeon = isDungeon,
            InBossBattle = inBossBattle
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(Enemy);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            Enemy, (uint)Enemy, CombatEntityCategory.Hostile, new Vector3(distance, 0, 0), 0.5f, 0f,
            false, targetCasting, null, null, true, true, false, inCombat, targetHp, targetMaxHp, 0, 0, null, IsDummy: isDummy)
        {
            IsBoss = isBoss,
            IsPlayerCharacter = isPlayerCharacter
        });
        harness.Statuses.Clear();
        if (statuses is not null)
            harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(catalog.Entries.Select(static e =>
            new ActionSamplerEntry(e.Key, e.CanonicalId, (byte)e.Kind, (byte)e.TargetCompatibility, e.RequiresReplacementResolution)).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (actionOverride is not null)
        {
            var overridden = captured.ActionStates.ToArray();
            for (var i = 0; i < overridden.Length; i++)
                overridden[i] = actionOverride(overridden[i]);
            captured = captured with { ActionStates = overridden };
        }

        return captured with
        {
            AutoTrueNorthEnabled = true,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: 2_500,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 2,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: false,
                ClosedForCycle: false,
                PrePullOpenMs: prePullOpenMs)
            {
                PullWindowOpen = pullWindowOpen
            }
        };
    }

    private sealed class ReachabilityFrame(CombatFrame inner, Func<ActionCatalogKey, ulong, bool?> reachability) : ICombatFrame
    {
        public CombatFrameHeader Header => inner.Header;
        public PlayerSnapshot Player => inner.Player;
        public CurrentTargetSnapshot CurrentTarget => inner.CurrentTarget;
        public ReadOnlyMemory<PartyMemberSnapshot> Party => inner.Party;
        public ReadOnlyMemory<EntitySnapshot> Entities => inner.Entities;
        public ReadOnlyMemory<StatusSnapshot> Statuses => inner.Statuses;
        public JobGaugePayload? JobGauge => inner.JobGauge;
        public ReadOnlyMemory<ActionStateSnapshot> ActionStates => inner.ActionStates;
        public bool? IsActionTargetReachable(ActionCatalogKey action, ulong targetObjectId) => reachability(action, targetObjectId);
        public EncounterSnapshot Encounter => inner.Encounter;
        public ExecutionWindow ExecutionWindow => inner.ExecutionWindow;
        public CombatEventBatch Events => inner.Events;
        public ExecutionHistory ExecutionHistory => inner.ExecutionHistory;
        public PriorityRequestHistory PriorityRequestHistory => inner.PriorityRequestHistory;
        public TargetMemorySnapshot TargetMemory => inner.TargetMemory;
        public ActionStateIndex ActionIndex => inner.ActionIndex;
        public StatusIndex StatusIndex => inner.StatusIndex;
        public EntityIndex EntityIndex => inner.EntityIndex;
        public EnemyListSnapshot EnemyList => inner.EnemyList;
        public ReadOnlyMemory<BlockedTarget> BlockedTargets => inner.BlockedTargets;
        public AoeTargetingDecision AoeTargeting => inner.AoeTargeting;
        public bool AutoMitigationEnabled => inner.AutoMitigationEnabled;
        public bool AutoTrueNorthEnabled => inner.AutoTrueNorthEnabled;
        public bool BurstDisabled => inner.BurstDisabled;
        public bool AoeDisabled => inner.AoeDisabled;
        public bool IsProactiveAttack => ((ICombatFrame)inner).IsProactiveAttack;
    }

    internal static void InstallBuiltSamuraiPackage(string acrRootDirectory)
    {
        var sourceDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder);
        if (!File.Exists(Path.Combine(sourceDir, "SamuraiAI.dll")))
            throw new FileNotFoundException($"Built package '{PackageFolder}' not found.", Path.Combine(sourceDir, "SamuraiAI.dll"));

        var destDir = Path.Combine(acrRootDirectory, PackageFolder);
        Directory.CreateDirectory(destDir);
        foreach (var source in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(sourceDir, source);
            var target = Path.Combine(destDir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }
    }

    private static SimulatedCombatWorld World(byte level = 100, int enemies = 1, float distance = 2.5f, uint hp = 100)
    {
        var pack = JobCatalog.For(JobId.Samurai)!;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Samurai, Level = 100, Role = JobRole.MeleeDps, CurrentHp = hp });
        world.SetEncounter(world.Encounter with { IsLevelSynced = level < 100, SyncedLevel = level < 100 ? level : null });
        world.DeclareRange(pack.World.ActionsForLevel(level));
        world.DeclareDamageModifiers(pack.World.DamageModifiers.ToArray());
        world.SetGauge(pack.World.CreateGaugeModel().GetPayload());
        world.SetCurrentTarget(Enemy);
        world.SetUserTargetObservation(TargetObservationOrigin.User, Enemy, CombatEntityCategory.Hostile);
        var hostiles = Enumerable.Range(0, enemies).Select(index =>
            Entity(Enemy + (ulong)index, CombatEntityCategory.Hostile, new Vector3(distance, 0, index - 1), 100_000));
        world.SetEntities([Entity(world.Player.ObjectId, CombatEntityCategory.Friendly, Vector3.Zero, hp), .. hostiles]);
        return world;
    }

    private static SimEntity Entity(ulong id, CombatEntityCategory category, Vector3 position, uint hp) =>
        new(new(id, (uint)id, category, position, 0.5f, 0, null, false, null, null, true,
            category == CombatEntityCategory.Hostile, false, true, hp, Math.Max(100, hp),
            10_000, 10_000, null, IsDummy: id == Enemy), $"Actor {id}");

    private static ActionAttempt[] Run(SimulatedCombatWorld world, int duration, params (string Key, bool Enabled)[] toggles) =>
        RunWithFrames(world, duration, null, toggles);

    private static ActionAttempt[] RunWithFrames(SimulatedCombatWorld world, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        RunWithTimeline(world, null, duration, beforeFrame, toggles);

    private static ActionAttempt[] RunWithTimeline(SimulatedCombatWorld world, TimelineSchedule? timeline, int duration,
        Action<SimulatedCombatWorld, int>? beforeFrame, params (string Key, bool Enabled)[] toggles) =>
        InRotation(world, (host, loaded) =>
        {
            var ui = loaded.Ui;
            foreach (var (key, enabled) in toggles)
            {
                if (key == "potion")
                    App.Resolve<Configuration>().CombatRoutine.AutoPotion = enabled;
                else
                    Assert.True(ui.SetControl(key, SettingValue.FromBool(enabled)));
            }
            ui.PublishFrame();
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < duration; elapsed += 100)
            {
                world.Advance(100);
                beforeFrame?.Invoke(world, elapsed + 100);
                host.MockFramework.TriggerFrame();
                host.MockFramework.TriggerFrame();
            }
            Assert.Equal(0u, world.LastFailureActionId);
            Assert.DoesNotContain(combat.Snapshot.Attempts,
                attempt => attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut);
            return combat.Snapshot.Attempts.Where(a => a.State is ActionAttemptState.Confirmed or ActionAttemptState.Submitted).ToArray();
        }, timeline: timeline);

    private static T InRotation<T>(SimulatedCombatWorld world, Func<MockDalamudHost, LoadedRotation, T> run,
        TimelineSchedule? timeline = null)
    {
        using var directory = new TemporaryDirectory();
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
            if (timeline is not null)
            {
                for (var i = overrides.Count - 1; i >= 0; i--)
                {
                    if (overrides[i].ServiceType == typeof(ICombatTimeline))
                        overrides.RemoveAt(i);
                }
                overrides.AddSingleton<ICombatTimeline>(new StaticTimeline(timeline));
            }
        });
        try
        {
            var manager = App.Resolve<RotationManager>();
            InstallBuiltSamuraiPackage(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));
            App.Resolve<Configuration>().TargetSelector.Enabled = false;
            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            host.MockFramework.TriggerFrame();
            return run(host, Assert.IsType<LoadedRotation>(manager.Snapshot.CurrentRotation));
        }
        finally
        {
            core.Dispose();
        }
    }

    private sealed class StaticTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(true, false, isPaused, inCombat, NoKeys, Control: false, Shift: false, Alt: false);
    }
}
