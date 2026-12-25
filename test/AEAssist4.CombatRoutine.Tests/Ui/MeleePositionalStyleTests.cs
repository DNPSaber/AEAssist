using System.Numerics;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Safety;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证旧存档、设置往返与非法外观值对绘制输入的影响。
public sealed class MeleePositionalStyleTests
{
    [Theory]
    [InlineData("""{"ShowMeleePositionalIndicator":true}""")]
    [InlineData("""{"ShowMeleePositionalIndicator":true,"MeleePositionalStyle":null}""")]
    [InlineData("""{"ShowMeleePositionalIndicator":true,"MeleePositionalStyle":{}}""")]
    public void MissingStyleOrModeUsesSectorFill(string json)
    {
        var settings = JsonSerializer.Deserialize<CombatRoutineSettings>(json)!;

        Assert.True(settings.ShowMeleePositionalIndicator);
        Assert.Equal(MeleePositionalMode.Sector, settings.MeleePositionalStyle.Mode);
        Assert.Equal(1f, settings.MeleePositionalStyle.SizeScale);
        Assert.Equal(0.24f, settings.MeleePositionalStyle.Opacity(true));
        Assert.Equal(0.24f, settings.MeleePositionalStyle.Opacity(false));
        Assert.Equal(UiColors.StateRunning, settings.MeleePositionalStyle.Tint(true));
        Assert.Equal(UiColors.StatePaused, settings.MeleePositionalStyle.Tint(false));
        Assert.Equal(2f, settings.MeleePositionalStyle.GibbonRangeExtraDistance);
        Assert.True(settings.MeleePositionalStyle.PlayerPointAutoColor);
        Assert.True(settings.MeleePositionalStyle.RangeRingAtPlayerHeight);
        Assert.True(settings.MeleePositionalStyle.HideRangeRingsForRanged);
        Assert.Equal(UiColors.PositionalAttackRange, settings.MeleePositionalStyle.AttackRange.Tint());
        Assert.Equal(UiColors.Info, settings.MeleePositionalStyle.GibbonRange.Tint());
    }

    [Theory]
    [InlineData(MeleePositionalMode.Arc)]
    [InlineData(MeleePositionalMode.Sector)]
    [InlineData(MeleePositionalMode.Static)]
    public void StyleSelectionsAndOverridesSurviveSerialization(MeleePositionalMode mode)
    {
        var settings = new CombatRoutineSettings
        {
            ShowMeleePositionalIndicator = true,
            MeleePositionalStyle = new MeleePositionalStyle
            {
                Mode = mode,
                SizeScale = 1.5f,
                AlignedOpacity = 0.5f,
                AdjustOpacity = 0.8f,
                LineThickness = 3f,
                RangeRingAtPlayerHeight = false,
                HideRangeRingsForRanged = false,
                AlignedColor = [0.25, 0.5, 0.75],
                AdjustColor = [0.75, 0.5, 0.25],
            },
        };

        var loaded = JsonSerializer.Deserialize<CombatRoutineSettings>(JsonSerializer.Serialize(settings))!;

        Assert.True(loaded.ShowMeleePositionalIndicator);
        Assert.Equal(mode, loaded.MeleePositionalStyle.Mode);
        Assert.Equal(1.5f, loaded.MeleePositionalStyle.SizeScale);
        Assert.Equal(0.5f, loaded.MeleePositionalStyle.Opacity(true));
        Assert.Equal(0.8f, loaded.MeleePositionalStyle.Opacity(false));
        Assert.Equal(3f, loaded.MeleePositionalStyle.LineThickness);
        Assert.False(loaded.MeleePositionalStyle.RangeRingAtPlayerHeight);
        Assert.False(loaded.MeleePositionalStyle.HideRangeRingsForRanged);
        Assert.Equal(new Vector4(0.25f, 0.5f, 0.75f, 1f), loaded.MeleePositionalStyle.Tint(true));
        Assert.Equal(new Vector4(0.75f, 0.5f, 0.25f, 1f), loaded.MeleePositionalStyle.Tint(false));
    }

