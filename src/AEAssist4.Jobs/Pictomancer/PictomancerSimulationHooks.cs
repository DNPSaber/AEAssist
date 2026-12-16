using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerGaugeModel;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist4.Jobs.Pictomancer;

/// <summary>结算画布和肖像、以太色调、黑白颜料及绘灵幻景层数。</summary>
internal sealed class PictomancerSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint id, ISimulatedWorldView world)
    {
        var canvas = (PictomancerCanvasFlags)Read(world, CanvasSlot);
        var creature = (PictomancerCreatureFlags)Read(world, CreatureSlot);
        if (id is >= 34650 and <= 34661)
        {
            var dark = id is >= 34653 and <= 34655 or >= 34659;
            return dark == world.HasPlayerStatus(Subtractive) && (HueStep(id) switch
            {
                0 => !world.HasPlayerStatus(Hue) && !world.HasPlayerStatus(HueTwo),
                1 => world.HasPlayerStatus(Hue),
                _ => world.HasPlayerStatus(HueTwo)
            });
        }

        return id switch
        {
            34662 or 34663 => Read(world, PaintSlot) > 0 && (id == 34663) == world.HasPlayerStatus(Monochrome),
            >= 34664 and <= 34667 => (canvas & CreatureCanvas) == 0
                && CreaturePart(id - 34664) == NextCreature(creature, world.PlayerLevel),
            34668 => (canvas & PictomancerCanvasFlags.Weapon) == 0 && !world.HasPlayerStatus(Hammer),
            34669 => (canvas & PictomancerCanvasFlags.Landscape) == 0 && !world.HasPlayerStatus(Starry),
            >= 34670 and <= 34673 => (canvas & CreaturePart(id - 34670)) != 0,
            34674 => world.InCombat && (canvas & PictomancerCanvasFlags.Weapon) != 0 && !world.HasPlayerStatus(Hammer),
            34675 => world.InCombat && (canvas & PictomancerCanvasFlags.Landscape) != 0,
            34676 => (creature & PictomancerCreatureFlags.MooglePortrait) != 0,
            34677 => (creature & PictomancerCreatureFlags.MadeenPortrait) != 0,
            34678 => world.PlayerStatusStacks(Hammer) == 3
                || world.PlayerLevel < HammerComboLevel && world.HasPlayerStatus(Hammer),
            34679 => world.PlayerStatusStacks(Hammer) == 2,
            34680 => world.PlayerStatusStacks(Hammer) == 1 && world.PlayerLevel >= HammerComboLevel,
            34681 => world.HasPlayerStatus(PrismReady),
            34683 => !world.HasPlayerStatus(Subtractive)
                && (world.HasPlayerStatus(FreePalette) || Read(world, PaletteSlot) >= PaletteCost),
            _ => null
        };
    }

    public int? AdjustRecastMs(uint id, int baseRecastMs, ISimulatedWorldView world)
    {
        if (IsMotif(id))
            return world.InCombat ? MotifRecastMs : PrecombatMotifRecastMs;
        if (id == 34688 && world.HasPlayerStatus(RainbowReady))
            return baseRecastMs * EnhancedRainbowRecastMs / RainbowRecastMs;
        return UsesInspiration(id) && world.HasPlayerStatus(Inspiration)
            ? (int)(baseRecastMs * HyperphantasiaSpeed) : null;
    }

    public long? AdjustCastMs(uint id, long castMs, ISimulatedWorldView world)
    {
        if (IsMotif(id))
            return world.InCombat ? 3000 : 0;
        if (id == 34688 && (world.HasPlayerStatus(RainbowReady) || world.HasPlayerStatus(Swift)))
            return 0;
        return UsesInspiration(id) && world.HasPlayerStatus(Inspiration)
            ? (long)(castMs * HyperphantasiaSpeed) : null;
    }

    public void ApplyAfterAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (id is >= 34650 and <= 34661)
            FinishColor(id, world, mutator);
        else if (id is >= 34664 and <= 34677)
            ApplyCanvasAction(id, world, mutator);
        else
            ApplyOtherAction(id, world, mutator);

        if (!UsesInspiration(id) || !world.HasPlayerStatus(Inspiration))
            return;

        var stacks = world.PlayerStatusStacks(Hyperphantasia);
        mutator.RemovePlayerStatus(Hyperphantasia, singleStack: true);
        if (stacks <= 1)
        {
            mutator.RemovePlayerStatus(Inspiration);
            if (world.PlayerLevel >= RainbowLevel)
                mutator.ApplyPlayerStatus(RainbowReady, StatusDurationMs);
        }
    }

    private static void FinishColor(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var step = HueStep(id);
        // 同步到下一色未解锁的等级时回到红色，避免色调锁死唯一可用魔法。
        if (step == 0)
        {
            if (world.PlayerLevel >= 5)
                mutator.ApplyPlayerStatus(Hue, StatusDurationMs);
        }
        else
        {
            mutator.RemovePlayerStatus(step == 1 ? Hue : HueTwo);
            if (step == 1 && world.PlayerLevel >= 15)
                mutator.ApplyPlayerStatus(HueTwo, StatusDurationMs);
        }
        var dark = id is >= 34653 and <= 34655 or >= 34659;
        if (dark)
            mutator.RemovePlayerStatus(Subtractive, singleStack: true);
        if (step != 2)
            return;
        if (!dark && world.PlayerLevel >= 60)
            Add(world, mutator, PaletteSlot, PaletteGain);
        if (world.PlayerLevel >= HolyLevel)
            Add(world, mutator, PaintSlot, 1);
    }

    private static void ApplyCanvasAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var canvas = (PictomancerCanvasFlags)Read(world, CanvasSlot);
        var creature = (PictomancerCreatureFlags)Read(world, CreatureSlot);
        switch (id)
        {
            case >= 34664 and <= 34667:
                canvas |= CreaturePart(id - 34664);
                break;
            case 34668:
                canvas |= PictomancerCanvasFlags.Weapon;
                break;
            case 34669:
                canvas |= PictomancerCanvasFlags.Landscape;
                break;
            case >= 34670 and <= 34673:
                canvas &= ~CreatureCanvas;
                var keptPortrait = creature & Portrait;
                creature = id switch
                {
                    34670 => keptPortrait | PictomancerCreatureFlags.Pom,
                    34671 => PictomancerCreatureFlags.MooglePortrait
                        | (world.PlayerLevel >= MadeenLevel
                            ? PictomancerCreatureFlags.Pom | PictomancerCreatureFlags.Wings : 0),
                    34672 => creature | PictomancerCreatureFlags.Claw,
                    _ => PictomancerCreatureFlags.MadeenPortrait
                };
                break;
            case 34674:
                canvas &= ~PictomancerCanvasFlags.Weapon;
                break;
            case 34675:
                canvas &= ~PictomancerCanvasFlags.Landscape;
                break;
            case 34676 or 34677:
                creature &= ~Portrait;
                break;
        }
        mutator.TryWriteCustomGaugeField(CanvasSlot, (byte)canvas);
        mutator.TryWriteCustomGaugeField(CreatureSlot, (byte)creature);
    }

    private static void ApplyOtherAction(uint id, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        switch (id)
        {
            case 34662:
            case 34663:
                Add(world, mutator, PaintSlot, -1);
                if (id == 34663)
                    mutator.RemovePlayerStatus(Monochrome);
                break;
            case 34678 or 34679 or 34680:
                mutator.RemovePlayerStatus(Hammer, singleStack: true);
                break;
            case 34681:
                mutator.RemovePlayerStatus(PrismReady);
                break;
            case 34683:
                if (world.HasPlayerStatus(FreePalette))
                    mutator.RemovePlayerStatus(FreePalette);
                else
                    Add(world, mutator, PaletteSlot, -PaletteCost);
                break;
            case 34688:
                if (world.HasPlayerStatus(RainbowReady))
                    mutator.RemovePlayerStatus(RainbowReady);
                else if (world.HasPlayerStatus(Swift))
                    mutator.RemovePlayerStatus(Swift);
                Add(world, mutator, PaintSlot, 1);
                break;
        }
    }

    private static int HueStep(uint id) => (int)((id - 34650) % 3);
    private static bool UsesInspiration(uint id) => id is >= 34650 and <= 34663 or 34681;
    private static bool IsMotif(uint id) => id is >= 34664 and <= 34669;
    private static PictomancerCanvasFlags CreaturePart(uint index) => (PictomancerCanvasFlags)(1 << (int)index);

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void Add(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, Fields[slot].MaxValue));
}
