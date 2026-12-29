using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>
/// 界面过渡表：按控件 ID 记一个 0..1 的进度（悬停、选中、展开、显隐），以及"刚被点了一下"的时刻（回弹）。
/// 固定容量、零堆分配；一个控件连续两帧没画就视为重新出现，从初值重新走。
/// 匀速（线性）推进由 <see cref="Towards"/> 完成，缓动与回弹曲线是纯函数，方便无头测试。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only fixed-capacity immediate-mode animation state table.")]
public static class UiAnim
{
    /// <summary>悬停淡入淡出的时长（秒）。</summary>
    public const float HoverSeconds = 0.10f;

    /// <summary>选中、开合这类状态切换的时长（秒）。</summary>
    public const float StateSeconds = 0.14f;

    /// <summary>页面、窗口、卡片入场的时长（秒）。</summary>
    public const float EnterSeconds = 0.18f;

    /// <summary>按下松开后回弹的时长（秒）。</summary>
    public const float BounceSeconds = 0.34f;

    /// <summary>弹簧的默认刚度：越大追得越快。</summary>
    public const float SpringStiffness = 320f;

    /// <summary>弹簧的默认阻尼比：1 是刚好不回弹，0.72 会冲过目标约 4% 再回来。</summary>
    public const float SpringDamping = 0.72f;

    private const int Capacity = 2048;
    private const int ProbeLimit = 12;
    private const int KickCapacity = 64;
    private static readonly Entry[] Entries = new Entry[Capacity];
    private static readonly Kicked[] Kicks = new Kicked[KickCapacity];
    private static double _lastKickTime = double.NegativeInfinity;
    private static int _activeKickCount;

    /// <summary>纯函数：把 current 朝 target 匀速推进 deltaSeconds；走完全程要 seconds 秒，不会越过目标。</summary>
    public static float Step(float current, float target, float deltaSeconds, float seconds)
    {
        if (current == target && float.IsFinite(current))
            return target;
        if (!float.IsFinite(target))
            return float.IsFinite(current) ? current : 0f;
        if (!(seconds > 0f) || !float.IsFinite(seconds) || !float.IsFinite(deltaSeconds) || !float.IsFinite(current))
            return target;
        var step = MathF.Max(0f, deltaSeconds) / seconds;
        return current < target ? MathF.Min(target, current + step) : MathF.Max(target, current - step);
    }

    /// <summary>纯函数：先快后慢的缓出（三次）。</summary>
    public static float EaseOutCubic(float t)
    {
        var clamped = Math.Clamp(t, 0f, 1f);
        var inverse = 1f - clamped;
        return 1f - inverse * inverse * inverse;
    }

    /// <summary>纯函数：带一点过冲的缓出——先冲过 1 再落回来，展开面板、弹出对勾时用。overshoot 越大冲得越多。</summary>
    public static float EaseOutBack(float t, float overshoot = 1.2f)
    {
        var clamped = Math.Clamp(t, 0f, 1f);
        var shifted = clamped - 1f;
        return 1f + (overshoot + 1f) * shifted * shifted * shifted + overshoot * shifted * shifted;
    }

    /// <summary>
    /// 纯函数：弹性回弹——被点了一下之后 elapsed 秒时的偏移量，范围约 [-1, 1]，先往负方向（按下去）再弹回并衰减到 0。
    /// seconds 之外恒为 0。
    /// </summary>
    public static float BounceAt(float elapsed, float seconds = BounceSeconds)
    {
        if (!(seconds > 0f) || !float.IsFinite(seconds) || elapsed < 0f || elapsed >= seconds || !float.IsFinite(elapsed))
            return 0f;
        var t = elapsed / seconds;
        // 一个半周期的正弦乘指数衰减，再乘 (1 - t) 保证末尾正好落到 0。
        return -MathF.Sin(t * MathF.PI * 3f) * MathF.Exp(-4f * t) * (1f - t);
    }

