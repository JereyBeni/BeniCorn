using System.Buffers.Binary;
using BeniCorn.Core.Memory;
using BeniCorn.Core.PE;

namespace BeniCorn.Hle;

public sealed record LoadedModule(
    string Name,
    uint BaseAddress,
    uint Size,
    uint EntryPoint,
    int RelocationsApplied,
    IReadOnlyList<PeImport> Imports,
    IReadOnlyList<PeExport> Exports,
    PeTlsInfo? Tls);

public sealed class UnresolvedImportsException(string module, IReadOnlyList<string> symbols)
    : InvalidOperationException($"{module} has {symbols.Count} unresolved import(s): {string.Join(", ", symbols.Take(20))}"
        + (symbols.Count > 20 ? ", ..." : "."))
{
    public IReadOnlyList<string> Symbols { get; } = symbols;
}

/// <summary>
/// Loads ARMNT PE32 modules: maps, relocates, binds imports against already loaded guest modules or HLE,
/// and applies section protections. TLS is reported but not initialised, and DllMain is not called.
/// </summary>
public sealed class GuestModuleLoader
{
    private const int MaximumForwarderDepth = 8;
    private readonly GuestMemory _memory;
    private readonly GuestApiRegistry _registry;
    private readonly HleThunks _thunks;
    private readonly Dictionary<string, LoadedModule> _loaded = new(StringComparer.Ordinal);

    public GuestModuleLoader(GuestMemory memory, GuestApiRegistry registry, HleThunks thunks, GuestModuleTable? modules = null)
    {
        _memory = memory ?? throw new ArgumentNullException(nameof(memory));
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _thunks = thunks ?? throw new ArgumentNullException(nameof(thunks));
        Modules = modules ?? new GuestModuleTable();
    }

    public GuestModuleTable Modules { get; }

    public LoadedModule Load(string name, ReadOnlySpan<byte> file, uint? requestedBase = null)
    {
        var moduleName = ModuleName.Normalize(name);
        if (_loaded.ContainsKey(moduleName)) throw new InvalidOperationException($"Module already loaded: {moduleName}.");

        var layout = PeLayout.Create(file);
        var header = layout.Header;
        if (header.SectionAlignment < GuestMemory.PageSize)
            throw new NotSupportedException("Images with section alignment below 4 KiB are not supported.");
        if (header.Directory(PeDirectory.Clr).IsPresent)
            throw new NotSupportedException($"{moduleName} is a managed (CLI) assembly, not a native ARM module.");
        if (header.Directory(PeDirectory.DelayImport).IsPresent)
            throw new NotSupportedException($"{moduleName} uses delay-load imports, which are not supported yet.");

        var size = GuestMemory.PageAlignUp(header.SizeOfImage);
        var imageBase = requestedBase
            ?? (header.ImageBase >= GuestMemory.AllocationGranularity && _memory.IsFree(header.ImageBase, size)
                ? header.ImageBase
                : _memory.FindFree(size, 0x1000_0000));
        if (imageBase % GuestMemory.AllocationGranularity != 0)
            throw new ArgumentException("Module base must be 64 KiB aligned.", nameof(requestedBase));

        var relocations = PeRelocator.Apply(layout, imageBase);
        var imports = PeTables.ReadImports(layout);
        var exports = PeTables.ReadExports(layout);
        var tls = PeTables.ReadTls(layout);
        var bindings = Bind(moduleName, imports);
        foreach (var (rva, address) in bindings)
            BinaryPrimitives.WriteUInt32LittleEndian(layout.Slice(rva, 4), address);

        _memory.Map(imageBase, size, GuestMemoryPermissions.Read | GuestMemoryPermissions.Write);
        try
        {
            _memory.Write(imageBase, layout.Bytes);
            ProtectSections(header, imageBase, size);
            Modules.Register(moduleName, imageBase, size);
        }
        catch
        {
            _memory.Release(imageBase);
            throw;
        }

        var entry = header.EntryPointRva == 0 ? 0 : checked(imageBase + header.EntryPointRva) | 1;
        var module = new LoadedModule(moduleName, imageBase, size, entry, relocations, imports, exports, tls);
        _loaded.Add(moduleName, module);
        return module;
    }

