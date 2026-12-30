using System;
using System.Collections.Generic;
using System.Linq;

namespace Whisperglass.Utils;

internal sealed class LruCache<TKey, TValue>(int capacity) where TKey : notnull where TValue : class
{
    private readonly Dictionary<TKey, (TValue Value, LinkedListNode<TKey> Node)> data = new();
    private readonly LinkedList<TKey> lru = new();
    internal int Count => data.Count;
    internal IEnumerable<TValue> Values => data.Values.Select(v => v.Value);
    internal TValue? this[TKey key] => data.TryGetValue(key,out var item) ? item.Value : null;

    internal void Resize(int size)
    {
        capacity = Math.Max(1, size);
        while (data.Count > capacity)
        {
            data.Remove(lru.First!.Value);
            lru.RemoveFirst();
        }
    }

    internal TValue? Touch(TKey key)
    {
        if (!data.TryGetValue(key, out var item)) return null;
        if (item.Node != lru.Last)
        {
            lru.Remove(item.Node);
            lru.AddLast(item.Node);
        }
        return item.Value;
    }

    internal TValue GetOrLoad(TKey key, Func<TKey,TValue> load)
    {
        if (Touch(key) is { } existing) return existing;
        var value = load(key);
        data.Add(key, (value, lru.AddLast(key)));
        if (data.Count > capacity) Resize(capacity);
        return value;
    }

    internal void Clear() { data.Clear(); lru.Clear(); }
}
