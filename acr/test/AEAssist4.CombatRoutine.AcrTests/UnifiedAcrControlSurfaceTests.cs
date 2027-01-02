using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 统一 ACR 控制面与能力导出回归测试：验证全部 23 个 ACR 均在可回收 <see cref="AssemblyLoadContext"/> 中注册了
/// 标准化的减伤/职能命令名，命令在就绪与冷却状态下可实际调度或正确拒绝，且 <see cref="AcrCapabilityExporter"/>
/// 能完整导出动作键、变更键与命令名。
/// </summary>
public sealed class UnifiedAcrControlSurfaceTests
{
    private static readonly NamedCommandContext EmptyContext = new(0, default);

    [Theory]
    [InlineData("BardAI", "BardAI.dll", JobId.Bard, new[] { "mit.party.troubadour", "mit.party.natures_minne", "util.cleanse.wardens_paean", "util.anti_kb" }, new[] { "dot", "hold_apex" })]
    [InlineData("MachinistAI", "MachinistAI.dll", JobId.Machinist, new[] { "mit.party.tactician", "mit.party.dismantle", "util.anti_kb" }, new[] { "no-splash" })]
    [InlineData("WarriorAI", "WarriorAI.dll", JobId.Warrior, new[] { "mit.party.reprisal", "mit.party.shake_it_off", "mit.self.rampart", "mit.self.vengeance", "mit.self.bloodwhetting", "mit.self.thrill", "mit.self.holmgang", "mit.ally.nascent_flash", "util.anti_kb", "util.provoke" }, new[] { "auto-pull", "reserve-dash", "auto-ranged-filler" })]
    [InlineData("WhiteMageAI", "WhiteMageAI.dll", JobId.WhiteMage, new[] { "mit.party.temperance", "mit.party.liturgy", "mit.party.plenary", "mit.ally.benison", "mit.ally.aquaveil", "util.anti_kb" }, new[] { "heal" })]
    [InlineData("PictomancerAI", "PictomancerAI.dll", JobId.Pictomancer, new[] { "mit.party.addle", "mit.party.tempera_grassa", "mit.self.tempera_coat", "util.anti_kb" }, new string[0])]
    [InlineData("PaladinAI", "PaladinAI.dll", JobId.Paladin, new[] { "mit.party.reprisal", "mit.party.divine_veil", "mit.party.passage_of_arms", "mit.self.rampart", "mit.self.sentinel", "mit.self.sheltron", "mit.self.bulwark", "mit.self.hallowed_ground", "mit.ally.intervention", "mit.ally.cover", "util.anti_kb", "util.provoke" }, new[] { "auto-pull", "reserve-dash", "auto-ranged-filler" })]
    [InlineData("DarkKnightAI", "DarkKnightAI.dll", JobId.DarkKnight, new[] { "mit.party.reprisal", "mit.party.dark_missionary", "mit.self.rampart", "mit.self.shadow_wall", "mit.self.dark_mind", "mit.self.oblation", "mit.self.blackest_night", "mit.self.living_dead", "mit.ally.blackest_night", "mit.ally.oblation", "util.anti_kb", "util.provoke" }, new[] { "auto-pull", "reserve-dash", "auto-ranged-filler" })]
    [InlineData("GunbreakerAI", "GunbreakerAI.dll", JobId.Gunbreaker, new[] { "mit.party.reprisal", "mit.party.heart_of_light", "mit.self.rampart", "mit.self.nebula", "mit.self.camouflage", "mit.self.heart_of_corundum", "mit.self.aurora", "mit.self.superbolide", "mit.ally.heart_of_corundum", "mit.ally.aurora", "util.anti_kb", "util.provoke" }, new[] { "auto-pull", "reserve-dash", "auto-ranged-filler" })]
    [InlineData("ScholarAI", "ScholarAI.dll", JobId.Scholar, new[] { "mit.party.sacred_soil", "mit.party.expedient", "mit.party.fey_illumination", "mit.party.seraph", "mit.party.seraphism", "mit.ally.excogitation", "mit.ally.protraction", "util.anti_kb" }, new[] { "heal", "quick-energy-drain" })]
    [InlineData("AstrologianAI", "AstrologianAI.dll", JobId.Astrologian, new[] { "mit.party.collective_unconscious", "mit.party.neutral_sect", "mit.party.macrocosmos", "mit.party.earthly_star", "mit.ally.exaltation", "mit.ally.celestial_intersection", "util.anti_kb" }, new[] { "heal" })]
    [InlineData("SageAI", "SageAI.dll", JobId.Sage, new[] { "mit.party.kerachole", "mit.party.holos", "mit.party.panhaima", "mit.party.philosophia", "mit.ally.taurochole", "mit.ally.haima", "mit.ally.krasis", "util.anti_kb" }, new[] { "heal" })]
    [InlineData("DancerAI", "DancerAI.dll", JobId.Dancer, new[] { "mit.party.shield_samba", "mit.party.improvisation", "mit.party.curing_waltz", "util.anti_kb" }, new string[0])]
    [InlineData("BlackMageAI", "BlackMageAI.dll", JobId.BlackMage, new[] { "mit.party.addle", "mit.self.manaward", "util.anti_kb" }, new[] { "auto-ley-lines", "auto-retrace", "auto-manafont", "auto-triplecast", "auto-swiftcast", "swiftcast-ice-entry", "auto-mobility", "save-polyglot" })]
    [InlineData("SummonerAI", "SummonerAI.dll", JobId.Summoner, new[] { "mit.party.addle", "mit.self.radiant_aegis", "util.anti_kb" }, new[] { "auto-swiftcast", "auto-crimson-cyclone" })]
    [InlineData("RedMageAI", "RedMageAI.dll", JobId.RedMage, new[] { "mit.party.addle", "mit.party.magick_barrier", "util.anti_kb" }, new[] { "auto-corps", "auto-displacement", "heal", "auto-raise" })]
    [InlineData("BlueMageAI", "BlueMageAI.dll", JobId.BlueMage, new[] { "mit.party.addle", "mit.party.gobskin", "mit.self.diamondback", "util.cleanse.exuviation", "util.anti_kb" }, new[] { "heal", "moon_flute", "final_sting" })]
    [InlineData("BeastmasterAI", "BeastmasterAI.dll", JobId.Beastmaster, new[] { "util.battlehorn_1", "util.battlehorn_2", "util.battlehorn_3", "mit.self.borrow" }, new[] { "auto-capture", "use-final-sting" })]
    [InlineData("MonkAI", "MonkAI.dll", JobId.Monk, new[] { "mit.party.feint", "mit.party.mantra", "mit.self.riddle_of_earth", "util.true_north", "util.anti_kb" }, new string[0])]
    [InlineData("DragoonAI", "DragoonAI.dll", JobId.Dragoon, new[] { "mit.party.feint", "util.true_north", "util.anti_kb" }, new[] { "auto-ranged-filler", "auto-damage-dash" })]
    [InlineData("NinjaAI", "NinjaAI.dll", JobId.Ninja, new[] { "mit.party.feint", "mit.self.shade_shift", "util.true_north", "util.anti_kb" }, new[] { "auto-ranged-filler", "auto-damage-dash" })]
    [InlineData("SamuraiAI", "SamuraiAI.dll", JobId.Samurai, new[] { "mit.party.feint", "mit.self.tengentsu", "util.true_north", "util.anti_kb" }, new[] { "auto-ranged-filler", "auto-damage-dash", "auto-third-eye-kenki" })]
    [InlineData("ReaperAI", "ReaperAI.dll", JobId.Reaper, new[] { "mit.party.feint", "mit.self.arcane_crest", "util.true_north", "util.anti_kb" }, new[] { "auto-enshroud", "auto-ranged-filler", "auto-arcane-crest" })]
    [InlineData("ViperAI", "ViperAI.dll", JobId.Viper, new[] { "mit.party.feint", "util.true_north", "util.anti_kb" }, new[] { "auto-ranged-filler" })]
    public void AllTwentyThreeAcrsRegisterStandardizedControlCommandsAndExportManifest(
        string folder,
        string assemblyName,
        JobId job,
        string[] expectedCommands,
        string[] expectedOverlayControls)
    {
        using var loaded = LoadPackageAndExport(folder, assemblyName, job);

        foreach (var cmd in expectedCommands)
            Assert.Contains(cmd, loaded.Manifest.CommandNames);

        Assert.Contains(FrameworkBurst.Enable, loaded.Manifest.MutationKeys);
        Assert.Contains(FrameworkBurst.Disable, loaded.Manifest.MutationKeys);
        Assert.Equal(loaded.Info.RotationId.Value, loaded.Manifest.AcrId);
        Assert.NotEmpty(loaded.Manifest.ActionKeys);

        // 验证命令处理器字典同样包含所有标准命令且无遗漏。
        foreach (var cmd in expectedCommands)
            Assert.True(loaded.Frozen.CommandHandlers.ContainsKey(cmd), $"Missing command handler for '{cmd}' in {folder}.");

        // 全职业统一：已收归宿主或移除的冗余/无副作用战前准备开关不再由各 ACR 重复声明。
        string[] forbiddenKeys =
        [
            "dungeon-save-burst",
            "potion",
            "auto_potion",
            "countdown-pull",
            "auto_mitigation",
            "auto-engagement",
            "auto-umbral-soul",
            "auto-paint",
            "auto-carbuncle",
            "auto-soulsow",
            "auto_fairy",
            "auto-meditation",
            "auto-form-shift",
            "auto-summon-battlehorn",
        ];
        if (loaded.Frozen.Ui is { } ui)
        {
            foreach (var key in forbiddenKeys)
            {
                Assert.DoesNotContain(ui.Controls, control => control.Key == key);
                Assert.DoesNotContain(ui.Settings, setting => setting.Key == key);
                Assert.DoesNotContain(ui.Mutations, mutation => mutation.SettingKey == key);
                Assert.DoesNotContain(ui.Panes, pane => pane.Kind == OverlayPaneKind.Controls && pane.ItemKeys.Contains(key));
            }

            var controlsPane = Assert.Single(ui.Panes, pane => pane.Kind == OverlayPaneKind.Controls);
            Assert.Equal(expectedOverlayControls, controlsPane.ItemKeys);
            // 正统四奶保留「自动治疗」默认可见；机工士「禁止溅射」(#252) 为默认可见开关；其余职业特定战术开关一律默认隐藏于浮层（可由玩家在面板管理中点亮显示）。
            var expectedDefaultHidden = job is JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage
                ? expectedOverlayControls.Where(key => key != "heal").ToArray()
                : job is JobId.Machinist
                    ? expectedOverlayControls.Where(key => key != "no-splash").ToArray()
                    : expectedOverlayControls;
            Assert.Equal(expectedDefaultHidden, controlsPane.DefaultHiddenKeys);
            if (job == JobId.Machinist)
                Assert.False(Assert.Single(ui.Controls, c => c.Key == "no-splash").DefaultValue.Bool);
            if (job is JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker)
                Assert.False(Assert.Single(ui.Controls, c => c.Key == "reserve-dash").DefaultValue.Bool);
        }
    }

