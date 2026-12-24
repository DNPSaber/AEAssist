using System.Linq;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using Newtonsoft.Json;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>验证旧配置兼容、数值修复与键位互斥。</summary>
public sealed class TankSupportBarSettingsTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"TankSupportBar\":null}")]
    public void OldConfigurationDefaultsToSevenIndependentBindings(string json)
    {
        var settings = JsonConvert.DeserializeObject<Configuration>(json)!.Normalize().TankSupportBar;
        Assert.False(settings.Enabled);
        Assert.True(settings.Locked);
        Assert.Equal(7, settings.SlotBindings.Length);
        Assert.Equal(7, settings.SlotBindings.Distinct().Count());
        Assert.All(settings.SlotBindings, binding => Assert.False(binding.IsBound));
        Assert.NotSame(settings.SlotBindings[0], TankSupportBarSettings.CreateDefaultBindings()[0]);
    }

    [Theory]
    [InlineData(float.NaN, float.NaN)]
    [InlineData(float.PositiveInfinity, float.NegativeInfinity)]
    [InlineData(27f, -0.01f)]
    [InlineData(65f, 1.01f)]
    public void InvalidLayoutFallsBackToDefaults(float size, float alpha)
    {
        var settings = new TankSupportBarSettings
        {
            X = float.NaN, Y = float.PositiveInfinity, IconSize = size, BackgroundAlpha = alpha,
        };
        settings.Normalize();
        Assert.Null(settings.X);
        Assert.Null(settings.Y);
        Assert.Equal(44f, settings.IconSize);
        Assert.Equal(0.72f, settings.BackgroundAlpha);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(10)]
    public void NormalizeRepairsArraysAndIsIdempotent(int length)
    {
        var settings = new TankSupportBarSettings
        {
            SlotBindings = length < 0 ? null! : new TankSupportSlotBinding[length],
        };
        if (length > 0)
            settings.SlotBindings[0] = new() { KeyCode = 49 };

        settings.Normalize();
        Assert.Equal(7, settings.SlotBindings.Length);
        Assert.All(settings.SlotBindings, item => Assert.NotNull(item));
        Assert.Equal(length > 0 ? 49 : 0, settings.GetChord(0).KeyCode);
        var json = JsonConvert.SerializeObject(settings);
        settings.Normalize();
        Assert.Equal(json, JsonConvert.SerializeObject(settings));
    }

    [Fact]
    public void InvalidKeysAlsoClearModifiers()
    {
        var settings = new TankSupportBarSettings();
        foreach (var code in new[] { -1, 0, 256, 0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 })
        {
            settings.SlotBindings[0] = new() { KeyCode = code, Shift = true, Control = true, Alt = true };
            settings.Normalize();
            Assert.Equal(new HotkeyChord(0, false, false, false), settings.GetChord(0));
        }
    }

    [Fact]
    public void BindingMovesOnlyTheExactChord()
    {
        var settings = new TankSupportBarSettings();
        var chord = new HotkeyChord(49, true, false, false);
        settings.SetBinding(0, chord);
        Assert.Equal(-1, settings.SlotIndexOf(49, false, false, false));
        Assert.Equal(-1, settings.SlotIndexOf(49, true, true, false));
        Assert.Equal(-1, settings.SlotIndexOf(49, true, false, true));
        settings.SetBinding(1, new HotkeyChord(49, false, false, false));
        settings.SetBinding(6, chord);
        Assert.False(settings.SlotBindings[0].IsBound);
        Assert.Equal(1, settings.SlotIndexOf(49, false, false, false));
        Assert.Equal(6, settings.SlotIndexOf(49, true, false, false));
        settings.ClearBinding(6);
        Assert.Equal(-1, settings.SlotIndexOf(49, true, false, false));
    }
}
