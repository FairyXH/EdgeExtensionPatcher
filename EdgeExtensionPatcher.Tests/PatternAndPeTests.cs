using EdgeExtensionPatcher.Core;
using Xunit;

namespace EdgeExtensionPatcher.Tests;

public sealed class PatternAndPeTests
{
    [Fact]
    public void Pattern_FindsWildcardMatches()
    {
        var pattern = BytePattern.Parse("AA BB ?? CC");
        var data = new byte[] { 0x00, 0xAA, 0xBB, 0x01, 0xCC, 0xAA, 0xBB, 0xFF, 0xCC };
        var matches = pattern.FindMatches(data);
        Assert.Equal(new[] { 1, 5 }, matches);
    }

    [Fact]
    public void Pattern_RejectsInvalidTokensAndWeakAnchors()
    {
        Assert.Throws<FormatException>(() => BytePattern.Parse("AA ZZ"));
        Assert.Throws<FormatException>(() => BytePattern.Parse("AA ?? BB"));
        Assert.Throws<FormatException>(() => BytePattern.Parse("AA ?? ?? ?? BB"));
    }

    [Fact]
    public void Pattern_MatchesBothOriginalAndPatchedState()
    {
        var pattern = BytePattern.Parse("10 20 ?? 30");
        var original = new byte[] { 0x10, 0x20, 0x44, 0x30 };
        var patched = new byte[] { 0x10, 0x20, 0x55, 0x30 };
        Assert.Equal(new[] { 0 }, pattern.FindMatches(original));
        Assert.Equal(new[] { 0 }, pattern.FindMatches(patched));
    }

    [Fact]
    public void PeParser_FindsTextSection()
    {
        var pe = PeImage.Parse(TestSupport.BuildSyntheticPe(), out var error);
        Assert.NotNull(pe);
        Assert.Null(error);
        Assert.Equal(TestSupport.TextOffset, pe!.TextFileOffset);
        Assert.Equal(TestSupport.TextRva, pe.TextVirtualAddress);
        Assert.Equal(TestSupport.TextSize, pe.TextSize);
        Assert.Equal(TestSupport.TextOffset + 0x20, pe.RvaToFileOffset(TestSupport.TextRva + 0x20));
    }

    [Fact]
    public void PeParser_RejectsNonPe()
    {
        var bytes = new byte[0x100];
        Assert.Null(PeImage.Parse(bytes, out var error));
        Assert.NotNull(error);
    }
}
