using System.Buffers.Binary;
using System.Text;

namespace BeniCorn.Core.PE;

public sealed record PeSection(
    string Name,
    uint VirtualSize,
    uint VirtualAddress,
    uint SizeOfRawData,
    uint PointerToRawData,
    uint Characteristics)
{
    public const uint MemExecute = 0x2000_0000;
    public const uint MemRead = 0x4000_0000;
    public const uint MemWrite = 0x8000_0000;

    /// <summary>Bytes the section occupies in memory.</summary>
    public uint MemorySize => VirtualSize != 0 ? VirtualSize : SizeOfRawData;
}

public readonly record struct PeDataDirectory(uint Rva, uint Size)
{
    public bool IsPresent => Rva != 0 && Size != 0;
}

public enum PeDirectory { Export = 0, Import = 1, BaseRelocation = 5, Tls = 9, DelayImport = 13, Clr = 14 }

public sealed record PeImage(
    ushort Machine,
    ushort Characteristics,
    uint EntryPointRva,
    uint ImageBase,
    uint SectionAlignment,
    uint FileAlignment,
    uint SizeOfImage,
    uint SizeOfHeaders,
    ushort Subsystem,
    IReadOnlyList<PeDataDirectory> Directories,
    IReadOnlyList<PeSection> Sections)
{
    public const ushort ImageFileMachineArmNt = 0x01C4;
    public const ushort FileRelocsStripped = 0x0001;
    public const ushort FileDll = 0x2000;
    public const uint MaximumImageSize = 256 * 1024 * 1024;
    public const long MaximumFileSize = 256 * 1024 * 1024;
    private const uint PeSignature = 0x00004550;
    private const ushort Pe32Magic = 0x010B;

    public ushort SectionCount => (ushort)Sections.Count;
    public bool IsDll => (Characteristics & FileDll) != 0;

    public PeDataDirectory Directory(PeDirectory index) =>
        (int)index < Directories.Count ? Directories[(int)index] : default;

    public static PeImage ParseArmNt(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("The PE stream must be readable and seekable.", nameof(stream));
        if (stream.Length > MaximumFileSize)
            throw new BadImageFormatException("PE file is larger than the supported limit.");
        var data = new byte[stream.Length];
        stream.Position = 0;
        stream.ReadExactly(data);
        return ParseArmNt(data);
    }

    public static PeImage ParseArmNt(ReadOnlySpan<byte> data)
    {
        if (data.Length < 0x40) throw new BadImageFormatException("File is too small to contain a DOS header.");
        if (U16(data, 0) != 0x5A4D) throw new BadImageFormatException("Missing MZ signature.");

        var peOffset = U32(data, 0x3C);
        EnsureRange(data, peOffset, 24, "PE/COFF header");
        var pe = (int)peOffset;
        if (U32(data, pe) != PeSignature) throw new BadImageFormatException("Missing PE signature.");

        var machine = U16(data, pe + 4);
        var sectionCount = U16(data, pe + 6);
        var optionalSize = U16(data, pe + 20);
        var characteristics = U16(data, pe + 22);
        if (machine != ImageFileMachineArmNt)
            throw new BadImageFormatException($"Expected ARMNT (0x{ImageFileMachineArmNt:X4}), got 0x{machine:X4}.");
        if (sectionCount is 0 or > 96) throw new BadImageFormatException($"Invalid section count: {sectionCount}.");
        if (optionalSize < 96) throw new BadImageFormatException("Optional header is too small for PE32.");

        var opt = pe + 24;
        EnsureRange(data, (ulong)opt, optionalSize, "optional header");
        if (U16(data, opt) != Pe32Magic)
            throw new BadImageFormatException("ARMNT image must use the PE32 optional-header format.");

        var entryPoint = U32(data, opt + 16);
        var imageBase = U32(data, opt + 28);
        var sectionAlignment = U32(data, opt + 32);
        var fileAlignment = U32(data, opt + 36);
        var sizeOfImage = U32(data, opt + 56);
        var sizeOfHeaders = U32(data, opt + 60);
        var subsystem = U16(data, opt + 68);
        var directoryCount = U32(data, opt + 92);

        if (!uint.IsPow2(fileAlignment) || fileAlignment is < 512 or > 0x10000
            || !uint.IsPow2(sectionAlignment) || sectionAlignment < fileAlignment)
            throw new BadImageFormatException("Invalid section or file alignment.");
        if (imageBase % 0x10000 != 0) throw new BadImageFormatException("ImageBase is not 64 KiB aligned.");
        if (sizeOfImage == 0 || sizeOfImage > MaximumImageSize || sizeOfHeaders == 0
            || sizeOfHeaders > sizeOfImage || sizeOfHeaders > data.Length)
            throw new BadImageFormatException("Invalid SizeOfImage or SizeOfHeaders.");
        if (directoryCount > 16 || 96 + directoryCount * 8 > optionalSize)
            throw new BadImageFormatException("Invalid data directory count.");

        var directories = new PeDataDirectory[directoryCount];
        for (var i = 0; i < directories.Length; i++)
        {
            directories[i] = new PeDataDirectory(U32(data, opt + 96 + i * 8), U32(data, opt + 100 + i * 8));
            // Index 4 (certificate table) holds a file offset rather than an RVA.
            if (i != 4 && directories[i].IsPresent && (ulong)directories[i].Rva + directories[i].Size > sizeOfImage)
                throw new BadImageFormatException($"Data directory {i} is outside the image.");
        }

        var sectionTable = opt + optionalSize;
        EnsureRange(data, (ulong)sectionTable, (ulong)sectionCount * 40, "section table");
        if (sectionTable + sectionCount * 40 > sizeOfHeaders)
            throw new BadImageFormatException("Section table is not covered by SizeOfHeaders.");

        var sections = new List<PeSection>(sectionCount);
        ulong previousEnd = sizeOfHeaders;
        for (var i = 0; i < sectionCount; i++)
        {
            var at = sectionTable + i * 40;
            var name = Encoding.ASCII.GetString(data.Slice(at, 8)).TrimEnd('\0');
            var section = new PeSection(name, U32(data, at + 8), U32(data, at + 12), U32(data, at + 16),
                U32(data, at + 20), U32(data, at + 36));
            if (section.SizeOfRawData != 0)
                EnsureRange(data, section.PointerToRawData, section.SizeOfRawData, $"section {name} raw data");
            if (section.VirtualAddress % sectionAlignment != 0 || section.VirtualAddress < previousEnd)
                throw new BadImageFormatException($"Section {name} is misaligned or overlaps a previous range.");
            previousEnd = (ulong)section.VirtualAddress + section.MemorySize;
            if (previousEnd > sizeOfImage) throw new BadImageFormatException($"Section {name} extends beyond SizeOfImage.");
            sections.Add(section);
        }

        if (entryPoint >= sizeOfImage) throw new BadImageFormatException("EntryPoint RVA is outside the image.");

        return new PeImage(machine, characteristics, entryPoint, imageBase, sectionAlignment, fileAlignment,
            sizeOfImage, sizeOfHeaders, subsystem, directories, sections);
    }

    private static ushort U16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
    private static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);

    private static void EnsureRange(ReadOnlySpan<byte> data, ulong offset, ulong size, string description)
    {
        if (offset > (ulong)data.Length || size > (ulong)data.Length - offset)
            throw new BadImageFormatException($"Truncated {description}.");
    }
}
