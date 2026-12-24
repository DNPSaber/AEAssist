using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Config;

/// <summary>单个小队槽位的主键及修饰键。</summary>
public sealed class TankSupportSlotBinding
{
    public int KeyCode { get; set; }
    public bool Control { get; set; }
    public bool Shift { get; set; }
    public bool Alt { get; set; }

    public bool IsBound => KeyCode > 0;

    internal static bool IsMainKey(int key) =>
        key is > 0 and <= 0xFF and not (>= 0x10 and <= 0x12) and not (>= 0xA0 and <= 0xA5);

    public HotkeyChord ToChord() => new(KeyCode, Control, Shift, Alt);

    public void Set(HotkeyChord chord)
    {
        if (!IsMainKey(chord.KeyCode))
        {
            Clear();
            return;
        }

        KeyCode = chord.KeyCode;
        Control = chord.Control;
        Shift = chord.Shift;
        Alt = chord.Alt;
    }

    public void Clear()
    {
        KeyCode = 0;
        Control = Shift = Alt = false;
    }
}
