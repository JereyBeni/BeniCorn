using BeniCorn.Core.Memory;

namespace BeniCorn.Cpu;

/// <summary>Core ARM32 registers. R[0..12] are general purpose.</summary>
public sealed record ArmCpuContext(IReadOnlyList<uint> R, uint Sp, uint Lr, uint Pc, uint Cpsr)
{
    public bool IsThumb => (Cpsr & 0x20) != 0;
}

public enum ArmRegister { R0, R1, R2, R3, R4, R5, R6, R7, R8, R9, R10, R11, R12, Sp, Lr, Pc, Cpsr }

public enum CpuStopReason { ReachedEnd, InstructionLimit, Requested, MemoryFault, InvalidInstruction, Interrupt, Error }

public sealed record CpuRunResult(CpuStopReason Reason, uint Pc, uint? FaultAddress = null, string? Detail = null);

/// <summary>Handles SVC and other CPU exceptions. Return false to stop execution.</summary>
public delegate bool ArmInterruptHandler(uint interruptNumber);

public interface IArmCpuBackend : IDisposable
{
    string Name { get; }

    /// <summary>Set when the guest executes SVC or raises another exception.</summary>
    ArmInterruptHandler? InterruptHandler { get; set; }

    /// <summary>Mirrors all present and future guest memory into the CPU.</summary>
    void Attach(GuestMemory memory);

    uint ReadRegister(ArmRegister register);
    void WriteRegister(ArmRegister register, uint value);
    ArmCpuContext Snapshot();

    /// <summary>Runs from <paramref name="begin"/>; bit 0 selects Thumb state, as in BX.</summary>
    /// <param name="instructionLimit">Maximum instructions to execute; must be non-zero.</param>
    CpuRunResult Run(uint begin, uint until, ulong instructionLimit);
    void Stop();
}
