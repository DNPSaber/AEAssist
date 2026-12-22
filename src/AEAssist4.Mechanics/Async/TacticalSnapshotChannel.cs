namespace AEAssist4.Mechanics;

/// <summary>无锁 SPSC 三缓冲通道（零 lock、零 Concurrent*、稳态 0 B 堆分配）。</summary>
public sealed class TripleBufferChannel<T> where T : class
{
    private const int IndexMask = 0x3;
    private const int DirtyBit = 0x4;

    private readonly T[] _slots;
    private int _writeIndex;
    private int _readIndex;
    private int _sharedIndexAndDirty;
    private bool _hasReadSnapshot;
    private long _publishCount;
    private long _overwriteCount;
    private long _consumeCount;

    /// <summary>使用工厂委托预分配 3 个槽位。</summary>
    public TripleBufferChannel(Func<T> slotFactory)
    {
        ArgumentNullException.ThrowIfNull(slotFactory);
        _slots = [slotFactory(), slotFactory(), slotFactory()];
        _writeIndex = 0; _readIndex = 1; _sharedIndexAndDirty = 2;
    }

    /// <summary>是否存在尚未消费的新快照。</summary>
    public bool HasPendingUpdate => (Volatile.Read(ref _sharedIndexAndDirty) & DirtyBit) != 0;
    /// <summary>累计发布次数。</summary>
    public long PublishCount => Volatile.Read(ref _publishCount);
    /// <summary>累计覆盖背压次数。</summary>
    public long OverwriteCount => Volatile.Read(ref _overwriteCount);
    /// <summary>累计消费次数。</summary>
    public long ConsumeCount => Volatile.Read(ref _consumeCount);

    /// <summary>获取独占私有写槽。</summary>
    public T AcquireWriteSlot() => _slots[_writeIndex];

    /// <summary>原子发布写槽。</summary>
    public bool PublishWriteSlot()
    {
        var previous = Interlocked.Exchange(ref _sharedIndexAndDirty, _writeIndex | DirtyBit);
        _writeIndex = previous & IndexMask;
        Interlocked.Increment(ref _publishCount);
        var overwritten = (previous & DirtyBit) != 0;
        if (overwritten) Interlocked.Increment(ref _overwriteCount);
        return overwritten;
    }

    /// <summary>尝试原子换入最新已发布快照槽。</summary>
    public bool TryConsumeLatest(out T slot)
    {
        if ((Volatile.Read(ref _sharedIndexAndDirty) & DirtyBit) == 0)
        {
            slot = _hasReadSnapshot ? _slots[_readIndex] : null!;
            return false;
        }
        var acquired = Interlocked.Exchange(ref _sharedIndexAndDirty, _readIndex);
        _readIndex = acquired & IndexMask;
        _hasReadSnapshot = true;
        Interlocked.Increment(ref _consumeCount);
        slot = _slots[_readIndex];
        return true;
    }

    /// <summary>获取最近一次已消费槽。</summary>
    public bool TryGetCurrentReadSlot(out T slot)
    {
        if (!_hasReadSnapshot) { slot = null!; return false; }
        slot = _slots[_readIndex];
        return true;
    }
}
