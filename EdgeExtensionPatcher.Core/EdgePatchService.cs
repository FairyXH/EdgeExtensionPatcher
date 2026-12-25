using System.Diagnostics;
using System.Security.Cryptography;

namespace EdgeExtensionPatcher.Core;

public sealed class EdgePatchService
{
    public const string BackupSuffix = ".edgepatcher.bak";
    private const long DiskMarginBytes = 64L * 1024 * 1024;

    private readonly RuleCatalog _catalog;

    public EdgePatchService(RuleCatalog catalog)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public static EdgePatchService CreateDefault(string? localRulesPath, out string? warning)
    {
        var catalog = RuleCatalog.LoadDefault(localRulesPath, out warning);
        return new EdgePatchService(catalog);
    }

    public string GetBackupPath(string dllPath) => dllPath + BackupSuffix;

    public static int GetRunningEdgeProcessCount() => CountProcessesByName("msedge");

    internal static int CountProcessesByName(string processName)
    {
        try
        {
            var processes = Process.GetProcessesByName(processName);
            var count = processes.Length;
            foreach (var process in processes)
            {
                process.Dispose();
            }

            return count;
        }
        catch
        {
            return 0;
        }
    }

    public static void TerminateAllEdgeProcesses(IProgress<string>? progress = null)
    {
        TerminateProcessesByName("msedge", progress, TimeSpan.FromSeconds(15));
    }

    internal static void TerminateProcessesByName(
        string processName,
        IProgress<string>? progress = null,
        TimeSpan? timeout = null)
    {
        var initial = Process.GetProcessesByName(processName);
        if (initial.Length == 0)
        {
            progress?.Report($"未检测到运行中的 {processName}.exe。");
            return;
        }

        var initialCount = initial.Length;
        foreach (var process in initial)
        {
            process.Dispose();
        }

        progress?.Report($"正在结束 {initialCount} 个 {processName}.exe 进程（含后台进程）...");
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (true)
        {
            var processes = Process.GetProcessesByName(processName);
            if (processes.Length == 0)
            {
                progress?.Report($"{processName}.exe 已全部结束，DLL 占用已释放。");
                return;
            }

            foreach (var process in processes)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // A process may exit between enumeration and Kill; retry until the deadline.
                }
                finally
                {
                    process.Dispose();
                }
            }

            if (DateTime.UtcNow >= deadline)
            {
                var remaining = CountProcessesByName(processName);
                if (remaining == 0)
                {
                    progress?.Report($"{processName}.exe 已全部结束，DLL 占用已释放。");
                    return;
                }

                throw new EdgePatchException(
                    $"无法结束全部 {processName}.exe 进程（仍有 {remaining} 个）。请以管理员身份重试或手动关闭。");
            }

