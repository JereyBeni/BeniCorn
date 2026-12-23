using System.Runtime.InteropServices;
using BeniCorn.Core.Memory;

namespace BeniCorn.Cpu.Unicorn;

/// <summary>ARM32 execution through the Unicorn 2.x C API. Guest pages are shared with <see cref="GuestMemory"/>.</summary>
public sealed class UnicornCpuBackend : IArmCpuBackend
{
    public const string PathVariable = "BENICORN_UNICORN";
    private const int ArchArm = 1;
    private const int ModeArm = 0;
    private const int RegCpsr = 3, RegFpexc = 4, RegLr = 10, RegPc = 11, RegSp = 12, RegR0 = 66, RegCp15C1C02 = 111;
    private const int HookInterrupt = 1;
    private const int HookUnmapped = 16 | 32 | 64;
    private const int HookProtected = 128 | 256 | 512;
    private const int ErrInsnInvalid = 10;

    private IntPtr _library;
    private IntPtr _engine;
    private GuestMemory? _memory;
    private readonly Api _api;
    private readonly InterruptHook _interruptHook;
    private readonly MemoryHook _memoryHook;
    private uint? _fault;
    private string? _faultDetail;
    private Exception? _handlerError;
    private bool _stopRequested;
    private bool _interruptStop;
    private bool _running;

