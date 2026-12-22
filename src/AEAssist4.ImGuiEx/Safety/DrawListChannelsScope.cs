using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Safety;

/// <summary>
/// <see cref="ImDrawListPtr"/> 多通道分层绘制的值类型 <c>ref struct</c> 作用域：
/// 构造时按需调用 <c>ChannelsSplit</c>，提供通道切换，并在释放时保证异常安全与幂等防重入地调用 <c>ChannelsMerge</c>。
/// </summary>
public ref struct DrawListChannelsScope : IDisposable
{
    private readonly ImDrawListPtr _drawList;
    private readonly IChannelSink? _sink;
    private bool _active;
    private bool _disposed;

    /// <summary>无头单元测试用的内部通道回调接缝；生产路径始终为 <see langword="null"/>，零堆分配。</summary>
    internal interface IChannelSink
    {
        void ChannelsSplit(int count);
        void ChannelsSetCurrent(int channel);
        void ChannelsMerge();
    }

    /// <summary>总通道数；默认未初始化结构体为 0。</summary>
    public int ChannelCount { get; }

    /// <summary>当前活跃通道索引（0-based）。</summary>
    public int CurrentChannel { get; private set; }

    /// <summary>底层绘制列表当前是否处于已拆分、待合并状态。</summary>
    public readonly bool IsActive => _active;

    /// <summary>作用域是否已经释放。</summary>
    public readonly bool IsDisposed => _disposed;

    /// <summary>
    /// 拆分绘制列表通道并切到指定初始通道。
    /// 当 <paramref name="drawList"/> 为空指针或 <paramref name="channelCount"/> 等于 1 时，不触发原生拆分/合并，仅校验参数与通道状态。
    /// </summary>
    public DrawListChannelsScope(ImDrawListPtr drawList, int channelCount, int initialChannel = 0)
    {
        ValidateRange(channelCount, initialChannel);

        _drawList = drawList;
        _sink = null;
        ChannelCount = channelCount;
        CurrentChannel = 0;
        _active = false;
        _disposed = false;

        if (!drawList.IsNull && channelCount > 1)
        {
            drawList.ChannelsSplit(channelCount);
            _active = true;
            if (initialChannel != 0)
            {
                try
                {
                    drawList.ChannelsSetCurrent(initialChannel);
                    CurrentChannel = initialChannel;
                }
                catch
                {
                    _active = false;
                    _disposed = true;
                    drawList.ChannelsMerge();
                    throw;
                }
            }
        }
        else
        {
            CurrentChannel = initialChannel;
        }
    }

    internal DrawListChannelsScope(IChannelSink sink, int channelCount, int initialChannel = 0)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ValidateRange(channelCount, initialChannel);

        _drawList = default;
        _sink = sink;
        ChannelCount = channelCount;
        CurrentChannel = 0;
        _active = false;
        _disposed = false;

        if (channelCount > 1)
        {
            sink.ChannelsSplit(channelCount);
            _active = true;
            if (initialChannel != 0)
            {
                try
                {
                    sink.ChannelsSetCurrent(initialChannel);
                    CurrentChannel = initialChannel;
                }
                catch
                {
                    _active = false;
                    _disposed = true;
                    sink.ChannelsMerge();
                    throw;
                }
            }
        }
        else
        {
            CurrentChannel = initialChannel;
        }
    }

    /// <summary>拆分绘制列表通道并返回值类型作用域。</summary>
    public static DrawListChannelsScope Split(ImDrawListPtr drawList, int channelCount, int initialChannel = 0)
        => new(drawList, channelCount, initialChannel);

    /// <summary>切换到指定绘制通道；越界抛 <see cref="ArgumentOutOfRangeException"/>，释放后调用抛 <see cref="ObjectDisposedException"/>。</summary>
    public void SetCurrentChannel(int channel)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(DrawListChannelsScope));
        if (ChannelCount <= 0)
            throw new InvalidOperationException("DrawListChannelsScope is not initialized.");
        if ((uint)channel >= (uint)ChannelCount)
            throw new ArgumentOutOfRangeException(nameof(channel), channel, "Channel index must be within [0, ChannelCount).");
        if (channel == CurrentChannel)
            return;

        if (_active)
        {
            if (_sink is not null)
                _sink.ChannelsSetCurrent(channel);
            else
                _drawList.ChannelsSetCurrent(channel);
        }

        CurrentChannel = channel;
    }

    /// <summary>合并通道；严格幂等且防重入，在任意早退或异常路径下最多调用一次 <c>ChannelsMerge</c>。</summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        var wasActive = _active;
        _disposed = true;
        _active = false;
        if (!wasActive)
            return;

        if (_sink is not null)
            _sink.ChannelsMerge();
        else
            _drawList.ChannelsMerge();
    }

    private static void ValidateRange(int channelCount, int initialChannel)
    {
        if (channelCount < 1)
            throw new ArgumentOutOfRangeException(nameof(channelCount), channelCount, "Channel count must be at least 1.");
        if ((uint)initialChannel >= (uint)channelCount)
            throw new ArgumentOutOfRangeException(nameof(initialChannel), initialChannel, "Initial channel must be within [0, channelCount).");
    }
}
