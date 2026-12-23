namespace BeniCorn.Hle;

public sealed record GuestApiCall(string Module, string Export, IReadOnlyList<uint> Arguments, uint CallerAddress, uint ReturnAddress);
public delegate uint GuestApiHandler(GuestApiCall call);

/// <summary>Registry for explicit Win32/WinRT HLE exports.</summary>
public sealed class GuestApiRegistry
{
    private readonly Dictionary<(string Module, string Export), GuestApiHandler> _byName = new();
    private readonly Dictionary<(string Module, ushort Ordinal), GuestApiHandler> _byOrdinal = new();
    public int Count => _byName.Count + _byOrdinal.Count;

    public void Register(string module, string export, GuestApiHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        ArgumentException.ThrowIfNullOrWhiteSpace(export);
        ArgumentNullException.ThrowIfNull(handler);
        if (!_byName.TryAdd((NormalizeModule(module), export), handler))
            throw new InvalidOperationException($"Duplicate HLE export: {module}!{export}.");
    }

    public void RegisterOrdinal(string module, ushort ordinal, GuestApiHandler handler)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        ArgumentNullException.ThrowIfNull(handler);
        if (!_byOrdinal.TryAdd((NormalizeModule(module), ordinal), handler))
            throw new InvalidOperationException($"Duplicate HLE ordinal: {module}!#{ordinal}.");
    }

    public bool TryResolve(string module, string export, out GuestApiHandler handler) =>
        _byName.TryGetValue((NormalizeModule(module), export), out handler!);

    public bool TryResolveOrdinal(string module, ushort ordinal, out GuestApiHandler handler) =>
        _byOrdinal.TryGetValue((NormalizeModule(module), ordinal), out handler!);

    private static string NormalizeModule(string module)
    {
        var name = Path.GetFileName(module.Trim()) ?? throw new ArgumentException("Module name is invalid.", nameof(module));
        name = name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ? name : name + ".dll";
        return name.ToUpperInvariant();
    }
}
