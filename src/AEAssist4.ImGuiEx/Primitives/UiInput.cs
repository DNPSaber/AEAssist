using System.Buffers.Text;
using System.Globalization;
using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 可编辑控件封装（滑杆、拖动框、文本框、纯数字整数输入框、RGB 取色），返回本帧数值是否被用户修改。
/// label 同时作为显示文本与 ImGui ID，同名控件须附加 <c>##id</c> 后缀区分。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only per-frame empty-digits input edit tracking state.")]
public static class UiInput
{
    private const int DigitsIntBufferCapacity = 16;

    // 静态持有字符过滤回调委托，避免在每帧绘制热路径上分配或被 GC 提前回收。
    private static readonly ImGui.ImGuiInputTextCallbackDelegate FilterAsciiDigitsCallback = FilterAsciiDigits;

    // 记录当前被清空但仍在编辑态的 DigitsInt 控件 ID 与帧号，确保按回车/失焦提交时能准确识别空缓冲并回落到 min，且关闭重开后不残留。
    private static uint _emptyDigitsInputId;
    private static int _emptyDigitsFrame = -1;

    /// <summary>纯函数：计算非负上限 <paramref name="max"/> 所需的十进制最大位数（例如 99 返回 2）。</summary>
    public static int MaxDigits(int max)
    {
        if (max <= 0)
            return 1;

        var digits = 0;
        var remaining = max;
        while (remaining > 0)
        {
            remaining /= 10;
            digits++;
        }

        return digits;
    }

    /// <summary>纯函数：判断字符码点是否为 ASCII 数字 <c>'0'..'9'</c>。</summary>
    public static bool IsAsciiDigit(uint ch) => ch is >= '0' and <= '9';

    /// <summary>
    /// 纯函数：解析仅由 ASCII 数字组成的非负整数并钳制到 <c>[min, max]</c>。
    /// 空串或含任意非数字字符（符号、小数点、空格、字母等）返回 <c>false</c>。
    /// </summary>
    public static bool TryParseBoundedDigits(ReadOnlySpan<char> text, int min, int max, out int value)
    {
        ValidateDigitBounds(min, max);
        if (text.IsEmpty)
        {
            value = 0;
            return false;
        }

        long acc = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (!IsAsciiDigit(ch))
            {
                value = 0;
                return false;
            }

            acc = Math.Min((long)max, (acc * 10L) + (ch - '0'));
        }

