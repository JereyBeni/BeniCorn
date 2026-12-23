namespace BeniCorn.Hle;

/// <summary>Maps guest-visible 32-bit handles to host objects without exposing host pointers.</summary>
public sealed class GuestHandleTable<T> : IDisposable where T : class
{
    private readonly object _sync = new();
    private readonly Dictionary<uint, T> _items = new();
    private uint _nextHandle = 4;

    public int Count { get { lock (_sync) return _items.Count; } }

    public uint Create(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        lock (_sync)
        {
            // Handles are never reused, so a stale guest handle cannot alias a new object.
            var handle = _nextHandle;
            _nextHandle = checked(_nextHandle + 4);
            _items.Add(handle, value);
            return handle;
        }
    }

    public bool TryGet(uint handle, out T value)
    {
        lock (_sync) return _items.TryGetValue(handle, out value!);
    }

    /// <summary>Looks up a handle and also requires the object to have the expected type.</summary>
    public bool TryGet<TExpected>(uint handle, out TExpected value) where TExpected : class, T
    {
        value = (TryGet(handle, out T item) ? item as TExpected : null)!;
        return value is not null;
    }

    /// <summary>Closes a handle, disposing the object when no other handle refers to it.</summary>
    public bool Close(uint handle)
    {
        T? item;
        lock (_sync)
        {
            if (!_items.Remove(handle, out item)) return false;
            if (_items.Values.Any(other => ReferenceEquals(other, item))) return true;
        }
        (item as IDisposable)?.Dispose();
        return true;
    }

    public IReadOnlyList<uint> SnapshotHandles()
    {
        lock (_sync) return _items.Keys.Order().ToArray();
    }

    public void Dispose()
    {
        foreach (var handle in SnapshotHandles()) Close(handle);
    }
}
