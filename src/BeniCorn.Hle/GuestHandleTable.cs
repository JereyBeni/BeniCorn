namespace BeniCorn.Hle;

/// <summary>Maps guest-visible 32-bit handles to host objects without exposing host pointers.</summary>
public sealed class GuestHandleTable<T> where T : class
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
            while (_nextHandle == 0 || _items.ContainsKey(_nextHandle))
                _nextHandle = checked(_nextHandle + 4);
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

    public bool Close(uint handle)
    {
        lock (_sync) return _items.Remove(handle);
    }

    public IReadOnlyList<uint> SnapshotHandles()
    {
        lock (_sync) return _items.Keys.Order().ToArray();
    }
}
