using BeniCorn.Core.PE;

if (args.Length == 0)
{
    Console.WriteLine("BeniCorn - Windows Phone 8.1 / Windows 10 Mobile compatibility runner");
    Console.WriteLine();
    Console.WriteLine("Usage: BeniCorn.ManagedHost <native-armnt-pe-file>");
    Console.WriteLine("This milestone validates PE32 ARMNT headers only; it does not execute the image.");
    return;
}

try
{
    using var stream = File.OpenRead(args[0]);
    var image = PeImage.ParseArmNt(stream);
    Console.WriteLine($"Machine:       ARMNT (0x{image.Machine:X4})");
    Console.WriteLine($"Sections:      {image.SectionCount}");
    Console.WriteLine($"Image base:    0x{image.ImageBase:X8}");
    Console.WriteLine($"Image size:    0x{image.SizeOfImage:X8}");
    Console.WriteLine($"Entry point:   RVA 0x{image.EntryPointRva:X8}");
    Console.WriteLine($"Subsystem:     {image.Subsystem}");
    foreach (var section in image.Sections)
        Console.WriteLine($"  {section.Name,-8} RVA=0x{section.VirtualAddress:X8} VSZ=0x{section.VirtualSize:X8} RAW=0x{section.SizeOfRawData:X8}");
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or ArgumentException)
{
    Console.Error.WriteLine($"BeniCorn: {ex.Message}");
    Environment.ExitCode = 1;
}