    public void Unload(string name)
    {
        var moduleName = ModuleName.Normalize(name);
        if (!_loaded.Remove(moduleName, out var module)) throw new InvalidOperationException($"Module not loaded: {moduleName}.");
        Modules.Unregister(moduleName);
        _memory.Release(module.BaseAddress);
    }

    /// <summary>Resolves an export to a guest address, following forwarders into modules or HLE.</summary>
    public bool TryGetProcAddress(string module, string? name, ushort? ordinal, out uint address) =>
        TryResolve(ModuleName.Normalize(module), name, ordinal, 0, out address);

    private List<(uint Rva, uint Address)> Bind(string moduleName, IReadOnlyList<PeImport> imports)
    {
        // Check every import before creating anything, so the diagnostic lists all missing symbols.
        var missing = imports.Where(i => !CanResolve(ModuleName.Normalize(i.Module), i.Name, i.Ordinal, 0))
            .Select(i => $"{i.Module}!{i.Symbol}").Distinct().ToArray();
        if (missing.Length > 0) throw new UnresolvedImportsException(moduleName, missing);

        return imports.Select(i =>
        {
            TryResolve(ModuleName.Normalize(i.Module), i.Name, i.Ordinal, 0, out var address);
            return (i.IatRva, address);
        }).ToList();
    }

    private bool CanResolve(string module, string? name, ushort? ordinal, int depth)
    {
        if (depth > MaximumForwarderDepth) return false;
        if (_loaded.TryGetValue(module, out var loaded))
        {
            var export = FindExport(loaded, name, ordinal);
            if (export is null) return false;
            return export.Forwarder is null
                || (TryParseForwarder(export.Forwarder, out var m, out var n, out var o) && CanResolve(m, n, o, depth + 1));
        }
        return name is not null ? _registry.TryResolve(module, name, out _) : _registry.TryResolveOrdinal(module, ordinal!.Value, out _);
    }

    private bool TryResolve(string module, string? name, ushort? ordinal, int depth, out uint address)
    {
        address = 0;
        if (!CanResolve(module, name, ordinal, depth)) return false;
        if (_loaded.TryGetValue(module, out var loaded))
        {
            var export = FindExport(loaded, name, ordinal)!;
            if (export.Forwarder is null)
            {
                address = loaded.BaseAddress + export.Rva;
                return true;
            }
            TryParseForwarder(export.Forwarder, out var m, out var n, out var o);
            return TryResolve(m, n, o, depth + 1, out address);
        }

        GuestApiHandler handler;
        if (name is not null) _registry.TryResolve(module, name, out handler);
        else _registry.TryResolveOrdinal(module, ordinal!.Value, out handler);
        address = _thunks.GetOrCreate(module, name ?? $"#{ordinal}", handler);
        return true;
    }

    private static PeExport? FindExport(LoadedModule module, string? name, ushort? ordinal) =>
        module.Exports.FirstOrDefault(e => name is not null ? e.Names.Contains(name, StringComparer.Ordinal) : e.Ordinal == ordinal);

    private static bool TryParseForwarder(string forwarder, out string module, out string? name, out ushort? ordinal)
    {
        module = "";
        name = null;
        ordinal = null;
        var dot = forwarder.LastIndexOf('.');
        if (dot <= 0 || dot == forwarder.Length - 1) return false;
        module = ModuleName.Normalize(forwarder[..dot] + ".dll");
        var symbol = forwarder[(dot + 1)..];
        if (symbol[0] != '#') name = symbol;
        else if (ushort.TryParse(symbol.AsSpan(1), out var value)) ordinal = value;
        else return false;
        return true;
    }

    private void ProtectSections(PeImage header, uint imageBase, uint size)
    {
        // Headers and alignment gaps stay read-only.
        _memory.Protect(imageBase, size, GuestMemoryPermissions.Read);
        foreach (var section in header.Sections.Where(s => s.MemorySize != 0))
        {
            var permissions = GuestMemoryPermissions.None;
            if ((section.Characteristics & PeSection.MemRead) != 0) permissions |= GuestMemoryPermissions.Read;
            if ((section.Characteristics & PeSection.MemWrite) != 0) permissions |= GuestMemoryPermissions.Write;
            if ((section.Characteristics & PeSection.MemExecute) != 0) permissions |= GuestMemoryPermissions.Execute;
            _memory.Protect(imageBase + section.VirtualAddress, section.MemorySize, permissions);
        }
    }
}