        value = Math.Clamp((int)acc, min, max);
        return true;
    }

    /// <summary>
    /// 仅允许 ASCII 数字的整数输入框（稳态零堆分配，输入与粘贴阶段直接拦截负号、小数点与非数字字符）。
    /// 编辑中允许临时清空缓冲；失焦或回车提交空值时回落到 <paramref name="min"/>。
    /// </summary>
    public static bool DigitsInt(string label, ref int value, int min = 0, int max = 99)
    {
        ValidateDigitBounds(min, max);
        var clamped = Math.Clamp(value, min, max);
        var changed = clamped != value;
        value = clamped;

        var maxLen = Math.Min(MaxDigits(max) + 1, DigitsIntBufferCapacity);
        Span<byte> buf = stackalloc byte[DigitsIntBufferCapacity];
        var slice = buf[..maxLen];
        var id = ImGui.GetID(label);
        var frame = ImGui.GetFrameCount();
        if (_emptyDigitsInputId == id && (uint)(frame - _emptyDigitsFrame) > 1u)
            _emptyDigitsInputId = 0;

        if (_emptyDigitsInputId == id)
        {
            slice[0] = 0;
        }
        else if (Utf8Formatter.TryFormat(value, slice[..^1], out var written))
        {
            slice[written] = 0;
        }
        else
        {
            slice[0] = (byte)'0';
            slice[1] = 0;
        }

        const ImGuiInputTextFlags flags = ImGuiInputTextFlags.CharsDecimal
            | ImGuiInputTextFlags.CallbackCharFilter
            | ImGuiInputTextFlags.AutoSelectAll;

        var boxWidth = ImGui.CalcItemWidth();
        var edited = ImGui.InputText(label, slice, flags, FilterAsciiDigitsCallback);
        var active = ImGui.IsItemActive();
        var deactivatedAfterEdit = ImGui.IsItemDeactivatedAfterEdit();

        if (edited)
        {
            var len = slice.IndexOf((byte)0);
            if (len < 0)
                len = slice.Length;

            if (len == 0)
            {
                _emptyDigitsInputId = id;
                _emptyDigitsFrame = frame;
            }
            else
            {
                if (_emptyDigitsInputId == id)
                    _emptyDigitsInputId = 0;

                if (TryParseBoundedDigitsUtf8(slice[..len], min, max, out var bounded) && bounded != value)
                {
                    value = bounded;
                    changed = true;
                }
            }
        }

        if (deactivatedAfterEdit)
        {
            if (_emptyDigitsInputId == id)
            {
                _emptyDigitsInputId = 0;
                if (value != min)
                {
                    value = min;
                    changed = true;
                }
            }
        }
        else if (!active && _emptyDigitsInputId == id)
        {
            _emptyDigitsInputId = 0;
        }
        else if (active && _emptyDigitsInputId == id)
        {
            _emptyDigitsFrame = frame;
        }

        if (UiAutomationProbe.Enabled)
        {
            var itemMin = ImGui.GetItemRectMin();
            var itemMax = ImGui.GetItemRectMax();
            var boxMax = new Vector2(MathF.Min(itemMin.X + boxWidth, itemMax.X), itemMax.Y);
            UiAutomationProbe.RecordCustom(
                UiWidgetRole.TextInput,
                label,
                itemMin,
                boxMax,
                imguiId: ImGuiP.GetItemID(),
                hovered: ImGui.IsItemHovered(),
                active: active,
                visible: ImGui.IsItemVisible(),
                valueText: value.ToString(CultureInfo.InvariantCulture));
        }
        return changed;
    }

    private static void ValidateDigitBounds(int min, int max)
    {
        if (min < 0)
            throw new ArgumentOutOfRangeException(nameof(min), min, "Minimum value must be non-negative.");
        if (max < min)
            throw new ArgumentOutOfRangeException(nameof(max), max, "Maximum value must be greater than or equal to minimum.");
    }

    private static bool TryParseBoundedDigitsUtf8(ReadOnlySpan<byte> utf8, int min, int max, out int value)
    {
        if (utf8.IsEmpty)
        {
            value = 0;
            return false;
        }

        long acc = 0;
        for (var i = 0; i < utf8.Length; i++)
        {
            var b = utf8[i];
            if (!IsAsciiDigit(b))
            {
                value = 0;
                return false;
            }

            acc = Math.Min((long)max, (acc * 10L) + (b - '0'));
        }

        value = Math.Clamp((int)acc, min, max);
        return true;
    }

    private static int FilterAsciiDigits(ref ImGuiInputTextCallbackData data) =>
        IsAsciiDigit(data.EventChar) ? 0 : 1;

    /// <summary>浮点滑杆。</summary>
    public static bool SliderFloat(string label, ref float value, float min, float max)
        => SliderFloat(label, ref value, min, max, DefaultFloatFormat(min, max));

    /// <summary>纯函数：没指定格式时按取值范围选小数位——范围够大（≥ 20）显示整数，否则两位小数。不再一律三位小数。</summary>
    public static string DefaultFloatFormat(float min, float max) => MathF.Abs(max - min) >= 20f ? "%.0f" : "%.2f";

    /// <summary>纯函数：数值在 [min, max] 中的位置（0..1）；区间为空或数值非法时为 0。</summary>
    public static float Fraction(float value, float min, float max)
        => max > min && float.IsFinite(value) ? Math.Clamp((value - min) / (max - min), 0f, 1f) : 0f;

    // 滑杆的底自己画成"填充式"：从左端到当前值铺一段强调色，边上一道亮线当把手，数值文字浮在上面不被挡住；
    // 填充长度平滑跟随数值，悬停时渐亮。之后让 ImGui 用透明的底和把手画滑杆本体（交互与文字不变）。
    private static uint SliderBackdrop(string label, float fraction)
    {
        var style = ImGui.GetStyle();
        var scale = Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        var min = ImGui.GetCursorScreenPos();
        var size = new Vector2(ImGui.CalcItemWidth(), ImGui.GetFrameHeight());
        var max = min + size;
        var id = ImGui.GetID(label);
        var hover = AEAssist4.ImGuiEx.Effects.UiAnim.Peek(id);
        var shown = AEAssist4.ImGuiEx.Effects.UiAnim.Follow(id ^ 0x511DE000u, fraction, 0.04f);
        var drawList = ImGui.GetWindowDrawList();
        var rounding = style.FrameRounding;
        var bg = AEAssist4.ImGuiEx.Safety.UiColors.Mix(
            ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.FrameBg)),
            ImGui.ColorConvertU32ToFloat4(ImGui.GetColorU32(ImGuiCol.FrameBgHovered)),
            hover);
        drawList.AddRectFilled(min, max, ImGui.ColorConvertFloat4ToU32(bg), rounding);

        // 把手中心的位置与 ImGui 的换算一致：两端各留 2 像素和半个把手宽。
        var grab = style.GrabMinSize;
        var edge = min.X + 2f + grab * 0.5f + shown * MathF.Max(0f, size.X - 4f - grab);
        var context = ImGui.GetCurrentContext();
        var disabled = !context.IsNull && context.DisabledStackSize > 0;
        var accent = disabled ? AEAssist4.ImGuiEx.Safety.UiColors.IslandLine : AEAssist4.ImGuiEx.Safety.UiColors.Accent();
        using (new ClipRectScope(drawList, min, new Vector2(edge, max.Y), true))
        {
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(accent with { W = disabled ? 0.22f : 0.26f + 0.12f * hover }), rounding);
        }
        var line = MathF.Max(2f, MathF.Round(2f * scale));
        var inset = MathF.Round(4f * scale);
        drawList.AddRectFilled(new Vector2(edge - line * 0.5f, min.Y + inset), new Vector2(edge + line * 0.5f, max.Y - inset),
            ImGui.GetColorU32(accent with { W = disabled ? 0.55f : 0.75f + 0.25f * hover }), line * 0.5f);
        return id;
    }


    /// <summary>浮点滑杆（带自定义格式串）。</summary>
    public static bool SliderFloat(string label, ref float value, float min, float max, string format)
    {
        var id = SliderBackdrop(label, Fraction(value, min, max));
        bool changed;
        using (var colors = Dalamud.Interface.Utility.Raii.ImRaii.PushColor(ImGuiCol.FrameBg, Vector4.Zero))
        {
            colors.Push(ImGuiCol.FrameBgHovered, Vector4.Zero);
            colors.Push(ImGuiCol.FrameBgActive, AEAssist4.ImGuiEx.Safety.UiColors.IslandChipOffHovered with { W = 0.35f });
            colors.Push(ImGuiCol.SliderGrab, Vector4.Zero);
            colors.Push(ImGuiCol.SliderGrabActive, Vector4.Zero);
            changed = ImGui.SliderFloat(label, ref value, min, max, format);
        }

        AEAssist4.ImGuiEx.Effects.UiAnim.Toggle(id, ImGui.IsItemHovered() || ImGui.IsItemActive());
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.SliderFloat, label, valueText: value.ToString("G6", CultureInfo.InvariantCulture));
        return changed;
    }

    /// <summary>整数滑杆。</summary>
    public static bool SliderInt(string label, ref int value, int min, int max)
    {
        var id = SliderBackdrop(label, Fraction(value, min, max));
        bool changed;
        using (var colors = Dalamud.Interface.Utility.Raii.ImRaii.PushColor(ImGuiCol.FrameBg, Vector4.Zero))
        {
            colors.Push(ImGuiCol.FrameBgHovered, Vector4.Zero);
            colors.Push(ImGuiCol.FrameBgActive, AEAssist4.ImGuiEx.Safety.UiColors.IslandChipOffHovered with { W = 0.35f });
            colors.Push(ImGuiCol.SliderGrab, Vector4.Zero);
            colors.Push(ImGuiCol.SliderGrabActive, Vector4.Zero);
            changed = ImGui.SliderInt(label, ref value, min, max);
        }

        AEAssist4.ImGuiEx.Effects.UiAnim.Toggle(id, ImGui.IsItemHovered() || ImGui.IsItemActive());
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.SliderInt, label, valueText: value.ToString(CultureInfo.InvariantCulture));
        return changed;
    }

    /// <summary>浮点拖动。<paramref name="format"/> 决定显示几位小数（默认与 ImGui 一致的三位）。</summary>
    public static bool DragFloat(string label, ref float value, float speed,
        float min = 0f, float max = 0f, string format = "%.3f")
    {
        var changed = ImGui.DragFloat(label, ref value, speed, min, max, format);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.DragFloat, label, valueText: value.ToString("G6", CultureInfo.InvariantCulture));
        return changed;
    }

    /// <summary>整数拖动。</summary>
    public static bool DragInt(string label, ref int value, float speed, int min = 0, int max = 0)
    {
        var changed = ImGui.DragInt(label, ref value, speed, min, max);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.DragInt, label, valueText: value.ToString(CultureInfo.InvariantCulture));
        return changed;
    }

    /// <summary>
    /// 单行文本框。<paramref name="flags"/> 里最常用的是 <c>EnterReturnsTrue</c>（回车即提交）。
    /// </summary>
    public static bool Text(string label, ref string value, int maxLength = 512,
        ImGuiInputTextFlags flags = ImGuiInputTextFlags.None)
    {
        var changed = ImGui.InputText(label, ref value, maxLength, flags);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.TextInput, label, valueText: value);
        return changed;
    }

    /// <summary>三维取色（RGB）。</summary>
    public static bool Color(string label, ref Vector3 value)
    {
        var changed = ImGui.ColorEdit3(label, ref value);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(
                UiWidgetRole.ColorEdit,
                label,
                valueText: string.Create(CultureInfo.InvariantCulture, $"{value.X:F2},{value.Y:F2},{value.Z:F2}"));
        return changed;
    }
}