    [Theory]
    [InlineData("BardAI", "BardAI.dll", JobId.Bard, "mit.party.troubadour", "troubadour", "util.anti_kb", "arms-length")]
    [InlineData("MachinistAI", "MachinistAI.dll", JobId.Machinist, "mit.party.tactician", "tactician", "util.anti_kb", "arms-length")]
    [InlineData("WarriorAI", "WarriorAI.dll", JobId.Warrior, "mit.party.reprisal", "reprisal", "util.anti_kb", "arms-length")]
    [InlineData("WhiteMageAI", "WhiteMageAI.dll", JobId.WhiteMage, "mit.party.temperance", "temperance", "util.anti_kb", "surecast")]
    [InlineData("PictomancerAI", "PictomancerAI.dll", JobId.Pictomancer, "mit.party.addle", "addle", "util.anti_kb", "surecast")]
    [InlineData("PaladinAI", "PaladinAI.dll", JobId.Paladin, "mit.party.reprisal", "reprisal", "util.anti_kb", "arms-length")]
    [InlineData("DarkKnightAI", "DarkKnightAI.dll", JobId.DarkKnight, "mit.party.reprisal", "reprisal", "util.anti_kb", "arms-length")]
    [InlineData("GunbreakerAI", "GunbreakerAI.dll", JobId.Gunbreaker, "mit.party.reprisal", "reprisal", "util.anti_kb", "arms-length")]
    [InlineData("ScholarAI", "ScholarAI.dll", JobId.Scholar, "mit.party.expedient", "expedient", "util.anti_kb", "surecast")]
    [InlineData("AstrologianAI", "AstrologianAI.dll", JobId.Astrologian, "mit.party.neutral_sect", "neutral-sect", "util.anti_kb", "surecast")]
    [InlineData("SageAI", "SageAI.dll", JobId.Sage, "mit.party.holos", "holos", "util.anti_kb", "surecast")]
    [InlineData("DancerAI", "DancerAI.dll", JobId.Dancer, "mit.party.shield_samba", "shield-samba", "util.anti_kb", "arms-length")]
    [InlineData("BlackMageAI", "BlackMageAI.dll", JobId.BlackMage, "mit.party.addle", "addle", "util.anti_kb", "surecast")]
    [InlineData("SummonerAI", "SummonerAI.dll", JobId.Summoner, "mit.party.addle", "addle", "util.anti_kb", "surecast")]
    [InlineData("RedMageAI", "RedMageAI.dll", JobId.RedMage, "mit.party.addle", "addle", "util.anti_kb", "surecast")]
    [InlineData("BlueMageAI", "BlueMageAI.dll", JobId.BlueMage, "mit.party.addle", "addle", "util.anti_kb", "surecast")]
    [InlineData("BeastmasterAI", "BeastmasterAI.dll", JobId.Beastmaster, "util.battlehorn_1", "battlehorn-1", "mit.self.borrow", "borrow")]
    [InlineData("MonkAI", "MonkAI.dll", JobId.Monk, "mit.party.feint", "feint", "util.anti_kb", "arms-length")]
    [InlineData("DragoonAI", "DragoonAI.dll", JobId.Dragoon, "mit.party.feint", "feint", "util.anti_kb", "arms-length")]
    [InlineData("NinjaAI", "NinjaAI.dll", JobId.Ninja, "mit.party.feint", "feint", "util.anti_kb", "arms-length")]
    [InlineData("SamuraiAI", "SamuraiAI.dll", JobId.Samurai, "mit.party.feint", "feint", "util.anti_kb", "arms-length")]
    [InlineData("ReaperAI", "ReaperAI.dll", JobId.Reaper, "mit.party.feint", "feint", "util.anti_kb", "arms-length")]
    [InlineData("ViperAI", "ViperAI.dll", JobId.Viper, "mit.party.feint", "feint", "util.anti_kb", "arms-length")]
    public void AllTwentyThreeAcrsStandardCommandsExecuteReadyActionsAndRejectCooldown(
        string folder,
        string assemblyName,
        JobId job,
        string primaryCommand,
        string expectedPrimaryActionKey,
        string secondaryCommand,
        string expectedSecondaryActionKey)
    {
        using var loaded = LoadPackageAndExport(folder, assemblyName, job);
        var frame = BuildFrame(job, loaded.Frozen.ActionCatalog, ready: true);

        var primary = loaded.Frozen.CommandHandlers[primaryCommand](frame, EmptyContext);
        Assert.Equal(NamedCommandOutcome.Execute, primary.Outcome);
        Assert.Equal(expectedPrimaryActionKey, primary.Intent.ActionKey.Value);

        var secondary = loaded.Frozen.CommandHandlers[secondaryCommand](frame, EmptyContext);
        Assert.Equal(NamedCommandOutcome.Execute, secondary.Outcome);
        Assert.Equal(expectedSecondaryActionKey, secondary.Intent.ActionKey.Value);

        var cooldownFrame = BuildFrame(job, loaded.Frozen.ActionCatalog, ready: false);
        Assert.Equal(NamedCommandOutcome.Rejected, loaded.Frozen.CommandHandlers[primaryCommand](cooldownFrame, EmptyContext).Outcome);
        Assert.Equal(NamedCommandOutcome.Rejected, loaded.Frozen.CommandHandlers[secondaryCommand](cooldownFrame, EmptyContext).Outcome);
    }

