using System.Numerics;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>
/// 滚动区的两件事：滚轮平滑滚动，以及上下边缘渐隐（内容滚到边上时淡出去，而不是被一刀切断）。
/// 渐隐不是盖一条色带（底色半透明时色带会露出来），而是把这块滚动区已经画好的顶点按离边缘的距离调低透明度，
/// 连同里面嵌套的子窗口一起处理；滚动条不受影响。
/// <para>
/// 用法：滚动容器打开时带上 <see cref="Flags"/>（关掉 ImGui 自带的"滚一格跳一段"），进到容器里第一句写
/// <c>using var scroll = UiScroll.Begin();</c>。滚轮只改"目标位置"，实际位置每帧朝目标减速逼近。
/// 嵌套的滚动区由最里面那个能滚的接住滚轮；拖滚动条、代码里设滚动位置都照常生效。
/// </para>
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only fixed-capacity scroll glide and edge-fade scratch buffers.")]
public static class UiScroll
{
    /// <summary>滚动容器要带的窗口标志：滚轮交给 <see cref="Begin"/> 处理。</summary>
    public const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoScrollWithMouse;

    /// <summary>滚一格后滑到位大约用的秒数。</summary>
    public const float GlideSeconds = 0.20f;

    /// <summary>边缘渐隐带的高度（逻辑像素）。</summary>
    public const float FadeHeight = 28f;

    private const int StateCapacity = 64;
    private const int FadedWindowCapacity = 64;
    private const int KeepShrinkThreshold = 65536;
    private const int KeepShrinkIdleFrames = 120;

    private static readonly StateSlot[] StateSlots = new StateSlot[StateCapacity];
    private static readonly uint[] FadedWindowIds = new uint[FadedWindowCapacity];
    private static int _fadedWindowCount;
    private static int _fadedFrame = -1;
    private static int _wheelFrame = -1;
    private static int _keepOversizedFrames;

    /// <summary>重置静态滚动状态与暂存缓冲（供测试或上下文重建时调用）。</summary>
    internal static void ResetState()
    {
        Array.Clear(StateSlots);
        Array.Clear(FadedWindowIds);
        _fadedWindowCount = 0;
        _fadedFrame = -1;
        _wheelFrame = -1;
        _keepOversizedFrames = 0;
        _keepGen = 0;
        if (_keepMark.Length > 4096)
            _keepMark = new uint[4096];
        else
            Array.Clear(_keepMark);
    }

    /// <summary>纯函数：滚轮一格滚多少像素——五行字，但不超过可视高度的三分之二（与 ImGui 自带的一致）。</summary>
    public static float WheelStep(float fontSize, float viewHeight)
        => MathF.Floor(MathF.Min(5f * fontSize, viewHeight * 0.67f));

    /// <summary>纯函数：离边缘还有 <paramref name="distance"/> 像素可滚时，这条边的渐隐强度（0 = 已经到头，不渐隐）。</summary>
    public static float EdgeAmount(float distance, float fadeHeight)
        => fadeHeight <= 0f ? 0f : Math.Clamp(distance / fadeHeight, 0f, 1f);

    /// <summary>纯函数：滚轮滚了 <paramref name="wheel"/> 格之后的目标位置，夹在可滚范围里。</summary>
    public static float NextTarget(float target, float wheel, float step, float max)
        => Math.Clamp(target - wheel * step, 0f, MathF.Max(0f, max));

    /// <summary>
    /// 纯函数：纵坐标 <paramref name="y"/> 处的内容该保留多少透明度（1 = 不变，0 = 完全淡出）。
    /// 上下各有一条高 <paramref name="band"/> 的渐隐带，强度分别是 <paramref name="topAmount"/>、<paramref name="bottomAmount"/>。
    /// </summary>
    public static float EdgeFactor(float y, float top, float bottom, float band, float topAmount, float bottomAmount)
    {
        if (band <= 0f)
            return 1f;
        var factor = 1f;
        if (topAmount > 0f && y < top + band)
            factor = MathF.Min(factor, 1f - topAmount * (1f - Math.Clamp((y - top) / band, 0f, 1f)));
        if (bottomAmount > 0f && y > bottom - band)
            factor = MathF.Min(factor, 1f - bottomAmount * (1f - Math.Clamp((bottom - y) / band, 0f, 1f)));
        return factor;
    }

