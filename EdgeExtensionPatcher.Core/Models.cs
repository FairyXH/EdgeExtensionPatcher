using System.Globalization;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace EdgeExtensionPatcher.Core;

public enum PatchState
{
    Unsupported,
    Original,
    Patched,
    Damaged,
}

public enum RuleState
{
    Missing,
    Ambiguous,
    Invalid,
    Original,
    Patched,
    Mixed,
}

public sealed class RuleCatalogDocument
{
    public int SchemaVersion { get; set; } = 1;
    public List<PatchProfile> Profiles { get; set; } = [];
}

public sealed class PatchProfile
{
    public string Id { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string MinVersion { get; set; } = "";
    public string MaxVersion { get; set; } = "";
    public List<TestedBuild> TestedBuilds { get; set; } = [];
    public List<RuleDefinition> Rules { get; set; } = [];

    [JsonIgnore]
    public Version Min => VersionUtil.Parse(MinVersion);

    [JsonIgnore]
    public Version Max => VersionUtil.Parse(MaxVersion);

    public bool Contains(Version version) => version >= Min && version <= Max;

    public TestedBuild? FindTestedBuild(string sha256)
    {
        return TestedBuilds.FirstOrDefault(b =>
            string.Equals(b.Sha256, sha256, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(b.PatchedSha256, sha256, StringComparison.OrdinalIgnoreCase));
    }

    public TestedBuild? FindTestedBuild(Version version)
    {
        return TestedBuilds.FirstOrDefault(b => VersionUtil.Parse(b.Version) == version);
    }
}

public sealed class TestedBuild
{
    public string Version { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string PatchedSha256 { get; set; } = "";
}

public sealed class RuleDefinition
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Required { get; set; } = true;
    public List<SignatureDefinition> Signatures { get; set; } = [];
}

public sealed class SignatureDefinition
{
    public string Pattern { get; set; } = "";
    public List<PatchEdit> Edits { get; set; } = [];

    [JsonIgnore]
    public BytePattern? Compiled { get; private set; }

    public BytePattern GetPattern()
    {
        return Compiled ??= BytePattern.Parse(Pattern);
    }
}

public sealed class PatchEdit
{
    public int Offset { get; set; }
    public string Original { get; set; } = "";
    public string Patched { get; set; } = "";

    [JsonIgnore]
    public byte[] OriginalBytes => HexBytes.Parse(Original);

    [JsonIgnore]
    public byte[] PatchedBytes => HexBytes.Parse(Patched);
}

public sealed class RuleEvaluation
{
    public required string RuleId { get; init; }
    public required string Title { get; init; }
    public required RuleState State { get; init; }
    public int? Rva { get; init; }
    public int? FileOffset { get; init; }
    public string? Detail { get; init; }
}

public sealed class InspectionResult
{
    public required string Path { get; init; }
    public required string Version { get; init; }
    public required string Sha256 { get; init; }
    public PatchState State { get; init; }
    public bool IsSupported { get; init; }
    public PatchProfile? Profile { get; init; }
    public bool IsTestedBuild { get; init; }
    public TestedBuild? TestedBuild { get; init; }
    public bool IsBackupPresent { get; init; }
    public string BackupPath { get; init; } = "";
    public string Message { get; init; } = "";
    public IReadOnlyList<RuleEvaluation> Rules { get; init; } = [];
}

public sealed class PatchResult
{
    public required InspectionResult Before { get; init; }
    public required InspectionResult After { get; init; }
    public required string BackupPath { get; init; }
    public bool Changed { get; init; }
    public bool Restored { get; init; }
}

public sealed class EdgePatchException : Exception
{
    public EdgePatchException(string message) : base(message)
    {
    }

    public EdgePatchException(string message, Exception inner) : base(message, inner)
    {
    }
}

public static class HexBytes
{
    public static byte[] Parse(string spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return [];
        }

        var tokens = spec.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var result = new byte[tokens.Length];
        for (var i = 0; i < tokens.Length; i++)
        {
            if (tokens[i].Length != 2)
            {
                throw new FormatException($"Invalid hex byte '{tokens[i]}'.");
            }

            result[i] = Convert.ToByte(tokens[i], 16);
        }

        return result;
    }

    public static string Format(ReadOnlySpan<byte> bytes)
    {
        return string.Join(' ', bytes.ToArray().Select(b => b.ToString("X2")));
    }
}

public static partial class VersionUtil
{
    [GeneratedRegex(@"^\s*(\d+(?:\.\d+){1,3})", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPrefixRegex();

    public static Version Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new Version(0, 0, 0, 0);
        }

        var match = VersionPrefixRegex().Match(text);
        var value = match.Success ? match.Groups[1].Value : text.Trim();
        var parts = value.Split('.');
        if (parts.Length is < 2 or > 4 || parts.Any(p => !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return new Version(0, 0, 0, 0);
        }

        var numbers = parts.Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return new Version(
            numbers[0],
            numbers[1],
            numbers.Length > 2 ? numbers[2] : 0,
            numbers.Length > 3 ? numbers[3] : 0);
    }

    public static Version GetFileVersion(string path)
    {
        try
        {
            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
            var parsed = Parse(info.FileVersion);
            if (parsed != new Version(0, 0, 0, 0))
            {
                return parsed;
            }

            return Parse(info.ProductVersion);
        }
        catch
        {
            return new Version(0, 0, 0, 0);
        }
    }

    public static string Normalize(Version version)
    {
        return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}.{Math.Max(0, version.Revision)}";
    }
}
