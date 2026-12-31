using System.Text.Json;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>按阶段配置分解与补货，验证旧版开关、复制和执行快照的隔离。</summary>
public sealed partial class DutyCycleLoopTests
{
    private static DutyLoopPhaseSettings SetInventoryTargets(DutyLoopOptions options, DutyLoopPhase phase)
    {
        var settings = options.Settings(phase);
        settings.DesynthItemId = 34815;
        settings.RestockItems = [new(49240, 15, 2, 4)];
        return settings;
    }

    [Fact]
    public void ExternalInventorySwitchesNeverAdoptMissingOrInvalidTargets()
    {
        var options = JsonSerializer.Deserialize<DutyLoopOptions>(
            """{"CompanyRulesVersion":1,"MateriaPhases":7,"DesynthPhases":7,"RestockPhases":7,"BeforeSettings":{"RestockItems":null},"AfterSettings":{"DesynthItemId":20,"DesynthLimit":0}}""")!;
        Assert.Equal(DutyLoopPhase.None, options.DesynthPhases | options.RestockPhases);
        Assert.Equal(All, options.MateriaPhases);
        options.Normalize();
        Assert.Empty(options.BeforeSettings!.RestockItems);
        SetInventoryTargets(options, DutyLoopPhase.Before);
        Assert.Equal(DutyLoopPhase.None, options.DesynthPhases | options.RestockPhases);
    }

    [Fact]
    public void LegacyDesynthesisNeverBroadensIntoCategorySelection()
    {
        var loop = JsonSerializer.Deserialize<DutyLoopOptions>(
            """{"DesynthPhases":7,"BeforeSettings":{"DesynthItemId":34815,"DesynthLimit":4},"BetweenSettings":{"DesynthItemId":0},"AfterSettings":{}}""")!;
        loop.Normalize();
        Assert.Equal(DutyLoopPhase.Before, loop.DesynthPhases);
        var before = loop.BeforeSettings!;
        Assert.False(before.DesynthByCategory);
        Assert.False(before.DesynthAllMatches);
        Assert.Equal(34815u, before.DesynthItemId);
        Assert.Equal(4, before.DesynthLimit);
        Assert.Equal(1, before.DesynthCategories);
        Assert.True(before.DesynthProtectGearsets);
        Assert.False(before.DesynthProtectGearsetter);
        Assert.False(before.DesynthProtectRecommended);
        Assert.Equal(50, before.DesynthSkillUpLimit);
    }

