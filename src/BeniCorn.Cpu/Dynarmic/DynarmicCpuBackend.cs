namespace BeniCorn.Cpu.Dynarmic;

/// <summary>
/// Dynarmic adapter placeholder. A separate, versioned C-ABI shim is required;
/// BeniCorn does not guess a C++ ABI or bind directly to unstable C++ symbols.
/// </summary>
public sealed class DynarmicCpuBackend : IArmCpuBackend
{
    public string Name => "Dynarmic (not configured)";
    public bool IsInitialized => false;

    public void Initialize(ArmCpuMode mode) =>
        throw new NotSupportedException("Build and configure the BeniCorn Dynarmic C-ABI bridge first.");
    public void MapMemory(uint guestAddress, uint size, ArmMemoryPermission permissions) => Throw();
    public void WriteMemory(uint guestAddress, ReadOnlySpan<byte> data) => Throw();
    public void ReadMemory(uint guestAddress, Span<byte> destination) => Throw();
    public void Run(uint beginAddress, uint untilAddress, ulong instructionLimit = 0) => Throw();
    public void Stop() => Throw();
    public void Dispose() { }

    private static void Throw() =>
        throw new NotSupportedException("Dynarmic backend is not implemented yet.");
}
