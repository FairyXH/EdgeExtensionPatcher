using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EdgeExtensionPatcher.Core;

public sealed class RuleCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private RuleCatalog(List<PatchProfile> profiles)
    {
        Profiles = profiles;
    }

    public IReadOnlyList<PatchProfile> Profiles { get; }

    public static RuleCatalog FromProfiles(IEnumerable<PatchProfile> profiles)
    {
        var document = new RuleCatalogDocument { Profiles = profiles.ToList() };
        ValidateDocument(document);
        return new RuleCatalog(document.Profiles);
    }

    public static RuleCatalog LoadDefault(string? localRulesPath, out string? warning)
    {
        warning = null;
        var profiles = new Dictionary<string, PatchProfile>(StringComparer.OrdinalIgnoreCase);

        using (var stream = Assembly.GetExecutingAssembly()
                   .GetManifestResourceStream("EdgeExtensionPatcher.Core.Rules.edge-rules.json")
                   ?? throw new InvalidOperationException("内置规则资源缺失。"))
        {
            var document = JsonSerializer.Deserialize<RuleCatalogDocument>(stream, JsonOptions)
                ?? throw new InvalidOperationException("内置规则无法解析。");
            ValidateDocument(document);
            foreach (var profile in document.Profiles)
            {
                profiles[profile.Id] = profile;
            }
        }

        if (!string.IsNullOrWhiteSpace(localRulesPath) && File.Exists(localRulesPath))
        {
            try
            {
                var text = File.ReadAllText(localRulesPath);
                var document = JsonSerializer.Deserialize<RuleCatalogDocument>(text, JsonOptions)
                    ?? throw new InvalidOperationException("本地规则文件为空。");
                ValidateDocument(document);
                foreach (var profile in document.Profiles)
                {
                    profiles[profile.Id] = profile;
                }
            }
            catch (Exception ex)
            {
                warning = $"本地规则文件未加载：{ex.Message}";
            }
        }

        return new RuleCatalog(profiles.Values.ToList());
    }

    public PatchProfile? FindProfile(Version version, string sha256)
    {
        var tested = Profiles.FirstOrDefault(p => p.FindTestedBuild(sha256) is not null);
        if (tested is not null)
        {
            return tested;
        }

        return Profiles.FirstOrDefault(p => p.Contains(version));
    }

    public static void ValidateDocument(RuleCatalogDocument document)
    {
        if (document.SchemaVersion != 1)
        {
            throw new InvalidOperationException($"不支持的规则 schemaVersion={document.SchemaVersion}。");
        }

        if (document.Profiles.Count == 0)
        {
            throw new InvalidOperationException("规则文件没有 profile。");
        }

        foreach (var profile in document.Profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.Id))
            {
                throw new InvalidOperationException("profile id 为空。");
            }

            if (profile.Min > profile.Max)
            {
                throw new InvalidOperationException($"profile {profile.Id} 的版本区间无效。");
            }

            if (profile.Rules.Count == 0)
            {
                throw new InvalidOperationException($"profile {profile.Id} 没有规则。");
            }

            foreach (var build in profile.TestedBuilds)
            {
                if (!Regex.IsMatch(build.Sha256, "^[0-9a-fA-F]{64}$") ||
                    !Regex.IsMatch(build.PatchedSha256, "^[0-9a-fA-F]{64}$"))
                {
                    throw new InvalidOperationException($"profile {profile.Id} 的实测哈希格式无效。");
                }
            }

            var ruleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in profile.Rules)
            {
                if (string.IsNullOrWhiteSpace(rule.Id) || !ruleIds.Add(rule.Id))
                {
                    throw new InvalidOperationException($"profile {profile.Id} 存在空或重复规则的 id。");
                }

                if (rule.Signatures.Count == 0)
                {
                    throw new InvalidOperationException($"规则 {rule.Id} 没有签名。");
                }

                foreach (var signature in rule.Signatures)
                {
                    var pattern = signature.GetPattern();
                    if (signature.Edits.Count == 0)
                    {
                        throw new InvalidOperationException($"规则 {rule.Id} 的签名没有 edits。");
                    }

                    foreach (var edit in signature.Edits)
                    {
                        var original = edit.OriginalBytes;
                        var patched = edit.PatchedBytes;
                        if (original.Length == 0 || original.Length != patched.Length)
                        {
                            throw new InvalidOperationException($"规则 {rule.Id} 的 edit 长度无效。");
                        }

                        if (original.AsSpan().SequenceEqual(patched))
                        {
                            throw new InvalidOperationException($"规则 {rule.Id} 的 edit 没有变化。");
                        }

                        if (edit.Offset < 0 || edit.Offset + original.Length > pattern.Length)
                        {
                            throw new InvalidOperationException($"规则 {rule.Id} 的 edit 超出签名范围。");
                        }
                    }
                }
            }
        }
    }
}