    [Fact]
    public void TankHealerAndPictomancerContextualMitigationCommandsExecuteExpectedActions()
    {
        // 战士：mit.self.bloodwhetting 与 mit.ally.nascent_flash
        using (var loaded = LoadPackageAndExport("WarriorAI", "WarriorAI.dll", JobId.Warrior))
        {
            var frame = BuildFrame(JobId.Warrior, loaded.Frozen.ActionCatalog, ready: true);

            var bloodwhetting = loaded.Frozen.CommandHandlers["mit.self.bloodwhetting"](frame, EmptyContext);
            Assert.Equal(NamedCommandOutcome.Execute, bloodwhetting.Outcome);
            Assert.Equal("raw-intuition", bloodwhetting.Intent.ActionKey.Value);

            var flash = loaded.Frozen.CommandHandlers["mit.ally.nascent_flash"](frame, EmptyContext);
            Assert.Equal(NamedCommandOutcome.Execute, flash.Outcome);
            Assert.Equal("nascent-flash", flash.Intent.ActionKey.Value);
        }

        // 白魔：mit.party.liturgy 与 mit.ally.benison
        using (var loaded = LoadPackageAndExport("WhiteMageAI", "WhiteMageAI.dll", JobId.WhiteMage))
        {
            var frame = BuildFrame(JobId.WhiteMage, loaded.Frozen.ActionCatalog, ready: true);

            var liturgy = loaded.Frozen.CommandHandlers["mit.party.liturgy"](frame, EmptyContext);
            Assert.Equal(NamedCommandOutcome.Execute, liturgy.Outcome);
            Assert.Equal("liturgy-of-the-bell", liturgy.Intent.ActionKey.Value);

            var benison = loaded.Frozen.CommandHandlers["mit.ally.benison"](frame, EmptyContext);
            Assert.Equal(NamedCommandOutcome.Execute, benison.Outcome);
            Assert.Equal("divine-benison", benison.Intent.ActionKey.Value);
        }

        // 绘灵法师：mit.self.tempera_coat 与 mit.party.tempera_grassa（未开涂层时先涂盾，已有涂层时切群盾）
        using (var loaded = LoadPackageAndExport("PictomancerAI", "PictomancerAI.dll", JobId.Pictomancer))
        {
            var frame = BuildFrame(JobId.Pictomancer, loaded.Frozen.ActionCatalog, ready: true);

            var coat = loaded.Frozen.CommandHandlers["mit.self.tempera_coat"](frame, EmptyContext);
            Assert.Equal(NamedCommandOutcome.Execute, coat.Outcome);
            Assert.Equal("tempera-coat", coat.Intent.ActionKey.Value);

            var grassaPrep = loaded.Frozen.CommandHandlers["mit.party.tempera_grassa"](frame, EmptyContext);
            Assert.Equal(NamedCommandOutcome.Execute, grassaPrep.Outcome);
            Assert.Equal("tempera-coat", grassaPrep.Intent.ActionKey.Value);
        }
    }

