using BeniCorn.Cpu.Unicorn;

namespace BeniCorn.Cpu;

public enum CpuBackendKind { Automatic, Unicorn, Dynarmic }

public sealed record CpuBackendStatus(CpuBackendKind Kind, bool Available, string Detail);

public static class CpuBackendFactory
{
    public static IReadOnlyList<CpuBackendStatus> Probe(string? unicornPath = null)
    {
        CpuBackendStatus unicorn;
        try
        {
            using var backend = new UnicornCpuBackend(unicornPath);
            unicorn = new(CpuBackendKind.Unicorn, true, backend.Name);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException
            or BadImageFormatException or InvalidOperationException)
        {
            unicorn = new(CpuBackendKind.Unicorn, false, ex.Message);
        }
        return [unicorn, new(CpuBackendKind.Dynarmic, false, "Not implemented: needs a native C ABI bridge.")];
    }

    public static IArmCpuBackend Create(CpuBackendKind kind = CpuBackendKind.Automatic, string? unicornPath = null) =>
        kind switch
        {
            // Unicorn is the only real backend, so Automatic resolves to it or fails with its diagnostic.
            CpuBackendKind.Automatic or CpuBackendKind.Unicorn => new UnicornCpuBackend(unicornPath),
            CpuBackendKind.Dynarmic => throw new NotSupportedException("Dynarmic backend is not implemented."),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
}
