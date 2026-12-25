namespace EdgeExtensionPatcher.Core;

public static class EdgeLocator
{
    public static string? FindInstalledDll(out string? detail)
    {
        detail = null;
        var roots = new List<string>();
        var x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var x64 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(x86))
        {
            roots.Add(Path.Combine(x86, "Microsoft", "Edge", "Application"));
        }

        if (!string.IsNullOrWhiteSpace(x64))
        {
            roots.Add(Path.Combine(x64, "Microsoft", "Edge", "Application"));
        }

        var candidates = new List<(Version Version, string Path)>();
        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            try
            {
                foreach (var directory in Directory.EnumerateDirectories(root))
                {
                    var dll = Path.Combine(directory, "msedge.dll");
                    if (!File.Exists(dll))
                    {
                        continue;
                    }

                    var version = VersionUtil.Parse(Path.GetFileName(directory));
                    if (version == new Version(0, 0, 0, 0))
                    {
                        version = VersionUtil.GetFileVersion(dll);
                    }

                    candidates.Add((version, dll));
                }
            }
            catch (Exception ex)
            {
                detail = $"枚举 {root} 失败：{ex.Message}";
            }
        }

        var selected = candidates
            .OrderByDescending(c => c.Version)
            .ThenByDescending(c => c.Path, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();

        if (selected.Path is null)
        {
            detail ??= "未在标准安装目录中找到 Edge 的 msedge.dll。";
            return null;
        }

        return selected.Path;
    }
}
