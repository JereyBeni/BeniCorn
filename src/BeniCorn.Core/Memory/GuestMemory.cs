namespace BeniCorn.Core.Memory;

[Flags]
public enum GuestMemoryPermissions { None = 0, Read = 1, Write = 2, Execute = 4, All = Read | Write | Execute }

/// <summary>A run of pages with the same state inside one reservation.</summary>
public sealed record GuestMemoryRegion(uint BaseAddress, uint Size, bool Committed, GuestMemoryPermissions Permissions)
{
    public ulong EndExclusive => (ulong)BaseAddress + Size;
}

/// <summary>Committed, pinned backing storage that a CPU backend may map directly.</summary>
public sealed record GuestMemoryBlock(uint BaseAddress, byte[] Backing);

/// <summary>A checked, sparse, page-granular 32-bit guest address space. Guest addresses are never host pointers.</summary>
public sealed class GuestMemory
{
    public const uint PageSize = 0x1000;
    public const uint AllocationGranularity = 0x10000;
    private const ulong AddressSpaceSize = 0x1_0000_0000UL;

    private sealed class Page(byte[] backing, int offset)
    {
        public byte[] Backing { get; } = backing;
        public int Offset { get; } = offset;
        public GuestMemoryPermissions Permissions { get; set; }
    }

    private sealed record Reservation(uint Base, uint Size)
    {
        public List<GuestMemoryBlock> Blocks { get; } = [];
    }

    private readonly object _sync = new();
    private readonly SortedList<uint, Reservation> _reservations = new();
    private readonly Dictionary<uint, Page> _pages = new();
    private readonly ulong _commitLimit;

    public GuestMemory(ulong commitLimitBytes = 1UL << 30) => _commitLimit = commitLimitBytes;

    public ulong CommittedBytes { get; private set; }

    public event Action<GuestMemoryBlock, GuestMemoryPermissions>? Committed;
    public event Action<uint, uint, GuestMemoryPermissions>? Protected;
    public event Action<GuestMemoryBlock>? Released;

    public static uint PageAlignUp(uint size)
    {
        var aligned = ((ulong)size + PageSize - 1) & ~(ulong)(PageSize - 1);
        if (aligned > uint.MaxValue) throw new ArgumentOutOfRangeException(nameof(size));
        return (uint)aligned;
    }

    public void Reserve(uint address, uint size)
    {
        lock (_sync)
        {
            size = ValidateNewRange(address, size);
            if (!IsFree(address, size))
                throw new InvalidOperationException($"Guest memory overlap at 0x{address:X8}.");
            _reservations.Add(address, new Reservation(address, size));
        }
    }

    public void Commit(uint address, uint size, GuestMemoryPermissions permissions)
    {
        ValidatePermissions(permissions);
        lock (_sync)
        {
            size = ValidateNewRange(address, size);
            var reservation = FindReservation(address, size)
                ?? throw new InvalidOperationException($"Range at 0x{address:X8} is not reserved.");
            for (ulong a = address; a < (ulong)address + size; a += PageSize)
                if (_pages.ContainsKey((uint)a))
                    throw new InvalidOperationException($"Page 0x{a:X8} is already committed.");
            if (size > int.MaxValue || CommittedBytes + size > _commitLimit)
                throw new InvalidOperationException("Guest commit limit exceeded.");

            var block = new GuestMemoryBlock(address, GC.AllocateArray<byte>((int)size, pinned: true));
            for (uint offset = 0; offset < size; offset += PageSize)
                _pages.Add(address + offset, new Page(block.Backing, (int)offset) { Permissions = permissions });
            reservation.Blocks.Add(block);
            CommittedBytes += size;
            Committed?.Invoke(block, permissions);
        }
    }

    /// <summary>Reserves and commits a range in one step.</summary>
    public void Map(uint address, uint size, GuestMemoryPermissions permissions)
    {
        ValidatePermissions(permissions);
        lock (_sync)
        {
            Reserve(address, size);
            try { Commit(address, PageAlignUp(size), permissions); }
            catch { _reservations.Remove(address); throw; }
        }
    }

    /// <summary>Returns the lowest free allocation-granular address at or above <paramref name="minimum"/>.</summary>
    public uint FindFree(uint size, uint minimum = AllocationGranularity)
    {
        if (size == 0) throw new ArgumentOutOfRangeException(nameof(size));
        lock (_sync)
        {
            var candidate = AlignGranularity(Math.Max(minimum, AllocationGranularity));
            foreach (var r in _reservations.Values)
            {
                if ((ulong)r.Base + r.Size <= candidate) continue;
                if (candidate + PageAlignUp(size) <= r.Base) break;
                candidate = AlignGranularity((ulong)r.Base + r.Size);
            }
            if (candidate + PageAlignUp(size) > AddressSpaceSize)
                throw new InvalidOperationException("Guest address space is exhausted.");
            return (uint)candidate;
        }
    }

    public uint Allocate(uint size, GuestMemoryPermissions permissions)
    {
        lock (_sync)
        {
            var address = FindFree(size);
            Map(address, size, permissions);
            return address;
        }
    }

    public bool IsFree(uint address, uint size)
    {
        lock (_sync)
        {
            var end = (ulong)address + size;
            return end <= AddressSpaceSize
                && !_reservations.Values.Any(r => address < (ulong)r.Base + r.Size && end > r.Base);
        }
    }

