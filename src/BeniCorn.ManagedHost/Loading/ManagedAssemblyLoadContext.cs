using System.Reflection;
using System.Runtime.Loader;

namespace BeniCorn.ManagedHost.Loading;

/// <summary>Isolated, unloadable loader for managed assemblies from a package directory.</summary>
public sealed class ManagedAssemblyLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public ManagedAssemblyLoadContext(string mainAssemblyPath)
        : base($"BeniCorn:{Path.GetFileNameWithoutExtension(mainAssemblyPath)}:{Guid.NewGuid():N}", isCollectible: true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mainAssemblyPath);
        var fullPath = Path.GetFullPath(mainAssemblyPath);
        if (!File.Exists(fullPath)) throw new FileNotFoundException("Managed entry assembly was not found.", fullPath);
        _resolver = new AssemblyDependencyResolver(fullPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? IntPtr.Zero : LoadUnmanagedDllFromPath(path);
    }
}
