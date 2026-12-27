using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Newtonsoft.Json;
using Xunit;
using JsonSerializer = System.Text.Json.JsonSerializer;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>Overlay visibility across combat, duty transitions and saved profiles.</summary>
public sealed class OverlayVisibilityTests
{
    [Theory]
    [InlineData(OverlayVisibilityMode.Always, true, true, true, true)]
    [InlineData(OverlayVisibilityMode.CombatOnly, false, true, false, true)]
    [InlineData(OverlayVisibilityMode.DutyOnly, false, false, true, true)]
    [InlineData(OverlayVisibilityMode.CombatOrDuty, false, true, true, true)]
    public void VisibilityFollowsGameStateAndAllowsHudEditing(
        OverlayVisibilityMode mode, bool idle, bool fieldCombat, bool dutyIdle, bool dutyCombat)
    {
        Assert.Equal(idle, mode.Allows(false, false, false));
        Assert.Equal(fieldCombat, mode.Allows(true, false, false));
        Assert.Equal(dutyIdle, mode.Allows(false, true, false));
        Assert.Equal(dutyCombat, mode.Allows(true, true, false));
        Assert.True(mode.Allows(false, false, true));
    }

    [Theory]
    [InlineData(ConditionFlag.BoundByDuty)]
    [InlineData(ConditionFlag.BoundByDuty56)]
    [InlineData(ConditionFlag.BoundByDuty95)]
    public void DutyVisibilityIncludesPreparationUntilThePlayerLeaves(ConditionFlag flag)
    {
        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var adapter = new MemApiDuty(host.Condition, host.ClientState, host.DataManager, host.PartyList, host.DutyState);
        IMemApiDuty duty = adapter;
        host.MockCondition.SetFlag(flag, true);
        Assert.False(duty.IsDutyStarted());
        Assert.True(duty.IsInDutyCondition());
        host.MockCondition.SetFlag(flag, false);
        Assert.False(duty.IsInDutyCondition());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"OverlayVisibility":null,"Mechanics":{"Radar":null}}""")]
    [InlineData("""{"OverlayVisibility":{"Controls":-1,"Hotkeys":4,"Capsule":42,"TankSupportBar":6},"Mechanics":{"Radar":{"Visibility":7}}}""")]
    public void MissingOrUnknownConditionsKeepEnabledOverlaysVisible(string json)
    {
        var config = JsonConvert.DeserializeObject<Configuration>(json)!.Normalize();
        Assert.Equal(OverlayVisibilityMode.Always, config.OverlayVisibility.Controls);
        Assert.Equal(OverlayVisibilityMode.Always, config.OverlayVisibility.Hotkeys);
        Assert.Equal(OverlayVisibilityMode.Always, config.OverlayVisibility.Capsule);
        Assert.Equal(OverlayVisibilityMode.Always, config.OverlayVisibility.TankSupportBar);
        Assert.Equal(OverlayVisibilityMode.Always, config.Mechanics.Radar.Visibility);
    }

    [Theory]
    [InlineData("""{"AutoHideOutOfCombat":true}""", OverlayVisibilityMode.CombatOnly)]
    [InlineData("""{"AutoHideOutOfCombat":false}""", OverlayVisibilityMode.Always)]
    [InlineData("""{"AutoHideOutOfCombat":true,"Visibility":2}""", OverlayVisibilityMode.DutyOnly)]
    [InlineData("""{"Visibility":0,"AutoHideOutOfCombat":true}""", OverlayVisibilityMode.Always)]
    public void RadarReadsLegacyPreferenceOnlyWhenNoModeIsPresent(string json, OverlayVisibilityMode expected)
    {
        var newtonsoft = JsonConvert.SerializeObject(JsonConvert.DeserializeObject<RadarUiSettings>(json));
        var systemText = JsonSerializer.Serialize(JsonSerializer.Deserialize<RadarUiSettings>(json));
        Assert.DoesNotContain("AutoHideOutOfCombat", newtonsoft);
        Assert.DoesNotContain("AutoHideOutOfCombat", systemText);
        Assert.Equal(expected, JsonConvert.DeserializeObject<RadarUiSettings>(newtonsoft)!.Visibility);
        Assert.Equal(expected, JsonSerializer.Deserialize<RadarUiSettings>(systemText)!.Visibility);
    }

    [Fact]
    public void IndependentModesSurviveSavingAndReloadingALegacyProfile()
    {
        var config = JsonConvert.DeserializeObject<Configuration>(
            """{"Mechanics":{"Radar":{"AutoHideOutOfCombat":true}}}""")!.Normalize();
        config.OverlayVisibility.Controls = OverlayVisibilityMode.CombatOnly;
        config.OverlayVisibility.Hotkeys = OverlayVisibilityMode.DutyOnly;
        config.OverlayVisibility.TankSupportBar = OverlayVisibilityMode.CombatOrDuty;
        config.Mechanics.Radar.Visibility = OverlayVisibilityMode.DutyOnly;

        var saved = JsonConvert.SerializeObject(config);
        var loaded = JsonConvert.DeserializeObject<Configuration>(saved)!.Normalize();
        Assert.Equal(OverlayVisibilityMode.CombatOnly, loaded.OverlayVisibility.Controls);
        Assert.Equal(OverlayVisibilityMode.DutyOnly, loaded.OverlayVisibility.Hotkeys);
        Assert.Equal(OverlayVisibilityMode.Always, loaded.OverlayVisibility.Capsule);
        Assert.Equal(OverlayVisibilityMode.CombatOrDuty, loaded.OverlayVisibility.TankSupportBar);
        Assert.Equal(OverlayVisibilityMode.DutyOnly, loaded.Mechanics.Radar.Visibility);
    }
}
