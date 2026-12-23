namespace BeniCorn.Core.Memory;

[Flags]
public enum GuestMemoryPermissions { None = 0, Read = 1, Write = 2, Execute = 4, All = Read | Write | Execute }

public sealed record GuestMemoryRegion(uint BaseAddress, int Size, GuestMemoryPermissions Permissions)
{
    public ulong EndExclusive => (ulong)BaseAddress + (uint)Size;
}

/// <summary>A checked, sparse 32-bit guest address space. Guest addresses are never host pointers.</summary>
public sealed class GuestMemory
{
    private readonly SortedDictionary<uint, (GuestMemoryRegion Region, byte[] Bytes)> _regions = new();
    public IReadOnlyCollection<GuestMemoryRegion> Regions => _regions.Values.Select(x => x.Region).ToArray();

    public void Map(uint address, int size, GuestMemoryPermissions permissions)
    {
        if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (permissions == GuestMemoryPermissions.None || (permissions & ~GuestMemoryPermissions.All) != 0)
            throw new ArgumentOutOfRangeException(nameof(permissions));
        var end = (ulong)address + (uint)size;
        if (end > 0x1_0000_0000UL) throw new ArgumentOutOfRangeException(nameof(size), "Region exceeds the 32-bit guest address space.");
        foreach (var item in _regions.Values)
            if ((ulong)address < item.Region.EndExclusive && end > item.Region.BaseAddress)
                throw new InvalidOperationException($"Guest memory overlap at 0x{address:X8}.");
        _regions.Add(address, (new GuestMemoryRegion(address, size, permissions), new byte[size]));
    }

    public void Read(uint address, Span<byte> destination)
    {
        var region = Find(address, destination.Length, GuestMemoryPermissions.Read);
        region.Bytes.AsSpan(checked((int)(address - region.Region.BaseAddress)), destination.Length).CopyTo(destination);
    }

    public byte[] Read(uint address, int length)
    {
        if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
        var result = new byte[length];
        Read(address, result);
        return result;
    }

    public void Write(uint address, ReadOnlySpan<byte> source)
    {
        var region = Find(address, source.Length, GuestMemoryPermissions.Write);
        source.CopyTo(region.Bytes.AsSpan(checked((int)(address - region.Region.BaseAddress)), source.Length));
    }

    public bool IsMapped(uint address, int length = 1) => TryFind(address, length, GuestMemoryPermissions.None, out _);

    private (GuestMemoryRegion Region, byte[] Bytes) Find(uint address, int length, GuestMemoryPermissions permission)
    {
        if (!TryFind(address, length, permission, out var region))
            throw new AccessViolationException($"Invalid guest memory access at 0x{address:X8} (length {length}, permission {permission}).");
        return region;
    }

    private bool TryFind(uint address, int length, GuestMemoryPermissions permission, out (GuestMemoryRegion Region, byte[] Bytes) region)
    {
        region = (null!, Array.Empty<byte>());
        if (length < 0) return false;
        var end = (ulong)address + (uint)length;
        if (end > 0x1_0000_0000UL) return false;
        foreach (var candidate in _regions.Values)
        {
            if (address < candidate.Region.BaseAddress || end > candidate.Region.EndExclusive) continue;
            if (permission != GuestMemoryPermissions.None && (candidate.Region.Permissions & permission) != permission) return false;
            region = candidate;
            return true;
        }
        return false;
    }
}
