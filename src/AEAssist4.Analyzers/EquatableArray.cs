using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace AEAssist4.Analyzers;

/// <summary>
/// 为 <see cref="ImmutableArray{T}"/> 提供按元素顺序的值相等比较包装，避免增量源生成器因数组引用不等而缓存失效。
/// </summary>
internal readonly struct EquatableArray<T> : IEquatable<EquatableArray<T>>, IEnumerable<T>
    where T : IEquatable<T>
{
    public static readonly EquatableArray<T> Empty = new(ImmutableArray<T>.Empty);

    private readonly ImmutableArray<T> _array;

    public EquatableArray(ImmutableArray<T> array)
        => _array = array.IsDefault ? ImmutableArray<T>.Empty : array;

    public bool IsEmpty => _array.IsDefaultOrEmpty;

    public int Length => _array.IsDefault ? 0 : _array.Length;

    public ImmutableArray<T> AsImmutableArray()
        => _array.IsDefault ? ImmutableArray<T>.Empty : _array;

    public bool Equals(EquatableArray<T> other)
    {
        var left = AsImmutableArray();
        var right = other.AsImmutableArray();
        if (left.Length != right.Length)
            return false;

        for (var i = 0; i < left.Length; i++)
        {
            if (!EqualityComparer<T>.Default.Equals(left[i], right[i]))
                return false;
        }

        return true;
    }

    public override bool Equals(object? obj)
        => obj is EquatableArray<T> other && Equals(other);

    public override int GetHashCode()
    {
        var arr = AsImmutableArray();
        unchecked
        {
            var hash = 17;
            for (var i = 0; i < arr.Length; i++)
                hash = (hash * 31) + (arr[i] is null ? 0 : EqualityComparer<T>.Default.GetHashCode(arr[i]));
            return hash;
        }
    }

    public static bool operator ==(EquatableArray<T> left, EquatableArray<T> right)
        => left.Equals(right);

    public static bool operator !=(EquatableArray<T> left, EquatableArray<T> right)
        => !left.Equals(right);

    public ImmutableArray<T>.Enumerator GetEnumerator() => AsImmutableArray().GetEnumerator();

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => ((IEnumerable<T>)AsImmutableArray()).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable)AsImmutableArray()).GetEnumerator();
}
