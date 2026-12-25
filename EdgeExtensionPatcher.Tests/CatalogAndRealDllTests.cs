using EdgeExtensionPatcher.Core;
using Xunit;

namespace EdgeExtensionPatcher.Tests;

public sealed class CatalogAndRealDllTests
{
    [Fact]
    public void DefaultCatalog_LoadsEdge151Profile()
    {
        var catalog = RuleCatalog.LoadDefault(null, out var warning);
        Assert.Null(warning);
        var profile = Assert.Single(catalog.Profiles);
        Assert.Equal("edge-151-win-x64", profile.Id);
        Assert.Equal(7, profile.Rules.Count);
        Assert.Contains(profile.TestedBuilds, b => b.Version == "151.0.4129.93");
        Assert.All(profile.Rules, r => Assert.NotEmpty(r.Signatures));
    }

    [Fact]
    public void RealDll_PatchAndRestoreCopy()
    {
        var source = Environment.GetEnvironmentVariable("EDGE_PATCHER_REAL_DLL");
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(source))
        {
            return;
        }

        var tempDir = TestSupport.CreateTempDirectory();
        try
        {
            var copyPath = Path.Combine(tempDir, "msedge.dll");
            File.Copy(source, copyPath, overwrite: true);
            var originalHash = TestSupport.Sha256(File.ReadAllBytes(copyPath));
            var catalog = RuleCatalog.LoadDefault(null, out _);
            var service = new EdgePatchService(catalog);

            var before = service.Inspect(copyPath);
            Assert.Equal("151.0.4129.93", before.Version);
            Assert.True(before.IsSupported);
            Assert.True(before.IsTestedBuild);
            Assert.Equal(PatchState.Original, before.State);
            Assert.Equal(7, before.Rules.Count);
            Assert.All(before.Rules, r => Assert.Equal(RuleState.Original, r.State));

            var patched = service.Patch(copyPath, terminateEdgeProcesses: false);
            Assert.True(patched.Changed);
            Assert.Equal(PatchState.Patched, patched.After.State);
            Assert.Equal("2d6aac20004cfad619c78b3084b9b09d0b8837386a36f175ff50f3bd7bfbdfdc", patched.After.Sha256);
            Assert.All(patched.After.Rules, r => Assert.Equal(RuleState.Patched, r.State));
            Assert.True(File.Exists(patched.BackupPath));
            Assert.Equal(originalHash, TestSupport.Sha256(File.ReadAllBytes(patched.BackupPath)));

            var again = service.Patch(copyPath, terminateEdgeProcesses: false);
            Assert.False(again.Changed);

            var restored = service.Restore(copyPath, terminateEdgeProcesses: false);
            Assert.True(restored.Changed);
            Assert.True(restored.Restored);
            Assert.Equal(PatchState.Original, restored.After.State);
            Assert.Equal(originalHash, restored.After.Sha256);
            Assert.Equal(originalHash, TestSupport.Sha256(File.ReadAllBytes(copyPath)));
        }
        finally
        {
            try
            {
                Directory.Delete(tempDir, recursive: true);
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }
}