    [Fact]
    public void CategorySelectionAndProtectionAreIndependentPerPhaseAndSubmission()
    {
        var loop = new DutyLoopOptions { DesynthPhases = DutyLoopPhase.Before };
        var before = loop.Settings(DutyLoopPhase.Before);
        before.DesynthItemId = 34815;
        before.DesynthByCategory = true;
        before.DesynthCategories = 0x81;
        before.DesynthAllMatches = true;
        before.DesynthSkillUp = true;
        before.DesynthSkillUpLimit = 12;
        before.DesynthGuaranteeNq = true;
        before.DesynthProtectGearsetter = true;
        before.DesynthProtectRecommended = true;
        loop.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.After);
        before.DesynthCategories = 0;
        before.DesynthProtectGearsetter = false;
        before.DesynthProtectRecommended = false;
        var saved = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(loop))!;
        Assert.Equal(DutyLoopPhase.After, saved.DesynthPhases);
        Assert.Equal(34815u, saved.BeforeSettings!.DesynthItemId);
        _plan.LoopOptions = saved;
        _ports.Result = DutyFlowPortResult.Succeeded;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.After, 0));
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(DutyLoopAction.Desynthesize, Assert.Single(_ports.Actions));
        saved.AfterSettings!.DesynthByCategory = false;
        var rules = Assert.Single(_ports.Submitted).ResolvedPhaseSettings()!;
        Assert.True(rules.DesynthByCategory);
        Assert.Equal(0x81, rules.DesynthCategories);
        Assert.True(rules.DesynthAllMatches);
        Assert.True(rules.DesynthSkillUp);
        Assert.Equal(12, rules.DesynthSkillUpLimit);
        Assert.True(rules.DesynthGuaranteeNq);
        Assert.True(rules.DesynthProtectGearsets);
        Assert.True(rules.DesynthProtectGearsetter);
        Assert.True(rules.DesynthProtectRecommended);
        Assert.False(saved.BeforeSettings.DesynthProtectRecommended);
        Assert.Equal(34815u, rules.DesynthItemId);
    }

    [Theory]
    [InlineData(0, 50, 1, true, false)]
    [InlineData(-1, 50, 1, true, false)]
    [InlineData(256, 50, 1, true, false)]
    [InlineData(1, -1, 1, true, false)]
    [InlineData(1, 51, 1, true, false)]
    [InlineData(2, 50, 0, true, false)]
    [InlineData(128, 50, 100, true, false)]
    [InlineData(255, 50, 1, false, true)]
    public void InvalidCategorySettingsDoNotUsePreviousSpecificItem(int categories, int skillLimit, int limit,
        bool gearsets, bool gearsetter)
    {
        var loop = new DutyLoopOptions { DesynthPhases = DutyLoopPhase.Before };
        var settings = loop.Settings(DutyLoopPhase.Before);
        settings.DesynthByCategory = true;
        settings.DesynthItemId = 34815;
        settings.DesynthCategories = categories;
        settings.DesynthSkillUpLimit = skillLimit;
        settings.DesynthLimit = limit;
        settings.DesynthAllMatches = true;
        settings.DesynthProtectGearsets = gearsets;
        settings.DesynthProtectGearsetter = gearsetter;
        loop.Normalize();
        Assert.Equal(DutyLoopPhase.None, loop.DesynthPhases);
        Assert.False(settings.ValidDesynthRules());
        Assert.Equal(34815u, settings.DesynthItemId);
        Assert.True(settings.DesynthByCategory);
    }

    [Fact]
    public void InvalidTargetsDisableOnlyTheAffectedActionAndPhase()
    {
        var options = new DutyLoopOptions { DesynthPhases = All, RestockPhases = All };
        SetInventoryTargets(options, DutyLoopPhase.Before).DesynthMinLevel = 10000;
        SetInventoryTargets(options, DutyLoopPhase.Between).RestockItems.Add(new(49240, 3));
        SetInventoryTargets(options, DutyLoopPhase.After);
        options.Normalize();
        Assert.Equal(DutyLoopPhase.Between | DutyLoopPhase.After, options.DesynthPhases);
        Assert.Equal(DutyLoopPhase.Before | DutyLoopPhase.After, options.RestockPhases);
    }

    [Fact]
    public void InventoryCopiesAndExecutionSnapshotsDoNotShareItemLists()
    {
        var editor = new DutyLoopOptions { DesynthPhases = DutyLoopPhase.Before, RestockPhases = DutyLoopPhase.Before };
        var before = SetInventoryTargets(editor, DutyLoopPhase.Before);
        before.DesynthLimit = 7;
        before.DesynthMinLevel = 450;
        before.DesynthMaxLevel = 600;
        before.DesynthCommonOnly = true;
        before.RestockFreeSlots = 8;
        editor.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.Between);
        before.RestockItems.Clear();
        before.DesynthItemId = 0;
        var loop = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(editor))!;
        Assert.Equal(DutyLoopPhase.Between, loop.DesynthPhases);
        Assert.Equal(DutyLoopPhase.Between, loop.RestockPhases);
        _plan.LoopOptions = loop;
        _ports.Result = DutyFlowPortResult.Succeeded;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Between, 0));
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal([DutyLoopAction.Desynthesize, DutyLoopAction.Restock], _ports.Actions);
        loop.BetweenSettings!.RestockItems.Clear();
        var gear = _ports.Submitted[0].ResolvedPhaseSettings()!;
        Assert.Equal(34815u, gear.DesynthItemId);
        Assert.Equal((7, 450, 600, true), (gear.DesynthLimit, gear.DesynthMinLevel, gear.DesynthMaxLevel, gear.DesynthCommonOnly));
        gear.RestockItems.Clear();
        var stock = _ports.Submitted[1].ResolvedPhaseSettings()!;
        Assert.Equal(8, stock.RestockFreeSlots);
        Assert.Equal(new DutyRestockItem(49240, 15, 2, 4), Assert.Single(stock.RestockItems));
    }

    [Theory]
    [InlineData(DutyLoopAction.Desynthesize, 0)]
    [InlineData(DutyLoopAction.Desynthesize, 1)]
    [InlineData(DutyLoopAction.Desynthesize, 2)]
    [InlineData(DutyLoopAction.Desynthesize, 3)]
    [InlineData(DutyLoopAction.Desynthesize, 4)]
    [InlineData(DutyLoopAction.Restock, 5)]
    [InlineData(DutyLoopAction.Restock, 6)]
    [InlineData(DutyLoopAction.Restock, 7)]
    [InlineData(DutyLoopAction.Desynthesize, 8)]
    [InlineData(DutyLoopAction.Desynthesize, 9)]
    [InlineData(DutyLoopAction.Desynthesize, 10)]
    [InlineData(DutyLoopAction.Desynthesize, 11)]
    [InlineData(DutyLoopAction.Desynthesize, 12)]
    [InlineData(DutyLoopAction.Desynthesize, 13)]
    [InlineData(DutyLoopAction.Desynthesize, 14)]
    [InlineData(DutyLoopAction.Desynthesize, 15)]
    [InlineData(DutyLoopAction.Desynthesize, 16)]
    public void ChangingAnInFlightInventoryRuleCancelsExactlyOnce(DutyLoopAction action, int change)
    {
        var loop = _plan.LoopOptions;
        var settings = SetInventoryTargets(loop, DutyLoopPhase.Before);
        if (change >= 8) settings.DesynthByCategory = true;
        if (change == 12) settings.DesynthSkillUp = true;
        if (action == DutyLoopAction.Desynthesize) loop.DesynthPhases = DutyLoopPhase.Before;
        else loop.RestockPhases = DutyLoopPhase.Before;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Before, 0));
        Tick();
        Assert.Equal(action, Assert.Single(_ports.Actions));
        SetInventoryTargets(loop, DutyLoopPhase.After).DesynthLimit = 2;
        _cycle.UpdatePlan(_plan);
        Assert.Equal(0, _ports.Cancels);
        switch (change)
        {
            case 0: settings.DesynthItemId++; break;
            case 1: settings.DesynthLimit++; break;
            case 2: settings.DesynthMinLevel++; break;
            case 3: settings.DesynthMaxLevel--; break;
            case 4: settings.DesynthCommonOnly = true; break;
            case 5: settings.RestockFreeSlots++; break;
            case 6: settings.RestockItems[0] = settings.RestockItems[0] with { Hq = 3 }; break;
            case 7: settings.RestockItems.Clear(); break;
            case 8: settings.DesynthByCategory = false; break;
            case 9: settings.DesynthCategories = 3; break;
            case 10: settings.DesynthAllMatches = true; break;
            case 11: settings.DesynthSkillUp = true; break;
            case 12: settings.DesynthSkillUpLimit = 25; break;
            case 13: settings.DesynthGuaranteeNq = true; break;
            case 14: settings.DesynthProtectGearsets = false; break;
            case 15: settings.DesynthProtectGearsetter = true; break;
            case 16: settings.DesynthProtectRecommended = true; break;
        }
        _cycle.UpdatePlan(_plan);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal(1, _ports.Cancels);
        Tick();
        Assert.Single(_ports.Actions);
        Assert.Equal(0, _ports.Polls);
        Assert.Equal(1, _ports.Cancels);
    }

    [Fact]
    public void RestockNeverDropsOrTruncatesInvalidEntries()
    {
        var settings = new DutyLoopPhaseSettings
        {
            RestockFreeSlots = 140,
            RestockItems = Enumerable.Range(20, 140).Select(i => new DutyRestockItem((uint)i, 999999, 999998, 1)).ToList()
        };
        Assert.True(settings.ValidRestockRules());
        settings.RestockItems.Add(new(999999, 1));
        Assert.False(settings.ValidRestockRules());
        settings.RestockItems.RemoveAt(140);
        settings.RestockFreeSlots = 141;
        Assert.False(settings.ValidRestockRules());
        settings.RestockFreeSlots = 0;
        foreach (var invalid in new DutyRestockItem[]
        {
            new(19, 5), new(1000000, 1), new(20, 0), new(20, 1000000), new(20, 10, -1), new(20, 10, 0, -1),
            new(20, 10, 4, 7), new(20, 10, int.MaxValue, int.MaxValue), new(21, 1)
        })
        {
            settings.RestockItems[0] = invalid;
            Assert.False(settings.ValidRestockRules());
        }
    }
}
