using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>国服 PvE 量谱、解锁与状态常数。</summary>
public static class PictomancerJobFacts
{
    public const byte MinLevel = 1;
    public const byte MaxLevel = 100;
    public const byte PaletteCap = 100;
    public const byte PaintCap = 5;
    public const byte PaletteCost = 50;
    public const byte PaletteGain = 25;
    public const byte AreaRedLevel = 25;
    public const byte AreaGreenLevel = 35;
    public const byte AreaBlueLevel = 45;
    public const byte AddleLevel = 8;
    public const byte TemperaCoatLevel = 10;
    public const byte SmudgeLevel = 20;
    public const byte SurecastLevel = 44;
    public const byte TemperaGrassaLevel = 88;
    public const byte HolyLevel = 80;
    public const byte HammerComboLevel = 86;
    public const byte CometLevel = 90;
    public const byte RainbowLevel = 92;
    public const byte MadeenLevel = 96;
    public const byte PrismLevel = 100;
    public const float AttackRange = 25;
    public const float SplashRadius = 5;
    public const float LineLength = 25;
    public const float LineHalfWidth = 2;
    public const float TemperaGrassaRadius = 30;
    public const int MotifRecastMs = 4000;
    public const int PrecombatMotifRecastMs = 1500;
    public const int NormalRecastMs = 2500;
    public const int SubtractiveRecastMs = 3300;
    public const int RainbowRecastMs = 6000;
    public const int EnhancedRainbowRecastMs = 2500;
    public const int StatusDurationMs = 30_000;
    public const int StarryDurationMs = 20_000;
    public const int StarryRecastMs = 120_000;
    public const int TemperaDurationMs = 10_000;
    public const int SmudgeRecastMs = 20_000;
    public const int SmudgeDurationMs = 5_000;
    public const int SurecastDurationMs = 6_000;
    public const float HyperphantasiaSpeed = 0.75f;
    public const uint Subtractive = 3674;
    public const uint Hue = 3675;
    public const uint HueTwo = 3676;
    public const uint RainbowReady = 3679;
    public const uint Hammer = 3680;
    public const uint PrismReady = 3681;
    public const uint Starry = 3685;
    public const uint SmudgeStatus = 3684;
    public const uint TemperaCoatStatus = 3686;
    public const uint TemperaGrassaStatus = 3687;
    public const uint Hyperphantasia = 3688;
    public const uint Inspiration = 3689;
    public const uint FreePalette = 3690;
    public const uint Monochrome = 3691;
    public const uint Swift = 167;
    public const uint LucidStatus = 1204;
    public const uint AddleStatus = 1203;
    public const uint SurecastStatus = 160;

    public const PictomancerCanvasFlags CreatureCanvas = PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Wing
        | PictomancerCanvasFlags.Claw | PictomancerCanvasFlags.Maw;
    public const PictomancerCreatureFlags Portrait = PictomancerCreatureFlags.MooglePortrait
        | PictomancerCreatureFlags.MadeenPortrait;

    public static PictomancerCanvasFlags NextCreature(PictomancerCreatureFlags flags, byte level)
    {
        if (level >= MadeenLevel)
        {
            if ((flags & PictomancerCreatureFlags.Claw) != 0)
                return PictomancerCanvasFlags.Maw;
            if ((flags & PictomancerCreatureFlags.Wings) != 0)
                return PictomancerCanvasFlags.Claw;
        }

        return (flags & PictomancerCreatureFlags.Pom) != 0 ? PictomancerCanvasFlags.Wing : PictomancerCanvasFlags.Pom;
    }
}