    /// <summary>纯函数：指数跟随——把 current 朝 target 拉近，halfLifeSeconds 秒走完剩余距离的一半；数值条平滑变化时用。</summary>
    public static float FollowStep(float current, float target, float deltaSeconds, float halfLifeSeconds)
    {
        if (current == target && float.IsFinite(current))
            return target;
        if (!float.IsFinite(target))
            return float.IsFinite(current) ? current : 0f;
        if (!(halfLifeSeconds > 0f) || !float.IsFinite(halfLifeSeconds) || !float.IsFinite(deltaSeconds) || !float.IsFinite(current))
            return target;
        var keep = MathF.Pow(0.5f, MathF.Max(0f, deltaSeconds) / halfLifeSeconds);
        var next = target + (current - target) * keep;
        return MathF.Abs(next - target) < 0.0005f ? target : next;
    }

    /// <summary>
    /// 纯函数：减速逼近。先快后慢地靠向目标（每一帧走掉剩余距离的固定比例），大约 <paramref name="seconds"/> 秒后落到目标上。
    /// 比匀速走更像"松手后滑到位"：一开始就有明显动作，快到时自己慢下来。
    /// </summary>
    public static float GlideStep(float current, float target, float deltaSeconds, float seconds)
    {
        if (current == target && float.IsFinite(current))
            return target;
        if (!float.IsFinite(target))
            return float.IsFinite(current) ? current : 0f;
        if (!(seconds > 0f) || !float.IsFinite(seconds) || !float.IsFinite(deltaSeconds) || !float.IsFinite(current))
            return target;
        // 剩余距离衰减到 0.2% 以内就算到了：exp(-6.2) ≈ 0.002，所以速率取 6.2 / seconds。
        var keep = MathF.Exp(-6.2f * MathF.Max(0f, deltaSeconds) / seconds);
        var next = target + (current - target) * keep;
        return MathF.Abs(next - target) < 0.002f ? target : next;
    }

    /// <summary>
    /// 纯函数：弹簧走一步。有加速也有减速，阻尼比小于 1 时会略微冲过目标再回来（回弹）。
    /// 长帧拆成不超过 1/120 秒的小步，帧率低也不会发散。
    /// </summary>
    public static void SpringStep(ref float value, ref float velocity, float target, float deltaSeconds, float stiffness = SpringStiffness, float dampingRatio = SpringDamping)
    {
        if (value == target && velocity == 0f && float.IsFinite(value))
            return;
        if (!float.IsFinite(target))
        {
            if (!float.IsFinite(value)) value = 0f;
            velocity = 0f;
            return;
        }
        if (!float.IsFinite(value) || !float.IsFinite(velocity) || !(stiffness > 0f) || !float.IsFinite(stiffness) || !float.IsFinite(dampingRatio))
        {
            value = target;
            velocity = 0f;
            return;
        }

        var delta = Math.Clamp(float.IsFinite(deltaSeconds) ? deltaSeconds : 0f, 0f, 0.25f);
        if (delta <= 0f)
            return;

        var damping = dampingRatio * 2f * MathF.Sqrt(stiffness);
        var steps = Math.Clamp((int)MathF.Ceiling(delta * 120f), 1, 30);
        var step = delta / steps;
        for (var i = 0; i < steps; i++)
        {
            velocity += (-stiffness * (value - target) - damping * velocity) * step;
            value += velocity * step;
        }

        if (!float.IsFinite(value) || !float.IsFinite(velocity) || (MathF.Abs(value - target) < 0.001f && MathF.Abs(velocity) < 0.01f))
        {
            value = target;
            velocity = 0f;
        }
    }

