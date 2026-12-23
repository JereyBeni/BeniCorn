using System.IO.Compression;
using BeniCorn.Core.Memory;
using BeniCorn.Core.PE;
using BeniCorn.Hle;
using BeniCorn.ManagedHost.Packaging;

const string banner = "BeniCorn v0.3.0-preview - experimental Windows Phone ARM compatibility runner";

if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
{
    Console.WriteLine(banner);
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  inspect-pe <file>       Validate and report an ARMNT PE32 image");
    Console.WriteLine("  inspect-package <file>  Inspect an AppX/AppXBundle manifest and inventory");
    Console.WriteLine("  self-test               Run built-in smoke tests");
    Console.WriteLine("  version                 Print version information");
    Console.WriteLine();
    Console.WriteLine("Native ARM execution and full Windows Phone APIs are not implemented yet.");
    return;
}

try
{
    switch (args[0].ToLowerInvariant())
    {
        case "version":
            Console.WriteLine(banner);
            break;
        case "inspect-pe":
            if (args.Length != 2) throw new ArgumentException("Usage: BeniCorn inspect-pe <file>");
            InspectPe(args[1]);
            break;
        case "inspect-package":
            if (args.Length != 2) throw new ArgumentException("Usage: BeniCorn inspect-package <file>");
            InspectPackage(args[1]);
            break;
        case "self-test":
            RunSelfTests();
            break;
        default:
            throw new ArgumentException($"Unknown command: {args[0]}. Run 'BeniCorn help'.");
    }
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException
    or ArgumentException or InvalidOperationException or NotSupportedException)
{
    Console.Error.WriteLine($"BeniCorn: {ex.Message}");
    Environment.ExitCode = 1;
}

static void InspectPe(string path)
{
    using var stream = File.OpenRead(path);
    var image = PeImage.ParseArmNt(stream);
    Console.WriteLine($"Machine:       ARMNT (0x{image.Machine:X4})");
    Console.WriteLine($"Sections:      {image.SectionCount}");
    Console.WriteLine($"Image base:    0x{image.ImageBase:X8}");
    Console.WriteLine($"Image size:    0x{image.SizeOfImage:X8}");
    Console.WriteLine($"Entry point:   RVA 0x{image.EntryPointRva:X8}");
    Console.WriteLine($"Subsystem:     {image.Subsystem}");
    foreach (var section in image.Sections)
        Console.WriteLine($"  {section.Name,-8} RVA=0x{section.VirtualAddress:X8} VSZ=0x{section.VirtualSize:X8} RAW=0x{section.SizeOfRawData:X8}");
    Console.WriteLine();
    Console.WriteLine("Note: inspection is not execution; imports, relocations and TLS are not processed.");
}

static void InspectPackage(string path)
{
    var info = AppxPackageInspector.Inspect(path);
    Console.WriteLine($"Kind:          {info.PackageKind}");
    Console.WriteLine($"Name:          {info.Name ?? "(not present)"}");
    Console.WriteLine($"Publisher:     {info.Publisher ?? "(not present)"}");
    Console.WriteLine($"Version:       {info.Version ?? "(not present)"}");
    Console.WriteLine($"Architecture:  {info.Architecture ?? "(not present)"}");
    Console.WriteLine($"DLL files:     {info.DllFiles.Count}");
    Console.WriteLine($"UnityPlayer:   {info.UnityPlayerLibraries.Count}");
    Console.WriteLine($"Bundle items:  {info.BundlePackages.Count}");
    Console.WriteLine($"Capabilities:  {info.Capabilities.Count}");
    Console.WriteLine($"Dependencies:  {info.Dependencies.Count}");
    Console.WriteLine($"Applications:  {info.Applications.Count}");
    foreach (var item in info.BundlePackages) Console.WriteLine($"  package: {item}");
    Console.WriteLine();
    Console.WriteLine("The inspector does not extract or execute package contents.");
}