    public UnicornCpuBackend(string? libraryPath = null)
    {
        var path = libraryPath ?? Environment.GetEnvironmentVariable(PathVariable)
            ?? (OperatingSystem.IsWindows() ? "unicorn.dll" : "libunicorn.so.2");
        if (!NativeLibrary.TryLoad(path, out _library))
            throw new DllNotFoundException(
                $"Could not load '{path}'. Install a 64-bit Unicorn 2.x library or set {PathVariable} to its full path.");
        try
        {
            _api = new Api(_library);
            _ = _api.Version(out var major, out _);
            if (major != 2) throw new InvalidOperationException($"Unicorn 2.x is required, found major version {major}.");
            Name = "Unicorn Engine 2";
            Check(_api.Open(ArchArm, ModeArm, out _engine), "uc_open");

            _interruptHook = OnInterrupt;
            _memoryHook = OnInvalidMemory;
            // begin > end asks Unicorn to apply the hook to the whole address space.
            Check(_api.HookAdd(_engine, out _, HookInterrupt,
                Marshal.GetFunctionPointerForDelegate(_interruptHook), IntPtr.Zero, 1, 0), "uc_hook_add");
            Check(_api.HookAdd(_engine, out _, HookUnmapped | HookProtected,
                Marshal.GetFunctionPointerForDelegate(_memoryHook), IntPtr.Zero, 1, 0), "uc_hook_add");

            // Allow VFP/NEON: full CP10/CP11 access, then FPEXC.EN.
            WriteRaw(RegCp15C1C02, ReadRaw(RegCp15C1C02) | (0xFu << 20));
            WriteRaw(RegFpexc, 0x4000_0000);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string Name { get; } = "Unicorn Engine";
    public ArmInterruptHandler? InterruptHandler { get; set; }

    public void Attach(GuestMemory memory)
    {
        ArgumentNullException.ThrowIfNull(memory);
        EnsureOpen();
        if (_memory is not null) throw new InvalidOperationException("Guest memory is already attached.");
        _memory = memory;
        memory.ForEachBlock(block =>
        {
            Map(block, GuestMemoryPermissions.None);
            foreach (var region in memory.Regions.Where(r => r.Committed && r.BaseAddress >= block.BaseAddress
                && r.EndExclusive <= (ulong)block.BaseAddress + (ulong)block.Backing.Length))
                Protect(region.BaseAddress, region.Size, region.Permissions);
        });
        memory.Committed += Map;
        memory.Protected += Protect;
        memory.Released += Unmap;
    }

    public uint ReadRegister(ArmRegister register) => ReadRaw(Native(register));
    public void WriteRegister(ArmRegister register, uint value) => WriteRaw(Native(register), value);

    public ArmCpuContext Snapshot() => new(
        Enumerable.Range(0, 13).Select(i => ReadRaw(Native((ArmRegister)i))).ToArray(),
        ReadRaw(RegSp), ReadRaw(RegLr), ReadRaw(RegPc), ReadRaw(RegCpsr));

    public CpuRunResult Run(uint begin, uint until, ulong instructionLimit)
    {
        EnsureOpen();
        ArgumentOutOfRangeException.ThrowIfZero(instructionLimit);
        if (_running) throw new InvalidOperationException("The CPU is already running.");
        _fault = null;
        _faultDetail = null;
        _handlerError = null;
        _stopRequested = false;
        _interruptStop = false;

        // uc_emu_start takes the initial Thumb state from bit 0 only when the engine is told the state,
        // so set CPSR.T explicitly and pass the tagged address through.
        var cpsr = ReadRaw(RegCpsr);
        WriteRaw(RegCpsr, (begin & 1) != 0 ? cpsr | 0x20 : cpsr & ~0x20u);

        int error;
        _running = true;
        try { error = _api.EmuStart(_engine, begin, until & ~1u, 0, (nuint)instructionLimit); }
        finally { _running = false; }

        var pc = ReadRaw(RegPc);
        if (_handlerError is not null)
            return new CpuRunResult(CpuStopReason.Error, pc, Detail: $"Interrupt handler failed: {_handlerError.Message}");
        if (_fault is not null) return new CpuRunResult(CpuStopReason.MemoryFault, pc, _fault, _faultDetail);
        if (error == ErrInsnInvalid) return new CpuRunResult(CpuStopReason.InvalidInstruction, pc, Detail: Describe(error));
        if (error != 0) return new CpuRunResult(CpuStopReason.Error, pc, Detail: Describe(error));
        if (_interruptStop) return new CpuRunResult(CpuStopReason.Interrupt, pc);
        if (_stopRequested) return new CpuRunResult(CpuStopReason.Requested, pc);
        return new CpuRunResult(pc == (until & ~1u) ? CpuStopReason.ReachedEnd : CpuStopReason.InstructionLimit, pc);
    }

    public void Stop()
    {
        EnsureOpen();
        _stopRequested = true;
        Check(_api.EmuStop(_engine), "uc_emu_stop");
    }

    public void Dispose()
    {
        if (_memory is not null)
        {
            _memory.Committed -= Map;
            _memory.Protected -= Protect;
            _memory.Released -= Unmap;
            _memory = null;
        }
        if (_engine != IntPtr.Zero)
        {
            _ = _api.Close(_engine);
            _engine = IntPtr.Zero;
        }
        if (_library != IntPtr.Zero)
        {
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
        }
    }

    private void Map(GuestMemoryBlock block, GuestMemoryPermissions permissions)
    {
        // The backing array is pinned for its whole lifetime, so its address is stable.
        var host = Marshal.UnsafeAddrOfPinnedArrayElement(block.Backing, 0);
        Check(_api.MemMapPtr(_engine, block.BaseAddress, (ulong)block.Backing.Length, (uint)permissions, host),
            "uc_mem_map_ptr");
    }

    private void Protect(uint address, uint size, GuestMemoryPermissions permissions) =>
        Check(_api.MemProtect(_engine, address, size, (uint)permissions), "uc_mem_protect");

    private void Unmap(GuestMemoryBlock block) =>
        Check(_api.MemUnmap(_engine, block.BaseAddress, (ulong)block.Backing.Length), "uc_mem_unmap");

    private void OnInterrupt(IntPtr engine, uint number, IntPtr user)
    {
        // Exceptions must never unwind into native code.
        try
        {
            if (InterruptHandler?.Invoke(number) == true) return;
            _interruptStop = true;
        }
        catch (Exception ex)
        {
            _handlerError = ex;
        }
        _ = _api.EmuStop(engine);
    }

    private bool OnInvalidMemory(IntPtr engine, int type, ulong address, int size, long value, IntPtr user)
    {
        _fault = unchecked((uint)address);
        var access = type switch { 19 or 22 => "read", 20 or 23 => "write", 21 or 24 => "execute", _ => "access" };
        _faultDetail = $"Invalid {access} of {size} byte(s) at 0x{address:X8}.";
        return false;
    }

    private static int Native(ArmRegister register) => register switch
    {
        >= ArmRegister.R0 and <= ArmRegister.R12 => RegR0 + (int)register,
        ArmRegister.Sp => RegSp,
        ArmRegister.Lr => RegLr,
        ArmRegister.Pc => RegPc,
        ArmRegister.Cpsr => RegCpsr,
        _ => throw new ArgumentOutOfRangeException(nameof(register))
    };

    private uint ReadRaw(int register)
    {
        EnsureOpen();
        var handle = GCHandle.Alloc(new uint[1], GCHandleType.Pinned);
        try
        {
            Check(_api.RegRead(_engine, register, handle.AddrOfPinnedObject()), "uc_reg_read");
            return ((uint[])handle.Target!)[0];
        }
        finally { handle.Free(); }
    }

    private void WriteRaw(int register, uint value)
    {
        EnsureOpen();
        var handle = GCHandle.Alloc(new[] { value }, GCHandleType.Pinned);
        try { Check(_api.RegWrite(_engine, register, handle.AddrOfPinnedObject()), "uc_reg_write"); }
        finally { handle.Free(); }
    }

    private void EnsureOpen() => ObjectDisposedException.ThrowIf(_engine == IntPtr.Zero, this);

    private string Describe(int error) => $"{Marshal.PtrToStringAnsi(_api.StrError(error))} (uc_err {error})";

    private void Check(int error, string operation)
    {
        if (error != 0) throw new InvalidOperationException($"Unicorn {operation} failed: {Describe(error)}.");
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void InterruptHook(IntPtr engine, uint number, IntPtr user);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    private delegate bool MemoryHook(IntPtr engine, int type, ulong address, int size, long value, IntPtr user);

    private sealed class Api(IntPtr library)
    {
        public readonly VersionFn Version = Load<VersionFn>(library, "uc_version");
        public readonly OpenFn Open = Load<OpenFn>(library, "uc_open");
        public readonly HandleFn Close = Load<HandleFn>(library, "uc_close");
        public readonly HandleFn EmuStop = Load<HandleFn>(library, "uc_emu_stop");
        public readonly StartFn EmuStart = Load<StartFn>(library, "uc_emu_start");
        public readonly MapPtrFn MemMapPtr = Load<MapPtrFn>(library, "uc_mem_map_ptr");
        public readonly ProtectFn MemProtect = Load<ProtectFn>(library, "uc_mem_protect");
        public readonly UnmapFn MemUnmap = Load<UnmapFn>(library, "uc_mem_unmap");
        public readonly RegFn RegRead = Load<RegFn>(library, "uc_reg_read");
        public readonly RegFn RegWrite = Load<RegFn>(library, "uc_reg_write");
        public readonly HookFn HookAdd = Load<HookFn>(library, "uc_hook_add");
        public readonly StrErrorFn StrError = Load<StrErrorFn>(library, "uc_strerror");

        private static T Load<T>(IntPtr library, string name) where T : Delegate =>
            Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, name));

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate uint VersionFn(out uint major, out uint minor);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int OpenFn(int arch, int mode, out IntPtr engine);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int HandleFn(IntPtr engine);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int StartFn(IntPtr engine, ulong begin, ulong until, ulong timeout, nuint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int MapPtrFn(IntPtr engine, ulong address, ulong size, uint permissions, IntPtr host);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int ProtectFn(IntPtr engine, ulong address, ulong size, uint permissions);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int UnmapFn(IntPtr engine, ulong address, ulong size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int RegFn(IntPtr engine, int register, IntPtr value);
        // uc_hook_add is variadic; begin/end are the two fixed trailing arguments used by these hook types.
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int HookFn(IntPtr engine, out nuint hook, int type, IntPtr callback, IntPtr user, ulong begin, ulong end);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate IntPtr StrErrorFn(int error);
    }
}
