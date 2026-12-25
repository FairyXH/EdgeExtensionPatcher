using EdgeExtensionPatcher.Core;
using Xunit;

namespace EdgeExtensionPatcher.Tests;

public sealed class PatchServiceTests
{
    [Fact]
    public void Patch_Backup_Idempotent_Restore()
    {
        using var temp = new TempFolder();
        var original = TestSupport.BuildSyntheticPe();
        var patched = TestSupport.BuildPatchedSynthetic(original);
        var path = temp.Write("msedge.dll", original);
        var service = CreateService(original, patched);

        var before = service.Inspect(path);
        Assert.Equal(PatchState.Original, before.State);
        Assert.True(before.IsSupported);
        Assert.True(before.IsTestedBuild);
        Assert.All(before.Rules, r => Assert.Equal(RuleState.Original, r.State));

        var result = service.Patch(path, terminateEdgeProcesses: false);
        Assert.True(result.Changed);
        Assert.Equal(PatchState.Patched, result.After.State);
        Assert.Equal(TestSupport.Sha256(patched), result.After.Sha256);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal(original, File.ReadAllBytes(result.BackupPath));
        Assert.Equal(patched, File.ReadAllBytes(path));
        Assert.All(result.After.Rules, r => Assert.Equal(RuleState.Patched, r.State));

        var again = service.Patch(path, terminateEdgeProcesses: false);
        Assert.False(again.Changed);
        Assert.Equal(PatchState.Patched, again.After.State);
        Assert.Equal(patched, File.ReadAllBytes(path));

        var restored = service.Restore(path, terminateEdgeProcesses: false);
        Assert.True(restored.Changed);
        Assert.True(restored.Restored);
        Assert.Equal(PatchState.Original, restored.After.State);
        Assert.Equal(TestSupport.Sha256(original), restored.After.Sha256);
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.True(File.Exists(result.BackupPath));
    }

    [Fact]
    public void Patch_RejectsAmbiguousSignatures()
    {
        using var temp = new TempFolder();
        var original = TestSupport.BuildSyntheticPe();
        var amb = (byte[])original.Clone();
        new byte[] { 0x10, 0x20, 0x44, 0x30 }.CopyTo(amb, TestSupport.TextOffset + 0x60);
        var path = temp.Write("msedge.dll", amb);
        var service = CreateService(original, TestSupport.BuildPatchedSynthetic(original));

        var result = service.Inspect(path);
        Assert.Equal(PatchState.Unsupported, result.State);
        Assert.False(result.IsSupported);
        Assert.Contains(result.Rules, r => r.RuleId == "rule-two" && r.State == RuleState.Ambiguous);
        Assert.False(File.Exists(path + EdgePatchService.BackupSuffix));
        Assert.Throws<EdgePatchException>(() => service.Patch(path, terminateEdgeProcesses: false));
    }

    [Fact]
    public void Patch_RejectsCorruptedTargetAndInvalidBackup()
    {
        using var temp = new TempFolder();
        var original = TestSupport.BuildSyntheticPe();
        var corrupted = (byte[])original.Clone();
        corrupted[TestSupport.TextOffset + 0x20 + 3] = 0x99;
        var path = temp.Write("msedge.dll", corrupted);
        var service = CreateService(original, TestSupport.BuildPatchedSynthetic(original));

        var result = service.Inspect(path);
        Assert.Equal(PatchState.Unsupported, result.State);
        Assert.Throws<EdgePatchException>(() => service.Patch(path, terminateEdgeProcesses: false));
        Assert.Equal(corrupted, File.ReadAllBytes(path));

        temp.Write("msedge.dll", original);
        temp.Write("msedge.dll" + EdgePatchService.BackupSuffix, new byte[] { 1, 2, 3, 4 });
        Assert.Throws<EdgePatchException>(() => service.Patch(path, terminateEdgeProcesses: false));
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Fact]
    public void Restore_RejectsInvalidBackup()
    {
        using var temp = new TempFolder();
        var original = TestSupport.BuildSyntheticPe();
        var patched = TestSupport.BuildPatchedSynthetic(original);
        var path = temp.Write("msedge.dll", original);
        var service = CreateService(original, patched);
        var result = service.Patch(path, terminateEdgeProcesses: false);

        File.WriteAllBytes(result.BackupPath, new byte[] { 9, 9, 9, 9 });
        Assert.Throws<EdgePatchException>(() => service.Restore(path, terminateEdgeProcesses: false));
        Assert.Equal(patched, File.ReadAllBytes(path));
    }

    [Fact]
    public void Patch_RejectsWrongExpectedPatchedHash()
    {
        using var temp = new TempFolder();
        var original = TestSupport.BuildSyntheticPe();
        var patched = TestSupport.BuildPatchedSynthetic(original);
        var profile = TestSupport.BuildProfile(original, patched);
        profile.TestedBuilds[0].PatchedSha256 = new string('0', 64);
        var service = new EdgePatchService(RuleCatalog.FromProfiles([profile]));
        var path = temp.Write("msedge.dll", original);

        Assert.Throws<EdgePatchException>(() => service.Patch(path, terminateEdgeProcesses: false));
        Assert.Equal(original, File.ReadAllBytes(path));
        Assert.False(File.Exists(path + EdgePatchService.BackupSuffix));
    }

    private static EdgePatchService CreateService(byte[] original, byte[] patched)
    {
        var catalog = RuleCatalog.FromProfiles([TestSupport.BuildProfile(original, patched)]);
        return new EdgePatchService(catalog);
    }

    private sealed class TempFolder : IDisposable
    {
        private readonly string _path = TestSupport.CreateTempDirectory();

        public string Write(string name, byte[] data)
        {
            var path = Path.Combine(_path, name);
            File.WriteAllBytes(path, data);
            return path;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_path, recursive: true);
            }
            catch
            {
                // Temp cleanup is best effort on Windows.
            }
        }
    }
}
