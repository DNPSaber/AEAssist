using System;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Config;

/// <summary>四坦共用的热键栏布局和七个小队槽位绑定。</summary>
public sealed class TankSupportBarSettings
{
    public const int SlotCount = 7;
    public const byte FirstSlot = 2;
    public const float MinIconSize = 28f;
    public const float MaxIconSize = 64f;
    public const float DefaultIconSize = 44f;
    public const float DefaultBackgroundAlpha = 0.72f;

    public bool Enabled { get; set; }
    public float? X { get; set; }
    public float? Y { get; set; }
    public float IconSize { get; set; } = DefaultIconSize;
    public bool Locked { get; set; } = true;
    public float BackgroundAlpha { get; set; } = DefaultBackgroundAlpha;
    public TankSupportSlotBinding[] SlotBindings { get; set; } = CreateDefaultBindings();

    public static TankSupportSlotBinding[] CreateDefaultBindings()
    {
        var bindings = new TankSupportSlotBinding[SlotCount];
        for (var i = 0; i < bindings.Length; i++)
            bindings[i] = new();
        return bindings;
    }

    public void Normalize()
    {
        if (X is { } x && !float.IsFinite(x)) X = null;
        if (Y is { } y && !float.IsFinite(y)) Y = null;
        if (IconSize is not (>= MinIconSize and <= MaxIconSize)) IconSize = DefaultIconSize;
        if (BackgroundAlpha is not (>= 0 and <= 1)) BackgroundAlpha = DefaultBackgroundAlpha;

        var bindings = SlotBindings;
        if (bindings?.Length != SlotCount)
        {
            Array.Resize(ref bindings, SlotCount);
            SlotBindings = bindings;
        }

        for (var i = 0; i < SlotCount; i++)
        {
            var binding = SlotBindings[i] ??= new();
            if (!TankSupportSlotBinding.IsMainKey(binding.KeyCode))
                binding.Clear();
        }
    }

    public int SlotIndexOf(int pressedKeyCode, bool ctrl, bool shift, bool alt)
    {
        if (!TankSupportSlotBinding.IsMainKey(pressedKeyCode))
            return -1;

        for (var i = 0; i < SlotCount; i++)
        {
            var binding = SlotBindings[i];
            if (binding.KeyCode == pressedKeyCode && binding.Control == ctrl &&
                binding.Shift == shift && binding.Alt == alt)
                return i;
        }

        return -1;
    }

    public void SetBinding(int slotIndex, HotkeyChord chord)
    {
        if ((uint)slotIndex >= SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));

        var target = SlotBindings[slotIndex];
        for (var i = 0; i < SlotCount; i++)
            if (i != slotIndex && SlotBindings[i].ToChord() == chord)
                SlotBindings[i].Clear();

        target.Set(chord);
    }

    public void ClearBinding(int slotIndex)
    {
        if ((uint)slotIndex >= SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        SlotBindings[slotIndex].Clear();
    }

    public HotkeyChord GetChord(int slotIndex)
    {
        if ((uint)slotIndex >= SlotCount)
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        return SlotBindings[slotIndex].ToChord();
    }
}
