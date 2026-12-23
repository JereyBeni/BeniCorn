using BeniCorn.Core.Memory;
using BeniCorn.Cpu;
using BeniCorn.Cpu.Unicorn;
using BeniCorn.Hle;

// Dependency-free runner: end-to-end tests of the loader and CPU against a real ARMNT DLL
// (built from fixtures/fixture.c with clang and lld-link).
var file = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixture.dll"));
var failures = 0;
var native = CpuBackendFactory.Probe()[0];
var requireNative = Environment.GetEnvironmentVariable("BENICORN_REQUIRE_NATIVE") == "1";

Test("missing imports are all reported", () =>
{
    var memory = new GuestMemory();
    var loader = new GuestModuleLoader(memory, new GuestApiRegistry(), new HleThunks(memory));
    try { loader.Load("fixture.dll", file); }
    catch (UnresolvedImportsException ex) { Equal(2, ex.Symbols.Count); Equal(0, memory.Regions.Count); return; }
    throw new Exception("Expected UnresolvedImportsException.");
});

Test("relocated module loads with section protections", () =>
{
    var (memory, _, module, _) = Load(0x2000_0000);
    Equal(true, module.RelocationsApplied > 0);
    Equal(4, module.Exports.Count);
    Throws<AccessViolationException>(() => memory.Write(module.BaseAddress + 0x1000, new byte[] { 0 }));
});

foreach (var imageBase in new uint[] { 0x1000_0000, 0x2345_0000 })
{
    Native($"executes exports and HLE imports at 0x{imageBase:X8}", () =>
    {
        var (memory, thunks, module, log) = Load(imageBase);
        using var cpu = new UnicornCpuBackend();
        cpu.Attach(memory);
        thunks.Connect(cpu);
        var stack = memory.Allocate(0x10000, GuestMemoryPermissions.Read | GuestMemoryPermissions.Write);
        var end = memory.Allocate(0x1000, GuestMemoryPermissions.Read | GuestMemoryPermissions.Execute);

        uint Call(string name, params uint[] arguments)
        {
            var export = module.Exports.Single(e => e.Names.Contains(name));
            cpu.WriteRegister(ArmRegister.Sp, stack + 0xF000);
            cpu.WriteRegister(ArmRegister.Lr, end | 1);
            for (var i = 0; i < arguments.Length; i++) cpu.WriteRegister((ArmRegister)i, arguments[i]);
            var result = cpu.Run(module.BaseAddress + export.Rva, end, 10_000);
            if (result.Reason != CpuStopReason.ReachedEnd) throw new Exception($"{name}: {result}");
            return cpu.ReadRegister(ArmRegister.R0);
        }

        Equal(7u, Call("Add", 3, 4));
        Equal(6u, Call("Counter"));
        Equal(7u, Call("Counter"));
        Equal(25u, Call("Scale", 10));
        Equal(22u, Call("CallHost", 1));
        Equal("hello from ARM", string.Join('|', log));
    });
}

Native("faults and instruction limits are reported", () =>
{
    var memory = new GuestMemory();
    using var cpu = new UnicornCpuBackend();
    cpu.Attach(memory);
    var code = memory.Allocate(0x1000, GuestMemoryPermissions.All);
    memory.Write(code, new byte[] { 0xFE, 0xE7 }); // Thumb: b .
    Equal(CpuStopReason.InstructionLimit, cpu.Run(code | 1, code + 0x100, 50).Reason);
    var fault = cpu.Run(0x7000_0001, 0, 10);
    Equal(CpuStopReason.MemoryFault, fault.Reason);
});

Console.WriteLine(failures == 0 ? "All tests passed." : $"{failures} test(s) failed.");
return failures == 0 ? 0 : 1;

(GuestMemory, HleThunks, LoadedModule, List<string>) Load(uint imageBase)
{
    var memory = new GuestMemory();
    var log = new List<string>();
    var registry = new GuestApiRegistry();
    registry.Register("HOST", "HostLog", call => { log.Add(GuestStringReader.ReadUtf8Z(memory, call.Arguments[0])); return 0; });
    registry.Register("HOST", "HostAdd", call => (uint)Enumerable.Range(0, 6).Sum(i => (long)call.Arguments[i]));
    var thunks = new HleThunks(memory);
    var module = new GuestModuleLoader(memory, registry, thunks).Load("fixture.dll", file, imageBase);
    return (memory, thunks, module, log);
}

void Native(string name, Action body)
{
    if (native.Available || requireNative) Test(name, body);
    else Console.WriteLine($"SKIP {name} (Unicorn not available)");
}

void Test(string name, Action body)
{
    try { body(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.WriteLine($"FAIL {name}: {ex.Message}"); }
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"expected {expected}, got {actual}");
}

static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception($"expected {typeof(T).Name}");
}
