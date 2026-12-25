using System.Security.Cryptography;
using EdgeExtensionPatcher.Core;

namespace EdgeExtensionPatcher.Tests;

internal static class TestSupport
{
    public const int TextOffset = 0x400;
    public const int TextRva = 0x1000;
    public const int TextSize = 0x200;

    public static byte[] BuildPe(byte[] text)
    {
        var data = new byte[0x800];
        data[0] = (byte)'M';
        data[1] = (byte)'Z';
        WriteInt32(data, 0x3C, 0x80);
        data[0x80] = (byte)'P';
        data[0x81] = (byte)'E';
        WriteUInt16(data, 0x84, 0x8664);
        WriteUInt16(data, 0x86, 1);
        WriteUInt16(data, 0x94, 0xF0);
        WriteUInt16(data, 0x98, 0x20B);

        var section = 0x98 + 0xF0;
        ".text\0\0\0"u8.CopyTo(data.AsSpan(section, 8));
        WriteInt32(data, section + 8, TextSize);
        WriteInt32(data, section + 12, TextRva);
        WriteInt32(data, section + 16, TextSize);
        WriteInt32(data, section + 20, TextOffset);
        text.CopyTo(data, TextOffset);
        return data;
    }

    public static byte[] BuildSyntheticPe()
    {
        var text = new byte[TextSize];
        // Rule one: AA BB CC 11 -> AA BB CC 22
        new byte[] { 0xAA, 0xBB, 0xCC, 0x11 }.CopyTo(text, 0x20);
        // Rule two: 10 20 44 30 -> 10 20 55 30 (wildcard at edit byte)
        new byte[] { 0x10, 0x20, 0x44, 0x30 }.CopyTo(text, 0x40);
        return BuildPe(text);
    }

    public static PatchProfile BuildProfile(byte[] original, byte[]? patched = null)
    {
        var tested = new List<TestedBuild>();
        if (patched is not null)
        {
            tested.Add(new TestedBuild
            {
                Version = "0.0.0.0",
                Sha256 = Sha256(original),
                PatchedSha256 = Sha256(patched),
            });
        }

        return new PatchProfile
        {
            Id = "synthetic-test",
            DisplayName = "Synthetic Test PE",
            MinVersion = "0.0.0.0",
            MaxVersion = "99.0.0.0",
            TestedBuilds = tested,
            Rules =
            [
                new RuleDefinition
                {
                    Id = "rule-one",
                    Title = "Rule one",
                    Signatures =
                    [
                        new SignatureDefinition
                        {
                            Pattern = "AA BB CC ??",
                            Edits = [new PatchEdit { Offset = 3, Original = "11", Patched = "22" }],
                        },
                    ],
                },
                new RuleDefinition
                {
                    Id = "rule-two",
                    Title = "Rule two",
                    Signatures =
                    [
                        new SignatureDefinition
                        {
                            Pattern = "10 20 ?? 30",
                            Edits = [new PatchEdit { Offset = 2, Original = "44", Patched = "55" }],
                        },
                    ],
                },
            ],
        };
    }

    public static byte[] BuildPatchedSynthetic(byte[] original)
    {
        var patched = (byte[])original.Clone();
        patched[TextOffset + 0x20 + 3] = 0x22;
        patched[TextOffset + 0x40 + 2] = 0x55;
        return patched;
    }

    public static string Sha256(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }

    public static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "EdgeExtensionPatcherTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void WriteUInt16(byte[] data, int offset, int value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
    }

    private static void WriteInt32(byte[] data, int offset, int value)
    {
        data[offset] = (byte)value;
        data[offset + 1] = (byte)(value >> 8);
        data[offset + 2] = (byte)(value >> 16);
        data[offset + 3] = (byte)(value >> 24);
    }
}
