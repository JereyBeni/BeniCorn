using BeniCorn.Core.PE;
using BeniCorn.Cpu;

namespace BeniCorn.Hle;

public sealed record PeImageLoadResult(uint LoadAddress, uint EntryPoint, uint MappedSize, bool RelocationsApplied);

/// <summary>Copies an ARMNT PE32 image at its preferred base. Relocations are not yet applied.</summary>
public static class PeImageMapper
{
    public static PeImageLoadResult MapAtPreferredBase(Stream file, PeImage image, IArmCpuBackend cpu)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(cpu);
        if (!file.CanRead || !file.CanSeek) throw new ArgumentException("PE stream must be readable and seekable.", nameof(file));
        if (!cpu.IsInitialized) throw new InvalidOperationException("CPU backend must be initialized first.");
        if ((image.ImageBase & 0xFFF) != 0) throw new NotSupportedException("The preferred image base is not 4 KiB aligned.");

        var mappedSize = checked((uint)(((ulong)image.SizeOfImage + 0xFFF) & ~0xFFFUL));
        if ((ulong)image.ImageBase + mappedSize > 0x1_0000_0000UL)
            throw new BadImageFormatException("Image mapping exceeds the ARM32 address space.");

        cpu.MapMemory(image.ImageBase, mappedSize, ArmMemoryPermission.All);
        var headerSize = checked((int)image.SizeOfHeaders);
        if (headerSize > file.Length) throw new BadImageFormatException("PE headers exceed the file length.");
        var headers = new byte[headerSize];
        file.Position = 0;
        ReadExactly(file, headers);
        cpu.WriteMemory(image.ImageBase, headers);

        foreach (var section in image.Sections)
        {
            if (section.SizeOfRawData == 0) continue;
            if (section.SizeOfRawData > int.MaxValue) throw new BadImageFormatException($"Section {section.Name} is too large.");
            var bytes = new byte[(int)section.SizeOfRawData];
            file.Position = section.PointerToRawData;
            ReadExactly(file, bytes);
            cpu.WriteMemory(checked(image.ImageBase + section.VirtualAddress), bytes);
        }

        return new PeImageLoadResult(image.ImageBase, checked(image.ImageBase + image.EntryPointRva), mappedSize, false);
    }

    private static void ReadExactly(Stream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = stream.Read(buffer, offset, buffer.Length - offset);
            if (read == 0) throw new BadImageFormatException("Unexpected end of PE file.");
            offset += read;
        }
    }
}
