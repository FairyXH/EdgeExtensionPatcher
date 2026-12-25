namespace EdgeExtensionPatcher.Core;

public sealed class PeImage
{
    private PeImage(int textFileOffset, int textVirtualAddress, int textSize)
    {
        TextFileOffset = textFileOffset;
        TextVirtualAddress = textVirtualAddress;
        TextSize = textSize;
    }

    public int TextFileOffset { get; }
    public int TextVirtualAddress { get; }
    public int TextSize { get; }

    public static PeImage? Parse(byte[] data, out string? error)
    {
        error = null;
        try
        {
            if (data.Length < 0x40)
            {
                error = "文件过小，不是有效的 PE 文件。";
                return null;
            }

            if (data[0] != (byte)'M' || data[1] != (byte)'Z')
            {
                error = "缺少 MZ 文件头。";
                return null;
            }

            var peOffset = ReadInt32(data, 0x3C);
            if (peOffset <= 0 || peOffset + 0x18 > data.Length)
            {
                error = "e_lfanew 越界。";
                return null;
            }

            if (data[peOffset] != (byte)'P' || data[peOffset + 1] != (byte)'E' ||
                data[peOffset + 2] != 0 || data[peOffset + 3] != 0)
            {
                error = "缺少 PE 签名。";
                return null;
            }

            var machine = ReadUInt16(data, peOffset + 4);
            if (machine != 0x8664)
            {
                error = $"仅支持 x64 DLL（当前 Machine=0x{machine:X4}）。";
                return null;
            }

            var sectionCount = ReadUInt16(data, peOffset + 6);
            var optionalHeaderSize = ReadUInt16(data, peOffset + 20);
            var optionalOffset = peOffset + 24;
            if (sectionCount == 0 || sectionCount > 96 || optionalOffset + optionalHeaderSize > data.Length)
            {
                error = "COFF/可选头无效。";
                return null;
            }

            var magic = ReadUInt16(data, optionalOffset);
            if (magic != 0x20B)
            {
                error = $"仅支持 PE32+（当前 Magic=0x{magic:X4}）。";
                return null;
            }

            var sectionTable = optionalOffset + optionalHeaderSize;
            for (var i = 0; i < sectionCount; i++)
            {
                var offset = sectionTable + i * 40;
                if (offset + 40 > data.Length)
                {
                    break;
                }

                var name = System.Text.Encoding.ASCII.GetString(data, offset, 8).TrimEnd('\0');
                if (!string.Equals(name, ".text", StringComparison.Ordinal))
                {
                    continue;
                }

                var virtualSize = ReadInt32(data, offset + 8);
                var virtualAddress = ReadInt32(data, offset + 12);
                var rawSize = ReadInt32(data, offset + 16);
                var rawPointer = ReadInt32(data, offset + 20);
                if (virtualAddress <= 0 || rawSize <= 0 || rawPointer < 0 ||
                    rawPointer + rawSize > data.Length)
                {
                    error = ".text 节头无效。";
                    return null;
                }

                var size = Math.Min(rawSize, virtualSize > 0 ? virtualSize : rawSize);
                if (size <= 0)
                {
                    error = ".text 节大小无效。";
                    return null;
                }

                return new PeImage(rawPointer, virtualAddress, size);
            }

            error = "未找到 .text 节。";
            return null;
        }
        catch (Exception ex)
        {
            error = $"解析 PE 失败：{ex.Message}";
            return null;
        }
    }

    public int RvaToFileOffset(int rva)
    {
        if (rva < TextVirtualAddress || rva >= TextVirtualAddress + TextSize)
        {
            throw new ArgumentOutOfRangeException(nameof(rva), "RVA 不在 .text 节内。");
        }

        return TextFileOffset + (rva - TextVirtualAddress);
    }

    private static ushort ReadUInt16(byte[] data, int offset)
    {
        return (ushort)(data[offset] | (data[offset + 1] << 8));
    }

    private static int ReadInt32(byte[] data, int offset)
    {
        return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
    }
}
