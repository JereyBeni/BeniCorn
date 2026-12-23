namespace BeniCorn.Cpu;

public interface IArmCpuBackend : IDisposable
{
    string Name { get; }
    bool IsInitialized { get; }

    void Initialize(ArmCpuMode mode);
    void MapMemory(uint guestAddress, uint size, ArmMemoryPermission permissions);
    void WriteMemory(uint guestAddress, ReadOnlySpan<byte> data);
    void ReadMemory(uint guestAddress, Span<byte> destination);
    void Run(uint beginAddress, uint untilAddress, ulong instructionLimit = 0);
    void Stop();
}

public enum ArmCpuMode
{
    Arm,
    Thumb
}

[Flags]
public enum ArmMemoryPermission : uint
{
    None = 0,
    Read = 1,
    Write = 2,
    Execute = 4,
    All = Read | Write | Execute
}
