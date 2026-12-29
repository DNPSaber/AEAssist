using System.Runtime.InteropServices;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 卡片内容区高度 LRU 缓存（上限 <see cref="Capacity"/> 条），按（父窗口 ID, 派生标识）索引上一帧测量高度（像素）。
/// 存放在静态表而非实例字段中，使每帧新建 <see cref="Card"/> 时仍能保持正确高度而不裁切内容，且不同窗口同名卡片互不覆盖。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only bounded LRU cache for previous-frame card heights.")]
internal static class CardHeightCache
{
    /// <summary>最多记多少张卡片的高度。</summary>
    internal const int Capacity = 128;

    private static readonly Dictionary<CacheKey, (float Height, LinkedListNode<CacheKey> Node)> Heights = new();

    // LRU 访问序（头部最新）；节点随条目保存在字典中，更新时 O(1) 移动且零分配。
    private static readonly LinkedList<CacheKey> Recency = new();

    /// <summary>取回上一次量到的高度（默认窗口域 0）；没记过返回 false。</summary>
    internal static bool TryGet(string id, out float height)
        => TryGet(0u, id, out height);

    /// <summary>取回指定父窗口下上一次量到的高度；没记过返回 false。</summary>
    internal static bool TryGet(uint windowId, string id, out float height)
    {
        if (Heights.TryGetValue(new CacheKey(windowId, id), out var entry))
        {
            height = entry.Height;
            return true;
        }
        height = 0f;
        return false;
    }

    /// <summary>记下这一次量到的高度（默认窗口域 0），并把它标成最近使用。</summary>
    internal static void Remember(string id, float height)
        => Remember(0u, id, height);

    /// <summary>记下指定父窗口下这一次量到的高度，并把它标成最近使用。</summary>
    internal static void Remember(uint windowId, string id, float height)
    {
        var key = new CacheKey(windowId, id);
        ref var entryRef = ref CollectionsMarshal.GetValueRefOrNullRef(Heights, key);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref entryRef))
        {
            entryRef.Height = height;
            var existingNode = entryRef.Node;
            if (!ReferenceEquals(Recency.First, existingNode))
            {
                Recency.Remove(existingNode);
                Recency.AddFirst(existingNode);
            }
            return;
        }

        LinkedListNode<CacheKey> node;
        if (Heights.Count >= Capacity && Recency.Last is { } oldest)
        {
            Recency.RemoveLast();
            Heights.Remove(oldest.Value);
            oldest.Value = key;
            node = oldest;
        }
        else
        {
            node = new LinkedListNode<CacheKey>(key);
        }

        Recency.AddFirst(node);
        Heights[key] = (height, node);
    }

    /// <summary>当前记了多少张卡片。</summary>
    internal static int Count => Heights.Count;

    /// <summary>清空。测试用（静态状态得在用例之间复位）。</summary>
    internal static void Clear()
    {
        Heights.Clear();
        Recency.Clear();
    }

    private readonly struct CacheKey : IEquatable<CacheKey>
    {
        public readonly uint WindowId;
        public readonly string CardId;

        public CacheKey(uint windowId, string cardId)
        {
            WindowId = windowId;
            CardId = cardId;
        }

        public bool Equals(CacheKey other)
            => WindowId == other.WindowId && string.Equals(CardId, other.CardId, StringComparison.Ordinal);

        public override bool Equals(object? obj)
            => obj is CacheKey other && Equals(other);

        public override int GetHashCode()
            => HashCode.Combine(WindowId, StringComparer.Ordinal.GetHashCode(CardId));
    }
}
