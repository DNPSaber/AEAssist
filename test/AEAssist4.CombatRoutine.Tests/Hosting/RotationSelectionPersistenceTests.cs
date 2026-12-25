using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 按职业记忆手选 ACR 的回归测试：切职业、重启、包暂时缺席与旧全局选择键升级都被覆盖。
/// 测试包用 Roslyn 现场生成，提供机工、镰刀、武僧等候选，外部包可声明基础职业。
/// </summary>
public sealed class RotationSelectionPersistenceTests
{
    private const string OfficialPackage = "test.official";
    private const string CustomPackage = "test.custom";
    private const string OfficialFolder = "01-official";
    private const string CustomFolder = "02-custom";
    private const string OfficialMch = OfficialPackage + "::mch";
    private const string CustomMch = CustomPackage + "::mch";
    private const string OfficialRpr = OfficialPackage + "::rpr";
    private const string CustomRpr = CustomPackage + "::rpr";
    private const string OfficialMnk = OfficialPackage + "::mnk";
    private const string CustomMnk = CustomPackage + "::mnk";
    private const string OfficialSmn = OfficialPackage + "::smn";
    private const string OfficialSch = OfficialPackage + "::sch";
    private const string OfficialPug = OfficialPackage + "::pug";
    private const string CustomPug = CustomPackage + "::pug";
    private const string OfficialFlex = OfficialPackage + "::flex";
    private const string CustomFlex = CustomPackage + "::flex";
    private const string NormalPackage = "test.normal";
    private const string HighEndPackage = "test.highend";
    private const string BothPackage = "test.both";
    private const string NormalMch = NormalPackage + "::mch";
    private const string HighEndMch = HighEndPackage + "::mch";
    private const string BothMch = BothPackage + "::mch";

    [Theory]
    [InlineData("../Outside")]
    [InlineData(@"..\Outside")]
    [InlineData("bad/name")]
    [InlineData("..")]
    public void ReloadRejectsTraversalFolderNames(string folderName)
    {
        using var harness = new Harness(JobId.Machinist);
        var outsideDir = Path.Combine(Path.GetDirectoryName(harness.Manager.AcrRootDirectory)!, "Outside");
        Directory.CreateDirectory(outsideDir);
        File.WriteAllBytes(Path.Combine(outsideDir, "Outside.dll"), [1, 2, 3]);

        harness.Manager.Reload(folderName);
        Assert.DoesNotContain(harness.Manager.Snapshot.Records, r => r.FolderName == folderName);
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData(@"a\b")]
    [InlineData("a\bb")]
    [InlineData("a/b")]
    [InlineData("..")]
    public void PackageWithUnsafePackageIdIsRejected(string unsafePackageId)
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("03-unsafe", unsafePackageId, "Unsafe");
        harness.ReloadAll();

