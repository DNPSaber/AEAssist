using System.Diagnostics.CodeAnalysis;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 热键的显示形态：把「键码 + 修饰键」拼成用户能一眼读出来的字符串。
/// </summary>
///
/// <remarks>
/// 这两个字符串是**给机器读的显示文本，不是界面文案**：`C` / `F1` 是键的代号，没有第二种叫法，
/// 所以它们不进 i18n 表、允许英文（`(unbound)` 也是同理）。这与 AEAS0001 无关——那条禁的是中文字面量。
///
/// **两种形态各有一个读者，不能合并**：
/// <list type="bullet">
/// <item><see cref="Format"/> 是缩写（`C+B` / `C+S+G`）。它的读者是**角标**——浮层图标底下那条、
/// 面板热键页图标角上那块、设置行贴行的那几枚。角标只有一行字的高度，`Ctrl+Shift+B` 会把格子撑到
/// 比图标还宽，而格子宽度是整列取最大值量出来的，一条长键位就压坏一列。</item>
/// <item><see cref="Describe"/> 是全称（`Ctrl+B` / `Ctrl+Shift+G`）。它的读者是**悬停说明**——
/// 那里没有宽度约束，而"这个 C 是 Control 还是 C 键"正是新手最需要的一句。</item>
/// </list>
/// 顺序在两处都固定 Ctrl → Shift → Alt：顺序一变，同一次按键会显示成两种写法。
/// </remarks>
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Bounded framework-thread string formatting cache (max 256 entries per form) for hotkey display.")]
internal static class HotkeyFormatter
{
    // 没有主键时的形态。不返回空串：空串会让用户以为这个热键"没设键"，而它其实是设了但为空。
    private const string Unbound = "(unbound)";
    private const int MaxChordCacheEntries = 256;

    private static readonly Dictionary<Contracts.HotkeyChord, string> FormatCache = [];
    private static readonly Dictionary<Contracts.HotkeyChord, string> DescribeCache = [];
    private static readonly Dictionary<Contracts.HotkeyChord, string> CompactCache = [];
    private static readonly string[] DigitNames = ["0", "1", "2", "3", "4", "5", "6", "7", "8", "9"];
    private static readonly string[] LetterNames =
    [
        "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M",
        "N", "O", "P", "Q", "R", "S", "T", "U", "V", "W", "X", "Y", "Z"
    ];
    private static readonly string[] FunctionKeyNames =
    [
        "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"
    ];

    internal static int FormatCacheCount => FormatCache.Count;

    internal static int DescribeCacheCount => DescribeCache.Count;

    /// <summary>清空格式缓存，仅供测试隔离静态状态。</summary>
    internal static void ClearCachesForTests()
    {
        FormatCache.Clear();
        CompactCache.Clear();
        DescribeCache.Clear();
    }

    /// <summary>拼一个热键的**缩写**角标文本（`C+B`）；没有主键时返回 "(unbound)"。</summary>
    public static string Format(Contracts.HotkeyChord chord)
    {
        if (chord.KeyCode <= 0)
            return Unbound;
        if (FormatCache.TryGetValue(chord, out var cached))
            return cached;

        var formatted = Compose(chord, "C", "S", "A");
        if (FormatCache.Count < MaxChordCacheEntries)
            FormatCache[chord] = formatted;
        return formatted;
    }

    /// <summary>
    /// 拼一个热键的**紧凑**角标文本（`CA1`）：缩写去掉加号，给浮层图标右下角那枚小角标用。
    /// 角标比图标还窄，带加号的 `C+A+1` 放不下；完整写法在悬停说明里。
    /// </summary>
    public static string FormatCompact(Contracts.HotkeyChord chord)
    {
        if (chord.KeyCode <= 0)
            return Unbound;
        if (CompactCache.TryGetValue(chord, out var cached))
            return cached;

        var compact = Format(chord).Replace("+", string.Empty, StringComparison.Ordinal);
        if (CompactCache.Count < MaxChordCacheEntries)
            CompactCache[chord] = compact;
        return compact;
    }

    /// <summary>拼一个热键的**全称**文本（`Ctrl+B`），给悬停说明用。</summary>
    public static string Describe(Contracts.HotkeyChord chord)
    {
        if (chord.KeyCode <= 0)
            return Unbound;
        if (DescribeCache.TryGetValue(chord, out var cached))
            return cached;

        var described = Compose(chord, "Ctrl", "Shift", "Alt");
        if (DescribeCache.Count < MaxChordCacheEntries)
            DescribeCache[chord] = described;
        return described;
    }

    private static string Compose(Contracts.HotkeyChord chord, string control, string shift, string alt)
    {
        var key = KeyName(chord.KeyCode);
        if (!chord.Control && !chord.Shift && !chord.Alt)
            return key;

        // 仅在缓存未命中时拼接，避免引入临时 List。
        var handler = new System.Runtime.CompilerServices.DefaultInterpolatedStringHandler(3, 4);
        var hasPrefix = false;
        if (chord.Control)
        {
            handler.AppendFormatted(control);
            hasPrefix = true;
        }
        if (chord.Shift)
        {
            if (hasPrefix) handler.AppendLiteral("+");
            handler.AppendFormatted(shift);
            hasPrefix = true;
        }
        if (chord.Alt)
        {
            if (hasPrefix) handler.AppendLiteral("+");
            handler.AppendFormatted(alt);
            hasPrefix = true;
        }
        if (hasPrefix)
            handler.AppendLiteral("+");
        handler.AppendFormatted(key);
        return handler.ToStringAndClear();
    }

    /// <summary>键码 → 键名；表里没有的键码返回 "0xNN"（不是空串）。</summary>
    public static string KeyName(int keyCode) => keyCode switch
    {
        >= 0x30 and <= 0x39 => DigitNames[keyCode - 0x30],         // 0-9
        >= 0x41 and <= 0x5A => LetterNames[keyCode - 0x41],        // A-Z
        >= 0x70 and <= 0x7B => FunctionKeyNames[keyCode - 0x70],   // F1-F12
        0x08 => "Backspace",
        0x09 => "Tab",
        0x0D => "Enter",
        0x1B => "Esc",
        0x20 => "Space",
        0x21 => "PageUp",
        0x22 => "PageDown",
        0x23 => "End",
        0x24 => "Home",
        0x25 => "Left",
        0x26 => "Up",
        0x27 => "Right",
        0x28 => "Down",
        0x2D => "Insert",
        0x2E => "Delete",
        // 不认识的键码照写十六进制：这是"人读的名字"表，不是 Enum 名、也不是游戏动作表。
        // 猜一个名字比显示数字更糟——用户会以为自己按的是另一个键。
        _ => "0x" + keyCode.ToString("X2"),
    };
}