    /// <summary>
    /// 让一个值像弹簧一样追向目标（滑块、高亮条、尺寸变化用）：起步加速、到位前减速，默认带一点回弹。
    /// 第一次见到时直接落在目标上。
    /// </summary>
    public static float Spring(uint id, float target, float stiffness = SpringStiffness, float dampingRatio = SpringDamping)
    {
        ref var entry = ref Find(id, out var fresh, out var frame);
        if (fresh)
        {
            entry.Value = target;
            entry.Velocity = 0f;
        }
        else if (entry.LastFrame != frame && (entry.Value != target || entry.Velocity != 0f))
        {
            SpringStep(ref entry.Value, ref entry.Velocity, target, ImGui.GetIO().DeltaTime, stiffness, dampingRatio);
        }

        entry.LastFrame = frame;
        return entry.Value;
    }

    /// <summary>
    /// 开 / 关两态的过渡进度：on 时朝 1 走，否则朝 0 走（先快后慢）。第一次见到这个 ID 时直接落在目标上，
    /// 所以控件刚出现不会无缘无故播一遍动画。
    /// </summary>
    public static float Toggle(uint id, bool on, float seconds = HoverSeconds)
        => Towards(id, on ? 1f : 0f, seconds, on ? 1f : 0f);

    /// <summary>入场进度：这个 ID 上一帧没画过就从 0 开始，先快后慢地走到 1。窗口、页面、卡片出现时用。</summary>
    public static float Enter(uint id, float seconds = EnterSeconds)
        => Towards(id, 1f, seconds, 0f);

    /// <summary>
    /// 把这个 ID 的进度朝 target 推进并返回（减速逼近，见 <see cref="GlideStep"/>）。上一帧没画过（或第一次见到）时从 initial 出发。
    /// </summary>
    public static float Towards(uint id, float target, float seconds, float initial)
    {
        ref var entry = ref Find(id, out var fresh, out var frame);
        if (fresh)
        {
            entry.Value = initial == target ? target : GlideStep(initial, target, ImGui.GetIO().DeltaTime, seconds);
            entry.Key = 0;
        }
        else if (entry.LastFrame != frame && entry.Value != target)
        {
            // 同一帧里画第二次（同一个控件被量了两遍）不重复推进。
            entry.Value = GlideStep(entry.Value, target, ImGui.GetIO().DeltaTime, seconds);
        }

        entry.LastFrame = frame;
        return entry.Value;
    }

    /// <summary>
    /// 换页进度：同一个 ID 下 key 变了（切了导航项、页签、状态）就从 0 重新走到 1。第一次见到时直接是 1。
    /// </summary>
    public static float Switch(uint id, int key, float seconds = EnterSeconds)
    {
        ref var entry = ref Find(id, out var fresh, out var frame);
        if (fresh)
        {
            entry.Value = 1f;
            entry.Key = key;
        }
        else if (entry.Key != key)
        {
            entry.Key = key;
            entry.Value = 0f;
        }
        else if (entry.LastFrame != frame && entry.Value != 1f)
        {
            entry.Value = Step(entry.Value, 1f, ImGui.GetIO().DeltaTime, seconds);
        }

        entry.LastFrame = frame;
        return entry.Value;
    }

    /// <summary>数值平滑跟随：返回朝 target 靠拢后的值。第一次见到、或上一帧没画过时直接等于 target。</summary>
    public static float Follow(uint id, float target, float halfLifeSeconds = 0.08f)
    {
        ref var entry = ref Find(id, out var fresh, out var frame);
        if (fresh)
            entry.Value = target;
        else if (entry.LastFrame != frame && entry.Value != target)
            entry.Value = FollowStep(entry.Value, target, ImGui.GetIO().DeltaTime, halfLifeSeconds);

        entry.LastFrame = frame;
        return entry.Value;
    }

    /// <summary>只读当前进度、不推进：控件要在自己被提交之前先画底色时用（用的是上一帧的值）。没记录时返回 fallback。</summary>
    public static float Peek(uint id, float fallback = 0f)
    {
        var frame = ImGui.GetFrameCount();
        var start = (int)(Mix(id) & (Capacity - 1));
        for (var probe = 0; probe < ProbeLimit; probe++)
        {
            ref var entry = ref Entries[(start + probe) & (Capacity - 1)];
            if (entry.Used && entry.Id == id)
                return (uint)(frame - entry.LastFrame) <= 1u ? entry.Value : fallback;
        }

        return fallback;
    }