    /// <summary>进入当前滚动容器：推进平滑滚动；作用域结束时处理滚轮并让上下边缘的内容渐隐。</summary>
    public static Region Begin()
    {
        var id = ImGui.GetID("##ui-scroll");
        var frame = ImGui.GetFrameCount();
        TryGetState(id, frame, out var state);
        var scrollY = ImGui.GetScrollY();
        var max = ImGui.GetScrollMaxY();
        if (state.Active)
        {
            // 用户按下鼠标（去拖滚动条、点控件）就把控制权交回去。
            if (ImGui.IsMouseDown(ImGuiMouseButton.Left))
            {
                state.Active = false;
            }
            else
            {
                state.Target = MathF.Min(state.Target, max);
                state.Position = UiAnim.GlideStep(state.Position, state.Target, ImGui.GetIO().DeltaTime, GlideSeconds);
                if (MathF.Abs(state.Position - state.Target) < 0.5f)
                {
                    state.Position = state.Target;
                    state.Active = false;
                }

                ImGui.SetScrollY(state.Position);
            }
        }

        if (!state.Active)
        {
            state.Position = scrollY;
            state.Target = scrollY;
        }

        StoreState(id, state, frame);
        // 记下此刻绘制列表里已有多少顶点：窗口自己的滚动条在这之前画好，渐隐时跳过它。
        var window = ImGuiP.GetCurrentWindow();
        var firstVertex = window.IsNull || window.DrawList.IsNull ? 0 : window.DrawList.VtxBuffer.Size;
        return new Region(id, firstVertex);
    }
    // 被裁掉的子卡片不会执行内容回调，定位时让它们参与下一帧的布局计算。
    public static void MeasureClippedChildren() => MeasureClippedChildren(ImGuiP.GetCurrentWindow());

    private static void MeasureClippedChildren(ImGuiWindowPtr window)
    {
        if (window.IsNull)
            return;

        ref var children = ref window.DC.ChildWindows;
        for (var i = 0; i < children.Size; i++)
        {
            var child = children[i];
            if (child.IsNull || !child.Active)
                continue;
            if (child.SkipItems)
                child.HiddenFramesCannotSkipItems = 2;
            else
                MeasureClippedChildren(child);
        }
    }

    // 卡片内的控件需要同时带动外层内容区，逐层扣除即将产生的滚动量。
    public static void Reveal(float screenY)
    {
        var window = ImGuiP.GetCurrentWindow();
        while (!window.IsNull && (window.Flags & ImGuiWindowFlags.ChildWindow) != 0)
        {
            if ((window.Flags & ImGuiWindowFlags.NoScrollbar) == 0 && window.ScrollMax.Y > 0)
            {
                var center = (window.InnerRect.Min.Y + window.InnerRect.Max.Y) * 0.5f;
                var scroll = Math.Clamp(window.Scroll.Y + screenY - center, 0f, window.ScrollMax.Y);
                ImGuiP.SetScrollY(window, scroll);
                screenY -= scroll - window.Scroll.Y;
            }
            window = window.ParentWindow;
        }
    }

    private static void End(uint id, int firstVertex)
    {
        var max = ImGui.GetScrollMaxY();
        var io = ImGui.GetIO();
        var window = ImGuiP.GetCurrentWindow();
        if (window.IsNull)
            return;
        var hovered = OwnsWheel(window);
        var top = window.InnerRect.Min.Y;
        var bottom = window.InnerRect.Max.Y;
        var frame = ImGui.GetFrameCount();

        // 滚轮：里层的滚动区先结束、先接住；这一帧已经有人接了就不再处理。按住 Ctrl 的滚轮留给别的用途。
        if (hovered && io.MouseWheel != 0f && !io.KeyCtrl && _wheelFrame != frame)
        {
            var step = WheelStep(ImGui.GetFontSize(), bottom - top);
            if (io.KeyShift && ImGui.GetScrollMaxX() > 0f)
            {
                ImGui.SetScrollX(ImGui.GetScrollX() - io.MouseWheel * step);
                _wheelFrame = frame;
            }
            else if (!io.KeyShift && max > 0f && TryGetState(id, frame, out var state))
            {
                state.Target = NextTarget(state.Target, io.MouseWheel, step, max);
                state.Active = true;
                StoreState(id, state, frame);
                _wheelFrame = frame;
            }
        }

        if (max <= 0f)
            return;

        var scrollY = ImGui.GetScrollY();
        var fade = FadeHeight * ImGuiHelpers.GlobalScale;
        var topAmount = EdgeAmount(scrollY, fade);
        var bottomAmount = EdgeAmount(max - scrollY, fade);
        if (topAmount <= 0f && bottomAmount <= 0f)
            return;

        FadeVertices(window.DrawList, firstVertex, top, bottom, fade, topAmount, bottomAmount);
        FadeChildren(window, top, bottom, fade, topAmount, bottomAmount, frame, depth: 0);
        MarkWindowFaded(window.ID, frame);
    }