            Thread.Sleep(250);
        }
    }

    public InspectionResult Inspect(string dllPath)
    {
        var fullPath = Path.GetFullPath(dllPath);
        if (!File.Exists(fullPath))
        {
            throw new EdgePatchException($"文件不存在：{fullPath}");
        }

        var data = File.ReadAllBytes(fullPath);
        return Analyze(data, fullPath, includeBackup: true).Inspection;
    }

    public PatchResult Patch(string dllPath, bool terminateEdgeProcesses = true, IProgress<string>? progress = null)
    {
        var fullPath = Path.GetFullPath(dllPath);
        if (!File.Exists(fullPath))
        {
            throw new EdgePatchException($"文件不存在：{fullPath}");
        }

        if (terminateEdgeProcesses)
        {
            TerminateAllEdgeProcesses(progress);
        }

        progress?.Report("读取并校验 msedge.dll ...");
        var beforeData = File.ReadAllBytes(fullPath);
        var analysis = Analyze(beforeData, fullPath, includeBackup: true);
        var before = analysis.Inspection;

        if (before.State == PatchState.Patched)
        {
            progress?.Report("文件已经是修补状态，无需重复写入。");
            return new PatchResult
            {
                Before = before,
                After = before,
                BackupPath = GetBackupPath(fullPath),
                Changed = false,
            };
        }

        if (before.State != PatchState.Original || analysis.Pe is null || analysis.Profile is null)
        {
            throw new EdgePatchException(before.Message);
        }

        var tested = analysis.Profile.FindTestedBuild(before.Sha256);
        string? expectedPatchedSha = null;
        if (tested is not null)
        {
            expectedPatchedSha = tested.PatchedSha256.ToLowerInvariant();
        }

        progress?.Report("应用内存补丁并验证全部特征 ...");
        var patchedData = (byte[])beforeData.Clone();
        PatchRuleEngine.Apply(patchedData, analysis.Pe, analysis.Profile, analysis.Rules);

        var afterEvaluations = PatchRuleEngine.Evaluate(patchedData, analysis.Pe, analysis.Profile);
        if (afterEvaluations.Any(e => e.State != RuleState.Patched))
        {
            throw new EdgePatchException("修补后的规则状态校验失败，未写入磁盘。");
        }

        var patchedSha = ComputeSha256(patchedData);
        if (expectedPatchedSha is not null &&
            !string.Equals(patchedSha, expectedPatchedSha, StringComparison.OrdinalIgnoreCase))
        {
            throw new EdgePatchException("修补结果与已实测构建的预期哈希不一致，未写入磁盘。");
        }

        var backupPath = GetBackupPath(fullPath);
        EnsureDiskSpace(fullPath, beforeData.Length);
        progress?.Report("创建并校验原始 DLL 备份 ...");
        EnsureBackup(fullPath, beforeData, analysis, backupPath, progress);

        var tempPath = fullPath + ".edgepatcher.tmp";
        try
        {
            progress?.Report("写入临时文件并原子替换 ...");
            WriteDurable(tempPath, patchedData);
            File.Replace(tempPath, fullPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            throw new EdgePatchException($"替换 msedge.dll 失败（请确认 msedge.exe 已全部结束且有管理员权限）：{ex.Message}", ex);
        }
        finally
        {
            TryDelete(tempPath);
        }

        progress?.Report("回读校验修补结果 ...");
        var after = Analyze(File.ReadAllBytes(fullPath), fullPath, includeBackup: true).Inspection;
        if (after.State != PatchState.Patched || !string.Equals(after.Sha256, patchedSha, StringComparison.OrdinalIgnoreCase))
        {
            TryRestoreFromBackup(fullPath, backupPath);
            throw new EdgePatchException("写入后的回读校验失败，已尝试用备份恢复原文件。");
        }

        return new PatchResult
        {
            Before = before,
            After = after,
            BackupPath = backupPath,
            Changed = true,
        };
    }

    public PatchResult Restore(string dllPath, bool terminateEdgeProcesses = true, IProgress<string>? progress = null)
    {
        var fullPath = Path.GetFullPath(dllPath);
        if (!File.Exists(fullPath))
        {
            throw new EdgePatchException($"文件不存在：{fullPath}");
        }

        if (terminateEdgeProcesses)
        {
            TerminateAllEdgeProcesses(progress);
        }

        var backupPath = GetBackupPath(fullPath);
        var beforeData = File.ReadAllBytes(fullPath);
        var before = Analyze(beforeData, fullPath, includeBackup: true).Inspection;
        if (before.State == PatchState.Original)
        {
            return new PatchResult
            {
                Before = before,
                After = before,
                BackupPath = backupPath,
                Changed = false,
                Restored = false,
            };
        }

        if (!File.Exists(backupPath))
        {
            throw new EdgePatchException($"未找到备份文件：{backupPath}");
        }

        var backupData = File.ReadAllBytes(backupPath);
        var backup = Analyze(backupData, backupPath, includeBackup: false).Inspection;
        if (backup.State != PatchState.Original || backup.Version != before.Version)
        {
            throw new EdgePatchException("备份文件不是同版本的原版 DLL，拒绝还原。");
        }

        if (before.IsTestedBuild && before.TestedBuild is not null &&
            !string.Equals(backup.Sha256, before.TestedBuild.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new EdgePatchException("备份文件与当前已实测构建的原始哈希不一致，拒绝还原。");
        }

        var tempPath = fullPath + ".edgepatcher.restore.tmp";
        try
        {
            progress?.Report("从备份还原原版 DLL ...");
            EnsureDiskSpace(fullPath, backupData.Length);
            WriteDurable(tempPath, backupData);
            File.Replace(tempPath, fullPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        catch (Exception ex)
        {
            TryDelete(tempPath);
            throw new EdgePatchException($"还原 msedge.dll 失败（请确认 msedge.exe 已全部结束且有管理员权限）：{ex.Message}", ex);
        }
        finally
        {
            TryDelete(tempPath);
        }

        var after = Analyze(File.ReadAllBytes(fullPath), fullPath, includeBackup: true).Inspection;
        if (after.State != PatchState.Original ||
            !string.Equals(after.Sha256, backup.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new EdgePatchException("还原后的回读校验失败，请手动用备份文件替换 msedge.dll。");
        }

        return new PatchResult
        {
            Before = before,
            After = after,
            BackupPath = backupPath,
            Changed = true,
            Restored = true,
        };
    }

    private void EnsureBackup(string targetPath, byte[] originalData, Analysis originalAnalysis, string backupPath, IProgress<string>? progress)
    {
        if (File.Exists(backupPath))
        {
            var backupResult = Analyze(File.ReadAllBytes(backupPath), backupPath, includeBackup: false).Inspection;
            if (backupResult.State != PatchState.Original || backupResult.Version != originalAnalysis.Inspection.Version)
            {
                throw new EdgePatchException("已有备份文件不是同版本的原版 DLL，拒绝继续。");
            }

            if (!string.Equals(backupResult.Sha256, originalAnalysis.Inspection.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new EdgePatchException("已有备份与当前目标原文件的哈希不一致，拒绝继续。");
            }

            progress?.Report("复用已存在且校验通过的原版备份。");
            return;
        }

        var tempBackup = backupPath + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            WriteDurable(tempBackup, originalData);
            var writtenHash = ComputeFileSha256(tempBackup);
            if (!string.Equals(writtenHash, originalAnalysis.Inspection.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new EdgePatchException("备份文件写入后哈希校验失败。");
            }

            File.Move(tempBackup, backupPath, overwrite: false);
        }
        finally
        {
            TryDelete(tempBackup);
        }
    }

    private void TryRestoreFromBackup(string targetPath, string backupPath)
    {
        try
        {
            if (!File.Exists(backupPath))
            {
                return;
            }

            var tempPath = targetPath + ".edgepatcher.rollback.tmp";
            try
            {
                WriteDurable(tempPath, File.ReadAllBytes(backupPath));
                File.Replace(tempPath, targetPath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            finally
            {
                TryDelete(tempPath);
            }
        }
        catch
        {
            // Best effort only; the original exception is still reported.
        }
    }

    private Analysis Analyze(byte[] data, string path, bool includeBackup)
    {
        var sha256 = ComputeSha256(data);
        var version = VersionUtil.GetFileVersion(path);
        var pe = PeImage.Parse(data, out var peError);
        PatchProfile? profile = null;
        var evaluations = new List<RuleEvaluation>();
        var state = PatchState.Unsupported;

        if (pe is not null)
        {
            profile = _catalog.FindProfile(version, sha256);
            if (profile is not null)
            {
                evaluations = PatchRuleEngine.Evaluate(data, pe, profile);
                state = PatchRuleEngine.GetOverallState(evaluations);
            }
        }

        var testedBuild = profile?.FindTestedBuild(sha256);
        var backupPath = GetBackupPath(path);
        var backupPresent = includeBackup && File.Exists(backupPath);
        var message = BuildMessage(pe, peError, profile, state, testedBuild is not null, evaluations);

        var inspection = new InspectionResult
        {
            Path = path,
            Version = VersionUtil.Normalize(version),
            Sha256 = sha256,
            State = state,
            IsSupported = profile is not null && state != PatchState.Unsupported,
            Profile = profile,
            IsTestedBuild = testedBuild is not null,
            TestedBuild = testedBuild,
            IsBackupPresent = backupPresent,
            BackupPath = backupPresent ? backupPath : "",
            Message = message,
            Rules = evaluations,
        };

        return new Analysis(data, pe, profile, evaluations, inspection);
    }

    private static string BuildMessage(
        PeImage? pe,
        string? peError,
        PatchProfile? profile,
        PatchState state,
        bool isTested,
        IReadOnlyList<RuleEvaluation> evaluations)
    {
        if (pe is null)
        {
            return $"不支持：{peError}";
        }

        if (profile is null)
        {
            return "不支持：未找到匹配当前版本/哈希的规则包，未做任何修改。";
        }

        if (state == PatchState.Unsupported)
        {
            var details = evaluations
                .Where(e => e.State is RuleState.Missing or RuleState.Ambiguous or RuleState.Invalid or RuleState.Mixed)
                .Select(e => $"{e.RuleId}: {e.Detail}")
                .Take(4);
            return $"不支持：规则未全部唯一匹配（{string.Join("; ", details)}），未做任何修改。";
        }

        return state switch
        {
            PatchState.Original => isTested
                ? "原版（已实测构建，可安全修补）。"
                : "原版（版本位于规则区间内，但此构建未实测；仅在全部特征唯一匹配时允许修补）。",
            PatchState.Patched => isTested
                ? "已修补（已实测构建）。"
                : "已修补（特征码验证通过，未实测构建）。",
            PatchState.Damaged => "补丁状态不完整或混合，未做任何修改。",
            _ => "未知状态。",
        };
    }


    private static void EnsureDiskSpace(string targetPath, long fileLength)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(targetPath));
            if (string.IsNullOrEmpty(root))
            {
                return;
            }

            var drive = new DriveInfo(root);
            var needed = fileLength * 2 + DiskMarginBytes;
            if (drive.AvailableFreeSpace < needed)
            {
                throw new EdgePatchException(
                    $"磁盘剩余空间不足：至少需要 {needed / (1024 * 1024)} MB。");
            }
        }
        catch (EdgePatchException)
        {
            throw;
        }
        catch
        {
            // If disk information is unavailable, let the file write report the real error.
        }
    }

    private static string ComputeSha256(byte[] data)
    {
        return Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    }

    private static string ComputeFileSha256(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static void WriteDurable(string path, byte[] data)
    {
        using var stream = new FileStream(
            path,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            1024 * 1024,
            FileOptions.WriteThrough);
        stream.Write(data);
        stream.Flush(flushToDisk: true);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best effort cleanup.
        }
    }

    private sealed record Analysis(
        byte[] Data,
        PeImage? Pe,
        PatchProfile? Profile,
        IReadOnlyList<RuleEvaluation> Rules,
        InspectionResult Inspection);
}