    /// <summary>记下"这个控件刚被点了一下"，之后的 <see cref="Bounce"/> 会给出回弹量。</summary>
    public static void Kick(uint id)
    {
        var now = ImGui.GetTime();
        var oldest = 0;
        for (var i = 0; i < Kicks.Length; i++)
        {
            if ((Kicks[i].Used && Kicks[i].Id == id) || !Kicks[i].Used)
            {
                oldest = i;
                break;
            }

            if (Kicks[i].At < Kicks[oldest].At)
                oldest = i;
        }

        if (!Kicks[oldest].Used)
            _activeKickCount++;
        Kicks[oldest].Used = true;
        Kicks[oldest].Id = id;
        Kicks[oldest].At = now;
        _lastKickTime = now;
    }

    /// <summary>这个控件当前的回弹量（约 [-1, 1]）；没被点过、或回弹已经结束时为 0。</summary>
    public static float Bounce(uint id, float seconds = BounceSeconds)
    {
        if (_activeKickCount <= 0)
            return 0f;

        var now = ImGui.GetTime();
        if (now - _lastKickTime >= seconds)
        {
            if (seconds >= BounceSeconds)
            {
                Array.Clear(Kicks);
                _activeKickCount = 0;
            }
            return 0f;
        }

        for (var i = 0; i < Kicks.Length; i++)
        {
            ref var kick = ref Kicks[i];
            if (!kick.Used)
                continue;
            var elapsed = (float)(now - kick.At);
            if (elapsed >= BounceSeconds && seconds <= BounceSeconds)
            {
                kick.Used = false;
                _activeKickCount--;
                continue;
            }
            if (kick.Id == id)
                return BounceAt(elapsed, seconds);
        }

        return 0f;
    }

    /// <summary>重置静态动画缓存（供测试或上下文重建时调用）。</summary>
    internal static void ResetState()
    {
        Array.Clear(Entries);
        Array.Clear(Kicks);
        _lastKickTime = double.NegativeInfinity;
        _activeKickCount = 0;
    }

    // 开放寻址：按 ID 散列到起点，往后探几格；找到自己就用，找不到就占一格已经过期（两帧没画）的。
    // 探测范围内全是活跃项时挤掉起点那格——1024 格里同时活跃的控件远不到这个数，实际不会发生。
    private static ref Entry Find(uint id, out bool fresh, out int frame)
    {
        frame = ImGui.GetFrameCount();
        var start = (int)(Mix(id) & (Capacity - 1));
        var stale = -1;
        for (var probe = 0; probe < ProbeLimit; probe++)
        {
            var index = (start + probe) & (Capacity - 1);
            ref var entry = ref Entries[index];
            if (entry.Used && entry.Id == id)
            {
                // 连续两帧没画过（或上下文重置帧号回绕）：当作重新出现。
                fresh = (uint)(frame - entry.LastFrame) > 1u;
                return ref entry;
            }

            if (stale < 0 && (!entry.Used || (uint)(frame - entry.LastFrame) > 1u))
                stale = index;
        }

        ref var slot = ref Entries[stale >= 0 ? stale : start];
        slot.Used = true;
        slot.Id = id;
        slot.Value = 0f;
        slot.Velocity = 0f;
        slot.Key = 0;
        slot.LastFrame = frame;
        fresh = true;
        return ref slot;
    }

    private static uint Mix(uint value)
    {
        value ^= value >> 16;
        value *= 0x7FEB352Du;
        value ^= value >> 15;
        value *= 0x846CA68Bu;
        value ^= value >> 16;
        return value;
    }

    private struct Entry
    {
        public bool Used;
        public uint Id;
        public float Value;
        public float Velocity;
        public int Key;
        public int LastFrame;
    }

    private struct Kicked
    {
        public bool Used;
        public uint Id;
        public double At;
    }
}
