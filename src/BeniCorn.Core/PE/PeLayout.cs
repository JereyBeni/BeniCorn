using System.Buffers.Binary;
using System.Text;

namespace BeniCorn.Core.PE;

/// <summary>An RVA-addressed, bounds-checked view of a PE image laid out as it would be in memory.</summary>
public sealed class PeLayout
{
    private readonly byte[] _image;

    private PeLayout(PeImage header, byte[] image)
    {
        Header = header;
        _image = image;
    }

    public PeImage Header { get; }
    public Span<byte> Bytes => _image;

    public static PeLayout Create(ReadOnlySpan<byte> file)
    {
        var header = PeImage.ParseArmNt(file);
        var image = new byte[header.SizeOfImage];
        file[..(int)header.SizeOfHeaders].CopyTo(image);
        foreach (var s in header.Sections)
        {
            // Raw data may be padded past VirtualSize; the padding is not part of the section.
            var length = (int)Math.Min(s.SizeOfRawData, s.MemorySize);
            if (length > 0) file.Slice((int)s.PointerToRawData, length).CopyTo(image.AsSpan((int)s.VirtualAddress));
        }
        return new PeLayout(header, image);
    }

    public Span<byte> Slice(uint rva, uint length)
    {
        if ((ulong)rva + length > (ulong)_image.Length)
            throw new BadImageFormatException($"RVA range 0x{rva:X8}+{length} is outside the image.");
        return _image.AsSpan((int)rva, (int)length);
    }

    public ushort ReadUInt16(uint rva) => BinaryPrimitives.ReadUInt16LittleEndian(Slice(rva, 2));
    public uint ReadUInt32(uint rva) => BinaryPrimitives.ReadUInt32LittleEndian(Slice(rva, 4));

    public string ReadString(uint rva, int maximum = 512)
    {
        for (var length = 0; length <= maximum; length++)
            if (Slice(checked(rva + (uint)length), 1)[0] == 0)
                return Encoding.ASCII.GetString(Slice(rva, (uint)length));
        throw new BadImageFormatException($"Unterminated string at RVA 0x{rva:X8}.");
    }
}