static void RunSelfTests()
{
    var memory = new GuestMemory();
    memory.Map(0x1000, 0x1000, GuestMemoryPermissions.Read | GuestMemoryPermissions.Write);
    memory.Write(0x1010, new byte[] { 0x42, 0x43, 0x44 });
    var actual = memory.Read(0x1010, 3);
    if (!actual.SequenceEqual(new byte[] { 0x42, 0x43, 0x44 }))
        throw new InvalidOperationException("GuestMemory read/write smoke test failed.");

    var registry = new GuestApiRegistry();
    registry.Register("KERNEL32", "GetTickCount", _ => 123);
    if (!registry.TryResolve("kernel32.dll", "GetTickCount", out var handler)
        || handler(new GuestApiCall("kernel32.dll", "GetTickCount", Array.Empty<uint>(), 0, 0)) != 123)
        throw new InvalidOperationException("HLE registry smoke test failed.");
    registry.RegisterOrdinal("KERNELBASE", 7, _ => 7);
    if (!registry.TryResolveOrdinal("kernelbase.dll", 7, out var ordinalHandler)
        || ordinalHandler(new GuestApiCall("kernelbase.dll", "#7", Array.Empty<uint>(), 0, 0)) != 7)
        throw new InvalidOperationException("HLE ordinal smoke test failed.");

    var overlapRejected = false;
    try { memory.Map(0x1000, 0x1000, GuestMemoryPermissions.All); }
    catch (InvalidOperationException) { overlapRejected = true; }
    if (!overlapRejected) throw new InvalidOperationException("GuestMemory overlap guard test failed.");

    memory.Map(0x3000, 0x1000, GuestMemoryPermissions.Read);
    var writeDenied = false;
    try { memory.Write(0x3000, new byte[] { 1 }); }
    catch (AccessViolationException) { writeDenied = true; }
    if (!writeDenied) throw new InvalidOperationException("GuestMemory permission guard test failed.");

    memory.Map(0xFFFFF000, 0x1000, GuestMemoryPermissions.Read);
    if (!memory.IsMapped(0xFFFFFFFF)) throw new InvalidOperationException("GuestMemory upper-bound test failed.");

    var handles = new GuestHandleTable<object>();
    var handle = handles.Create(new object());
    if (!handles.TryGet(handle, out _) || !handles.Close(handle) || handles.TryGet(handle, out _))
        throw new InvalidOperationException("Guest handle table smoke test failed.");

    var modules = new GuestModuleTable();
    modules.Register("UnityPlayer.dll", 0x400000, 0x20000);
    if (!modules.TryFindByAddress(0x401000, out var module) || module.Name != "UNITYPLAYER.DLL")
        throw new InvalidOperationException("Guest module table smoke test failed.");
    var moduleOverlapRejected = false;
    try { modules.Register("Other.dll", 0x410000, 0x1000); }
    catch (InvalidOperationException) { moduleOverlapRejected = true; }
    if (!moduleOverlapRejected) throw new InvalidOperationException("Guest module overlap guard test failed.");

    memory.Write(0x1020, new byte[] { 0x42, 0x65, 0x6E, 0x69, 0x00 });
    if (GuestStringReader.ReadUtf8Z(memory, 0x1020) != "Beni")
        throw new InvalidOperationException("Guest UTF-8 string smoke test failed.");

    memory.Write(0x1040, new byte[] { 0x42, 0x00, 0x65, 0x00, 0x6E, 0x00, 0x69, 0x00, 0x00, 0x00 });
    if (GuestStringReader.ReadUtf16Z(memory, 0x1040) != "Beni")
        throw new InvalidOperationException("Guest UTF-16 string smoke test failed.");

    memory.Write(0x1080, new byte[] { 1, 2, 3, 4 });
    var unterminatedRejected = false;
    try { _ = GuestStringReader.ReadUtf8Z(memory, 0x1080, 4); }
    catch (InvalidDataException) { unterminatedRejected = true; }
    if (!unterminatedRejected) throw new InvalidOperationException("Guest string length guard test failed.");

    var packagePath = Path.Combine(Path.GetTempPath(), $"benicorn-selftest-{Guid.NewGuid():N}.appx");
    try
    {
        using (var archive = ZipFile.Open(packagePath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("AppxManifest.xml");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("<Package xmlns='http://schemas.microsoft.com/appx/manifest/foundation/windows10'><Identity Name='BeniCorn.Test' Publisher='CN=Test' Version='1.2.3.4' ProcessorArchitecture='ARM'/><Capabilities><Capability Name='internetClient'/></Capabilities><Dependencies><PackageDependency Name='Test.Framework'/></Dependencies><Applications><Application Id='TestApp'/></Applications></Package>");
        }
        var package = AppxPackageInspector.Inspect(packagePath);
        if (package.Name != "BeniCorn.Test" || !package.Capabilities.Contains("internetClient")
            || !package.Dependencies.Contains("Test.Framework") || !package.Applications.Contains("TestApp"))
            throw new InvalidOperationException("AppX manifest inspection smoke test failed.");
    }
    finally
    {
        if (File.Exists(packagePath)) File.Delete(packagePath);
    }

    Console.WriteLine("PASS GuestMemory read/write, permissions and boundary checks");
    Console.WriteLine("PASS HLE export and ordinal registration");
    Console.WriteLine("PASS AppX manifest identity, capability and dependency inspection");
    Console.WriteLine("PASS guest handle lifecycle");
    Console.WriteLine("PASS guest module address lookup");
    Console.WriteLine("PASS bounded UTF-8 and UTF-16 guest strings");
    Console.WriteLine("6 smoke-test groups passed.");
}
