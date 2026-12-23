using System.Buffers.Binary;

namespace BeniCorn.Core.PE;

/// <summary>Applies ARMNT base relocations to an in-memory image layout.</summary>
public static class PeRelocator
{
    public const int Absolute = 0;
    public const int HighLow = 3;
    public const int ArmMov32 = 5;
    public const int ThumbMov32 = 7;

    /// <returns>The number of fixups applied.</returns>
    public static int Apply(PeLayout layout, uint actualBase)
    {
        var header = layout.Header;
        var delta = unchecked(actualBase - header.ImageBase);
        if (delta == 0) return 0;

        var directory = header.Directory(PeDirectory.BaseRelocation);
        if ((header.Characteristics & PeImage.FileRelocsStripped) != 0 || !directory.IsPresent)
            throw new NotSupportedException("The image has no relocations and can only load at its preferred base.");

        var applied = 0;
        for (uint offset = 0; offset + 8 <= directory.Size;)
        {
            var page = layout.ReadUInt32(directory.Rva + offset);
            var blockSize = layout.ReadUInt32(directory.Rva + offset + 4);
            if (blockSize < 8 || blockSize % 2 != 0 || blockSize > directory.Size - offset)
                throw new BadImageFormatException("Invalid base relocation block size.");

            for (uint entry = 8; entry < blockSize; entry += 2)
            {
                var value = layout.ReadUInt16(directory.Rva + offset + entry);
                var type = value >> 12;
                if (type == Absolute) continue;
                var target = checked(page + (uint)(value & 0xFFF));
                switch (type)
                {
                    case HighLow:
                        var slot = layout.Slice(target, 4);
                        BinaryPrimitives.WriteUInt32LittleEndian(slot,
                            unchecked(BinaryPrimitives.ReadUInt32LittleEndian(slot) + delta));
                        break;
                    case ThumbMov32:
                        PatchThumb(layout.Slice(target, 8), delta);
                        break;
                    case ArmMov32:
                        PatchArm(layout.Slice(target, 8), delta);
                        break;
                    default:
                        throw new NotSupportedException($"Unsupported ARM base relocation type {type} at RVA 0x{target:X8}.");
                }
                applied++;
            }
            offset += blockSize;
        }
        return applied;
    }

    // Thumb-2 MOVW (T3) followed by MOVT (T1): imm16 = imm4:i:imm3:imm8.
    private static void PatchThumb(Span<byte> code, uint delta)
    {
        var w1 = BinaryPrimitives.ReadUInt16LittleEndian(code);
        var w2 = BinaryPrimitives.ReadUInt16LittleEndian(code[2..]);
        var t1 = BinaryPrimitives.ReadUInt16LittleEndian(code[4..]);
        var t2 = BinaryPrimitives.ReadUInt16LittleEndian(code[6..]);
        if ((w1 & 0xFBF0) != 0xF240 || (t1 & 0xFBF0) != 0xF2C0 || (w2 & 0x8000) != 0 || (t2 & 0x8000) != 0)
            throw new BadImageFormatException("THUMB_MOV32 relocation does not target a MOVW/MOVT pair.");

        var value = unchecked((Decode(w1, w2) | (Decode(t1, t2) << 16)) + delta);
        Encode(code, w1, w2, value & 0xFFFF);
        Encode(code[4..], t1, t2, value >> 16);

        static uint Decode(ushort first, ushort second) => (uint)(
            ((first & 0x000F) << 12) | ((first & 0x0400) << 1) | ((second & 0x7000) >> 4) | (second & 0x00FF));

        static void Encode(Span<byte> target, ushort first, ushort second, uint imm)
        {
            first = (ushort)((uint)(first & 0xFBF0) | (imm >> 12) | ((imm & 0x0800) >> 1));
            second = (ushort)((uint)(second & 0x8F00) | ((imm & 0x0700) << 4) | (imm & 0x00FF));
            BinaryPrimitives.WriteUInt16LittleEndian(target, first);
            BinaryPrimitives.WriteUInt16LittleEndian(target[2..], second);
        }
    }

    // A32 MOVW/MOVT: imm16 = imm4:imm12.
    private static void PatchArm(Span<byte> code, uint delta)
    {
        var low = BinaryPrimitives.ReadUInt32LittleEndian(code);
        var high = BinaryPrimitives.ReadUInt32LittleEndian(code[4..]);
        if ((low & 0x0FF00000) != 0x03000000 || (high & 0x0FF00000) != 0x03400000)
            throw new BadImageFormatException("ARM_MOV32 relocation does not target a MOVW/MOVT pair.");

        var value = unchecked((Decode(low) | (Decode(high) << 16)) + delta);
        BinaryPrimitives.WriteUInt32LittleEndian(code, Encode(low, value & 0xFFFF));
        BinaryPrimitives.WriteUInt32LittleEndian(code[4..], Encode(high, value >> 16));

        static uint Decode(uint word) => ((word >> 4) & 0xF000) | (word & 0x0FFF);
        static uint Encode(uint word, uint imm) => (word & 0xFFF0F000) | ((imm & 0xF000) << 4) | (imm & 0x0FFF);
    }
}
