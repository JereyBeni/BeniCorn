namespace BeniCorn.Hle;

public sealed record GuestModule(string Name, uint BaseAddress, uint Size)
{
    public ulong EndExclusive => (ulong)BaseAddress + Size;
}

/// <summary>Tracks mapped guest modules by name and address range.</summary>
public sealed class GuestModuleTable
{
    private readonly Dictionary<string, GuestModule> _byName = new(StringComparer.Ordinal);
    private readonly SortedDictionary<uint, GuestModule> _byAddress = new();

    public IReadOnlyCollection<GuestModule> Modules => _byName.Values.ToArray();

    public void Register(string name, uint baseAddress, uint size)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (size == 0 || (ulong)baseAddress + size > 0x1_0000_0000UL)
            throw new ArgumentOutOfRangeException(nameof(size), "Invalid guest module address range.");
        var normalized = ModuleName.Normalize(name);
        if (_byName.ContainsKey(normalized)) throw new InvalidOperationException($"Module already registered: {normalized}.");
        var candidate = new GuestModule(normalized, baseAddress, size);
        foreach (var module in _byAddress.Values)
            if ((ulong)baseAddress < module.EndExclusive && candidate.EndExclusive > module.BaseAddress)
                throw new InvalidOperationException($"Guest module range overlaps {module.Name}.");
        _byName.Add(normalized, candidate);
        _byAddress.Add(baseAddress, candidate);
    }

    public bool TryGet(string name, out GuestModule module) =>
        _byName.TryGetValue(ModuleName.Normalize(name), out module!);

    public bool Unregister(string name)
    {
        var normalized = ModuleName.Normalize(name);
        if (!_byName.Remove(normalized, out var module)) return false;
        _byAddress.Remove(module.BaseAddress);
        return true;
    }

    public bool TryFindByAddress(uint address, out GuestModule module)
    {
        foreach (var candidate in _byAddress.Values)
        {
            if (address < candidate.BaseAddress || (ulong)address >= candidate.EndExclusive) continue;
            module = candidate;
            return true;
        }
        module = null!;
        return false;
    }
}
