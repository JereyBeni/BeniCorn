namespace BeniCorn.Core.PE;

/// <summary>One imported symbol. Exactly one of <see cref="Name"/> or <see cref="Ordinal"/> is set.</summary>
public sealed record PeImport(string Module, string? Name, ushort? Ordinal, uint IatRva)
{
    public string Symbol => Name ?? $"#{Ordinal}";
}

public sealed record PeExport(uint Ordinal, IReadOnlyList<string> Names, uint Rva, string? Forwarder);

public sealed record PeTlsInfo(uint RawDataStartVa, uint RawDataEndVa, uint IndexVa, uint CallbacksVa, uint ZeroFill);

/// <summary>Parsers for the import, export and TLS directories.</summary>
public static class PeTables
{
    private const int MaximumModules = 1024;
    private const int MaximumSymbols = 65536;

    public static IReadOnlyList<PeImport> ReadImports(PeLayout layout)
    {
        var directory = layout.Header.Directory(PeDirectory.Import);
        var result = new List<PeImport>();
        if (!directory.IsPresent) return result;

        for (var index = 0; ; index++)
        {
            if (index >= MaximumModules) throw new BadImageFormatException("Too many import descriptors.");
            var at = checked(directory.Rva + (uint)index * 20);
            var lookup = layout.ReadUInt32(at);
            var nameRva = layout.ReadUInt32(at + 12);
            var iat = layout.ReadUInt32(at + 16);
            if (lookup == 0 && nameRva == 0 && iat == 0) return result;
            if (nameRva == 0 || iat == 0) throw new BadImageFormatException("Incomplete import descriptor.");

            var module = layout.ReadString(nameRva);
            if (lookup == 0) lookup = iat;
            for (uint i = 0; ; i++)
            {
                var thunk = layout.ReadUInt32(checked(lookup + i * 4));
                if (thunk == 0) break;
                if (result.Count >= MaximumSymbols) throw new BadImageFormatException("Too many imported symbols.");
                var slot = checked(iat + i * 4);
                _ = layout.Slice(slot, 4);
                result.Add((thunk & 0x8000_0000) != 0
                    ? new PeImport(module, null, (ushort)thunk, slot)
                    : new PeImport(module, layout.ReadString(checked(thunk + 2)), null, slot));
            }
        }
    }

    public static IReadOnlyList<PeExport> ReadExports(PeLayout layout)
    {
        var directory = layout.Header.Directory(PeDirectory.Export);
        if (!directory.IsPresent) return [];

        var ordinalBase = layout.ReadUInt32(directory.Rva + 16);
        var functionCount = layout.ReadUInt32(directory.Rva + 20);
        var nameCount = layout.ReadUInt32(directory.Rva + 24);
        var functions = layout.ReadUInt32(directory.Rva + 28);
        var names = layout.ReadUInt32(directory.Rva + 32);
        var ordinals = layout.ReadUInt32(directory.Rva + 36);
        if (functionCount > MaximumSymbols || nameCount > MaximumSymbols || ordinalBase > ushort.MaxValue)
            throw new BadImageFormatException("Export directory counts are out of range.");

        var namesByIndex = new Dictionary<uint, List<string>>();
        for (uint i = 0; i < nameCount; i++)
        {
            var index = layout.ReadUInt16(checked(ordinals + i * 2));
            if (index >= functionCount) throw new BadImageFormatException("Export name ordinal is out of range.");
            if (!namesByIndex.TryGetValue(index, out var list)) namesByIndex[index] = list = [];
            list.Add(layout.ReadString(layout.ReadUInt32(checked(names + i * 4)), 4096));
        }

        var result = new List<PeExport>();
        for (uint i = 0; i < functionCount; i++)
        {
            var rva = layout.ReadUInt32(checked(functions + i * 4));
            if (rva == 0) continue;
            string? forwarder = null;
            if (rva >= directory.Rva && rva < (ulong)directory.Rva + directory.Size)
                forwarder = layout.ReadString(rva);
            else if (rva >= layout.Header.SizeOfImage)
                throw new BadImageFormatException("Export address is outside the image.");
            result.Add(new PeExport(ordinalBase + i,
                namesByIndex.TryGetValue(i, out var list) ? list : [], rva, forwarder));
        }
        return result;
    }

    /// <summary>Reads the TLS directory. Values are virtual addresses relative to the layout's current base.</summary>
    public static PeTlsInfo? ReadTls(PeLayout layout)
    {
        var directory = layout.Header.Directory(PeDirectory.Tls);
        if (!directory.IsPresent) return null;
        if (directory.Size < 24) throw new BadImageFormatException("TLS directory is too small.");
        return new PeTlsInfo(layout.ReadUInt32(directory.Rva), layout.ReadUInt32(directory.Rva + 4),
            layout.ReadUInt32(directory.Rva + 8), layout.ReadUInt32(directory.Rva + 12),
            layout.ReadUInt32(directory.Rva + 16));
    }
}