    /// <summary>Changes permissions of committed pages. <see cref="GuestMemoryPermissions.None"/> makes a guard range.</summary>
    public void Protect(uint address, uint size, GuestMemoryPermissions permissions)
    {
        if ((permissions & ~GuestMemoryPermissions.All) != 0) throw new ArgumentOutOfRangeException(nameof(permissions));
        lock (_sync)
        {
            size = ValidateNewRange(address, size);
            for (ulong a = address; a < (ulong)address + size; a += PageSize)
                if (!_pages.ContainsKey((uint)a))
                    throw new InvalidOperationException($"Page 0x{a:X8} is not committed.");
            for (uint offset = 0; offset < size; offset += PageSize)
                _pages[address + offset].Permissions = permissions;
            Protected?.Invoke(address, size, permissions);
        }
    }

    public void Release(uint baseAddress)
    {
        lock (_sync)
        {
            if (!_reservations.TryGetValue(baseAddress, out var reservation))
                throw new InvalidOperationException($"No reservation starts at 0x{baseAddress:X8}.");
            foreach (var block in reservation.Blocks)
            {
                for (uint offset = 0; offset < block.Backing.Length; offset += PageSize)
                    _pages.Remove(block.BaseAddress + offset);
                CommittedBytes -= (ulong)block.Backing.Length;
                Released?.Invoke(block);
            }
            _reservations.Remove(baseAddress);
        }
    }

    public void Read(uint address, Span<byte> destination)
    {
        lock (_sync)
        {
            Require(address, destination.Length, GuestMemoryPermissions.Read);
            for (var done = 0; done < destination.Length;)
            {
                var span = PageSpan((uint)(address + (uint)done), destination.Length - done);
                span.CopyTo(destination[done..]);
                done += span.Length;
            }
        }
    }

    public byte[] Read(uint address, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        Require(address, length, GuestMemoryPermissions.Read);
        var result = new byte[length];
        Read(address, result);
        return result;
    }

    /// <summary>Writes the whole buffer or nothing.</summary>
    public void Write(uint address, ReadOnlySpan<byte> source)
    {
        lock (_sync)
        {
            Require(address, source.Length, GuestMemoryPermissions.Write);
            for (var done = 0; done < source.Length;)
            {
                var span = PageSpan((uint)(address + (uint)done), source.Length - done);
                source.Slice(done, span.Length).CopyTo(span);
                done += span.Length;
            }
        }
    }

    public uint ReadUInt32(uint address)
    {
        Span<byte> bytes = stackalloc byte[4];
        Read(address, bytes);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes);
    }

    public void WriteUInt32(uint address, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        Write(address, bytes);
    }

    public bool IsMapped(uint address, int length = 1)
    {
        lock (_sync) return Check(address, length, GuestMemoryPermissions.None);
    }

    public IReadOnlyList<GuestMemoryRegion> Regions
    {
        get
        {
            lock (_sync)
            {
                var result = new List<GuestMemoryRegion>();
                foreach (var r in _reservations.Values)
                {
                    for (ulong a = r.Base; a < (ulong)r.Base + r.Size; a += PageSize)
                    {
                        var committed = _pages.TryGetValue((uint)a, out var page);
                        var permissions = page?.Permissions ?? GuestMemoryPermissions.None;
                        if (result.Count > 0 && result[^1] is var last && last.BaseAddress >= r.Base
                            && last.EndExclusive == a && last.Committed == committed && last.Permissions == permissions)
                            result[^1] = last with { Size = last.Size + PageSize };
                        else
                            result.Add(new GuestMemoryRegion((uint)a, PageSize, committed, permissions));
                    }
                }
                return result;
            }
        }
    }

    /// <summary>Visits every committed block, for backends attaching after allocations were made.</summary>
    public void ForEachBlock(Action<GuestMemoryBlock> visit)
    {
        lock (_sync)
            foreach (var block in _reservations.Values.SelectMany(r => r.Blocks))
                visit(block);
    }

    private Span<byte> PageSpan(uint address, int remaining)
    {
        var inPage = (int)(address % PageSize);
        var page = _pages[address - (uint)inPage];
        return page.Backing.AsSpan(page.Offset + inPage, Math.Min(remaining, (int)PageSize - inPage));
    }

    private bool Check(uint address, int length, GuestMemoryPermissions permission)
    {
        if (length < 0) return false;
        var end = (ulong)address + (uint)length;
        if (end > AddressSpaceSize) return false;
        for (ulong a = address & ~(PageSize - 1); a < Math.Max(end, (ulong)address + 1); a += PageSize)
            if (a >= AddressSpaceSize || !_pages.TryGetValue((uint)a, out var page) || (page.Permissions & permission) != permission)
                return false;
        return true;
    }

    private void Require(uint address, int length, GuestMemoryPermissions permission)
    {
        lock (_sync)
            if (!Check(address, length, permission))
                throw new AccessViolationException(
                    $"Invalid guest memory access at 0x{address:X8} (length {length}, permission {permission}).");
    }

    private Reservation? FindReservation(uint address, uint size) =>
        _reservations.Values.FirstOrDefault(r => address >= r.Base && (ulong)address + size <= (ulong)r.Base + r.Size);

    private static ulong AlignGranularity(ulong value) =>
        (value + AllocationGranularity - 1) & ~(ulong)(AllocationGranularity - 1);

    private static uint ValidateNewRange(uint address, uint size)
    {
        if (size == 0) throw new ArgumentOutOfRangeException(nameof(size));
        if (address % PageSize != 0) throw new ArgumentException("Guest address must be page aligned.", nameof(address));
        size = PageAlignUp(size);
        if ((ulong)address + size > AddressSpaceSize)
            throw new ArgumentOutOfRangeException(nameof(size), "Region exceeds the 32-bit guest address space.");
        return size;
    }

    private static void ValidatePermissions(GuestMemoryPermissions permissions)
    {
        if ((permissions & ~GuestMemoryPermissions.All) != 0) throw new ArgumentOutOfRangeException(nameof(permissions));
    }
}