    private static void MarkWindowFaded(uint windowId, int frame)
    {
        if (frame != _fadedFrame)
        {
            _fadedFrame = frame;
            _fadedWindowCount = 0;
        }
        if (_fadedWindowCount < FadedWindowIds.Length)
            FadedWindowIds[_fadedWindowCount++] = windowId;
    }

    private static bool WasWindowFadedThisFrame(uint windowId, int frame)
    {
        if (frame != _fadedFrame)
            return false;
        for (var i = 0; i < _fadedWindowCount; i++)
        {
            if (FadedWindowIds[i] == windowId)
                return true;
        }
        return false;
    }

    // 这一下滚轮归不归本滚动区：鼠标得停在本窗口或它的子窗口上，而且中间没有别人会自己滚——
    // 弹出层（下拉列表、右键菜单）不算本窗口的一部分；能自己滚的子窗口（带滚动的表格、多行输入）由 ImGui 原生处理，
    // 这里再滚一次就成了两处一起动。
    private static unsafe bool OwnsWheel(ImGuiWindowPtr window)
    {
        var current = ImGui.GetCurrentContext().HoveredWindow;
        for (var depth = 0; depth < 16 && !current.IsNull; depth++)
        {
            if (current.Handle == window.Handle)
                return true;
            if ((current.Flags & ImGuiWindowFlags.ChildWindow) == 0)
                return false;
            if ((current.Flags & ImGuiWindowFlags.NoScrollWithMouse) == 0 && current.ScrollMax.Y > 0f)
                return false;
            current = current.ParentWindow;
        }

        return false;
    }

    // 嵌套的子窗口（卡片等）各有自己的绘制列表，一并处理；若本帧已自行做过 UiScroll 渐隐则跳过以免双重衰减。
    // 子窗口矩形完全在视口外或完全落在安全区内时跳过，避免无意义顶点与三角形扫描。
    private static void FadeChildren(ImGuiWindowPtr window, float top, float bottom, float band, float topAmount, float bottomAmount, int frame, int depth)
    {
        if (depth > 6)
            return;
        var upper = top + band;
        var lower = bottom - band;
        ref var children = ref window.DC.ChildWindows;
        for (var index = 0; index < children.Size; index++)
        {
            var child = children[index];
            if (child.IsNull || !child.Active)
                continue;
            var rect = child.OuterRectClipped;
            if (rect.Max.Y <= rect.Min.Y || rect.Max.Y <= top || rect.Min.Y >= bottom)
                continue;
            var touchesTop = topAmount > 0f && rect.Min.Y < upper;
            var touchesBottom = bottomAmount > 0f && rect.Max.Y > lower;
            if (!touchesTop && !touchesBottom)
                continue;
            if (!WasWindowFadedThisFrame(child.ID, frame))
                FadeVertices(child.DrawList, 0, top, bottom, band, topAmount, bottomAmount);
            FadeChildren(child, top, bottom, band, topAmount, bottomAmount, frame, depth + 1);
        }
    }

    // 逐顶点调透明度只对小图元（文字、图标、开关、一行设置）成立：大块的底（整张卡片、子窗口底色）只有四个角上有顶点，
    // 调了角上的透明度会让整块底从头渐变到尾，上下两头都进了渐隐带时甚至整块消失。所以先过一遍三角形，
    // 高度超过渐隐带三倍的图元整个不动，其余的才按位置淡出。使用代际时间戳省去每帧 Array.Clear。
    private static uint[] _keepMark = new uint[4096];
    private static uint _keepGen;