    [Fact]
    public void SharedOpacityMigratesWithoutOverwritingExplicitValues()
    {
        var style = JsonSerializer.Deserialize<MeleePositionalStyle>("""{"Mode":0,"FillOpacity":0.57}""")!;
        Assert.Equal(MeleePositionalMode.Arc, style.Mode);
        Assert.Equal(0.57f, style.Opacity(true));
        Assert.Equal(0.57f, style.Opacity(false));
        var mixed = JsonSerializer.Deserialize<MeleePositionalStyle>(
            """{"AlignedOpacity":0.42,"FillOpacity":0.57,"AdjustOpacity":0.75}""")!;
        Assert.Equal(0.42f, mixed.Opacity(true));
        Assert.Equal(0.75f, mixed.Opacity(false));
    }

    [Fact]
    public void EachGuideRetainsItsOwnBrushWhileDisabled()
    {
        var style = new MeleePositionalStyle { PlayerPointCombatOnly = true, PlayerPointAutoColor = false };
        style.AttackRange.Color = [0.1, 0.2, 0.3];
        style.AttackRange.Opacity = 0.65f;
        style.GibbonRangeExtraDistance = 3.5f;
        style.GibbonRange.Thickness = 4.5f;
        style.PlayerPoint.Enabled = true;
        style.Border.Enabled = true;
        style.Border.Color = [0.9, 0.8, 0.7];
        var saved = JsonSerializer.Deserialize<MeleePositionalStyle>(JsonSerializer.Serialize(style))!;
        Assert.True(saved.PlayerPoint.Enabled && saved.PlayerPointCombatOnly);
        Assert.False(saved.PlayerPointAutoColor);
        Assert.False(saved.AttackRange.Enabled);
        Assert.False(saved.GibbonRange.Enabled);
        Assert.True(saved.Border.Enabled);
        Assert.Equal(new Vector4(0.9f, 0.8f, 0.7f, 1f), saved.Border.Tint());
        Assert.Equal(new Vector4(0.1f, 0.2f, 0.3f, 0.65f), saved.AttackRange.Tint());
        Assert.Equal(3.5f, saved.GibbonRangeExtraDistance);
        Assert.Equal(4.5f, saved.GibbonRange.Thickness);
        Assert.Equal(2f, saved.AttackRange.Thickness);
    }

    [Fact]
    public void GibbonRangeRequiresAttackRangeToBeEnabled()
    {
        var style = new MeleePositionalStyle();
        style.GibbonRange.Enabled = true;
        Assert.False(style.HasRangeRing);
        Assert.False(style.HasGibbonRange);

        style.AttackRange.Enabled = true;
        Assert.True(style.HasRangeRing);
        Assert.True(style.HasGibbonRange);
    }

    [Fact]
    public void InvalidValuesAreClampedOrFallBackToTheirDefaults()
    {
        var style = new MeleePositionalStyle
        {
            Mode = (MeleePositionalMode)99,
            SizeScale = 9f,
            AdjustOpacity = -0.5f,
            AlignedColor = [-1, 0.5, 2],
            AdjustColor = [1, double.NaN, 0],
        };

        Assert.Equal(MeleePositionalMode.Sector, style.Mode);
        Assert.Equal(2f, style.SizeScale);
        Assert.Equal(0f, style.AdjustOpacity);
        Assert.Equal(new Vector4(0f, 0.5f, 1f, 1f), style.Tint(true));
        Assert.Equal(UiColors.StatePaused, style.Tint(false));

        style.SizeScale = float.PositiveInfinity;
        style.AlignedOpacity = float.NaN;
        Assert.Equal(1f, style.SizeScale);
        Assert.Equal(0.24f, style.AlignedOpacity);
        style.LineThickness = float.NaN;
        Assert.Equal(2f, style.LineThickness);
        style.GibbonRangeExtraDistance = 9f;
        Assert.Equal(5f, style.GibbonRangeExtraDistance);
        style.GibbonRangeExtraDistance = -1f;
        Assert.Equal(0f, style.GibbonRangeExtraDistance);
        style.GibbonRangeExtraDistance = float.NaN;
        Assert.Equal(2f, style.GibbonRangeExtraDistance);
        var invalid = JsonSerializer.Deserialize<MeleePositionalStyle>(
            """{"Border":null,"PlayerPoint":null,"AttackRange":{"Thickness":999,"Opacity":-1},"GibbonRange":null}""")!;
        Assert.False(invalid.Border.Enabled || invalid.PlayerPoint.Enabled || invalid.GibbonRange.Enabled);
        Assert.Equal(6f, invalid.AttackRange.Thickness);
        Assert.Equal(0f, invalid.AttackRange.Tint().W);
    }
}
