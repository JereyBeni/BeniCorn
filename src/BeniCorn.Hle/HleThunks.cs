using BeniCorn.Core.Memory;
using BeniCorn.Cpu;

namespace BeniCorn.Hle;

/// <summary>
/// Guest-callable stubs for HLE functions. Each stub is Thumb "svc #0; bx lr"; the SVC traps to the host,
/// which runs the registered handler and returns its value in R0.
/// </summary>
public sealed class HleThunks
{
    public const int ArgumentCount = 8;
    private const uint ThunkSize = 4;
    private const uint InterruptSvc = 2;

    private readonly GuestMemory _memory;
    private readonly Dictionary<uint, (string Module, string Symbol, GuestApiHandler Handler)> _thunks = new();
    private readonly Dictionary<(string, string), uint> _addresses = new();
    private uint _next;
    private uint _end;

    public HleThunks(GuestMemory memory) => _memory = memory ?? throw new ArgumentNullException(nameof(memory));

    public int Count => _thunks.Count;

    /// <returns>The Thumb-tagged guest address of the stub.</returns>
    public uint GetOrCreate(string module, string symbol, GuestApiHandler handler)
    {
        var key = (ModuleName.Normalize(module), symbol);
        if (_addresses.TryGetValue(key, out var existing)) return existing;

        if (_next == _end)
        {
            var page = _memory.Allocate(GuestMemory.PageSize, GuestMemoryPermissions.Read | GuestMemoryPermissions.Write);
            var code = new byte[GuestMemory.PageSize];
            for (var i = 0; i < code.Length; i += (int)ThunkSize)
                new byte[] { 0x00, 0xDF, 0x70, 0x47 }.CopyTo(code, i);
            _memory.Write(page, code);
            _memory.Protect(page, GuestMemory.PageSize, GuestMemoryPermissions.Read | GuestMemoryPermissions.Execute);
            (_next, _end) = (page, page + GuestMemory.PageSize);
        }

        var address = _next;
        _next += ThunkSize;
        _thunks.Add(address, (key.Item1, symbol, handler));
        _addresses.Add(key, address | 1);
        return address | 1;
    }

    /// <summary>Routes CPU SVC exceptions raised from a stub to its handler.</summary>
    public void Connect(IArmCpuBackend cpu)
    {
        ArgumentNullException.ThrowIfNull(cpu);
        cpu.InterruptHandler = number =>
        {
            // After SVC, PC points at the following instruction.
            var address = (cpu.ReadRegister(ArmRegister.Pc) & ~1u) - 2;
            if (number != InterruptSvc || !_thunks.TryGetValue(address, out var thunk)) return false;

            var sp = cpu.ReadRegister(ArmRegister.Sp);
            var returnAddress = cpu.ReadRegister(ArmRegister.Lr);
            var arguments = new LazyArguments(cpu, _memory, sp);
            var result = thunk.Handler(new GuestApiCall(thunk.Module, thunk.Symbol, arguments,
                (returnAddress & ~1u) - 4, returnAddress));
            cpu.WriteRegister(ArmRegister.R0, result);
            return true;
        };
    }

    // Arguments are read on demand so a call near the top of the stack does not fault on unused slots.
    private sealed class LazyArguments(IArmCpuBackend cpu, GuestMemory memory, uint sp) : IReadOnlyList<uint>
    {
        private readonly uint[] _registers =
        [
            cpu.ReadRegister(ArmRegister.R0), cpu.ReadRegister(ArmRegister.R1),
            cpu.ReadRegister(ArmRegister.R2), cpu.ReadRegister(ArmRegister.R3)
        ];

        public int Count => ArgumentCount;

        public uint this[int index] => index switch
        {
            < 0 or >= ArgumentCount => throw new ArgumentOutOfRangeException(nameof(index)),
            < 4 => _registers[index],
            _ => memory.ReadUInt32(checked(sp + (uint)(index - 4) * 4))
        };

        public IEnumerator<uint> GetEnumerator()
        {
            for (var i = 0; i < Count; i++) yield return this[i];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
