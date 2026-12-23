using System.Buffers.Binary;

namespace BeniCorn.Core.PE;

public sealed record PeSection(
    string Name,
    uint VirtualSize,
    uint VirtualAddress,
    uint SizeOfRawData,
    uint PointerToRawData,
    uint Characteristics);

public sealed record PeImage(
    ushort Machine,
    ushort SectionCount,
    uint EntryPointRva,
    uint ImageBase,
    uint SizeOfImage,
    uint SizeOfHeaders,
    ushort Subsystem,
    IReadOnlyList<PeSection> Sections)
{
    public const ushort ImageFileMachineArmNt = 0x01C4;
    private const uint PeSignature = 0x00004550;
    private const ushort Pe32Magic = 0x010B;

    public static PeImage ParseArmNt(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
            throw new ArgumentException("The PE stream must be readable and seekable.", nameof(stream));

        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (stream.Length < 0x40)
            throw new BadImageFormatException("File is too small to contain a DOS header.");

        stream.Position = 0;
        if (reader.ReadUInt16() != 0x5A4D)
            throw new BadImageFormatException("Missing MZ signature.");

        stream.Position = 0x3C;
        var peOffset = reader.ReadUInt32();
        EnsureRange(stream, peOffset, 24, "PE/COFF header");

        stream.Position = peOffset;
        if (reader.ReadUInt32() != PeSignature)
            throw new BadImageFormatException("Missing PE signature.");

        var machine = reader.ReadUInt16();
        var sectionCount = reader.ReadUInt16();
        _ = reader.ReadUInt32(); // TimeDateStamp
        _ = reader.ReadUInt32(); // PointerToSymbolTable
        _ = reader.ReadUInt32(); // NumberOfSymbols
        var optionalHeaderSize = reader.ReadUInt16();
        _ = reader.ReadUInt16(); // Characteristics

        if (machine != ImageFileMachineArmNt)
            throw new BadImageFormatException($"Expected ARMNT (0x{ImageFileMachineArmNt:X4}), got 0x{machine:X4}.");
        if (sectionCount == 0 || sectionCount > 96)
            throw new BadImageFormatException($"Invalid section count: {sectionCount}.");
        if (optionalHeaderSize < 96)
            throw new BadImageFormatException("Optional header is too small for PE32.");

        var optionalStart = stream.Position;
        EnsureRange(stream, (ulong)optionalStart, optionalHeaderSize, "optional header");
        if (reader.ReadUInt16() != Pe32Magic)
            throw new BadImageFormatException("ARMNT image must use the PE32 optional-header format.");

        stream.Position = optionalStart + 16;
        var entryPoint = reader.ReadUInt32();
        stream.Position = optionalStart + 28;
        var imageBase = reader.ReadUInt32();
        stream.Position = optionalStart + 56;
        var sizeOfImage = reader.ReadUInt32();
        var sizeOfHeaders = reader.ReadUInt32();
        stream.Position = optionalStart + 68;
        var subsystem = reader.ReadUInt16();

        if (sizeOfImage == 0 || sizeOfHeaders == 0 || sizeOfHeaders > sizeOfImage)
            throw new BadImageFormatException("Invalid SizeOfImage or SizeOfHeaders.");

        var sectionTable = checked(optionalStart + optionalHeaderSize);
        var tableSize = checked((ulong)sectionCount * 40);
        EnsureRange(stream, (ulong)sectionTable, tableSize, "section table");

        var sections = new List<PeSection>(sectionCount);
        stream.Position = sectionTable;
        for (var i = 0; i < sectionCount; i++)
        {
            var nameBytes = reader.ReadBytes(8);
            var name = System.Text.Encoding.ASCII.GetString(nameBytes).TrimEnd('\0');
            var virtualSize = reader.ReadUInt32();
            var virtualAddress = reader.ReadUInt32();
            var rawSize = reader.ReadUInt32();
            var rawPointer = reader.ReadUInt32();
            stream.Position += 12; // relocation/line-number pointers and counts
            var characteristics = reader.ReadUInt32();

            if (rawSize != 0)
                EnsureRange(stream, rawPointer, rawSize, $"section {name} raw data");
            if ((ulong)virtualAddress + Math.Max(virtualSize, rawSize) > sizeOfImage)
                throw new BadImageFormatException($"Section {name} extends beyond SizeOfImage.");

            sections.Add(new PeSection(name, virtualSize, virtualAddress, rawSize, rawPointer, characteristics));
        }

        if (entryPoint >= sizeOfImage)
            throw new BadImageFormatException("EntryPoint RVA is outside the image.");

        return new PeImage(machine, sectionCount, entryPoint, imageBase, sizeOfImage,
            sizeOfHeaders, subsystem, sections);
    }

    private static void EnsureRange(Stream stream, ulong offset, ulong size, string description)
    {
        if (offset > (ulong)stream.Length || size > (ulong)stream.Length - offset)
            throw new BadImageFormatException($"Truncated {description}.");
    }
}