    private static unsafe void FadeVertices(ImDrawListPtr drawList, int first, float top, float bottom, float band, float topAmount, float bottomAmount)
    {
        if (drawList.IsNull)
            return;
        var vertices = drawList.VtxBuffer.Data;
        var count = drawList.VtxBuffer.Size;
        if (count <= 0 || vertices == null)
            return;
        if (_keepMark.Length < count)
        {
            _keepMark = new uint[Math.Max(count, _keepMark.Length * 2)];
            _keepGen = 0;
            _keepOversizedFrames = 0;
        }
        else if (_keepMark.Length > KeepShrinkThreshold && count <= 8192)
        {
            if (++_keepOversizedFrames > KeepShrinkIdleFrames)
            {
                _keepMark = new uint[Math.Max(4096, count * 2)];
                _keepGen = 0;
                _keepOversizedFrames = 0;
            }
        }
        else
        {
            _keepOversizedFrames = 0;
        }
        if (++_keepGen == 0)
        {
            Array.Clear(_keepMark);
            _keepGen = 1;
        }
        var gen = _keepGen;

        var upper = top + band;
        var lower = bottom - band;
        var indices = drawList.IdxBuffer.Data;
        var indexCount = drawList.IdxBuffer.Size;
        var limit = band * 3f;
        ref var commands = ref drawList.CmdBuffer;
        for (var c = 0; c < commands.Size; c++)
        {
            var command = commands[c];
            if (command.UserCallback != null)
                continue;
            var clip = command.ClipRect;
            if (clip.W >= clip.Y
                && (topAmount <= 0f || clip.Y >= upper)
                && (bottomAmount <= 0f || clip.W <= lower))
                continue;

            var baseVertex = (long)command.VtxOffset;
            var start = (long)command.IdxOffset;
            var end = Math.Min((long)indexCount, start + command.ElemCount);
            for (var i = start; i + 2 < end; i += 3)
            {
                var a = baseVertex + indices[i];
                var b = baseVertex + indices[i + 1];
                var d = baseVertex + indices[i + 2];
                if ((ulong)a >= (ulong)count || (ulong)b >= (ulong)count || (ulong)d >= (ulong)count)
                    continue;
                var ya = vertices[a].Pos.Y;
                var yb = vertices[b].Pos.Y;
                var yd = vertices[d].Pos.Y;
                var minY = MathF.Min(ya, MathF.Min(yb, yd));
                var maxY = MathF.Max(ya, MathF.Max(yb, yd));
                if ((topAmount <= 0f || minY >= upper) && (bottomAmount <= 0f || maxY <= lower))
                    continue;
                if (maxY - minY <= limit)
                    continue;
                _keepMark[a] = gen;
                _keepMark[b] = gen;
                _keepMark[d] = gen;
            }
        }

        for (var index = Math.Max(0, first); index < count; index++)
        {
            if (_keepMark[index] == gen)
                continue;
            var vertex = vertices + index;
            var y = vertex->Pos.Y;
            if (y >= upper && y <= lower)
                continue;
            var factor = EdgeFactor(y, top, bottom, band, topAmount, bottomAmount);
            if (factor >= 1f)
                continue;
            var color = vertex->Col;
            var alpha = (uint)((color >> 24) * factor);
            vertex->Col = (color & 0x00FFFFFFu) | (alpha << 24);
        }
    }
    private struct State
    {
        public float Position;
        public float Target;
        public bool Active;
    }

    private struct StateSlot
    {
        public bool Used;
        public uint Id;
        public int LastAccessFrame;
        public State State;
    }

    private static bool TryGetState(uint id, int frame, out State state)
    {
        for (var i = 0; i < StateSlots.Length; i++)
        {
            ref var slot = ref StateSlots[i];
            if (slot.Used && slot.Id == id)
            {
                // 连续两帧没出现（窗口关闭后重开或上下文重置）时清掉残留惯性。
                var stale = (uint)(frame - slot.LastAccessFrame) > 1u;
                slot.LastAccessFrame = frame;
                if (stale)
                    slot.State.Active = false;
                state = slot.State;
                return true;
            }
        }

        state = default;
        return false;
    }

    private static void StoreState(uint id, State state, int frame)
    {
        var victim = 0;
        for (var i = 0; i < StateSlots.Length; i++)
        {
            ref var slot = ref StateSlots[i];
            if (slot.Used && slot.Id == id)
            {
                slot.State = state;
                slot.LastAccessFrame = frame;
                return;
            }

            if (!slot.Used)
            {
                victim = i;
                break;
            }

            if (StateSlots[victim].Used && (uint)(frame - slot.LastAccessFrame) > (uint)(frame - StateSlots[victim].LastAccessFrame))
                victim = i;
        }

        ref var target = ref StateSlots[victim];
        target.Used = true;
        target.Id = id;
        target.LastAccessFrame = frame;
        target.State = state;
    }

    /// <summary>滚动区作用域；结束时处理滚轮并让上下边缘的内容渐隐。</summary>
    public readonly struct Region : IDisposable
    {
        private readonly uint _id;
        private readonly int _firstVertex;
        private readonly bool _active;

        internal Region(uint id, int firstVertex)
        {
            _id = id;
            _firstVertex = firstVertex;
            _active = true;
        }
        /// <inheritdoc />
        public void Dispose()
        {
            if (_active)
                End(_id, _firstVertex);
        }
    }
}
