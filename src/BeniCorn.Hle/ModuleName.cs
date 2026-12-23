namespace BeniCorn.Hle;

/// <summary>Windows-style module name normalisation shared by the registry, module table and loader.</summary>
public static class ModuleName
{
    public static string Normalize(string module)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        var name = module.Trim();
        name = name[(name.LastIndexOfAny(['/', '\\']) + 1)..];
        if (name.Length == 0) throw new ArgumentException("Module name is invalid.", nameof(module));
        if (!name.Contains('.')) name += ".dll";
        return name.ToUpperInvariant();
    }
}
