using System.Text;

namespace EdgeExtensionPatcher.Core;

/// <summary>
/// IDA-style byte pattern with ?? wildcards.
/// </summary>
public sealed class BytePattern
{
    private readonly byte?[] _bytes;
    private readonly byte[] _anchor;
    private readonly int _anchorOffset;

    private BytePattern(byte?[] bytes, byte[] anchor, int anchorOffset)
    {
        _bytes = bytes;
        _anchor = anchor;
        _anchorOffset = anchorOffset;
    }

    public int Length => _bytes.Length;

    public static BytePattern Parse(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            throw new FormatException("Pattern is empty.");
        }

        var tokens = spec.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var bytes = new byte?[tokens.Length];
        for (var i = 0; i < tokens.Length; i++)
        {
            var token = tokens[i];
            if (token is "?" or "??")
            {
                bytes[i] = null;
                continue;
            }

            if (token.Length != 2)
            {
                throw new FormatException($"Invalid pattern token '{token}'.");
            }

            bytes[i] = Convert.ToByte(token, 16);
        }

        var (anchor, anchorOffset) = FindLongestFixedRun(bytes);
        if (anchor.Length < 2)
        {
            throw new FormatException("Pattern needs at least two consecutive fixed bytes.");
        }

        return new BytePattern(bytes, anchor, anchorOffset);
    }

    private static (byte[] Anchor, int Offset) FindLongestFixedRun(byte?[] bytes)
    {
        var bestStart = 0;
        var bestLength = 0;
        var i = 0;
        while (i < bytes.Length)
        {
            if (bytes[i] is null)
            {
                i++;
                continue;
            }

            var start = i;
            while (i < bytes.Length && bytes[i] is not null)
            {
                i++;
            }

            var length = i - start;
            if (length > bestLength)
            {
                bestStart = start;
                bestLength = length;
            }
        }

        var anchor = new byte[bestLength];
        for (var j = 0; j < bestLength; j++)
        {
            anchor[j] = bytes[bestStart + j]!.Value;
        }

        return (anchor, bestStart);
    }

    public List<int> FindMatches(ReadOnlySpan<byte> data)
    {
        var matches = new List<int>();
        var searchFrom = 0;
        while (searchFrom <= data.Length - _bytes.Length)
        {
            var index = data[searchFrom..].IndexOf(_anchor);
            if (index < 0)
            {
                break;
            }

            var matchStart = searchFrom + index - _anchorOffset;
            if (matchStart >= 0 && matchStart + _bytes.Length <= data.Length && MatchesAt(data, matchStart))
            {
                matches.Add(matchStart);
            }

            searchFrom += index + 1;
        }

        return matches;
    }

    public bool MatchesAt(ReadOnlySpan<byte> data, int offset)
    {
        if (offset < 0 || offset + _bytes.Length > data.Length)
        {
            return false;
        }

        for (var i = 0; i < _bytes.Length; i++)
        {
            var expected = _bytes[i];
            if (expected is not null && data[offset + i] != expected.Value)
            {
                return false;
            }
        }

        return true;
    }

    public override string ToString()
    {
        var sb = new StringBuilder(_bytes.Length * 3);
        for (var i = 0; i < _bytes.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(' ');
            }

            sb.Append(_bytes[i] is null ? "??" : _bytes[i]!.Value.ToString("X2"));
        }

        return sb.ToString();
    }
}
