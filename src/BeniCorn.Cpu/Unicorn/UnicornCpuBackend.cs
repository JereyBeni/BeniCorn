using System.Runtime.InteropServices;

namespace BeniCorn.Cpu.Unicorn;

public sealed class UnicornCpuBackend : IArmCpuBackend
{
    private const int UcArchArm = 1;
    private const int UcModeLittleEndian = 0;
    private const int UcModeThumb = 1 << 4;
    private IntPtr _library;
    private IntPtr _engine;
    private UcMemMap? _memMap;
    private UcMemWrite? _memWrite;
    private UcMemRead? _memRead;
    private UcEmuStart? _emuStart;
    private UcEmuStop? _emuStop;
    private UcClose? _close;

    public string Name => "Unicorn Engine";
    public bool IsInitialized => _engine != IntPtr.Zero;

    public void Initialize(ArmCpuMode mode)
    {
        if (IsInitialized)
            throw new InvalidOperationException("Unicorn is already initialized.");

        var libraryName = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? "unicorn.dll"
            : throw new PlatformNotSupportedException("This BeniCorn backend currently targets Windows.");

        _library = NativeLibrary.Load(libraryName);
        try
        {
            var open = Load<UcOpen>("uc_open");
            _memMap = Load<UcMemMap>("uc_mem_map");
            _memWrite = Load<UcMemWrite>("uc_mem_write");
            _memRead = Load<UcMemRead>("uc_mem_read");
            _emuStart = Load<UcEmuStart>("uc_emu_start");
            _emuStop = Load<UcEmuStop>("uc_emu_stop");
            _close = Load<UcClose>("uc_close");

            var ucMode = UcModeLittleEndian | (mode == ArmCpuMode.Thumb ? UcModeThumb : 0);
            Check(open(UcArchArm, ucMode, out _engine), "uc_open");
        }
        catch
        {
            if (_engine != IntPtr.Zero)
            {
                _close?.Invoke(_engine);
                _engine = IntPtr.Zero;
            }
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
            throw;
        }
    }

    public void MapMemory(uint guestAddress, uint size, ArmMemoryPermission permissions)
    {
        EnsureInitialized();
        if (size == 0 || (guestAddress & 0xFFF) != 0 || (size & 0xFFF) != 0)
            throw new ArgumentException("Guest mapping address and size must be non-zero and 4 KiB aligned.");
        if ((ulong)guestAddress + size > 0x1_0000_0000UL)
            throw new ArgumentOutOfRangeException(nameof(size), "Mapping exceeds the 32-bit guest address space.");
        if ((permissions & ~ArmMemoryPermission.All) != 0 || permissions == ArmMemoryPermission.None)
            throw new ArgumentOutOfRangeException(nameof(permissions));
        Check(_memMap!(_engine, guestAddress, size, (uint)permissions), "uc_mem_map");
    }

    public void WriteMemory(uint guestAddress, ReadOnlySpan<byte> data)
    {
        EnsureInitialized();
        if (data.IsEmpty) return;
        var copy = data.ToArray();
        var handle = GCHandle.Alloc(copy, GCHandleType.Pinned);
        try { Check(_memWrite!(_engine, guestAddress, handle.AddrOfPinnedObject(), (nuint)copy.Length), "uc_mem_write"); }
        finally { handle.Free(); }
    }

    public void ReadMemory(uint guestAddress, Span<byte> destination)
    {
        EnsureInitialized();
        if (destination.IsEmpty) return;
        var copy = new byte[destination.Length];
        var handle = GCHandle.Alloc(copy, GCHandleType.Pinned);
        try
        {
            Check(_memRead!(_engine, guestAddress, handle.AddrOfPinnedObject(), (nuint)copy.Length), "uc_mem_read");
            copy.AsSpan().CopyTo(destination);
        }
        finally { handle.Free(); }
    }

    public void Run(uint beginAddress, uint untilAddress, ulong instructionLimit = 0)
    {
        EnsureInitialized();
        Check(_emuStart!(_engine, beginAddress, untilAddress, 0, instructionLimit), "uc_emu_start");
    }

    public void Stop()
    {
        if (IsInitialized) Check(_emuStop!(_engine), "uc_emu_stop");
    }

    public void Dispose()
    {
        if (_engine != IntPtr.Zero)
        {
            _close?.Invoke(_engine);
            _engine = IntPtr.Zero;
        }
        if (_library != IntPtr.Zero)
        {
            NativeLibrary.Free(_library);
            _library = IntPtr.Zero;
        }
    }

    private T Load<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(_library, name));

    private void EnsureInitialized()
    {
        if (!IsInitialized) throw new InvalidOperationException("Initialize the CPU backend first.");
    }

    private static void Check(int error, string operation)
    {
        if (error != 0) throw new InvalidOperationException($"Unicorn {operation} failed with error code {error}.");
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcOpen(int architecture, int mode, out IntPtr engine);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcMemMap(IntPtr engine, ulong address, ulong size, uint permissions);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcMemWrite(IntPtr engine, ulong address, IntPtr bytes, nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcMemRead(IntPtr engine, ulong address, IntPtr bytes, nuint size);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcEmuStart(IntPtr engine, ulong begin, ulong until, ulong timeout, ulong count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcEmuStop(IntPtr engine);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int UcClose(IntPtr engine);
}