    private static LoadedAcrPackage LoadPackageAndExport(
        string folder,
        string assemblyName,
        JobId job)
    {
        var packageDir = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
        var assemblyPath = Path.Combine(packageDir, assemblyName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");

        var alc = new CollectibleAcrLoadContext(packageDir);
        try
        {
            var assembly = alc.LoadEntry(assemblyPath);
            var packageType = assembly.GetTypes()
                .Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
            var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
            var info = Assert.Single(package.GetRotations());
            var rotation = package.CreateRotation(info.RotationId);
            var pack = JobCatalog.For(job);
            var manifest = AcrCapabilityExporter.FromRotation(info, rotation, pack);
            var frozen = rotation.Freeze();
            return new LoadedAcrPackage(info, rotation, frozen, manifest, alc);
        }
        catch
        {
            alc.Unload();
            throw;
        }
    }

    private static CombatFrame BuildFrame(JobId job, ActionCatalog catalog, bool ready)
    {
        byte level = job switch
        {
            JobId.Beastmaster => 50,
            JobId.BlueMage => 80,
            _ => 100,
        };

        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, job, level, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: 7)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(7);
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, level);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            7, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 2), 0.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            100_000, 100_000, 0, 0, level));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, job, level, 100_000, 100_000, 10_000, 10_000, false)
        {
            PositionYalms = Vector3.Zero,
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        harness.Party.Add(new PartyMemberSnapshot(2, 2, JobId.Warrior, level, 70_000, 100_000, 10_000, 10_000, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new Vector3(2, 0, 0),
            HitboxRadiusYalms = 0.5f,
            IsTargetable = true,
        });
        harness.ConfigureActions(catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));
        if (JobCatalog.For(job) is { } jobDef)
            captured = captured with { JobGauge = jobDef.World.CreateGaugeModel().GetPayload() };
        if (ready)
            return captured;

        var onCooldown = captured.ActionStates.ToArray();
        for (var i = 0; i < onCooldown.Length; i++)
        {
            onCooldown[i] = onCooldown[i] with
            {
                IsUsable = false,
                IsOffCooldown = false,
                CooldownRemainingMs = 30_000,
                CurrentCharges = 0,
            };
        }

        return captured with { ActionStates = onCooldown };
    }

    private sealed record LoadedAcrPackage(
        RotationInfo Info,
        Rotation Rotation,
        FrozenRotation Frozen,
        AcrCapabilityManifest Manifest,
        CollectibleAcrLoadContext Context) : IDisposable
    {
        public void Dispose() => Context.Unload();
    }

    private sealed class CollectibleAcrLoadContext(string packageDir) : AssemblyLoadContext(isCollectible: true)
    {
        public Assembly LoadEntry(string assemblyPath)
        {
            using var stream = File.OpenRead(assemblyPath);
            return LoadFromStream(stream);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            foreach (var loaded in Default.Assemblies)
            {
                if (string.Equals(loaded.GetName().Name, assemblyName.Name, StringComparison.OrdinalIgnoreCase))
                    return loaded;
            }

            if (assemblyName.Name is { Length: > 0 } name)
            {
                var candidate = Path.Combine(packageDir, name + ".dll");
                if (File.Exists(candidate))
                {
                    using var stream = File.OpenRead(candidate);
                    return LoadFromStream(stream);
                }
            }

            return null;
        }
    }
}