        var record = Assert.Single(harness.Manager.Snapshot.Records, r => r.FolderName == "03-unsafe");
        Assert.Equal(RotationLoadState.Failed, record.State);
    }

    [Fact]
    public void ManualSelectionsAreRememberedPerJobAcrossJobSwitches()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallTwoPackages();
        harness.ReloadAll();

        // 没手选过的职业沿用原有默认：按加载顺序回退到首个候选（官方）。
        Assert.Equal(OfficialMch, harness.CurrentKey);
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));

        Assert.True(harness.Manager.SelectRotationByKey(CustomMch));
        Assert.Equal(CustomMch, harness.CurrentKey);
        Assert.Equal(CustomMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(string.Empty, harness.Config.CombatRoutine.SelectedRotationKey);

        harness.SwitchJob(JobId.Reaper);
        Assert.Equal(OfficialRpr, harness.CurrentKey);
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Reaper));

        Assert.True(harness.Manager.SelectRotationByKey(CustomRpr));
        Assert.Equal(CustomRpr, harness.CurrentKey);
        Assert.Equal(CustomRpr, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Reaper));
        Assert.Equal(CustomMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(string.Empty, harness.Config.CombatRoutine.SelectedRotationKey);

        // 切回机工时恢复机工自己记住的自定义循环，而不是被镰刀的选择带偏。
        harness.SwitchJob(JobId.Machinist);
        Assert.Equal(CustomMch, harness.CurrentKey);

        // 把机工换回官方版：只改机工，镰刀仍保留自定义循环。
        Assert.True(harness.Manager.SelectRotationByKey(OfficialMch));
        Assert.Equal(OfficialMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        harness.SwitchJob(JobId.Reaper);
        Assert.Equal(CustomRpr, harness.CurrentKey);
        harness.SwitchJob(JobId.Machinist);
        Assert.Equal(OfficialMch, harness.CurrentKey);
    }

    [Fact]
    public void PugilistSelectsMonkByDefaultAndAppliesItsNormalPreference()
    {
        using var harness = new Harness(JobId.Pugilist);
        harness.InstallTwoPackages();
        harness.Manager.ReloadAll();

        Assert.Equal(OfficialMnk, harness.CurrentKey);
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Monk, AcrDutyContext.Normal, CustomMnk));
        Assert.Equal(CustomMnk, harness.CurrentKey);
        Assert.Equal(CustomMnk, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Monk, AcrDutyContext.Normal));
    }

    [Fact]
    public void ManualMonkSelectionOnPugilistIsRememberedUnderMonk()
    {
        using var harness = new Harness(JobId.Pugilist);
        harness.InstallTwoPackages();
        harness.ReloadAll();

        Assert.True(harness.Manager.SelectRotationByKey(CustomMnk));
        Assert.Equal(CustomMnk, harness.CurrentKey);
        Assert.Equal(CustomMnk, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Monk));
        Assert.Equal(CustomMnk, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Monk, AcrDutyContext.Normal));
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Pugilist));
        Assert.Null(harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Pugilist, AcrDutyContext.Normal));

        harness.Restart();
        Assert.Equal(CustomMnk, harness.CurrentKey);
        harness.SwitchJob(JobId.Monk);
        Assert.Equal(CustomMnk, harness.CurrentKey);
    }

    [Fact]
    public void ExplicitPugilistRotationRemainsSelectableAndIsRememberedUnderPugilist()
    {
        using var harness = new Harness(JobId.Pugilist);
        harness.InstallPackage(OfficialFolder, OfficialPackage, "Official");
        harness.InstallPackage(CustomFolder, CustomPackage, "Custom", includePugilist: true);
        harness.ReloadAll();

        Assert.True(harness.Manager.SelectRotationByKey(CustomPug));
        Assert.Equal(CustomPug, harness.CurrentKey);
        Assert.Equal(CustomPug, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Pugilist));
        Assert.Equal(CustomPug, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Pugilist, AcrDutyContext.Normal));
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Monk));
        Assert.Null(harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Monk, AcrDutyContext.Normal));

        harness.Restart();
        Assert.Equal(CustomPug, harness.CurrentKey);
        harness.SwitchJob(JobId.Monk);
        Assert.Equal(OfficialMnk, harness.CurrentKey);
    }

    [Fact]
    public void PugilistPreferenceIsIndependentAndRecoversAfterDedicatedRotationReturns()
    {
        using var harness = new Harness(JobId.Pugilist);
        harness.InstallPackage(OfficialFolder, OfficialPackage, "Official", includePugilist: true);
        harness.InstallPackage(CustomFolder, CustomPackage, "Custom", includePugilist: true);
        harness.Config.CombatRoutine.SetPreferredRotationKey(JobId.Monk, AcrDutyContext.Normal, OfficialMnk);
        harness.Config.CombatRoutine.SetSelectedRotationKey(JobId.Monk, CustomMnk);
        harness.ReloadAll();

        Assert.Equal(OfficialPug, harness.CurrentKey);
        Assert.Null(harness.Manager.GetRememberedRotationKey(JobId.Pugilist));
        Assert.False(harness.Manager.SelectRotationByKey(OfficialMnk));
        Assert.False(harness.Manager.SetPreferredRotation(JobId.Pugilist, AcrDutyContext.Normal, OfficialMnk));
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Pugilist, AcrDutyContext.Normal, CustomPug));
        Assert.Equal(CustomPug, harness.CurrentKey);
        Assert.Equal(CustomPug, harness.Manager.GetRememberedRotationKey(JobId.Pugilist));
        Assert.Equal(OfficialMnk, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Monk, AcrDutyContext.Normal));

        harness.InstallPackage(OfficialFolder, OfficialPackage, "Official");
        harness.InstallPackage(CustomFolder, CustomPackage, "Custom");
        harness.ReloadAll();
        Assert.Equal(OfficialMnk, harness.CurrentKey);
        Assert.Equal(CustomPug, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Pugilist, AcrDutyContext.Normal));

        harness.InstallPackage(CustomFolder, CustomPackage, "Custom", includePugilist: true);
        harness.Manager.Reload(CustomFolder);
        Assert.Equal(CustomPug, harness.CurrentKey);
    }

    [Fact]
    public void SinglePackageReloadKeepsHigherPriorityRememberedPreference()
    {
        using var harness = new Harness(JobId.Pugilist);
        harness.InstallPackage(OfficialFolder, OfficialPackage, "Official", includePugilist: true);
        harness.InstallPackage(CustomFolder, CustomPackage, "Custom", includePugilist: true);
        harness.InstallPackage("03-third", "test.third", "Third", includePugilist: true);
        harness.ReloadAll();

        const string thirdPug = "test.third::pug";
        Assert.True(harness.Manager.SelectRotationByKey(thirdPug));
        harness.Config.CombatRoutine.SetPreferredRotationKey(JobId.Pugilist, AcrDutyContext.Normal, OfficialPug);
        harness.Config.CombatRoutine.SetSelectedRotationKey(JobId.Pugilist, CustomPug);
        harness.Manager.Reload(CustomFolder);
        Assert.Equal(thirdPug, harness.CurrentKey);
    }

    [Fact]
    public void ArcanistMatchesSummonerRotationsOnly()
    {
        using var harness = new Harness(JobId.Arcanist);
        harness.InstallPackage(OfficialFolder, OfficialPackage, "Official");
        harness.ReloadAll();

        Assert.Equal(OfficialSmn, harness.CurrentKey);
        Assert.False(harness.Manager.SelectRotationByKey(OfficialSch));
        Assert.Equal(OfficialSmn, harness.CurrentKey);
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Scholar));
    }

    [Fact]
    public void SelectionsRestorePerJobAfterRestart()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallTwoPackages();
        harness.ReloadAll();
        Assert.True(harness.Manager.SelectRotationByKey(CustomMch));
        harness.SwitchJob(JobId.Reaper);
        Assert.True(harness.Manager.SelectRotationByKey(CustomRpr));

        // 模拟重启：配置经 JSON 往返后交给新的 RotationManager，重新加载包。
        harness.Restart();
        Assert.Equal(CustomRpr, harness.CurrentKey);

        harness.SwitchJob(JobId.Machinist);
        Assert.Equal(CustomMch, harness.CurrentKey);
        Assert.Equal(CustomMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(CustomRpr, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Reaper));
    }

    [Fact]
    public void TemporarilyMissingRememberedPackageFallsBackWithoutOverwritingAndRestoresWhenItReturns()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallTwoPackages();
        harness.ReloadAll();
        Assert.True(harness.Manager.SelectRotationByKey(CustomMch));
        Assert.Equal(CustomMch, harness.CurrentKey);

        // 自定义包暂时没加载成功：先在可用循环里回退，偏好必须原样保留。
        harness.RemovePackage(CustomFolder);
        harness.ReloadAll();
        Assert.Equal(OfficialMch, harness.CurrentKey);
        Assert.Equal(CustomMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(string.Empty, harness.Config.CombatRoutine.SelectedRotationKey);

        // 包恢复后，即使当前正用回退的官方循环，也要优先选回记住的自定义循环。
        harness.InstallPackage(CustomFolder, CustomPackage, "Custom");
        harness.ReloadAll();
        Assert.Equal(CustomMch, harness.CurrentKey);
    }

    [Fact]
    public void LegacyGlobalSelectionRemainsFallbackUntilJobHasOwnChoice()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallTwoPackages();
        harness.Config.CombatRoutine.SelectedRotationKey = CustomMch;
        harness.Manager.ReloadAll();

        // 旧版只有一个全局键：首次恢复直接使用它，不改写成职业记录。
        Assert.Equal(CustomMch, harness.CurrentKey);
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));

        harness.SwitchJob(JobId.Reaper);
        Assert.Equal(OfficialRpr, harness.CurrentKey);
        Assert.True(harness.Manager.SelectRotationByKey(CustomRpr));
        Assert.Equal(CustomRpr, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Reaper));
        Assert.Equal(CustomMch, harness.Config.CombatRoutine.SelectedRotationKey);

        // 镰刀手选不覆盖旧全局键；机工没有自己的记录时继续从旧键恢复。
        harness.SwitchJob(JobId.Machinist);
        Assert.Equal(CustomMch, harness.CurrentKey);
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
    }

    [Fact]
    public void ManuallySelectingTheAlreadyActiveFallbackStillRecordsJobPreference()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallTwoPackages();
        harness.ReloadAll();

        // 自动回退选中了官方版，但用户还没手选过；此时点同一项也属于成功手选，必须落盘。
        Assert.Equal(OfficialMch, harness.CurrentKey);
        Assert.Null(harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));

        Assert.True(harness.Manager.SelectRotationByKey(OfficialMch));
        Assert.Equal(OfficialMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(string.Empty, harness.Config.CombatRoutine.SelectedRotationKey);
    }

    [Fact]
    public void MultiJobRotationSwitchesToRememberedPerJobChoice()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallTwoPackages();
        harness.ReloadAll();
        Assert.Equal(OfficialMch, harness.CurrentKey);

        Assert.True(harness.Manager.SelectRotationByKey(OfficialFlex));
        harness.SwitchJob(JobId.Reaper);
        // 镰刀还没手选过：沿用原有行为，继续使用当前这个支持双职业的 rotation。
        Assert.Equal(OfficialFlex, harness.CurrentKey);

        Assert.True(harness.Manager.SelectRotationByKey(CustomFlex));
        harness.SwitchJob(JobId.Machinist);
        Assert.Equal(OfficialFlex, harness.CurrentKey);
        harness.SwitchJob(JobId.Reaper);
        Assert.Equal(CustomFlex, harness.CurrentKey);
    }

    [Fact]
    public void NormalAndHighEndPreferencesAutoSwitchOnContextChange()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-normal", NormalPackage, "Normal", mchKind: "Normal", rprKind: "Normal", flexKind: "Normal");
        harness.InstallPackage("02-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.ReloadAll();

        Assert.Equal(NormalMch, harness.CurrentKey);
        Assert.Equal(RotationContentKind.Normal, harness.Manager.Snapshot.LoadedRotations.Single(r => r.Key == NormalMch).ContentKind);
        Assert.Null(harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal));

        // 手选当前项记为日常首选；高难首选仍为空。
        Assert.True(harness.Manager.SelectRotationByKey(NormalMch));
        Assert.Equal(NormalMch, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal));
        Assert.Null(harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.HighEnd));

        // 进入高难：手选记忆里的日常 ACR 不兼容，回退到同职业的高难候选。
        harness.SwitchDuty(true);
        Assert.Equal(HighEndMch, harness.CurrentKey);
        Assert.Equal(NormalMch, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal));

        // 手选高难项记为高难首选；回到日常恢复日常首选。
        Assert.True(harness.Manager.SelectRotationByKey(HighEndMch));
        Assert.Equal(HighEndMch, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.HighEnd));
        harness.SwitchDuty(false);
        Assert.Equal(NormalMch, harness.CurrentKey);
    }

    [Fact]
    public void ExplicitPreferencesSwitchEvenWhenCurrentRotationIsBoth()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-normal", NormalPackage, "Normal", mchKind: "Normal", rprKind: "Normal", flexKind: "Normal");
        harness.InstallPackage("02-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.InstallPackage("03-both", BothPackage, "Both");
        harness.ReloadAll();

        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.HighEnd, HighEndMch));
        Assert.True(harness.Manager.SelectRotationByKey(BothMch));
        Assert.Equal(BothMch, harness.CurrentKey);

        // 当前是通用 ACR，但高难已有显式首选：进入高难仍按首选切换。
        harness.SwitchDuty(true);
        Assert.Equal(HighEndMch, harness.CurrentKey);

        // 在日常场景中设置日常首选不会打断当前高难循环；回到日常才应用。
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.Normal, NormalMch));
        Assert.Equal(HighEndMch, harness.CurrentKey);
        harness.SwitchDuty(false);
        Assert.Equal(NormalMch, harness.CurrentKey);

        // 在当前场景修改首选会立即应用。
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.Normal, BothMch));
        Assert.Equal(BothMch, harness.CurrentKey);
    }

    [Fact]
    public void CompatibleCurrentRotationIsKeptWhenContextHasNoPreference()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-both", BothPackage, "Both");
        harness.ReloadAll();
        Assert.Equal(BothMch, harness.CurrentKey);

        harness.SwitchDuty(true);
        Assert.Equal(BothMch, harness.CurrentKey);
        harness.SwitchDuty(false);
        Assert.Equal(BothMch, harness.CurrentKey);
    }

    [Fact]
    public void ContextPreferencesSurviveRestart()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-normal", NormalPackage, "Normal", mchKind: "Normal", rprKind: "Normal", flexKind: "Normal");
        harness.InstallPackage("02-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.ReloadAll();

        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.Normal, NormalMch));
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.HighEnd, HighEndMch));
        harness.SwitchDuty(true);
        Assert.Equal(HighEndMch, harness.CurrentKey);

        harness.Restart();
        Assert.Equal(HighEndMch, harness.CurrentKey);
        harness.SwitchDuty(false);
        Assert.Equal(NormalMch, harness.CurrentKey);
    }

    [Fact]
    public void ForcedDutyModeOverrideSelectsMatchingPreference()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-normal", NormalPackage, "Normal", mchKind: "Normal", rprKind: "Normal", flexKind: "Normal");
        harness.InstallPackage("02-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.ReloadAll();
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.Normal, NormalMch));
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.HighEnd, HighEndMch));

        harness.Config.CombatRoutine.DutyMode = CombatDutyMode.HighEnd;
        harness.Manager.ProcessFrameRequests();
        Assert.Equal(HighEndMch, harness.CurrentKey);

        harness.Config.CombatRoutine.DutyMode = CombatDutyMode.Casual;
        harness.Manager.ProcessFrameRequests();
        Assert.Equal(NormalMch, harness.CurrentKey);
    }

    [Fact]
    public void NormalLastUsedModePrefersManualMemoryOverConfiguredNormalPreference()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-normal", NormalPackage, "Normal", mchKind: "Normal", rprKind: "Normal", flexKind: "Normal");
        harness.InstallPackage("02-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.InstallPackage("03-both", BothPackage, "Both");
        harness.ReloadAll();

        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.Normal, NormalMch));
        Assert.True(harness.Manager.SetPreferredRotation(JobId.Machinist, AcrDutyContext.HighEnd, HighEndMch));
        Assert.True(harness.Manager.SetNormalAcrSelectionMode(AcrSelectionMode.LastUsed));

        // 「上次使用」策略下，手选只更新手选记忆，不覆盖已配置的日常首选。
        Assert.True(harness.Manager.SelectRotationByKey(BothMch));
        Assert.Equal(BothMch, harness.Config.CombatRoutine.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(NormalMch, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal));

        // 高难仍优先高难首选；回到日常按「上次使用」选回通用 ACR。
        harness.SwitchDuty(true);
        Assert.Equal(HighEndMch, harness.CurrentKey);
        harness.SwitchDuty(false);
        Assert.Equal(BothMch, harness.CurrentKey);

        // 切职再切回：日常继续沿用上次使用。
        harness.SwitchJob(JobId.Reaper);
        harness.SwitchJob(JobId.Machinist);
        Assert.Equal(BothMch, harness.CurrentKey);

        // 切回「日常首选 ACR」策略后立即按首选生效。
        Assert.True(harness.Manager.SetNormalAcrSelectionMode(AcrSelectionMode.Preferred));
        Assert.Equal(NormalMch, harness.CurrentKey);
        Assert.True(harness.Manager.SelectRotationByKey(BothMch));
        Assert.Equal(BothMch, harness.Config.CombatRoutine.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal));
    }

    [Fact]
    public void NormalLastUsedModeFallsBackToNormalPreferenceWithoutManualMemory()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-normal", NormalPackage, "Normal", mchKind: "Normal", rprKind: "Normal", flexKind: "Normal");
        harness.InstallPackage("02-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.InstallPackage("03-both", BothPackage, "Both");
        harness.ReloadAll();
        harness.Config.CombatRoutine.SetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal, BothMch);
        harness.Config.CombatRoutine.NormalAcrSelectionMode = AcrSelectionMode.LastUsed;

        harness.Manager.ReloadAll();
        Assert.Equal(BothMch, harness.CurrentKey);
    }

    [Fact]
    public void SelectedRotationKeysNormalizeAndSurviveSerialization()
    {
        var config = new Configuration
        {
            CombatRoutine = new CombatRoutineSettings { SelectedRotationKeysByJob = null! },
        };
        config.Normalize();
        Assert.NotNull(config.CombatRoutine.SelectedRotationKeysByJob);

        var settings = new CombatRoutineSettings();
        Assert.True(settings.SetSelectedRotationKey(JobId.Machinist, CustomMch));
        Assert.True(settings.SetSelectedRotationKey(JobId.Reaper, CustomRpr));
        Assert.False(settings.SetSelectedRotationKey(JobId.Machinist, CustomMch.ToUpperInvariant()));
        Assert.True(settings.SetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal, NormalMch));
        Assert.True(settings.SetPreferredRotationKey(JobId.Machinist, AcrDutyContext.HighEnd, HighEndMch));
        settings.NormalAcrSelectionMode = AcrSelectionMode.LastUsed;

        var restored = JsonSerializer.Deserialize<CombatRoutineSettings>(JsonSerializer.Serialize(settings))!;
        Assert.Equal(CustomMch, restored.GetSelectedRotationKey(JobId.Machinist));
        Assert.Equal(CustomRpr, restored.GetSelectedRotationKey(JobId.Reaper));
        Assert.Equal(NormalMch, restored.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.Normal));
        Assert.Equal(HighEndMch, restored.GetPreferredRotationKey(JobId.Machinist, AcrDutyContext.HighEnd));
        Assert.Equal(AcrSelectionMode.LastUsed, restored.EffectiveNormalAcrSelectionMode);
    }

    [Fact]
    public void ContentKindDefaultsToBothAndInvalidValueIsRejected()
    {
        var info = new RotationInfo(new("default-kind"), "Default", "Tests", [JobId.Bard]);
        Assert.Equal(RotationContentKind.Both, info.ContentKind);

        var invalid = new RotationInfo(new("invalid-kind"), "Invalid", "Tests", [JobId.Bard])
        {
            ContentKind = (RotationContentKind)99,
        };
        var error = Assert.Throws<RotationCandidateValidator.CandidateException>(
            () => RotationCandidateValidator.ValidateDefinitions([invalid]));
        Assert.Equal(PackageResultReason.InvalidDefinition, error.Reason);
    }

    [Fact]
    public void IncompatibleOnlyRotationIsNotSelectedOrKeptInOtherContext()
    {
        using var harness = new Harness(JobId.Machinist);
        harness.InstallPackage("01-highend", HighEndPackage, "HighEnd", mchKind: "HighEnd", rprKind: "HighEnd", flexKind: "HighEnd");
        harness.ReloadAll();

        // 日常场景只有高难 ACR：不能把不兼容候选当最后兜底。
        Assert.Null(harness.CurrentKey);

        harness.SwitchDuty(true);
        Assert.Equal(HighEndMch, harness.CurrentKey);

        // 离开高难后当前高难 ACR 不兼容且无兼容候选：应退出，而不是继续运行。
        harness.SwitchDuty(false);
        Assert.Null(harness.CurrentKey);

        harness.SwitchDuty(true);
        Assert.Equal(HighEndMch, harness.CurrentKey);
    }

    private sealed class Harness : IDisposable
    {
        private readonly TemporaryDirectory _root = new("AEAssist4.RotationSelectionTests");
        private readonly ServiceProvider _services;
        private JobId? _currentJob;

        public Harness(JobId? currentJob)
        {
            _currentJob = currentJob;
            Directory.CreateDirectory(Path.Combine(_root.Path, "bin", "plugin"));
            PluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
            {
                "get_AssemblyLocation" => new FileInfo(Path.Combine(_root.Path, "bin", "plugin", "AEAssist4.dll")),
                "GetPluginConfigDirectory" => Path.Combine(_root.Path, "config"),
                "SavePluginConfig" => null,
                "get_UiLanguage" => "en",
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
            _services = new ServiceCollection().AddSingleton<IClock>(new Clock()).BuildServiceProvider();
            Manager = CreateManager();
        }

        public Configuration Config { get; private set; } = new();
        public IDalamudPluginInterface PluginInterface { get; }
        public RotationManager Manager { get; private set; }
        public bool IsHighEndDuty { get; private set; }
        public string? CurrentKey => Manager.Snapshot.CurrentRotation?.Key;

        public void InstallTwoPackages()
        {
            InstallPackage(OfficialFolder, OfficialPackage, "Official");
            InstallPackage(CustomFolder, CustomPackage, "Custom");
        }

        public void InstallPackage(
            string folder, string packageId, string label,
            string mchKind = "Both", string rprKind = "Both", string flexKind = "Both", bool includePugilist = false)
        {
            var directory = Path.Combine(Manager.AcrRootDirectory, folder);
            Directory.CreateDirectory(directory);
            EmitPackage(Path.Combine(directory, folder + ".dll"), packageId, label, mchKind, rprKind, flexKind, includePugilist);
        }

        public void RemovePackage(string folder)
        {
            var directory = Path.Combine(Manager.AcrRootDirectory, folder);
            if (Directory.Exists(directory))
                Directory.Delete(directory, true);
        }

        public void ReloadAll() => Manager.ReloadAll();

        public void SwitchJob(JobId? job)
        {
            _currentJob = job;
            Manager.ProcessFrameRequests();
        }

        public void SwitchDuty(bool highEnd)
        {
            IsHighEndDuty = highEnd;
            Manager.ProcessFrameRequests();
        }

        public void Restart()
        {
            var persisted = JsonSerializer.Deserialize<CombatRoutineSettings>(JsonSerializer.Serialize(Config.CombatRoutine))!;
            Manager.Dispose();
            Config = new Configuration { CombatRoutine = persisted };
            Manager = CreateManager();
            Manager.ReloadAll();
        }

        public void Dispose()
        {
            Manager.Dispose();
            _services.Dispose();
            _root.Dispose();
        }

        private RotationManager CreateManager()
        {
            var combatRoutine = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
            typeof(CombatRoutineService).GetField("_execution", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(combatRoutine, new CombatScheduler());
            typeof(CombatRoutineService).GetField("_frames", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(combatRoutine, new CombatFramePublisher(new EmptySnapshotSource(), new TargetMemory()));
            typeof(CombatRoutineService).GetField("_rejections", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(combatRoutine, new TargetRejectionMemory());
            typeof(CombatRoutineService).GetField("_targetAdmissionLog", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(combatRoutine, new TargetSelectionLog());

            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => true,
                "get_CurrentJob" => _currentJob,
                _ => DispatchProxyStub.Default(method.ReturnType)
            });
            var commands = DispatchProxyStub.Create<ICommandManager>((method, _) => method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
            var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) => method.Name == "IsHighEndDuty"
                ? IsHighEndDuty
                : DispatchProxyStub.Default(method.ReturnType));
            return new RotationManager(
                combatRoutine,
                client,
                new RotationUiService(),
                new StubLocalization(),
                PluginInterface,
                commands,
                chatGui,
                toastGui,
                Config,
                _services,
                new TimelineInterpreter(),
                duty: duty);
        }

        private static readonly MetadataReference[] CompilationReferences = BuildCompilationReferences();

        private static MetadataReference[] BuildCompilationReferences()
        {
            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
            return
            [
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Runtime.dll")),
                MetadataReference.CreateFromFile(Path.Combine(runtimeDir, "System.Collections.dll")),
                MetadataReference.CreateFromFile(typeof(IRoutinePackage).Assembly.Location)
            ];
        }

        private static void EmitPackage(
            string outputPath, string packageId, string label,
            string mchKind, string rprKind, string flexKind, bool includePugilist)
        {
            var packageIdLiteral = SymbolDisplay.FormatLiteral(packageId, quote: true);
            var mchLabel = SymbolDisplay.FormatLiteral($"{label} Machinist", quote: true);
            var rprLabel = SymbolDisplay.FormatLiteral($"{label} Reaper", quote: true);
            var flexLabel = SymbolDisplay.FormatLiteral($"{label} Flex", quote: true);
            var mnkLabel = SymbolDisplay.FormatLiteral($"{label} Monk", quote: true);
            var smnLabel = SymbolDisplay.FormatLiteral($"{label} Summoner", quote: true);
            var schLabel = SymbolDisplay.FormatLiteral($"{label} Scholar", quote: true);
            var pugilistRotation = includePugilist
                ? """new(new("pug"), "Pugilist", "Tests", [JobId.Pugilist]),"""
                : string.Empty;
            var source = $$"""
                using System;
                using System.Collections.Generic;
                using AEAssist4.CombatRoutine.Contracts;

                [assembly: CombatRoutinePackage({{packageIdLiteral}}, ContractVersion = CombatRoutineContractVersion.Current)]

                namespace TestSelectionPackage;

                public sealed class Entry : IRoutinePackage
                {
                    public PackageId PackageId => new({{packageIdLiteral}});

                    public IReadOnlyList<RotationInfo> GetRotations() =>
                    [
                        new(new("mch"), {{mchLabel}}, "Tests", [JobId.Machinist]) { ContentKind = RotationContentKind.{{mchKind}} },
                        new(new("rpr"), {{rprLabel}}, "Tests", [JobId.Reaper]) { ContentKind = RotationContentKind.{{rprKind}} },
                        new(new("flex"), {{flexLabel}}, "Tests", [JobId.Machinist, JobId.Reaper]) { ContentKind = RotationContentKind.{{flexKind}} },
                        new(new("mnk"), {{mnkLabel}}, "Tests", [JobId.Monk]),
                        new(new("smn"), {{smnLabel}}, "Tests", [JobId.Summoner]),
                        new(new("sch"), {{schLabel}}, "Tests", [JobId.Scholar]),
                        {{pugilistRotation}}
                    ];

                    public Rotation CreateRotation(RotationId rotationId)
                    {
                        if (rotationId.Value is not ("mch" or "rpr" or "flex" or "mnk" or "smn" or "sch" or "pug"))
                            throw new ArgumentOutOfRangeException(nameof(rotationId));
                        return Rotation.Create()
                            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision);
                    }
                }
                """;

            var compilation = CSharpCompilation.Create(
                Path.GetFileNameWithoutExtension(outputPath),
                [CSharpSyntaxTree.ParseText(source)],
                CompilationReferences,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            var result = compilation.Emit(outputPath);
            Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        }

        // 供 RotationManager 构造使用的空帧来源。
        private sealed class EmptySnapshotSource : ICombatFrameSnapshotSource
        {
            public long MonotonicTimeMs => 0;
            public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
            public PlayerSnapshot? ReadPlayer() => null;
            public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return false; }
            public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return false; }
            public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return false; }
            public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss) { loss = default; return 0; }
        }
    }
}
